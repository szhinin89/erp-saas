using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Domain.Modules.Items.Entities;

namespace ERP.Application.Modules.Pricing.Services;

/// <summary>
/// PRICING-PRESENTATIONS-01 F2 — precio neto por presentación. Misma selección de lista, asignación, vigencia
/// y reglas que la resolución por unidad base; la decisión es de <see cref="PricingCalculation.ResolvePresentation"/>.
/// </summary>
public sealed partial class PricingResolver
{
    private const string InvalidPresentation =
        "La presentación seleccionada no pertenece al ítem o está inactiva.";
    private const string InvalidFactor =
        "La cantidad base de la presentación debe ser mayor a cero.";

    /// <summary>Presentación validada. LevelId es la identidad con la que se buscan sus precios.</summary>
    private sealed record PresentationSubject(
        PresentationPriceKey Key,
        Guid? LevelId,
        decimal Factor,
        decimal BasePrice
    );

    public async Task<Result<PresentationPricingResult>> ResolvePresentationAsync(
        PresentationPricingContext context,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var key = new PresentationPriceKey(context.ItemId, context.PackagingLevelId);
        var subject = ValidateSubject(
            key,
            await _items.GetByIdForSalesPricingAsync(key.ItemId, tenantId, ct)
        );
        if (!subject.IsSuccess)
            return Fail(subject);

        ListMatch? match = null;
        foreach (var candidate in await _selection.ResolveAsync(context.CustomerId, ct))
        {
            var priceList = await _priceLists.GetByIdAsync(tenantId, candidate.PriceListId, ct);
            if (priceList is null)
                continue;
            match = await FindListMatchAsync(tenantId, key.ItemId, priceList, candidate.Source, ct);
            if (match is not null)
                break;
        }

        return await PriceSingleAsync(tenantId, subject.Value!, match, null, ct);
    }

    public async Task<Result<PresentationPricingResult>> ResolvePresentationForPriceListAsync(
        PresentationPriceKey presentation,
        Guid priceListId,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var subject = ValidateSubject(
            presentation,
            await _items.GetByIdForSalesPricingAsync(presentation.ItemId, tenantId, ct)
        );
        if (!subject.IsSuccess)
            return Fail(subject);

        var (priceList, applies) = await LoadExplicitListAsync(tenantId, priceListId, ct);
        var match = applies
            ? await FindListMatchAsync(tenantId, presentation.ItemId, priceList!, null, ct)
            : null;
        return await PriceSingleAsync(tenantId, subject.Value!, match, priceList?.CurrencyCode, ct);
    }

    public async Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyPresentationsAsync(
        PresentationPricingBatchContext context,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var subjects = await LoadSubjectsAsync(tenantId, context.Presentations, ct);
        var lists = new List<ListSnapshot>();
        if (subjects.Values.Any(s => s.IsSuccess))
            foreach (var candidate in await _selection.ResolveAsync(context.CustomerId, ct))
            {
                var priceList = await _priceLists.GetByIdAsync(tenantId, candidate.PriceListId, ct);
                if (priceList is not null)
                    lists.Add(await LoadListAsync(tenantId, priceList, candidate.Source, ct));
            }
        return await PriceManyAsync(tenantId, subjects, lists, null, ct);
    }

    public async Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyGeneralPresentationsAsync(
        IReadOnlyCollection<PresentationPriceKey> presentations,
        decimal? basePrice = null,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var subjects = await LoadSubjectsAsync(tenantId, presentations, ct, basePrice);
        return await PriceManyAsync(tenantId, subjects, [], null, ct);
    }

    public async Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > ResolveManyPresentationsForPriceListAsync(
        IReadOnlyCollection<PresentationPriceKey> presentations,
        Guid priceListId,
        CancellationToken ct = default
    )
    {
        var tenantId = _t.TenantId;
        var subjects = await LoadSubjectsAsync(tenantId, presentations, ct);
        var lists = new List<ListSnapshot>();
        string? currencyCode = null;
        if (subjects.Values.Any(s => s.IsSuccess))
        {
            var (priceList, applies) = await LoadExplicitListAsync(tenantId, priceListId, ct);
            currencyCode = priceList?.CurrencyCode;
            if (applies)
                lists.Add(await LoadListAsync(tenantId, priceList!, null, ct));
        }
        return await PriceManyAsync(tenantId, subjects, lists, currencyCode, ct);
    }

    /// <summary>
    /// Null y la presentación base explícita comparten <c>LevelId</c>, y por tanto precio; la clave
    /// solicitada se conserva. Sin nivel base activo, null se resuelve solo con la configuración por
    /// unidad base, como siempre.
    /// </summary>
    private static Result<PresentationSubject> ValidateSubject(
        PresentationPriceKey key,
        Item? item,
        decimal? editedBasePrice = null
    )
    {
        if (item is null)
            return Result<PresentationSubject>.NotFound(ItemNotFound);
        if ((editedBasePrice ?? item.BaseSalePrice) is not { } basePrice)
            return Result<PresentationSubject>.ValidationFailure(MissingBasePrice);
        if (key.PackagingLevelId is not { } levelId)
            return Result<PresentationSubject>.Success(
                new(
                    key,
                    item.PackagingLevels.FirstOrDefault(l => l.IsActive && l.IsBaseUnit)?.Id,
                    1m,
                    basePrice
                )
            );

        var level = item.PackagingLevels.FirstOrDefault(l => l.Id == levelId && l.IsActive);
        if (level is null)
            return Result<PresentationSubject>.ValidationFailure(InvalidPresentation);
        return level.BaseQuantity > 0
            ? Result<PresentationSubject>.Success(new(key, level.Id, level.BaseQuantity, basePrice))
            : Result<PresentationSubject>.ValidationFailure(InvalidFactor);
    }

    private static Result<PresentationPricingResult> Fail(Result<PresentationSubject> subject) =>
        Result<PresentationPricingResult>.Failure(subject.Error!, subject.Code);

    private async Task<Dictionary<PresentationPriceKey, Result<PresentationSubject>>> LoadSubjectsAsync(
        Guid tenantId,
        IReadOnlyCollection<PresentationPriceKey> presentations,
        CancellationToken ct,
        decimal? editedBasePrice = null
    )
    {
        var keys = presentations.Distinct().ToList();
        if (keys.Count == 0)
            return [];
        var items = (
            await _items.GetByIdsWithCommercialIdentityAsync(
                keys.Select(k => k.ItemId).Distinct().ToArray(),
                tenantId,
                ct
            )
        ).ToDictionary(i => i.Id);
        return keys.ToDictionary(k => k, k => ValidateSubject(k, items.GetValueOrDefault(k.ItemId), editedBasePrice));
    }

    private async Task<Result<PresentationPricingResult>> PriceSingleAsync(
        Guid tenantId,
        PresentationSubject subject,
        ListMatch? match,
        string? fallbackCurrencyCode,
        CancellationToken ct
    )
    {
        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;
        var prices = await LoadPresentationPricesAsync(
            tenantId,
            [subject],
            match is null ? [] : [match.List.Id],
            ct
        );
        return Result<PresentationPricingResult>.Success(
            BuildPresentationResult(subject, match, prices, fallbackCurrencyCode, priceDecimals)
        );
    }

    /// <summary>Una consulta de precios para todas las presentaciones y listas; la decisión es en memoria.</summary>
    private async Task<
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>>
    > PriceManyAsync(
        Guid tenantId,
        Dictionary<PresentationPriceKey, Result<PresentationSubject>> subjects,
        List<ListSnapshot> lists,
        string? fallbackCurrencyCode,
        CancellationToken ct
    )
    {
        var valid = subjects.Values.Where(s => s.IsSuccess).Select(s => s.Value!).ToList();
        if (valid.Count == 0)
            return subjects.ToDictionary(s => s.Key, s => Fail(s.Value));

        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;
        var prices = await LoadPresentationPricesAsync(
            tenantId,
            valid,
            lists.Select(l => l.List.Id).ToArray(),
            ct
        );
        return subjects.ToDictionary(
            s => s.Key,
            s =>
                s.Value.IsSuccess
                    ? Result<PresentationPricingResult>.Success(
                        BuildPresentationResult(
                            s.Value.Value!,
                            lists
                                .FirstOrDefault(l => l.AssignedItemIds.Contains(s.Key.ItemId))
                                ?.MatchFor(s.Key.ItemId),
                            prices,
                            fallbackCurrencyCode,
                            priceDecimals
                        )
                    )
                    : Fail(s.Value)
        );
    }

    /// <summary>Precios activos por presentación y lista; Guid.Empty identifica el precio general.</summary>
    private async Task<
        Dictionary<(Guid LevelId, Guid ListId), decimal>
    > LoadPresentationPricesAsync(
        Guid tenantId,
        IReadOnlyCollection<PresentationSubject> subjects,
        IReadOnlyCollection<Guid> priceListIds,
        CancellationToken ct
    )
    {
        var presentations = subjects
            .Where(s => s.LevelId.HasValue)
            .Select(s => (s.Key.ItemId, s.LevelId!.Value))
            .Distinct()
            .ToArray();
        return presentations.Length == 0
            ? []
            : (
                await _presentationPrices.GetActiveByPresentationsAsync(
                    tenantId,
                    presentations,
                    priceListIds,
                    ct
                )
            ).ToDictionary(p => (p.PackagingLevelId, p.PriceListId ?? Guid.Empty), p => p.Price);
    }

    private PresentationPricingResult BuildPresentationResult(
        PresentationSubject subject,
        ListMatch? match,
        Dictionary<(Guid LevelId, Guid ListId), decimal> prices,
        string? fallbackCurrencyCode,
        int priceDecimals
    )
    {
        decimal? PriceIn(Guid listId) =>
            subject.LevelId is { } levelId && prices.TryGetValue((levelId, listId), out var price)
                ? price
                : null;

        var decision = PricingCalculation.ResolvePresentation(
            subject.BasePrice,
            subject.Factor,
            PriceIn(Guid.Empty),
            match is null ? null : PriceIn(match.List.Id),
            match?.ItemRule,
            match?.List,
            _strategies,
            priceDecimals
        );
        return new(
            subject.Key.ItemId,
            subject.Key.PackagingLevelId,
            subject.BasePrice,
            subject.Factor,
            decision.NetPrice,
            match?.List.Id,
            match?.List.Code ?? BasePriceCode,
            match?.List.Name ?? BasePriceName,
            match?.List.CurrencyCode ?? fallbackCurrencyCode ?? DefaultCurrencyCode,
            match?.Source,
            decision.Origin,
            decision.RuleApplied,
            decision.RuleApplied is null
                ? null
                : PricingCalculation.Summarize(match!.ItemRule, match.List).Description,
            decision.GeneralPresentationPrice
        );
    }
}
