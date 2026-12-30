using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;

namespace ERP.Application.Modules.Pricing.Services;

public sealed partial class PricingResolver : IPricingResolver
{
    // PRICE-LIST-EXPIRED-FALLBACK-PVP-01: sentinel de "sin lista aplicable" — mismo vocabulario
    // que PricingCalculation.Summarize usa para PriceSource.BasePrice ("Precio base"), nunca un
    // código/nombre de una PriceList real.
    internal const string BasePriceCode = "PVP";
    internal const string BasePriceName = "Precio base";

    // Fallback de moneda cuando no hay ninguna PriceList de la que tomar CurrencyCode — mismo
    // default que Company.CurrencyCode (Domain), no un valor inventado aquí.
    internal const string DefaultCurrencyCode = "USD";

    private const string ItemNotFound = "Ítem no encontrado.";
    private const string MissingBasePrice =
        "El ítem no tiene precio base configurado. Verifique el maestro de productos.";

    private readonly IItemRepository _items;
    private readonly IPriceListRepository _priceLists;
    private readonly IPricingRuleRepository _rules;
    private readonly IPriceListItemRepository _assignments;
    private readonly IPriceListSelectionResolver _selection;
    private readonly IPricingAdjustmentStrategyResolver _strategies;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICompanyClock _companyClock;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IPresentationPriceRepository _presentationPrices;

    public PricingResolver(
        IItemRepository items,
        IPriceListRepository priceLists,
        IPricingRuleRepository rules,
        IPriceListItemRepository assignments,
        IPriceListSelectionResolver selection,
        IPricingAdjustmentStrategyResolver strategies,
        ICurrentTenant t,
        ICurrentCompany c,
        ICompanyClock companyClock,
        ICompanyPrecisionPolicyProvider precision,
        IPresentationPriceRepository presentationPrices
    )
    {
        _items = items;
        _priceLists = priceLists;
        _rules = rules;
        _assignments = assignments;
        _selection = selection;
        _strategies = strategies;
        _t = t;
        _c = c;
        _companyClock = companyClock;
        _precision = precision;
        _presentationPrices = presentationPrices;
    }

    public async Task<Result<PricingResult>> ResolveAsync(
        Guid itemId,
        Guid? priceListId = null,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;

        // 1. Load Item → Load Base Price
        var item = await _items.GetByIdLightAsync(itemId, tenantId, ct);
        if (item is null)
            return Result<PricingResult>.NotFound(ItemNotFound);
        if (!item.BaseSalePrice.HasValue)
            return Result<PricingResult>.ValidationFailure(MissingBasePrice);
        var basePrice = item.BaseSalePrice.Value;
        // ERP-PRECISION-OPERATIONAL-05B: el redondeo del precio unitario resuelto lo gobierna la
        // política de precisión de la empresa activa (Application resuelve, Pricing no hardcodea).
        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;

        // 2. Resolve PriceList — PRICE-LIST-EXPIRED-FALLBACK-PVP-01: una lista inexistente,
        // deshabilitada, vencida o aún no vigente NUNCA bloquea la venta. Se ignora y se cae al
        // PVP/precio base del ítem, exactamente como si el ítem no tuviera ninguna lista asignada
        // — el único bloqueo real de este método es la ausencia de BaseSalePrice (arriba).
        PriceList? priceList = priceListId.HasValue
            ? await _priceLists.GetByIdAsync(tenantId, priceListId.Value, ct)
            : (await _priceLists.GetAllAsync(tenantId, true, null, ct)).FirstOrDefault(pl =>
                pl.IsDefault
            );

        var companyToday = await _companyClock.TodayAsync(_c.CompanyId, tenantId, ct);
        var listApplies =
            priceList is not null && priceList.IsActive && priceList.IsValidOn(companyToday);

        if (!listApplies)
            return Result<PricingResult>.Success(
                BasePriceResult(itemId, basePrice, priceList?.CurrencyCode, priceDecimals)
            );

        var resolved = await TryResolveAgainstListAsync(
            tenantId,
            itemId,
            priceList!,
            basePrice,
            null,
            priceDecimals,
            ct
        );
        return Result<PricingResult>.Success(
            resolved ?? BasePriceResult(itemId, basePrice, priceList!.CurrencyCode, priceDecimals)
        );
    }

    /// <summary>
    /// PRICING-CONTEXTUAL-RESOLUTION-05C: recorre los candidatos de IPriceListSelectionResolver
    /// en orden (Customer → CompanyDefault → ...) y usa el primero cuyo ítem tenga un
    /// PriceListItem activo — exactamente el mismo criterio de asignación que ya aplica
    /// ResolveAsync(Guid, Guid?, ct) para la lista default, ahora repetido por candidato en vez
    /// de una sola lista fija. Sin CustomerId, el único candidato posible es CompanyDefault — el
    /// comportamiento es idéntico al de hoy.
    /// </summary>
    public async Task<Result<PricingResult>> ResolveAsync(
        PricingContext context,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;

        var item = await _items.GetByIdLightAsync(context.ItemId, tenantId, ct);
        if (item is null)
            return Result<PricingResult>.NotFound(ItemNotFound);
        if (!item.BaseSalePrice.HasValue)
            return Result<PricingResult>.ValidationFailure(MissingBasePrice);
        var basePrice = item.BaseSalePrice.Value;
        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;

        // IPriceListSelectionResolver ya filtra vigencia/activación de cada PriceList candidata
        // (PRICE-LIST-EXPIRED-FALLBACK-PVP-01) y ya deduplica cuando la lista del cliente
        // coincide con la default (PRICING-PRICE-LIST-SELECTION-CANDIDATES-05A1) — "misma
        // evaluación" cuando ambas son la misma lista, nunca se evalúa dos veces. CustomerId nulo
        // se propaga tal cual (PRICING-CONTEXT-NULL-CUSTOMER-05C1) — nunca se sustituye por
        // Guid.Empty como sentinel.
        var candidates = await _selection.ResolveAsync(context.CustomerId, ct);

        foreach (var candidate in candidates)
        {
            var priceList = await _priceLists.GetByIdAsync(tenantId, candidate.PriceListId, ct);
            if (priceList is null)
                continue;

            var resolved = await TryResolveAgainstListAsync(
                tenantId,
                context.ItemId,
                priceList,
                basePrice,
                candidate.Source,
                priceDecimals,
                ct
            );
            if (resolved is not null)
                return Result<PricingResult>.Success(resolved);
        }

        // Ningún candidato tenía el ítem asignado y activo — mismo fallback final que la lista
        // explícita/default inaplicable.
        return Result<PricingResult>.Success(
            BasePriceResult(context.ItemId, basePrice, null, priceDecimals)
        );
    }

    /// <summary>
    /// PRICING-CONTEXTUAL-BATCH-RESOLUTION-05D: misma decisión exacta que
    /// ResolveAsync(PricingContext, ct) (vía BuildResultForList, núcleo compartido), aplicada a
    /// N ítems con consultas en batch — NUNCA una por ítem.
    ///
    /// Queries totales, independientes de cuántos ítems traiga el batch:
    ///   1. IPriceListSelectionResolver.ResolveAsync — 1 llamada (que internamente hace ~2-3
    ///      queries propias, ya documentadas en PriceListSelectionResolver).
    ///   2. IItemRepository.GetByIdsLightAsync — 1 query para TODOS los ítems del batch.
    ///   3. Por cada candidato (típicamente 1-2: Customer y/o CompanyDefault): 1 query de
    ///      PriceList + 1 de PriceListItem activos de esa lista + 1 de PricingRule activas de esa
    ///      lista = 3 queries por candidato.
    /// Total aproximado: ~2 + 3×candidatos (usualmente 5-8 queries), sin importar si el batch
    /// trae 1 ítem o 500 — nunca N+1.
    /// </summary>
    public async Task<Result<IReadOnlyDictionary<Guid, PricingResult>>> ResolveManyAsync(
        PricingBatchContext context,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var itemIds = context.ItemIds.Distinct().ToList();
        var results = new Dictionary<Guid, PricingResult>();
        if (itemIds.Count == 0)
            return Result<IReadOnlyDictionary<Guid, PricingResult>>.Success(results);

        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;

        // 1 query: mismos candidatos ordenados que usa el resolver single — una sola fuente de
        // verdad de "qué listas corresponden a este cliente", nunca reimplementada aquí.
        var candidates = await _selection.ResolveAsync(context.CustomerId, ct);

        // 1 query: ítems + BaseSalePrice en batch. Ítems inexistentes o sin BaseSalePrice
        // simplemente no aparecen en el resultado — un ítem inválido no invalida el batch
        // completo (a diferencia del ResolveAsync single, que sí falla para ese único ítem).
        var items = await _items.GetByIdsLightAsync(itemIds, tenantId, ct);
        var basePriceByItemId = items
            .Where(i => i.BaseSalePrice.HasValue)
            .ToDictionary(i => i.Id, i => i.BaseSalePrice!.Value);

        // 3 queries por candidato (nunca por ítem): la PriceList en sí, sus PriceListItem
        // activos (para saber qué ítems están asignados) y sus PricingRule activas (para
        // resolver excepción por ítem sin una query adicional cada vez).
        var lists = new List<ListSnapshot>();
        foreach (var candidate in candidates)
        {
            var priceList = await _priceLists.GetByIdAsync(tenantId, candidate.PriceListId, ct);
            if (priceList is null)
                continue;
            lists.Add(await LoadListAsync(tenantId, priceList, candidate.Source, ct));
        }

        // Decisión por ítem: 100% en memoria, ninguna consulta adicional — recorre los mismos
        // candidatos en el mismo orden que ResolveAsync(PricingContext, ct).
        foreach (var itemId in itemIds)
        {
            if (!basePriceByItemId.TryGetValue(itemId, out var basePrice))
                continue;

            var match = lists
                .FirstOrDefault(l => l.AssignedItemIds.Contains(itemId))
                ?.MatchFor(itemId);
            results[itemId] = match is null
                ? BasePriceResult(itemId, basePrice, null, priceDecimals)
                : BuildResultForList(itemId, match, basePrice, _strategies, priceDecimals);
        }

        return Result<IReadOnlyDictionary<Guid, PricingResult>>.Success(results);
    }

    /// <summary>
    /// LABELS-L3-C.1: ResolveAsync(itemId, priceListId) para N ítems. Mismas consultas que la ruta
    /// individual, una sola vez: ítems en batch, la lista, la fecha de la empresa y, solo si la lista
    /// aplica, sus asignaciones activas y reglas activas (las mismas que usa ResolveManyAsync). La
    /// decisión por ítem es en memoria con los mismos núcleos BuildResultForList/BasePriceResult.
    /// </summary>
    public async Task<Result<IReadOnlyDictionary<Guid, PricingResult>>> ResolveManyForPriceListAsync(
        IReadOnlyList<Guid> itemIds,
        Guid priceListId,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var ids = itemIds.Distinct().ToList();
        var results = new Dictionary<Guid, PricingResult>();
        if (ids.Count == 0)
            return Result<IReadOnlyDictionary<Guid, PricingResult>>.Success(results);

        var basePriceByItemId = (await _items.GetByIdsLightAsync(ids, tenantId, ct))
            .Where(i => i.BaseSalePrice.HasValue)
            .ToDictionary(i => i.Id, i => i.BaseSalePrice!.Value);
        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;
        var (priceList, listApplies) = await LoadExplicitListAsync(tenantId, priceListId, ct);
        var snapshot = listApplies ? await LoadListAsync(tenantId, priceList!, null, ct) : null;

        foreach (var itemId in ids)
        {
            if (!basePriceByItemId.TryGetValue(itemId, out var basePrice))
                continue;
            results[itemId] = snapshot is not null && snapshot.AssignedItemIds.Contains(itemId)
                ? BuildResultForList(
                    itemId,
                    snapshot.MatchFor(itemId),
                    basePrice,
                    _strategies,
                    priceDecimals
                )
                : BasePriceResult(itemId, basePrice, priceList?.CurrencyCode, priceDecimals);
        }

        return Result<IReadOnlyDictionary<Guid, PricingResult>>.Success(results);
    }

    /// <summary>
    /// PRICING-LIST-ASSIGNMENT-ENFORCEMENT-02: la regla de una PriceList (general o excepción)
    /// solo aplica a ítems asignados y activos en ESA lista. Null = el ítem no está asignado (o
    /// la asignación está deshabilitada) — el llamador decide el siguiente paso (lista default,
    /// siguiente candidato, o PVP).
    /// </summary>
    private async Task<PricingResult?> TryResolveAgainstListAsync(
        Guid tenantId,
        Guid itemId,
        PriceList priceList,
        decimal basePrice,
        PriceListSelectionSource? selectionSource,
        int priceDecimals,
        CancellationToken ct
    )
    {
        var match = await FindListMatchAsync(tenantId, itemId, priceList, selectionSource, ct);
        return match is null
            ? null
            : BuildResultForList(itemId, match, basePrice, _strategies, priceDecimals);
    }

    /// <summary>Lista que aplica al ítem (asignación activa) y su regla activa en ella.</summary>
    private sealed record ListMatch(
        PriceList List,
        PricingRule? ItemRule,
        PriceListSelectionSource? Source
    );

    /// <summary>Asignaciones y reglas activas de una lista, leídas una sola vez por lote.</summary>
    private sealed record ListSnapshot(
        PriceList List,
        PriceListSelectionSource? Source,
        HashSet<Guid> AssignedItemIds,
        Dictionary<Guid, PricingRule> RulesByItem
    )
    {
        /// <summary>Solo para ítems de <see cref="AssignedItemIds"/>.</summary>
        public ListMatch MatchFor(Guid itemId) =>
            new(List, RulesByItem.GetValueOrDefault(itemId), Source);
    }

    private async Task<ListMatch?> FindListMatchAsync(
        Guid tenantId,
        Guid itemId,
        PriceList priceList,
        PriceListSelectionSource? selectionSource,
        CancellationToken ct
    )
    {
        var assignment = await _assignments.FindByKeyAsync(tenantId, priceList.Id, itemId, ct);
        if (assignment is not { IsActive: true })
            return null;

        var itemRule = await _rules.GetActiveForItemInListAsync(tenantId, priceList.Id, itemId, ct);
        return new(priceList, itemRule, selectionSource);
    }

    private async Task<ListSnapshot> LoadListAsync(
        Guid tenantId,
        PriceList priceList,
        PriceListSelectionSource? selectionSource,
        CancellationToken ct
    )
    {
        var assignments = await _assignments.GetByPriceListAsync(tenantId, priceList.Id, ct);
        var rules = await _rules.GetByPriceListAsync(tenantId, priceList.Id, ct);
        return new(
            priceList,
            selectionSource,
            assignments.Select(a => a.ItemId).ToHashSet(),
            rules.ToDictionary(r => r.ItemId)
        );
    }

    private async Task<(PriceList? List, bool Applies)> LoadExplicitListAsync(
        Guid tenantId,
        Guid priceListId,
        CancellationToken ct
    )
    {
        var priceList = await _priceLists.GetByIdAsync(tenantId, priceListId, ct);
        var companyToday = await _companyClock.TodayAsync(_c.CompanyId, tenantId, ct);
        return (
            priceList,
            priceList is not null && priceList.IsActive && priceList.IsValidOn(companyToday)
        );
    }

    /// <summary>
    /// Núcleo puro (sin I/O) compartido por ResolveAsync y ResolveManyAsync — PRICING-CONTEXTUAL-
    /// BATCH-RESOLUTION-05D: un solo lugar decide "excepción &gt; regla general &gt; PVP" para
    /// que single y batch nunca puedan divergir. Asume que el llamador YA confirmó que el ítem
    /// está asignado (activo) a la lista de <paramref name="match"/> — esta función no vuelve a
    /// verificarlo.
    /// </summary>
    private static PricingResult BuildResultForList(
        Guid itemId,
        ListMatch match,
        decimal basePrice,
        IPricingAdjustmentStrategyResolver strategies,
        int priceDecimals
    )
    {
        var (priceList, itemRule, selectionSource) = match;
        // Resolve Rule — regla específica del ítem (si existe) > regla general de la lista > sin
        // ajuste. Precedencia + redondeo: núcleo compartido con la simulación batch
        // (GetItemPricingSimulation) — nunca reimplementado aquí.
        var (unitPrice, ruleApplied) = PricingCalculation.Resolve(
            basePrice,
            itemRule,
            priceList,
            strategies,
            priceDecimals
        );
        var ruleDescription = ruleApplied is null
            ? null
            : PricingCalculation.Summarize(itemRule, priceList).Description;

        return new PricingResult(
            itemId,
            priceList.Id,
            priceList.Code,
            priceList.Name,
            priceList.CurrencyCode,
            basePrice,
            ruleApplied,
            unitPrice,
            ruleDescription,
            selectionSource
        );
    }

    private static PricingResult BasePriceResult(
        Guid itemId,
        decimal basePrice,
        string? currencyCode,
        int priceDecimals
    ) =>
        new(
            itemId,
            null,
            BasePriceCode,
            BasePriceName,
            currencyCode ?? DefaultCurrencyCode,
            basePrice,
            null,
            Math.Round(basePrice, priceDecimals, MidpointRounding.AwayFromZero)
        );
}
