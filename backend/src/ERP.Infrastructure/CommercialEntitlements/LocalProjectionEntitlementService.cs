using ERP.Application.Access.Caching;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.CommercialEntitlements;
using ERP.Infrastructure.Access.Caching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace ERP.Infrastructure.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — implementación de <see cref="IExternalEntitlementService"/> sobre la proyección
/// LOCAL (nunca consulta a Platform). Standalone y tenants comercialmente exentos: sin restricciones y
/// sin leer datos.
/// <para>
/// Caché: la proyección del tenant se guarda en memoria del proceso junto con la versión de su alcance
/// <c>entitlements:{tenant}</c> en <see cref="PermissionsCacheVersionStore"/> (Redis entre instancias;
/// en memoria con instancia única). Cada lectura consulta esa versión (una operación atómica): con una
/// invalidación en curso, una versión distinta o un fallo al leerla, la proyección se lee de PostgreSQL
/// (fuente persistente) y no se reutiliza la caché. Así, aunque falle la confirmación de la invalidación
/// tras el commit (la marca de la fase Begin persiste hasta 15 min), ninguna instancia sirve una
/// proyección revocada; el TTL de 60 s es solo un límite adicional, no el mecanismo de revocación.
/// El estado (vigente, contingencia, vencido) se evalúa con el reloj en cada lectura: la caché nunca
/// prolonga una vigencia.
/// </para>
/// </summary>
public sealed class LocalProjectionEntitlementService : IExternalEntitlementService
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ContingencyLogInterval = TimeSpan.FromHours(1);

    private readonly IDeploymentModeProvider _mode;
    private readonly ITenantEntitlementProjectionStore _store;
    private readonly PermissionsCacheVersionStore _versions;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public LocalProjectionEntitlementService(
        IDeploymentModeProvider mode,
        ITenantEntitlementProjectionStore store,
        PermissionsCacheVersionStore versions,
        IMemoryCache cache,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    )
    {
        _mode = mode;
        _store = store;
        _versions = versions;
        _cache = cache;
        _clock = clock;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    )
    {
        // Tenant global (AdminGlobalCore sin empresa) y Standalone: sin techo comercial.
        if (_mode.Mode != DeploymentMode.ManagedSaaS || tenantId == Guid.Empty || _mode.ExemptTenantIds.Contains(tenantId))
            return CommercialEntitlementSnapshot.Unrestricted;

        var projection = await LoadAsync(tenantId, cancellationToken);
        var now = _clock.GetUtcNow().UtcDateTime;
        var snapshot = CommercialEntitlementSnapshot.Evaluate(projection, now, _mode.Contingency);
        if (snapshot.State == CommercialAccessState.Contingency && projection is not null)
            LogContingency(tenantId, projection);
        return snapshot;
    }

    private async Task<TenantEntitlementProjection?> LoadAsync(Guid tenantId, CancellationToken ct)
    {
        var scopeKey = PermissionsCacheScope.Entitlements(tenantId).Key;
        var cacheKey = $"commercial-entitlements:{tenantId:N}";

        long? version;
        try
        {
            var (pending, versions) = await _versions.ReadAsync([scopeKey]);
            version = pending ? null : versions[0];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin poder verificar la vigencia de la caché: fuente persistente.
            IntegrationAuditLog.EntitlementsCacheUnverified(_logger, tenantId, "version_store_unavailable");
            version = null;
        }

        if (version is { } current && _cache.TryGetValue(cacheKey, out CachedProjection? cached)
            && cached is not null && cached.Version == current)
            return cached.Projection;

        var projection = await _store.GetAsync(tenantId, ct);
        if (version is { } observed)
            _cache.Set(cacheKey, new CachedProjection(observed, projection), CacheTtl);
        else
            _cache.Remove(cacheKey);
        return projection;
    }

    private void LogContingency(Guid tenantId, TenantEntitlementProjection projection)
    {
        var key = $"commercial-entitlements:contingency-log:{tenantId:N}:{projection.Version}";
        if (_cache.TryGetValue(key, out _))
            return;
        _cache.Set(key, true, ContingencyLogInterval);
        IntegrationAuditLog.EntitlementsInContingency(
            _logger,
            tenantId,
            projection.Version,
            projection.ExpiresAtUtc,
            projection.ExpiresAtUtc + _mode.Contingency
        );
    }

    private sealed record CachedProjection(long Version, TenantEntitlementProjection? Projection);
}
