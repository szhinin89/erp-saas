using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;

namespace ERP.Application.Tests.TestSupport;

/// <summary>
/// Respuesta de <see cref="IPricingResolver.ResolveManyPresentationsAsync"/> para ítems sin precio propio de
/// presentación: el precio por unidad base indicado × factor, con la secuencia oficial.
/// </summary>
internal static class PresentationPricingTestDouble
{
    public static IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> Proportional(
        PresentationPricingBatchContext batch,
        IReadOnlyDictionary<Guid, PricingResult> prices,
        decimal presentationFactor = 1m
    ) =>
        batch.Presentations.ToDictionary(
            key => key,
            key =>
                prices.TryGetValue(key.ItemId, out var price)
                    ? Result<PresentationPricingResult>.Success(
                        Of(key, price, key.PackagingLevelId is null ? 1m : presentationFactor)
                    )
                    : Result<PresentationPricingResult>.NotFound("Ítem no encontrado.")
        );

    public static PresentationPricingResult Of(PresentationPriceKey key, PricingResult price, decimal factor = 1m)
    {
        const int decimals = 2;
        var unit = Math.Round(price.UnitPrice, decimals, MidpointRounding.AwayFromZero);
        return new(
            key.ItemId,
            key.PackagingLevelId,
            price.BasePrice,
            factor,
            SalesLineCommercialRules.PresentationUnitPrice(unit, factor, decimals),
            price.PriceListId,
            price.PriceListCode,
            price.PriceListName,
            price.CurrencyCode,
            price.SelectionSource,
            price.RuleApplied is null
                ? PresentationPriceOrigin.ProportionalBasePrice
                : PresentationPriceOrigin.ListGeneralRule,
            price.RuleApplied,
            price.RuleDescription,
            null
        );
    }
}
