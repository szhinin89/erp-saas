using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel.Capabilities;

namespace ERP.Application.Modules.Integration;

/// <summary>ZH-PLATFORM-F3 — estado comercial efectivo de un tenant en un instante.</summary>
public enum CommercialAccessState
{
    /// <summary>Standalone o tenant comercialmente exento: sin techo comercial.</summary>
    Unrestricted = 0,

    /// <summary>Proyección vigente con estado Active.</summary>
    Active = 1,

    /// <summary>Proyección vencida dentro de la contingencia técnica: conserva los derechos publicados.</summary>
    Contingency = 2,

    /// <summary>Restricción comercial expresa (Restricted).</summary>
    Restricted = 3,

    /// <summary>Suspensión comercial expresa: nunca la suaviza la contingencia ni el vencimiento.</summary>
    Suspended = 4,

    /// <summary>Proyección vencida y contingencia agotada: se trata como Restricted.</summary>
    Expired = 5,

    /// <summary>ManagedSaaS sin proyección: ningún derecho comercial; solo política mínima.</summary>
    Missing = 6,
}

/// <summary>
/// ZH-PLATFORM-F3 — acceso a una capacidad: <see cref="Full"/> (contratada y tenant operativo),
/// <see cref="Limited"/> (consulta histórica, continuidad y correcciones vinculadas: capacidad que dejó
/// de contratarse, o contratada con el tenant restringido, suspendido o vencido) o <see cref="None"/>.
/// Dependencias operativas y procesos internos son siempre <see cref="Full"/>.
/// </summary>
public enum CapabilityAccess
{
    None = 0,
    Limited = 1,
    Full = 2,
}

/// <summary>
/// ZH-PLATFORM-F3 — derechos comerciales efectivos de un tenant, evaluados en un instante. Inmutable.
/// </summary>
public sealed class CommercialEntitlementSnapshot
{
    public static readonly CommercialEntitlementSnapshot Unrestricted = new(
        CommercialAccessState.Unrestricted,
        null,
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal),
        null,
        null
    );

    public static readonly CommercialEntitlementSnapshot Missing = new(
        CommercialAccessState.Missing,
        null,
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal),
        null,
        null
    );

    public CommercialEntitlementSnapshot(
        CommercialAccessState state,
        long? version,
        IReadOnlySet<string> contracted,
        IReadOnlySet<string> historical,
        DateTime? expiresAtUtc,
        DateTime? contingencyUntilUtc,
        CommercialLimits? limits = null
    )
    {
        Limits = limits;
        State = state;
        Version = version;
        Contracted = contracted;
        Historical = historical;
        ExpiresAtUtc = expiresAtUtc;
        ContingencyUntilUtc = contingencyUntilUtc;
    }

    public CommercialAccessState State { get; }
    public long? Version { get; }

    /// <summary>Capacidades comerciales de la última proyección aplicada.</summary>
    public IReadOnlySet<string> Contracted { get; }

    /// <summary>Capacidades comerciales publicadas alguna vez (incluye las vigentes).</summary>
    public IReadOnlySet<string> Historical { get; }

    public DateTime? ExpiresAtUtc { get; }
    public DateTime? ContingencyUntilUtc { get; }

    /// <summary>
    /// F4-A — límites cuantitativos de la proyección (<c>null</c> sin proyección o sin techo comercial).
    /// Solo informativos: un incremento se autoriza SIEMPRE con la proyección persistente leída bajo el
    /// bloqueo por tenant (<c>CommercialLimitGuard</c>), nunca con este snapshot cacheado.
    /// </summary>
    public CommercialLimits? Limits { get; }

    public bool IsUnrestricted => State == CommercialAccessState.Unrestricted;

    /// <summary>¿Admite nuevas operaciones comerciales (capacidades contratadas en acceso completo)?</summary>
    public bool AllowsNewOperations =>
        State is CommercialAccessState.Unrestricted or CommercialAccessState.Active or CommercialAccessState.Contingency;

    /// <summary>Clave estable del estado efectivo (cachés derivadas, p. ej. el menú).</summary>
    public string CacheToken => $"{State}:{Version?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}";

    /// <summary>Nombre estable del estado en los contratos (sesión e integración).</summary>
    public static string StateName(CommercialAccessState state) =>
        state switch
        {
            CommercialAccessState.Unrestricted => "unrestricted",
            CommercialAccessState.Active => "active",
            CommercialAccessState.Contingency => "contingency",
            CommercialAccessState.Restricted => "restricted",
            CommercialAccessState.Suspended => "suspended",
            CommercialAccessState.Expired => "expired",
            CommercialAccessState.Missing => "missing",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };

    public CapabilityAccess AccessFor(CapabilityDefinition capability)
    {
        if (IsUnrestricted || capability.Kind != CapabilityKind.Commercial)
            return CapabilityAccess.Full;
        if (Contracted.Contains(capability.Key))
            return AllowsNewOperations ? CapabilityAccess.Full : CapabilityAccess.Limited;
        return Historical.Contains(capability.Key) ? CapabilityAccess.Limited : CapabilityAccess.None;
    }

    /// <summary>
    /// Evalúa una proyección almacenada en <paramref name="nowUtc"/> (F0-D04, decisión E): vigente →
    /// su estado; vencida dentro de la contingencia → mismos derechos (<see cref="CommercialAccessState.Contingency"/>);
    /// contingencia agotada → <see cref="CommercialAccessState.Expired"/> (alcance de Restricted). Un
    /// estado expreso Restricted/Suspended nunca se suaviza: prevalece siempre el más restrictivo.
    /// </summary>
    public static CommercialEntitlementSnapshot Evaluate(
        TenantEntitlementProjection? projection,
        DateTime nowUtc,
        TimeSpan contingency
    )
    {
        if (projection is null)
            return Missing;

        var contingencyUntil = projection.ExpiresAtUtc + contingency;
        var state = projection.CommercialStatus switch
        {
            CommercialStatus.Suspended => CommercialAccessState.Suspended,
            CommercialStatus.Restricted => CommercialAccessState.Restricted,
            _ when nowUtc <= projection.ExpiresAtUtc => CommercialAccessState.Active,
            _ when nowUtc <= contingencyUntil => CommercialAccessState.Contingency,
            _ => CommercialAccessState.Expired,
        };

        return new CommercialEntitlementSnapshot(
            state,
            projection.Version,
            projection.Capabilities.ToHashSet(StringComparer.Ordinal),
            projection.HistoricalCapabilities.Concat(projection.Capabilities).ToHashSet(StringComparer.Ordinal),
            projection.ExpiresAtUtc,
            contingencyUntil,
            projection.Limits
        );
    }
}
