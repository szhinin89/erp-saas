using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 etapa 7 — precio sin impuestos derivado de un precio final objetivo: inverso exacto,
/// un solo redondeo a la escala de precio, resultado oficial del motor y aviso explícito cuando el
/// objetivo no es representable con la precisión configurada (nunca se ajusta el precio).
/// </summary>
public sealed class SriTaxCalculatorUnitPriceQuoteTests
{
    private static FiscalLineInput Unit(
        decimal vatRate = 15m,
        FiscalSpecialTaxInput? ice = null,
        FiscalSpecialTaxInput? irbpnr = null
    ) => new(1, 1m, 1m, 0m, 0m, new FiscalVatInput("4", vatRate), ice, irbpnr);

    private static FiscalOperationalScale Scale(int priceDecimals) => new(4, priceDecimals, 2);

    [Fact]
    public void Precio_final_2_80_con_IVA_15_se_alcanza_con_precio_2_4348_a_4_decimales()
    {
        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(2.80m, Unit(), Scale(4));

        quote.UnitPrice.Should().Be(2.4348m);
        quote.Result.Subtotal.Should().Be(2.43m);
        quote.Result.TotalTax.Should().Be(0.37m);
        quote.Result.Total.Should().Be(2.80m);
        quote.Representable.Should().BeTrue();
    }

    [Fact]
    public void Precio_final_2_80_no_es_representable_con_precio_a_2_decimales_y_se_informa()
    {
        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(2.80m, Unit(), Scale(2));

        quote.UnitPrice.Should().Be(2.43m, "un solo redondeo del inverso exacto, sin ajustar el precio");
        quote.Result.Total.Should().Be(2.79m);
        quote.Representable.Should().BeFalse();
    }

    [Fact]
    public void Con_ICE_porcentual_e_IRBPNR_el_resultado_es_el_del_motor_del_documento()
    {
        var line = Unit(
            ice: new FiscalSpecialTaxInput("3031", SriTaxCalculationType.Percentage, 75m, null),
            irbpnr: new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m)
        );

        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(20.15m, line, Scale(4));

        // Inverso exacto: (20.15 − 0.02) / (1.75 × 1.15) = 10.0024844… → 10.0025; resultado oficial:
        // base 10.00 + ICE 7.50 + IVA 2.63 + IRBPNR 0.02 = 20.15.
        quote.UnitPrice.Should().Be(10.0025m);
        quote.Result.Total.Should().Be(20.15m);
        quote.Representable.Should().BeTrue();
        quote.Result.Should().BeEquivalentTo(
            SriTaxCalculator.CalculateDocument([line with { UnitPrice = 10.0025m }], Scale(4))
        );
    }

    public static TheoryData<string, FiscalLineInput, int, decimal, decimal> NeighborCases => new()
    {
        // IVA 15 %, precio a 3 decimales: inverso 0.235 → 0.24 + 0.04 = 0.28; 0.234 → 0.23 + 0.04 = 0.27.
        { "IVA", Unit(), 3, 0.27m, 0.234m },
        // ICE 10 % porcentual: inverso 0.06 → 0.08; 0.05 → 0.05 + ICE 0.01 + IVA 0.01 = 0.07.
        { "ICE porcentual", Unit(ice: new FiscalSpecialTaxInput("3031", SriTaxCalculationType.Percentage, 10m, null)), 2, 0.07m, 0.05m },
        // ICE específico 0.0333: inverso 0.04 no llega; 0.05 + ICE 0.03 + IVA 0.01 = 0.09.
        { "ICE específico", Unit(ice: new FiscalSpecialTaxInput("3053", SriTaxCalculationType.Specific, null, 0.0333m)), 2, 0.09m, 0.05m },
    };

    [Theory]
    [MemberData(nameof(NeighborCases))]
    public void Precio_representable_por_un_precio_vecino_al_inverso_redondeado_se_encuentra_con_el_motor(
        string _,
        FiscalLineInput line,
        int priceDecimals,
        decimal target,
        decimal expectedPrice
    )
    {
        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(target, line, Scale(priceDecimals));

        quote.UnitPrice.Should().Be(expectedPrice);
        quote.Representable.Should().BeTrue();
        quote.Result.Total.Should().Be(target);
        quote.Result.Should().BeEquivalentTo(
            SriTaxCalculator.CalculateDocument([line with { UnitPrice = expectedPrice }], Scale(priceDecimals))
        );
    }

    public static TheoryData<string, FiscalLineInput, decimal> UnreachableCases => new()
    {
        // Ningún precio a 2 decimales da 0.06 con IRBPNR 0.02 (0.03 → 0.05; 0.04 → 0.07).
        { "IRBPNR", Unit(irbpnr: new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m)), 0.06m },
        // Con ICE 75 % el total salta de a 2–3 centavos: 0.07 no es alcanzable.
        { "ICE 75 %", Unit(ice: new FiscalSpecialTaxInput("3031", SriTaxCalculationType.Percentage, 75m, null)), 0.07m },
    };

    [Theory]
    [MemberData(nameof(UnreachableCases))]
    public void Precio_final_no_alcanzable_por_ningun_precio_de_la_escala_se_informa(
        string _,
        FiscalLineInput line,
        decimal target
    )
    {
        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(target, line, Scale(2));

        quote.Representable.Should().BeFalse();
        quote.Result.Total.Should().NotBe(target);
        var step = 0.01m;
        Enumerable.Range(-20, 41)
            .Select(n => quote.UnitPrice + n * step)
            .Where(price => price >= 0m)
            .Select(price => SriTaxCalculator.CalculateDocument([line with { UnitPrice = price }], Scale(2)).Total)
            .Should()
            .NotContain(target, "ningún precio cercano de la escala produce el objetivo");
    }

    [Fact]
    public void Tarifa_cero_el_precio_final_es_el_precio_sin_impuestos()
    {
        var quote = SriTaxCalculator.QuoteUnitPriceForTotal(3.33m, Unit(vatRate: 0m), Scale(2));

        (quote.UnitPrice, quote.Result.Total, quote.Representable).Should().Be((3.33m, 3.33m, true));
    }

    [Fact]
    public void Precio_final_menor_que_los_impuestos_fijos_se_rechaza()
    {
        var line = Unit(irbpnr: new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m));

        var act = () => SriTaxCalculator.QuoteUnitPriceForTotal(0.01m, line, Scale(2));

        act.Should().Throw<DomainRuleViolationException>();
    }
}
