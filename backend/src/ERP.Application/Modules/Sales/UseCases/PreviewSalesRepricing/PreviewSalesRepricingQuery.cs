using ERP.Application.Common;
using ERP.Application.Modules.Pricing.Services;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases.PreviewSalesRepricing;

/// <summary>
/// SALES-CUSTOMER-REPRICING-PREVIEW-06C1: previsualiza cómo cambiaría el precio de las líneas
/// ya cargadas en un Draft si el cliente pasara de <see cref="OldCustomerId"/> a
/// <see cref="NewCustomerId"/> — SOLO lectura, no aplica ningún cambio. Sales nunca resuelve
/// listas de precios ni invoca PricingCalculation directamente: delega ambas resoluciones a
/// IPricingResolver.ResolveManyPresentationsAsync (mismo SSOT que Create/Update Draft), una vez
/// por cliente, nunca por ítem.
/// </summary>
/// ADR-053 §21: cada línea informa su presentación; el precio de la presentación lo calcula el servidor.
public sealed record PreviewSalesRepricingQuery(
    IReadOnlyList<SalesRepricingLineInput> Lines,
    Guid? OldCustomerId,
    Guid? NewCustomerId
) : IRequest<Result<IReadOnlyList<SalesRepricingPreviewItemDto>>>, ICompanyScopedRequest;

/// <summary>Ítem de una línea y su presentación (null = unidad base).</summary>
public sealed record SalesRepricingLineInput(Guid ItemId, Guid? PackagingLevelId = null);

/// <summary>
/// Comparación de precio resuelto para un ítem entre el cliente anterior y el nuevo. Los campos
/// "Old*"/"New*" reflejan exactamente lo que devolvió <see cref="Pricing.DTOs.PresentationPricingResult"/>
/// para cada cliente — ninguno se recalcula ni ajusta aquí. Los precios resueltos y NewBasePrice son por
/// unidad base; lista, origen y descuento corresponden a la presentación de la línea.
/// </summary>
public sealed record SalesRepricingPreviewItemDto(
    Guid ItemId,
    decimal OldResolvedPrice,
    decimal NewResolvedPrice,
    bool Changed,
    Guid? OldPriceListId,
    string OldPriceListName,
    Guid? NewPriceListId,
    string NewPriceListName,
    PriceListSelectionSource? OldSelectionSource,
    PriceListSelectionSource? NewSelectionSource,
    string? NewDiscountDescription,
    // SALES-CUSTOMER-REPRICE-METADATA-06C2A: precio de lista ANTES de cualquier descuento
    // (Item.BaseSalePrice, por unidad base) — sin esto, el frontend no podía reconstruir
    // el mismo estado de línea que produce addLineWithItem (ver SalesItemPricingDto.basePrice,
    // mismo campo en el endpoint de pricing puntual).
    decimal NewBasePrice,
    // ADR-053 §21 — presentación de la línea (null = unidad base) y el precio unitario resuelto para
    // el cliente nuevo en esa presentación (IPricingResolver, ADR-021 F4-A).
    Guid? PackagingLevelId,
    decimal NewPresentationUnitPrice
);
