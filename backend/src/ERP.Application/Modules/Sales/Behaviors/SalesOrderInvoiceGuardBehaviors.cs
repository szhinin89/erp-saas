using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Modules.Sales.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Sales.Behaviors;

// PEDIDOS-VENTA-V1 F1-B — controles previos a tres comandos de Facturación, aplicados únicamente a
// facturas con vínculo de pedido. Una venta directa pasa sin cambios. Corren dentro de los
// controles de empresa y sucursal; la exclusión por factura cubre toda la operación protegida.

internal static class SalesOrderInvoiceGuard
{
    public const string Released =
        "Esta factura fue liberada de su pedido de venta: no puede modificarse ni autorizarse. "
        + "Genere una nueva factura desde el pedido.";
    public const string Locked =
        "Los datos comerciales de esta factura provienen de un pedido de venta y no pueden "
        + "modificarse. Solo pueden completarse datos legales, de cobro y la fecha de emisión.";

    public static Result<SalesInvoiceDto> Rejected(string message, string code) =>
        Result<SalesInvoiceDto>.ValidationFailure(message, code);

    /// <summary>
    /// Toma la exclusión de una factura con vínculo y entrega su vínculo vigente a la operación.
    /// </summary>
    public static async Task<Result<SalesInvoiceDto>> RunAsync(
        ISalesOrderInvoiceLinkRepository links,
        Guid tenantId,
        Guid invoiceId,
        Func<Task<Result<SalesInvoiceDto>>> directSale,
        Func<SalesInvoiceOrderOrigin, Task<Result<SalesInvoiceDto>>> fromOrder,
        CancellationToken ct
    )
    {
        // Factura y vínculo nacen en la misma transacción: sin vínculo, la venta es directa.
        if (await links.GetByInvoiceAsync(tenantId, invoiceId, ct) is null)
            return await directSale();

        await using var exclusion = await links.LockInvoiceAsync(invoiceId, ct);
        var origin = await links.GetByInvoiceAsync(tenantId, invoiceId, ct);
        return origin is null ? await directSale() : await fromOrder(origin);
    }
}

/// <summary>Rechaza cualquier cambio de datos comerciales de una factura originada en un pedido.</summary>
public sealed class SalesOrderInvoiceUpdateGuardBehavior(
    ISalesOrderInvoiceLinkRepository links,
    ICompanyPrecisionPolicyProvider precisionPolicy,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IPipelineBehavior<UpdateSalesDraftCommand, Result<SalesInvoiceDto>>
{
    public Task<Result<SalesInvoiceDto>> Handle(
        UpdateSalesDraftCommand request,
        RequestHandlerDelegate<Result<SalesInvoiceDto>> next,
        CancellationToken ct
    ) =>
        SalesOrderInvoiceGuard.RunAsync(
            links,
            tenant.TenantId,
            request.Id,
            () => next(ct),
            async origin =>
            {
                // Una factura de otra sucursal la resuelve el handler oficial (no encontrada).
                if (origin.Link.BranchId != branch.BranchId)
                    return await next(ct);
                if (origin.Link.IsReleased)
                    return SalesOrderInvoiceGuard.Rejected(
                        SalesOrderInvoiceGuard.Released,
                        ApiResponseCodes.SalesOrders.InvoiceReleased
                    );
                if (await ChangesCommercialDataAsync(request, ct))
                    return SalesOrderInvoiceGuard.Rejected(
                        SalesOrderInvoiceGuard.Locked,
                        ApiResponseCodes.SalesOrders.CommercialDataLocked
                    );
                request.FromSalesOrder = true;
                return await next(ct);
            },
            ct
        );

    /// <summary>
    /// Compara cliente, condición de pago y líneas (ítem, descripción, bodega, presentación,
    /// cantidad, precio, descuento y código de IVA) contra lo registrado.
    /// </summary>
    private async Task<bool> ChangesCommercialDataAsync(
        UpdateSalesDraftCommand request,
        CancellationToken ct
    )
    {
        var current = await links.GetCommercialDataAsync(tenant.TenantId, request.Id, ct);
        if (current is null)
            return true;
        if (request.CustomerId != current.CustomerId
            || (request.PaymentTermId is { } term && term != current.PaymentTermId)
            || request.Lines is null
            || request.Lines.Count != current.Lines.Count)
            return true;

        // Misma normalización de precio que aplica el borrador oficial antes de guardar.
        var decimals = (await precisionPolicy.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;
        return request.Lines.Zip(current.Lines).Any(pair =>
        {
            var (sent, saved) = pair;
            return sent.ItemId != saved.ItemId
                || !string.Equals(sent.Description?.Trim(), saved.Description, StringComparison.Ordinal)
                || Normalize(sent.WarehouseId) != saved.WarehouseId
                || Normalize(sent.PackagingLevelId) != saved.PackagingLevelId
                || sent.Quantity != saved.Quantity
                || Math.Round(sent.UnitPrice, decimals, MidpointRounding.AwayFromZero)
                    != saved.UnitPrice
                || sent.DiscountPct != saved.DiscountPct
                || !string.Equals(sent.VatCode?.Trim(), saved.VatCode, StringComparison.Ordinal);
        });
    }

    private static Guid? Normalize(Guid? id) => id == Guid.Empty ? null : id;
}

/// <summary>
/// El cálculo en pantalla de un borrador nacido de un pedido usa la misma referencia de precio que su
/// guardado. El origen se verifica aquí; una venta directa no cambia.
/// </summary>
public sealed class SalesOrderInvoiceCalculationBehavior(
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IPipelineBehavior<CalculateSalesInvoiceQuery, Result<SalesOrderCalculationDto>>
{
    public async Task<Result<SalesOrderCalculationDto>> Handle(
        CalculateSalesInvoiceQuery request,
        RequestHandlerDelegate<Result<SalesOrderCalculationDto>> next,
        CancellationToken ct
    )
    {
        if (request.InvoiceId is { } invoiceId)
        {
            var origin = await links.GetByInvoiceAsync(tenant.TenantId, invoiceId, ct);
            request.FromSalesOrder = origin?.Link.BranchId == branch.BranchId;
        }
        return await next(ct);
    }
}

/// <summary>El descuento global cambia datos comerciales: no se admite con origen en un pedido.</summary>
public sealed class SalesOrderInvoiceDiscountGuardBehavior(
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IPipelineBehavior<ApplySalesDiscountCommand, Result<SalesInvoiceDto>>
{
    public Task<Result<SalesInvoiceDto>> Handle(
        ApplySalesDiscountCommand request,
        RequestHandlerDelegate<Result<SalesInvoiceDto>> next,
        CancellationToken ct
    ) =>
        SalesOrderInvoiceGuard.RunAsync(
            links,
            tenant.TenantId,
            request.InvoiceId,
            () => next(ct),
            async origin =>
                origin.Link.BranchId != branch.BranchId
                    ? await next(ct)
                    : SalesOrderInvoiceGuard.Rejected(
                        origin.Link.IsReleased
                            ? SalesOrderInvoiceGuard.Released
                            : SalesOrderInvoiceGuard.Locked,
                        origin.Link.IsReleased
                            ? ApiResponseCodes.SalesOrders.InvoiceReleased
                            : ApiResponseCodes.SalesOrders.CommercialDataLocked
                    ),
            ct
        );
}

/// <summary>
/// Un borrador liberado no se autoriza. La exclusión se mantiene hasta terminar la autorización, de
/// modo que una liberación simultánea espera y encuentra la factura ya autorizada.
/// </summary>
public sealed class SalesOrderInvoiceAuthorizationGuardBehavior(
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IPipelineBehavior<AuthorizeSalesInvoiceCommand, Result<SalesInvoiceDto>>
{
    public Task<Result<SalesInvoiceDto>> Handle(
        AuthorizeSalesInvoiceCommand request,
        RequestHandlerDelegate<Result<SalesInvoiceDto>> next,
        CancellationToken ct
    ) =>
        SalesOrderInvoiceGuard.RunAsync(
            links,
            tenant.TenantId,
            request.InvoiceId,
            () => next(ct),
            async origin =>
                origin.Link.BranchId == branch.BranchId && origin.Link.IsReleased
                    ? SalesOrderInvoiceGuard.Rejected(
                        SalesOrderInvoiceGuard.Released,
                        ApiResponseCodes.SalesOrders.InvoiceReleased
                    )
                    : await next(ct),
            ct
        );
}
