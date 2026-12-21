using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Events;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;

namespace ERP.Domain.Tests.Finance;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 B02 — anticipo originado por una devolución de venta: mismo
/// libro append-only y mismas operaciones de consumo, sin dinero recibido.
/// </summary>
public sealed class CustomerAdvanceSalesReturnOriginTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 20);

    private static ClientRequestKey Key() =>
        new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength));

    private static SalesInvoice Invoice(Guid? company = null, Guid? customer = null) =>
        SalesInvoice.CreateDraft(
            TenantId,
            company ?? CompanyId,
            BranchId,
            customer ?? CustomerId,
            CustomerSnapshot.Create("Cliente", "0999999999", "05"),
            "001-001-000000001",
            Today,
            UserId,
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Crédito", 1, 30),
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Electronic
        );

    private static SalesReturn Return(SalesInvoice invoice, string? creditNote = "001-001-000000010", Guid? company = null, Guid? customer = null)
    {
        var salesReturn = SalesReturn.CreateDraft(TenantId, company ?? invoice.CompanyId, invoice.Id, customer ?? invoice.CustomerId, "DEV-1", "Devolución", UserId);
        if (creditNote is not null)
            salesReturn.SetCreditNoteDocumentNumber(creditNote);
        return salesReturn;
    }

    private static (CustomerAdvance Advance, SalesInvoice Invoice, SalesReturn Return) Create(decimal amount = 57.50m, string? creditNote = "001-001-000000010", ClientRequestKey? key = null)
    {
        var invoice = Invoice();
        var salesReturn = Return(invoice, creditNote);
        return (CustomerAdvance.CreateFromSalesReturn(invoice, salesReturn, "usd", amount, Today, UserId, key ?? Key()), invoice, salesReturn);
    }

    private static CustomerAdvance FromReturn(decimal amount = 57.50m) => Create(amount).Advance;

    private static CustomerAdvanceCompensation Undo(DateOnly? evidenceDate = null) =>
        new("Motivo", "REF-1", Today, evidenceDate);

    private static SalesReceivable Receivable(decimal amount = 100m) =>
        SalesReceivable.Create(TenantId, CompanyId, Guid.NewGuid(), CustomerId, amount, UserId);

    [Fact]
    public void CreateFromSalesReturn_sin_medio_ni_destino_con_referencias_y_movimiento_inicial_propio()
    {
        var (advance, invoice, salesReturn) = Create();

        advance.Origin.Should().Be(CustomerAdvanceOrigin.SalesReturn);
        advance.TenantId.Should().Be(TenantId);
        advance.CompanyId.Should().Be(CompanyId);
        advance.CustomerId.Should().Be(CustomerId);
        advance.BranchId.Should().Be(BranchId);
        advance.PaymentMethodId.Should().BeNull();
        advance.CompanyBankAccountId.Should().BeNull();
        advance.CashRegisterId.Should().BeNull();
        advance.SalesInvoiceId.Should().Be(invoice.Id);
        advance.SalesReturnId.Should().Be(salesReturn.Id);
        advance.CreditNoteDocumentNumber.Should().Be("001-001-000000010");
        advance.CurrencyCode.Should().Be("USD");
        advance.OriginalAmount.Should().Be(57.50m);
        advance.AvailableAmount.Should().Be(57.50m);
        advance.Status.Should().Be(CustomerAdvanceStatus.Confirmed);
        var initial = advance.Movements.Should().ContainSingle().Which;
        initial.MovementType.Should().Be(CustomerAdvanceMovementType.SalesReturnCredit);
        initial.Amount.Should().Be(57.50m);
        initial.LineNumber.Should().Be(0);
        initial.Reference.Should().Be("001-001-000000010");
        initial.CashMovementId.Should().BeNull();
    }

    [Fact]
    public void CreateFromSalesReturn_emite_solo_el_evento_no_monetario()
    {
        var advance = FromReturn();

        var e = advance.DomainEvents.Should().ContainSingle().Which;
        e.Should().BeOfType<CustomerAdvanceCreditedFromSalesReturnEvent>();
        e.Should().NotBeOfType<CustomerAdvanceReceivedEvent>();
        var credited = (CustomerAdvanceCreditedFromSalesReturnEvent)e;
        credited.PaymentMethodId.Should().BeNull();
        credited.CompanyBankAccountId.Should().BeNull();
        credited.CashRegisterId.Should().BeNull();
        credited.AvailableAmountBefore.Should().Be(0m);
        credited.AvailableAmountAfter.Should().Be(57.50m);
    }

    [Fact]
    public void CreateFromSalesReturn_sin_nota_de_credito_admite_referencia_nula()
    {
        var advance = Create(10m, creditNote: null).Advance;

        advance.CreditNoteDocumentNumber.Should().BeNull();
        advance.Movements.Single().Reference.Should().BeNull();
    }

    [Theory]
    [InlineData("otraEmpresa")]
    [InlineData("otraFactura")]
    [InlineData("otroCliente")]
    public void CreateFromSalesReturn_exige_que_devolucion_y_factura_se_correspondan(string mismatch)
    {
        var invoice = Invoice();
        var salesReturn = mismatch switch
        {
            "otraEmpresa" => Return(Invoice(company: Guid.NewGuid())),
            "otraFactura" => Return(Invoice()),
            _ => Return(invoice, customer: Guid.NewGuid()),
        };

        var act = () =>
            CustomerAdvance.CreateFromSalesReturn(invoice, salesReturn, "USD", 10m, Today, UserId, Key());

        act.Should().Throw<DomainRuleViolationException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    public void CreateFromSalesReturn_respeta_la_precision_monetaria(decimal amount)
    {
        var act = () => FromReturn(amount);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Register_directo_conserva_su_contrato_y_su_ingreso()
    {
        var advance = CustomerAdvance.Register(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            "USD",
            100m,
            Today,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            UserId,
            Key()
        );

        advance.Origin.Should().Be(CustomerAdvanceOrigin.Direct);
        advance.SalesInvoiceId.Should().BeNull();
        advance.SalesReturnId.Should().BeNull();
        advance.CreditNoteDocumentNumber.Should().BeNull();
        advance.Movements.Single().MovementType.Should().Be(CustomerAdvanceMovementType.Received);
        advance.DomainEvents.Single().Should().BeOfType<CustomerAdvanceReceivedEvent>();
    }

    [Fact]
    public void Aplicacion_y_su_reversa_operan_igual_sobre_el_mismo_saldo()
    {
        var advance = FromReturn(57.50m);
        var receivable = Receivable();
        var key = Key();

        advance.Apply([new(receivable, null, 20m)], Today, BranchId, UserId, key);
        advance.AvailableAmount.Should().Be(37.50m);
        advance.ReverseApplication(key.Id, Undo(), BranchId, UserId, Key());

        advance.AvailableAmount.Should().Be(57.50m);
        advance.Movements.Select(m => m.MovementType).Should().Equal(
            CustomerAdvanceMovementType.SalesReturnCredit,
            CustomerAdvanceMovementType.Application,
            CustomerAdvanceMovementType.ReversalOfApplication
        );
    }

    [Fact]
    public void Devolucion_de_dinero_y_su_reversa_operan_hasta_el_saldo_disponible()
    {
        var advance = FromReturn(57.50m);

        var refund = advance.RegisterRefund(57.50m, Undo(), BranchId, UserId, Key());
        advance.AvailableAmount.Should().Be(0m);
        var excess = () => advance.RegisterRefund(0.01m, Undo(), BranchId, UserId, Key());
        excess.Should().Throw<DomainRuleViolationException>().WithMessage("*saldo disponible*");

        advance.ReverseRefund(refund.Id, Undo(Today), BranchId, UserId, Key());
        advance.AvailableAmount.Should().Be(57.50m);
    }

    [Fact]
    public void Anulacion_administrativa_se_rechaza_sin_efectos()
    {
        var advance = FromReturn();
        advance.ClearDomainEvents();

        var act = () => advance.CancelAdministratively(true, Undo(), BranchId, UserId, Key());

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*devolución de venta*");
        advance.Status.Should().Be(CustomerAdvanceStatus.Confirmed);
        advance.AvailableAmount.Should().Be(advance.OriginalAmount);
        advance.Movements.Should().ContainSingle();
        advance.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Reversa_del_ingreso_se_rechaza_sin_efectos()
    {
        var advance = FromReturn();
        advance.ClearDomainEvents();

        var act = () => advance.ReverseIncome(Undo(Today), BranchId, UserId, Key());

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*devolución de venta*");
        advance.Status.Should().Be(CustomerAdvanceStatus.Confirmed);
        advance.Movements.Should().ContainSingle();
        advance.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void No_se_vincula_a_caja()
    {
        var advance = FromReturn();

        var act = () =>
            advance.LinkCashMovement(advance.Movements[0].Id, Guid.NewGuid(), Guid.NewGuid());

        act.Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Clave_de_idempotencia_del_alta_no_se_reutiliza_en_otra_operacion()
    {
        var key = Key();
        var advance = Create(10m, key: key).Advance;

        var act = () => advance.RegisterRefund(5m, Undo(), BranchId, UserId, key);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*idempotencia*");
    }
}
