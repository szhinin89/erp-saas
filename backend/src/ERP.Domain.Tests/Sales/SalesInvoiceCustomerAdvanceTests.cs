using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Events;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.Policies;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — aplicación directa de anticipos al confirmar una venta:
/// total = cobros reales + anticipos aplicados + deuda comercial; un movimiento por factura y
/// anticipo en el libro único y su reverso exacto al anular.
/// </summary>
public sealed class SalesInvoiceCustomerAdvanceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateOnly IssueDate = new(2026, 12, 21);

    private static ClientRequestKey Key() =>
        new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength));

    private static SalesInvoice Invoice(
        decimal total,
        Guid? customer = null,
        Guid? company = null,
        EmissionType emission = EmissionType.Electronic
    )
    {
        var inv = SalesInvoice.CreateDraft(
            TenantId,
            company ?? CompanyId,
            BranchId,
            customer ?? CustomerId,
            CustomerSnapshot.Create("Cliente", "1710034065", "05"),
            "DRAFT-B04",
            IssueDate,
            UserId,
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(),
            emissionType: emission
        );
        var line = SalesInvoiceDetail.Create(inv.Id, TenantId, "Servicio", 1, total, "0", "UNIT");
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        inv.ReplaceLines([line], SalesTestFiscalScale.Maximum, UserId);
        return inv;
    }

    private static SalesInvoicePayment Payment(SalesInvoice inv, decimal amount, string name = "Efectivo") =>
        SalesInvoicePayment.Create(inv.Id, TenantId, Guid.NewGuid(), "01", name, amount);

    private static CustomerAdvance Advance(decimal amount, DateOnly? date = null, Guid? customer = null) =>
        CustomerAdvance.Register(
            TenantId,
            CompanyId,
            BranchId,
            customer ?? CustomerId,
            "USD",
            amount,
            date ?? IssueDate.AddDays(-5),
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            UserId,
            Key()
        );

    // ── Liquidación ─────────────────────────────────────────────────────

    [Theory]
    // Venta de $80: anticipo $50 + cobro $30, sin CxC.
    [InlineData(80, 50, 30, 0)]
    // Venta de $30: anticipo $30, sin cobros ni CxC.
    [InlineData(30, 30, 0, 0)]
    // Venta de $200: anticipo $50 + cobro $30 + deuda comercial $120.
    [InlineData(200, 50, 30, 120)]
    // Venta sin anticipos.
    [InlineData(80, 0, 80, 0)]
    public void Settlement_separa_cobros_anticipos_y_deuda_comercial(
        decimal total,
        decimal advance,
        decimal cash,
        decimal pending
    )
    {
        var settlement = SalesSettlementPolicy.Calculate(total, cash, advance);

        settlement.PendingBalance.Should().Be(pending);
        settlement.AdvanceApplied.Should().Be(advance);
        (settlement.CashApplied + settlement.AdvanceApplied + settlement.PendingBalance)
            .Should().Be(total);
        settlement.IsFullyCovered.Should().Be(pending == 0m);
    }

    [Fact]
    public void Authorize_con_anticipo_y_cobro_cuadra_congela_el_codigo_y_lo_publica_en_el_evento()
    {
        var inv = Invoice(80m);
        inv.ReplacePayments([Payment(inv, 30m)], UserId);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), 50m)], UserId);

        inv.Authorize(UserId, cashApplied: 30m, advanceSriPaymentMethodCode: "20");

        inv.Status.Should().Be(SalesInvoiceStatus.Authorized);
        inv.AdvanceAppliedAmount.Should().Be(50m);
        inv.AdvanceSriPaymentMethodCode.Should().Be("20");
        var authorized = inv.DomainEvents.OfType<SalesInvoiceAuthorizedEvent>().Single();
        authorized.CashApplied.Should().Be(30m);
        authorized.CustomerAdvanceApplied.Should().Be(50m);
    }

    [Fact]
    public void Authorize_cubierta_solo_con_anticipos_no_exige_formas_de_cobro()
    {
        var inv = Invoice(30m);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), 30m)], UserId);

        inv.Authorize(UserId, cashApplied: 0m, advanceSriPaymentMethodCode: "20");

        inv.Status.Should().Be(SalesInvoiceStatus.Authorized);
        inv.Payments.Should().BeEmpty();
    }

    [Fact]
    public void Authorize_con_varios_anticipos_suma_todos()
    {
        var inv = Invoice(100m);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), 60m), (Guid.NewGuid(), 40m)], UserId);

        inv.Authorize(UserId, cashApplied: 0m, advanceSriPaymentMethodCode: "20");

        inv.AdvanceApplications.Select(a => a.SortOrder).Should().Equal(1, 2);
        inv.DomainEvents.OfType<SalesInvoiceAuthorizedEvent>().Single().CustomerAdvanceApplied
            .Should().Be(100m);
    }

    [Theory]
    [InlineData(50, 40)] // falta 10
    [InlineData(50, 31)] // excede 1
    public void Authorize_con_anticipos_que_no_cuadran_rechaza_sin_autorizar(decimal advance, decimal cash)
    {
        var inv = Invoice(80m);
        inv.ReplacePayments([Payment(inv, cash)], UserId);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), advance)], UserId);

        var act = () => inv.Authorize(UserId, cashApplied: cash, advanceSriPaymentMethodCode: "20");

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*anticipos aplicados*");
        inv.Status.Should().Be(SalesInvoiceStatus.Draft);
    }

    [Fact]
    public void Authorize_sin_anticipos_no_admite_codigo_de_anticipos()
    {
        var inv = Invoice(80m);
        inv.ReplacePayments([Payment(inv, 80m)], UserId);

        var act = () => inv.Authorize(UserId, cashApplied: 80m, advanceSriPaymentMethodCode: "20");

        act.Should().Throw<InvalidOperationException>();
        inv.Status.Should().Be(SalesInvoiceStatus.Draft);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    public void Seleccion_rechaza_importes_no_positivos_o_fuera_de_precision(decimal amount)
    {
        var inv = Invoice(80m);

        var act = () => inv.ReplaceAdvanceApplications([(Guid.NewGuid(), amount)], UserId);

        act.Should().Throw<DomainRuleViolationException>();
        inv.AdvanceApplications.Should().BeEmpty();
    }

    [Fact]
    public void Seleccion_rechaza_un_anticipo_repetido()
    {
        var inv = Invoice(80m);
        var advanceId = Guid.NewGuid();

        var act = () => inv.ReplaceAdvanceApplications([(advanceId, 10m), (advanceId, 20m)], UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*más de una vez*");
    }

    [Fact]
    public void Cambiar_de_cliente_descarta_la_seleccion_de_anticipos()
    {
        var inv = Invoice(80m);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), 10m)], UserId);

        inv.UpdateDraft(Guid.NewGuid(), CustomerSnapshot.Create("Otro", "0999999999", "05"), IssueDate, UserId);

        inv.AdvanceApplications.Should().BeEmpty();
    }

    // ── Libro del anticipo ──────────────────────────────────────────────

    [Fact]
    public void ApplyToInvoice_consume_parcialmente_con_la_fecha_de_emision_y_deja_el_restante()
    {
        // Venta de $30 con un anticipo de $50: saldo restante $20.
        var advance = Advance(50m);
        var inv = Invoice(30m);

        var movement = advance.ApplyToInvoice(inv, 30m, BranchId, UserId, Key());

        movement.MovementType.Should().Be(CustomerAdvanceMovementType.InvoiceApplication);
        movement.SalesInvoiceId.Should().Be(inv.Id);
        movement.ReceivableId.Should().BeNull();
        movement.EffectiveDate.Should().Be(IssueDate);
        advance.AvailableAmount.Should().Be(20m);
        advance.DomainEvents.OfType<CustomerAdvanceAppliedToInvoiceEvent>().Should().ContainSingle()
            .Which.SalesInvoiceId.Should().Be(inv.Id);
        advance.DomainEvents.OfType<CustomerAdvanceAppliedEvent>().Should().BeEmpty();
    }

    [Fact]
    public void ApplyToInvoice_rechaza_exceso_cliente_o_empresa_distintos_y_doble_aplicacion()
    {
        var advance = Advance(50m);
        var inv = Invoice(80m);

        advance.Invoking(a => a.ApplyToInvoice(inv, 50.01m, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*saldo disponible*");
        advance.Invoking(a => a.ApplyToInvoice(Invoice(80m, customer: Guid.NewGuid()), 10m, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*cliente*");
        advance.Invoking(a => a.ApplyToInvoice(Invoice(80m, company: Guid.NewGuid()), 10m, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*empresa*");

        advance.ApplyToInvoice(inv, 10m, BranchId, UserId, Key());
        advance.Invoking(a => a.ApplyToInvoice(inv, 10m, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*ya fue aplicado a esta factura*");
        advance.AvailableAmount.Should().Be(40m);
    }

    [Fact]
    public void ReverseInvoiceApplication_restituye_exactamente_una_sola_vez()
    {
        var advance = Advance(50m);
        var inv = Invoice(80m);
        var applied = advance.ApplyToInvoice(inv, 35.55m, BranchId, UserId, Key());
        var undo = new CustomerAdvanceCompensation("Anulación", inv.InvoiceNumber, IssueDate);

        var reversal = advance.ReverseInvoiceApplication(inv.Id, undo, BranchId, UserId, Key());

        reversal.MovementType.Should().Be(CustomerAdvanceMovementType.ReversalOfInvoiceApplication);
        reversal.Amount.Should().Be(35.55m);
        reversal.ReversalOfMovementId.Should().Be(applied.Id);
        reversal.SalesInvoiceId.Should().Be(inv.Id);
        advance.AvailableAmount.Should().Be(50m);
        advance.DomainEvents.OfType<CustomerAdvanceInvoiceApplicationReversedEvent>().Should().ContainSingle();
        advance.Invoking(a => a.ReverseInvoiceApplication(inv.Id, undo, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*dos veces*");
        advance.AvailableAmount.Should().Be(50m);
    }

    [Fact]
    public void ReverseInvoiceApplication_no_es_anterior_a_la_aplicacion_ni_existe_sin_ella()
    {
        var advance = Advance(50m);
        var inv = Invoice(80m);
        var early = new CustomerAdvanceCompensation("Anulación", "REF", IssueDate.AddDays(-1));

        advance.Invoking(a => a.ReverseInvoiceApplication(inv.Id, early, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*no tiene una aplicación*");

        advance.ApplyToInvoice(inv, 10m, BranchId, UserId, Key());
        advance.Invoking(a => a.ReverseInvoiceApplication(inv.Id, early, BranchId, UserId, Key()))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*anterior a la aplicación*");
    }
}
