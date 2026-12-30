using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Pricing.UseCases.PricingRules;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation;

/// <summary>
/// Una fila por PriceList activa y vigente. Precio íntegramente calculado en memoria — nada
/// se persiste. <see cref="NetPrice"/>/<see cref="MinAllowedPrice"/> son precios ANTES de
/// impuestos — Pricing nunca calcula IVA/ICE (frontera con la infraestructura tributaria
/// congelada, ver <see cref="Services.IPricingResolver"/>). El consumidor de esta simulación
/// aplica impuestos con su propio resolver tributario si necesita mostrar un precio final.
///
/// Todos los campos son por unidad base, salvo <see cref="Presentation"/>: solo se completa cuando la
/// solicitud indica una presentación y es un precio de la presentación completa con impuestos y
/// rentabilidad oficiales. Únicamente en ese caso la primera fila es el precio sin lista
/// (<see cref="PriceListId"/> null), y es la única si el usuario no tiene <see cref="PricingPermissions.View"/>.
/// </summary>
public sealed record ItemPricingSimulationRowDto(
    Guid? PriceListId,
    string PriceListCode,
    string PriceListName,
    string CurrencyCode,
    bool IsAssigned,
    PricingRuleSummaryDto RuleSummary,
    decimal NetPrice,
    decimal? MaxDiscountPercent,
    decimal MinAllowedPrice,
    ItemPresentationSimulationDto? Presentation = null
);

/// <summary>
/// Simulación de precio contra TODAS las listas de precio activas y vigentes, en una sola
/// llamada. Reutiliza exactamente la misma precedencia de reglas que <see cref="IPricingResolver"/>
/// (vía <see cref="PricingCalculation"/>) — no reimplementa ni recalcula nada del motor de
/// Pricing, solo lo aplica en batch.
///
/// Los overrides son "qué pasaría si" (edición en curso, aún no guardada) — si se omiten,
/// se usa el valor ya persistido en el ítem. <see cref="ClearMaxDiscountPercent"/> distingue el descuento
/// máximo vaciado en el formulario (sin límite del producto) del omitido. Nada de esto se persiste.
///
/// <see cref="ItemId"/> es opcional: sin él (ítem todavía no creado), no hay reglas por-ítem
/// ni asignaciones a listas posibles — la simulación corre solo con las reglas generales de
/// cada PriceList sobre <see cref="BaseSalePriceOverride"/> (obligatorio en ese caso).
/// </summary>
public sealed record GetItemPricingSimulationQuery(
    Guid? ItemId,
    decimal? BaseSalePriceOverride = null,
    decimal? MaxDiscountPercentOverride = null,
    SetPricingRuleCommand? ExceptionPreview = null,
    ItemPresentationSimulationInput? Presentation = null,
    bool ClearMaxDiscountPercent = false
) : IRequest<Result<IReadOnlyList<ItemPricingSimulationRowDto>>>, ICompanyScopedRequest;

public sealed class GetItemPricingSimulationQueryValidator
    : AbstractValidator<GetItemPricingSimulationQuery>
{
    public GetItemPricingSimulationQueryValidator()
    {
        RuleFor(q => q.MaxDiscountPercentOverride)
            .InclusiveBetween(0, 100)
            .WithMessage("El descuento máximo debe estar entre 0 y 100.")
            .When(q => q.MaxDiscountPercentOverride.HasValue);
        RuleFor(q => q.ClearMaxDiscountPercent)
            .Equal(false)
            .WithMessage("No se puede quitar el descuento máximo e indicar un porcentaje a la vez.")
            .When(q => q.MaxDiscountPercentOverride.HasValue);
        When(
            q => q.ExceptionPreview != null,
            () =>
            {
                RuleFor(q => q.ExceptionPreview!)
                    .SetValidator(new SetPricingRuleCommandValidator());
                RuleFor(q => q.ItemId).NotNull().Equal(q => q.ExceptionPreview!.ItemId);
            }
        );
    }
}

public sealed class GetItemPricingSimulationQueryHandler
    : IRequestHandler<
        GetItemPricingSimulationQuery,
        Result<IReadOnlyList<ItemPricingSimulationRowDto>>
    >
{
    private readonly IItemRepository _items;
    private readonly IPriceListRepository _priceLists;
    private readonly IPricingRuleRepository _rules;
    private readonly IPriceListItemRepository _assignments;
    private readonly IPricingAdjustmentStrategyResolver _strategies;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICompanyClock _companyClock;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IPresentationPriceSimulator _presentations;
    private readonly IRuntimePermissionAuthorizer _authorizer;
    private readonly ICurrentUser _user;

    public GetItemPricingSimulationQueryHandler(
        IItemRepository items,
        IPriceListRepository priceLists,
        IPricingRuleRepository rules,
        IPriceListItemRepository assignments,
        IPricingAdjustmentStrategyResolver strategies,
        ICurrentTenant t,
        ICurrentCompany c,
        ICompanyClock companyClock,
        ICompanyPrecisionPolicyProvider precision,
        IPresentationPriceSimulator presentations,
        IRuntimePermissionAuthorizer authorizer,
        ICurrentUser user
    )
    {
        _items = items;
        _priceLists = priceLists;
        _rules = rules;
        _assignments = assignments;
        _strategies = strategies;
        _t = t;
        _c = c;
        _companyClock = companyClock;
        _precision = precision;
        _presentations = presentations;
        _authorizer = authorizer;
        _user = user;
    }

    public async Task<Result<IReadOnlyList<ItemPricingSimulationRowDto>>> Handle(
        GetItemPricingSimulationQuery q,
        CancellationToken ct
    )
    {
        // Antes de cualquier lectura: sin permiso, ni las listas ni sus precios llegan a consultarse.
        var includesLists = await CanSimulateListsAsync(q, ct);
        if (!includesLists && (q.ExceptionPreview is not null || q.Presentation?.ListPrices is { Count: > 0 }))
            return Result<IReadOnlyList<ItemPricingSimulationRowDto>>.Forbidden(
                "No tiene permiso para simular precios de listas."
            );

        var tenantId = _t.TenantId;
        // ERP-PRECISION-OPERATIONAL-05B: precio neto y piso de descuento son precios unitarios de venta.
        var priceDecimals = (await _precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;

        Item? item = null;
        decimal? basePrice;
        decimal? maxDiscount;
        // Ítem aún no creado: sin ItemId no hay reglas propias ni asignaciones — solo pueden aplicar
        // las reglas generales de cada PriceList.
        IReadOnlyDictionary<Guid, PricingRule> itemRulesByList = new Dictionary<Guid, PricingRule>();
        HashSet<Guid> assignedListIds = [];

        if (q.ItemId.HasValue)
        {
            item = q.Presentation is null
                ? await _items.GetByIdLightAsync(q.ItemId.Value, tenantId, ct)
                : await _items.GetByIdForSalesPricingAsync(q.ItemId.Value, tenantId, ct);
            if (item is null)
                return Result<IReadOnlyList<ItemPricingSimulationRowDto>>.NotFound(
                    "Ítem no encontrado."
                );

            basePrice = q.BaseSalePriceOverride ?? item.BaseSalePrice;
            maxDiscount = q.ClearMaxDiscountPercent
                ? null
                : q.MaxDiscountPercentOverride ?? item.SaleConfig.MaxDiscountPercent;

            if (includesLists)
            {
                itemRulesByList = (await _rules.GetByItemAsync(tenantId, q.ItemId.Value, ct))
                    .Where(r => r.IsActive)
                    .ToDictionary(r => r.PriceListId);
                assignedListIds = (await _assignments.GetByItemAsync(tenantId, q.ItemId.Value, ct))
                    .Where(a => a.IsActive)
                    .Select(a => a.PriceListId)
                    .ToHashSet();
            }
        }
        else
        {
            basePrice = q.BaseSalePriceOverride;
            maxDiscount = q.MaxDiscountPercentOverride;
        }

        PricingRule? previewRule = null;
        if (q.ExceptionPreview is { } preview)
        {
            if (q.ItemId != preview.ItemId || !assignedListIds.Contains(preview.PriceListId))
                return Result<IReadOnlyList<ItemPricingSimulationRowDto>>.ValidationFailure(
                    "El ítem no está asignado a esta lista de precios (o la asignación está deshabilitada)."
                );
            previewRule = PricingRule.Create(
                tenantId,
                _c.CompanyId,
                preview.PriceListId,
                preview.ItemId,
                preview.RuleType,
                preview.RuleValue,
                Guid.Empty
            );
        }

        if (!basePrice.HasValue)
            return Result<IReadOnlyList<ItemPricingSimulationRowDto>>.Success(
                Array.Empty<ItemPricingSimulationRowDto>()
            );

        // 2 queries totales (o 1 sin ItemId), sin importar cuántas listas existan (nunca N+1).
        var activeLists = includesLists ? await ActiveListsAsync(tenantId, ct) : [];

        var rows = new List<ItemPricingSimulationRowDto>(activeLists.Count);
        var targets = new List<PresentationSimulationTarget>(activeLists.Count);
        foreach (var priceList in activeLists)
        {
            var isAssigned = assignedListIds.Contains(priceList.Id);

            // PRICING-LIST-ASSIGNMENT-ENFORCEMENT-02: con ItemId presente, ni la excepción ni la
            // regla general de la lista aplican sin una PriceListItem activa para (priceList.Id,
            // itemId) — mismo criterio que PricingResolver.ResolveAsync. Sin ItemId (ítem aún no
            // creado) el concepto de asignación no existe todavía: se preserva el comportamiento
            // documentado de "corre solo con las reglas generales de cada PriceList" (IsAssigned
            // se sigue reportando false, sin item no hay asignación real que reportar).
            var appliesRule = !q.ItemId.HasValue || isAssigned;

            var itemRule =
                previewRule?.PriceListId == priceList.Id
                    ? previewRule
                    : itemRulesByList.GetValueOrDefault(priceList.Id);
            targets.Add(new(priceList, appliesRule, itemRule));

            decimal netPrice;
            PricingRuleSummaryDto ruleSummary;
            if (appliesRule)
            {
                (netPrice, _) = PricingCalculation.Resolve(
                    basePrice.Value,
                    itemRule,
                    priceList,
                    _strategies,
                    priceDecimals
                );
                ruleSummary = PricingCalculation.Summarize(itemRule, priceList);
            }
            else
                (netPrice, ruleSummary) = WithoutList(basePrice.Value, priceDecimals);

            rows.Add(
                new ItemPricingSimulationRowDto(
                    priceList.Id,
                    priceList.Code,
                    priceList.Name,
                    priceList.CurrencyCode,
                    isAssigned,
                    ruleSummary,
                    netPrice,
                    maxDiscount,
                    MinAllowedPrice(netPrice, maxDiscount, priceDecimals)
                )
            );
        }

        if (q.Presentation is null)
            return Result<IReadOnlyList<ItemPricingSimulationRowDto>>.Success(rows);

        // Precio sin lista: es el que rige cuando ninguna aplica, aunque la empresa no tenga listas.
        var (baseNetPrice, baseSummary) = WithoutList(basePrice.Value, priceDecimals);
        rows.Insert(0, new(null, PricingResolver.BasePriceCode, PricingResolver.BasePriceName,
            PricingResolver.DefaultCurrencyCode, false, baseSummary, baseNetPrice, maxDiscount,
            MinAllowedPrice(baseNetPrice, maxDiscount, priceDecimals)));
        targets.Insert(0, new(null, false, null));
        var presentations = await _presentations.SimulateAsync(
            new(item, basePrice.Value, maxDiscount, q.Presentation, targets),
            ct
        );
        return presentations.IsSuccess
            ? Result<IReadOnlyList<ItemPricingSimulationRowDto>>.Success(
                rows.Zip(presentations.Value!, (row, presentation) => row with { Presentation = presentation })
                    .ToList()
            )
            : Result<IReadOnlyList<ItemPricingSimulationRowDto>>.Failure(
                presentations.Error!,
                presentations.Code
            );
    }

    /// <summary>
    /// La simulación por presentación revela precios de listas, que exigen `pricing.view`. Sin presentación se
    /// conserva el contrato anterior: basta el permiso de Ítems del endpoint.
    /// </summary>
    private async Task<bool> CanSimulateListsAsync(GetItemPricingSimulationQuery q, CancellationToken ct) =>
        q.Presentation is null
        || await _authorizer.IsAuthorizedAsync(PricingPermissions.View, _user.UserId, _user.Role ?? string.Empty, ct);

    private async Task<List<PriceList>> ActiveListsAsync(Guid tenantId, CancellationToken ct)
    {
        var today = await _companyClock.TodayAsync(_c.CompanyId, tenantId, ct);
        return (await _priceLists.GetAllAsync(tenantId, true, null, ct))
            .Where(pl => pl.IsValidOn(today))
            .ToList();
    }

    private static (decimal NetPrice, PricingRuleSummaryDto Summary) WithoutList(
        decimal basePrice,
        int priceDecimals
    ) =>
        (
            Math.Round(basePrice, priceDecimals, MidpointRounding.AwayFromZero),
            new PricingRuleSummaryDto(PriceSource.BasePrice, null, null, "Precio base")
        );

    // Precio neto (sin impuestos) — el piso de descuento se calcula sobre el mismo precio neto, nunca sobre
    // un precio con IVA/ICE incluido (eso es responsabilidad del consumidor tributario, no de Pricing).
    private static decimal MinAllowedPrice(decimal netPrice, decimal? maxDiscount, int priceDecimals) =>
        maxDiscount.HasValue
            ? Math.Round(
                netPrice * (1 - maxDiscount.Value / 100m),
                priceDecimals,
                MidpointRounding.AwayFromZero
            )
            : netPrice;
}
