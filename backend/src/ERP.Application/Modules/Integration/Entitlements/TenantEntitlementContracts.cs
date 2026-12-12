using ERP.Domain.CommercialEntitlements;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 — proyección de derechos comerciales efectivos que Platform publica para un tenant
/// (<c>PUT /api/integration/v1/tenants/{tenantId}/entitlements</c>). Fechas UTC con sufijo <c>Z</c>
/// (ADR-034). <see cref="CommercialStatus"/>: <c>active</c>, <c>restricted</c> o <c>suspended</c>.
/// <see cref="Capabilities"/>: solo claves comerciales del catálogo, con sus dependencias obligatorias
/// comerciales. Sin límites cuantitativos (F4) ni datos de planes, precios o renovaciones.
/// </summary>
public sealed record TenantEntitlementsPublishRequest(
    long Version,
    string CatalogContractVersion,
    string CatalogFingerprint,
    string CommercialStatus,
    IReadOnlyList<string> Capabilities,
    DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc
);

/// <summary>Resultado de una publicación: <c>applied</c> (versión nueva) o <c>duplicate</c> (reintento idéntico).</summary>
public sealed record TenantEntitlementsPublishResultDto(
    string Outcome,
    long Version,
    string ContentHash,
    TenantEntitlementsStatusDto Status
);

/// <summary>
/// Estado de la proyección de un tenant y su evaluación en el instante de la consulta.
/// <see cref="EffectiveState"/>: <c>active</c>, <c>contingency</c>, <c>restricted</c>, <c>suspended</c>,
/// <c>expired</c>, <c>missing</c> o <c>unrestricted</c> (Standalone o tenant exento).
/// </summary>
public sealed record TenantEntitlementsStatusDto(
    Guid TenantId,
    string DeploymentMode,
    bool CommerciallyExempt,
    bool HasProjection,
    long? Version,
    string? CommercialStatus,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> HistoricalCapabilities,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? ContingencyUntilUtc,
    DateTime? ReceivedAtUtc,
    string EffectiveState,
    string? ContentHash,
    string? CatalogContractVersion,
    string? CatalogFingerprint,
    bool? CatalogFingerprintMatches
);

/// <summary>Resultado atómico del almacén al publicar.</summary>
public enum EntitlementPublishOutcomeKind
{
    Applied = 1,
    Duplicate = 2,
    Stale = 3,
    Conflict = 4,
}

public sealed record EntitlementPublishOutcome(
    EntitlementPublishOutcomeKind Kind,
    TenantEntitlementProjection Current,
    bool EntitlementsChanged
);

/// <summary>
/// ZH-PLATFORM-F3 — almacén de la proyección local (Infrastructure, PostgreSQL). <see cref="PublishAsync"/>
/// es atómico y monotónico: bloquea la fila del tenant, clasifica (antigua, idéntica, conflicto o nueva),
/// aplica con una guarda de versión, acumula las capacidades históricas y registra el cambio efectivo en
/// el historial dentro de la misma transacción.
/// </summary>
public interface ITenantEntitlementProjectionStore
{
    Task<TenantEntitlementProjection?> GetAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<EntitlementPublishOutcome> PublishAsync(
        TenantEntitlementProjection candidate,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// ZH-PLATFORM-F3 — modalidad de despliegue efectiva del proceso (resuelta al arrancar a partir de la
/// configuración protegida y de la marca persistente) y política de vigencia comercial.
/// </summary>
public interface IDeploymentModeProvider
{
    DeploymentMode Mode { get; }

    /// <summary>Contingencia técnica tras el vencimiento de una proyección (0–168 h; 72 h por defecto).</summary>
    TimeSpan Contingency { get; }

    /// <summary>Tenants propios de ZH comercialmente exentos (subconjunto de los protegidos de integración).</summary>
    IReadOnlySet<Guid> ExemptTenantIds { get; }
}
