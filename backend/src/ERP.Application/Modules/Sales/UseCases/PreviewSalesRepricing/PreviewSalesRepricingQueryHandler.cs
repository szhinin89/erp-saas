using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases.PreviewSalesRepricing;

public sealed class PreviewSalesRepricingQueryHandler(IPricingResolver pricing)
    : IRequestHandler<
        PreviewSalesRepricingQuery,
        Result<IReadOnlyList<SalesRepricingPreviewItemDto>>
    >
{
    public async Task<Result<IReadOnlyList<SalesRepricingPreviewItemDto>>> Handle(
        PreviewSalesRepricingQuery request,
        CancellationToken ct
    )
    {
        var lines = request
            .Lines.Select(l => new PresentationPriceKey(l.ItemId, l.PackagingLevelId))
            .Distinct()
            .ToList();
        if (lines.Count == 0)
            return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.Success(
                Array.Empty<SalesRepricingPreviewItemDto>()
            );

        // Exactamente 2 llamadas agrupadas (cliente anterior y nuevo), nunca una por línea. La clave
        // (ítem, presentación) distingue presentaciones del mismo producto; la unidad base se incluye
        // para los precios por unidad base del contrato.
        var keys = lines.Union(lines.Select(l => new PresentationPriceKey(l.ItemId))).ToList();
        var oldPricing = await pricing.ResolveManyPresentationsAsync(
            new PresentationPricingBatchContext(keys, request.OldCustomerId),
            ct
        );
        var newPricing = await pricing.ResolveManyPresentationsAsync(
            new PresentationPricingBatchContext(keys, request.NewCustomerId),
            ct
        );

        var items = new List<SalesRepricingPreviewItemDto>();
        foreach (var line in lines)
        {
            // Un ítem inexistente o sin BaseSalePrice no tiene precio que previsualizar: se omite.
            var unit = new PresentationPriceKey(line.ItemId);
            if (Price(oldPricing, unit) is not { } oldUnit || Price(newPricing, unit) is not { } newUnit)
                continue;
            // Con el ítem ya resuelto, el único fallo posible es la presentación (ajena, inactiva o sin factor).
            if (Price(oldPricing, line) is not { } oldLine || Price(newPricing, line) is not { } newLine)
                return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.ValidationFailure(
                    newPricing[line].Error ?? oldPricing[line].Error!
                );

            items.Add(
                new SalesRepricingPreviewItemDto(
                    line.ItemId,
                    oldUnit.NetPresentationPrice,
                    newUnit.NetPresentationPrice,
                    // Sin precio propio de la presentación, la comparación sigue siendo por unidad base.
                    Changed: oldLine.HasIndependentPrice || newLine.HasIndependentPrice
                        ? oldLine.NetPresentationPrice != newLine.NetPresentationPrice
                        : oldUnit.NetPresentationPrice != newUnit.NetPresentationPrice,
                    oldLine.PriceListId,
                    oldLine.PriceListName,
                    newLine.PriceListId,
                    newLine.PriceListName,
                    oldLine.SelectionSource,
                    newLine.SelectionSource,
                    newLine.RuleDescription,
                    newLine.BaseUnitPrice,
                    line.PackagingLevelId,
                    newLine.NetPresentationPrice
                )
            );
        }

        return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.Success(items);
    }

    private static PresentationPricingResult? Price(
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> prices,
        PresentationPriceKey key
    ) => prices.TryGetValue(key, out var result) && result.IsSuccess ? result.Value : null;
}
