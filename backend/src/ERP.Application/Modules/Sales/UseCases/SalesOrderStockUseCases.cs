using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Inventory.Stock.Availability;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// Existencia disponible (existencia menos reservado) de las líneas de un pedido en la bodega y
/// presentación elegidas. Solo lectura e informativa.
/// </summary>
/// <param name="Lines">Ítem, bodega y presentación por línea.</param>
public sealed record GetSalesOrderStockQuery(IReadOnlyList<SalesOrderStockLineInput> Lines)
    : IRequest<Result<IReadOnlyList<SalesOrderStockLineDto>>>,
        IBranchScopedRequest;

public sealed class GetSalesOrderStockValidator : AbstractValidator<GetSalesOrderStockQuery>
{
    public const int MaxLines = 200;

    public GetSalesOrderStockValidator()
    {
        RuleFor(x => x.Lines)
            .NotEmpty()
            .Must(l => l is null || l.Count <= MaxLines)
            .WithMessage($"Se admiten hasta {MaxLines} líneas por consulta.");
        RuleForEach(x => x.Lines)
            .ChildRules(line => line.RuleFor(l => l.ItemId).NotEmpty());
    }
}

/// <summary>
/// INVENTORY-AVAILABILITY-SSOT-02 — las cantidades salen de <see cref="IInventoryAvailabilityReader"/>:
/// una carga agrupada de ítems y una única lectura de disponibilidad para los pares (producto, bodega)
/// válidos y deduplicados, nunca una consulta por línea. La respuesta conserva el orden y número de líneas
/// pedidas (incluidas las repetidas). Consulta informativa: no suma cantidades del pedido ni valida
/// suficiencia.
/// </summary>
public sealed class GetSalesOrderStockHandler(
    IInventoryAvailabilityReader availability,
    IItemRepository items,
    IWarehouseRepository warehouses,
    ICompanyPrecisionPolicyProvider precisionPolicy,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentBranch branch
)
    : IRequestHandler<
        GetSalesOrderStockQuery,
        Result<IReadOnlyList<SalesOrderStockLineDto>>
    >
{
    public async Task<Result<IReadOnlyList<SalesOrderStockLineDto>>> Handle(
        GetSalesOrderStockQuery query,
        CancellationToken ct
    )
    {
        if (!await SalesWarehouseGuard.AreValidAsync(query.Lines.Select(l => l.WarehouseId),
                tenant.TenantId, company.CompanyId, branch.BranchId, warehouses, ct))
            return Result<IReadOnlyList<SalesOrderStockLineDto>>.ValidationFailure(
                SalesWarehouseGuard.Error
            );

        var precision = await precisionPolicy.GetEffectiveAsync(ct);
        var itemIds = query.Lines.Select(l => l.ItemId).Distinct().ToList();
        var loaded = await items.GetByIdsWithCommercialIdentityAsync(itemIds, tenant.TenantId, ct);
        var byId = loaded
            .Where(i => i.CompanyId == company.CompanyId)
            .ToDictionary(i => i.Id);

        var plans = query.Lines.Select(l => Plan(l, byId)).ToList();
        var keys = plans
            .Where(p => p.Key is not null)
            .Select(p => p.Key!.Value)
            .Distinct()
            .ToList();
        // Sin pares válidos no se consulta existencias.
        var snapshots = keys.Count == 0
            ? new Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>()
            : await availability.ReadManyAsync(tenant.TenantId, company.CompanyId, keys, ct);

        var result = new List<SalesOrderStockLineDto>(plans.Count);
        foreach (var plan in plans)
            result.Add(Build(plan, snapshots, precision.QuantityDecimals));
        return Result<IReadOnlyList<SalesOrderStockLineDto>>.Success(result);
    }

    private static LinePlan Plan(SalesOrderStockLineInput line, IReadOnlyDictionary<Guid, Item> byId)
    {
        if (!byId.TryGetValue(line.ItemId, out var item))
            return LinePlan.Status(SalesOrderStockLineDto.Unavailable);
        if (!item.ParticipatesInInventory)
            return LinePlan.Status(SalesOrderStockLineDto.NotTracked);
        if (line.WarehouseId is not { } warehouseId)
            return LinePlan.Status(SalesOrderStockLineDto.Unavailable);

        var (packaging, error) = SalesLinePackagingResolver.Resolve(
            item,
            line.PackagingLevelId,
            item.Code.Description
        );
        if (error is not null)
            return LinePlan.Status(SalesOrderStockLineDto.Unavailable);
        return new LinePlan(null, new InventoryAvailabilityKey(item.Id, warehouseId), packaging);
    }

    private static SalesOrderStockLineDto Build(
        LinePlan plan,
        IReadOnlyDictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot> snapshots,
        int quantityDecimals
    )
    {
        if (plan.FixedStatus is { } status)
            return SalesOrderStockLineDto.Without(status);
        // Par no determinable por el lector: nunca cero ficticio. Un par válido sin registro de
        // existencias llega con cantidades en cero.
        if (!snapshots.TryGetValue(plan.Key!.Value, out var snapshot))
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.Unavailable);

        var available = snapshot.AvailableQuantity;
        var packaging = plan.Packaging!;
        return new SalesOrderStockLineDto(
            SalesOrderStockLineDto.Available,
            BaseUnitQuantity.CompletePresentations(
                available,
                packaging.ConversionFactor,
                quantityDecimals
            ),
            packaging.UomCode,
            available,
            packaging.BaseUomCode
        );
    }

    private sealed record LinePlan(
        string? FixedStatus,
        InventoryAvailabilityKey? Key,
        SalesLinePackagingSnapshot? Packaging
    )
    {
        public static LinePlan Status(string status) => new(status, null, null);
    }
}
