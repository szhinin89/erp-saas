namespace ERP.Application.Modules.Inventory.Stock.Availability;

/// <summary>Par (producto, bodega) consultado en <see cref="IInventoryAvailabilityReader"/>.</summary>
public readonly record struct InventoryAvailabilityKey(Guid ProductId, Guid WarehouseId);
