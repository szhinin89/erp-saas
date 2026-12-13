namespace ERP.Domain.FinancialIntegration;

/// <summary>Estado persistente de la correlación obligación externa ↔ factura ERP (ZH-PLATFORM-F5-B2).</summary>
public enum FinancialInvoiceCorrelationStatus
{
    /// <summary>Obligación registrada; sin borrador todavía.</summary>
    Received = 0,

    /// <summary>Borrador de venta creado y vinculado; autorización pendiente o reintentable.</summary>
    DraftCreated = 1,

    /// <summary>Factura autorizada internamente (el estado electrónico/SRI se lee en vivo del ERP).</summary>
    Authorized = 2,

    /// <summary>Último intento rechazado sin borrador: puede reenviarse con contenido corregido.</summary>
    Rejected = 3,
}

/// <summary>
/// ZH-PLATFORM-F5-B2 — correlación financiera propia del ERP entre una obligación externa de Platform y su
/// factura de venta. Única por <see cref="ExternalOperationId"/> en toda la instalación (nunca se duplica ni se
/// redirige a otra empresa emisora: F5-D03, F5-D06). Conserva el emisor y el contexto ORIGINALES, la
/// identidad técnica y operativa, la huella canónica de la solicitud, el borrador/factura, el estado y la
/// evidencia temporal. La identidad de la obligación no depende de versiones de credencial ni de secretos.
/// El arrendamiento (<see cref="LeaseId"/>/<see cref="LeaseExpiresAtUtc"/>) serializa el procesamiento sin
/// mantener transacciones abiertas durante la comunicación con el SRI. Sin borrado físico.
/// </summary>
public sealed class FinancialInvoiceCorrelation
{
    public const int ExternalOperationIdMaxLength = 100;

    public Guid Id { get; private set; }
    public string ExternalOperationId { get; private set; } = null!;
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid CashRegisterId { get; private set; }
    public Guid EmissionPointId { get; private set; }
    public string TechnicalClientId { get; private set; } = null!;
    public Guid TechnicalActorId { get; private set; }
    public Guid OperatorUserId { get; private set; }
    public string RequestFingerprint { get; private set; } = null!;
    public Guid? SalesInvoiceId { get; private set; }
    public FinancialInvoiceCorrelationStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastFailureCode { get; private set; }
    public DateTime? LastFailureAtUtc { get; private set; }
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    public DateTime? AuthorizedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private FinancialInvoiceCorrelation() { }

    public static FinancialInvoiceCorrelation Register(
        string externalOperationId,
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        Guid cashRegisterId,
        Guid emissionPointId,
        string technicalClientId,
        Guid technicalActorId,
        Guid operatorUserId,
        string requestFingerprint,
        Guid leaseId,
        DateTime leaseExpiresAtUtc,
        DateTime nowUtc
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ExternalOperationId = externalOperationId,
            TenantId = tenantId,
            CompanyId = companyId,
            BranchId = branchId,
            CashRegisterId = cashRegisterId,
            EmissionPointId = emissionPointId,
            TechnicalClientId = technicalClientId,
            TechnicalActorId = technicalActorId,
            OperatorUserId = operatorUserId,
            RequestFingerprint = requestFingerprint,
            Status = FinancialInvoiceCorrelationStatus.Received,
            AttemptCount = 1,
            LeaseId = leaseId,
            LeaseExpiresAtUtc = leaseExpiresAtUtc,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
}
