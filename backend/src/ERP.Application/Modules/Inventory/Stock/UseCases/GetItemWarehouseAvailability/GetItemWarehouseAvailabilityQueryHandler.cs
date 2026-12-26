using ERP.Application.Common;
using ERP.Application.Modules.Inventory.Stock.Availability;
using ERP.Application.Modules.Inventory.Stock.DTOs;
using ERP.Domain.Modules.Inventory.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Inventory.Stock.UseCases.GetItemWarehouseAvailability;

/// <summary>
/// Disponibilidad de un ítem en las bodegas activas. Las cantidades salen de
/// <see cref="IInventoryAvailabilityReader"/> (INVENTORY-AVAILABILITY-SSOT-01) en una sola lectura;
/// <c>CanSell</c> sigue siendo <c>SaleStockPolicy</c>. Una bodega cuyo par no es determinable por el
/// lector se omite (nunca se muestra como cero).
/// </summary>
public sealed class GetItemWarehouseAvailabilityQueryHandler
    : IRequestHandler<
        GetItemWarehouseAvailabilityQuery,
        Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>
    >
{
    private readonly IWarehouseRepository _warehouseRepo;
    private readonly IInventoryAvailabilityReader _availability;
    private readonly ICurrentTenant _tenant;
    private readonly ICurrentCompany _company;
    private readonly ERP.Domain.Modules.Items.Interfaces.IItemRepository _itemRepo;
    private readonly ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver? _preferences;

    public GetItemWarehouseAvailabilityQueryHandler(
        IWarehouseRepository warehouseRepo,
        IInventoryAvailabilityReader availability,
        ICurrentTenant tenant,
        ICurrentCompany company,
        ERP.Domain.Modules.Items.Interfaces.IItemRepository itemRepo,
        ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver? preferences = null
    )
    {
        _warehouseRepo = warehouseRepo;
        _availability = availability;
        _tenant = tenant;
        _company = company;
        _itemRepo = itemRepo;
        _preferences = preferences;
    }

    public async Task<Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>> Handle(
        GetItemWarehouseAvailabilityQuery request,
        CancellationToken ct
    )
    {
        var item = await _itemRepo.GetByIdLightAsync(request.ItemId, _tenant.TenantId, ct);
        if (item is null)
            return Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>.NotFound("Ítem no encontrado.");
        if (!item.ParticipatesInInventory)
            return Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>.Success([]);
        var preferences = _preferences is null ? null : await _preferences.ResolveAsync(ct);
        var enforce = ERP.Domain.Modules.Inventory.Policies.SaleStockPolicy.RequiresAvailableStock(true,
            preferences?.Inventory.StockControlEnabled ?? true, item.StockConfig.StockControlEnabled,
            preferences?.SalesPos.AllowSellWithoutStock ?? false);
        var warehouses = await _warehouseRepo.GetAsync(
            _tenant.TenantId,
            activeFilter: true,
            search: null,
            branchId: null,
            ct
        );
        if (warehouses.Count == 0)
            return Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>.Success([]);
        // Lotes de hasta MaxKeys pares (una consulta por lote, nunca por bodega); el orden de la respuesta
        // sigue siendo el de la lista de bodegas.
        var availability = new Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>(warehouses.Count);
        foreach (var batch in warehouses.Chunk(IInventoryAvailabilityReader.MaxKeys))
        {
            var read = await _availability.ReadManyAsync(
                _tenant.TenantId,
                _company.CompanyId,
                batch.Select(w => new InventoryAvailabilityKey(request.ItemId, w.Id)).ToList(),
                ct
            );
            foreach (var (key, snapshot) in read)
                availability[key] = snapshot;
        }

        var dtos = new List<ItemWarehouseAvailabilityDto>(warehouses.Count);
        foreach (var w in warehouses)
        {
            if (!availability.TryGetValue(new InventoryAvailabilityKey(request.ItemId, w.Id), out var snapshot))
                continue;
            var available = snapshot.AvailableQuantity;
            dtos.Add(new ItemWarehouseAvailabilityDto(
                w.Id,
                w.Name,
                available,
                snapshot.ReservedQuantity,
                !enforce || available > 0
            ));
        }

        return Result<IReadOnlyList<ItemWarehouseAvailabilityDto>>.Success(dtos);
    }
}
