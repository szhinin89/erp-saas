using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 §15 — regla única de devolución: componente asignado = r2(saldo pendiente × cantidad
/// devuelta / cantidad pendiente); la cantidad pendiente completa asigna el saldo exacto.
/// </summary>
public sealed class SriTaxCalculatorAllocatePendingTests
{
    private static FiscalLineBalance Pending(decimal quantity, decimal discount, decimal taxableBase, params (string Code, string Rate, decimal Amount)[] taxes) =>
        new(quantity, discount, taxableBase, taxes.Select(t => new FiscalTaxBalance(t.Code, t.Rate, t.Amount)).ToList());

    [Fact]
    public void Cantidad_pendiente_completa_asigna_exactamente_el_saldo()
    {
        var pending = Pending(3m, 0.004567m, 1.01m, ("2", "4", 0.15m), ("3", "3031", 0.76m));

        SriTaxCalculator.AllocatePending(pending, 3m).Should().BeSameAs(pending);
    }

    [Fact]
    public void Parcial_redondea_cada_componente_AwayFromZero_por_separado()
    {
        var pending = Pending(2m, 0.01m, 0.67m, ("2", "4", 0.11m), ("5", "5001", 0.04m));

        var assigned = SriTaxCalculator.AllocatePending(pending, 1m);

        assigned.Quantity.Should().Be(1m);
        assigned.DiscountAmount.Should().Be(0.01m); // 0.005 → 0.01
        assigned.TaxableBase.Should().Be(0.34m); // 0.335 → 0.34
        assigned.AmountOf("2", "4").Should().Be(0.06m); // 0.055 → 0.06
        assigned.AmountOf("5", "5001").Should().Be(0.02m);
    }

    [Fact]
    public void Lo_asignado_mas_el_resto_reproduce_el_saldo()
    {
        var pending = Pending(7m, 1.23m, 45.67m, ("2", "4", 6.85m));

        var first = SriTaxCalculator.AllocatePending(pending, 3m);
        var rest = SriTaxCalculator.AllocatePending(pending.Minus(first), 4m);

        first.Plus(rest).HasSameAmounts(pending).Should().BeTrue();
    }

    [Fact]
    public void Cantidad_superior_a_la_pendiente_se_rechaza()
    {
        var act = () => SriTaxCalculator.AllocatePending(Pending(1m, 0m, 1m), 1.000001m);

        act.Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Saldo_historico_fuera_de_la_reticula_fiscal_que_se_superaria_se_rechaza()
    {
        // Descuento histórico de 6 decimales: r2(0.006 × 0.95) = 0.01 > 0.006 → excede el saldo.
        var pending = Pending(1m, 0.006m, 1m);

        var act = () => SriTaxCalculator.AllocatePending(pending, 0.95m);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*excede el saldo pendiente*");
        SriTaxCalculator.AllocatePending(pending, 1m).DiscountAmount.Should().Be(0.006m);
    }

    [Fact]
    public void Minus_rechaza_impuesto_inexistente_en_el_original()
    {
        var act = () => Pending(1m, 0m, 1m, ("2", "4", 0.15m)).Minus(Pending(0m, 0m, 0m, ("3", "3031", 0.01m)));

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada*");
    }
}
