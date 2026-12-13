using System.Text.RegularExpressions;
using ERP.Application.Common;
using ERP.Application.Common.Idempotency;
using ERP.Application.Modules.Finance.DTOs;
using ERP.Application.Modules.Finance.UseCases.Payments;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.FinancialIntegration;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Finance;

// ZH-PLATFORM-F5-C — cobros integrados con Platform: registro y consulta individual de cobros BANCARIOS de facturas
// emitidas por F5-B2 en la empresa facturadora autorizada, reutilizando por MediatR (a través de
// IFinancialOperationExecutor) el motor existente de Finanzas (RegisterCollectionCommand: ClientRequestId,
// CollectionIntentV1, CanonicalRequestFingerprint, transacción, bloqueo de CxC, saldos, cuotas y contabilización).
// Sin efectivo, sin cajas, sin anticipos, sin conciliación, sin retenciones ni reversas, sin cálculo de vigencias.

/// <summary>Aplicación explícita a una cuota de la cartera (por número de cuota; el ERP resuelve su identificador).</summary>
public sealed record IntegrationFinancialCollectionInstallment(int InstallmentNumber, decimal Amount);

/// <summary>
/// Solicitud de registro de un cobro bancario de una obligación previamente facturada (F5-B2). Cliente, empresa,
/// tenant, cartera, cuotas y contexto operativo los resuelve el ERP desde la obligación facturada: la solicitud no
/// puede sustituirlos. Sin <see cref="Installments"/> el importe se aplica a la cartera con la distribución
/// existente del motor (cuotas por vencimiento).
/// </summary>
public sealed record IntegrationFinancialCollectionRequest(
    string ExternalOperationId,
    string InvoiceExternalOperationId,
    decimal Amount,
    DateOnly PaymentDate,
    Guid PaymentMethodId,
    Guid CompanyBankAccountId,
    string PaymentReference,
    IReadOnlyList<IntegrationFinancialCollectionInstallment>? Installments = null
);

/// <summary>Línea aplicada del cobro (cartera y, si corresponde, cuota).</summary>
public sealed record IntegrationFinancialCollectionApplication(
    Guid ReceivableId,
    Guid? InstallmentId,
    int? InstallmentNumber,
    decimal AppliedAmount
);

/// <summary>
/// Resultado recuperable de una operación de cobro. <see cref="ProcessingStatus"/>: <c>Registered</c> si el motor
/// registró el cobro (leído en vivo por la intención estable), <c>Rejected</c> si el último intento se rechazó sin
/// cobro, <c>Received</c> si aún no hay cobro ni rechazo. <see cref="PaymentStatus"/> es el estado vigente del cobro
/// ERP (<c>Applied</c>/<c>Reversed</c>); <see cref="ReceivableBalance"/> el saldo oficial vigente de la cartera.
/// ERP no calcula vigencias ni renueva suscripciones: Platform decide con este resultado verificado.
/// </summary>
public sealed record IntegrationFinancialCollectionDto(
    string ExternalOperationId,
    Guid CorrelationId,
    Guid TenantId,
    Guid CompanyId,
    string ProcessingStatus,
    Guid? PaymentId,
    string? PaymentStatus,
    string? InvoiceExternalOperationId,
    Guid SalesInvoiceId,
    string? InvoiceNumber,
    Guid ReceivableId,
    decimal? RegisteredAmount,
    decimal? AppliedAmount,
    decimal? ReceivableBalance,
    string? ReceivableStatus,
    DateOnly? PaymentDate,
    Guid? PaymentMethodId,
    Guid? CompanyBankAccountId,
    string? PaymentReference,
    IReadOnlyList<IntegrationFinancialCollectionApplication> Applications,
    Guid? JournalEntryId,
    int? JournalEntryNumber,
    string? LastFailureCode,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? AppliedAtUtc
);

/// <summary>Valores de <see cref="IntegrationFinancialCollectionDto.ProcessingStatus"/>.</summary>
public static class FinancialCollectionProcessingStatus
{
    public const string Received = "Received";
    public const string Registered = "Registered";
    public const string Rejected = "Rejected";
}

/// <summary>
/// Resolución server-side de la solicitud en la empresa ORIGINAL: obligación facturada (correlación F5-B2
/// autorizada), factura, cartera, cliente y líneas de aplicación (cuotas resueltas por número), o un motivo
/// cerrado de rechazo sin efectos.
/// </summary>
public sealed record FinancialCollectionResolution(
    string? Rejection,
    Guid InvoiceCorrelationId,
    Guid SalesInvoiceId,
    Guid ReceivableId,
    Guid CustomerId,
    IReadOnlyList<PaymentApplicationLineInput> Lines
)
{
    public static FinancialCollectionResolution Rejected(string reason) =>
        new(reason, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, []);
}

/// <summary>Motivos cerrados de rechazo de la solicitud (sin cobro, sin asiento, sin cambio de cartera).</summary>
public static class FinancialCollectionRejections
{
    public const string InvoiceNotFound = "invoice_not_found_for_issuer";
    public const string InvoiceNotAuthorized = "invoice_not_authorized";
    public const string ReceivableNotCollectable = "receivable_not_collectable";
    public const string InstallmentInvalid = "installment_invalid";
    public const string AmountExceedsBalance = "amount_exceeds_balance";
    public const string PaymentMethodNotBank = "payment_method_not_bank_collection";
    public const string BankAccountNotAuthorized = "bank_account_not_authorized";
    public const string HistoricalContextChanged = "historical_context_changed";
}

/// <summary>Persistencia de la correlación de cobro (sentencias atómicas cortas; sin arrendamientos).</summary>
public interface IFinancialCollectionCorrelationStore
{
    Task<FinancialCollectionCorrelation?> FindAsync(string externalOperationId, CancellationToken ct);
    Task<FinancialCollectionCorrelation?> FindByIdAsync(Guid id, CancellationToken ct);

    /// <summary>INSERT … ON CONFLICT DO NOTHING sobre la operación: false si otra solicitud la registró antes.</summary>
    Task<bool> TryRegisterAsync(FinancialCollectionCorrelation c, CancellationToken ct);

    /// <summary>Cuenta un nuevo intento sobre una operación ya registrada.</summary>
    Task RecordAttemptAsync(Guid id, DateTime nowUtc, CancellationToken ct);

    /// <summary>Registra el motivo cerrado del último rechazo (evidencia; la operación sigue reintentable con el mismo contenido).</summary>
    Task RecordFailureAsync(Guid id, string failureCode, DateTime nowUtc, CancellationToken ct);
}

/// <summary>Lecturas acotadas al tenant/empresa de la operación (solo lectura, sin tracking).</summary>
public interface IFinancialCollectionReader
{
    /// <summary>
    /// Resuelve obligación, factura, cartera, cliente y cuotas en <paramref name="companyId"/>. Con
    /// <paramref name="validateRegistration"/> valida además lo necesario para registrar un cobro nuevo: factura
    /// autorizada, cartera cobrable, importe dentro del saldo, forma de pago bancaria no física y cuenta bancaria
    /// activa de la empresa con cuenta contable imputable. Sin él (el cobro ya existe) solo reconstruye la
    /// intención estable para que el motor la recupere.
    /// </summary>
    Task<FinancialCollectionResolution> ResolveAsync(
        Guid tenantId,
        Guid companyId,
        IntegrationFinancialCollectionRequest request,
        bool validateRegistration,
        CancellationToken ct
    );

    /// <summary>Cobro registrado por el motor con la intención de la correlación (o false).</summary>
    Task<bool> PaymentExistsAsync(FinancialCollectionCorrelation c, CancellationToken ct);

    Task<IntegrationFinancialCollectionDto> ReadResultAsync(FinancialCollectionCorrelation c, CancellationToken ct);
}

/// <summary>
/// Huella canónica V1 de la solicitud externa (<see cref="CanonicalRequestFingerprint"/>: orden fijo, fechas ISO,
/// decimales normalizados): misma operación y mismo contenido ⇒ misma huella. Las cuotas se ordenan por número.
/// </summary>
public static class FinancialCollectionFingerprint
{
    private sealed record CollectionIntegrationIntentV1(
        string V,
        string ExternalOperationId,
        string InvoiceExternalOperationId,
        decimal Amount,
        DateOnly PaymentDate,
        Guid PaymentMethodId,
        Guid CompanyBankAccountId,
        string? PaymentReference,
        IReadOnlyList<CollectionIntegrationInstallmentV1>? Installments
    );

    private sealed record CollectionIntegrationInstallmentV1(int InstallmentNumber, decimal Amount);

    public static string Compute(IntegrationFinancialCollectionRequest r) =>
        "sha256:" + CanonicalRequestFingerprint.Compute(
            new CollectionIntegrationIntentV1(
                "f5c.v1",
                r.ExternalOperationId.Trim(),
                r.InvoiceExternalOperationId.Trim(),
                r.Amount,
                r.PaymentDate,
                r.PaymentMethodId,
                r.CompanyBankAccountId,
                CanonicalRequestFingerprint.NormalizeText(r.PaymentReference),
                r.Installments?
                    .OrderBy(i => i.InstallmentNumber)
                    .Select(i => new CollectionIntegrationInstallmentV1(i.InstallmentNumber, i.Amount))
                    .ToList()
            )
        ).ToLowerInvariant();
}

public sealed partial class IntegrationFinancialCollectionRequestValidator
    : AbstractValidator<IntegrationFinancialCollectionRequest>
{
    public const int MaxInstallments = 100;

    /// <summary>Longitud máxima de <c>payments.reference</c> del motor.</summary>
    public const int PaymentReferenceMaxLength = 100;

    public IntegrationFinancialCollectionRequestValidator()
    {
        RuleFor(x => x.ExternalOperationId)
            .NotEmpty()
            .MaximumLength(FinancialCollectionCorrelation.ExternalOperationIdMaxLength)
            .Must(id => id is not null && ExternalIdPattern().IsMatch(id))
            .WithMessage("El identificador externo solo admite letras, dígitos y . _ : -");
        RuleFor(x => x.InvoiceExternalOperationId)
            .NotEmpty()
            .MaximumLength(FinancialInvoiceCorrelation.ExternalOperationIdMaxLength)
            .Must(id => id is not null && ExternalIdPattern().IsMatch(id))
            .WithMessage("El identificador de la obligación facturada solo admite letras, dígitos y . _ : -");
        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .Must(value => DecimalScale.Fits(value, FiscalPrecision.TaxAmount))
            .WithMessage("El importe debe ser representable en la precisión monetaria.");
        RuleFor(x => x.PaymentDate).NotEmpty();
        RuleFor(x => x.PaymentMethodId).NotEmpty();
        RuleFor(x => x.CompanyBankAccountId).NotEmpty();
        RuleFor(x => x.PaymentReference).NotEmpty().MaximumLength(PaymentReferenceMaxLength);
        RuleFor(x => x.Installments)
            .Must(i => i is null || (i.Count > 0 && i.Count <= MaxInstallments))
            .WithMessage("Las cuotas, si se indican, deben ser entre 1 y 100.")
            .Must(i => i is null || i.Select(x => x.InstallmentNumber).Distinct().Count() == i.Count)
            .WithMessage("Cada cuota solo puede indicarse una vez.");
        RuleFor(x => x)
            .Must(x => x.Installments is null || x.Installments.Sum(i => i.Amount) == x.Amount)
            .WithMessage("La suma aplicada a las cuotas debe ser igual al importe recibido (sin excedentes ni anticipos).")
            .When(x => x.Installments is { Count: > 0 });
        RuleForEach(x => x.Installments).ChildRules(line =>
        {
            line.RuleFor(l => l.InstallmentNumber).GreaterThan(0);
            line.RuleFor(l => l.Amount)
                .GreaterThan(0)
                .Must(value => DecimalScale.Fits(value, FiscalPrecision.TaxAmount))
                .WithMessage("El importe debe ser representable en la precisión monetaria.");
        });
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex ExternalIdPattern();
}

/// <summary><c>POST /api/integration/v1/finance/collections</c> (scope <c>integration.finance.collections.create</c>).</summary>
public sealed record RegisterFinancialCollectionCommand(IntegrationFinancialCollectionRequest Request)
    : IRequest<Result<IntegrationFinancialCollectionDto>>,
        IPlatformScopedRequest;

public sealed class RegisterFinancialCollectionCommandValidator : AbstractValidator<RegisterFinancialCollectionCommand>
{
    public RegisterFinancialCollectionCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().SetValidator(new IntegrationFinancialCollectionRequestValidator());
    }
}

/// <summary><c>GET /api/integration/v1/finance/collections/{externalOperationId}</c> (scope <c>…collections.read</c>).</summary>
public sealed record GetFinancialCollectionQuery(string ExternalOperationId)
    : IRequest<Result<IntegrationFinancialCollectionDto>>,
        IPlatformScopedRequest;

/// <summary>
/// Lectura del resultado ejecutada por <see cref="IFinancialOperationExecutor"/> (lista cerrada: scope
/// <c>collections.read</c> + permiso <c>finance.view</c> de la identidad operativa, guard de empresa). Sin efectos.
/// </summary>
public sealed record ReadFinancialCollectionResultQuery(Guid CorrelationId)
    : IRequest<Result<IntegrationFinancialCollectionDto>>,
        ICompanyScopedRequest;

public sealed class ReadFinancialCollectionResultHandler(
    IFinancialCollectionCorrelationStore store,
    IFinancialCollectionReader reader,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<ReadFinancialCollectionResultQuery, Result<IntegrationFinancialCollectionDto>>
{
    public async Task<Result<IntegrationFinancialCollectionDto>> Handle(
        ReadFinancialCollectionResultQuery request,
        CancellationToken cancellationToken
    )
    {
        var correlation = await store.FindByIdAsync(request.CorrelationId, cancellationToken);
        if (correlation is null || correlation.TenantId != tenant.TenantId || correlation.CompanyId != company.CompanyId)
            return Result<IntegrationFinancialCollectionDto>.NotFound(FinancialCollectionMessages.NotFound);
        return Result<IntegrationFinancialCollectionDto>.Success(
            await reader.ReadResultAsync(correlation, cancellationToken));
    }
}

internal static class FinancialCollectionMessages
{
    public const string NotFound = "Operación de cobro no encontrada.";
    public const string Conflict = "La operación de cobro ya fue registrada con un contenido distinto.";
    public const string IssuerMismatch =
        "La operación de cobro pertenece a otra empresa emisora: nunca se redirige a la empresa facturadora actual.";
    public const string Invalid = "La solicitud de cobro no es válida para la empresa facturadora.";
}

public sealed class GetFinancialCollectionHandler(
    IIntegrationCallerContext caller,
    IFinancialCollectionCorrelationStore store,
    IFinancialOperationExecutor executor,
    ILoggerFactory loggerFactory
) : IRequestHandler<GetFinancialCollectionQuery, Result<IntegrationFinancialCollectionDto>>
{
    private readonly IntegrationOperationAudit _audit = new(loggerFactory, caller);

    public async Task<Result<IntegrationFinancialCollectionDto>> Handle(
        GetFinancialCollectionQuery request,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.FinanceCollectionsRead;
        var scope = caller.IsAuthenticated ? caller.Financial : null;
        var correlation = scope is null || string.IsNullOrWhiteSpace(request.ExternalOperationId)
            ? null
            : await store.FindAsync(request.ExternalOperationId.Trim(), cancellationToken);
        // Fuera de la empresa vigente responde igual que inexistente (sin redirección ni enumeración).
        if (scope is null || correlation is null
            || correlation.TenantId != scope.TenantId || correlation.CompanyId != scope.CompanyId)
        {
            _audit.Rejected(operation, scope?.TenantId, scope?.CompanyId, IntegrationDenyReasons.NotFound);
            return Result<IntegrationFinancialCollectionDto>.NotFound(FinancialCollectionMessages.NotFound);
        }

        var result = await executor.SendAsync(new ReadFinancialCollectionResultQuery(correlation.Id), cancellationToken);
        if (result.IsSuccess)
            _audit.Completed(operation, scope.TenantId, scope.CompanyId);
        else
            _audit.Rejected(operation, scope.TenantId, scope.CompanyId, result.Code ?? "failed");
        return result;
    }
}

/// <summary>
/// Orquestador idempotente del cobro. Pasos:
/// <list type="number">
/// <item>Operación nueva: resolución y validación server-side en la empresa facturadora (sin efectos si se
/// rechaza); registro atómico de la correlación (unicidad en BD) con su <c>ClientRequestId</c> estable.</item>
/// <item>Operación existente (o registrada por una solicitud concurrente): otra empresa ⇒ nunca se redirige;
/// contenido distinto ⇒ conflicto; mismo contenido ⇒ se reconstruye la misma intención.</item>
/// <item>Ejecución de <see cref="RegisterCollectionCommand"/> por <see cref="IFinancialOperationExecutor"/>
/// (identidad, contexto, scope y permiso revalidados en cada intento). La idempotencia del motor es la barrera
/// definitiva: misma intención ⇒ el cobro ya registrado (respuesta perdida, reintentos y concurrencia producen
/// un solo cobro); transacción, bloqueo de CxC, saldos, cuotas y contabilización son los existentes.</item>
/// </list>
/// Sin arrendamientos: la garantía transaccional del motor es suficiente.
/// </summary>
public sealed class RegisterFinancialCollectionHandler(
    IIntegrationCallerContext caller,
    IFinancialCollectionCorrelationStore store,
    IFinancialCollectionReader reader,
    IFinancialOperationExecutor executor,
    TimeProvider clock,
    ILoggerFactory loggerFactory
) : IRequestHandler<RegisterFinancialCollectionCommand, Result<IntegrationFinancialCollectionDto>>
{
    private const string Operation = IntegrationOperations.FinanceCollectionsCreate;
    private readonly IntegrationOperationAudit _audit = new(loggerFactory, caller);

    public async Task<Result<IntegrationFinancialCollectionDto>> Handle(
        RegisterFinancialCollectionCommand command,
        CancellationToken cancellationToken
    )
    {
        var ct = cancellationToken;
        var scope = caller.IsAuthenticated ? caller.Financial : null;
        if (scope is null)
        {
            _audit.Rejected(Operation, null, null, IntegrationDenyReasons.NotFinancialIdentity);
            return Result<IntegrationFinancialCollectionDto>.NotFound(FinancialCollectionMessages.NotFound);
        }

        var request = command.Request with
        {
            ExternalOperationId = command.Request.ExternalOperationId.Trim(),
            InvoiceExternalOperationId = command.Request.InvoiceExternalOperationId.Trim(),
            PaymentReference = command.Request.PaymentReference.Trim(),
        };
        var fingerprint = FinancialCollectionFingerprint.Compute(request);

        FinancialCollectionResolution resolution;
        var correlation = await store.FindAsync(request.ExternalOperationId, ct);
        if (correlation is null)
        {
            resolution = await reader.ResolveAsync(scope.TenantId, scope.CompanyId, request, validateRegistration: true, ct);
            if (resolution.Rejection is { } reason)
                return Fail(scope, reason, FinancialCollectionMessages.Invalid + " (" + reason + ")",
                    ApiResponseCodes.Integration.FinanceCollectionInvalid);

            var registered = FinancialCollectionCorrelation.Register(
                request.ExternalOperationId, scope.TenantId, scope.CompanyId, resolution.InvoiceCorrelationId,
                resolution.SalesInvoiceId, resolution.ReceivableId, fingerprint, caller.ClientId, caller.ActorId,
                scope.OperatorUserId, Now);
            if (await store.TryRegisterAsync(registered, ct))
                return await ExecuteAsync(registered, request, resolution, scope, ct);
            correlation = await store.FindAsync(request.ExternalOperationId, ct)
                ?? throw new InvalidOperationException("Correlación de cobro concurrente no visible tras el conflicto.");
        }

        // F5-D06: una operación histórica nunca se redirige a otra empresa emisora.
        if (correlation.TenantId != scope.TenantId || correlation.CompanyId != scope.CompanyId)
            return Fail(scope, "issuer_mismatch", FinancialCollectionMessages.IssuerMismatch,
                ApiResponseCodes.Integration.FinanceCollectionIssuerMismatch);
        if (!string.Equals(correlation.RequestFingerprint, fingerprint, StringComparison.Ordinal))
            return Fail(scope, "content_conflict", FinancialCollectionMessages.Conflict,
                ApiResponseCodes.Integration.FinanceCollectionConflict);

        await store.RecordAttemptAsync(correlation.Id, Now, ct);
        // Con el cobro ya registrado (respuesta perdida, reintento) solo se reconstruye la intención: el saldo ya
        // consumido o un maestro cambiado después no impiden recuperar el resultado existente.
        var paymentExists = await reader.PaymentExistsAsync(correlation, ct);
        resolution = await reader.ResolveAsync(
            correlation.TenantId, correlation.CompanyId, request, validateRegistration: !paymentExists, ct);
        if (resolution.Rejection is not null && !paymentExists && await reader.PaymentExistsAsync(correlation, ct))
            resolution = await reader.ResolveAsync(
                correlation.TenantId, correlation.CompanyId, request, validateRegistration: false, ct);
        if (resolution.Rejection is { } rejection)
            return await RejectAsync(correlation, scope, rejection, ApiResponseCodes.Integration.FinanceCollectionInvalid,
                FinancialCollectionMessages.Invalid + " (" + rejection + ")", ct);
        if (resolution.ReceivableId != correlation.ReceivableId || resolution.SalesInvoiceId != correlation.SalesInvoiceId)
            return await RejectAsync(correlation, scope, FinancialCollectionRejections.HistoricalContextChanged,
                ApiResponseCodes.Integration.FinanceCollectionInvalid,
                FinancialCollectionMessages.Invalid + " (" + FinancialCollectionRejections.HistoricalContextChanged + ")", ct);

        return await ExecuteAsync(correlation, request, resolution, scope, ct);
    }

    private async Task<Result<IntegrationFinancialCollectionDto>> ExecuteAsync(
        FinancialCollectionCorrelation correlation,
        IntegrationFinancialCollectionRequest request,
        FinancialCollectionResolution resolution,
        IntegrationFinancialScope scope,
        CancellationToken ct
    )
    {
        var collection = new RegisterCollectionCommand(
            resolution.CustomerId,
            request.Amount,
            request.PaymentDate,
            request.PaymentMethodId,
            request.PaymentReference,
            resolution.Lines,
            // Destino bancario explícito y validado; nunca caja ni cuenta fija de sustitución.
            CompanyBankAccountId: request.CompanyBankAccountId,
            CashRegisterId: null,
            // Intención estable de la operación externa (fijada por el servidor en la correlación).
            ClientRequestId: correlation.ClientRequestId
        );

        Result<PaymentDto> registered;
        try
        {
            registered = await executor.SendAsync(collection, ct);
        }
        catch (DomainRuleViolationException ex)
        {
            // Regla canónica del motor (p. ej. saldo ya consumido por otro cobro concurrente): el motor ya revirtió
            // todo y, si la misma intención hubiera quedado registrada, la habría devuelto.
            registered = Result<PaymentDto>.Failure(ex.Message, ApiResponseCodes.Integration.FinanceCollectionRejected);
        }

        if (!registered.IsSuccess)
        {
            var code = registered.Code switch
            {
                ApiResponseCodes.Integration.FinanceExecutionRejected
                    or ApiResponseCodes.Integration.FinanceContextInvalid => registered.Code!,
                _ => ApiResponseCodes.Integration.FinanceCollectionRejected,
            };
            return await RejectAsync(correlation, scope, "collection:" + (registered.Code ?? "failed"), code,
                registered.Error ?? FinancialCollectionMessages.Invalid, ct);
        }

        _audit.Completed(Operation, scope.TenantId, scope.CompanyId);
        var current = await store.FindByIdAsync(correlation.Id, ct) ?? correlation;
        return Result<IntegrationFinancialCollectionDto>.Success(await reader.ReadResultAsync(current, ct));
    }

    private async Task<Result<IntegrationFinancialCollectionDto>> RejectAsync(
        FinancialCollectionCorrelation correlation,
        IntegrationFinancialScope scope,
        string reason,
        string code,
        string message,
        CancellationToken ct
    )
    {
        await store.RecordFailureAsync(correlation.Id, reason, Now, CancellationToken.None);
        return Fail(scope, reason, message, code);
    }

    private Result<IntegrationFinancialCollectionDto> Fail(
        IntegrationFinancialScope scope,
        string reason,
        string message,
        string code
    )
    {
        _audit.Rejected(Operation, scope.TenantId, scope.CompanyId, reason);
        return Result<IntegrationFinancialCollectionDto>.Failure(message, code);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
