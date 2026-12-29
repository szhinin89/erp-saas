using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;
using ERP.Domain.Modules.Pricing.Services;
using FluentAssertions;

namespace ERP.Application.Tests.Pricing;

/// <summary>PRICING-PRESENTATIONS-01 F2 — precedencia, semántica de estrategias y redondeo por presentación.</summary>
public sealed class PricingPresentationCalculationTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly PricingAdjustmentStrategyResolver Strategies = new([
        new PercentDiscountStrategy(), new PercentMarkupStrategy(),
        new FixedAdjustmentStrategy(), new FixedPriceStrategy(),
    ]);

    private static PriceList List(PricingRuleType? type = null, decimal? value = null) =>
        PriceList.Create(Tenant, Company, "L", "Lista", "USD", false, Actor, ruleType: type, ruleValue: value);

    private static PricingRule Rule(PriceList list, PricingRuleType type, decimal value) =>
        PricingRule.Create(Tenant, Company, list.Id, Guid.NewGuid(), type, value, Actor);

    private static PresentationPriceDecision Resolve(decimal basePrice, decimal factor, PriceList? list,
        PricingRule? rule = null, decimal? general = null, decimal? specific = null, int decimals = 2) =>
        PricingCalculation.ResolvePresentation(basePrice, factor, general, specific, rule, list, Strategies, decimals);

    [Theory]
    // Base 2, factor 12; precio general de la caja 20 (no 24): cada fila es sin y con precio general.
    [InlineData(PricingRuleType.PercentDiscount, 10, 21.60, 18.00)]
    [InlineData(PricingRuleType.PercentMarkup, 10, 26.40, 22.00)]
    [InlineData(PricingRuleType.FixedPrice, 1.75, 21.00, 21.00)]
    [InlineData(PricingRuleType.FixedAdjustment, 0.25, 27.00, 23.00)]
    [InlineData(PricingRuleType.FixedAdjustment, -0.25, 21.00, 17.00)]
    public void Cada_estrategia_se_aplica_una_vez_como_regla_general_o_de_item(
        PricingRuleType type, decimal value, decimal proportional, decimal overGeneral)
    {
        var generalList = List(type, value);
        // La regla del ítem reemplaza a la general de la lista; no se acumulan.
        var otherList = List(PricingRuleType.PercentDiscount, 50m);
        foreach (var (list, rule, origin) in new[]
        {
            (generalList, (PricingRule?)null, PresentationPriceOrigin.ListGeneralRule),
            (otherList, Rule(otherList, type, value), PresentationPriceOrigin.ItemRule),
        })
        {
            var without = Resolve(2m, 12m, list, rule);
            without.NetPrice.Should().Be(proportional);
            without.Origin.Should().Be(origin);
            without.GeneralPresentationPrice.Should().BeNull();

            var with = Resolve(2m, 12m, list, rule, general: 20m);
            with.NetPrice.Should().Be(overGeneral);
            with.Origin.Should().Be(origin);
            with.RuleApplied.Should().Be(without.RuleApplied).And.StartWith($"{type}:");
            // El precio fijo por unidad base no usa el precio general.
            with.GeneralPresentationPrice.Should().Be(type == PricingRuleType.FixedPrice ? null : 20m);
        }
    }

    [Fact]
    public void Precedencia_completa()
    {
        var plain = List();
        var ruled = List(PricingRuleType.PercentDiscount, 10m);
        var rule = Rule(ruled, PricingRuleType.PercentDiscount, 20m);

        Resolve(2m, 12m, plain).Should().Be(new PresentationPriceDecision(24m, PresentationPriceOrigin.ProportionalBasePrice));
        Resolve(2m, 12m, null).Should().Be(new PresentationPriceDecision(24m, PresentationPriceOrigin.ProportionalBasePrice));
        Resolve(2m, 12m, plain, general: 20m).Should().Be(
            new PresentationPriceDecision(20m, PresentationPriceOrigin.GeneralPresentationPrice, null, 20m));
        Resolve(2m, 12m, null, general: 20m).Origin.Should().Be(PresentationPriceOrigin.GeneralPresentationPrice);
        Resolve(2m, 12m, ruled, general: 20m).NetPrice.Should().Be(18m);
        Resolve(2m, 12m, ruled, rule, general: 20m).NetPrice.Should().Be(16m);
        // El precio específico de lista no recibe ninguna regla ni conversión.
        Resolve(2m, 12m, ruled, rule, general: 20m, specific: 19m).Should().Be(
            new PresentationPriceDecision(19m, PresentationPriceOrigin.ListPresentationPrice));
    }

    [Fact]
    public void Sin_precio_especifico_conserva_el_resultado_y_la_secuencia_de_redondeo_vigentes()
    {
        foreach (var decimals in new[] { 2, 3, 4, 6 })
        foreach (var basePrice in new[] { 0m, 0.005m, 1.115m, 3.333333m, 24.3m })
        foreach (var factor in new[] { 1m, 6m, 12m, 0.333333m, 2.5m })
        foreach (var list in new[]
        {
            List(), List(PricingRuleType.PercentDiscount, 7.5m), List(PricingRuleType.PercentMarkup, 33.33m),
            List(PricingRuleType.FixedPrice, 1.125m), List(PricingRuleType.FixedAdjustment, -0.0051m),
        })
        {
            var unit = PricingCalculation.Resolve(basePrice, null, list, Strategies, decimals).UnitPrice;
            Resolve(basePrice, factor, list, decimals: decimals).NetPrice.Should().Be(
                SalesLineCommercialRules.PresentationUnitPrice(unit, factor, decimals));
        }
        // El precio por unidad base se redondea antes del factor: 1.115 → 1.12 × 12, no 13.38.
        Resolve(1.115m, 12m, null).NetPrice.Should().Be(13.44m);
    }

    [Fact]
    public void Cero_es_un_precio_valido_y_el_resultado_nunca_es_negativo()
    {
        var list = List(PricingRuleType.PercentMarkup, 50m);
        Resolve(2m, 12m, list, general: 5m, specific: 0m).Should().Be(
            new PresentationPriceDecision(0m, PresentationPriceOrigin.ListPresentationPrice));
        Resolve(2m, 12m, null, general: 0m).Should().Be(
            new PresentationPriceDecision(0m, PresentationPriceOrigin.GeneralPresentationPrice, null, 0m));
        Resolve(2m, 12m, List(PricingRuleType.FixedAdjustment, -3m), general: 20m).NetPrice.Should().Be(0m);
        Resolve(2m, 12m, List(PricingRuleType.FixedAdjustment, -3m)).NetPrice.Should().Be(0m);
    }

    [Theory]
    [InlineData(2, 9.03)] // 10.03 × 0.9 = 9.027
    [InlineData(3, 9.027)]
    public void El_precio_general_se_redondea_una_sola_vez_a_la_escala_de_la_empresa(int decimals, decimal expected) =>
        Resolve(2m, 12m, List(PricingRuleType.PercentDiscount, 10m), general: 10.03m, decimals: decimals)
            .NetPrice.Should().Be(expected);

    [Fact]
    public void Un_ajuste_por_unidad_base_no_se_redondea_antes_del_factor() =>
        Resolve(2m, 12m, List(PricingRuleType.FixedAdjustment, 0.004m), general: 20m).NetPrice.Should().Be(20.05m);
}
