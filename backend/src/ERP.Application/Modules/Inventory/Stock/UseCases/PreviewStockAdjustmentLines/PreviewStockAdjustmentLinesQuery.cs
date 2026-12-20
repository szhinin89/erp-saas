using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Inventory.Stock.Common;
using ERP.Application.Modules.Inventory.Stock.DTOs;
using ERP.Application.Modules.Inventory.Stock.Mapping;
using ERP.Application.Modules.Inventory.Stock.UseCases.CreateStockAdjustment;
using ERP.Domain.Modules.Items.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Inventory.Stock.UseCases.PreviewStockAdjustmentLines;

/// <summary>
/// ADR-053 §21 — vista previa de las líneas de un ajuste sin guardarlo: las mismas líneas de entrada y la
/// misma resolución que el guardado (<see cref="StockAdjustmentLineResolver"/>: presentación, factor y
/// cantidad base exacta), devueltas como el DTO de línea del ajuste.
/// </summary>
public sealed record PreviewStockAdjustmentLinesQuery(IReadOnlyList<CreateStockAdjustmentLineInput> Lines)
    : IRequest<Result<IReadOnlyList<StockAdjustmentLineDto>>>,
        ICompanyScopedRequest;

public sealed class PreviewStockAdjustmentLinesValidator : AbstractValidator<PreviewStockAdjustmentLinesQuery>
{
    public PreviewStockAdjustmentLinesValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().WithMessage("El ajuste debe tener al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.ItemId).NotEmpty();
                line.RuleFor(l => l.ItemName).NotEmpty();
                line.RuleFor(l => l.Quantity).GreaterThan(0);
                line.RuleFor(l => l.UnitCostBase)
                    .GreaterThanOrEqualTo(0)
                    .When(l => l.UnitCostBase.HasValue);
            });
    }
}

public sealed class PreviewStockAdjustmentLinesHandler(
    IItemRepository items,
    ICompanyPrecisionPolicyProvider precision,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<PreviewStockAdjustmentLinesQuery, Result<IReadOnlyList<StockAdjustmentLineDto>>>
{
    public async Task<Result<IReadOnlyList<StockAdjustmentLineDto>>> Handle(
        PreviewStockAdjustmentLinesQuery query,
        CancellationToken ct
    )
    {
        var resolved = await new StockAdjustmentLineResolver(items, precision).ResolveAsync(
            tenant.TenantId,
            company.CompanyId,
            query.Lines,
            ct
        );
        return resolved.IsSuccess
            ? Result<IReadOnlyList<StockAdjustmentLineDto>>.Success(
                resolved.Value!.Select(StockAdjustmentMapper.ToLineDto).ToList()
            )
            : Result<IReadOnlyList<StockAdjustmentLineDto>>.ValidationFailure(resolved.Error!);
    }
}
