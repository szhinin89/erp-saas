using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Items;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Items.UseCases.Profitability;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;
using ERP.Domain.Modules.Purchases;

namespace ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation;

/// <summary>
/// Presentación a simular y valores comerciales temporales; nada se guarda. Todo valor omitido toma el
/// persistido del ítem (PRICING-PRESENTATIONS-01 F3-A).
/// </summary>
/// <param name="PackagingLevelId">
/// Presentación guardada del ítem. Null con <paramref name="ConversionFactor"/> = presentación aún no guardada;
/// null sin él = unidad base.
/// </param>
/// <param name="ConversionFactor">Cantidad base en edición, con la escala de factores de la empresa.</param>
/// <param name="GeneralPrice">Precio general en edición; con <c>price</c> null simula que no hay uno activo.</param>
/// <param name="ListPrices">
/// Precios de la presentación en listas aplicables; con <c>price</c> null simula que no hay uno activo. Requiere
/// <c>pricing.view</c>.
/// </param>
/// <param name="DiscountPercent">Descuento a simular; no puede superar el descuento máximo del ítem.</param>
/// <param name="Taxes">Impuestos de venta en edición; obligatorio si el ítem aún no existe.</param>
public sealed record ItemPresentationSimulationInput(
    Guid? PackagingLevelId = null,
    decimal? ConversionFactor = null,
    SimulatedPresentationPrice? GeneralPrice = null,
    IReadOnlyList<SimulatedListPresentationPrice>? ListPrices = null,
    decimal? DiscountPercent = null,
    SimulatedSaleTaxes? Taxes = null
);

public sealed record SimulatedPresentationPrice(decimal? Price);

public sealed record SimulatedListPresentationPrice(Guid PriceListId, decimal? Price);

public sealed record SimulatedSaleTaxes(string VatCode, string? IceCode = null, string? IrbpnrCode = null);

/// <summary>Precio de una presentación completa en una lista (o sin lista), con la precedencia de ADR-021.</summary>
/// <param name="PackagingLevelId">Presentación simulada tal como se solicitó.</param>
/// <param name="ConversionFactor">Cantidad base usada; ya incluida en todos los importes.</param>
/// <param name="Origin">Nivel de la precedencia que determinó el precio.</param>
/// <param name="RuleDescription">Regla de la lista aplicada; null si no intervino ninguna.</param>
/// <param name="GeneralPresentationPrice">Precio general usado como precio o referencia; null si no intervino.</param>
/// <param name="Normal">Venta sin descuento.</param>
/// <param name="Discounted">Venta con el descuento solicitado; null si no se solicitó.</param>
public sealed record ItemPresentationSimulationDto(
    Guid? PackagingLevelId,
    decimal ConversionFactor,
    PresentationPriceOrigin Origin,
    string? RuleDescription,
    decimal? GeneralPresentationPrice,
    PresentationSaleSimulationDto Normal,
    PresentationSaleSimulationDto? Discounted
);

/// <summary>Una presentación vendida, cotizada con el motor fiscal de la factura.</summary>
/// <param name="NetPrice">Precio sin impuestos; con descuento, la base que declararía la factura.</param>
/// <param name="Cost">Costo promedio × cantidad base; null si el ítem aún no existe o no tiene existencias.</param>
/// <param name="MarginAmount">Precio menos costo; null sin costo disponible.</param>
/// <param name="MarginPercent">Margen sobre el precio; null sin costo o con precio cero, donde no está definido.</param>
public sealed record PresentationSaleSimulationDto(
    decimal DiscountPercent,
    decimal NetPrice,
    decimal VatAmount,
    decimal IceAmount,
    decimal IrbpnrAmount,
    decimal TotalTax,
    decimal Total,
    decimal? Cost,
    decimal? MarginAmount,
    decimal? MarginPercent,
    string? MarginStatus
);

/// <summary>Lista de una fila de la simulación. Applies = su precio y su regla alcanzan al ítem.</summary>
public sealed record PresentationSimulationTarget(PriceList? List, bool Applies, PricingRule? ItemRule);

/// <param name="Item">Ítem con sus presentaciones e impuestos; null = aún no creado.</param>
/// <param name="Targets">
/// Destinos ya autorizados: solo se consultan y calculan los precios de estas listas.
/// </param>
public sealed record PresentationSimulationRequest(
    Item? Item,
    decimal BasePrice,
    decimal? MaxDiscountPercent,
    ItemPresentationSimulationInput Input,
    IReadOnlyList<PresentationSimulationTarget> Targets
);

/// <summary>Precio general de una presentación aún no guardada, con su cantidad base ya validada.</summary>
public sealed record DraftGeneralPrice(decimal ConversionFactor, PresentationPriceDecision Decision);

public interface IPresentationPriceSimulator
{
    /// <summary>
    /// Precio general de las presentaciones de un ítem aún no creado, en el orden recibido. Mismas validaciones y
    /// decisión que <see cref="SimulateAsync"/>, sin impuestos, costo ni rentabilidad.
    /// </summary>
    Task<Result<IReadOnlyList<DraftGeneralPrice>>> ResolveDraftGeneralPricesAsync(
        decimal basePrice,
        IReadOnlyList<ItemPresentationSimulationInput> presentations,
        CancellationToken ct
    );

    /// <summary>Un resultado por destino, en orden. Solo lectura.</summary>
    Task<Result<IReadOnlyList<ItemPresentationSimulationDto>>> SimulateAsync(
        PresentationSimulationRequest request,
        CancellationToken ct
    );
}

/// <summary>
/// Orquesta los servicios oficiales sobre valores en edición: <see cref="PricingCalculation.ResolvePresentation"/>
/// (precedencia y redondeo), <see cref="SalesUnitPriceQuoter"/> (impuestos y total de la factura con el factor de
/// la presentación) y la rentabilidad de Ítems. Sin fórmulas propias de precio ni de impuestos.
/// </summary>
internal sealed class PresentationPriceSimulator(
    IPresentationPriceRepository presentationPrices,
    IPricingAdjustmentStrategyResolver strategies,
    IStockRepository stock,
    ISriTaxResolver taxes,
    ICompanySpecialTaxResponsibilityRepository companyTaxes,
    ICompanyPrecisionPolicyProvider precision,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IPresentationPriceSimulator
{
    private sealed record Presentation(Guid? LevelId, decimal Factor, bool IsBase);

    private sealed record Prices(decimal? General, IReadOnlyDictionary<Guid, decimal> ByList);

    public async Task<Result<IReadOnlyList<DraftGeneralPrice>>> ResolveDraftGeneralPricesAsync(
        decimal basePrice,
        IReadOnlyList<ItemPresentationSimulationInput> presentations,
        CancellationToken ct
    )
    {
        var policy = await precision.GetEffectiveAsync(ct);
        var results = new List<DraftGeneralPrice>(presentations.Count);
        foreach (var input in presentations)
        {
            var request = new PresentationSimulationRequest(null, basePrice, null, input, []);
            var (presentation, error) = ResolvePresentation(request, policy);
            error ??= InputError(request, presentation!, policy);
            if (error is not null)
                return Result<IReadOnlyList<DraftGeneralPrice>>.ValidationFailure(error);
            results.Add(
                new(
                    presentation!.Factor,
                    Decide(basePrice, presentation.Factor, input.GeneralPrice?.Price, null, null, null, policy)
                )
            );
        }
        return Result<IReadOnlyList<DraftGeneralPrice>>.Success(results);
    }

    /// <summary>Única llamada de la simulación al motor de precios.</summary>
    private PresentationPriceDecision Decide(
        decimal basePrice,
        decimal factor,
        decimal? generalPrice,
        decimal? listPrice,
        PricingRule? itemRule,
        PriceList? list,
        EffectivePrecisionPolicyDto policy
    ) =>
        PricingCalculation.ResolvePresentation(
            basePrice,
            factor,
            generalPrice,
            listPrice,
            itemRule,
            list,
            strategies,
            policy.SalesUnitPriceDecimals
        );

    public async Task<Result<IReadOnlyList<ItemPresentationSimulationDto>>> SimulateAsync(
        PresentationSimulationRequest request,
        CancellationToken ct
    )
    {
        var policy = await precision.GetEffectiveAsync(ct);
        var (presentation, error) = ResolvePresentation(request, policy);
        if (presentation is null)
            return Invalid(error!);
        if (InputError(request, presentation, policy) is { } inputError)
            return Invalid(inputError);

        // Memoria local a la solicitud: ni los impuestos ni las cotizaciones repetidas crecen con las listas.
        var requestTaxes = new SalesPresentationPriceReader.RequestScopedTaxResolver(taxes);
        var (taxConfig, taxError) = await ResolveTaxesAsync(request, requestTaxes, ct);
        if (taxConfig is null)
            return Invalid(taxError!);

        var prices = await LoadPricesAsync(request, presentation, ct);
        var cost = await PresentationCostAsync(request.Item, presentation.Factor, policy, ct);
        var quotes = new Dictionary<(decimal Price, decimal Discount), PresentationSaleSimulationDto>();
        var results = new List<ItemPresentationSimulationDto>(request.Targets.Count);
        foreach (var target in request.Targets)
        {
            var list = target.Applies ? target.List : null;
            var rule = list is null ? null : target.ItemRule;
            var decision = Decide(
                request.BasePrice,
                presentation.Factor,
                prices.General,
                list is not null && prices.ByList.TryGetValue(list.Id, out var listPrice) ? listPrice : null,
                rule,
                list,
                policy
            );

            var (normal, quoteError) = await QuoteAsync(decision.NetPrice, 0m);
            if (normal is null)
                return Invalid(quoteError!);
            PresentationSaleSimulationDto? discounted = null;
            if (request.Input.DiscountPercent is { } discount)
            {
                (discounted, quoteError) = await QuoteAsync(decision.NetPrice, discount);
                if (discounted is null)
                    return Invalid(quoteError!);
            }

            results.Add(
                new(
                    request.Input.PackagingLevelId,
                    presentation.Factor,
                    decision.Origin,
                    decision.RuleApplied is null
                        ? null
                        : PricingCalculation.Summarize(rule, list!).Description,
                    decision.GeneralPresentationPrice,
                    normal,
                    discounted
                )
            );
        }
        return Result<IReadOnlyList<ItemPresentationSimulationDto>>.Success(results);

        async Task<(PresentationSaleSimulationDto? Sale, string? Error)> QuoteAsync(
            decimal price,
            decimal discount
        )
        {
            if (quotes.TryGetValue((price, discount), out var known))
                return (known, null);
            var (quote, failure) = await SalesUnitPriceQuoter.QuoteAsync(
                tenant.TenantId,
                price,
                taxConfig,
                requestTaxes,
                SalesFiscalScale.From(policy),
                ct,
                presentation.Factor,
                discount
            );
            if (quote is null)
                return (null, failure);
            var sale = ToSale(price, discount, quote, cost, policy);
            quotes[(price, discount)] = sale;
            return (sale, null);
        }
    }

    private static Result<IReadOnlyList<ItemPresentationSimulationDto>> Invalid(string error) =>
        Result<IReadOnlyList<ItemPresentationSimulationDto>>.ValidationFailure(error);

    /// <summary>Un factor en edición debe ser guardable: mismas reglas que al configurar la presentación.</summary>
    private static (Presentation? Presentation, string? Error) ResolvePresentation(
        PresentationSimulationRequest request,
        EffectivePrecisionPolicyDto policy
    )
    {
        ItemPackagingLevel? level = null;
        if (request.Input.PackagingLevelId is { } levelId)
        {
            level = request.Item?.PackagingLevels.FirstOrDefault(l => l.Id == levelId && l.IsActive);
            if (level is null)
                return (null, "La presentación seleccionada no pertenece al ítem o está inactiva.");
        }

        if (request.Input.ConversionFactor is { } factor && factor != level?.BaseQuantity)
        {
            if (factor <= 0)
                return (null, "La cantidad base de la presentación debe ser mayor a cero.");
            if (!DecimalScale.Fits(factor, policy.ConversionFactorDecimals))
                return (
                    null,
                    $"La cantidad base de la presentación admite hasta {policy.ConversionFactorDecimals} decimales."
                );
            return level is { IsBaseUnit: true }
                ? (null, "La presentación base debe tener cantidad base 1.")
                : (new(level?.Id, factor, false), null);
        }

        if (level is not null)
            return (new(level.Id, level.BaseQuantity, level.IsBaseUnit), null);
        return (
            new(
                request.Item?.PackagingLevels.FirstOrDefault(l => l.IsActive && l.IsBaseUnit)?.Id,
                1m,
                true
            ),
            null
        );
    }

    private static string? InputError(
        PresentationSimulationRequest request,
        Presentation presentation,
        EffectivePrecisionPolicyDto policy
    )
    {
        var input = request.Input;
        var listPrices = input.ListPrices ?? [];
        if (presentation.IsBase && (input.GeneralPrice?.Price is not null || listPrices.Any(p => p.Price.HasValue)))
            return "La presentación base usa el precio base del ítem y las reglas de sus listas; no admite un precio independiente.";
        if (listPrices.Select(p => p.PriceListId).Distinct().Count() != listPrices.Count)
            return "No se puede simular más de un precio para la misma lista.";
        var applicable = request
            .Targets.Where(t => t.Applies && t.List is not null)
            .Select(t => t.List!.Id)
            .ToHashSet();
        if (listPrices.Any(p => !applicable.Contains(p.PriceListId)))
            return "La lista de precios no está activa y vigente o el ítem no está asignado a ella.";
        foreach (var price in listPrices.Select(p => p.Price).Append(input.GeneralPrice?.Price))
            if (price is { } value)
                PresentationPrice.ValidatePrice(value, policy.SalesUnitPriceDecimals);

        if (input.DiscountPercent is not { } discount)
            return null;
        if (discount is < 0 or > 100)
            return "El descuento debe estar entre 0 y 100.";
        if (SalesLineCommercialRules.PercentageScaleError(null, discount, policy.PercentageDecimals) is { } scaleError)
            return scaleError;
        return request.MaxDiscountPercent is { } max && discount > max
            ? $"El descuento excede el máximo permitido para este producto ({max}%)."
            : null;
    }

    private async Task<(SalesUnitTaxConfig? Taxes, string? Error)> ResolveTaxesAsync(
        PresentationSimulationRequest request,
        ISriTaxResolver requestTaxes,
        CancellationToken ct
    )
    {
        var responsible = await companyTaxes.GetResponsibleSriTaxCategoryCodesAsync(
            company.CompanyId,
            tenant.TenantId,
            ct
        );
        if (request.Input.Taxes is { } edited)
        {
            if (string.IsNullOrWhiteSpace(edited.VatCode))
                return (null, "El código IVA es obligatorio.");
            var (_, error) = await ItemSpecialTaxValidation.ResolveAsync(
                requestTaxes,
                edited.IceCode,
                edited.IrbpnrCode,
                ct
            );
            return error is null
                ? (SalesUnitTaxConfig.Of(edited.VatCode, edited.IceCode, edited.IrbpnrCode, responsible), null)
                : (null, error);
        }
        return string.IsNullOrWhiteSpace(request.Item?.TaxConfig.SaleVatCode)
            ? (null, "El producto no tiene IVA de venta configurado.")
            : (SalesUnitTaxConfig.Of(request.Item, request.Item.TaxConfig.SaleVatCode, responsible), null);
    }

    /// <summary>Precios persistidos activos, reemplazados por los que están en edición.</summary>
    private async Task<Prices> LoadPricesAsync(
        PresentationSimulationRequest request,
        Presentation presentation,
        CancellationToken ct
    )
    {
        decimal? general = null;
        var byList = new Dictionary<Guid, decimal>();
        if (request.Item is { } item && presentation.LevelId is { } levelId)
            foreach (
                var price in await presentationPrices.GetActiveByPresentationsAsync(
                    tenant.TenantId,
                    [(item.Id, levelId)],
                    request.Targets.Where(t => t.Applies && t.List is not null).Select(t => t.List!.Id).ToArray(),
                    ct
                )
            )
                if (price.PriceListId is { } listId)
                    byList[listId] = price.Price;
                else
                    general = price.Price;

        if (request.Input.GeneralPrice is { } simulated)
            general = simulated.Price;
        foreach (var simulatedList in request.Input.ListPrices ?? [])
            if (simulatedList.Price is { } value)
                byList[simulatedList.PriceListId] = value;
            else
                byList.Remove(simulatedList.PriceListId);
        return new(general, byList);
    }

    private async Task<decimal?> PresentationCostAsync(
        Item? item,
        decimal factor,
        EffectivePrecisionPolicyDto policy,
        CancellationToken ct
    )
    {
        if (item is null)
            return null;
        var (quantity, value) = await stock.GetAggregatedStockAsync(tenant.TenantId, item.Id, ct);
        // Sin existencias no hay costo promedio: es un dato ausente, no un costo de cero.
        if (quantity <= 0)
            return null;
        return Math.Round(
            GetItemProfitabilityHandler.AverageCost(quantity, value, policy.AverageCostDecimals) * factor,
            policy.AverageCostDecimals,
            MidpointRounding.AwayFromZero
        );
    }

    private static PresentationSaleSimulationDto ToSale(
        decimal price,
        decimal discount,
        FiscalDocumentResult quote,
        decimal? cost,
        EffectivePrecisionPolicyDto policy
    )
    {
        var line = quote.Lines.Single();
        decimal AmountOf(string code) => line.Taxes.Where(t => t.TaxCode == code).Sum(t => t.Amount);
        var net = discount == 0m ? price : line.TaxableBase;
        (decimal Amount, decimal? Percent, string Status)? margin = cost is { } knownCost
            ? GetItemProfitabilityHandler.CalcMargin(knownCost, net, policy.MoneyDecimals, policy.PercentageDecimals)
            : null;
        return new(
            discount,
            net,
            AmountOf(SriTaxCategoryCodes.Vat),
            AmountOf(SriTaxCategoryCodes.Ice),
            AmountOf(SriTaxCategoryCodes.Irbpnr),
            quote.TotalTax,
            quote.Total,
            cost,
            margin?.Amount,
            margin?.Percent,
            margin?.Status
        );
    }
}
