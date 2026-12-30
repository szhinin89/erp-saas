using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// PEDIDOS-VENTA-V1 F1 — consultas de solo lectura de la sucursal activa.

public sealed record GetSalesOrderListQuery(
    string? Search = null,
    SalesOrderOperationalState? State = null,
    Guid? CustomerId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 25
) : IRequest<Result<SalesOrderListResponse>>, IBranchScopedRequest;

public sealed record GetSalesOrderByIdQuery(Guid Id)
    : IRequest<Result<SalesOrderDto>>,
        IBranchScopedRequest;

public sealed record GetSalesOrderHistoryQuery(Guid Id)
    : IRequest<Result<IReadOnlyList<SalesOrderHistoryEntryDto>>>,
        IBranchScopedRequest;

/// <summary>Búsqueda de ítems para preparar un pedido (D-2), sin costos.</summary>
public sealed record SearchSalesOrderItemsQuery(
    string Query,
    Guid? WarehouseId = null,
    int PageSize = 10,
    Guid? CustomerId = null
) : IRequest<Result<IReadOnlyList<SalesOrderItemSearchResultDto>>>, IBranchScopedRequest;

public sealed class GetSalesOrderListValidator : AbstractValidator<GetSalesOrderListQuery>
{
    public GetSalesOrderListValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.State).IsInEnum();
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x)
            .Must(x => x.FromDate is null || x.ToDate is null || x.FromDate <= x.ToDate)
            .WithMessage("La fecha inicial no puede ser posterior a la final.");
    }
}

public sealed class GetSalesOrderListHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IRequestHandler<GetSalesOrderListQuery, Result<SalesOrderListResponse>>
{
    public async Task<Result<SalesOrderListResponse>> Handle(
        GetSalesOrderListQuery q,
        CancellationToken ct
    )
    {
        var (items, total) = await orders.SearchAsync(
            tenant.TenantId,
            new SalesOrderSearchCriteria(
                branch.BranchId,
                q.Search,
                q.State,
                q.CustomerId,
                q.FromDate,
                q.ToDate
            ),
            q.Page,
            q.PageSize,
            ct
        );
        var invoices = (
            await links.GetByOrdersAsync(tenant.TenantId, items.Select(o => o.Id).ToList(), ct)
        ).ToLookup(l => l.Link.OrderId);
        return Result<SalesOrderListResponse>.Success(
            new SalesOrderListResponse(
                items.Select(o => SalesOrderMapper.ToListItem(o, invoices[o.Id].ToList())).ToList(),
                total,
                q.Page,
                q.PageSize
            )
        );
    }
}

public sealed class GetSalesOrderByIdHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    IItemRepository items,
    ICurrentTenant tenant,
    ICurrentBranch branch
) : IRequestHandler<GetSalesOrderByIdQuery, Result<SalesOrderDto>>
{
    public async Task<Result<SalesOrderDto>> Handle(
        GetSalesOrderByIdQuery q,
        CancellationToken ct
    )
    {
        var order = await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, q.Id, ct);
        return order is null
            ? Result<SalesOrderDto>.NotFound(SalesOrderMessages.NotFound)
            : Result<SalesOrderDto>.Success(
                SalesOrderMapper.ToDto(
                    order,
                    await PresentationsAsync(order, ct),
                    await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct)
                )
            );
    }

    /// <summary>
    /// Presentaciones activas de los ítems del propio pedido, solo en borrador. No altera ningún
    /// valor registrado.
    /// </summary>
    private async Task<
        Dictionary<Guid, IReadOnlyList<SalesOrderPresentationDto>>
    > PresentationsAsync(SalesOrder order, CancellationToken ct)
    {
        var result = new Dictionary<Guid, IReadOnlyList<SalesOrderPresentationDto>>();
        if (order.Status != SalesOrderStatus.Draft)
            return result;
        foreach (var itemId in order.Lines.Select(l => l.ItemId).Distinct())
        {
            var item = await items.GetByIdAsync(itemId, tenant.TenantId, ct);
            if (item is null || item.CompanyId != order.CompanyId)
                continue;
            result[itemId] = item
                .PackagingLevels.Where(p => p.IsActive)
                .OrderBy(p => p.Level)
                .Select(p => new SalesOrderPresentationDto(
                    p.Id,
                    p.Name,
                    p.UomCode,
                    p.BaseQuantity
                ))
                .ToList();
        }
        return result;
    }
}

public sealed class GetSalesOrderHistoryHandler(
    ISalesOrderRepository orders,
    IAuditReader<SalesOrderAudit> audits,
    ICurrentTenant tenant,
    ICurrentBranch branch
)
    : IRequestHandler<
        GetSalesOrderHistoryQuery,
        Result<IReadOnlyList<SalesOrderHistoryEntryDto>>
    >
{
    private const int MaxEntries = 200;

    public async Task<Result<IReadOnlyList<SalesOrderHistoryEntryDto>>> Handle(
        GetSalesOrderHistoryQuery q,
        CancellationToken ct
    )
    {
        // El alcance lo decide el pedido: sin acceso a él no se lee su auditoría.
        if (await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, q.Id, ct) is null)
            return Result<IReadOnlyList<SalesOrderHistoryEntryDto>>.NotFound(
                SalesOrderMessages.NotFound
            );

        var entries = await audits.GetByEntityAsync(tenant.TenantId, q.Id, MaxEntries, ct);
        return Result<IReadOnlyList<SalesOrderHistoryEntryDto>>.Success(
            entries.Select(SalesOrderMapper.ToHistoryEntry).ToList()
        );
    }
}

/// <summary>
/// Reutiliza la búsqueda oficial de ventas (alcance, precios y disponibilidad) y solo reduce su
/// respuesta: nunca devuelve el costo promedio.
/// </summary>
public sealed class SearchSalesOrderItemsHandler(ISender sender)
    : IRequestHandler<
        SearchSalesOrderItemsQuery,
        Result<IReadOnlyList<SalesOrderItemSearchResultDto>>
    >
{
    public async Task<Result<IReadOnlyList<SalesOrderItemSearchResultDto>>> Handle(
        SearchSalesOrderItemsQuery q,
        CancellationToken ct
    )
    {
        var found = await sender.Send(
            new SearchItemsForInvoiceQuery(q.Query, q.WarehouseId, q.PageSize, q.CustomerId),
            ct
        );
        if (!found.IsSuccess)
            return Result<IReadOnlyList<SalesOrderItemSearchResultDto>>.ValidationFailure(
                found.Error!,
                found.Code
            );

        return Result<IReadOnlyList<SalesOrderItemSearchResultDto>>.Success(
            found.Value!.Select(ToOrderResult).ToList()
        );
    }

    private static SalesOrderItemSearchResultDto ToOrderResult(InvoiceItemSearchResultDto r) =>
        new(
            r.Id,
            r.Sku,
            r.Description,
            r.ProductFamilyName,
            r.UomAbbrev,
            r.ParticipatesInInventory,
            r.StockControlEnabled,
            r.WarehouseName,
            r.AvailableStock,
            r.SalePriceWithoutTax,
            r.FinalSalePrice,
            r.VatDisplay,
            r.IceDisplay,
            r.VatCode,
            r.IceCode,
            r.BaseUomCode,
            r.PackagingLevels,
            r.MatchedPackagingLevelId,
            r.PriceListName,
            r.DiscountDescription,
            r.DiscountedSalePriceWithoutTax,
            r.DiscountedFinalSalePrice,
            r.PresentationPrice
        );
}
