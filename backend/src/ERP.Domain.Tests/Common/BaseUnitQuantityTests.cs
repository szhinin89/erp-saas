using System.Globalization;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 §21 — única autoridad de conversión a unidades base: producto exacto de cantidad y factor,
/// nunca redondeado; lo que excede su capacidad se rechaza.
/// </summary>
public sealed class BaseUnitQuantityTests
{
    [Fact]
    public void La_escala_es_la_suma_de_los_maximos_de_cantidad_y_factor_de_la_politica()
    {
        BaseUnitQuantity.Decimals.Should()
            .Be(
                (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.QuantityDecimals).Max
                    + (int)PrecisionPolicyDefinitions
                        .Get(PrecisionPolicyDefinitions.ConversionFactorDecimals)
                        .Max
            );
        BaseUnitQuantity.ColumnType.Should().Be("numeric(28,16)");
        BaseUnitQuantity.Limit.Should().Be(1_000_000_000_000m);
    }

    [Theory]
    [InlineData("3", "12", "36")]
    [InlineData("1.5", "0.333333", "0.4999995")]
    [InlineData("0.25", "0.125", "0.03125")]
    public void El_resultado_es_el_producto_exacto(string quantity, string factor, string expected) =>
        BaseUnitQuantity
            .FromPresentation(decimal.Parse(quantity, CultureInfo.InvariantCulture), decimal.Parse(factor, CultureInfo.InvariantCulture))
            .Should()
            .Be(decimal.Parse(expected, CultureInfo.InvariantCulture));

    [Fact]
    public void Con_los_maximos_de_la_politica_conserva_los_16_decimales_y_12_digitos_enteros()
    {
        // Cantidad de 6 decimales × factor de 10 decimales: 28 dígitos significativos.
        var result = BaseUnitQuantity.FromPresentation(99_999_999.999999m, 9_999.9999999999m);

        result.Should().Be(999_999_999_999.9800000000000001m);
        DecimalScale.Decimals(result).Should().Be(16);
    }

    [Fact]
    public void Mas_de_16_decimales_se_rechaza_nunca_se_redondea()
    {
        var act = () => BaseUnitQuantity.FromPresentation(1.1234567m, 0.3333333333m);

        act.Should()
            .Throw<DomainRuleViolationException>()
            .WithMessage("*requiere 17 decimales; se admiten hasta 16*");
    }

    [Theory]
    [InlineData("1000000000000", "1")]
    [InlineData("500000000000", "2")]
    [InlineData("1", "1000000000000")]
    public void Un_valor_de_1e12_o_mas_se_rechaza(string quantity, string factor)
    {
        var act = () =>
            BaseUnitQuantity.FromPresentation(decimal.Parse(quantity, CultureInfo.InvariantCulture), decimal.Parse(factor, CultureInfo.InvariantCulture));

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*excede la capacidad*");
    }

    [Fact]
    public void Un_factor_no_positivo_se_rechaza()
    {
        var act = () => BaseUnitQuantity.FromPresentation(1m, 0m);

        act.Should().Throw<DomainRuleViolationException>();
    }

    [Theory]
    [InlineData("10", "3", 4, "3.3333")]
    [InlineData("36", "12", 4, "3")]
    [InlineData("-10", "3", 2, "-3.34")]
    [InlineData("0.4999995", "0.333333", 6, "1.5")]
    public void Presentaciones_completas_redondea_hacia_abajo_a_quantityDecimals(
        string baseQuantity,
        string factor,
        int decimals,
        string expected
    ) =>
        BaseUnitQuantity
            .CompletePresentations(decimal.Parse(baseQuantity, CultureInfo.InvariantCulture), decimal.Parse(factor, CultureInfo.InvariantCulture), decimals)
            .Should()
            .Be(decimal.Parse(expected, CultureInfo.InvariantCulture));

    [Fact]
    public void Ice_especifico_e_IVA_sobre_ICE_son_exactos_con_cantidad_base_de_16_decimales()
    {
        // Máximos de la política (cantidad 6, factor 10) con los valores del catálogo oficial (ICE
        // específico de 2 decimales) e IVA entero: ICE exacto de 18 decimales e IVA de 20, dentro
        // de FiscalPrecision.ExactAmount.
        var quantityInBaseUom = BaseUnitQuantity.FromPresentation(1.123456m, 0.3333333333m);
        quantityInBaseUom.Should().Be(0.3744853332958848m);

        var line = SriTaxCalculator.CalculateLine(
            new FiscalLineInput(
                1,
                1.123456m,
                quantityInBaseUom,
                1m,
                0m,
                new FiscalVatInput("4", 15m),
                new FiscalSpecialTaxInput("3999", SriTaxCalculationType.Specific, null, 0.16m)
            ),
            new FiscalOperationalScale(6, 2, 2)
        );

        var ice = line.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Ice);
        var vat = line.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Vat);
        ice.Amount.Should().Be(0.16m * 0.3744853332958848m);
        ice.Amount.Should().Be(0.059917653327341568m);
        vat.Amount.Should().Be((1.123456m + 0.059917653327341568m) * 15m / 100m);
        vat.Amount.Should().Be(0.1775060479991012352m);
    }
}
