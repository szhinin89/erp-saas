using ERP.Domain.Modules.Items.Entities;

namespace ERP.Application.Modules.Sales.Services;

// SALES-PRESENTATIONS-02 — inspirado en PurchaseLinePackagingResolver (Purchases). A diferencia
// de Compras, esta fase no consume ItemSupplierCode (Ventas no tiene proveedor) ni IsSaleDefault
// (decisión explícita: no auto-seleccionar presentación todavía, ver comentario en Resolve).
// Compartido por la factura de venta y la Orden de Pedido (PEDIDOS-VENTA-V1 F1).
internal sealed record SalesLinePackagingSnapshot(
    Guid? PackagingLevelId,
    string UomCode,
    string BaseUomCode,
    decimal ConversionFactor
);

internal static class SalesLinePackagingResolver
{
    /// <summary>
    /// PackagingLevelId null → venta en unidad base (comportamiento actual preservado, factor 1).
    /// PackagingLevelId informado → venta por presentación; debe pertenecer al ítem y estar activa.
    /// No consume IsSaleDefault automáticamente en esta fase — queda para una fase posterior que
    /// decida si auto-seleccionar la presentación de venta por defecto del ítem.
    /// </summary>
    public static (SalesLinePackagingSnapshot? Snapshot, string? Error) Resolve(
        Item item,
        Guid? packagingLevelId,
        string description
    )
    {
        if (!packagingLevelId.HasValue)
            return (
                new SalesLinePackagingSnapshot(null, item.DefaultUomCode, item.DefaultUomCode, 1m),
                null
            );

        var selected = item.PackagingLevels.FirstOrDefault(p =>
            p.Id == packagingLevelId.Value && p.IsActive
        );
        if (selected is null)
            return (
                null,
                $"Línea '{description}': la presentación seleccionada no pertenece al ítem o está inactiva."
            );

        if (selected.BaseQuantity <= 0)
            throw new ERP.Domain.Exceptions.DomainRuleViolationException(
                "La cantidad base del empaque debe ser mayor a cero."
            );

        return (
            new SalesLinePackagingSnapshot(
                selected.Id,
                selected.UomCode,
                item.DefaultUomCode,
                selected.BaseQuantity
            ),
            null
        );
    }
}
