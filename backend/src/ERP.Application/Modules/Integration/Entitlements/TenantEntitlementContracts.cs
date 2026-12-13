using ERP.Domain.CommercialEntitlements;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 — proyección de derechos comerciales efectivos que Platform publica para un tenant
/// (<c>PUT /api/integration/v1/tenants/{tenantId}/entitlements</c>). Fechas UTC con sufijo <c>Z</c>
/// (ADR-034). <see cref="CommercialStatus"/>: <c>active</c>, <c>restricted</c> o <c>suspended</c>.
/// <see cref="Capabilities"/>: solo claves comerciales del catálogo, con sus dependencias obligatorias
/// comerciales. <see cref="Limits"/> (F4-A): los cuatro límites cuantitativos, obligatorios. Sin datos
/// de planes, precios o renovaciones.
/// </summary>
public sealed record TenantEntitlementsPublishRequest(
    long Version,
    string CatalogContractVersion,
    string CatalogFingerprint,
    string CommercialStatus,
    IReadOnlyList<string> Capabilities,
    DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc,
    TenantEntitlementLimitsDto? Limits = null
);

/// <summary>
/// ZH-PLATFORM-F4-A — límites comerciales por recurso. Cada uno: entero no negativo o
/// <c>"unlimited"</c> (ilimitado explícito). Los cuatro son obligatorios al publicar: un campo omitido o
/// <c>null</c> se rechaza (<c>missing_limit:{recurso}</c>), nunca se interpreta como ilimitado.
/// </summary>
public sealed record TenantEntitlementLimitsDto(
    CommercialLimitValue? Companies,
    CommercialLimitValue? Users,
    CommercialLimitValue? Branches,
    CommercialLimitValue? Warehouses
)
{
    public CommercialLimitValue? For(CommercialResource resource) =>
        resource switch
        {
            CommercialResource.Companies => Companies,
            CommercialResource.Users => Users,
            CommercialResource.Branches => Branches,
            CommercialResource.Warehouses => Warehouses,
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, null),
        };

    public static TenantEntitlementLimitsDto From(CommercialLimits limits) =>
        new(
            CommercialLimitValue.FromDomain(limits.Companies),
            CommercialLimitValue.FromDomain(limits.Users),
            CommercialLimitValue.FromDomain(limits.Branches),
            CommercialLimitValue.FromDomain(limits.Warehouses)
        );
}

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
    TenantEntitlementLimitsDto? Limits,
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

    /// <summary>F4-A — versión nueva con algún límite inferior al consumo real: no se aplica nada.</summary>
    LimitBelowUsage = 5,
}

/// <summary>
/// <see cref="Current"/> es la proyección vigente tras la operación; <c>null</c> solo cuando el tenant
/// no tenía ninguna y la publicación se rechazó (<see cref="EntitlementPublishOutcomeKind.LimitBelowUsage"/>).
/// <see cref="Violations"/>: recursos cuyo límite publicado es inferior al consumo real.
/// </summary>
public sealed record EntitlementPublishOutcome(
    EntitlementPublishOutcomeKind Kind,
    TenantEntitlementProjection? Current,
    bool EntitlementsChanged,
    IReadOnlyList<CommercialUsageViolation>? Violations = null
);

/// <summary>F4-A — límite publicado inferior al consumo real de un recurso.</summary>
public sealed record CommercialUsageViolation(CommercialResource Resource, int Limit, int Used);

/// <summary>F4-A — consumo real de los recursos con límite comercial de un tenant.</summary>
public sealed record CommercialUsage(int Companies, int Users, int Branches, int Warehouses)
{
    public int For(CommercialResource resource) =>
        resource switch
        {
            CommercialResource.Companies => Companies,
            CommercialResource.Users => Users,
            CommercialResource.Branches => Branches,
            CommercialResource.Warehouses => Warehouses,
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, null),
        };

    /// <summary>Recursos cuyo límite (no ilimitado) es inferior a este consumo.</summary>
    public IReadOnlyList<CommercialUsageViolation> ViolationsOf(CommercialLimits limits) =>
        CommercialLimits
            .Resources.Where(r => limits.For(r) is { } limit && limit < For(r))
            .Select(r => new CommercialUsageViolation(r, limits.For(r)!.Value, For(r)))
            .ToList();
}

/// <summary>
/// ZH-PLATFORM-F4-A — persistencia y bloqueo del control cuantitativo (Infrastructure, PostgreSQL). Toda
/// lectura destinada a autorizar un incremento se hace tras <see cref="AcquireTenantLockAsync"/> y dentro
/// de la transacción que confirma la escritura: el bloqueo es el mismo
/// <c>pg_advisory_xact_lock</c> por tenant de <c>AcquireDefaultProvisioningLockAsync</c> (reentrante en
/// la misma transacción), de modo que la publicación de límites, el aprovisionamiento y cada incremento
/// del mismo tenant se serializan; tenants distintos no se bloquean entre sí.
/// </summary>
public interface ICommercialUsageStore
{
    /// <summary>Bloqueo por tenant; exige una transacción activa (lo libera el commit o el rollback).</summary>
    Task AcquireTenantLockAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Proyección persistente (PostgreSQL, sin caché).</summary>
    Task<TenantEntitlementProjection?> GetProjectionAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Consumo real de los cuatro recursos (incluye lo ya escrito en la transacción actual).</summary>
    Task<CommercialUsage> CountAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// ¿Una membresía activa nueva de <paramref name="userId"/> en el tenant incrementaría el consumo de
    /// usuarios? No, si la identidad es global (rol global activo), técnica (actor de un cliente de
    /// integración) o ya tiene otra membresía activa en el tenant.
    /// </summary>
    Task<bool> WouldConsumeUserSeatAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// ZH-PLATFORM-F3 — almacén de la proyección local (Infrastructure, PostgreSQL). <see cref="PublishAsync"/>
/// es atómico y monotónico: bloquea la fila del tenant, clasifica (antigua, idéntica, conflicto o nueva),
/// aplica con una guarda de versión, acumula las capacidades históricas y registra el cambio efectivo en
/// el historial dentro de la misma transacción. F4-A: antes toma el bloqueo por tenant de
/// <see cref="ICommercialUsageStore"/> y rechaza una versión nueva cuyo límite sea inferior al consumo
/// real (<see cref="EntitlementPublishOutcomeKind.LimitBelowUsage"/>), sin aplicar nada.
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
