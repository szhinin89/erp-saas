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
    PurchaseLinePreviewOperation? Operation = null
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
    ExactDecimal BaseUnitCost,
    ExactDecimal PresentationQuantity,
    bool PresentationQuantityIsExact,
    ExactDecimal PresentationUnitCost,
    ExactDecimal? OriginBaseQuantity,
    bool EditedFromOrigin,
    PurchaseLinePersistenceDto Persistence
);

/// <summary>Resultado por línea: el cálculo o el motivo por el que la acción no se aplica.</summary>
public sealed record PurchaseLinePreviewResultDto(
    string Key,
    PurchaseLinePreviewDto? Line,
    string? Error
);
