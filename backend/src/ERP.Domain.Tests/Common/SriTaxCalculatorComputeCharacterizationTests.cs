using ERP.Domain.Common;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 etapa 1 (ADR-053 §9): caracterización del contrato vigente de
/// <see cref="SriTaxCalculator.Compute"/> que consume Compras (PurchaseInvoiceDetail.RecalcTaxes y
/// PurchaseCreditNote) para registrar los valores fiscales del proveedor. Se escribió y ejecutó contra la
/// implementación previa a la extensión del motor: fija exactamente su comportamiento (base recibida sin
/// redondear, ICE redondeado que entra en la base del IVA, total redondeado, tasas no positivas = sin
/// impuesto, simetría AwayFromZero) para que la extensión con CalculateDocument no lo altere.
/// Complementa <see cref="SriTaxCalculatorTests"/> sin duplicar sus casos.
/// </summary>
public sealed class SriTaxCalculatorComputeCharacterizationTests
{
    [Theory]
    // base sin redondear: 2.434783 * 15% = 0.36521745 -> 0.37 ; total 2.804783 -> 2.80
    [InlineData(2.434783, 15, 0, 0, 0.37, 2.80)]
    // ICE en punto medio 0.005 -> 0.01 ; base IVA 0.06 * 15% = 0.009 -> 0.01 ; total 0.07
    [InlineData(0.05, 15, 10, 0.01, 0.01, 0.07)]
    // ICE redondeado (0.4995 -> 0.50) alimenta la base del IVA: 3.83 * 15% = 0.5745 -> 0.57
    [InlineData(3.33, 15, 15, 0.50, 0.57, 4.40)]
    // total redondea la base recibida: 10.005 sin impuestos -> 10.01
    [InlineData(10.005, 0, 0, 0, 0, 10.01)]
    // magnitud alta: 123456.789 * 15% = 18518.51835 -> 18518.52 ; total 141975.309 -> 141975.31
    [InlineData(123456.789, 15, 0, 0, 18518.52, 141975.31)]
    // IVA 5%: 0.10 * 5% = 0.005 -> 0.01
    [InlineData(0.10, 5, 0, 0, 0.01, 0.11)]
    public void Conserva_el_contrato_vigente(
        decimal taxableBase,
        decimal vatRate,
        decimal iceRate,
        decimal expectedIce,
        decimal expectedVat,
        decimal expectedTotal
    )
    {
        var (ice, vat, total) = SriTaxCalculator.Compute(taxableBase, vatRate, iceRate);

        ice.Should().Be(expectedIce);
        vat.Should().Be(expectedVat);
        total.Should().Be(expectedTotal);
    }

    [Fact]
    public void Tasas_negativas_se_tratan_como_sin_impuesto()
    {
        var (ice, vat, total) = SriTaxCalculator.Compute(100m, -15m, -10m);

        ice.Should().Be(0m);
        vat.Should().Be(0m);
        total.Should().Be(100m);
    }

    [Fact]
    public void El_redondeo_es_simetrico_AwayFromZero_en_bases_negativas()
    {
        // ICE -0.005 -> -0.01 ; base IVA -0.06 * 15% = -0.009 -> -0.01 ; total -0.07
        var (ice, vat, total) = SriTaxCalculator.Compute(-0.05m, 15m, 10m);

        ice.Should().Be(-0.01m);
        vat.Should().Be(-0.01m);
        total.Should().Be(-0.07m);
    }
}
