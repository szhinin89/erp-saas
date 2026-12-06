using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Purchases.LinePreview;

/// <summary>
/// ADR-053 §21 — vista previa de las líneas del formulario de compra (sin guardar ni producir efectos):
/// aplica la acción de cada línea y devuelve lo que se registrará en unidad base y cómo se guardará.
/// </summary>
public sealed record PreviewPurchaseLinesQuery(IReadOnlyList<PurchaseLinePreviewInput> Lines)
    : IRequest<Result<IReadOnlyList<PurchaseLinePreviewResultDto>>>,
        ICompanyScopedRequest;

public sealed class PreviewPurchaseLinesValidator : AbstractValidator<PreviewPurchaseLinesQuery>
{
    public const int MaxLines = 500;

    public PreviewPurchaseLinesValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleFor(x => x.Lines.Count)
            .LessThanOrEqualTo(MaxLines)
            .WithMessage($"Se admiten hasta {MaxLines} líneas.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.Key).NotEmpty();
                line.RuleFor(l => l.Quantity).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
                line.RuleFor(l => l.FreightAllocated).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.OtherCostsAllocated).GreaterThanOrEqualTo(0);
            });
    }
}

public sealed class PreviewPurchaseLinesHandler(
    IItemRepository items,
    ICompanyPrecisionPolicyProvider precisionPolicy,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<PreviewPurchaseLinesQuery, Result<IReadOnlyList<PurchaseLinePreviewResultDto>>>
{
    public async Task<Result<IReadOnlyList<PurchaseLinePreviewResultDto>>> Handle(
        PreviewPurchaseLinesQuery query,
        CancellationToken ct
    )
    {
        var precision = await precisionPolicy.GetEffectiveAsync(ct);
        var loaded = new Dictionary<Guid, Item?>();
        var results = new List<PurchaseLinePreviewResultDto>(query.Lines.Count);
        foreach (var line in query.Lines)
        {
            Item? item = null;
            if (line.ItemId is { } itemId)
            {
                if (!loaded.TryGetValue(itemId, out item))
                {
                    item = await items.GetByIdAsync(itemId, tenant.TenantId, ct);
                    loaded[itemId] = item = item?.CompanyId == company.CompanyId ? item : null;
                }
                if (item is null)
                {
                    results.Add(new(line.Key, null, "El producto de la línea no existe."));
                    continue;
                }
            }

            results.Add(
                PurchaseLinePackagingCalculator.Calculate(
                    line,
                    new PurchaseLinePackagingContext(
                        levelId => levelId is not { } id
                            ? 1m
                            : item?.PackagingLevels.FirstOrDefault(p => p.Id == id)?.BaseQuantity,
                        item?.PackagingLevels.FirstOrDefault(p => p.IsBaseUnit && p.BaseQuantity == 1m)?.Id,
                        precision.QuantityDecimals,
                        precision.PurchaseUnitPriceDecimals,
                        precision.UnitCostDecimals
                    )
                )
            );
        }
        return Result<IReadOnlyList<PurchaseLinePreviewResultDto>>.Success(results);
    }
}
