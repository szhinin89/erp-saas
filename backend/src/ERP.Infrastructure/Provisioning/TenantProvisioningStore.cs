using ERP.Application.Modules.Integration.Provisioning;
using ERP.Domain.Provisioning;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Provisioning;

/// <summary>
/// ZH-PLATFORM-F4-B — almacén PostgreSQL del aprovisionamiento automatizado. Todo por SQL parametrizado
/// sobre la conexión (y la transacción, si existe) del <see cref="ErpDbContext"/> de la petición: las
/// filas no son entidades de tenant ni pasan por interceptores, filtros o el tracker.
/// <list type="bullet">
/// <item>Unicidad e idempotencia: <c>(client_id, idempotency_key)</c> único; registro con
/// <c>ON CONFLICT DO NOTHING</c>.</item>
/// <item>Serialización: <c>SELECT … FOR UPDATE</c> de la fila (orden de bloqueos: aprovisionamiento →
/// bloqueo comercial por tenant → proyección/invitación).</item>
/// <item>Invitaciones: hash único y como mucho una viva por aprovisionamiento (índice parcial); el
/// consumo es un <c>UPDATE</c> condicional que solo una llamada concurrente puede ganar.</item>
/// </list>
/// </summary>
public sealed class TenantProvisioningStore : ITenantProvisioningStore
{
    private readonly ErpDbContext _db;

    public TenantProvisioningStore(ErpDbContext db) => _db = db;

    public Task<TenantProvisioning?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.TenantProvisionings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<TenantProvisioning?> FindByKeyAsync(
        string clientId,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default
    ) =>
        _db.TenantProvisionings.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ClientId == clientId && p.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<bool> TryRegisterAsync(TenantProvisioning p, CancellationToken cancellationToken = default) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_provisionings (
                id, client_id, idempotency_key, request_hash, stage, attempt_count,
                created_by_actor_id, correlation_id, created_at_utc, updated_at_utc)
            VALUES (
                {p.Id}, {p.ClientId}, {p.IdempotencyKey}, {p.RequestHash}, {p.Stage.ToString()}, {p.AttemptCount},
                {p.CreatedByActorId}, {p.CorrelationId}, {p.CreatedAtUtc}, {p.UpdatedAtUtc})
            ON CONFLICT (client_id, idempotency_key) DO NOTHING
            """,
            cancellationToken
        ) == 1;

    // Sin operadores LINQ encima: EF ejecuta la sentencia tal cual (sin envolverla en una subconsulta).
    public async Task<TenantProvisioning?> LockAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("El bloqueo del aprovisionamiento exige una transacción.");
        return (
            await _db.TenantProvisionings
                .FromSqlInterpolated($"SELECT * FROM tenant_provisionings WHERE id = {id} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync(cancellationToken)
        ).SingleOrDefault();
    }

    public async Task SaveStageAsync(TenantProvisioning p, CancellationToken cancellationToken = default)
    {
        var updated = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE tenant_provisionings SET
                stage = {p.Stage.ToString()},
                tenant_id = {p.TenantId},
                company_id = {p.CompanyId},
                administrator_user_id = {p.AdministratorUserId},
                last_failure_code = {p.LastFailureCode},
                last_failure_at_utc = {p.LastFailureAtUtc},
                credentials_established_at_utc = {p.CredentialsEstablishedAtUtc},
                activated_at_utc = {p.ActivatedAtUtc},
                updated_at_utc = {p.UpdatedAtUtc}
            WHERE id = {p.Id}
            """,
            cancellationToken
        );
        if (updated != 1)
            throw new InvalidOperationException("No se pudo confirmar la etapa del aprovisionamiento.");
    }

    public Task RecordFailureAsync(Guid id, string failureCode, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE tenant_provisionings SET
                last_failure_code = {Truncate(failureCode)}, last_failure_at_utc = {nowUtc}, updated_at_utc = {nowUtc}
            WHERE id = {id}
            """,
            cancellationToken
        );

    public Task RecordAttemptAsync(Guid id, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE tenant_provisionings SET attempt_count = attempt_count + 1, updated_at_utc = {nowUtc} WHERE id = {id}",
            cancellationToken
        );

    public Task<bool> HasPendingForTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        _db.TenantProvisionings.AsNoTracking()
            .AnyAsync(p => p.TenantId == tenantId && p.Stage != TenantProvisioningStage.Activated, cancellationToken);

    public Task AppendEventAsync(TenantProvisioningEvent e, CancellationToken cancellationToken = default) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_provisioning_events (
                id, provisioning_id, event_type, stage, outcome, reason, actor_kind, actor_id, client_id,
                tenant_id, company_id, correlation_id, occurred_at_utc)
            VALUES (
                {e.Id}, {e.ProvisioningId}, {e.EventType}, {e.Stage.ToString()}, {e.Outcome}, {e.Reason},
                {e.ActorKind}, {e.ActorId}, {e.ClientId}, {e.TenantId}, {e.CompanyId}, {e.CorrelationId},
                {e.OccurredAtUtc})
            """,
            cancellationToken
        );

    public async Task<TenantProvisioningInvitation?> GetLatestInvitationAsync(
        Guid provisioningId,
        CancellationToken cancellationToken = default
    ) =>
        await _db.TenantProvisioningInvitations.AsNoTracking()
            .Where(i => i.ProvisioningId == provisioningId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .ThenByDescending(i => i.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<TenantProvisioningInvitation?> FindInvitationByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default
    ) =>
        _db.TenantProvisioningInvitations.AsNoTracking()
            .SingleOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

    public Task<int> RevokeLiveInvitationsAsync(Guid provisioningId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE tenant_provisioning_invitations SET revoked_at_utc = {nowUtc}
            WHERE provisioning_id = {provisioningId} AND consumed_at_utc IS NULL AND revoked_at_utc IS NULL
            """,
            cancellationToken
        );

    public Task AddInvitationAsync(TenantProvisioningInvitation i, CancellationToken cancellationToken = default) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_provisioning_invitations (
                id, provisioning_id, user_id, token_hash, created_at_utc, expires_at_utc,
                issued_by_client_id, issued_by_actor_id)
            VALUES (
                {i.Id}, {i.ProvisioningId}, {i.UserId}, {i.TokenHash}, {i.CreatedAtUtc}, {i.ExpiresAtUtc},
                {i.IssuedByClientId}, {i.IssuedByActorId})
            """,
            cancellationToken
        );

    public async Task<bool> TryConsumeInvitationAsync(Guid invitationId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE tenant_provisioning_invitations SET consumed_at_utc = {nowUtc}
            WHERE id = {invitationId} AND consumed_at_utc IS NULL AND revoked_at_utc IS NULL
              AND expires_at_utc > {nowUtc}
            """,
            cancellationToken
        ) == 1;

    private static string Truncate(string value) => value.Length > 200 ? value[..200] : value;
}
