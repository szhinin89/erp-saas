using ERP.Application.Common.Idempotency;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.Interfaces;

namespace ERP.Application.Modules.Sales;

/// <summary>Proyecta los valores registrados del pedido: nunca recalcula precios ni impuestos.</summary>
internal static class SalesOrderMapper
{
    public static SalesOrderDto ToDto(
        SalesOrder order,
        IReadOnlyDictionary<Guid, IReadOnlyList<SalesOrderPresentationDto>>? presentations = null,
        IReadOnlyList<SalesOrderLinkedInvoice>? links = null
    )
    {
        // ADR-053 §20 — importes de línea presentados: proyección declarada de las líneas exactas.
        var lines = order.Lines;
        var declared = SalesOrderTotals.DeclaredLines(lines.Select(l => l.Amounts).ToList());
        return new(
            order.Id,
            order.OrderNumber,
            order.OrderDate,
            order.Status.ToString(),
            order.CustomerId,
            order.CustomerName,
            order.CustomerTaxId,
            order.PaymentTermId,
            order.PaymentTermName,
            order.Notes,
            order.Totals,
            order.RowVersion,
            order.CancelledReason,
            order.CancelledAt,
            order.CreatedAt,
            order.UpdatedAt,
            lines
                .Select((l, index) =>
                    ToLineDto(l, declared[index], presentations?.GetValueOrDefault(l.ItemId) ?? [])
                )
                .ToList(),
            SalesOrderBillingDto.From(order.Status, links ?? [])
        );
    }

    public static SalesOrderListItemDto ToListItem(
        SalesOrder order,
        IReadOnlyList<SalesOrderLinkedInvoice> links
    ) =>
        new(
            order.Id,
            order.OrderNumber,
            order.OrderDate,
            order.Status.ToString(),
            order.CustomerId,
            order.CustomerName,
            order.CustomerTaxId,
            order.Lines.Count,
            order.TotalAmount,
            SalesOrderBillingDto.From(order.Status, links)
        );

    public static SalesOrderHistoryEntryDto ToHistoryEntry(SalesOrderAudit audit) =>
        new(
            audit.Id,
            audit.Action,
            audit.UserName,
            audit.OccurredAtUtc,
            audit.Reason,
            audit.TotalAmount,
            Read(audit.PreviousSnapshot),
            Read(audit.NewSnapshot)
        );

    private static SalesOrderSnapshot? Read(string? json) =>
        json is null ? null : CanonicalRequestFingerprint.Deserialize<SalesOrderSnapshot>(json);

    private static SalesOrderLineDto ToLineDto(
        SalesOrderLine line,
        SalesOrderLineAmounts declared,
        IReadOnlyList<SalesOrderPresentationDto> presentations
    ) =>
        new(
            line.Id,
            line.ItemId,
            line.ItemSku,
            line.ItemName,
            line.Description,
            line.WarehouseId,
            line.WarehouseName,
            line.PackagingLevelId,
            line.UomCode,
            line.BaseUomCode,
            line.ConversionFactor,
            line.Quantity,
            line.QuantityInBaseUom,
            line.UnitPrice,
            line.DiscountPct,
            declared.DiscountAmount,
            declared.TaxableBase,
            declared.TaxInclusiveTotal,
            declared.Taxes,
            line.VatCode,
            line.ListPrice,
            line.PriceListName,
            line.Notes,
            presentations
        );
}
