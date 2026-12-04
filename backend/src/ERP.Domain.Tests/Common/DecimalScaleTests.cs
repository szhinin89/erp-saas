using ERP.Domain.Common;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>Predicado único de escala decimal consumido por SalesLineCommercialRules, SalesInvoicePayment y SriTaxCalculator.</summary>
public sealed class DecimalScaleTests
{
    [Theory]
    [InlineData(1.234, 3, true)]
    [InlineData(1.2345, 3, false)]
    [InlineData(1.2300, 2, true)] // ceros no significativos
    [InlineData(-0.125, 3, true)]
    [InlineData(-0.125, 2, false)]
    [InlineData(5, 0, true)]
    [InlineData(5.5, 0, false)]
    [InlineData(0.000001, 6, true)]
    [InlineData(0.0000001, 6, false)]
    public void Fits_indica_si_el_valor_cabe_en_la_escala(decimal value, int decimals, bool expected) =>
        DecimalScale.Fits(value, decimals).Should().Be(expected);

    [Theory]
    [InlineData("15.00", 0)] // ceros no significativos
    [InlineData("2.4348", 4)]
    [InlineData("-0.125", 3)]
    [InlineData("0.00000000000000000001", 20)]
    [InlineData("0", 0)]
    public void Decimals_cuenta_solo_decimales_significativos(string value, int expected) =>
        DecimalScale.Decimals(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);
}
