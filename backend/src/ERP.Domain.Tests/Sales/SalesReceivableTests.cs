using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Entities;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>Fase 5.6.3 — SalesReceivable.RegisterCollection/ReverseCollection (Fase 5.5.5.2).</summary>
public sealed class SalesReceivableTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid InvoiceId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static SalesReceivable Create(decimal originalAmount = 100m) =>
        SalesReceivable.Create(TenantId, CompanyId, InvoiceId, CustomerId, originalAmount, UserId);

    [Fact]
    public void Cancel_deja_saldo_cero_conserva_importes_y_elimina_cuotas()
    {
        var receivable = Create(100m);
        receivable.GenerateInstallments(new DateOnly(2026, 8, 1), 30, 2);

        receivable.Cancel(UserId);

        receivable.Status.Should().Be("cancelled");
        receivable.OriginalAmount.Should().Be(100m);
        receivable.PaidAmount.Should().Be(0m);
        receivable.Installments.Should().BeEmpty();
        receivable.BalanceDue.Should().Be(0m);
    }

    [Fact]
    public void Cancel_con_cobros_rechaza_sin_mutar()
    {
        var receivable = Create(100m);
        receivable.GenerateInstallments(new DateOnly(2026, 8, 1), 30, 2);
        receivable.RegisterCollection(40m, UserId);

        var act = () => receivable.Cancel(UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*pagos registrados*");
        receivable.Status.Should().Be("pending");
        receivable.OriginalAmount.Should().Be(100m);
        receivable.PaidAmount.Should().Be(40m);
        receivable.BalanceDue.Should().Be(60m);
        receivable.Installments.Should().HaveCount(2);
    }

    [Fact]
    public void RegisterCollection_parcial_incrementa_PaidAmount_sin_saldar()
    {
        var receivable = Create(100m);

        receivable.RegisterCollection(40m, UserId);

        receivable.PaidAmount.Should().Be(40m);
        receivable.BalanceDue.Should().Be(60m);
    }

    [Fact]
    public void RegisterCollection_total_salda_el_saldo()
    {
        var receivable = Create(100m);

        receivable.RegisterCollection(100m, UserId);

        receivable.PaidAmount.Should().Be(100m);
        receivable.BalanceDue.Should().Be(0m);
    }

    [Fact]
    public void RegisterCollection_mayor_al_saldo_lanza_y_no_muta()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(60m, UserId);

        var act = () => receivable.RegisterCollection(60m, UserId);

        act.Should()
            .Throw<DomainRuleViolationException>()
            .WithMessage("*excede el saldo pendiente*");
        receivable.PaidAmount.Should().Be(60m);
    }

    [Fact]
    public void RegisterCollection_rechaza_monto_cero_o_negativo()
    {
        var receivable = Create();

        var actZero = () => receivable.RegisterCollection(0m, UserId);
        var actNegative = () => receivable.RegisterCollection(-1m, UserId);

        actZero.Should().Throw<ArgumentException>();
        actNegative.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RegisterCollection_sobre_documento_cancelado_lanza()
    {
        var receivable = Create(100m);
        receivable.Cancel(UserId);

        var act = () => receivable.RegisterCollection(10m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*cancelada*");
    }

    [Fact]
    public void ReverseCollection_correcto_decrementa_PaidAmount()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(60m, UserId);

        receivable.ReverseCollection(60m, UserId);

        receivable.PaidAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(100m);
    }

    [Fact]
    public void ReverseCollection_mayor_al_cobrado_lanza()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(30m, UserId);

        var act = () => receivable.ReverseCollection(31m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*excede el monto cobrado*");
        receivable.PaidAmount.Should().Be(30m);
    }

    [Fact]
    public void ReverseCollection_rechaza_monto_cero_o_negativo()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(50m, UserId);

        var actZero = () => receivable.ReverseCollection(0m, UserId);
        var actNegative = () => receivable.ReverseCollection(-1m, UserId);

        actZero.Should().Throw<ArgumentException>();
        actNegative.Should().Throw<ArgumentException>();
    }

    // ── Cobro por cuota (CXC-E2E-01) ──────────────────────────────────

    private static SalesReceivable CreateWithInstallments(decimal amount, int count)
    {
        var receivable = Create(amount);
        receivable.GenerateInstallments(new DateOnly(2026, 1, 1), 30 * count, count);
        return receivable;
    }

    [Fact]
    public void RegisterCollection_sin_cuota_reparte_por_fifo_y_actualiza_estado_de_cuota()
    {
        var receivable = CreateWithInstallments(100m, 2); // 50 + 50

        receivable.RegisterCollection(70m, UserId);

        var first = receivable.Installments.Single(i => i.InstallmentNumber == 1);
        var second = receivable.Installments.Single(i => i.InstallmentNumber == 2);
        first.PaidAmount.Should().Be(50m);
        first.Status.Should().Be("paid");
        second.PaidAmount.Should().Be(20m);
        second.Status.Should().Be("partial");
        receivable.Installments.Sum(i => i.OutstandingAmount).Should().Be(receivable.BalanceDue);
    }

    [Fact]
    public void RegisterCollection_parcial_y_saldo_en_cuota_unica_la_deja_pagada()
    {
        var receivable = CreateWithInstallments(100m, 1);
        var installment = receivable.Installments.Single();

        receivable.RegisterCollection(40m, UserId, installment.Id);
        installment.PaidAmount.Should().Be(40m);
        installment.Status.Should().Be("partial");

        receivable.RegisterCollection(60m, UserId, installment.Id);
        installment.PaidAmount.Should().Be(100m);
        installment.Status.Should().Be("paid");
        receivable.BalanceDue.Should().Be(0m);
    }

    [Fact]
    public void RegisterCollection_a_cuota_elegida_no_reasigna_a_otra()
    {
        var receivable = CreateWithInstallments(100m, 2);
        var second = receivable.Installments.Single(i => i.InstallmentNumber == 2);

        receivable.RegisterCollection(30m, UserId, second.Id);

        second.PaidAmount.Should().Be(30m);
        receivable.Installments.Single(i => i.InstallmentNumber == 1).PaidAmount.Should().Be(0m);
    }

    [Fact]
    public void RegisterCollection_a_cuota_mayor_a_su_saldo_lanza_y_no_muta()
    {
        var receivable = CreateWithInstallments(100m, 2);
        var first = receivable.Installments.Single(i => i.InstallmentNumber == 1);

        var act = () => receivable.RegisterCollection(60m, UserId, first.Id);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*saldo pendiente de la cuota*");
        receivable.PaidAmount.Should().Be(0m);
        first.PaidAmount.Should().Be(0m);
    }

    [Fact]
    public void ReverseCollection_libera_la_cuota_del_cobro()
    {
        var receivable = CreateWithInstallments(100m, 2);
        receivable.RegisterCollection(70m, UserId);

        receivable.ReverseCollection(70m, UserId);

        receivable.Installments.Should().AllSatisfy(i =>
        {
            i.PaidAmount.Should().Be(0m);
            i.Status.Should().Be("pending");
        });
        receivable.BalanceDue.Should().Be(100m);
    }

    [Fact]
    public void ReverseCollection_tras_reconstruir_cuotas_no_deja_pagado_negativo()
    {
        var receivable = CreateWithInstallments(100m, 1);
        receivable.RegisterCollection(40m, UserId);
        receivable.ApplyReturnCredit(20m, UserId);
        receivable.RebuildInstallments(); // cuota nueva por el saldo 40, sin cobrado

        receivable.ReverseCollection(40m, UserId);

        receivable.PaidAmount.Should().Be(0m);
        receivable.Installments.Should().AllSatisfy(i => i.PaidAmount.Should().Be(0m));
    }

    // ── ApplyReturnCredit (P0-01) ─────────────────────────────────────

    [Fact]
    public void ApplyReturnCredit_sin_pagos_previos_reduce_OriginalAmount()
    {
        var receivable = Create(100m);

        receivable.ApplyReturnCredit(30m, UserId);

        receivable.OriginalAmount.Should().Be(70m);
        receivable.PaidAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(70m);
        receivable.Status.Should().Be("pending");
    }

    [Fact]
    public void ApplyReturnCredit_con_pago_parcial_reduce_OriginalAmount_sin_tocar_PaidAmount()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(40m, UserId);

        receivable.ApplyReturnCredit(25m, UserId);

        receivable.OriginalAmount.Should().Be(75m);
        receivable.PaidAmount.Should().Be(40m);
        receivable.BalanceDue.Should().Be(35m);
    }

    [Fact]
    public void ApplyReturnCredit_exactamente_igual_al_BalanceDue_lo_deja_en_cero()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(40m, UserId);

        receivable.ApplyReturnCredit(60m, UserId);

        receivable.OriginalAmount.Should().Be(40m);
        receivable.PaidAmount.Should().Be(40m);
        receivable.BalanceDue.Should().Be(0m);
    }

    [Fact]
    public void ApplyReturnCredit_mayor_al_saldo_lanza_y_no_muta()
    {
        var receivable = Create(100m);
        receivable.RegisterCollection(40m, UserId);

        var act = () => receivable.ApplyReturnCredit(61m, UserId);

        act.Should()
            .Throw<DomainRuleViolationException>()
            .WithMessage("*excede el saldo pendiente*");
        receivable.OriginalAmount.Should().Be(100m);
        receivable.PaidAmount.Should().Be(40m);
    }

    [Fact]
    public void ApplyReturnCredit_rechaza_monto_cero_o_negativo()
    {
        var receivable = Create();

        var actZero = () => receivable.ApplyReturnCredit(0m, UserId);
        var actNegative = () => receivable.ApplyReturnCredit(-1m, UserId);

        actZero.Should().Throw<ArgumentException>();
        actNegative.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ApplyReturnCredit_sobre_documento_cancelado_lanza()
    {
        var receivable = Create(100m);
        receivable.Cancel(UserId);

        var act = () => receivable.ApplyReturnCredit(10m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*cancelada*");
    }

    // ── RebuildInstallments (P0-01) ────────────────────────────────────

    [Fact]
    public void RebuildInstallments_reprorratea_las_cuotas_existentes_al_nuevo_saldo()
    {
        var receivable = Create(90m);
        receivable.GenerateInstallments(
            new DateOnly(2026, 1, 1),
            creditTermDays: 90,
            installmentCount: 3
        );
        // 3 cuotas de 30m cada una

        receivable.ApplyReturnCredit(30m, UserId); // OriginalAmount = 60, BalanceDue = 60
        receivable.RebuildInstallments();

        receivable.Installments.Should().HaveCount(3);
        receivable.Installments.Sum(i => i.Amount).Should().Be(60m);
        receivable.Installments.Should().AllSatisfy(i => i.Amount.Should().Be(20m));
    }

    [Fact]
    public void RebuildInstallments_preserva_numero_de_cuota_y_fecha_de_vencimiento()
    {
        var receivable = Create(90m);
        receivable.GenerateInstallments(
            new DateOnly(2026, 1, 1),
            creditTermDays: 90,
            installmentCount: 3
        );
        var originalDueDates = receivable
            .Installments.Select(i => (i.InstallmentNumber, i.DueDate))
            .ToList();

        receivable.ApplyReturnCredit(30m, UserId);
        receivable.RebuildInstallments();

        var rebuiltDueDates = receivable
            .Installments.Select(i => (i.InstallmentNumber, i.DueDate))
            .ToList();
        rebuiltDueDates.Should().BeEquivalentTo(originalDueDates);
    }

    [Fact]
    public void RebuildInstallments_reproporciona_pesos_desiguales_sin_perdida_por_redondeo()
    {
        var receivable = Create(100m);
        // Simula un cronograma con pesos desiguales generando cuotas manualmente vía GenerateInstallments
        // y luego cobrando de forma parcial antes de reconstruir.
        receivable.GenerateInstallments(
            new DateOnly(2026, 1, 1),
            creditTermDays: 90,
            installmentCount: 3
        );
        // Cuotas: 33.33, 33.33, 33.34 (la última absorbe el residuo del redondeo)

        receivable.ApplyReturnCredit(10m, UserId); // OriginalAmount = 90, BalanceDue = 90
        receivable.RebuildInstallments();

        receivable.Installments.Sum(i => i.Amount).Should().Be(receivable.BalanceDue);
    }

    [Fact]
    public void RebuildInstallments_sin_saldo_pendiente_deja_las_cuotas_vacias()
    {
        var receivable = Create(50m);
        receivable.GenerateInstallments(
            new DateOnly(2026, 1, 1),
            creditTermDays: 30,
            installmentCount: 1
        );

        receivable.ApplyReturnCredit(50m, UserId); // BalanceDue = 0
        receivable.RebuildInstallments();

        receivable.Installments.Should().BeEmpty();
    }

    // ── CreateInstallmentsFromSchedule (ADR-033, Fase 4) ────────────────

    [Fact]
    public void CreateInstallmentsFromSchedule_copia_numero_fecha_y_monto_exactos()
    {
        var receivable = Create(150m);
        var schedule = new List<SalesPaymentSchedule>
        {
            SalesPaymentSchedule.Create(InvoiceId, TenantId, 2, new DateOnly(2026, 3, 1), 75m),
            SalesPaymentSchedule.Create(InvoiceId, TenantId, 1, new DateOnly(2026, 2, 1), 75m),
        };

        receivable.CreateInstallmentsFromSchedule(schedule);

        receivable.Installments.Should().HaveCount(2);
        receivable
            .Installments.Select(i => i.InstallmentNumber)
            .Should()
            .BeEquivalentTo(new[] { 1, 2 });
        var first = receivable.Installments.Single(i => i.InstallmentNumber == 1);
        first.DueDate.Should().Be(new DateOnly(2026, 2, 1));
        first.Amount.Should().Be(75m);
        var second = receivable.Installments.Single(i => i.InstallmentNumber == 2);
        second.DueDate.Should().Be(new DateOnly(2026, 3, 1));
        second.Amount.Should().Be(75m);
    }

    [Fact]
    public void CreateInstallmentsFromSchedule_reemplaza_cualquier_cuota_previa()
    {
        var receivable = Create(100m);
        receivable.GenerateInstallments(
            new DateOnly(2026, 1, 1),
            creditTermDays: 30,
            installmentCount: 1
        );

        var schedule = new List<SalesPaymentSchedule>
        {
            SalesPaymentSchedule.Create(InvoiceId, TenantId, 1, new DateOnly(2026, 5, 1), 100m),
        };
        receivable.CreateInstallmentsFromSchedule(schedule);

        receivable.Installments.Should().ContainSingle();
        receivable.Installments.Single().DueDate.Should().Be(new DateOnly(2026, 5, 1));
    }
}
