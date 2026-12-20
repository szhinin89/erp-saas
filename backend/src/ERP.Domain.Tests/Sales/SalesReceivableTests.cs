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

    // ── ApplyReturnCredit: ajuste no destructivo de cuotas ────────────

    private static SalesReceivable CreateFromSchedule(params decimal[] amounts)
    {
        var receivable = Create(amounts.Sum());
        receivable.CreateInstallmentsFromSchedule(
            amounts
                .Select(
                    (a, i) =>
                        SalesPaymentSchedule.Create(
                            InvoiceId,
                            TenantId,
                            i + 1,
                            new DateOnly(2026, 1, 1).AddMonths(i + 1),
                            a
                        )
                )
                .ToList()
        );
        return receivable;
    }

    private static void AssertIntegrity(SalesReceivable receivable)
    {
        receivable.Installments.Sum(i => i.Amount).Should().Be(receivable.OriginalAmount);
        receivable.Installments.Sum(i => i.PaidAmount).Should().Be(receivable.PaidAmount);
        receivable.Installments.Sum(i => i.OutstandingAmount).Should().Be(receivable.BalanceDue);
        receivable.Installments.Should().AllSatisfy(i =>
        {
            i.Amount.Should().BeGreaterThanOrEqualTo(i.PaidAmount);
            i.PaidAmount.Should().BeGreaterThanOrEqualTo(0m);
        });
    }

    private static List<(Guid Id, int Number, DateOnly DueDate)> Identity(SalesReceivable r) =>
        r.Installments.Select(i => (i.Id, i.InstallmentNumber, i.DueDate)).ToList();

    [Fact]
    public void ApplyReturnCredit_parcial_sin_cobros_reparte_proporcional_y_conserva_identidad()
    {
        var receivable = CreateFromSchedule(30m, 30m, 30m);
        var before = Identity(receivable);

        receivable.ApplyReturnCredit(30m, UserId);

        receivable.OriginalAmount.Should().Be(60m);
        receivable.PaidAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(60m);
        receivable.Status.Should().Be("pending");
        receivable.Installments.Select(i => i.Amount).Should().Equal(20m, 20m, 20m);
        Identity(receivable).Should().Equal(before);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_con_cuota_parcialmente_cobrada_conserva_cobrado_por_cuota()
    {
        var receivable = CreateFromSchedule(50m, 50m);
        var first = receivable.Installments[0];
        receivable.RegisterCollection(20m, UserId, first.Id); // saldos: 30 y 50
        var before = Identity(receivable);

        receivable.ApplyReturnCredit(40m, UserId); // 40·30/80 = 15 ; 40·50/80 = 25

        receivable.OriginalAmount.Should().Be(60m);
        receivable.PaidAmount.Should().Be(20m);
        receivable.BalanceDue.Should().Be(40m);
        receivable.Installments[0].Amount.Should().Be(35m);
        receivable.Installments[0].PaidAmount.Should().Be(20m);
        receivable.Installments[0].Status.Should().Be("partial");
        receivable.Installments[1].Amount.Should().Be(25m);
        receivable.Installments[1].PaidAmount.Should().Be(0m);
        receivable.Installments[1].Status.Should().Be("pending");
        Identity(receivable).Should().Equal(before);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_total_liquida_las_cuotas_y_conserva_las_de_importe_cero()
    {
        var receivable = CreateFromSchedule(50m, 50m);
        receivable.RegisterCollection(50m, UserId); // FIFO: la cuota 1 queda pagada
        var before = Identity(receivable);

        receivable.ApplyReturnCredit(50m, UserId);

        receivable.OriginalAmount.Should().Be(50m);
        receivable.PaidAmount.Should().Be(50m);
        receivable.BalanceDue.Should().Be(0m);
        receivable.Installments.Should().HaveCount(2);
        receivable.Installments[0].Amount.Should().Be(50m);
        receivable.Installments[0].Status.Should().Be("paid");
        receivable.Installments[1].Amount.Should().Be(0m);
        receivable.Installments[1].PaidAmount.Should().Be(0m);
        receivable.Installments[1].Status.Should().Be("paid");
        Identity(receivable).Should().Equal(before);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_sin_cobros_por_todo_el_saldo_deja_todas_las_cuotas_en_cero()
    {
        var receivable = CreateFromSchedule(50m);

        receivable.ApplyReturnCredit(50m, UserId);

        receivable.BalanceDue.Should().Be(0m);
        receivable.Installments.Should().ContainSingle().Which.Status.Should().Be("paid");
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_sucesivas_mantienen_invariantes_e_identidad()
    {
        var receivable = CreateFromSchedule(33.33m, 33.33m, 33.34m);
        receivable.RegisterCollection(10m, UserId);
        var before = Identity(receivable);

        receivable.ApplyReturnCredit(10m, UserId);
        AssertIntegrity(receivable);
        receivable.ApplyReturnCredit(25.55m, UserId);
        AssertIntegrity(receivable);
        receivable.ApplyReturnCredit(receivable.BalanceDue, UserId);

        receivable.OriginalAmount.Should().Be(10m);
        receivable.PaidAmount.Should().Be(10m);
        receivable.BalanceDue.Should().Be(0m);
        receivable.Installments.Should().AllSatisfy(i => i.Status.Should().Be("paid"));
        Identity(receivable).Should().Equal(before);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_distribuye_residuos_por_mayor_fraccion_y_menor_numero()
    {
        var receivable = CreateFromSchedule(10m, 10m, 10m);

        // 0.10 / 3 = 0.0333…: cada cuota recibe 0.03 y el centavo restante va a la cuota 1 (empate).
        receivable.ApplyReturnCredit(0.10m, UserId);

        receivable.Installments.Select(i => i.Amount).Should().Equal(9.96m, 9.97m, 9.97m);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_residuo_va_a_la_cuota_de_mayor_fraccion_descartada()
    {
        var receivable = CreateFromSchedule(10m, 20m, 70m);

        // 1.01 → exactos 0.101, 0.202, 0.707 → truncados 0.10, 0.20, 0.70; fracciones 0.001,
        // 0.002, 0.007: el centavo restante va a la cuota 3.
        receivable.ApplyReturnCredit(1.01m, UserId);

        receivable.Installments.Select(i => i.Amount).Should().Equal(9.90m, 19.80m, 69.29m);
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_es_determinista()
    {
        var a = CreateFromSchedule(12.34m, 56.78m, 9.01m, 0.07m);
        var b = CreateFromSchedule(12.34m, 56.78m, 9.01m, 0.07m);

        a.ApplyReturnCredit(17.77m, UserId);
        b.ApplyReturnCredit(17.77m, UserId);

        a.Installments.Select(i => i.Amount).Should().Equal(b.Installments.Select(i => i.Amount));
        AssertIntegrity(a);
    }

    [Fact]
    public void ReverseCollection_tras_credito_devuelve_saldo_a_las_cuotas()
    {
        var receivable = CreateFromSchedule(100m);
        receivable.RegisterCollection(40m, UserId);
        receivable.ApplyReturnCredit(20m, UserId);

        receivable.ReverseCollection(40m, UserId);

        receivable.PaidAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(80m);
        var installment = receivable.Installments.Should().ContainSingle().Which;
        installment.Amount.Should().Be(80m);
        installment.PaidAmount.Should().Be(0m);
        installment.Status.Should().Be("pending");
        AssertIntegrity(receivable);
    }

    [Fact]
    public void Reversa_de_aplicacion_de_anticipo_sobre_cuota_liquidada_por_credito()
    {
        // Aplicación de anticipo = RegisterCollection con cuota; su reversa = ReverseCollection.
        var receivable = CreateFromSchedule(50m, 50m);
        var second = receivable.Installments[1];
        receivable.RegisterCollection(30m, UserId, second.Id);
        receivable.ApplyReturnCredit(70m, UserId); // salda ambas cuotas

        receivable.BalanceDue.Should().Be(0m);
        receivable.Installments.Should().AllSatisfy(i => i.Status.Should().Be("paid"));
        AssertIntegrity(receivable);

        receivable.ReverseCollection(30m, UserId, second.Id);

        receivable.PaidAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(30m);
        second.Amount.Should().Be(30m);
        second.PaidAmount.Should().Be(0m);
        second.Status.Should().Be("pending");
        receivable.Installments[0].Amount.Should().Be(0m);
        receivable.Installments[0].Status.Should().Be("paid");
        AssertIntegrity(receivable);
    }

    [Fact]
    public void ApplyReturnCredit_mayor_al_saldo_lanza_y_no_muta()
    {
        var receivable = CreateFromSchedule(100m);
        receivable.RegisterCollection(40m, UserId);

        var act = () => receivable.ApplyReturnCredit(61m, UserId);

        act.Should()
            .Throw<DomainRuleViolationException>()
            .WithMessage("*excede el saldo pendiente*");
        receivable.OriginalAmount.Should().Be(100m);
        receivable.PaidAmount.Should().Be(40m);
        receivable.Installments[0].Amount.Should().Be(100m);
    }

    [Fact]
    public void ApplyReturnCredit_rechaza_monto_cero_negativo_o_con_mas_de_dos_decimales()
    {
        var receivable = CreateFromSchedule(100m);

        var actZero = () => receivable.ApplyReturnCredit(0m, UserId);
        var actNegative = () => receivable.ApplyReturnCredit(-1m, UserId);
        var actScale = () => receivable.ApplyReturnCredit(1.005m, UserId);

        actZero.Should().Throw<ArgumentException>();
        actNegative.Should().Throw<ArgumentException>();
        actScale.Should().Throw<ArgumentException>();
        receivable.OriginalAmount.Should().Be(100m);
    }

    [Fact]
    public void ApplyReturnCredit_sobre_documento_cancelado_lanza()
    {
        var receivable = CreateFromSchedule(100m);
        receivable.Cancel(UserId);

        var act = () => receivable.ApplyReturnCredit(10m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*cancelada*");
    }

    [Fact]
    public void ApplyReturnCredit_con_cuotas_inconsistentes_rechaza_sin_mutar()
    {
        // Cobro registrado sin cuotas (dato no alineado): Σ cobrado de cuotas ≠ PaidAmount.
        var receivable = Create(100m);
        receivable.RegisterCollection(40m, UserId);
        receivable.GenerateInstallments(new DateOnly(2026, 1, 1), 30, 1);

        var act = () => receivable.ApplyReturnCredit(10m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no cuadran*");
        receivable.OriginalAmount.Should().Be(100m);
        receivable.PaidAmount.Should().Be(40m);
        receivable.Installments.Should().ContainSingle().Which.Amount.Should().Be(100m);
    }

    [Fact]
    public void ApplyReturnCredit_sin_cuotas_rechaza_sin_mutar()
    {
        var receivable = Create(100m);

        var act = () => receivable.ApplyReturnCredit(10m, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no cuadran*");
        receivable.OriginalAmount.Should().Be(100m);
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
