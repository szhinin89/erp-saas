using ERP.Application.Common;

namespace ERP.Application.Modules.Purchases.LinePreview;

/// <summary>Acción del formulario que transforma la línea antes de calcularla.</summary>
public enum PurchaseLinePreviewOperationKind
{
    /// <summary>Solo calcular el estado actual.</summary>
    None = 0,

    /// <summary>
    /// Cambiar de presentación: una línea del proveedor sin editar reinterpreta el documento en la
    /// presentación elegida; una manual o editada conserva lo a registrar y deriva la presentación.
    /// </summary>
    ChangePackaging = 1,

    /// <summary>Volver a la cantidad y al precio del documento del proveedor, en su presentación de origen.</summary>
    ResetToSupplierOrigin = 2,

    /// <summary>Fijar la cantidad a registrar (unidad base); la del documento se deriva.</summary>
    RegisteredQuantity = 3,

    /// <summary>Fijar el costo unitario a registrar (neto de descuento, con costos asignados).</summary>
    RegisteredUnitCost = 4,
}

/// <param name="Kind">Acción.</param>
/// <param name="PackagingLevelId">Presentación elegida (<see cref="PurchaseLinePreviewOperationKind.ChangePackaging"/>; null = unidad base sin presentación).</param>
/// <param name="Value">Cantidad o costo tecleado (<see cref="PurchaseLinePreviewOperationKind.RegisteredQuantity"/>/<see cref="PurchaseLinePreviewOperationKind.RegisteredUnitCost"/>).</param>
public sealed record PurchaseLinePreviewOperation(
    PurchaseLinePreviewOperationKind Kind,
    Guid? PackagingLevelId = null,
    decimal? Value = null
);

/// <summary>
/// Estado de una línea del formulario de compra. La cantidad base (<paramref name="QuantityInBaseUom"/>)
/// y el precio base (<paramref name="BaseUnitPrice"/> ÷ <paramref name="BaseUnitPriceDivisor"/>) son
/// autoritativos cuando vienen informados (los devolvió una vista previa anterior); si no, se derivan de
/// la cantidad y el precio de la presentación.
/// </summary>
public sealed record PurchaseLinePreviewInput(
    string Key,
    Guid? ItemId,
    Guid? PackagingLevelId,
    decimal Quantity,
    decimal UnitPrice,
    ExactDecimal? QuantityInBaseUom,
    ExactDecimal? BaseUnitPrice,
    ExactDecimal? BaseUnitPriceDivisor,
    decimal DiscountPct,
    decimal? AllocatedSubtotal,
    decimal? AllocatedDiscount,
    decimal FreightAllocated,
    decimal OtherCostsAllocated,
    bool HasSupplierOrigin,
    decimal? XmlQuantity,
    decimal? XmlUnitPrice,
    Guid? XmlOriginPackagingLevelId,
    decimal? XmlOriginFactor,
    PurchaseLinePreviewOperation? Operation = null,
    // ADR-054 — origen fiscal de la línea para su base y su costo inventariable, resuelto por el
    // servidor con las validaciones del guardado del borrador. Manual: código ICE (tarifa porcentual del
    // catálogo). Recepción: la línea del XML (base, descuento e impuestos declarados). Desglose XML: los
    // importes asignados que guardará la línea (como AllocatedSubtotal/AllocatedDiscount).
    string? IceCode = null,
    Guid? PurchaseReceptionLineId = null,
    decimal? AllocatedIceAmount = null,
    decimal? AllocatedIrbpnrAmount = null
);

/// <summary>Cómo se guarda la línea: valores que viajan al guardar el borrador.</summary>
/// <param name="Mode"><c>document</c> (XML sin editar, en la unidad del proveedor), <c>presentation</c> (exacto en la presentación) o <c>base</c> (unidad base).</param>
public sealed record PurchaseLinePersistenceDto(
    string Mode,
    ExactDecimal Quantity,
    ExactDecimal UnitPrice,
    Guid? PackagingLevelId
);

/// <summary>
/// Línea calculada (ADR-053 §21): estado resultante de la acción y lo que se registrará, con la
/// autoridad única de conversión (<c>BaseUnitQuantity</c>) y las fórmulas de costo de la línea.
/// </summary>
public sealed record PurchaseLinePreviewDto(
    string Key,
    Guid? PackagingLevelId,
    decimal ConversionFactor,
    ExactDecimal Quantity,
    ExactDecimal UnitPrice,
    ExactDecimal QuantityInBaseUom,
    ExactDecimal? BaseUnitPrice,
    ExactDecimal? BaseUnitPriceDivisor,
    Guid? XmlOriginPackagingLevelId,
    decimal? XmlOriginFactor,
    // Costo unitario de compra en unidad base (editable): neto de descuento, con flete/gastos
    // asignados, sin impuestos no recuperables.
    ExactDecimal BaseUnitCost,
    ExactDecimal PresentationQuantity,
    bool PresentationQuantityIsExact,
    // ADR-054 — costo inventariable por presentación (InventoriableUnitCost × factor): lo que se registra.
    ExactDecimal PresentationUnitCost,
    ExactDecimal? OriginBaseQuantity,
    bool EditedFromOrigin,
    PurchaseLinePersistenceDto Persistence,
    // ADR-054 — costo inventariable definitivo en unidad base: BaseUnitCost + ICE/IRBPNR no
    // recuperables de la línea si el ítem entra al inventario; es el costo que registra el Kardex.
    ExactDecimal InventoriableUnitCost
);

/// <summary>Resultado por línea: el cálculo o el motivo por el que la acción no se aplica.</summary>
public sealed record PurchaseLinePreviewResultDto(
    string Key,
    PurchaseLinePreviewDto? Line,
    string? Error
);
