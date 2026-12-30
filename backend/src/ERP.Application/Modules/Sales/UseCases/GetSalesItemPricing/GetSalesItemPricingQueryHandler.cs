using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Purchases;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases.GetSalesItemPricing;

public sealed class GetSalesItemPricingQueryHandler
    : IRequestHandler<GetSalesItemPricingQuery, Result<SalesItemPricingDto>>
{
    private readonly IItemRepository _itemRepo;
    private readonly IPricingResolver _pricingResolver;
    private readonly ISriTaxResolver _taxResolver;
    private readonly ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository _companyTaxRepo;
    private readonly ICurrentTenant _tenant;
    private readonly ICurrentCompany _company;
    private readonly ICompanyPrecisionPolicyProvider _precision;

    public GetSalesItemPricingQueryHandler(
        IItemRepository itemRepo,
        IPricingResolver pricingResolver,
        ISriTaxResolver taxResolver,
        ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository companyTaxRepo,
        ICurrentTenant tenant,
        ICurrentCompany company,
        ICompanyPrecisionPolicyProvider precision
    )
    {
        _itemRepo = itemRepo;
        _pricingResolver = pricingResolver;
        _taxResolver = taxResolver;
        _companyTaxRepo = companyTaxRepo;
        _tenant = tenant;
        _company = company;
        _precision = precision;
    }

    public async Task<Result<SalesItemPricingDto>> Handle(
        GetSalesItemPricingQuery request,
        CancellationToken ct
    )
    {
        // ADR-053 §21: impuestos y presentaciones, sin producto cartesiano de colecciones.
        var item = await _itemRepo.GetByIdForSalesPricingAsync(request.ItemId, _tenant.TenantId, ct);
        if (item is null)
            return Result<SalesItemPricingDto>.NotFound("Ítem no encontrado.");

        if (!item.IsActive || !item.SaleConfig.IsForSale)
            return Result<SalesItemPricingDto>.ValidationFailure(
                $"El producto '{item.Code.Description}' está inactivo o no está habilitado para venta."
            );

        var pricingResult = await _pricingResolver.ResolveAsync(
            new PricingContext(request.ItemId, request.CustomerId),
            ct
        );
        if (!pricingResult.IsSuccess)
            return Result<SalesItemPricingDto>.ValidationFailure(pricingResult.Error!);

        // ADR-053 §21 — presentación de la línea: misma resolución que el guardado (activa y del ítem).
        var (packaging, packagingError) = SalesLinePackagingResolver.Resolve(
            item,
            request.PackagingLevelId,
            item.Code.Description
        );
        if (packagingError is not null)
            return Result<SalesItemPricingDto>.ValidationFailure(packagingError);
        var sourceFactor = 1m;
        Guid? sourceLevelId = null;
        if (request.SourceUnitPrice.HasValue)
        {
            if (request.SourceUnitPrice.Value < 0)
                return Result<SalesItemPricingDto>.ValidationFailure("El precio no puede ser negativo.");
            var (source, sourceError) = SalesLinePackagingResolver.Resolve(
                item, request.SourcePackagingLevelId, item.Code.Description);
            if (sourceError is not null)
                return Result<SalesItemPricingDto>.ValidationFailure(sourceError);
            sourceFactor = source!.ConversionFactor;
            sourceLevelId = source.PackagingLevelId;
        }
        // PRICING-PRESENTATIONS-01 F4 — con un precio de origen, se convierte entre presentaciones: el manual o
        // acordado siempre, y el automático mientras ninguna de las dos tenga precio propio.
        var (catalog, catalogError) = await CatalogPriceAsync(
            request,
            packaging!.PackagingLevelId,
            sourceLevelId,
            ct
        );
        if (catalogError is not null)
            return Result<SalesItemPricingDto>.ValidationFailure(catalogError);
        var presentationUnitPrice =
            catalog?.NetPresentationPrice
            ?? SalesLineCommercialRules.PresentationUnitPrice(
                request.SourceUnitPrice!.Value,
                packaging.ConversionFactor,
                (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals,
                sourceFactor
            );
        var discountDescription = catalog is null
            ? pricingResult.Value!.RuleDescription
            : catalog.RuleDescription;

        var vatCode = item.TaxConfig.SaleVatCode;
        string? vatName = null;
        if (!string.IsNullOrWhiteSpace(vatCode))
        {
            var vatResult = await _taxResolver.GetVatRateWithNameAsync(vatCode, ct);
            vatName = vatResult?.Name;
        }

        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1) — ICE se calcula SOLO si el ítem tiene
        // ItemSpecialTaxConfiguration activa Y la empresa está marcada responsable de aplicarlo en
        // ventas.
        var iceConfig = item.SpecialTaxConfigurations.FirstOrDefault(c =>
            c.IsActive && c.SriTaxCategoryCode == SriTaxCategoryCodes.Ice
        );
        var companyResponsibleCodes = await _companyTaxRepo.GetResponsibleSriTaxCategoryCodesAsync(
            _company.CompanyId,
            _tenant.TenantId,
            ct
        );
        var iceCode =
            iceConfig is not null && companyResponsibleCodes.Contains(SriTaxCategoryCodes.Ice)
                ? iceConfig.TaxCatalogCode
                : null;
        string? iceName = null;
        if (!string.IsNullOrWhiteSpace(iceCode))
        {
            var iceResult = await _taxResolver.GetIceRateWithNameAsync(iceCode, ct);
            iceName = iceResult?.Name;
        }

        return Result<SalesItemPricingDto>.Success(
            new SalesItemPricingDto(
                item.Id,
                pricingResult.Value!.UnitPrice,
                vatCode,
                vatName,
                iceCode,
                iceName,
                item.SaleConfig.MaxDiscountPercent,
                pricingResult.Value!.PriceListCode,
                pricingResult.Value!.BasePrice,
                pricingResult.Value!.PriceListName,
                discountDescription,
                pricingResult.Value!.PriceListId,
                packaging.PackagingLevelId,
                presentationUnitPrice
            )
        );
    }

    /// <summary>
    /// Precio de catálogo de la presentación pedida, o null si corresponde convertir el precio de origen.
    /// </summary>
    private async Task<(PresentationPricingResult? Price, string? Error)> CatalogPriceAsync(
        GetSalesItemPricingQuery request,
        Guid? targetLevelId,
        Guid? sourceLevelId,
        CancellationToken ct
    )
    {
        if (request.SourceUnitPrice.HasValue && !request.SourcePriceIsAutomatic)
            return (null, null);

        var target = await ResolveAsync(targetLevelId);
        if (!target.IsSuccess)
            return (null, target.Error);
        if (!request.SourceUnitPrice.HasValue || target.Value!.HasIndependentPrice)
            return (target.Value, null);

        var source = await ResolveAsync(sourceLevelId);
        if (!source.IsSuccess)
            return (null, source.Error);
        return (source.Value!.HasIndependentPrice ? target.Value : null, null);

        Task<Result<PresentationPricingResult>> ResolveAsync(Guid? levelId) =>
            _pricingResolver.ResolvePresentationAsync(
                new PresentationPricingContext(request.ItemId, levelId, request.CustomerId),
                ct
            );
    }
}
