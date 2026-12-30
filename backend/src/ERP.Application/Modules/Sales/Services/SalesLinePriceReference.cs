using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Domain.Modules.Items.Entities;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// PRICING-PRESENTATIONS-01 F4 — referencia comercial de las líneas de un documento de venta (pedido o
/// factura): los precios que resuelve Pricing por presentación, en un solo lote, y el piso que se mide
/// contra ellos. Implementación única; no calcula precios.
/// </summary>
internal sealed class SalesLinePriceReference
{
    private readonly IReadOnlyDictionary<
        PresentationPriceKey,
        Result<PresentationPricingResult>
    > _prices;
    private readonly int _decimals;

    private SalesLinePriceReference(
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> prices,
        int decimals
    )
    {
        _prices = prices;
        _decimals = decimals;
    }

    /// <summary>
    /// Una sola resolución agrupada por (ítem, presentación). La unidad base de cada ítem se incluye porque
    /// es la referencia proporcional cuando la presentación no tiene precio propio.
    /// </summary>
    public static async Task<SalesLinePriceReference> LoadAsync(
        IPricingResolver pricing,
        Guid? customerId,
        IEnumerable<PresentationPriceKey> lines,
        int salesUnitPriceDecimals,
        CancellationToken ct
    )
    {
        var keys = lines
            .SelectMany(l => new[] { new PresentationPriceKey(l.ItemId), l })
            .Distinct()
            .ToList();
        var prices =
            keys.Count > 0
                ? await pricing.ResolveManyPresentationsAsync(
                    new PresentationPricingBatchContext(keys, customerId),
                    ct
                )
                : new Dictionary<PresentationPriceKey, Result<PresentationPricingResult>>();
        return new(prices, salesUnitPriceDecimals);
    }

    /// <summary>Precio resuelto de una presentación pedida (o de la unidad base); null si no es resoluble.</summary>
    public PresentationPricingResult? Find(PresentationPriceKey key) =>
        _prices.TryGetValue(key, out var price) && price.IsSuccess ? price.Value : null;

    /// <summary>
    /// Precio de referencia de la línea, o el rechazo del piso. Sin ambos, el ítem no tiene precio de venta
    /// resoluble y no hay piso que aplicar. Con precio propio de la presentación, la referencia es ese precio
    /// sin factor; si no interviene, la proporcional (precio por unidad base redondeado × factor, sin redondear).
    /// </summary>
    public (PresentationPricingResult? Price, string? Error) Check(
        Item item,
        SalesLinePackagingSnapshot packaging,
        string label,
        decimal unitPrice
    )
    {
        if (!_prices.TryGetValue(new(item.Id), out var unit) || !unit.IsSuccess)
            return (null, null);
        var key = new PresentationPriceKey(item.Id, packaging.PackagingLevelId);
        if (!_prices.TryGetValue(key, out var line) || !line.IsSuccess)
            return (null, line?.Error ?? $"Línea '{label}': no se pudo resolver el precio de la presentación.");

        var price = line.Value!;
        var independent = price.HasIndependentPrice;
        return (
            price,
            SalesLineCommercialRules.PriceFloorError(
                label,
                unitPrice,
                independent ? price.NetPresentationPrice : unit.Value!.NetPresentationPrice,
                independent ? 1m : packaging.ConversionFactor,
                item.SaleConfig.MaxDiscountPercent
            )
        );
    }

    /// <summary>
    /// Precio de lista de la línea, antes de cualquier descuento: el propio de la presentación (el general
    /// antes de la regla, o el de la lista, que es final) o el precio base escalado a ella.
    /// </summary>
    public decimal? ListPrice(PresentationPricingResult? price, decimal factor) =>
        price switch
        {
            null => null,
            { HasIndependentPrice: true } => SalesLineCommercialRules.PresentationUnitPrice(
                price.GeneralPresentationPrice ?? price.NetPresentationPrice,
                1m,
                _decimals
            ),
            _ => SalesLineCommercialRules.PresentationUnitPrice(price.BaseUnitPrice, factor, _decimals),
        };
}
