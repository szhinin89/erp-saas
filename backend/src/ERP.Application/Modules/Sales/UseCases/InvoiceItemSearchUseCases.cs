using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// SALES-CONTEXTUAL-PRICING-READ-06A: <see cref="CustomerId"/> es opcional — Sales solo informa
/// el cliente actualmente seleccionado (o null); nunca decide qué PriceList corresponde ni
/// consulta PriceListCustomer/PriceListItem/PricingRule directamente. Toda esa resolución vive
/// en IPricingResolver (Customer → CompanyDefault → PVP).
/// </summary>
public sealed record SearchItemsForInvoiceQuery(
    string Query,
    Guid? WarehouseId,
    int PageSize = 10,
    Guid? CustomerId = null
) : IRequest<Result<IReadOnlyList<InvoiceItemSearchResultDto>>>, IBranchScopedRequest;

public sealed class SearchItemsForInvoiceHandler
    : IRequestHandler<SearchItemsForInvoiceQuery, Result<IReadOnlyList<InvoiceItemSearchResultDto>>>
{
    private readonly IInvoiceItemSearchRepository _repo;
    private readonly ISriCatalogResolver _sri;
    private readonly IPricingResolver _pricingResolver;
    private readonly ICurrentTenant _tenant;
    private readonly ICurrentCompany _company;
    private readonly ICurrentBranch _branch;
    private readonly ERP.Domain.Modules.Inventory.Interfaces.IWarehouseRepository _warehouses;
    private readonly ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver _preferences;
    private readonly IItemRepository _items;
    private readonly ISriTaxResolver _taxes;
    private readonly ICompanySpecialTaxResponsibilityRepository _companyTaxes;
    private readonly ICompanyPrecisionPolicyProvider _precision;

    public SearchItemsForInvoiceHandler(
        IInvoiceItemSearchRepository repo,
        ISriCatalogResolver sri,
        IPricingResolver pricingResolver,
        ICurrentTenant tenant,
        ICurrentCompany company,
        ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver preferences,
        ICurrentBranch branch,
        ERP.Domain.Modules.Inventory.Interfaces.IWarehouseRepository warehouses,
        IItemRepository items,
        ISriTaxResolver taxes,
        ICompanySpecialTaxResponsibilityRepository companyTaxes,
        ICompanyPrecisionPolicyProvider precision
    )
    {
        _items = items;
        _taxes = taxes;
        _companyTaxes = companyTaxes;
        _precision = precision;
        _repo = repo;
        _sri = sri;
        _pricingResolver = pricingResolver;
        _tenant = tenant;
        _company = company;
        _preferences = preferences;
        _branch = branch;
        _warehouses = warehouses;
    }

    public async Task<Result<IReadOnlyList<InvoiceItemSearchResultDto>>> Handle(
        SearchItemsForInvoiceQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!await SalesWarehouseGuard.AreValidAsync([request.WarehouseId],
                _tenant.TenantId, _company.CompanyId, _branch.BranchId, _warehouses, cancellationToken))
            return Result<IReadOnlyList<InvoiceItemSearchResultDto>>.ValidationFailure(SalesWarehouseGuard.Error);

        var q = request.Query.Trim();
        if (q.Length < 2)
            return Result<IReadOnlyList<InvoiceItemSearchResultDto>>.Success(
                Array.Empty<InvoiceItemSearchResultDto>()
            );

        var matches = await _repo.SearchAsync(
            _tenant.TenantId,
            _company.CompanyId,
            q,
            request.WarehouseId,
            Math.Clamp(request.PageSize, 1, 20),
            cancellationToken
        );

        if (matches.Count == 0)
            return Result<IReadOnlyList<InvoiceItemSearchResultDto>>.Success(
                Array.Empty<InvoiceItemSearchResultDto>()
            );

        // Batch-resolve unique tax codes — ISriCatalogResolver filters by IsActive
        var vatCodes = matches.Select(m => m.VatCode).OfType<string>().Distinct();
        var iceCodes = matches.Select(m => m.IceCode).OfType<string>().Distinct();

        var vatMap = await _sri.ResolveVatRatesAsync(vatCodes, cancellationToken);
        var iceMap = await _sri.ResolveIceRatesAsync(iceCodes, cancellationToken);

        // PRICING-PRESENTATIONS-01 F4-C — una sola llamada batch a Pricing para todos los resultados:
        // la unidad base y, si el código identificó una, su presentación. Las demás no se cotizan.
        // Sales no resuelve listas, asignaciones ni reglas por su cuenta.
        var policy = await _precision.GetEffectiveAsync(cancellationToken);
        var prices = await SalesLinePriceReference.LoadAsync(
            _pricingResolver,
            request.CustomerId,
            matches.Select(m => new PresentationPriceKey(m.Id, m.MatchedPackagingLevelId)),
            policy.SalesUnitPriceDecimals,
            cancellationToken
        );

        // ADR-053 etapa 7 — el precio final de una unidad lo produce la misma configuración
        // tributaria y el mismo motor que la factura (SalesUnitPriceQuoter): IVA del ítem e
        // ICE/IRBPNR aplicables según ítem y responsabilidad de la empresa.
        var items = (
            await _items.GetByIdsWithSpecialTaxConfigurationsAsync(
                matches.Select(m => m.Id).ToList(),
                _tenant.TenantId,
                cancellationToken
            )
        ).ToDictionary(i => i.Id);
        var companyResponsibleCodes = await _companyTaxes.GetResponsibleSriTaxCategoryCodesAsync(
            _company.CompanyId,
            _tenant.TenantId,
            cancellationToken
        );
        var scale = SalesFiscalScale.From(policy);
        // Cada código del catálogo SRI se consulta una sola vez por búsqueda, no por resultado.
        var requestTaxes = new SalesPresentationPriceReader.RequestScopedTaxResolver(_taxes);

        var preferences = await _preferences.ResolveAsync(cancellationToken);
        var results = new List<InvoiceItemSearchResultDto>(matches.Count);
        foreach (var m in matches)
        {
            var taxConfig =
                !string.IsNullOrWhiteSpace(m.VatCode) && items.TryGetValue(m.Id, out var item)
                    ? SalesUnitTaxConfig.Of(item, m.VatCode, companyResponsibleCodes)
                    : null;
            // "Promo" solo cuando el PricingResult trae una regla realmente aplicada.
            var appliedRule =
                prices.Find(new(m.Id)) is { RuleApplied: not null } unit ? unit : null;
            var finalSalePrice = await TotalAsync(m.SalePriceWithoutTax, 1m);
            var discountedFinalSalePrice = await TotalAsync(appliedRule?.NetPresentationPrice, 1m);
            var presentation = prices.Find(new(m.Id, m.MatchedPackagingLevelId));
            results.Add(
                Enrich(m, vatMap, iceMap, appliedRule, finalSalePrice, discountedFinalSalePrice) with
                {
                    PresentationPrice = presentation is null
                        ? null
                        : ToPresentationPrice(
                            presentation,
                            prices.ListPrice(presentation, presentation.ConversionFactor)!.Value,
                            await TotalAsync(presentation.NetPresentationPrice, presentation.ConversionFactor)
                        ),
                    StockControlEnabled = ERP.Domain.Modules.Inventory.Policies.SaleStockPolicy.RequiresAvailableStock(
                        m.ParticipatesInInventory, preferences.Inventory.StockControlEnabled,
                        m.StockControlEnabled, preferences.SalesPos.AllowSellWithoutStock)
                }
            );

            Task<decimal?> TotalAsync(decimal? price, decimal factor) =>
                UnitTotalAsync(price, factor, taxConfig, requestTaxes, scale, cancellationToken);
        }
        return Result<IReadOnlyList<InvoiceItemSearchResultDto>>.Success(results);
    }

    private static InvoiceItemPresentationPriceDto ToPresentationPrice(
        PresentationPricingResult price,
        decimal listPrice,
        decimal? finalPrice
    ) =>
        new(
            price.PackagingLevelId,
            // Sin regla no hay un precio anterior que mostrar: el propio y el proporcional son el precio.
            price.RuleApplied is null ? price.NetPresentationPrice : listPrice,
            price.NetPresentationPrice,
            finalPrice,
            price.RuleApplied is not null || price.Origin == PresentationPriceOrigin.ListPresentationPrice
                ? price.PriceListName
                : null,
            price.RuleDescription
        );

    /// <summary>Total oficial de una unidad o presentación (factor = sus unidades base); sin precio o con configuración tributaria no resoluble no hay precio final.</summary>
    private async Task<decimal?> UnitTotalAsync(
        decimal? unitPrice,
        decimal conversionFactor,
        SalesUnitTaxConfig? taxConfig,
        ISriTaxResolver taxes,
        FiscalOperationalScale scale,
        CancellationToken ct
    )
    {
        if (unitPrice is null || taxConfig is null)
            return null;
        var (result, _) = await SalesUnitPriceQuoter.QuoteAsync(
            _tenant.TenantId,
            unitPrice.Value,
            taxConfig,
            taxes,
            scale,
            ct,
            conversionFactor
        );
        return result?.Total;
    }

    private static InvoiceItemSearchResultDto Enrich(
        InvoiceItemMatch match,
        IReadOnlyDictionary<string, SriVatInfo> vatMap,
        IReadOnlyDictionary<string, SriIceInfo> iceMap,
        PresentationPricingResult? appliedRule,
        decimal? finalSalePrice,
        decimal? discountedFinalSalePrice
    )
    {
        var vatInfo = !string.IsNullOrWhiteSpace(match.VatCode)
            ? vatMap.GetValueOrDefault(match.VatCode)
            : null;
        var iceInfo = !string.IsNullOrWhiteSpace(match.IceCode)
            ? iceMap.GetValueOrDefault(match.IceCode)
            : null;

        var vatPct = vatInfo?.Percent ?? 0m;
        var icePct = iceInfo?.Percent ?? 0m;

        var vatDisplay = vatInfo is not null
            ? vatPct == 0m
                ? "IVA 0%"
                : $"IVA {vatPct:0.##}%"
            : "Sin IVA";
        var iceDisplay = iceInfo is not null ? $"ICE {icePct:0.##}%" : "—";

        return new InvoiceItemSearchResultDto(
            match.Id,
            match.Sku,
            match.Description,
            match.ProductFamilyName,
            match.UomAbbrev,
            match.ParticipatesInInventory,
            match.WarehouseName,
            match.AvailableStock,
            match.AverageCost,
            match.SalePriceWithoutTax,
            finalSalePrice,
            vatDisplay,
            iceDisplay,
            match.VatCode,
            match.IceCode,
            match.BaseUomCode,
            match.PackagingLevels,
            match.MatchedPackagingLevelId,
            appliedRule?.PriceListName,
            appliedRule?.RuleDescription,
            appliedRule?.NetPresentationPrice,
            discountedFinalSalePrice
        );
    }
}
