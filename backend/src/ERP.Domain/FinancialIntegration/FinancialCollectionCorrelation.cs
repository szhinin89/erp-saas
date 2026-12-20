namespace ERP.Domain.FinancialIntegration;

/// <summary>
/// ZH-PLATFORM-F5-C — correlación financiera propia del ERP entre una operación externa de cobro de Platform y
/// la intención de cobro del motor de Finanzas (<see cref="ClientRequestId"/>, fijado por el servidor al
/// registrarla). Única por <see cref="ExternalOperationId"/> en toda la instalación y por
/// <see cref="ClientRequestId"/>; conserva la empresa ORIGINAL (nunca se redirige: F5-D06), la factura, su
/// correlación F5-B2 y la cartera resueltas server-side, la identidad técnica y operativa, la huella canónica de
/// la solicitud y la evidencia del último rechazo. El cobro en sí NO se guarda aquí: se lee en vivo por
/// <c>payments.client_request_id</c> (la barrera definitiva de escritura es la idempotencia existente del motor:
/// índice único <c>(tenant_id, client_request_id)</c> en el mismo SaveChanges que cobro, CxC, asiento y outbox).
/// La identidad de la operación no depende de versiones de credencial ni de secretos. Sin borrado físico.
/// </summary>
public sealed class FinancialCollectionCorrelation
{
    public const int ExternalOperationIdMaxLength = 100;

    public Guid Id { get; private set; }
    public string ExternalOperationId { get; private set; } = null!;
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid InvoiceCorrelationId { get; private set; }
    public Guid SalesInvoiceId { get; private set; }
    public Guid ReceivableId { get; private set; }
    public Guid ClientRequestId { get; private set; }
    public string RequestFingerprint { get; private set; } = null!;
    public string TechnicalClientId { get; private set; } = null!;
    public Guid TechnicalActorId { get; private set; }
    public Guid OperatorUserId { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastFailureCode { get; private set; }
    public DateTime? LastFailureAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private FinancialCollectionCorrelation() { }

    public static FinancialCollectionCorrelation Register(
        string externalOperationId,
        Guid tenantId,
        Guid companyId,
        Guid invoiceCorrelationId,
        Guid salesInvoiceId,
        Guid receivableId,
        string requestFingerprint,
        string technicalClientId,
        Guid technicalActorId,
        Guid operatorUserId,
        DateTime nowUtc
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ExternalOperationId = externalOperationId,
            TenantId = tenantId,
            CompanyId = companyId,
            InvoiceCorrelationId = invoiceCorrelationId,
            SalesInvoiceId = salesInvoiceId,
            ReceivableId = receivableId,
            // Intención estable del motor: nace con la correlación y nunca cambia (reintentos, concurrencia,
            // pérdida de respuesta o rotación de credenciales reutilizan la misma).
            ClientRequestId = Guid.NewGuid(),
            RequestFingerprint = requestFingerprint,
            TechnicalClientId = technicalClientId,
            TechnicalActorId = technicalActorId,
            OperatorUserId = operatorUserId,
            AttemptCount = 1,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
}
