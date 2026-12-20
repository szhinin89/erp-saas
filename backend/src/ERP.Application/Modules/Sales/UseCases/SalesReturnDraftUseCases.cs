using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.MasterData.ValueObjects;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// ── Shared input ────────────────────────────────────────────────────────

public sealed record SalesReturnLineInput(Guid InvoiceDetailId, decimal Quantity);

// ── Commands ────────────────────────────────────────────────────────────

/// <summary>
/// El cliente aporta ni <c>CustomerId</c> ni datos fiscales de línea — la devolución hereda el
/// cliente y el snapshot fiscal (VAT/ICE/precio) directamente de la factura original congelada
/// (Infraestructura CLOSED — Configuración Tributaria: los documentos consumen, nunca generan
/// impuestos). Solo autoriza la construcción del <c>Draft</c>; no invoca
/// <c>SalesReturn.Authorize()</c> (fase posterior).
/// </summary>
public sealed record CreateSalesReturnDraftCommand(
    Guid SalesInvoiceId,
    string Reason,
    List<SalesReturnLineInput> Lines
) : IRequest<Result<SalesReturnDto>>, IBranchScopedRequest;

/// <summary>
/// Reemplaza por completo las líneas de un <c>SalesReturn</c> en <c>Draft</c> — mismo patrón que
/// <c>UpdateSalesDraftCommand</c>. El motivo no es editable (el dominio no expone un método para
/// modificarlo una vez creado el borrador).
/// </summary>
public sealed record UpdateSalesReturnDraftCommand(Guid Id, List<SalesReturnLineInput> Lines)
    : IRequest<Result<SalesReturnDto>>,
        IBranchScopedRequest;

public sealed record CancelSalesReturnDraftCommand(Guid Id)
    : IRequest<Result<SalesReturnDto>>,
        IBranchScopedRequest;

// ── Validators ──────────────────────────────────────────────────────────

public sealed class CreateSalesReturnDraftValidator
    : AbstractValidator<CreateSalesReturnDraftCommand>
{
    public CreateSalesReturnDraftValidator()
    {
        RuleFor(x => x.SalesInvoiceId).NotEmpty().WithMessage("La factura origen es obligatoria.");
        RuleFor(x => x.Reason)
            .NotEmpty()
            .WithMessage("El motivo de la devolución es obligatorio.")
            .MaximumLength(SalesReturn.ReasonMaxLen);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.InvoiceDetailId)
                    .NotEmpty()
                    .WithMessage("La línea de factura original es obligatoria.");
                line.RuleFor(l => l.Quantity)
                    .GreaterThan(0)
                    .WithMessage("La cantidad devuelta debe ser mayor a cero.");
            });
    }
}

public sealed class UpdateSalesReturnDraftValidator
    : AbstractValidator<UpdateSalesReturnDraftCommand>
{
    public UpdateSalesReturnDraftValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.InvoiceDetailId)
                    .NotEmpty()
                    .WithMessage("La línea de factura original es obligatoria.");
                line.RuleFor(l => l.Quantity)
                    .GreaterThan(0)
                    .WithMessage("La cantidad devuelta debe ser mayor a cero.");
            });
    }
}

public sealed class CancelSalesReturnDraftValidator
    : AbstractValidator<CancelSalesReturnDraftCommand>
{
    public CancelSalesReturnDraftValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}

// ── Handlers ────────────────────────────────────────────────────────────

public sealed class CreateSalesReturnDraftHandler
    : IRequestHandler<CreateSalesReturnDraftCommand, Result<SalesReturnDto>>
{
    private readonly ISalesReturnRepository _returnRepo;
    private readonly ISalesInvoiceRepository _invoiceRepo;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IElectronicDocumentRepository _electronicDocuments;

    public CreateSalesReturnDraftHandler(
        ISalesReturnRepository returnRepo,
        ISalesInvoiceRepository invoiceRepo,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u,
        ICompanyPrecisionPolicyProvider precision,
        IElectronicDocumentRepository electronicDocuments
    )
    {
        _precision = precision;
        _electronicDocuments = electronicDocuments;
        _returnRepo = returnRepo;
        _invoiceRepo = invoiceRepo;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
    }

    public async Task<Result<SalesReturnDto>> Handle(
        CreateSalesReturnDraftCommand cmd,
        CancellationToken ct
    )
    {
        var invoice = await _invoiceRepo.GetByIdAsync(_t.TenantId, cmd.SalesInvoiceId, ct);
        if (invoice is null || invoice.BranchId != _b.BranchId)
            return Result<SalesReturnDto>.NotFound("Factura no encontrada.");
        if (await SalesReturnInvoiceEligibility.GetErrorAsync(invoice, _electronicDocuments, ct) is { } error)
            return Result<SalesReturnDto>.ValidationFailure(error);

        var returnNumber = $"DEV-{Guid.NewGuid():N}"[..14];
        var salesReturn = SalesReturn.CreateDraft(
            _t.TenantId,
            _c.CompanyId,
            invoice.Id,
            invoice.CustomerId,
            returnNumber,
            cmd.Reason,
            _u.UserId
        );

        var linesResult = await SalesReturnLineBuilder.BuildAsync(
            cmd.Lines,
            salesReturn.Id,
            invoice,
            _t.TenantId,
            _returnRepo,
            (await _precision.GetEffectiveAsync(ct)).QuantityDecimals,
            ct
        );
        if (linesResult.Error is not null)
            return linesResult.Error;

        foreach (var line in linesResult.Lines)
            salesReturn.AddLine(line, _u.UserId);

        await _returnRepo.AddAsync(salesReturn, ct);
        await _returnRepo.SaveChangesAsync(ct);
        return Result<SalesReturnDto>.Success(SalesReturnMapper.ToDto(salesReturn));
    }
}

public sealed class UpdateSalesReturnDraftHandler
    : IRequestHandler<UpdateSalesReturnDraftCommand, Result<SalesReturnDto>>
{
    private readonly ISalesReturnRepository _returnRepo;
    private readonly ISalesInvoiceRepository _invoiceRepo;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IElectronicDocumentRepository _electronicDocuments;

    public UpdateSalesReturnDraftHandler(
        ISalesReturnRepository returnRepo,
        ISalesInvoiceRepository invoiceRepo,
        ICurrentTenant t,
        ICurrentBranch b,
        ICurrentUser u,
        ICompanyPrecisionPolicyProvider precision,
        IElectronicDocumentRepository electronicDocuments
    )
    {
        _precision = precision;
        _electronicDocuments = electronicDocuments;
        _returnRepo = returnRepo;
        _invoiceRepo = invoiceRepo;
        _t = t;
        _b = b;
        _u = u;
    }

    public async Task<Result<SalesReturnDto>> Handle(
        UpdateSalesReturnDraftCommand cmd,
        CancellationToken ct
    )
    {
        var salesReturn = await _returnRepo.GetByIdAsync(_t.TenantId, cmd.Id, ct);
        if (salesReturn is null)
            return Result<SalesReturnDto>.NotFound("Devolución no encontrada.");

        var invoice = await _invoiceRepo.GetByIdAsync(_t.TenantId, salesReturn.SalesInvoiceId, ct);
        if (invoice is null || invoice.BranchId != _b.BranchId)
            return Result<SalesReturnDto>.NotFound("Factura no encontrada.");

        if (await SalesReturnInvoiceEligibility.GetErrorAsync(invoice, _electronicDocuments, ct) is { } error)
            return Result<SalesReturnDto>.ValidationFailure(error);

        var linesResult = await SalesReturnLineBuilder.BuildAsync(
            cmd.Lines,
            salesReturn.Id,
            invoice,
            _t.TenantId,
            _returnRepo,
            (await _precision.GetEffectiveAsync(ct)).QuantityDecimals,
            ct
        );
        if (linesResult.Error is not null)
            return linesResult.Error;

        foreach (var existing in salesReturn.Lines.ToList())
            salesReturn.RemoveLine(existing.Id, _u.UserId);
        foreach (var line in linesResult.Lines)
            salesReturn.AddLine(line, _u.UserId);

        await _returnRepo.SaveChangesAsync(ct);
        return Result<SalesReturnDto>.Success(SalesReturnMapper.ToDto(salesReturn));
    }
}

public sealed class CancelSalesReturnDraftHandler
    : IRequestHandler<CancelSalesReturnDraftCommand, Result<SalesReturnDto>>
{
    private readonly ISalesReturnRepository _repo;
    private readonly ISalesInvoiceRepository _invoiceRepo;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;

    public CancelSalesReturnDraftHandler(
        ISalesReturnRepository repo,
        ISalesInvoiceRepository invoiceRepo,
        ICurrentTenant t,
        ICurrentBranch b,
        ICurrentUser u
    )
    {
        _repo = repo;
        _invoiceRepo = invoiceRepo;
        _t = t;
        _b = b;
        _u = u;
    }

    public async Task<Result<SalesReturnDto>> Handle(
        CancelSalesReturnDraftCommand cmd,
        CancellationToken ct
    )
    {
        var salesReturn = await _repo.GetByIdAsync(_t.TenantId, cmd.Id, ct);
        if (salesReturn is null)
            return Result<SalesReturnDto>.NotFound("Devolución no encontrada.");

        var invoice = await _invoiceRepo.GetByIdAsync(_t.TenantId, salesReturn.SalesInvoiceId, ct);
        if (invoice is null || invoice.BranchId != _b.BranchId)
            return Result<SalesReturnDto>.NotFound("Devolución no encontrada.");

        salesReturn.Cancel(_u.UserId);

        await _repo.SaveChangesAsync(ct);
        return Result<SalesReturnDto>.Success(SalesReturnMapper.ToDto(salesReturn));
    }
}

// ── Shared invoice eligibility ─────────────────────────────────────────

/// <summary>
/// Elegibilidad única: preventiva en Create/Update y autoritativa bajo el lock transaccional
/// de Authorize, antes de cualquier efecto económico.
/// </summary>
internal static class SalesReturnInvoiceEligibility
{
    public const string NotReturnableMessage = "Solo se pueden devolver facturas autorizadas.";

    public const string ConsumerFinalRestrictionMessage =
        "No se pueden emitir notas de crédito sobre facturas a Consumidor Final emitidas desde el 01/01/2026 y transmitidas al SRI (NAC-DGERCGC25-00000014, reformada por NAC-DGERCGC25-00000017).";

    public static async Task<string?> GetErrorAsync(
        SalesInvoice invoice,
        IElectronicDocumentRepository electronicDocuments,
        CancellationToken ct
    )
    {
        if (invoice.Status != SalesInvoiceStatus.Authorized)
            return NotReturnableMessage;

        // Snapshot original, nunca el maestro actual ni el nombre del receptor.
        if (invoice.IssueDate < new DateOnly(2026, 1, 1)
            || invoice.Customer.IdentificationType != TaxIdentification.SriConsumidorFinal
            || !TaxIdentification.Create(invoice.Customer.IdentificationType, invoice.Customer.TaxId).IsConsumidorFinal())
            return null;

        var document = await electronicDocuments.GetBySourceAsync(invoice.TenantId, "Sales", invoice.Id, ct);
        if (document is null)
            return null;
        await electronicDocuments.ReloadAsync(document, ct);

        // Autoridad existente sobre certeza de ausencia de intento externo (ADR-036).
        // Signed y DeadLetter ambiguos se protegen igual que los estados transmitidos.
        var state = document.CurrentState == ElectronicDocumentState.DeadLetter
            ? document.PreDeadLetterState
            : document.CurrentState;
        return state is not (ElectronicDocumentState.Discarded or ElectronicDocumentState.XmlGenerated)
            && !document.CanBeDiscarded
            ? ConsumerFinalRestrictionMessage
            : null;
    }
}

// ── Shared pending-balance validation ──────────────────────────────────

/// <summary>
/// Única fuente de verdad de "cuánto queda por devolver" de una línea de factura (ADR-053 §15): lo
/// ya devuelto = devoluciones <c>Authorized</c> (vía
/// <c>ISalesReturnRepository.GetReturnedBalanceByInvoiceDetailAsync</c>) + las líneas previas del
/// mismo documento sobre esa línea original. Consumida por el chequeo preventivo al crear/editar el
/// <c>Draft</c> (<see cref="SalesReturnLineBuilder"/>) y por la revalidación autoritativa bajo lock en
/// <c>AuthorizeSalesReturnHandler</c>; el cálculo y el mensaje no se duplican.
/// </summary>
internal static class SalesReturnPendingBalanceGuard
{
    public static async Task<(FiscalLineBalance AlreadyReturned, string? Error)> LoadAsync(
        ISalesReturnRepository returnRepo,
        Guid tenantId,
        SalesInvoiceDetail originalLine,
        FiscalLineBalance sameDocument,
        decimal requestedQuantity,
        CancellationToken ct
    )
    {
        var alreadyReturned = (
            await returnRepo.GetReturnedBalanceByInvoiceDetailAsync(tenantId, originalLine.Id, ct)
        ).Plus(sameDocument);
        var remaining = originalLine.Quantity - alreadyReturned.Quantity;
        if (requestedQuantity > remaining)
            return (
                alreadyReturned,
                $"Línea '{originalLine.Description}': la cantidad solicitada ({requestedQuantity}) "
                    + $"excede el remanente devolvible ({remaining})."
            );
        return (alreadyReturned, null);
    }

    /// <summary>Importes ya asignados en este documento a la misma línea original.</summary>
    public static FiscalLineBalance SameDocument(
        IEnumerable<SalesReturnDetail> lines,
        Guid originalInvoiceDetailId
    ) =>
        lines
            .Where(l => l.OriginalInvoiceDetailId == originalInvoiceDetailId)
            .Aggregate(FiscalLineBalance.None, (sum, l) => sum.Plus(l.FiscalBalance));
}

// ── Shared line-building helper ────────────────────────────────────────

file static class SalesReturnLineBuilder
{
    /// <summary>
    /// Valida y construye las líneas de una devolución contra la factura origen: cada línea debe
    /// pertenecer a esa factura y su cantidad no puede exceder el remanente devolvible
    /// (<see cref="SalesReturnPendingBalanceGuard"/>). Snapshot e importes salen de la línea de
    /// factura original y de su saldo pendiente (<see cref="SalesReturnDetail.Create"/>, ADR-053
    /// §15) — nunca se resuelven de nuevo contra el ítem vigente.
    /// </summary>
    public static async Task<LinesBuildResult> BuildAsync(
        List<SalesReturnLineInput> inputs,
        Guid returnId,
        SalesInvoice invoice,
        Guid tenantId,
        ISalesReturnRepository returnRepo,
        int quantityDecimals,
        CancellationToken ct
    )
    {
        var lines = new List<SalesReturnDetail>();
        foreach (var input in inputs)
        {
            var originalLine = invoice.Lines.FirstOrDefault(l => l.Id == input.InvoiceDetailId);
            if (originalLine is null)
                return new(
                    null!,
                    Result<SalesReturnDto>.ValidationFailure(
                        "La línea indicada no pertenece a la factura seleccionada."
                    )
                );
            if (
                SalesLineCommercialRules.QuantityScaleError(
                    originalLine.Description,
                    input.Quantity,
                    quantityDecimals
                ) is { } scaleError
            )
                return new(null!, Result<SalesReturnDto>.ValidationFailure(scaleError));

            var (alreadyReturned, error) = await SalesReturnPendingBalanceGuard.LoadAsync(
                returnRepo,
                tenantId,
                originalLine,
                SalesReturnPendingBalanceGuard.SameDocument(lines, originalLine.Id),
                input.Quantity,
                ct
            );
            if (error is not null)
                return new(null!, Result<SalesReturnDto>.ValidationFailure(error));

            // SALES-PRESENTATIONS-02: la devolución mantiene SIEMPRE la misma presentación de la
            // venta original (heredada por SalesReturnDetail.Create).
            lines.Add(
                SalesReturnDetail.Create(
                    returnId,
                    tenantId,
                    originalLine,
                    invoice.DeclaredBalance(originalLine),
                    alreadyReturned,
                    input.Quantity
                )
            );
        }
        return new(lines, null);
    }

    public sealed record LinesBuildResult(
        List<SalesReturnDetail> Lines,
        Result<SalesReturnDto>? Error
    );
}
