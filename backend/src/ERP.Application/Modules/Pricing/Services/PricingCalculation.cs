using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;

namespace ERP.Application.Modules.Pricing.Services;

/// <summary>
/// Núcleo puro de la precedencia de reglas del motor de Pricing (Regla del ítem &gt; Regla
/// general de la lista &gt; sin ajuste). Extraído de <see cref="PricingResolver"/> para que
/// cualquier consumidor que necesite resolver precio contra una o varias <see cref="PriceList"/>
/// (resolución puntual o simulación batch) use exactamente el mismo cálculo — cero
/// reimplementación de la fórmula en ningún otro punto del sistema.
/// </summary>
public static class PricingCalculation
{
    /// <summary>Única fuente de verdad de la precedencia — Resolve y Summarize comparten esta clasificación.</summary>
    public static PriceSource ClassifySource(PricingRule? itemRule, PriceList priceList) =>
        itemRule is not null ? PriceSource.Exception
        : priceList.RuleType.HasValue ? PriceSource.GeneralRule
        : PriceSource.BasePrice;

    public static (decimal UnitPrice, string? RuleApplied) Resolve(
        decimal basePrice,
        PricingRule? itemRule,
        PriceList priceList,
        IPricingAdjustmentStrategyResolver strategies,
        int salesUnitPriceDecimals
    )
    {
        var rule = EffectiveRule(itemRule, priceList);
        var unitPrice = rule is null
            ? basePrice
            : strategies.Resolve(rule.Type).Apply(basePrice, rule.Value);
        return (Settle(unitPrice, salesUnitPriceDecimals), rule?.Applied);
    }

    /// <summary>
    /// PRICING-PRESENTATIONS-01 F2 — precio neto de una presentación completa, con la lista ya
    /// seleccionada (<paramref name="priceList"/> null = ninguna aplica al ítem). Precedencia: precio de
    /// la presentación en la lista &gt; regla del ítem &gt; regla general &gt; precio general de la
    /// presentación &gt; precio base × factor. El precio de lista no recibe reglas. Los porcentajes y el
    /// ajuste (por unidad base, × factor) se aplican una vez sobre el precio general y se redondea una vez.
    /// Si el precio general no existe o no interviene (precio fijo por unidad base), se conserva la
    /// secuencia vigente: precio por unidad base redondeado × factor, redondeado (ADR-053 §21).
    /// </summary>
    public static PresentationPriceDecision ResolvePresentation(
        decimal basePrice,
        decimal conversionFactor,
        decimal? generalPresentationPrice,
        decimal? listPresentationPrice,
        PricingRule? itemRule,
        PriceList? priceList,
        IPricingAdjustmentStrategyResolver strategies,
        int salesUnitPriceDecimals
    )
    {
        if (priceList is not null && listPresentationPrice is { } listPrice)
            return new(
                Settle(listPrice, salesUnitPriceDecimals),
                PresentationPriceOrigin.ListPresentationPrice
            );

        var rule = priceList is null ? null : EffectiveRule(itemRule, priceList);
        var origin = rule?.Source switch
        {
            PriceSource.Exception => PresentationPriceOrigin.ItemRule,
            PriceSource.GeneralRule => PresentationPriceOrigin.ListGeneralRule,
            _ when generalPresentationPrice.HasValue =>
                PresentationPriceOrigin.GeneralPresentationPrice,
            _ => PresentationPriceOrigin.ProportionalBasePrice,
        };

        if (generalPresentationPrice is not { } general || rule?.Type == PricingRuleType.FixedPrice)
        {
            var unitPrice = priceList is null
                ? Settle(basePrice, salesUnitPriceDecimals)
                : Resolve(basePrice, itemRule, priceList, strategies, salesUnitPriceDecimals).UnitPrice;
            return new(
                SalesLineCommercialRules.PresentationUnitPrice(
                    unitPrice,
                    conversionFactor,
                    salesUnitPriceDecimals
                ),
                origin,
                rule?.Applied
            );
        }

        var price = rule is null
            ? general
            : strategies
                .Resolve(rule.Type)
                .Apply(
                    general,
                    rule.Type == PricingRuleType.FixedAdjustment
                        ? rule.Value * conversionFactor
                        : rule.Value
                );
        return new(Settle(price, salesUnitPriceDecimals), origin, rule?.Applied, general);
    }

    private sealed record PriceRule(PriceSource Source, PricingRuleType Type, decimal Value)
    {
        public string Applied =>
            $"{Type}:{Value:0.######} ({(Source == PriceSource.Exception ? "ítem" : "lista")})";
    }

    /// <summary>Única regla que aplica (nunca se combinan); null = precio de referencia sin ajuste.</summary>
    private static PriceRule? EffectiveRule(PricingRule? itemRule, PriceList priceList) =>
        ClassifySource(itemRule, priceList) switch
        {
            PriceSource.Exception => new(
                PriceSource.Exception,
                itemRule!.RuleType,
                itemRule.RuleValue
            ),
            PriceSource.GeneralRule => new(
                PriceSource.GeneralRule,
                priceList.RuleType!.Value,
                priceList.RuleValue!.Value
            ),
            _ => null,
        };

    // ERP-PRECISION-OPERATIONAL-05B: escala del precio de venta = salesUnitPriceDecimals de la
    // política de la empresa (la resuelve Application; este núcleo puro no consulta configuración).
    private static decimal Settle(decimal price, int salesUnitPriceDecimals) =>
        Math.Max(0m, Math.Round(price, salesUnitPriceDecimals, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Resumen encapsulado (Source/Type/Value/Description) del mismo cálculo de precedencia que
    /// <see cref="Resolve"/> — usado por read-models que no deben exponer RuleType/RuleValue
    /// sueltos (ver <see cref="PricingRuleSummaryDto"/>).
    /// </summary>
    public static PricingRuleSummaryDto Summarize(PricingRule? itemRule, PriceList priceList) =>
        ClassifySource(itemRule, priceList) switch
        {
            PriceSource.Exception => new PricingRuleSummaryDto(
                PriceSource.Exception,
                itemRule!.RuleType.ToString(),
                itemRule.RuleValue,
                $"{DescribeRule(itemRule.RuleType, itemRule.RuleValue)} (excepción)"
            ),
            PriceSource.GeneralRule => new PricingRuleSummaryDto(
                PriceSource.GeneralRule,
                priceList.RuleType!.Value.ToString(),
                priceList.RuleValue,
                $"{DescribeRule(priceList.RuleType.Value, priceList.RuleValue!.Value)} (regla general)"
            ),
            _ => new PricingRuleSummaryDto(PriceSource.BasePrice, null, null, "Precio base"),
        };

    private static string DescribeRule(PricingRuleType type, decimal value) =>
        type switch
        {
            PricingRuleType.PercentDiscount => $"Descuento {value:0.##}%",
            PricingRuleType.PercentMarkup => $"Recargo {value:0.##}%",
            PricingRuleType.FixedPrice => $"Precio fijo {value:0.##}",
            PricingRuleType.FixedAdjustment => $"Ajuste {(value >= 0 ? "+" : "")}{value:0.##}",
            _ => type.ToString(),
        };
}
