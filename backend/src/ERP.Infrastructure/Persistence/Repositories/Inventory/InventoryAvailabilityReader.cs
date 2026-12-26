using ERP.Application.Modules.Inventory.Stock.Availability;
using ERP.Domain.Modules.Items.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Inventory;

/// <summary>
/// INVENTORY-AVAILABILITY-SSOT-01 — implementación de <see cref="IInventoryAvailabilityReader"/> sobre
/// <c>CurrentStock</c>. Una sola consulta SQL de solo lectura por llamada (sin N+1) sobre la relación
/// EXACTA de pares pedidos: dos arreglos parametrizados (<c>uuid[]</c>) combinados posición a posición con
/// <c>unnest</c> (nunca SQL concatenado con valores ni producto cartesiano productos × bodegas), unidos a
/// productos inventariables y bodegas del tenant/empresa, con LEFT JOIN a CurrentStock. Tenant y empresa se
/// filtran explícitamente además de los filtros globales, sin IgnoreQueryFilters.
/// </summary>
public sealed class InventoryAvailabilityReader : IInventoryAvailabilityReader
{
    private readonly ErpDbContext _db;

    public InventoryAvailabilityReader(ErpDbContext db) => _db = db;

    public async Task<InventoryAvailabilitySnapshot?> ReadAsync(
        Guid tenantId,
        Guid companyId,
        InventoryAvailabilityKey key,
        CancellationToken ct = default
    )
    {
        var result = await ReadManyAsync(tenantId, companyId, [key], ct);
        return result.GetValueOrDefault(key);
    }

    public async Task<IReadOnlyDictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>> ReadManyAsync(
        Guid tenantId,
        Guid companyId,
        IReadOnlyCollection<InventoryAvailabilityKey> keys,
        CancellationToken ct = default
    )
    {
        if (tenantId == Guid.Empty || companyId == Guid.Empty)
            throw new InvalidOperationException("La lectura de disponibilidad requiere tenant y empresa.");
        ArgumentNullException.ThrowIfNull(keys);

        var requested = keys.Distinct().ToList();
        if (requested.Count == 0)
            return new Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>();
        if (requested.Count > IInventoryAvailabilityReader.MaxKeys)
            throw new ArgumentException(
                $"Máximo {IInventoryAvailabilityReader.MaxKeys} pares por consulta.", nameof(keys));

        var productIds = requested.Select(k => k.ProductId).ToArray();
        var warehouseIds = requested.Select(k => k.WarehouseId).ToArray();
        // Parámetros, no texto: SqlQuery interpola cada arreglo como un DbParameter uuid[].
        var pairs = _db.Database.SqlQuery<RequestedPair>(
            $"""
            SELECT k.product_id AS "ProductId", k.warehouse_id AS "WarehouseId"
            FROM unnest({productIds}::uuid[], {warehouseIds}::uuid[]) AS k(product_id, warehouse_id)
            """);

        var rows = await (
            from k in pairs
            join i in _db.Items.AsNoTracking().Where(i =>
                    i.TenantId == tenantId && i.CompanyId == companyId && i.Nature == ItemNature.Product)
                on k.ProductId equals i.Id
            join w in _db.Warehouses.AsNoTracking().Where(w => w.TenantId == tenantId && w.CompanyId == companyId)
                on k.WarehouseId equals w.Id
            join cs in _db.CurrentStocks.AsNoTracking()
                    .Where(s => s.TenantId == tenantId && s.CompanyId == companyId)
                on new { k.ProductId, k.WarehouseId } equals new { cs.ProductId, cs.WarehouseId } into stocks
            from cs in stocks.DefaultIfEmpty()
            select new
            {
                k.ProductId,
                k.WarehouseId,
                HasStockRecord = cs != null,
                Quantity = cs != null ? cs.Quantity : 0m,
                Reserved = cs != null ? cs.ReservedQuantity : 0m,
            }
        ).ToListAsync(ct);

        var result = new Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>(rows.Count);
        foreach (var row in rows)
        {
            var key = new InventoryAvailabilityKey(row.ProductId, row.WarehouseId);
            result[key] = new InventoryAvailabilitySnapshot(key, row.Quantity, row.Reserved, row.HasStockRecord);
        }
        return result;
    }

    /// <summary>Fila de la relación de pares pedidos (tipo sin mapear para <c>SqlQuery</c>).</summary>
    private sealed class RequestedPair
    {
        public Guid ProductId { get; init; }
        public Guid WarehouseId { get; init; }
    }
}
