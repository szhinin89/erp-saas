using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 etapa 5 — importes declarados desde valores persistidos (<see cref="SriTaxCalculator.DeclareLine"/>)
/// y resumen tributario único (<see cref="SriTaxCalculator.Summarize"/>). La base declarada por impuesto
/// es la misma regla en el motor del documento y en la declaración.
/// </summary>
public sealed class SriTaxCalculatorDeclarationTests
{
    private static FiscalPersistedTax Vat(decimal amount, decimal rate = 15m, string code = "4") =>
        new("2", code, SriTaxCalculationType.Percentage, rate, amount);

    [Fact]
    public void DeclareLine_IVA_con_ICE_declara_base_mas_ICE_RC_14()
    {
        var line = SriTaxCalculator.DeclareLine(
            1,
            0m,
            10m,
            1m,
            [Vat(2.63m), new("3", "3031", SriTaxCalculationType.Percentage, 75m, 7.50m)]
        );

        line.TaxableBase.Should().Be(10m);
        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(17.50m);
        line.Taxes.Single(t => t.TaxCode == "3").TaxableBase.Should().Be(10m);
    }

    [Fact]
    public void DeclareLine_IRBPNR_especifico_declara_las_unidades_base_RC_13()
    {
        var line = SriTaxCalculator.DeclareLine(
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
    public void DeclareLine_declara_descuento_y_precio_total_persistidos_sin_recalcular()
    {
        var line = SriTaxCalculator.DeclareLine(3, 3m, 27m, 3m, [Vat(4.05m)]);

        (line.LineNumber, line.DiscountAmount, line.TaxableBase, line.GrossAmount).Should().Be((3, 3m, 27m, 30m));
        line.Taxes.Single().Amount.Should().Be(4.05m);
    }

    [Theory]
    [InlineData("0.004567", "27", "4.05")]
    [InlineData("0", "27.001", "4.05")]
    [InlineData("0", "27", "4.051")]
    public void DeclareLine_rechaza_importes_no_declarables_sin_redondear(string discount, string taxableBase, string vat)
    {
        var act = () =>
            SriTaxCalculator.DeclareLine(
                1,
                decimal.Parse(discount, System.Globalization.CultureInfo.InvariantCulture),
                decimal.Parse(taxableBase, System.Globalization.CultureInfo.InvariantCulture),
                1m,
                [Vat(decimal.Parse(vat, System.Globalization.CultureInfo.InvariantCulture))]
            );

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no puede declararse*");
    }

    [Fact]
    public void DeclareLine_exige_exactamente_un_IVA()
    {
        var act = () => SriTaxCalculator.DeclareLine(1, 0m, 1m, 1m, []);

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada*");
    }

    [Fact]
    public void Summarize_consolida_por_codigo_y_tarifa()
    {
        var lines = new[]
        {
            SriTaxCalculator.DeclareLine(1, 0m, 0.10m, 1m, [Vat(0.02m)]),
            SriTaxCalculator.DeclareLine(2, 0m, 0.10m, 1m, [Vat(0.01m)]),
            SriTaxCalculator.DeclareLine(3, 0m, 10m, 1m, [Vat(0.50m, 5m, "5")]),
        };

        SriTaxCalculator
            .Summarize(lines)
            .Select(g => (g.RateCode, g.TaxableBase, g.Amount))
            .Should()
            .Equal(("4", 0.20m, 0.03m), ("5", 10m, 0.50m));
    }

    [Fact]
    public void Motor_del_documento_declara_la_misma_base_que_la_declaracion_persistida()
    {
        var document = SriTaxCalculator.CalculateDocument(
            [
                new FiscalLineInput(
                    1,
                    2m,
                    12m,
                    6m,
                    0m,
                    new FiscalVatInput("4", 15m),
                    Irbpnr: new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m)
                ),
            ],
            new FiscalOperationalScale(6, 6, 6)
        );
        var calculated = document.Lines.Single();

        var declared = SriTaxCalculator.DeclareLine(
            1,
            calculated.DiscountAmount,
            calculated.TaxableBase,
            12m,
            calculated.Taxes.Select(t => new FiscalPersistedTax(t.TaxCode, t.RateCode, t.CalculationType, t.Rate, t.Amount)).ToList()
        );

        declared.Taxes.Should().BeEquivalentTo(calculated.Taxes);
        calculated.Taxes.Single(t => t.TaxCode == "5").TaxableBase.Should().Be(12m);
        SriTaxCalculator.Summarize([declared]).Should().BeEquivalentTo(document.TaxGroups);
    }
}
