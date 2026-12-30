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
/// Orquesta los componentes oficiales: <see cref="IPricingResolver"/> (precio neto de la presentación
/// completa, propio o proporcional, ADR-021), <see cref="SalesLinePackagingResolver"/> (presentación válida y
/// su factor), <see cref="SalesUnitTaxConfig"/> (IVA/ICE/IRBPNR con responsabilidad de la empresa) y
/// <see cref="SalesUnitPriceQuoter"/> con ese factor, que construye la misma línea que la factura.
/// Sin fórmulas, redondeos ni reglas tributarias propias.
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
        var presentations = references
            .Where(r => loaded.TryGetValue(r.ItemId, out var item) && item.IsActive && item.SaleConfig.IsForSale)
            .Select(KeyOf)
            .Distinct()
            .ToArray();
        var prices = await ResolvePricesAsync(presentations, priceListId, ct);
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
                result = await QuoteAsync(reference, loaded, prices, responsible, scale, requestTaxes, ct);
                quoted[reference] = result;
            }
            results.Add(result);
        }
        return results;
    }

    private static PresentationPriceKey KeyOf(SalesPresentationPriceReference reference) =>
        new(reference.ItemId, reference.PackagingLevelId);

    /// <summary>Un solo lote por (producto, presentación), con la lista explícita o la predeterminada.</summary>
    private async Task<IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>> ResolvePricesAsync(
        PresentationPriceKey[] presentations,
        Guid? priceListId,
        CancellationToken ct
    )
    {
        if (presentations.Length == 0)
            return new Dictionary<PresentationPriceKey, Result<PresentationPricingResult>>();
        return priceListId is { } listId
            ? await pricing.ResolveManyPresentationsForPriceListAsync(presentations, listId, ct)
            : await pricing.ResolveManyPresentationsAsync(new PresentationPricingBatchContext(presentations), ct);
    }

    private async Task<SalesPresentationPriceResult> QuoteAsync(
        SalesPresentationPriceReference reference,
        Dictionary<Guid, Item> loaded,
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> prices,
        IReadOnlyCollection<string> responsible,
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
        if (item.BaseSalePrice is null)
            return new(null, MissingPrice);
        var price = prices[KeyOf(reference)];
        if (!price.IsSuccess)
            return new(null, price.Error ?? MissingPrice);
        // Ya es el precio de la presentación completa: el factor solo interviene en los impuestos.
        var taxConfig = SalesUnitTaxConfig.Of(item, item.TaxConfig.SaleVatCode, responsible);
        var (quote, error) = await SalesUnitPriceQuoter.QuoteAsync(tenant.TenantId, price.Value!.NetPresentationPrice, taxConfig,
            requestTaxes, scale, ct, packaging!.ConversionFactor);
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
