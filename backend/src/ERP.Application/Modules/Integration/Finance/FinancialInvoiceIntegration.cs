using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ERP.Application.Common;
using ERP.Application.Modules.Caja.UseCases;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Modules.SriCatalogs.Constants;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Finance;

// ZH-PLATFORM-F5-B2 — facturación electrónica integrada con Platform: emisión y consulta idempotentes de
// facturas SaaS exclusivamente en la empresa facturadora autorizada, reutilizando por MediatR (a través de
// IFinancialOperationExecutor) los casos de uso existentes de Caja y Ventas. Sin cobros, sin facturación
// masiva interna, sin motores paralelos.

/// <summary>Línea de servicio ERP: el ítem (servicio de la empresa facturadora), cantidad, precio comercial y descuento.</summary>
public sealed record IntegrationFinancialInvoiceLine(
    Guid ItemId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct = 0
);

/// <summary>
/// Solicitud de facturación de una obligación comercial. Tenant, empresa, sucursal, caja, punto de emisión,
/// identidad operativa, tipo de comprobante (01), impuestos, secuencial y contabilización los resuelve el ERP:
/// la solicitud no puede sustituirlos.
/// </summary>
public sealed record IntegrationFinancialInvoiceRequest(
    string ExternalOperationId,
    Guid CustomerId,
    DateOnly IssueDate,
    string CommercialReference,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    Guid PaymentTermId,
    IReadOnlyList<IntegrationFinancialInvoiceLine> Lines,
    DateOnly? DueDate = null
);

/// <summary>
/// Resultado recuperable de una obligación. <see cref="ProcessingStatus"/> es el estado de la correlación;
/// <see cref="InvoiceStatus"/> el de la factura ERP; <see cref="ElectronicStatus"/> el del comprobante
/// electrónico. <see cref="SriAuthorized"/> solo es true con autorización definitiva del SRI (nunca mientras
/// está pendiente). XML y RIDE permanecen en el ERP (se identifican por <see cref="AccessKey"/>).
/// </summary>
public sealed record IntegrationFinancialInvoiceDto(
    string ExternalOperationId,
    Guid CorrelationId,
    Guid TenantId,
    Guid CompanyId,
    string ProcessingStatus,
    Guid? SalesInvoiceId,
    string? InvoiceStatus,
    string? InvoiceNumber,
    DateOnly? IssueDate,
    decimal? Subtotal,
    decimal? TotalDiscount,
    decimal? TotalTax,
    decimal? GrandTotal,
    string? ElectronicStatus,
    bool SriAuthorized,
    string? SriAuthorizationNumber,
    DateTime? SriAuthorizationDateUtc,
    string? AccessKey,
    Guid? ReceivableId,
    decimal? ReceivableBalance,
    string? ReceivableStatus,
    string? LastFailureCode,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? AuthorizedAtUtc
);

/// <summary>Maestros resueltos server-side para la emisión (o un motivo cerrado de rechazo sin efectos).</summary>
public sealed record FinancialInvoiceMasterData(
    string? Rejection,
    Guid CreditPaymentMethodId,
    string CreditPaymentSriCode,
    IReadOnlyDictionary<Guid, FinancialInvoiceItem> Items
)
{
    public static FinancialInvoiceMasterData Rejected(string reason) =>
        new(reason, Guid.Empty, string.Empty, new Dictionary<Guid, FinancialInvoiceItem>());
}

public sealed record FinancialInvoiceItem(Guid ItemId, string Name, string SaleVatCode);

/// <summary>Motivos cerrados de rechazo de la solicitud (sin efectos persistentes salvo la correlación).</summary>
public static class FinancialInvoiceRejections
{
    public const string CustomerInvalid = "customer_invalid";
    public const string ItemInvalid = "item_not_active_service_of_issuer";
    public const string PaymentTermInvalid = "payment_term_not_active_credit";
    public const string CreditPaymentMethodMissing = "credit_payment_method_missing";
    public const string EmissionPointNotElectronic = "emission_point_not_electronic";
    public const string HistoricalContextChanged = "historical_context_changed";
    public const string CashSessionUnavailable = "dedicated_cash_session_unavailable";
}

/// <summary>Persistencia de la correlación (transiciones atómicas condicionadas al arrendamiento).</summary>
public interface IFinancialInvoiceCorrelationStore
{
    Task<FinancialInvoiceCorrelation?> FindAsync(string externalOperationId, CancellationToken ct);
    Task<FinancialInvoiceCorrelation?> FindByIdAsync(Guid id, CancellationToken ct);

    /// <summary>INSERT … ON CONFLICT DO NOTHING sobre la obligación: false si otra solicitud la registró antes.</summary>
    Task<bool> TryRegisterAsync(FinancialInvoiceCorrelation c, CancellationToken ct);

    /// <summary>Toma el arrendamiento si está libre o vencido (y cuenta el intento).</summary>
    Task<bool> TryAcquireLeaseAsync(Guid id, Guid leaseId, string fingerprint, DateTime nowUtc, DateTime untilUtc, CancellationToken ct);

    /// <summary>Reabre una obligación rechazada sin borrador con contenido corregido (nueva huella).</summary>
    Task<bool> TryRestartRejectedAsync(Guid id, Guid leaseId, string fingerprint, DateTime nowUtc, DateTime untilUtc, CancellationToken ct);

    /// <summary>
    /// Vincula en la correlación el borrador que la propia factura declara vinculado a ella (comprobado en la misma
    /// sentencia); false si el arrendamiento ya no pertenece a esta solicitud.
    /// </summary>
    Task<bool> MarkDraftAsync(Guid id, Guid leaseId, Guid salesInvoiceId, DateTime nowUtc, CancellationToken ct);

    Task<bool> MarkAuthorizedAsync(Guid id, Guid leaseId, DateTime nowUtc, CancellationToken ct);

    /// <summary>Registra el fallo; sin borrador la obligación pasa a Rejected (reenviable).</summary>
    Task RecordFailureAsync(Guid id, Guid leaseId, string failureCode, DateTime nowUtc, CancellationToken ct);

    Task ReleaseLeaseAsync(Guid id, Guid leaseId, DateTime nowUtc, CancellationToken ct);
}

/// <summary>Lecturas acotadas al tenant/empresa facturadora (solo lectura).</summary>
public interface IFinancialInvoiceReader
{
    Task<FinancialInvoiceMasterData> ResolveMasterDataAsync(
        IntegrationFinancialScope scope,
        IntegrationFinancialInvoiceRequest request,
        CancellationToken ct
    );

    /// <summary>Borrador vinculado de forma persistente a la correlación (recuperación tras fallo); null si no existe.</summary>
    Task<FinancialLinkedDraft?> FindLinkedDraftAsync(FinancialInvoiceCorrelation c, CancellationToken ct);

    Task<IntegrationFinancialInvoiceDto> ReadResultAsync(FinancialInvoiceCorrelation c, CancellationToken ct);
}

/// <summary>
/// Huella canónica versionada de la solicitud (SHA-256 sobre JSON con orden fijo, fechas ISO y decimales
/// normalizados con cultura invariante): misma obligación y mismo contenido ⇒ misma huella.
/// </summary>
public static class FinancialInvoiceFingerprint
{
    private const string Version = "f5b2.v1";

    public static string Compute(IntegrationFinancialInvoiceRequest r)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("v", Version);
            w.WriteString("externalOperationId", r.ExternalOperationId.Trim());
            w.WriteString("customerId", r.CustomerId.ToString("D"));
            w.WriteString("issueDate", r.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteString("commercialReference", r.CommercialReference.Trim());
            w.WriteString("periodStart", r.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteString("periodEnd", r.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteString("paymentTermId", r.PaymentTermId.ToString("D"));
            w.WriteString("dueDate", r.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteStartArray("lines");
            foreach (var l in r.Lines)
            {
                w.WriteStartObject();
                w.WriteString("itemId", l.ItemId.ToString("D"));
                w.WriteString("quantity", Normalize(l.Quantity));
                w.WriteString("unitPrice", Normalize(l.UnitPrice));
                w.WriteString("discountPct", Normalize(l.DiscountPct));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    private static string Normalize(decimal value) =>
        value.ToString("0.############################", CultureInfo.InvariantCulture);
}

/// <summary>
/// Borrador vinculado a una correlación por la columna técnica <c>sales_invoices.financial_correlation_id</c>
/// (única, fijada por el servidor en el INSERT del borrador). Las notas y referencias nunca son autoridad.
/// </summary>
public sealed record FinancialLinkedDraft(Guid SalesInvoiceId, bool Cancelled);

public sealed partial class IntegrationFinancialInvoiceRequestValidator
    : AbstractValidator<IntegrationFinancialInvoiceRequest>
{
    public const int MaxLines = 100;
    public const int CommercialReferenceMaxLength = 200;

    public IntegrationFinancialInvoiceRequestValidator()
    {
        RuleFor(x => x.ExternalOperationId)
            .NotEmpty()
            .MaximumLength(FinancialInvoiceCorrelation.ExternalOperationIdMaxLength)
            .Must(id => id is not null && ExternalIdPattern().IsMatch(id))
            .WithMessage("El identificador externo solo admite letras, dígitos y . _ : -");
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.PaymentTermId).NotEmpty();
        RuleFor(x => x.CommercialReference).NotEmpty().MaximumLength(CommercialReferenceMaxLength);
        RuleFor(x => x.PeriodEnd).GreaterThanOrEqualTo(x => x.PeriodStart);
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.IssueDate).When(x => x.DueDate.HasValue);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l is null || l.Count <= MaxLines);
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ItemId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0);
            line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
            line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
        });
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex ExternalIdPattern();
}

/// <summary><c>POST /api/integration/v1/finance/invoices</c> (scope <c>integration.finance.invoices.create</c>).</summary>
public sealed record IssueFinancialInvoiceCommand(IntegrationFinancialInvoiceRequest Request)
    : IRequest<Result<IntegrationFinancialInvoiceDto>>,
        IPlatformScopedRequest;

public sealed class IssueFinancialInvoiceCommandValidator : AbstractValidator<IssueFinancialInvoiceCommand>
{
    public IssueFinancialInvoiceCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().SetValidator(new IntegrationFinancialInvoiceRequestValidator());
    }
}

/// <summary><c>GET /api/integration/v1/finance/invoices/{externalOperationId}</c> (scope <c>…invoices.read</c>).</summary>
public sealed record GetFinancialInvoiceQuery(string ExternalOperationId)
    : IRequest<Result<IntegrationFinancialInvoiceDto>>,
        IPlatformScopedRequest;

/// <summary>
/// Lectura del resultado ejecutada por <see cref="IFinancialOperationExecutor"/> (lista cerrada: scope
/// <c>invoices.read</c> + permiso <c>sales.view</c> de la identidad operativa, guards de empresa/sucursal).
/// </summary>
public sealed record ReadFinancialInvoiceResultQuery(Guid CorrelationId)
    : IRequest<Result<IntegrationFinancialInvoiceDto>>,
        IBranchScopedRequest;

public sealed class ReadFinancialInvoiceResultHandler(
    IFinancialInvoiceCorrelationStore store,
    IFinancialInvoiceReader reader,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<ReadFinancialInvoiceResultQuery, Result<IntegrationFinancialInvoiceDto>>
{
    public async Task<Result<IntegrationFinancialInvoiceDto>> Handle(
        ReadFinancialInvoiceResultQuery request,
        CancellationToken cancellationToken
    )
    {
        var correlation = await store.FindByIdAsync(request.CorrelationId, cancellationToken);
        if (correlation is null || correlation.TenantId != tenant.TenantId || correlation.CompanyId != company.CompanyId)
            return Result<IntegrationFinancialInvoiceDto>.NotFound(FinancialInvoiceMessages.NotFound);
        return Result<IntegrationFinancialInvoiceDto>.Success(await reader.ReadResultAsync(correlation, cancellationToken));
    }
}

internal static class FinancialInvoiceMessages
{
    public const string NotFound = "Obligación financiera no encontrada.";
    public const string Conflict = "La obligación ya fue registrada con un contenido distinto.";
    public const string InProgress = "La obligación se está procesando; consulte su estado o reintente.";
    public const string IssuerMismatch =
        "La obligación pertenece a otra empresa emisora: nunca se redirige a la empresa facturadora actual.";
    public const string Invalid = "La solicitud de facturación no es válida para la empresa facturadora.";
}

public sealed class GetFinancialInvoiceHandler(
    IIntegrationCallerContext caller,
    IFinancialInvoiceCorrelationStore store,
    IFinancialOperationExecutor executor,
    ILoggerFactory loggerFactory
) : IRequestHandler<GetFinancialInvoiceQuery, Result<IntegrationFinancialInvoiceDto>>
{
    private readonly IntegrationOperationAudit _audit = new(loggerFactory, caller);

    public async Task<Result<IntegrationFinancialInvoiceDto>> Handle(
        GetFinancialInvoiceQuery request,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.FinanceInvoicesRead;
        var scope = caller.IsAuthenticated ? caller.Financial : null;
        var correlation = scope is null || string.IsNullOrWhiteSpace(request.ExternalOperationId)
            ? null
            : await store.FindAsync(request.ExternalOperationId.Trim(), cancellationToken);
        // Fuera del emisor vigente responde igual que inexistente (sin redirección ni enumeración).
        if (scope is null || correlation is null
            || correlation.TenantId != scope.TenantId || correlation.CompanyId != scope.CompanyId)
        {
            _audit.Rejected(operation, scope?.TenantId, scope?.CompanyId, IntegrationDenyReasons.NotFound);
            return Result<IntegrationFinancialInvoiceDto>.NotFound(FinancialInvoiceMessages.NotFound);
        }

        var result = await executor.SendAsync(new ReadFinancialInvoiceResultQuery(correlation.Id), cancellationToken);
        if (result.IsSuccess)
            _audit.Completed(operation, scope.TenantId, scope.CompanyId);
        else
            _audit.Rejected(operation, scope.TenantId, scope.CompanyId, result.Code ?? "failed");
        return result;
    }
}

/// <summary>
/// Orquestador idempotente de la emisión. Pasos (cada uno recuperable):
/// <list type="number">
/// <item>Correlación: registro atómico por obligación (unicidad en BD) y arrendamiento; misma obligación y
/// mismo contenido ⇒ recupera; contenido distinto ⇒ conflicto; otra empresa ⇒ nunca se redirige.</item>
/// <item>Maestros server-side (cliente, servicios, condición de pago crédito, forma de cobro Crédito, punto
/// electrónico) de la empresa facturadora; sin crear maestros.</item>
/// <item>Caja dedicada: reutiliza la sesión compatible del operador o la abre en cero (concurrencia: un
/// solo ganador, los demás la reutilizan).</item>
/// <item>Borrador: si ya existe uno marcado con la obligación se adopta (sin ventana de duplicación); si no,
/// se calcula con el motor (<c>CalculateSalesInvoiceQuery</c>) y se crea (<c>CreateSalesDraftCommand</c>) a
/// crédito: el saldo queda en cartera con la forma de cobro Crédito, sin cobros.</item>
/// <item>Autorización (<c>AuthorizeSalesInvoiceCommand</c>, idempotente: una factura ya autorizada nunca
/// consume otro secuencial); la transmisión electrónica y su recuperación son las existentes.</item>
/// </list>
/// Ninguna transacción de la correlación queda abierta durante las operaciones ni la comunicación con el SRI.
/// </summary>
public sealed class IssueFinancialInvoiceHandler(
    IIntegrationCallerContext caller,
    IFinancialInvoiceCorrelationStore store,
    IFinancialInvoiceReader reader,
    IFinancialOperationExecutor executor,
    ERP.Application.Common.Persistence.IDatabaseExceptionTranslator dbErrors,
    TimeProvider clock,
    ILoggerFactory loggerFactory
) : IRequestHandler<IssueFinancialInvoiceCommand, Result<IntegrationFinancialInvoiceDto>>
{
    /// <summary>Duración del arrendamiento: un proceso interrumpido se reanuda al vencer.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    private const string Operation = IntegrationOperations.FinanceInvoicesCreate;
    private readonly IntegrationOperationAudit _audit = new(loggerFactory, caller);

    public async Task<Result<IntegrationFinancialInvoiceDto>> Handle(
        IssueFinancialInvoiceCommand command,
        CancellationToken cancellationToken
    )
    {
        var ct = cancellationToken;
        var scope = caller.IsAuthenticated ? caller.Financial : null;
        if (scope is null)
        {
            _audit.Rejected(Operation, null, null, IntegrationDenyReasons.NotFinancialIdentity);
            return Result<IntegrationFinancialInvoiceDto>.NotFound(FinancialInvoiceMessages.NotFound);
        }

        var request = command.Request with { ExternalOperationId = command.Request.ExternalOperationId.Trim() };
        var fingerprint = FinancialInvoiceFingerprint.Compute(request);
        var leaseId = Guid.NewGuid();
        var now = Now;

        var correlation = await store.FindAsync(request.ExternalOperationId, ct);
        if (correlation is null)
        {
            var registered = FinancialInvoiceCorrelation.Register(
                request.ExternalOperationId, scope.TenantId, scope.CompanyId, scope.BranchId, scope.CashRegisterId,
                scope.EmissionPointId, caller.ClientId, caller.ActorId, scope.OperatorUserId, fingerprint,
                leaseId, now + LeaseDuration, now);
            if (await store.TryRegisterAsync(registered, ct))
                correlation = registered;
            else
                correlation = await store.FindAsync(request.ExternalOperationId, ct)
                    ?? throw new InvalidOperationException("Correlación concurrente no visible tras el conflicto.");
            if (correlation.Id != registered.Id && await Claim(correlation, fingerprint, leaseId, scope, ct) is { } early)
                return early;
        }
        else if (await Claim(correlation, fingerprint, leaseId, scope, ct) is { } early)
        {
            return early;
        }

        try
        {
            return await ProcessAsync(request, fingerprint, correlation.Id, leaseId, scope, ct);
        }
        finally
        {
            await store.ReleaseLeaseAsync(correlation.Id, leaseId, Now, CancellationToken.None);
        }
    }

    /// <summary>Valida la obligación existente y toma su arrendamiento; null = continuar el procesamiento.</summary>
    private async Task<Result<IntegrationFinancialInvoiceDto>?> Claim(
        FinancialInvoiceCorrelation existing,
        string fingerprint,
        Guid leaseId,
        IntegrationFinancialScope scope,
        CancellationToken ct
    )
    {
        // F5-D06: una operación histórica nunca se redirige a otra empresa emisora.
        if (existing.TenantId != scope.TenantId || existing.CompanyId != scope.CompanyId)
            return Fail(scope, "issuer_mismatch", FinancialInvoiceMessages.IssuerMismatch,
                ApiResponseCodes.Integration.FinanceInvoiceIssuerMismatch);

        var sameContent = string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal);
        if (existing.Status == FinancialInvoiceCorrelationStatus.Authorized)
        {
            if (!sameContent)
                return Fail(scope, "content_conflict", FinancialInvoiceMessages.Conflict,
                    ApiResponseCodes.Integration.FinanceInvoiceConflict);
            // Misma obligación y contenido: recupera la operación existente (sin consumir secuenciales).
            _audit.Completed(Operation, scope.TenantId, scope.CompanyId);
            return Result<IntegrationFinancialInvoiceDto>.Success(await reader.ReadResultAsync(existing, ct));
        }

        var now = Now;
        bool acquired;
        if (sameContent)
            acquired = await store.TryAcquireLeaseAsync(existing.Id, leaseId, fingerprint, now, now + LeaseDuration, ct);
        else if (existing.Status == FinancialInvoiceCorrelationStatus.Rejected && existing.SalesInvoiceId is null)
        {
            // F5B2-03: solo se reabre con otra huella si la BD garantiza que no existe borrador vinculado (la misma
            // sentencia lo comprueba); si existe, se conserva la huella original y el contenido distinto es conflicto.
            acquired = await store.TryRestartRejectedAsync(existing.Id, leaseId, fingerprint, now, now + LeaseDuration, ct);
            if (!acquired && await reader.FindLinkedDraftAsync(existing, ct) is not null)
                return Fail(scope, "content_conflict", FinancialInvoiceMessages.Conflict,
                    ApiResponseCodes.Integration.FinanceInvoiceConflict);
        }
        else
            return Fail(scope, "content_conflict", FinancialInvoiceMessages.Conflict,
                ApiResponseCodes.Integration.FinanceInvoiceConflict);

        return acquired
            ? null
            : Fail(scope, "in_progress", FinancialInvoiceMessages.InProgress,
                ApiResponseCodes.Integration.FinanceInvoiceInProgress);
    }

    private async Task<Result<IntegrationFinancialInvoiceDto>> ProcessAsync(
        IntegrationFinancialInvoiceRequest request,
        string fingerprint,
        Guid correlationId,
        Guid leaseId,
        IntegrationFinancialScope scope,
        CancellationToken ct
    )
    {
        var correlation = await store.FindByIdAsync(correlationId, ct)
            ?? throw new InvalidOperationException("Correlación no encontrada bajo arrendamiento.");

        // El contexto histórico de la obligación se conserva: si la configuración cambió de sucursal, caja o
        // punto después de registrarla, no se continúa en el nuevo contexto.
        if (correlation.BranchId != scope.BranchId || correlation.CashRegisterId != scope.CashRegisterId
            || correlation.EmissionPointId != scope.EmissionPointId)
            return await RejectAsync(correlation, leaseId, scope, FinancialInvoiceRejections.HistoricalContextChanged,
                ApiResponseCodes.Integration.FinanceExecutionRejected, ct);

        // F5B2-02: el borrador se resuelve solo por el vínculo persistente fijado por el servidor.
        var linked = await reader.FindLinkedDraftAsync(correlation, ct);
        if (linked is { Cancelled: true })
            return await RejectAsync(correlation, leaseId, scope, "linked_draft_cancelled",
                ApiResponseCodes.Integration.FinanceInvoiceRejected, ct);
        var draftId = linked?.SalesInvoiceId;
        if (draftId is null)
        {
            var master = await reader.ResolveMasterDataAsync(scope, request, ct);
            if (master.Rejection is { } reason)
                return await RejectAsync(correlation, leaseId, scope, reason,
                    ApiResponseCodes.Integration.FinanceInvoiceInvalid, ct);

            if (await EnsureDedicatedCashSessionAsync(ct) is { } cashFailure)
                return await RejectAsync(correlation, leaseId, scope, "cash:" + cashFailure.Code,
                    cashFailure.Code ?? ApiResponseCodes.Integration.FinanceExecutionRejected, ct, cashFailure.Error);

            {
                var lines = request.Lines.Select(l =>
                {
                    var item = master.Items[l.ItemId];
                    var description = $"{item.Name} ({request.PeriodStart:yyyy-MM-dd} – {request.PeriodEnd:yyyy-MM-dd})";
                    if (description.Length > Domain.Modules.Sales.Entities.SalesInvoiceDetail.DescriptionMaxLen)
                        description = description[..Domain.Modules.Sales.Entities.SalesInvoiceDetail.DescriptionMaxLen];
                    return new SalesLineInput(l.ItemId, description, l.Quantity, l.UnitPrice, item.SaleVatCode,
                        DiscountPct: l.DiscountPct);
                }).ToList();

                var calculation = await executor.SendAsync(new CalculateSalesInvoiceQuery(request.CustomerId, lines), ct);
                if (!calculation.IsSuccess)
                    return await RejectAsync(correlation, leaseId, scope, "calculation:" + calculation.Code,
                        EngineCode(calculation.Code), ct, calculation.Error);

                var notes = $"{request.CommercialReference} | Período {request.PeriodStart:yyyy-MM-dd} a "
                    + $"{request.PeriodEnd:yyyy-MM-dd}";
                Result<SalesInvoiceDto> draft;
                try
                {
                    draft = await executor.SendAsync(
                    new CreateSalesDraftCommand(
                        request.CustomerId,
                        request.IssueDate,
                        lines,
                        DueDate: request.DueDate,
                        Notes: notes,
                        PaymentTermId: request.PaymentTermId,
                        // Venta a crédito: el saldo íntegro queda en cartera con la forma de cobro Crédito
                        // (marcador de saldo pendiente del motor), nunca un cobro ficticio ni efectivo.
                        Payments: [new SalesPaymentInput(master.CreditPaymentMethodId, calculation.Value!.Totals.TotalAmount)],
                        DocTypeCode: SriDocumentTypeCodes.Invoice,
                        // Forma de pago SRI de cabecera: el mapeo de la forma de cobro Crédito del ERP (nunca de la solicitud).
                        SriPaymentMethodCode: master.CreditPaymentSriCode
                    ),
                    ct,
                    // F5B2-01/03: el borrador nace vinculado a la obligación en su propio INSERT (índice único) y
                    // solo se persiste con este arrendamiento y esta huella vigentes (bloqueo de la correlación).
                    new FinancialCorrelationGuard(correlation.Id, leaseId, fingerprint)
                );
                }
                catch (Exception ex) when (dbErrors.TryGetUniqueViolation(ex, out _))
                {
                    // Otro ejecutor ya persistió el borrador de esta obligación: nunca se crea un segundo.
                    draft = Result<SalesInvoiceDto>.Failure("linked_draft_exists", ApiResponseCodes.Integration.FinanceInvoiceInProgress);
                }
                if (!draft.IsSuccess)
                {
                    // Arrendamiento perdido o huella sustituida: el ejecutor rezagado se detiene sin escribir.
                    if (draft.Code == ApiResponseCodes.Integration.FinanceInvoiceInProgress
                        || await reader.FindLinkedDraftAsync(correlation, ct) is not null)
                        return Fail(scope, "in_progress", FinancialInvoiceMessages.InProgress,
                            ApiResponseCodes.Integration.FinanceInvoiceInProgress);
                    return await RejectAsync(correlation, leaseId, scope, "draft:" + draft.Code,
                        EngineCode(draft.Code), ct, draft.Error);
                }
                draftId = draft.Value!.Id;
            }
        }
        else if (await EnsureDedicatedCashSessionAsync(ct) is { } linkedCashFailure)
        {
            return await RejectAsync(correlation, leaseId, scope, "cash:" + linkedCashFailure.Code,
                linkedCashFailure.Code ?? ApiResponseCodes.Integration.FinanceExecutionRejected, ct, linkedCashFailure.Error);
        }

        // Solo el titular vigente del arrendamiento vincula y continúa; un ejecutor rezagado se detiene.
        if (!await store.MarkDraftAsync(correlation.Id, leaseId, draftId.Value, Now, ct))
            return Fail(scope, "lease_lost", FinancialInvoiceMessages.InProgress,
                ApiResponseCodes.Integration.FinanceInvoiceInProgress);
        // Idempotente: una factura ya autorizada (p. ej. respuesta perdida) se devuelve sin otro secuencial.
        var authorized = await executor.SendAsync(new AuthorizeSalesInvoiceCommand(draftId.Value), ct);
        if (!authorized.IsSuccess)
            return await RejectAsync(correlation, leaseId, scope, "authorization:" + authorized.Code,
                EngineCode(authorized.Code), ct, authorized.Error);

        await store.MarkAuthorizedAsync(correlation.Id, leaseId, Now, ct); // rezagado: la factura igual es única
        _audit.Completed(Operation, scope.TenantId, scope.CompanyId);
        var current = await store.FindByIdAsync(correlation.Id, ct) ?? correlation;
        return Result<IntegrationFinancialInvoiceDto>.Success(await reader.ReadResultAsync(current, ct));
    }

    /// <summary>
    /// Sesión dedicada (F5-B1): reutiliza la compatible del operador o la abre en cero. Ante una apertura
    /// concurrente gana una; las demás vuelven a inspeccionar y la reutilizan. Nunca usa sesiones ajenas.
    /// </summary>
    private async Task<Result<object>?> EnsureDedicatedCashSessionAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var inspection = await executor.InspectDedicatedCashSessionAsync(ct);
            if (!inspection.IsSuccess)
                return Result<object>.Failure(inspection.Error!, inspection.Code);
            switch (inspection.Value!.Status)
            {
                case FinancialCashSessionStatus.OpenCompatible:
                    return null;
                case FinancialCashSessionStatus.None when attempt == 0:
                    var opened = await executor.SendAsync(inspection.Value.PreparedOpening!, ct);
                    if (opened.IsSuccess)
                        return null;
                    continue; // apertura concurrente: se reinspecciona una vez.
                default:
                    return Result<object>.Failure(
                        FinancialInvoiceRejections.CashSessionUnavailable,
                        ApiResponseCodes.Integration.FinanceExecutionRejected
                    );
            }
        }
        return Result<object>.Failure(
            FinancialInvoiceRejections.CashSessionUnavailable,
            ApiResponseCodes.Integration.FinanceExecutionRejected
        );
    }

    /// <summary>Los rechazos de contexto/ejecución conservan su código; los del motor de Ventas se uniforman.</summary>
    private static string EngineCode(string? code) =>
        code is ApiResponseCodes.Integration.FinanceExecutionRejected or ApiResponseCodes.Integration.FinanceContextInvalid
            ? code
            : ApiResponseCodes.Integration.FinanceInvoiceRejected;

    private async Task<Result<IntegrationFinancialInvoiceDto>> RejectAsync(
        FinancialInvoiceCorrelation correlation,
        Guid leaseId,
        IntegrationFinancialScope scope,
        string reason,
        string code,
        CancellationToken ct,
        string? engineMessage = null
    )
    {
        await store.RecordFailureAsync(correlation.Id, leaseId, reason, Now, CancellationToken.None);
        _audit.Rejected(Operation, scope.TenantId, scope.CompanyId, reason);
        var message = code switch
        {
            ApiResponseCodes.Integration.FinanceInvoiceInvalid => FinancialInvoiceMessages.Invalid + " (" + reason + ")",
            ApiResponseCodes.Integration.FinanceInvoiceRejected => engineMessage ?? reason,
            _ => engineMessage ?? reason,
        };
        return Result<IntegrationFinancialInvoiceDto>.Failure(message, code);
    }

    private Result<IntegrationFinancialInvoiceDto> Fail(
        IntegrationFinancialScope scope,
        string reason,
        string message,
        string code
    )
    {
        _audit.Rejected(Operation, scope.TenantId, scope.CompanyId, reason);
        return Result<IntegrationFinancialInvoiceDto>.Failure(message, code);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
