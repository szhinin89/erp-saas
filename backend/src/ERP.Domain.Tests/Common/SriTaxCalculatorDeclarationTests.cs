using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 — líneas exactas reconstruidas de sus importes persistidos
/// (<see cref="SriTaxCalculator.PersistedLine"/>) y su proyección declarada
/// (<see cref="SriTaxCalculator.DeclareDocument"/>): la base por impuesto es la misma regla que en el
/// cálculo, y persistir y releer un documento reproduce exactamente su cálculo.
/// </summary>
public sealed class SriTaxCalculatorDeclarationTests
{
    private static readonly FiscalOperationalScale Scale = new(6, 6, 6);

    private static FiscalPersistedTax Vat(decimal amount, decimal rate = 15m, string code = "4") =>
        new("2", code, SriTaxCalculationType.Percentage, rate, amount);

    /// <summary>Lo que se persiste de una línea exacta y su reconstrucción.</summary>
    private static FiscalExactLine Reload(FiscalExactLine line, decimal baseUnits) =>
        SriTaxCalculator.PersistedLine(
            line.LineNumber,
            line.DiscountAmount,
            line.TaxableBase,
            baseUnits,
            line.Taxes.Select(t => new FiscalPersistedTax(t.TaxCode, t.RateCode, t.CalculationType, t.Rate, t.Amount)).ToList()
        );

    [Fact]
    public void PersistedLine_IVA_con_ICE_tiene_base_mas_ICE_exacto_RC_14()
    {
        var line = SriTaxCalculator.PersistedLine(
            1,
            0m,
            10.0049m,
            1m,
            [Vat(2.626286250m), new("3", "3031", SriTaxCalculationType.Percentage, 75m, 7.503675m)]
        );

        line.TaxableBase.Should().Be(10.0049m);
        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(17.508575m);
        line.Taxes.Single(t => t.TaxCode == "3").TaxableBase.Should().Be(10.0049m);
    }

    [Fact]
    public void PersistedLine_IRBPNR_especifico_tiene_las_unidades_base_RC_13()
    {
        var line = SriTaxCalculator.PersistedLine(
            1,
            0m,
            12m,
            12m,
            [Vat(1.80m), new("5", "5001", SriTaxCalculationType.Specific, 0.02m, 0.24m)]
        );

        var irbpnr = line.Taxes.Single(t => t.TaxCode == "5");
        (irbpnr.TaxableBase, irbpnr.SpecificUnits, irbpnr.Rate, irbpnr.Amount).Should().Be((12m, 12m, 0.02m, 0.24m));
        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(12m, "el IRBPNR no integra la base del IVA");
    }

    [Fact]
    public void Persistir_y_releer_reproduce_exactamente_el_calculo_exacto_y_declarado()
    {
        FiscalLineInput[] inputs =
        [
            new(1, 1m, 1m, 2.4348m, 0m, new FiscalVatInput("4", 15m)),
            new(2, 1m, 1m, 2.4348m, 0m, new FiscalVatInput("4", 15m)),
            new(3, 1.5m, 1.5m, 0.123457m, 12.5m, new FiscalVatInput("4", 15m),
                new FiscalSpecialTaxInput("3054", SriTaxCalculationType.Percentage, 10m, null),
                new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m)),
            new(4, 2m, 2m, 0.105m, 3.33m, new FiscalVatInput("5", 5m)),
        ];
        var calculated = SriTaxCalculator.CalculateDocument(inputs, Scale);

        var reloaded = SriTaxCalculator.DeclareDocument(
            calculated.Exact.Lines.Select(l => Reload(l, inputs.Single(i => i.LineNumber == l.LineNumber).QuantityInBaseUom)).ToList()
        );

        reloaded.Exact.Should().BeEquivalentTo(calculated.Exact);
        reloaded.Lines.Should().BeEquivalentTo(calculated.Lines);
        reloaded.TaxGroups.Should().BeEquivalentTo(calculated.TaxGroups);
        (reloaded.GrossAmount, reloaded.TotalDiscount, reloaded.Subtotal, reloaded.TotalTax, reloaded.Total)
            .Should().Be((calculated.GrossAmount, calculated.TotalDiscount, calculated.Subtotal, calculated.TotalTax, calculated.Total));
    }

    [Fact]
    public void Lineas_historicas_con_importes_en_centavos_se_declaran_tal_cual()
    {
        // Documento persistido antes de ADR-053 (importes ya declarados): su proyección no los altera.
        var lines = new[]
        {
            SriTaxCalculator.PersistedLine(1, 0m, 2.43m, 1m, [Vat(0.37m)]),
            SriTaxCalculator.PersistedLine(2, 0.12m, 1.13m, 1m, [Vat(0.17m)]),
            SriTaxCalculator.PersistedLine(3, 0m, 10m, 1m, [Vat(0.50m, 5m, "5")]),
        };

        var declared = SriTaxCalculator.DeclareDocument(lines);

        declared.Lines.Select(l => (l.DiscountAmount, l.TaxableBase, l.TotalTax))
            .Should().Equal((0m, 2.43m, 0.37m), (0.12m, 1.13m, 0.17m), (0m, 10m, 0.50m));
        declared.TaxGroups.Select(g => (g.RateCode, g.TaxableBase, g.Amount))
            .Should().Equal(("4", 3.56m, 0.54m), ("5", 10m, 0.50m));
        declared.Total.Should().Be(declared.Exact.Total);
    }

    [Fact]
    public void PersistedLine_exige_exactamente_un_IVA()
    {
        var act = () => SriTaxCalculator.DeclareDocument([SriTaxCalculator.PersistedLine(1, 0m, 1m, 1m, [])]);

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada*");
    }

    [Fact]
    public void Importe_persistido_fuera_de_la_capacidad_exacta_se_rechaza()
    {
        var tooPrecise = SriTaxCalculator.PersistedLine(1, 0m, 1.000000000000000000001m, 1m, [Vat(0.15m)]);
        var tooLarge = SriTaxCalculator.PersistedLine(1, 0m, FiscalPrecision.ExactAmountLimit, 1m, [Vat(0.15m)]);

        ((Action)(() => SriTaxCalculator.DeclareDocument([tooPrecise]))).Should().Throw<DomainRuleViolationException>();
        ((Action)(() => SriTaxCalculator.DeclareDocument([tooLarge]))).Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Summarize_consolida_por_codigo_y_tarifa()
    {
        var declared = SriTaxCalculator.DeclareDocument(
            [
                SriTaxCalculator.PersistedLine(1, 0m, 0.10m, 1m, [Vat(0.02m)]),
                SriTaxCalculator.PersistedLine(2, 0m, 0.10m, 1m, [Vat(0.01m)]),
                SriTaxCalculator.PersistedLine(3, 0m, 10m, 1m, [Vat(0.50m, 5m, "5")]),
            ]
        );

        SriTaxCalculator
            .Summarize(declared.Lines)
            .Select(g => (g.RateCode, g.TaxableBase, g.Amount))
            .Should()
            .Equal(("4", 0.20m, 0.03m), ("5", 10m, 0.50m));
    }
}
