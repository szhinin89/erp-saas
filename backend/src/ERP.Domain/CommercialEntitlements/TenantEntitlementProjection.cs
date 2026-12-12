namespace ERP.Domain.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — estado comercial publicado por ZH Platform para un tenant (D11, F0-D04). El ERP no
/// lo calcula: solo distingue lo que necesita para aplicar el techo comercial.
/// </summary>
public enum CommercialStatus
{
    /// <summary>Acceso conforme a las capacidades publicadas (incluye prueba y gracia por impago).</summary>
    Active = 1,

    /// <summary>Sin nuevas operaciones comerciales: consulta, exportación, continuidad y correcciones.</summary>
    Restricted = 2,

    /// <summary>Suspensión comercial expresa: mismo alcance mínimo que Restricted; nunca la suaviza la contingencia.</summary>
    Suspended = 3,
}

/// <summary>
/// ZH-PLATFORM-F3 — última proyección técnica válida de derechos comerciales de un tenant
/// (F0-D02, D15). Una fila por tenant; la escritura es atómica y monotónica por <see cref="Version"/>
/// (la realiza el almacén de Infrastructure con una sola sentencia condicionada). No modela planes,
/// precios, complementos ni renovaciones: solo capacidades efectivas, estado y vigencia.
/// <see cref="HistoricalCapabilities"/> acumula toda capacidad comercial publicada alguna vez para el
/// tenant: habilita la consulta histórica de una capacidad que dejó de contratarse (decisión B).
/// </summary>
public sealed class TenantEntitlementProjection
{
    public Guid TenantId { get; private set; }
    public long Version { get; private set; }
    public string CatalogContractVersion { get; private set; } = null!;
    public string CatalogFingerprint { get; private set; } = null!;
    public CommercialStatus CommercialStatus { get; private set; }
    public string[] Capabilities { get; private set; } = [];
    public string[] HistoricalCapabilities { get; private set; } = [];
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public string ContentHash { get; private set; } = null!;
    public string EntitlementHash { get; private set; } = null!;
    public string PublishedByClientId { get; private set; } = null!;
    public Guid PublishedByActorId { get; private set; }
    public string? CorrelationId { get; private set; }

    private TenantEntitlementProjection() { }

    public static TenantEntitlementProjection Create(
        Guid tenantId,
        long version,
        string catalogContractVersion,
        string catalogFingerprint,
        CommercialStatus commercialStatus,
        string[] capabilities,
        string[] historicalCapabilities,
        DateTime issuedAtUtc,
        DateTime expiresAtUtc,
        DateTime receivedAtUtc,
        string contentHash,
        string entitlementHash,
        string publishedByClientId,
        Guid publishedByActorId,
        string? correlationId
    ) =>
        new()
        {
            TenantId = tenantId,
            Version = version,
            CatalogContractVersion = catalogContractVersion,
            CatalogFingerprint = catalogFingerprint,
            CommercialStatus = commercialStatus,
            Capabilities = capabilities,
            HistoricalCapabilities = historicalCapabilities,
            IssuedAtUtc = issuedAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            ReceivedAtUtc = receivedAtUtc,
            ContentHash = contentHash,
            EntitlementHash = entitlementHash,
            PublishedByClientId = publishedByClientId,
            PublishedByActorId = publishedByActorId,
            CorrelationId = correlationId,
        };
}

/// <summary>
/// ZH-PLATFORM-F3 — historial inmutable (solo inserción) de los cambios efectivos de derechos de un
/// tenant: una fila por publicación aplicada cuyo estado o capacidades difieren de la anterior. Las
/// renovaciones que solo amplían la vigencia no generan fila (quedan en la auditoría estructurada).
/// </summary>
public sealed class TenantEntitlementProjectionChange
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public long Version { get; private set; }
    public long? PreviousVersion { get; private set; }
    public CommercialStatus CommercialStatus { get; private set; }
    public string[] Capabilities { get; private set; } = [];
    public string? PreviousEntitlementHash { get; private set; }
    public string EntitlementHash { get; private set; } = null!;
    public string ContentHash { get; private set; } = null!;
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public string PublishedByClientId { get; private set; } = null!;
    public Guid PublishedByActorId { get; private set; }
    public string? CorrelationId { get; private set; }

    private TenantEntitlementProjectionChange() { }

    public static TenantEntitlementProjectionChange Record(
        TenantEntitlementProjection applied,
        long? previousVersion,
        string? previousEntitlementHash
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = applied.TenantId,
            Version = applied.Version,
            PreviousVersion = previousVersion,
            CommercialStatus = applied.CommercialStatus,
            Capabilities = applied.Capabilities,
            PreviousEntitlementHash = previousEntitlementHash,
            EntitlementHash = applied.EntitlementHash,
            ContentHash = applied.ContentHash,
            IssuedAtUtc = applied.IssuedAtUtc,
            ExpiresAtUtc = applied.ExpiresAtUtc,
            ReceivedAtUtc = applied.ReceivedAtUtc,
            PublishedByClientId = applied.PublishedByClientId,
            PublishedByActorId = applied.PublishedByActorId,
            CorrelationId = applied.CorrelationId,
        };
}
