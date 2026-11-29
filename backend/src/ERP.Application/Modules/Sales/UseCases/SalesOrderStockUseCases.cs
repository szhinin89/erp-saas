using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Inventory.Interfaces;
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

public sealed class GetSalesOrderStockHandler(
    IStockRepository stock,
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
        var result = new List<SalesOrderStockLineDto>(query.Lines.Count);
        foreach (var line in query.Lines)
            result.Add(await ResolveAsync(line, precision.QuantityDecimals,
                precision.ConversionFactorDecimals, ct));
        return Result<IReadOnlyList<SalesOrderStockLineDto>>.Success(result);
    }

    private async Task<SalesOrderStockLineDto> ResolveAsync(
        SalesOrderStockLineInput line,
        int quantityDecimals,
        int factorDecimals,
        CancellationToken ct
    )
    {
        var item = await items.GetByIdAsync(line.ItemId, tenant.TenantId, ct);
        if (item is null || item.CompanyId != company.CompanyId)
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.Unavailable);
        if (!item.ParticipatesInInventory)
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.NotTracked);
        if (line.WarehouseId is not { } warehouseId)
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.Unavailable);

        var (packaging, error) = SalesLinePackagingResolver.Resolve(
            item,
            line.PackagingLevelId,
            item.Code.Description
        );
        if (error is not null)
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.Unavailable);
        var factor = Math.Round(
            packaging!.ConversionFactor,
            factorDecimals,
            MidpointRounding.AwayFromZero
        );
        if (factor <= 0m)
            return SalesOrderStockLineDto.Without(SalesOrderStockLineDto.Unavailable);

        // Sin registro de existencias para el ítem en la bodega, la existencia oficial es cero.
        var records = await stock.GetStockByWarehouseAsync(tenant.TenantId, warehouseId, item.Id, ct);
        var available = records.Sum(s => s.AvailableQuantity);
        var scale = (decimal)Math.Pow(10, quantityDecimals);
        return new SalesOrderStockLineDto(
            SalesOrderStockLineDto.Available,
            // Hacia abajo: nunca se muestra una presentación que no está completa.
            Math.Floor(available / factor * scale) / scale,
            packaging.UomCode,
            available,
            packaging.BaseUomCode
        );
    }
}
