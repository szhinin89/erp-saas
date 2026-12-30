using ERP.Application.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Application.Modules.Sales.DTOs;

/// <summary>Línea enviada por el cliente. Impuestos y datos del ítem los resuelve el servidor.</summary>
/// <param name="Id">Línea existente del pedido (edición); null para una línea nueva.</param>
/// <param name="ItemId">Producto o servicio de la empresa.</param>
/// <param name="Quantity">Cantidad en la presentación elegida.</param>
/// <param name="UnitPrice">Precio unitario de la presentación, sin impuestos.</param>
/// <param name="DiscountPct">Descuento manual en porcentaje (0–100).</param>
/// <param name="WarehouseId">Obligatoria para un producto; no admitida para un servicio.</param>
/// <param name="PackagingLevelId">Presentación del ítem; null vende en unidad base.</param>
/// <param name="Description">Descripción; si se omite se usa la del ítem.</param>
/// <param name="Notes">Observaciones de la línea.</param>
public sealed record SalesOrderLineInput(
    Guid? Id,
    Guid ItemId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct = 0,
    Guid? WarehouseId = null,
    Guid? PackagingLevelId = null,
    string? Description = null,
    string? Notes = null
);

/// <summary>Presentación activa del ítem de una línea, para cambiarla mientras es borrador.</summary>
public sealed record SalesOrderPresentationDto(
    Guid Id,
    string Name,
    string UomCode,
    decimal BaseQuantity
);

/// <summary>
/// Línea registrada. <see cref="AvailablePresentations"/> solo se informa al consultar el detalle
/// de un borrador.
/// </summary>
public sealed record SalesOrderLineDto(
    Guid Id,
    Guid ItemId,
    string? ItemSku,
    string? ItemName,
    string Description,
    Guid? WarehouseId,
    string? WarehouseName,
    Guid? PackagingLevelId,
    string UomCode,
    string BaseUomCode,
    decimal ConversionFactor,
    decimal Quantity,
    ExactDecimal QuantityInBaseUom,
    decimal UnitPrice,
    decimal DiscountPct,
    // ADR-053 §20 — importes exactos de la línea (texto decimal, ExactDecimal).
    ExactDecimal DiscountAmount,
    ExactDecimal TaxableBase,
    ExactDecimal TaxInclusiveTotal,
    IReadOnlyList<SalesLineTaxDto> Taxes,
    string VatCode,
    decimal? ListPrice,
    string? PriceListName,
    string? Notes,
    IReadOnlyList<SalesOrderPresentationDto> AvailablePresentations
);

public sealed record SalesOrderDto(
    Guid Id,
    string OrderNumber,
    DateOnly OrderDate,
    string Status,
    Guid CustomerId,
    string CustomerName,
    string CustomerTaxId,
    Guid PaymentTermId,
    string PaymentTermName,
    string? Notes,
    SalesOrderTotals Totals,
    uint RowVersion,
    string? CancelledReason,
    DateTime? CancelledAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<SalesOrderLineDto> Lines,
    SalesOrderBillingDto Billing
);

/// <summary>Cálculo exacto de una línea sin guardar, en el mismo orden de la solicitud (ADR-053 §20).</summary>
public sealed record SalesOrderCalculatedLineDto(
    ExactDecimal DiscountAmount,
    ExactDecimal TaxableBase,
    ExactDecimal TaxInclusiveTotal,
    IReadOnlyList<SalesLineTaxDto> Taxes,
    // ADR-053 §21 — unidades base exactas de la línea (autoridad única BaseUnitQuantity).
    ExactDecimal QuantityInBaseUom
)
{
    public static SalesOrderCalculatedLineDto From(SalesOrderLineAmounts amounts) =>
        new(
            amounts.DiscountAmount,
            amounts.TaxableBase,
            amounts.TaxInclusiveTotal,
            amounts.Taxes.Select(SalesLineTaxDto.From).ToList(),
            amounts.QuantityInBaseUom
        );
}

/// <summary>Impuesto exacto de una línea de venta (ADR-053 §20): base e importe como texto decimal.</summary>
public sealed record SalesLineTaxDto(
    string TaxCode,
    string TaxRateCode,
    string TaxName,
    decimal? Rate,
    SriTaxCalculationType CalculationType,
    ExactDecimal TaxableBase,
    ExactDecimal TaxAmount
)
{
    public static SalesLineTaxDto From(SalesOrderTaxData tax) =>
        new(tax.TaxCode, tax.TaxRateCode, tax.TaxName, tax.Rate, tax.CalculationType, tax.TaxableBase, tax.TaxAmount);
}

public sealed record SalesOrderCalculationDto(
    IReadOnlyList<SalesOrderCalculatedLineDto> Lines,
    SalesOrderTotals Totals
);

public sealed record SalesOrderListItemDto(
    Guid Id,
    string OrderNumber,
    DateOnly OrderDate,
    string Status,
    Guid CustomerId,
    string CustomerName,
    string CustomerTaxId,
    int LineCount,
    decimal TotalAmount,
    SalesOrderBillingDto Billing
);

public sealed record SalesOrderListResponse(
    IReadOnlyList<SalesOrderListItemDto> Items,
    int Total,
    int Page,
    int PageSize
);

public sealed record SalesOrderHistoryEntryDto(
    Guid Id,
    string Action,
    string UserName,
    DateTime OccurredAtUtc,
    string? Reason,
    decimal TotalAmount,
    SalesOrderSnapshot? Previous,
    SalesOrderSnapshot? Current
);

/// <summary>
/// Resultado de la búsqueda de ítems para un pedido (D-2): los datos comerciales del buscador de
/// ventas <b>sin</b> costo ni ningún dato de facturas. La disponibilidad es informativa.
/// </summary>
public sealed record SalesOrderItemSearchResultDto(
    Guid Id,
    string Sku,
    string Description,
    string? ProductFamilyName,
    string UomAbbrev,
    bool ParticipatesInInventory,
    bool StockControlEnabled,
    string? WarehouseName,
    ExactDecimal? AvailableStock,
    decimal? SalePriceWithoutTax,
    decimal? FinalSalePrice,
    string VatDisplay,
    string IceDisplay,
    string? VatCode,
    string? IceCode,
    string BaseUomCode,
    IReadOnlyList<InvoiceItemPackagingLevelDto> PackagingLevels,
    Guid? MatchedPackagingLevelId,
    string? PriceListName,
    string? DiscountDescription,
    decimal? DiscountedSalePriceWithoutTax,
    decimal? DiscountedFinalSalePrice,
    InvoiceItemPresentationPriceDto? PresentationPrice
);
