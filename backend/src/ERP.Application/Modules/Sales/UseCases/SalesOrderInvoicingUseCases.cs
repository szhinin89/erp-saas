using System.Globalization;
using System.Text;
using ERP.Application.Common;
using ERP.Application.Common.Idempotency;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// PEDIDOS-VENTA-V1 F1-B (ADR-049 §17) — carga completa del pedido en el borrador oficial de factura,
// trazabilidad y liberación documental. Facturación conserva sus reglas, cálculos y efectos.

public sealed record GetSalesOrderInvoicesQuery(Guid OrderId)
    : IRequest<Result<SalesOrderInvoicesDto>>,
        IBranchScopedRequest;

/// <summary>Origen de una factura; resultado null cuando es una venta directa.</summary>
public sealed record GetSalesInvoiceOrderOriginQuery(Guid InvoiceId)
    : IRequest<Result<SalesInvoiceOrderOriginDto?>>,
        IBranchScopedRequest;

public sealed record PreviewSalesOrderInvoiceQuery(Guid OrderId)
    : IRequest<Result<SalesOrderInvoicePreviewDto>>,
        IBranchScopedRequest;

/// <param name="OrderId">Pedido en borrador de la sucursal activa.</param>
/// <param name="ConfirmationToken">
/// Valores confirmados en la comparación previa; obligatorio si la factura difiere del pedido.
/// </param>
public sealed record CreateSalesOrderInvoiceCommand(Guid OrderId, string? ConfirmationToken = null)
    : IRequest<Result<SalesOrderInvoiceCreatedDto>>,
        IBranchScopedRequest;

public sealed record ReleaseSalesOrderInvoiceCommand(Guid OrderId, Guid InvoiceId, string Reason)
    : IRequest<Result<SalesOrderInvoicesDto>>,
        IBranchScopedRequest;

public sealed class CreateSalesOrderInvoiceValidator
    : AbstractValidator<CreateSalesOrderInvoiceCommand>
{
    public CreateSalesOrderInvoiceValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.ConfirmationToken).MaximumLength(128);
    }
}

public sealed class ReleaseSalesOrderInvoiceValidator
    : AbstractValidator<ReleaseSalesOrderInvoiceCommand>
{
    public ReleaseSalesOrderInvoiceValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.InvoiceId).NotEmpty();
        // El motivo vacío se responde con su código propio desde el handler.
        RuleFor(x => x.Reason).MaximumLength(SalesOrder.ReasonMaxLen);
    }
}

/// <summary>Huella de los valores comerciales y tributarios de un documento, para DT-2.</summary>
internal static class SalesOrderInvoiceValues
{
    public static string Token(SalesOrderTotals totals)
    {
        static string N(decimal? value) =>
            value?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "-";

        var text = new StringBuilder()
            .Append(N(totals.Subtotal)).Append('|')
            .Append(N(totals.TotalDiscount)).Append('|')
            .Append(N(totals.TaxableBase)).Append('|')
            .Append(N(totals.TotalAmount));
        foreach (var tax in totals.Taxes)
            text.Append('|').Append(tax.TaxCode).Append(':').Append(tax.TaxRateCode)
                .Append(':').Append(N(tax.Rate)).Append(':').Append(N(tax.TaxableBase))
                .Append(':').Append(N(tax.TaxAmount));
        return CanonicalRequestFingerprint.Compute(text.ToString());
    }

    /// <summary>Totales de un borrador ya calculado por Facturación, con la misma agregación.</summary>
    public static SalesOrderTotals Of(SalesInvoice invoice) =>
        SalesOrderTotals.From(invoice.Lines.OrderBy(l => l.SortOrder).Select(SalesOrderTaxCalculator.AmountsOf));
}

public sealed class GetSalesOrderInvoicesHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IRequestHandler<GetSalesOrderInvoicesQuery, Result<SalesOrderInvoicesDto>>
{
    public async Task<Result<SalesOrderInvoicesDto>> Handle(
        GetSalesOrderInvoicesQuery q,
        CancellationToken ct
    )
    {
        var order = await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, q.OrderId, ct);
        if (order is null)
            return Result<SalesOrderInvoicesDto>.NotFound(SalesOrderMessages.NotFound);
        var history = await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct);
        return Result<SalesOrderInvoicesDto>.Success(
            new SalesOrderInvoicesDto(
                SalesOrderBillingDto.From(order.Status, history),
                history.Select(SalesOrderInvoiceLinkDto.From).ToList()
            )
        );
    }
}

public sealed class GetSalesInvoiceOrderOriginHandler(
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IRequestHandler<GetSalesInvoiceOrderOriginQuery, Result<SalesInvoiceOrderOriginDto?>>
{
    public async Task<Result<SalesInvoiceOrderOriginDto?>> Handle(
        GetSalesInvoiceOrderOriginQuery q,
        CancellationToken ct
    )
    {
        var origin = await links.GetByInvoiceAsync(tenant.TenantId, q.InvoiceId, ct);
        return Result<SalesInvoiceOrderOriginDto?>.Success(
            origin is null || origin.Link.BranchId != branch.BranchId
                ? null
                : new SalesInvoiceOrderOriginDto(
                    origin.Link.OrderId,
                    origin.OrderNumber,
                    origin.Link.IsReleased
                )
        );
    }
}

public sealed class PreviewSalesOrderInvoiceHandler
    : IRequestHandler<PreviewSalesOrderInvoiceQuery, Result<SalesOrderInvoicePreviewDto>>
{
    private readonly ISalesOrderRepository _orders;
    private readonly SalesOrderLineBuilder _builder;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;

    public PreviewSalesOrderInvoiceHandler(
        ISalesOrderRepository orders,
        IBusinessPartnerRepository partners,
        IBusinessPartnerRoleRepository roles,
        IPaymentTermDefaultResolver paymentTerms,
        IItemRepository items,
        IWarehouseRepository warehouses,
        IPricingResolver pricing,
        ISriTaxResolver taxes,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        ICompanySpecialTaxResponsibilityRepository companyTaxes,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b
    )
    {
        _orders = orders;
        _builder = new(partners, roles, paymentTerms, items, warehouses, pricing, taxes,
            preferences, precision, companyTaxes, t, c, b);
        _t = t;
        _b = b;
    }

    public async Task<Result<SalesOrderInvoicePreviewDto>> Handle(
        PreviewSalesOrderInvoiceQuery q,
        CancellationToken ct
    )
    {
        var order = await _orders.GetByIdAsync(_t.TenantId, _b.BranchId, q.OrderId, ct);
        if (order is null)
            return Result<SalesOrderInvoicePreviewDto>.NotFound(SalesOrderMessages.NotFound);
        if (order.Status != SalesOrderStatus.Draft)
            return Result<SalesOrderInvoicePreviewDto>.ValidationFailure(
                SalesOrderMessages.NotBillable,
                ApiResponseCodes.SalesOrders.InvalidState
            );

        var inputs = order
            .Lines.Select(l => new SalesOrderLineInput(
                null,
                l.ItemId,
                l.Quantity,
                l.UnitPrice,
                l.DiscountPct,
                l.WarehouseId,
                l.PackagingLevelId,
                l.Description,
                l.Notes
            ))
            .ToList();
        var built = await _builder.BuildLinesAsync(order.CustomerId, inputs, true, ct);
        if (built.Error is not null)
            return Result<SalesOrderInvoicePreviewDto>.ValidationFailure(built.Error);

        var current = SalesOrderTotals.From(built.Lines!.Select(l => l.Amounts));
        var token = SalesOrderInvoiceValues.Token(current);
        return Result<SalesOrderInvoicePreviewDto>.Success(
            new SalesOrderInvoicePreviewDto(
                order.Totals,
                current,
                token != SalesOrderInvoiceValues.Token(order.Totals),
                token
            )
        );
    }
}

/// <summary>
/// Una sola factura vigente por pedido: con el pedido bloqueado se reutiliza el borrador existente o
/// se crea con el comando oficial de Facturación, y el vínculo se guarda en la misma transacción.
/// Cualquier rechazo revierte factura y vínculo.
/// </summary>
public sealed class CreateSalesOrderInvoiceHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    ISalesInvoiceRepository invoices,
    IUnitOfWork unitOfWork,
    ISender sender,
    ICompanyClock clock,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentBranch branch,
    ICurrentUser user
) : IRequestHandler<CreateSalesOrderInvoiceCommand, Result<SalesOrderInvoiceCreatedDto>>
{
    public async Task<Result<SalesOrderInvoiceCreatedDto>> Handle(
        CreateSalesOrderInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var result = await CreateAsync(cmd, ct);
            if (result.IsSuccess)
            {
                await unitOfWork.CommitAsync(ct);
                return result;
            }
            await unitOfWork.RollbackAsync(ct);
            unitOfWork.ClearChangeTracker();
            return result;
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearChangeTracker();
            throw;
        }
    }

    private async Task<Result<SalesOrderInvoiceCreatedDto>> CreateAsync(
        CreateSalesOrderInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        await orders.LockForUpdateAsync(tenant.TenantId, branch.BranchId, cmd.OrderId, ct);
        var order = await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, cmd.OrderId, ct);
        if (order is null)
            return Result<SalesOrderInvoiceCreatedDto>.NotFound(SalesOrderMessages.NotFound);
        if (order.Status != SalesOrderStatus.Draft)
            return Reject(SalesOrderMessages.NotBillable, ApiResponseCodes.SalesOrders.InvalidState);

        var history = await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct);
        if (history.FirstOrDefault(l => l.Link.IsOpen) is { } open)
        {
            if (open.InvoiceStatus == SalesInvoiceStatus.Draft)
                return Result<SalesOrderInvoiceCreatedDto>.Success(
                    new(open.Link.InvoiceId, true)
                );
            if (open.InvoiceStatus == SalesInvoiceStatus.Authorized)
                return Reject(
                    $"El pedido ya está facturado en {open.InvoiceNumber}.",
                    ApiResponseCodes.SalesOrders.AlreadyInvoiced
                );

            // Factura anulada: el vínculo se cierra antes de registrar el nuevo (índice único).
            var annulled = await links.GetOpenByOrderAsync(tenant.TenantId, order.Id, ct);
            annulled!.CloseAsInvoiceCancelled(user.UserId);
            await links.SaveChangesAsync(ct);
        }

        var today = await clock.TodayAsync(company.CompanyId, tenant.TenantId, ct);
        var draft = await sender.Send(ToDraftCommand(order, today), ct);
        if (!draft.IsSuccess)
            return Result<SalesOrderInvoiceCreatedDto>.Failure(draft.Error!, draft.Code);

        var invoice = await invoices.GetByIdAsync(tenant.TenantId, draft.Value!.Id, ct);
        var confirmed =
            cmd.ConfirmationToken ?? SalesOrderInvoiceValues.Token(order.Totals);
        if (invoice is null || SalesOrderInvoiceValues.Token(SalesOrderInvoiceValues.Of(invoice)) != confirmed)
            return Reject(
                "La factura difiere de los valores confirmados. Revise las diferencias y confirme nuevamente.",
                ApiResponseCodes.SalesOrders.DifferencesUnconfirmed
            );

        await links.AddAsync(SalesOrderInvoiceLink.Create(order, invoice.Id, user.UserId), ct);
        order.RecordInvoiceLinked(invoice.InvoiceNumber, user.UserId);
        await links.SaveChangesAsync(ct);
        return Result<SalesOrderInvoiceCreatedDto>.Success(new(invoice.Id, false));
    }

    /// <summary>Datos comerciales del pedido; impuestos y validaciones los resuelve Facturación.</summary>
    private static CreateSalesDraftCommand ToDraftCommand(SalesOrder order, DateOnly issueDate) =>
        new(
            order.CustomerId,
            issueDate,
            order
                .Lines.Select(l => new SalesLineInput(
                    l.ItemId,
                    InvoiceDescription(l),
                    l.Quantity,
                    l.UnitPrice,
                    l.VatCode,
                    l.Notes,
                    l.DiscountPct,
                    null,
                    l.WarehouseId,
                    l.PackagingLevelId
                ))
                .ToList(),
            Notes: order.Notes,
            PaymentTermId: order.PaymentTermId
        );

    /// <summary>
    /// El pedido admite más texto que la factura: si «SKU — descripción» excede el límite del comprobante se
    /// envía solo la descripción completa. El SKU viaja en su campo propio; nunca se trunca.
    /// </summary>
    private static string InvoiceDescription(SalesOrderLine line)
    {
        var prefix = $"{line.ItemSku} — ";
        return line.Description.Length > SalesInvoiceDetail.DescriptionMaxLen
            && line.Description.StartsWith(prefix, StringComparison.Ordinal)
            ? line.Description[prefix.Length..]
            : line.Description;
    }

    private static Result<SalesOrderInvoiceCreatedDto> Reject(string error, string code) =>
        Result<SalesOrderInvoiceCreatedDto>.ValidationFailure(error, code);
}

/// <summary>
/// DEC-04 — liberación manual: solo con la factura en borrador. La exclusión por factura impide que
/// una autorización simultánea y la liberación prosperen a la vez. El borrador se conserva.
/// </summary>
public sealed class ReleaseSalesOrderInvoiceHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    ISalesInvoiceRepository invoices,
    IUnitOfWork unitOfWork,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentBranch branch,
    ICurrentUser user
) : IRequestHandler<ReleaseSalesOrderInvoiceCommand, Result<SalesOrderInvoicesDto>>
{
    public async Task<Result<SalesOrderInvoicesDto>> Handle(
        ReleaseSalesOrderInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(cmd.Reason))
            return Reject(
                "El motivo de la liberación es obligatorio.",
                ApiResponseCodes.SalesOrders.ReasonRequired
            );

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var result = await ReleaseAsync(cmd, ct);
            if (result.IsSuccess)
            {
                await unitOfWork.CommitAsync(ct);
                return result;
            }
            await unitOfWork.RollbackAsync(ct);
            unitOfWork.ClearChangeTracker();
            return result;
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearChangeTracker();
            throw;
        }
    }

    private async Task<Result<SalesOrderInvoicesDto>> ReleaseAsync(
        ReleaseSalesOrderInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        await orders.LockForUpdateAsync(tenant.TenantId, branch.BranchId, cmd.OrderId, ct);
        var order = await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, cmd.OrderId, ct);
        if (order is null)
            return Result<SalesOrderInvoicesDto>.NotFound(SalesOrderMessages.NotFound);

        var link = await links.GetOpenByOrderAsync(tenant.TenantId, order.Id, ct);
        if (link is null || link.InvoiceId != cmd.InvoiceId)
            return Reject(
                "La factura indicada no está vigente para este pedido.",
                ApiResponseCodes.SalesOrders.LinkNotActive
            );

        // Orden de bloqueos: pedido, exclusión de la factura y fila de la factura.
        await links.LockInvoiceInTransactionAsync(link.InvoiceId, ct);
        var status = await invoices.GetCurrentStatusAsync(
            tenant.TenantId,
            company.CompanyId,
            link.InvoiceId,
            true,
            ct
        );
        if (status != SalesInvoiceStatus.Draft)
            return Reject(
                "Solo puede liberarse una factura en borrador.",
                ApiResponseCodes.SalesOrders.InvoiceNotDraft
            );

        var number = (await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct))
            .First(l => l.Link.InvoiceId == link.InvoiceId)
            .InvoiceNumber;
        link.Release(cmd.Reason, user.UserId);
        order.RecordInvoiceReleased(number, cmd.Reason, user.UserId);
        await links.SaveChangesAsync(ct);

        var history = await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct);
        return Result<SalesOrderInvoicesDto>.Success(
            new SalesOrderInvoicesDto(
                SalesOrderBillingDto.From(order.Status, history),
                history.Select(SalesOrderInvoiceLinkDto.From).ToList()
            )
        );
    }

    private static Result<SalesOrderInvoicesDto> Reject(string error, string code) =>
        Result<SalesOrderInvoicesDto>.ValidationFailure(error, code);
}
