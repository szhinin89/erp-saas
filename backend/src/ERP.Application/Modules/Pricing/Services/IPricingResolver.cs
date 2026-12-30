using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;

namespace ERP.Application.Modules.Pricing.Services;

/// <summary>
/// Única fuente oficial de resolución de precio de venta del ERP (SSOT). Ventas, Compras,
/// Inventario, POS y Facturación deben consumir esta interfaz — nunca reimplementar la
/// lógica de "precio vigente de un ítem" localmente.
///
/// Pipeline: Item.BaseSalePrice → Resolver PriceList (explícita o default, vigente) →
/// Resolver regla (PricingRule del ítem > regla general de la lista > sin ajuste) →
/// Aplicar estrategia de ajuste → PricingResult.
///
/// PRICE-LIST-EXPIRED-FALLBACK-PVP-01: una PriceList inexistente/deshabilitada/vencida/aún no
/// vigente NUNCA bloquea la venta — se ignora y el precio cae al PVP/BaseSalePrice del ítem tal
/// cual. El único bloqueo real es la ausencia de <c>Item.BaseSalePrice</c>.
///
/// NO calcula impuestos — frontera respetada con la infraestructura tributaria congelada
/// (ISriTaxResolver). El PricingResult es un precio neto.
/// </summary>
/// <summary>
/// Contexto comercial para <see cref="IPricingResolver.ResolveAsync(PricingContext, CancellationToken)"/>
/// — Tenant/Company/fecha operativa siguen resolviéndose de forma ambiental (ICurrentTenant/
/// ICurrentCompany/ICompanyClock), nunca se pasan explícitos aquí.
///
/// PRICING-CONTEXTUAL-RESOLUTION-05C: <see cref="CustomerId"/> es opcional — sin él, la
/// resolución se comporta exactamente igual que hoy (solo PriceList.IsDefault, sin candidato de
/// cliente). Todavía NO consumido desde Sales/frontend.
/// </summary>
public sealed record PricingContext(Guid ItemId, Guid? CustomerId = null);

/// <summary>
/// Contexto comercial para <see cref="IPricingResolver.ResolveManyAsync"/> — mismo criterio que
/// <see cref="PricingContext"/> pero para varios ítems en una sola llamada (PRICING-CONTEXTUAL-
/// BATCH-RESOLUTION-05D). Pensado para consumidores tipo "buscador de ítems" que hoy resuelven
/// precio ítem-por-ítem y no deberían — ver SearchItemsForInvoiceHandler (Sales), aún NO migrado.
/// </summary>
public sealed record PricingBatchContext(IReadOnlyList<Guid> ItemIds, Guid? CustomerId = null);

/// <summary>
/// Identidad comercial de una presentación (PRICING-PRESENTATIONS-01 F2). <c>PackagingLevelId</c> null =
/// unidad base; equivale comercialmente a la presentación base explícita. El código de barras no participa.
/// </summary>
public sealed record PresentationPriceKey(Guid ItemId, Guid? PackagingLevelId = null);

/// <summary><see cref="PricingContext"/> con la presentación que se vende.</summary>
public sealed record PresentationPricingContext(
    Guid ItemId,
    Guid? PackagingLevelId = null,
    Guid? CustomerId = null
);

/// <summary><see cref="PricingBatchContext"/> por presentación; admite varias del mismo producto.</summary>
public sealed record PresentationPricingBatchContext(
    IReadOnlyCollection<PresentationPriceKey> Presentations,
    Guid? CustomerId = null
);

public interface IPricingResolver
{
    Task<Result<PricingResult>> ResolveAsync(
        Guid itemId,
        Guid? priceListId = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// PRICING-CONTEXTUAL-RESOLUTION-05C: resuelve el precio recorriendo los candidatos de
    /// <see cref="IPriceListSelectionResolver"/> en orden (Customer → CompanyDefault → ...),
    /// usando el primero cuyo ítem tenga un <c>PriceListItem</c> activo. No reimplementa ninguna
    /// fórmula — delega el cálculo por-lista a la misma ruta que <see cref="ResolveAsync(Guid, Guid?, CancellationToken)"/>.
    /// </summary>
    Task<Result<PricingResult>> ResolveAsync(
        PricingContext context,
        CancellationToken ct = default
    );

    /// <summary>
    /// PRICING-CONTEXTUAL-BATCH-RESOLUTION-05D: misma decisión exacta que
    /// <see cref="ResolveAsync(PricingContext, CancellationToken)"/> (candidatos → asignación →
    /// excepción/regla general/PVP), aplicada a N ítems con las consultas de candidatos,
    /// asignaciones y reglas en batch (nunca una por ítem). Ítems inexistentes o sin
    /// <c>BaseSalePrice</c> simplemente no aparecen en el resultado — un ítem inválido no
    /// invalida el batch completo (a diferencia de <see cref="ResolveAsync(Guid, Guid?, CancellationToken)"/>,
    /// que sí falla para un único ítem inválido).
    /// </summary>
    Task<Result<IReadOnlyDictionary<Guid, PricingResult>>> ResolveManyAsync(
        PricingBatchContext context,
        CancellationToken ct = default
    );

    /// <summary>
    /// LABELS-L3-C.1: misma decisión exacta que <see cref="ResolveAsync(Guid, Guid?, CancellationToken)"/>
    /// con una lista explícita (vigencia, activación, asignación activa, regla, PVP y moneda), aplicada a
    /// N ítems con consultas de lista, asignaciones y reglas en batch. Ítems inexistentes o sin
    /// <c>BaseSalePrice</c> no aparecen en el resultado: exactamente los casos en que el método
    /// individual falla.
    /// </summary>
    Task<Result<IReadOnlyDictionary<Guid, PricingResult>>> ResolveManyForPriceListAsync(
        IReadOnlyList<Guid> itemIds,
        Guid priceListId,
        CancellationToken ct = default
    );

    /// <summary>
    /// PRICING-PRESENTATIONS-01 F2: precio neto de una presentación completa. Selecciona la lista igual que
    /// <see cref="ResolveAsync(PricingContext, CancellationToken)"/> y aplica la precedencia de
    /// <see cref="PricingCalculation.ResolvePresentation"/>. Falla si el ítem no existe en la empresa, no
    /// tiene <c>BaseSalePrice</c>, o la presentación no es suya, está inactiva o no tiene un factor válido.
    /// </summary>
    Task<Result<PresentationPricingResult>> ResolvePresentationAsync(
        PresentationPricingContext context,
        CancellationToken ct = default
    );

    /// <summary>
    /// <see cref="ResolvePresentationAsync"/> con lista explícita, con la semántica de
    /// <see cref="ResolveAsync(Guid, Guid?, CancellationToken)"/>: una lista inaplicable no bloquea.
    /// </summary>
    Task<Result<PresentationPricingResult>> ResolvePresentationForPriceListAsync(
        PresentationPriceKey presentation,
        Guid priceListId,
        CancellationToken ct = default
    );

    /// <summary>
    /// <see cref="ResolvePresentationAsync"/> para N presentaciones con consultas agrupadas. Devuelve una
    /// entrada por clave distinta solicitada, con el mismo éxito o error que la resolución individual: una
    /// presentación inválida no invalida el lote.
    /// </summary>
    Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyPresentationsAsync(
        PresentationPricingBatchContext context,
        CancellationToken ct = default
    );

    /// <summary>
    /// <see cref="ResolveManyPresentationsAsync"/> sin ninguna lista: el precio general de cada presentación.
    /// </summary>
    /// <param name="presentations">Presentaciones guardadas.</param>
    /// <param name="basePrice">Precio base en edición; null usa el guardado.</param>
    /// <param name="ct">Token de cancelación.</param>
    Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyGeneralPresentationsAsync(
        IReadOnlyCollection<PresentationPriceKey> presentations,
        decimal? basePrice = null,
        CancellationToken ct = default
    );

    /// <summary><see cref="ResolveManyPresentationsAsync"/> con lista explícita.</summary>
    Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyPresentationsForPriceListAsync(
        IReadOnlyCollection<PresentationPriceKey> presentations,
        Guid priceListId,
        CancellationToken ct = default
    );
}
