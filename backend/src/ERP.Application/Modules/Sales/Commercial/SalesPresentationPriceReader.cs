using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;

namespace ERP.Application.Modules.Sales.Commercial;

/// <summary>Producto y presentación cuyo precio de venta vigente se consulta. Null = unidad base.</summary>
public sealed record SalesPresentationPriceReference(Guid ItemId, Guid? PackagingLevelId);

/// <summary>Total oficial con impuestos de una presentación y moneda del precio resuelto. Cero es un precio válido.</summary>
public sealed record SalesPresentationPrice(decimal Total, string CurrencyCode);

/// <summary>Exactamente uno de los dos valores; el error indica precio ausente o configuración no cotizable.</summary>
public sealed record SalesPresentationPriceResult(SalesPresentationPrice? Price, string? Error);

/// <summary>
/// Superficie de lectura de Sales para consumidores autorizados (Labels): precio final vigente de venta de
/// una presentación, sin cliente, descuento manual ni promociones adicionales, con las mismas reglas que la
/// factura. Devuelve un resultado por referencia en el mismo orden. No persiste ni modifica datos.
/// </summary>
public interface ISalesPresentationPriceReader
{
    /// <param name="references">Selecciones a cotizar; se devuelve un resultado por cada una, en orden.</param>
    /// <param name="priceListId">Lista explícita, con la semántica exacta de <see cref="IPricingResolver"/>; null = lista predeterminada.</param>
    /// <param name="ct">Cancelación propagada a todas las lecturas.</param>
    Task<IReadOnlyList<SalesPresentationPriceResult>> ReadAsync(
        IReadOnlyList<SalesPresentationPriceReference> references,
        Guid? priceListId,
        CancellationToken ct
    );
}

/// <summary>
/// Orquesta los componentes oficiales: <see cref="IPricingResolver"/> (precio neto por unidad base),
/// <see cref="SalesLinePackagingResolver"/> y <see cref="SalesLineCommercialRules.PresentationUnitPrice"/>
/// (precio de la presentación, ADR-053 §21), <see cref="SalesUnitTaxConfig"/> (IVA/ICE/IRBPNR con
/// responsabilidad de la empresa) y <see cref="SalesUnitPriceQuoter"/> con el factor de la presentación,
/// que construye la misma línea que la factura. Sin fórmulas, redondeos ni reglas tributarias propias.
/// </summary>
internal sealed class SalesPresentationPriceReader(
    IItemRepository items,
    IPricingResolver pricing,
    ISriTaxResolver taxes,
    ICompanySpecialTaxResponsibilityRepository companyTaxes,
    ICompanyPrecisionPolicyProvider precision,
    ICurrentTenant tenant,
    ICurrentCompany company
) : ISalesPresentationPriceReader
{
    internal const string MissingPrice = "El producto no tiene precio de venta configurado.";

    public async Task<IReadOnlyList<SalesPresentationPriceResult>> ReadAsync(
        IReadOnlyList<SalesPresentationPriceReference> references,
        Guid? priceListId,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(references);
        ct.ThrowIfCancellationRequested();
        if (references.Count == 0)
            return [];
        var loaded = (
            await items.GetByIdsWithCommercialIdentityAsync(
                references.Select(r => r.ItemId).Distinct().ToArray(),
                tenant.TenantId,
                ct
            )
        ).ToDictionary(i => i.Id);
        var sellable = loaded.Values.Where(i => i.IsActive && i.SaleConfig.IsForSale).Select(i => i.Id).ToArray();
        var prices = await ResolvePricesAsync(sellable, priceListId, ct);
        var responsible = await companyTaxes.GetResponsibleSriTaxCategoryCodesAsync(company.CompanyId, tenant.TenantId, ct);
        var policy = await precision.GetEffectiveAsync(ct);
        var scale = SalesFiscalScale.From(policy);
        // Catálogo SRI reutilizado dentro de esta solicitud; no hay caché global de precios ni impuestos.
        var requestTaxes = new RequestScopedTaxResolver(taxes);
        var quoted = new Dictionary<SalesPresentationPriceReference, SalesPresentationPriceResult>();
        var results = new List<SalesPresentationPriceResult>(references.Count);
        foreach (var reference in references)
        {
            if (!quoted.TryGetValue(reference, out var result))
            {
                result = await QuoteAsync(reference, loaded, prices, responsible, policy.SalesUnitPriceDecimals,
                    scale, requestTaxes, ct);
                quoted[reference] = result;
            }
            results.Add(result);
        }
        return results;
    }

    /// <summary>
    /// Lista predeterminada: <see cref="IPricingResolver.ResolveManyAsync"/>. Lista explícita:
    /// <see cref="IPricingResolver.ResolveManyForPriceListAsync"/>, con la semántica de la resolución
    /// individual. Ambas agrupadas; un producto ausente del resultado no tiene precio.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, Result<PricingResult>>> ResolvePricesAsync(
        Guid[] itemIds,
        Guid? priceListId,
        CancellationToken ct
    )
    {
        var prices = new Dictionary<Guid, Result<PricingResult>>();
        if (itemIds.Length == 0)
            return prices;
        var batch = priceListId is { } listId
            ? await pricing.ResolveManyForPriceListAsync(itemIds, listId, ct)
            : await pricing.ResolveManyAsync(new PricingBatchContext(itemIds), ct);
        foreach (var id in itemIds)
            prices[id] = !batch.IsSuccess
                ? Result<PricingResult>.ValidationFailure(batch.Error!)
                : batch.Value!.TryGetValue(id, out var price)
                    ? Result<PricingResult>.Success(price)
                    : Result<PricingResult>.ValidationFailure(MissingPrice);
        return prices;
    }

    private async Task<SalesPresentationPriceResult> QuoteAsync(
        SalesPresentationPriceReference reference,
        Dictionary<Guid, Item> loaded,
        IReadOnlyDictionary<Guid, Result<PricingResult>> prices,
        IReadOnlyCollection<string> responsible,
        int salesUnitPriceDecimals,
        ERP.Domain.Common.FiscalOperationalScale scale,
        ISriTaxResolver requestTaxes,
        CancellationToken ct
    )
    {
        if (!loaded.TryGetValue(reference.ItemId, out var item))
            return new(null, "El producto no existe en la empresa.");
        if (!item.IsActive || !item.SaleConfig.IsForSale)
            return new(null, "El producto está inactivo o no está habilitado para venta.");
        if (string.IsNullOrWhiteSpace(item.TaxConfig.SaleVatCode))
            return new(null, "El producto no tiene IVA de venta configurado.");
        var (packaging, packagingError) = SalesLinePackagingResolver.Resolve(item, reference.PackagingLevelId, item.Code.Description);
        if (packagingError is not null)
            return new(null, packagingError);
        var price = prices[item.Id];
        if (!price.IsSuccess)
            return new(null, price.Error ?? MissingPrice);
        var unitPrice = SalesLineCommercialRules.PresentationUnitPrice(
            price.Value!.UnitPrice,
            packaging!.ConversionFactor,
            salesUnitPriceDecimals
        );
        var taxConfig = SalesUnitTaxConfig.Of(item, item.TaxConfig.SaleVatCode, responsible);
        var (quote, error) = await SalesUnitPriceQuoter.QuoteAsync(tenant.TenantId, unitPrice, taxConfig,
            requestTaxes, scale, ct, packaging.ConversionFactor);
        return quote is null ? new(null, error) : new(new(quote.Total, price.Value.CurrencyCode), null);
    }

    /// <summary>Memoria local a una lectura: cada código del catálogo SRI se consulta una sola vez.</summary>
    internal sealed class RequestScopedTaxResolver(ISriTaxResolver inner) : ISriTaxResolver
    {
        private readonly Dictionary<(string Kind, string Code), object?> values = [];

        private async Task<T> Once<T>(string kind, string code, Func<Task<T>> read)
        {
            if (values.TryGetValue((kind, code), out var value))
                return (T)value!;
            var result = await read();
            values[(kind, code)] = result;
            return result;
        }

        public Task<decimal?> GetVatRateAsync(string vatCode, CancellationToken ct = default) =>
            Once("vat-rate", vatCode, () => inner.GetVatRateAsync(vatCode, ct));
        public Task<decimal?> GetIceRateAsync(string iceCode, CancellationToken ct = default) =>
            Once("ice-rate", iceCode, () => inner.GetIceRateAsync(iceCode, ct));
        public Task<TaxRateResult?> GetVatRateWithNameAsync(string vatCode, CancellationToken ct = default) =>
            Once("vat-name", vatCode, () => inner.GetVatRateWithNameAsync(vatCode, ct));
        public Task<TaxRateResult?> GetIceRateWithNameAsync(string iceCode, CancellationToken ct = default) =>
            Once("ice-name", iceCode, () => inner.GetIceRateWithNameAsync(iceCode, ct));
        public Task<string?> GetPaymentMethodNameAsync(string code, CancellationToken ct = default) =>
            Once("payment", code, () => inner.GetPaymentMethodNameAsync(code, ct));
        public Task<SriTaxCatalogEntry?> GetVatCatalogEntryAsync(string vatCode, CancellationToken ct = default) =>
            Once("vat", vatCode, () => inner.GetVatCatalogEntryAsync(vatCode, ct));
        public Task<SriTaxCatalogEntry?> GetIceCatalogEntryAsync(string iceCode, CancellationToken ct = default) =>
            Once("ice", iceCode, () => inner.GetIceCatalogEntryAsync(iceCode, ct));
        public Task<SriTaxCatalogEntry?> GetIrbpnrCatalogEntryAsync(string irbpnrCode, CancellationToken ct = default) =>
            Once("irbpnr", irbpnrCode, () => inner.GetIrbpnrCatalogEntryAsync(irbpnrCode, ct));
    }
}
