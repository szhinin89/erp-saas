using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using CompanyEntity = ERP.Domain.Modules.Company.Entities.Company;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 — liquidación automática de <see cref="SalesReturnRefundHandler"/>:
/// crédito CxC = mín(total, saldo vigente), excedente como anticipo del cliente, sin caja ni banco,
/// dentro de la transacción de <see cref="AuthorizeSalesReturnHandler"/> (rollback integral).
/// </summary>
public sealed class SalesReturnRefundHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 9, 17);

    // ── Fixtures ──────────────────────────────────────────────────────

    private static (SalesInvoice Invoice, SalesInvoiceDetail Line) BuildAuthorizedInvoiceWithLine(
        decimal quantity,
        decimal unitPrice
    )
    {
        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0);
        var inv = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            customer,
            "001-001-000000001",
            new DateOnly(2026, 7, 25),
            UserId,
            paymentTerm,
            Guid.NewGuid(),
            emissionType: EmissionType.Electronic
        );
        var line = SalesInvoiceDetail.Create(
            inv.Id,
            TenantId,
            "Producto Test",
            quantity,
            unitPrice,
            vatCode: "0",
            uomCode: "UNIT"
        );
        line.ApplyTaxes(line.VatCode, 0m, null, line.IceCode, 0m, null);
        inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, UserId);
        var payment = SalesInvoicePayment.Create(
            inv.Id,
            TenantId,
            Guid.NewGuid(),
            "01",
            "Efectivo",
            quantity * unitPrice
        );
        inv.ReplacePayments(new[] { payment }, UserId);
        inv.Authorize(UserId);
        return (inv, inv.Lines[0]);
    }

    private static SalesReturn DraftReturn(SalesInvoice invoice, SalesInvoiceDetail line, decimal quantity)
    {
        var draft = SalesReturn.CreateDraft(
            TenantId,
            CompanyId,
            invoice.Id,
            CustomerId,
            $"DEV-{Guid.NewGuid():N}"[..10],
            "Producto en mal estado",
            UserId
        );
        draft.AddLine(SalesTestReturnLines.Return(draft.Id, TenantId, line, quantity), UserId);
        return draft;
    }

    private static SalesReceivable BuildReceivable(
        Guid invoiceId,
        decimal originalAmount,
        decimal paidAmount = 0m,
        int installmentCount = 2
    )
    {
        var receivable = SalesReceivable.Create(
            TenantId,
            CompanyId,
            invoiceId,
            CustomerId,
            originalAmount,
            UserId
        );
        receivable.GenerateInstallments(new DateOnly(2026, 7, 1), 30, installmentCount);
        if (paidAmount > 0)
            receivable.RegisterCollection(paidAmount, UserId);
        return receivable;
    }

    private sealed class Mocks
    {
        public Mock<ISalesReceivableRepository> ReceivableRepo { get; } = new();
        public Mock<ICustomerAdvanceRepository> AdvanceRepo { get; } = new();
        public Mock<ICompanyRepository> CompanyRepo { get; } = new();
        public List<CustomerAdvance> Added { get; } = [];

        public Mocks(SalesReceivable? receivable, bool companyExists = true)
        {
            ReceivableRepo
                .Setup(r => r.GetByInvoiceIdForUpdateAsync(TenantId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(receivable);
            AdvanceRepo
                .Setup(r => r.AddAsync(It.IsAny<CustomerAdvance>(), It.IsAny<CancellationToken>()))
                .Callback<CustomerAdvance, CancellationToken>((a, _) => Added.Add(a))
                .Returns(Task.CompletedTask);
            CompanyRepo
                .Setup(r => r.GetByIdAsync(CompanyId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                    companyExists
                        ? CompanyEntity.CreateManaged(TenantId, "1790012345001", "Test S.A.", createdBy: UserId)
                        : null
                );
        }

        public SalesReturnRefundHandler Handler() =>
            new(ReceivableRepo.Object, AdvanceRepo.Object, CompanyRepo.Object);
    }

    private static (AuthorizeSalesReturnHandler Handler, Mock<IUnitOfWork> Uow, Mock<IStockRepository> StockRepo)
        BuildAuthorizeHandler(SalesInvoice invoice, SalesReturn draftReturn, SalesReturnRefundHandler refundHandler)
    {
        var invoiceRepo = new Mock<ISalesInvoiceRepository>();
        invoiceRepo
            .Setup(r => r.GetByIdForUpdateAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        var returnRepo = new Mock<ISalesReturnRepository>();
        returnRepo
            .Setup(r => r.GetByIdAsync(TenantId, draftReturn.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(draftReturn);
        returnRepo
            .Setup(r => r.AcquireReturnLockAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        returnRepo
            .Setup(r => r.GetReturnedBalanceByInvoiceDetailAsync(TenantId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ERP.Domain.Common.FiscalLineBalance.None);

        var stockRepo = new Mock<IStockRepository>();
        stockRepo
            .Setup(s => s.SaveChangesWithSequenceRetryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        uow.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        uow.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var handler = new AuthorizeSalesReturnHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            stockRepo.Object,
            refundHandler,
            Mock.Of<IDocumentSequenceRepository>(),
            Mock.Of<IEmissionPointRepository>(),
            Mock.Of<IEstablishmentRepository>(),
            Mock.Of<ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentIssuer>(),
            uow.Object,
            Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
            Mock.Of<ICurrentCompany>(c => c.CompanyId == CompanyId),
            Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId),
            Mock.Of<ICurrentUser>(u => u.UserId == UserId),
            Mock.Of<ILogger<AuthorizeSalesReturnHandler>>(),
            Mock.Of<ICompanyClock>(c =>
                c.TodayAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
                == Task.FromResult(Today)
            ),
            EmissionRequirementsTestDoubles.Satisfied(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        return (handler, uow, stockRepo);
    }

    private static decimal Amount(SalesReturn r, SalesReturnRefundMethod method) => r.RefundedTo(method);

    // ══════════════════════════════ Liquidación ══════════════════════════════

    [Fact]
    public async Task Devolucion_inferior_a_la_deuda_se_acredita_integra_a_la_CxC()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 20m);
        var draft = DraftReturn(invoice, line, 4m); // 40 < saldo 80
        var mocks = new Mocks(receivable);

        var error = await mocks.Handler().SettleAsync(draft, TenantId, UserId, CancellationToken.None);

        error.Should().BeNull();
        draft.RefundAllocations.Should().ContainSingle();
        Amount(draft, SalesReturnRefundMethod.ReceivableCredit).Should().Be(40m);
        receivable.OriginalAmount.Should().Be(60m);
        receivable.PaidAmount.Should().Be(20m, because: "el crédito nunca toca lo ya cobrado");
        receivable.BalanceDue.Should().Be(40m);
    }

    [Fact]
    public async Task Devolucion_igual_a_la_deuda_la_salda_sin_anticipo()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 60m); // saldo 40
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);
        var handler = mocks.Handler();

        (await handler.SettleAsync(draft, TenantId, UserId, CancellationToken.None)).Should().BeNull();
        draft.Authorize(UserId);
        (await handler.CreateCustomerAdvanceAsync(draft, invoice, Today, UserId, CancellationToken.None))
            .Should().BeNull();

        Amount(draft, SalesReturnRefundMethod.ReceivableCredit).Should().Be(40m);
        Amount(draft, SalesReturnRefundMethod.CustomerAdvance).Should().Be(0m);
        draft.RefundAllocations.Should().ContainSingle(a => a.Method == SalesReturnRefundMethod.ReceivableCredit);
        receivable.BalanceDue.Should().Be(0m);
        mocks.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Devolucion_superior_a_la_deuda_genera_anticipo_por_el_excedente()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 75m); // saldo 25
        var draft = DraftReturn(invoice, line, 4m); // 40
        var mocks = new Mocks(receivable);
        var handler = mocks.Handler();

        (await handler.SettleAsync(draft, TenantId, UserId, CancellationToken.None)).Should().BeNull();
        draft.Authorize(UserId);
        (await handler.CreateCustomerAdvanceAsync(draft, invoice, Today, UserId, CancellationToken.None))
            .Should().BeNull();

        Amount(draft, SalesReturnRefundMethod.ReceivableCredit).Should().Be(25m);
        Amount(draft, SalesReturnRefundMethod.CustomerAdvance).Should().Be(15m);
        draft.RefundAllocations.Sum(a => a.Amount).Should().Be(draft.GrandTotal);
        draft.RefundAllocations.Should().NotContain(a => a.Method == SalesReturnRefundMethod.Cash);
        receivable.BalanceDue.Should().Be(0m);

        var advance = mocks.Added.Should().ContainSingle().Which;
        advance.Origin.Should().Be(CustomerAdvanceOrigin.SalesReturn);
        advance.OriginalAmount.Should().Be(15m);
        advance.AvailableAmount.Should().Be(15m);
        advance.SalesReturnId.Should().Be(draft.Id);
        advance.SalesInvoiceId.Should().Be(invoice.Id);
        advance.CustomerId.Should().Be(CustomerId);
        advance.CompanyId.Should().Be(CompanyId);
        advance.TenantId.Should().Be(TenantId);
        advance.AdvanceDate.Should().Be(Today);
        advance.CurrencyCode.Should().Be("USD");
        var movement = advance.Movements.Should().ContainSingle().Which;
        movement.MovementType.Should().Be(CustomerAdvanceMovementType.SalesReturnCredit);
        movement.ClientRequestId.Should().Be(draft.Id, because: "identidad determinista de la operación");
        movement.CashSessionId.Should().BeNull();
        movement.CashMovementId.Should().BeNull();

        var authorized = draft.DomainEvents.OfType<SalesReturnAuthorizedEvent>().Single();
        authorized.ReceivableCredited.Should().Be(25m);
        authorized.CustomerAdvanceCredited.Should().Be(15m);
        authorized.CashRefunded.Should().Be(0m);
        authorized.RefundCashRegisterId.Should().BeNull();
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(ElectronicDocumentState.Signed, 0)]
    [InlineData(ElectronicDocumentState.Rejected, 0)]
    [InlineData(ElectronicDocumentState.Authorized, 40)]
    public async Task Anticipo_de_la_devolucion_solo_es_utilizable_con_la_NC_autorizada(
        ElectronicDocumentState? creditNoteState,
        decimal expectedUsable
    )
    {
        // La autorización comercial no espera al SRI: el anticipo nace con su saldo financiero
        // íntegro y la política de B02 lo bloquea hasta que la NC esté Authorized.
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable: null);
        var handler = mocks.Handler();
        await handler.SettleAsync(draft, TenantId, UserId, CancellationToken.None);
        draft.Authorize(UserId);
        await handler.CreateCustomerAdvanceAsync(draft, invoice, Today, UserId, CancellationToken.None);
        var advance = mocks.Added.Single();

        advance.AvailableAmount.Should().Be(40m);
        ERP.Application.Modules.Finance.UseCases.CustomerAdvances.CustomerAdvanceUsabilityPolicy
            .UsableAmount(advance, creditNoteState)
            .Should()
            .Be(expectedUsable);
    }

    [Fact]
    public async Task Factura_sin_CxC_liquida_todo_como_anticipo()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable: null);
        var handler = mocks.Handler();

        (await handler.SettleAsync(draft, TenantId, UserId, CancellationToken.None)).Should().BeNull();
        draft.Authorize(UserId);
        (await handler.CreateCustomerAdvanceAsync(draft, invoice, Today, UserId, CancellationToken.None))
            .Should().BeNull();

        draft.RefundAllocations.Should().ContainSingle(a =>
            a.Method == SalesReturnRefundMethod.CustomerAdvance && a.Amount == 40m);
        mocks.Added.Should().ContainSingle().Which.OriginalAmount.Should().Be(40m);
    }

    [Fact]
    public async Task CxC_saldada_liquida_todo_como_anticipo()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 100m);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);

        (await mocks.Handler().SettleAsync(draft, TenantId, UserId, CancellationToken.None)).Should().BeNull();

        draft.RefundAllocations.Should().ContainSingle(a => a.Method == SalesReturnRefundMethod.CustomerAdvance);
        receivable.OriginalAmount.Should().Be(100m, because: "sin saldo no se aplica crédito");
    }

    [Fact]
    public async Task Devoluciones_sucesivas_usan_el_saldo_vigente_bajo_lock()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 70m, installmentCount: 1); // saldo 30
        var mocks = new Mocks(receivable);
        var handler = mocks.Handler();

        var first = DraftReturn(invoice, line, 2m); // 20
        (await handler.SettleAsync(first, TenantId, UserId, CancellationToken.None)).Should().BeNull();
        // Un cobro concurrente confirmado antes del lock reduce el saldo que ve la segunda.
        receivable.RegisterCollection(5m, UserId); // saldo 30 - 20 - 5 = 5
        var second = DraftReturn(invoice, line, 2m); // 20
        (await handler.SettleAsync(second, TenantId, UserId, CancellationToken.None)).Should().BeNull();

        Amount(first, SalesReturnRefundMethod.ReceivableCredit).Should().Be(20m);
        Amount(second, SalesReturnRefundMethod.ReceivableCredit).Should().Be(5m);
        Amount(second, SalesReturnRefundMethod.CustomerAdvance).Should().Be(15m);
        receivable.BalanceDue.Should().Be(0m);
        mocks.ReceivableRepo.Verify(
            r => r.GetByInvoiceIdForUpdateAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>()),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task CxC_anulada_rechaza_sin_liquidar()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m);
        receivable.Cancel(UserId);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);

        var error = await mocks.Handler().SettleAsync(draft, TenantId, UserId, CancellationToken.None);

        error.Should().Contain("anulada");
        draft.RefundAllocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Asignaciones_previas_en_el_borrador_no_se_aceptan()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var draft = DraftReturn(invoice, line, 4m);
        draft.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(draft.Id, TenantId, SalesReturnRefundMethod.Cash, 40m),
            UserId
        );
        var mocks = new Mocks(receivable: null);

        var act = () => mocks.Handler().SettleAsync(draft, TenantId, UserId, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Invariante violada:*");
    }

    // ══════════════════════════════ Autorización (transacción) ══════════════════════════════

    [Fact]
    public async Task Autoriza_sin_caja_abierta_con_credito_y_anticipo_en_una_sola_transaccion()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, paidAmount: 90m, installmentCount: 1); // saldo 10
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);
        var (handler, uow, stockRepo) = BuildAuthorizeHandler(invoice, draft, mocks.Handler());

        var result = await handler.Handle(new AuthorizeSalesReturnCommand(draft.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.RefundAllocations.Select(a => (a.Method, a.Amount))
            .Should().BeEquivalentTo(new[] { ("ReceivableCredit", 10m), ("CustomerAdvance", 30m) });
        mocks.Added.Should().ContainSingle().Which.OriginalAmount.Should().Be(30m);
        receivable.BalanceDue.Should().Be(0m);
        stockRepo.Verify(s => s.SaveChangesWithSequenceRetryAsync(It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Rollback_integral_cuando_falla_el_anticipo()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable: null);
        mocks.AdvanceRepo
            .Setup(r => r.AddAsync(It.IsAny<CustomerAdvance>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("duplicado"));
        var (handler, uow, stockRepo) = BuildAuthorizeHandler(invoice, draft, mocks.Handler());

        var act = () => handler.Handle(new AuthorizeSalesReturnCommand(draft.Id), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        stockRepo.Verify(s => s.SaveChangesWithSequenceRetryAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Rollback_integral_cuando_falta_la_empresa_del_anticipo()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable: null, companyExists: false);
        var (handler, uow, stockRepo) = BuildAuthorizeHandler(invoice, draft, mocks.Handler());

        var result = await handler.Handle(new AuthorizeSalesReturnCommand(draft.Id), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        stockRepo.Verify(s => s.SaveChangesWithSequenceRetryAsync(It.IsAny<CancellationToken>()), Times.Never);
        mocks.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Rollback_integral_cuando_la_CxC_rechaza_el_credito()
    {
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = BuildReceivable(invoice.Id, originalAmount: 100m, installmentCount: 1);
        receivable.Cancel(UserId);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);
        var (handler, uow, stockRepo) = BuildAuthorizeHandler(invoice, draft, mocks.Handler());

        var result = await handler.Handle(new AuthorizeSalesReturnCommand(draft.Id), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("cuenta por cobrar");
        uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        stockRepo.Verify(s => s.SaveChangesWithSequenceRetryAsync(It.IsAny<CancellationToken>()), Times.Never);
        mocks.Added.Should().BeEmpty();
        draft.Status.Should().Be(SalesReturnStatus.Draft);
    }

    [Fact]
    public async Task Regla_de_la_CxC_sube_como_violacion_de_dominio()
    {
        // ApplyReturnCredit con cuotas inconsistentes: la regla sube y el handler revierte.
        var (invoice, line) = BuildAuthorizedInvoiceWithLine(4m, 10m);
        var receivable = SalesReceivable.Create(TenantId, CompanyId, invoice.Id, CustomerId, 100m, UserId);
        var draft = DraftReturn(invoice, line, 4m);
        var mocks = new Mocks(receivable);

        var act = () => mocks.Handler().SettleAsync(draft, TenantId, UserId, CancellationToken.None);

        await act.Should().ThrowAsync<DomainRuleViolationException>();
        receivable.OriginalAmount.Should().Be(100m);
    }
}
