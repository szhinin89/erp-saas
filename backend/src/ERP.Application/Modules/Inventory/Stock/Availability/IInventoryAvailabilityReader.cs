namespace ERP.Application.Modules.Inventory.Stock.Availability;

/// <summary>
/// INVENTORY-AVAILABILITY-SSOT-01 — única lectura de disponibilidad de inventario para consumidores
/// (Ventas/POS, disponibilidad por bodega). Fuente oficial: <c>CurrentStock</c>; solo lectura.
///
/// Contrato:
/// <list type="bullet">
/// <item>Cantidades exactas en unidad base: física (<c>Quantity</c>), reservada y disponible
/// (física − reservada, la misma fórmula que <c>CurrentStock.AvailableQuantity</c>). Los saldos
/// negativos se devuelven tal cual.</item>
/// <item>Un par (producto, bodega) válido —producto inventariable (<c>ItemNature.Product</c>) y bodega
/// existentes en el tenant/empresa indicados— sin registro de stock se normaliza a cero
/// (<see cref="InventoryAvailabilitySnapshot.HasStockRecord"/> = false).</item>
/// <item>Un par no determinable (producto inexistente, de otra empresa o no inventariable; bodega
/// inexistente o de otra empresa) se omite del resultado: nunca se convierte en cero.</item>
/// <item>Sin tenant o empresa no hay lectura: se lanza <see cref="InvalidOperationException"/>.</item>
/// <item>No autoriza: el alcance de bodegas por sucursal (p. ej. <c>SalesWarehouseGuard</c>) y las
/// políticas de venta (<c>SaleStockPolicy</c>) los aplica el consumidor antes/después. No expone
/// costos.</item>
/// </list>
/// </summary>
public interface IInventoryAvailabilityReader
{
    /// <summary>Máximo de pares distintos por consulta (acota la lectura masiva).</summary>
    const int MaxKeys = 500;

    /// <summary>
    /// Lee en lote los pares indicados (deduplicados) con una única consulta SQL. El diccionario solo
    /// contiene los pares determinables.
    /// </summary>
    Task<IReadOnlyDictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>> ReadManyAsync(
        Guid tenantId,
        Guid companyId,
        IReadOnlyCollection<InventoryAvailabilityKey> keys,
        CancellationToken ct = default
    );

    /// <summary>Lectura individual; <c>null</c> = par no determinable (nunca cero).</summary>
    Task<InventoryAvailabilitySnapshot?> ReadAsync(
        Guid tenantId,
        Guid companyId,
        InventoryAvailabilityKey key,
        CancellationToken ct = default
    );
}
