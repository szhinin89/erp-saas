using ERP.Application.Audit;
using ERP.Application.Modules.Finance.EventHandlers;
using ERP.Application.Modules.Finance.UseCases.CustomerAdvances;
using ERP.Domain.Audit;
using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Events;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;
using MediatR;
using Moq;

namespace ERP.Application.Tests.Finance;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 B02 — saldo utilizable (política única), auditoría y ausencia
/// de contabilización propia del anticipo originado por una devolución de venta.
/// </summary>
public sealed class CustomerAdvanceSalesReturnOriginApplicationTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 20);

    private readonly Mock<IElectronicDocumentRepository> _documents = new();

    private static ClientRequestKey Key() =>
        new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength));

    private static CustomerAdvance FromReturn(decimal amount = 57.50m)
    {
        var invoice = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            CustomerSnapshot.Create("Cliente", "0999999999", "05"),
            "001-001-000000001",
            Today,
            UserId,
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Crédito", 1, 30),
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Electronic
        );
        var salesReturn = SalesReturn.CreateDraft(TenantId, CompanyId, invoice.Id, CustomerId, "DEV-1", "Devolución", UserId);
        return CustomerAdvance.CreateFromSalesReturn(invoice, salesReturn, "USD", amount, Today, UserId, Key());
    }

    private static Guid ReturnOf(CustomerAdvance advance) => advance.SalesReturnId!.Value;

    private static CustomerAdvance Direct(decimal amount = 100m) =>
        CustomerAdvance.Register(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            "USD",
            amount,
            Today,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            UserId,
            Key()
        );

    private CustomerAdvanceUsabilityPolicy Policy() => new(_documents.Object);

    private void States(params (Guid Source, ElectronicDocumentState State)[] states) =>
        _documents
            .Setup(d =>
                d.GetCurrentStatesBySourcesAsync(
                    TenantId,
                    "Sales",
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(states.ToDictionary(s => s.Source, s => s.State));

    // ── Política de saldo utilizable ─────────────────────────────────────

    [Fact]
    public void Directo_es_utilizable_por_todo_su_saldo_sin_consultar_comprobantes()
    {
        var advance = Direct();

        CustomerAdvanceUsabilityPolicy.UsableAmount(advance, null).Should().Be(100m);
    }

    [Fact]
    public void Por_devolucion_solo_es_utilizable_con_la_nota_de_credito_autorizada()
    {
        var advance = FromReturn();

        CustomerAdvanceUsabilityPolicy
            .UsableAmount(advance, ElectronicDocumentState.Authorized)
            .Should()
            .Be(57.50m);
        CustomerAdvanceUsabilityPolicy.UsableAmount(advance, null).Should().Be(0m);
        foreach (var state in Enum.GetValues<ElectronicDocumentState>())
            if (state != ElectronicDocumentState.Authorized)
                CustomerAdvanceUsabilityPolicy
                    .UsableAmount(advance, state)
                    .Should()
                    .Be(0m, because: $"{state} no habilita el saldo");
        advance.AvailableAmount.Should().Be(57.50m, because: "el saldo financiero no cambia");
    }

    [Fact]
    public async Task Lectura_agrupada_de_estados_una_sola_vez_y_solo_para_devoluciones()
    {
        var direct = Direct();
        var authorized = FromReturn(30m);
        var pending = FromReturn(20m);
        var missing = FromReturn(10m);
        States(
            (ReturnOf(authorized), ElectronicDocumentState.Authorized),
            (ReturnOf(pending), ElectronicDocumentState.Sent)
        );

        var usable = await Policy()
            .GetUsableAmountsAsync(TenantId, [direct, authorized, pending, missing], default);

        usable[direct.Id].Should().Be(100m);
        usable[authorized.Id].Should().Be(30m);
        usable[pending.Id].Should().Be(0m);
        usable[missing.Id].Should().Be(0m);
        _documents.Verify(
            d =>
                d.GetCurrentStatesBySourcesAsync(
                    TenantId,
                    "Sales",
                    It.Is<IReadOnlyCollection<Guid>>(ids =>
                        ids.Count == 3
                        && ids.Contains(ReturnOf(authorized))
                        && ids.Contains(ReturnOf(pending))
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Solo_directos_no_consulta_comprobantes()
    {
        var usable = await Policy().GetUsableAmountsAsync(TenantId, [Direct(), Direct(5m)], default);

        usable.Values.Should().Equal(100m, 5m);
        _documents.VerifyNoOtherCalls();
    }

    // ── Guardia de consumo (lock de la devolución de origen) ─────────────

    private readonly Mock<ISalesReturnRepository> _returns = new();
    private readonly List<string> _calls = [];

    /// <summary>Registra el orden: el lock de la devolución debe preceder a la lectura del estado.</summary>
    private CustomerAdvanceConsumptionGuard Guard(SalesReturnStatus? returnStatus)
    {
        _returns
            .Setup(r =>
                r.GetCurrentStatusAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<bool>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(() => _calls.Add("lock"))
            .ReturnsAsync(returnStatus);
        _documents
            .Setup(d =>
                d.GetCurrentStatesBySourcesAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(() => _calls.Add("state"))
            .ReturnsAsync(
                (Guid _, string _, IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                    ids.ToDictionary(id => id, _ => _state)
            );
        return new(Policy(), _returns.Object);
    }

    private ElectronicDocumentState _state = ElectronicDocumentState.Authorized;

    [Fact]
    public async Task Consumo_bloquea_la_devolucion_de_origen_antes_de_leer_el_estado()
    {
        var advance = FromReturn();

        await Guard(SalesReturnStatus.Authorized).EnsureUsableAsync(advance, 57.50m, default);

        _calls.Should().Equal("lock", "state");
        _returns.Verify(r =>
            r.GetCurrentStatusAsync(TenantId, CompanyId, ReturnOf(advance), true, It.IsAny<CancellationToken>())
        );
    }

    [Theory]
    [InlineData(ElectronicDocumentState.Rejected, SalesReturnStatus.Authorized)]
    [InlineData(ElectronicDocumentState.AnnulmentPending, SalesReturnStatus.Authorized)]
    [InlineData(ElectronicDocumentState.Authorized, null)]
    public async Task Consumo_sin_nota_de_credito_autorizada_o_sin_devolucion_vigente_se_rechaza(
        ElectronicDocumentState state,
        SalesReturnStatus? returnStatus
    )
    {
        _state = state;

        var act = () => Guard(returnStatus).EnsureUsableAsync(FromReturn(), 1m, default);

        await act.Should()
            .ThrowAsync<DomainRuleViolationException>()
            .WithMessage("*saldo utilizable*");
    }

    [Fact]
    public async Task Consumo_con_nota_de_credito_autorizada_deja_el_saldo_al_agregado()
    {
        var guard = Guard(SalesReturnStatus.Authorized);

        // Dentro del saldo: pasa. Por encima del saldo: la guardia no lo enmascara, decide el agregado.
        await guard.EnsureUsableAsync(FromReturn(), 57.50m, default);
        await guard.EnsureUsableAsync(FromReturn(), 99m, default);
    }

    [Fact]
    public async Task Consumo_de_directo_no_bloquea_ni_consulta_comprobantes()
    {
        await new CustomerAdvanceConsumptionGuard(Policy(), _returns.Object)
            .EnsureUsableAsync(Direct(), 10m, default);

        _returns.VerifyNoOtherCalls();
        _documents.VerifyNoOtherCalls();
    }


    // ── Auditoría y contabilidad ─────────────────────────────────────────

    [Fact]
    public async Task El_alta_por_devolucion_se_audita_sin_medio_ni_destino()
    {
        var recorded = new List<CustomerAdvanceAudit>();
        var audit = new Mock<IAuditService>();
        audit
            .Setup(a => a.RecordAsync(It.IsAny<CustomerAdvanceAudit>(), It.IsAny<CancellationToken>()))
            .Callback<CustomerAdvanceAudit, CancellationToken>((r, _) => recorded.Add(r))
            .Returns(Task.CompletedTask);
        var context = Mock.Of<IAuditContext>(c =>
            c.Actor
            == new AuditActor(
                TenantId,
                UserId,
                "tester",
                "Tester",
                "tester@example.com",
                "Admin",
                "corr",
                "req",
                AuditSource.UserAction
            )
        );
        var advances = new Mock<ICustomerAdvanceRepository>();
        var refunds = new Mock<ICustomerAdvanceRefundTransactionRepository>();
        var handler = new CustomerAdvanceAuditHandler(
            audit.Object,
            context,
            advances.Object,
            refunds.Object
        );
        var advance = FromReturn();
        var e = (CustomerAdvanceCreditedFromSalesReturnEvent)advance.DomainEvents.Single();

        await handler.Handle(e, default);

        var row = recorded.Should().ContainSingle().Which;
        row.Action.Should().Be("CreditedFromSalesReturn");
        row.PaymentMethodId.Should().BeNull();
        row.CompanyBankAccountId.Should().BeNull();
        row.CashRegisterId.Should().BeNull();
        row.CashMovementId.Should().BeNull();
        row.BalanceBefore.Should().Be(0m);
        row.BalanceAfter.Should().Be(57.50m);
        advances.VerifyNoOtherCalls();
        refunds.VerifyNoOtherCalls();
    }

    [Fact]
    public void El_alta_por_devolucion_solo_tiene_el_manejador_de_auditoria()
    {
        var handlers = typeof(CustomerAdvanceAuditHandler)
            .Assembly.GetTypes()
            .Where(t =>
                !t.IsAbstract
                && typeof(INotificationHandler<CustomerAdvanceCreditedFromSalesReturnEvent>).IsAssignableFrom(t)
            )
            .ToList();

        handlers.Should().Equal(typeof(CustomerAdvanceAuditHandler));
    }
}
