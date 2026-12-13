using System.Data;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.CommercialEntitlements;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ERP.Infrastructure.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — almacén PostgreSQL de la proyección local. <see cref="PublishAsync"/> se ejecuta en
/// UNA transacción:
/// <list type="number">
/// <item><c>SELECT … FOR UPDATE</c> de la fila del tenant (serializa publicaciones concurrentes del mismo
/// tenant; tenants distintos no se bloquean entre sí).</item>
/// <item>Sin fila: <c>INSERT … ON CONFLICT DO NOTHING</c>; si otra publicación la creó a la vez, se vuelve
/// a leer bloqueada y se clasifica contra ella.</item>
/// <item>Clasificación: versión menor → <c>Stale</c>; igual con el mismo hash → <c>Duplicate</c> (sin
/// cambios ni ampliación de vigencia); igual con otro hash → <c>Conflict</c>; mayor → se aplica con
/// <c>UPDATE … WHERE version &lt; nueva</c> (guarda de monotonía) acumulando las capacidades históricas.</item>
/// <item>Si cambió el contenido efectivo (estado, capacidades o límites) se inserta la fila del historial.</item>
/// </list>
/// F4-A: lo primero es el bloqueo por tenant de <see cref="ICommercialUsageStore"/> (el mismo
/// <c>pg_advisory_xact_lock</c> del aprovisionamiento y de cada incremento de consumo; orden de bloqueo
/// siempre: advisory → fila). Una versión nueva cuyo límite sea inferior al consumo real leído bajo ese
/// bloqueo se rechaza (<see cref="EntitlementPublishOutcomeKind.LimitBelowUsage"/>) sin aplicar nada, de
/// modo que una reducción concurrente con una creación nunca deja el consumo por encima del límite.
/// Todo por SQL parametrizado: la proyección no es una entidad de tenant ni pasa por interceptores.
/// </summary>
public sealed class TenantEntitlementProjectionStore : ITenantEntitlementProjectionStore
{
    private readonly ErpDbContext _db;
    private readonly ICommercialUsageStore _usage;

    public TenantEntitlementProjectionStore(ErpDbContext db, ICommercialUsageStore usage)
    {
        _db = db;
        _usage = usage;
    }

    public Task<TenantEntitlementProjection?> GetAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        _db.TenantEntitlementProjections.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken);

    public async Task<EntitlementPublishOutcome> PublishAsync(
        TenantEntitlementProjection candidate,
        CancellationToken cancellationToken = default
    )
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await _usage.AcquireTenantLockAsync(candidate.TenantId, cancellationToken);
            var current = await LockAsync(candidate.TenantId, cancellationToken);
            if (current is null)
            {
                if (await RejectBelowUsageAsync(tx, candidate, null, cancellationToken) is { } initialRejection)
                    return initialRejection;

                var inserted = await InsertAsync(candidate, cancellationToken);
                if (inserted == 1)
                {
                    await RecordChangeAsync(TenantEntitlementProjectionChange.Record(candidate, null, null), cancellationToken);
                    await tx.CommitAsync(cancellationToken);
                    return new EntitlementPublishOutcome(EntitlementPublishOutcomeKind.Applied, candidate, true);
                }

                // Otra publicación creó la fila entre la lectura y la inserción: se clasifica contra ella.
                current = await LockAsync(candidate.TenantId, cancellationToken)
                    ?? throw new InvalidOperationException("La proyección concurrente no es visible tras el conflicto.");
            }

            if (candidate.Version < current.Version)
            {
                await tx.CommitAsync(cancellationToken);
                return new EntitlementPublishOutcome(EntitlementPublishOutcomeKind.Stale, current, false);
            }

            if (candidate.Version == current.Version)
            {
                await tx.CommitAsync(cancellationToken);
                var same = string.Equals(candidate.ContentHash, current.ContentHash, StringComparison.Ordinal);
                return new EntitlementPublishOutcome(
                    same ? EntitlementPublishOutcomeKind.Duplicate : EntitlementPublishOutcomeKind.Conflict,
                    current,
                    false
                );
            }

            if (await RejectBelowUsageAsync(tx, candidate, current, cancellationToken) is { } rejection)
                return rejection;

            var historical = current
                .HistoricalCapabilities.Concat(current.Capabilities)
                .Concat(candidate.Capabilities)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToArray();
            var applied = TenantEntitlementProjection.Create(
                candidate.TenantId,
                candidate.Version,
                candidate.CatalogContractVersion,
                candidate.CatalogFingerprint,
                candidate.CommercialStatus,
                candidate.Capabilities,
                historical,
                candidate.Limits,
                candidate.IssuedAtUtc,
                candidate.ExpiresAtUtc,
                candidate.ReceivedAtUtc,
                candidate.ContentHash,
                candidate.EntitlementHash,
                candidate.PublishedByClientId,
                candidate.PublishedByActorId,
                candidate.CorrelationId
            );

            var updated = await UpdateAsync(applied, cancellationToken);
            if (updated != 1)
                throw new InvalidOperationException("La guarda de versión rechazó una proyección bloqueada.");

            var changed = !string.Equals(current.EntitlementHash, applied.EntitlementHash, StringComparison.Ordinal);
            if (changed)
                await RecordChangeAsync(
                    TenantEntitlementProjectionChange.Record(applied, current.Version, current.EntitlementHash),
                    cancellationToken
                );

            await tx.CommitAsync(cancellationToken);
            return new EntitlementPublishOutcome(EntitlementPublishOutcomeKind.Applied, applied, changed);
        });
    }

    // F4-A — consumo real leído bajo el bloqueo por tenant (sin caché): ningún límite por debajo. Con
    // algún límite inferior se revierte (nada aplicado) y se informa la proyección vigente.
    private async Task<EntitlementPublishOutcome?> RejectBelowUsageAsync(
        IDbContextTransaction tx,
        TenantEntitlementProjection candidate,
        TenantEntitlementProjection? current,
        CancellationToken ct
    )
    {
        var violations = (await _usage.CountAsync(candidate.TenantId, ct)).ViolationsOf(candidate.Limits);
        if (violations.Count == 0)
            return null;
        await tx.RollbackAsync(ct);
        return new EntitlementPublishOutcome(EntitlementPublishOutcomeKind.LimitBelowUsage, current, false, violations);
    }

    // Sin operadores LINQ encima: EF ejecuta la sentencia tal cual (sin envolverla en una subconsulta).
    private async Task<TenantEntitlementProjection?> LockAsync(Guid tenantId, CancellationToken ct) =>
        (
            await _db.TenantEntitlementProjections
                .FromSqlInterpolated($"SELECT * FROM tenant_entitlement_projections WHERE tenant_id = {tenantId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync(ct)
        ).SingleOrDefault();

    private Task<int> InsertAsync(TenantEntitlementProjection p, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_entitlement_projections (
                tenant_id, version, catalog_contract_version, catalog_fingerprint, commercial_status,
                capabilities, historical_capabilities, max_companies, max_users, max_branches, max_warehouses,
                issued_at_utc, expires_at_utc, received_at_utc,
                content_hash, entitlement_hash, published_by_client_id, published_by_actor_id, correlation_id)
            VALUES (
                {p.TenantId}, {p.Version}, {p.CatalogContractVersion}, {p.CatalogFingerprint},
                {p.CommercialStatus.ToString()}, {p.Capabilities}, {p.HistoricalCapabilities},
                {p.MaxCompanies}, {p.MaxUsers}, {p.MaxBranches}, {p.MaxWarehouses}, {p.IssuedAtUtc},
                {p.ExpiresAtUtc}, {p.ReceivedAtUtc}, {p.ContentHash}, {p.EntitlementHash},
                {p.PublishedByClientId}, {p.PublishedByActorId}, {p.CorrelationId})
            ON CONFLICT (tenant_id) DO NOTHING
            """,
            ct
        );

    private Task<int> UpdateAsync(TenantEntitlementProjection p, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE tenant_entitlement_projections SET
                version = {p.Version},
                catalog_contract_version = {p.CatalogContractVersion},
                catalog_fingerprint = {p.CatalogFingerprint},
                commercial_status = {p.CommercialStatus.ToString()},
                capabilities = {p.Capabilities},
                historical_capabilities = {p.HistoricalCapabilities},
                max_companies = {p.MaxCompanies},
                max_users = {p.MaxUsers},
                max_branches = {p.MaxBranches},
                max_warehouses = {p.MaxWarehouses},
                issued_at_utc = {p.IssuedAtUtc},
                expires_at_utc = {p.ExpiresAtUtc},
                received_at_utc = {p.ReceivedAtUtc},
                content_hash = {p.ContentHash},
                entitlement_hash = {p.EntitlementHash},
                published_by_client_id = {p.PublishedByClientId},
                published_by_actor_id = {p.PublishedByActorId},
                correlation_id = {p.CorrelationId}
            WHERE tenant_id = {p.TenantId} AND version < {p.Version}
            """,
            ct
        );

    private Task<int> RecordChangeAsync(TenantEntitlementProjectionChange c, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_entitlement_projection_changes (
                id, tenant_id, version, previous_version, commercial_status, capabilities,
                max_companies, max_users, max_branches, max_warehouses,
                previous_entitlement_hash, entitlement_hash, content_hash, issued_at_utc, expires_at_utc,
                received_at_utc, published_by_client_id, published_by_actor_id, correlation_id)
            VALUES (
                {c.Id}, {c.TenantId}, {c.Version}, {c.PreviousVersion}, {c.CommercialStatus.ToString()},
                {c.Capabilities}, {c.MaxCompanies}, {c.MaxUsers}, {c.MaxBranches}, {c.MaxWarehouses},
                {c.PreviousEntitlementHash}, {c.EntitlementHash}, {c.ContentHash},
                {c.IssuedAtUtc}, {c.ExpiresAtUtc}, {c.ReceivedAtUtc}, {c.PublishedByClientId},
                {c.PublishedByActorId}, {c.CorrelationId})
            """,
            ct
        );
}
