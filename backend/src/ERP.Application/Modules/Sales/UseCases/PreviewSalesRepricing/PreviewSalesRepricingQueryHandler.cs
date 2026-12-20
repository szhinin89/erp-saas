using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases.PreviewSalesRepricing;

public sealed class PreviewSalesRepricingQueryHandler
    : IRequestHandler<
        PreviewSalesRepricingQuery,
        Result<IReadOnlyList<SalesRepricingPreviewItemDto>>
    >
{
    private readonly IPricingResolver _pricing;

    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IItemRepository _items;
    private readonly ICurrentTenant _tenant;

    public PreviewSalesRepricingQueryHandler(
        IPricingResolver pricing,
        ICompanyPrecisionPolicyProvider precision,
        IItemRepository items,
        ICurrentTenant tenant
    )
    {
        _pricing = pricing;
        _precision = precision;
        _items = items;
        _tenant = tenant;
    }

    public async Task<Result<IReadOnlyList<SalesRepricingPreviewItemDto>>> Handle(
        PreviewSalesRepricingQuery request,
        CancellationToken ct
    )
    {
        var lines = request.Lines.Distinct().ToList();
        var itemIds = lines.Select(l => l.ItemId).Distinct().ToList();
        if (itemIds.Count == 0)
            return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.Success(
                Array.Empty<SalesRepricingPreviewItemDto>()
            );

        // Exactamente 2 llamadas batch (viejo cliente, nuevo cliente), nunca una por ítem —
        // mismo IPricingResolver.ResolveManyAsync que ya usa SalesLineBuilder (06B). Sales no
        // resuelve listas ni invoca PricingCalculation: solo compone dos resultados ya resueltos.
        var oldPricing = await _pricing.ResolveManyAsync(
            new PricingBatchContext(itemIds, request.OldCustomerId),
            ct
        );
        if (!oldPricing.IsSuccess)
            return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.ValidationFailure(
                oldPricing.Error!
            );

        var newPricing = await _pricing.ResolveManyAsync(
            new PricingBatchContext(itemIds, request.NewCustomerId),
            ct
        );
        if (!newPricing.IsSuccess)
            return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.ValidationFailure(
                newPricing.Error!
            );

        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;
        var oldByItem = oldPricing.Value!;
        var newByItem = newPricing.Value!;

        var catalog = new Dictionary<Guid, Item?>();
        var items = new List<SalesRepricingPreviewItemDto>();
        foreach (var (itemId, packagingLevelId) in lines)
        {
            // Un ítem sin BaseSalePrice simplemente no aparece en ninguno de los dos diccionarios
            // (ResolveManyAsync ya lo excluye) — sin precio no hay nada que previsualizar.
            if (
                !oldByItem.TryGetValue(itemId, out var oldResult)
                || !newByItem.TryGetValue(itemId, out var newResult)
            )
                continue;

            var oldPrice = Round(oldResult.UnitPrice, priceDecimals);
            var newPrice = Round(newResult.UnitPrice, priceDecimals);

            // ADR-053 §21 — precio de la presentación de la línea: misma resolución de presentación
            // que el guardado y la fórmula única de precio por presentación.
            if (!catalog.TryGetValue(itemId, out var item))
                catalog[itemId] = item = await _items.GetByIdAsync(itemId, _tenant.TenantId, ct);
            if (item is null)
                continue;
            var (packaging, packagingError) = SalesLinePackagingResolver.Resolve(
                item,
                packagingLevelId,
                item.Code.Description
            );
            if (packagingError is not null)
                return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.ValidationFailure(
                    packagingError
                );

            items.Add(
                new SalesRepricingPreviewItemDto(
                    itemId,
                    oldPrice,
                    newPrice,
                    Changed: oldPrice != newPrice,
                    oldResult.PriceListId,
                    oldResult.PriceListName,
                    newResult.PriceListId,
                    newResult.PriceListName,
                    oldResult.SelectionSource,
                    newResult.SelectionSource,
                    newResult.RuleDescription,
                    newResult.BasePrice,
                    packaging!.PackagingLevelId,
                    SalesLineCommercialRules.PresentationUnitPrice(
                        newResult.UnitPrice,
                        packaging.ConversionFactor,
                        priceDecimals
                    )
                )
            );
        }

        return Result<IReadOnlyList<SalesRepricingPreviewItemDto>>.Success(items);
    }

    // Misma precisión que Pricing usa para el precio unitario de venta (salesUnitPriceDecimals de la
    // política de la empresa, ERP-PRECISION-OPERATIONAL-05B), redondeo AwayFromZero — evita falsos
    // "Changed=true" por ruido de precisión.
    private static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
