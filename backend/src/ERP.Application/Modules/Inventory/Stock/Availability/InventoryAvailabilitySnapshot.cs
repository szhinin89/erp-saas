namespace ERP.Application.Modules.Inventory.Stock.Availability;

/// <summary>
/// Disponibilidad exacta en unidad base de un par (producto, bodega) determinable.
/// <see cref="HasStockRecord"/> = false: no existe <c>CurrentStock</c> y las cantidades valen cero.
/// <see cref="AvailableQuantity"/> = <see cref="PhysicalQuantity"/> − <see cref="ReservedQuantity"/>;
/// puede ser negativa. Sin costos ni decisiones de autorización.
/// </summary>
public sealed record InventoryAvailabilitySnapshot(
    InventoryAvailabilityKey Key,
    decimal PhysicalQuantity,
    decimal ReservedQuantity,
    bool HasStockRecord
)
{
    public decimal AvailableQuantity => PhysicalQuantity - ReservedQuantity;
}
