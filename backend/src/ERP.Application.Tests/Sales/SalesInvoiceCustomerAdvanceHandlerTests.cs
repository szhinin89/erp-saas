using ERP.Application.Modules.Sales.Services;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Constants;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — colaborador de Ventas con el motor único de anticipos:
/// selección del borrador sin reservar saldo, consumo en la confirmación (elegibilidad fiscal,
/// cronología, cliente), código SRI vigente congelado y proyección del comprobante electrónico.
/// </summary>
public sealed class SalesInvoiceCustomerAdvanceHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static ClientRequestKey Key() =>
        new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength));

    private static SalesInvoice Invoice(
        decimal total,
        EmissionType emission = EmissionType.Electronic,
        DateOnly? issueDate = null,
        Guid? customer = null
    )
    {
        var inv = SalesInvoice.CreateDraft(
            TenantId, CompanyId, BranchId, customer ?? CustomerId,
            CustomerSnapshot.Create("Cliente", "1710034065", "05"), "001-001-000000001",
            issueDate ?? Today, UserId, PaymentTermSnapshot.Create(Guid.NewGuid(), "Plazo", 1, 30),
            cashSessionId: Guid.NewGuid(), emissionType: emission, sriPaymentMethodCode: "01");
        var line = SalesInvoiceDetail.Create(inv.Id, TenantId, "Servicio", 1m, total, "0", "UNIT", snapshotSku: "SRV");
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        inv.ReplaceLines([line], SalesTestFiscalScale.Maximum, UserId);
        return inv;
    }

    private static CustomerAdvance Direct(decimal amount, DateOnly? date = null, Guid? customer = null) =>
        CustomerAdvance.Register(TenantId, CompanyId, BranchId, customer ?? CustomerId, "USD", amount,
            date ?? Today.AddDays(-3), Guid.NewGuid(), Guid.NewGuid(), null, UserId, Key());

    private static CustomerAdvance FromReturn(decimal amount)
    {
        var origin = Invoice(500m);
        var salesReturn = SalesReturn.CreateDraft(TenantId, CompanyId, origin.Id, CustomerId, "DEV-1", "Devolución", UserId);
        salesReturn.SetCreditNoteDocumentNumber("001-001-000000010");
        return CustomerAdvance.CreateFromSalesReturn(origin, salesReturn, "USD", amount, Today.AddDays(-1), UserId, Key());
    }

    private sealed class Fixture
    {
        public Mock<ICustomerAdvanceRepository> Advances { get; } = new();
        public Mock<IOrgConfigResolver> Settings { get; } = new();
        public Mock<ISriCatalogLookupRepository> Catalog { get; } = new();
        public Mock<IElectronicDocumentRepository> Documents { get; } = new();
        public Mock<ISalesReturnRepository> Returns { get; } = new();

        public Fixture(params CustomerAdvance[] advances)
        {
            foreach (var advance in advances)
                Advances.Setup(r => r.GetByIdAsync(TenantId, advance.Id, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(advance);
            Advances.Setup(r => r.GetByIdsForUpdateAsync(TenantId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                    advances.Where(a => ids.Contains(a.Id)).ToDictionary(a => a.Id));
            Documents.Setup(r => r.GetCurrentStatesBySourcesAsync(TenantId, "Sales", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, ElectronicDocumentState>());
        }

        public void CreditNote(CustomerAdvance advance, SalesReturnStatus status, ElectronicDocumentState state)
        {
            Returns.Setup(r => r.GetCurrentStatusAsync(TenantId, CompanyId, advance.SalesReturnId!.Value, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(status);
            Documents.Setup(r => r.GetCurrentStatesBySourcesAsync(TenantId, "Sales", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, ElectronicDocumentState> { [advance.SalesReturnId!.Value] = state });
        }

        public void Configured(string? code, bool active = true)
        {
            Settings.Setup(r => r.GetValueAsync(OrgScope.Company, CompanyId,
                    OrgSettingKeys.Sales.CustomerAdvanceSriPaymentMethodCode, It.IsAny<CancellationToken>()))
                .ReturnsAsync(code);
            Catalog.Setup(r => r.PaymentMethodCodeExistsActiveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(active);
        }

        public SalesInvoiceCustomerAdvanceHandler Build() =>
            SalesCustomerAdvanceTestDoubles.With(Advances.Object, Settings.Object, Catalog.Object, Documents.Object, Returns.Object);
    }

    // ── Borrador: selección sin reservar saldo ──────────────────────────

    [Fact]
    public async Task Seleccion_valida_varios_anticipos_del_cliente_sin_modificar_su_saldo()
    {
        var first = Direct(50m);
        var second = Direct(20m);
        var fx = new Fixture(first, second);

        var result = await fx.Build().BuildDraftSelectionAsync(TenantId, CustomerId,
            [new(first.Id, 50m), new(second.Id, 10m)], CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value.Should().Equal((first.Id, 50m), (second.Id, 10m));
        first.AvailableAmount.Should().Be(50m);
        first.Movements.Should().ContainSingle();
    }

    [Theory]
    [InlineData("negative")]
    [InlineData("duplicate")]
    [InlineData("overUsable")]
    [InlineData("otherCustomer")]
    [InlineData("missing")]
    public async Task Seleccion_rechaza_importes_duplicados_excesos_cliente_ajeno_o_anticipo_inexistente(string scenario)
    {
        var advance = Direct(50m, customer: scenario == "otherCustomer" ? Guid.NewGuid() : null);
        var fx = new Fixture(advance);
        IReadOnlyList<SalesAdvanceApplicationInput> inputs = scenario switch
        {
            "negative" => [new(advance.Id, -1m)],
            "duplicate" => [new(advance.Id, 10m), new(advance.Id, 5m)],
            "overUsable" => [new(advance.Id, 50.01m)],
            "missing" => [new(Guid.NewGuid(), 10m)],
            _ => [new(advance.Id, 10m)],
        };

        var result = await fx.Build().BuildDraftSelectionAsync(TenantId, CustomerId, inputs, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task Seleccion_de_anticipo_por_devolucion_sin_NC_autorizada_no_tiene_saldo_utilizable()
    {
        var advance = FromReturn(40m);
        var fx = new Fixture(advance);

        var result = await fx.Build().BuildDraftSelectionAsync(TenantId, CustomerId, [new(advance.Id, 10m)], CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("saldo utilizable");
    }

    // ── Confirmación: consumo bajo lock ─────────────────────────────────

    [Fact]
    public async Task Confirmacion_consume_varios_anticipos_con_la_fecha_de_emision()
    {
        var first = Direct(50m);
        var second = Direct(30m);
        var inv = Invoice(80m);
        inv.ReplaceAdvanceApplications([(second.Id, 30m), (first.Id, 50m)], UserId);
        var fx = new Fixture(first, second);

        await fx.Build().ApplyOnConfirmationAsync(inv, Today, BranchId, UserId, CancellationToken.None);

        first.AvailableAmount.Should().Be(0m);
        second.AvailableAmount.Should().Be(0m);
        foreach (var advance in new[] { first, second })
        {
            var movement = advance.Movements.Single(m => m.MovementType == CustomerAdvanceMovementType.InvoiceApplication);
            movement.SalesInvoiceId.Should().Be(inv.Id);
            movement.EffectiveDate.Should().Be(Today);
            movement.ClientRequestId.Should().Be(inv.AdvanceApplications.Single(a => a.CustomerAdvanceId == advance.Id).Id);
        }
        fx.Advances.Verify(r => r.GetByIdsForUpdateAsync(TenantId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(SalesReturnStatus.Authorized, ElectronicDocumentState.Authorized, true)]
    [InlineData(SalesReturnStatus.Authorized, ElectronicDocumentState.Rejected, false)]
    [InlineData(SalesReturnStatus.Cancelled, ElectronicDocumentState.Authorized, false)]
    public async Task Confirmacion_con_anticipo_por_devolucion_exige_NC_autorizada(
        SalesReturnStatus returnStatus,
        ElectronicDocumentState noteState,
        bool eligible
    )
    {
        var advance = FromReturn(40m);
        var inv = Invoice(40m);
        inv.ReplaceAdvanceApplications([(advance.Id, 40m)], UserId);
        var fx = new Fixture(advance);
        fx.CreditNote(advance, returnStatus, noteState);

        var act = () => fx.Build().ApplyOnConfirmationAsync(inv, Today, BranchId, UserId, CancellationToken.None);

        if (eligible)
        {
            await act.Should().NotThrowAsync();
            advance.AvailableAmount.Should().Be(0m);
        }
        else
        {
            await act.Should().ThrowAsync<DomainRuleViolationException>().WithMessage("*nota de crédito autorizada*");
            advance.AvailableAmount.Should().Be(40m);
        }
        fx.Returns.Verify(r => r.GetCurrentStatusAsync(TenantId, CompanyId, advance.SalesReturnId!.Value, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Confirmacion_rechaza_fecha_de_emision_anterior_al_anticipo_y_cliente_ajeno()
    {
        var late = Direct(50m, date: Today);
        var early = Invoice(20m, issueDate: Today.AddDays(-1));
        early.ReplaceAdvanceApplications([(late.Id, 20m)], UserId);
        var foreign = Direct(50m, customer: Guid.NewGuid());
        var inv = Invoice(20m);
        inv.ReplaceAdvanceApplications([(foreign.Id, 20m)], UserId);
        var fx = new Fixture(late, foreign);

        await fx.Build().Invoking(h => h.ApplyOnConfirmationAsync(early, Today, BranchId, UserId, CancellationToken.None))
            .Should().ThrowAsync<DomainRuleViolationException>().WithMessage("*anterior a la fecha del anticipo*");
        await fx.Build().Invoking(h => h.ApplyOnConfirmationAsync(inv, Today, BranchId, UserId, CancellationToken.None))
            .Should().ThrowAsync<DomainRuleViolationException>().WithMessage("*cliente*");
        late.AvailableAmount.Should().Be(50m);
        foreign.AvailableAmount.Should().Be(50m);
    }

    [Fact]
    public async Task Confirmacion_rechaza_exceso_sobre_el_saldo_bloqueado()
    {
        var advance = Direct(50m);
        var inv = Invoice(80m);
        inv.ReplaceAdvanceApplications([(advance.Id, 60m)], UserId);

        await new Fixture(advance).Build()
            .Invoking(h => h.ApplyOnConfirmationAsync(inv, Today, BranchId, UserId, CancellationToken.None))
            .Should().ThrowAsync<DomainRuleViolationException>().WithMessage("*saldo disponible*");
    }

    [Fact]
    public async Task Anulacion_restituye_cada_aplicacion_sin_exigir_elegibilidad_fiscal()
    {
        var advance = FromReturn(40m);
        var inv = Invoice(40m);
        inv.ReplaceAdvanceApplications([(advance.Id, 40m)], UserId);
        var fx = new Fixture(advance);
        fx.CreditNote(advance, SalesReturnStatus.Authorized, ElectronicDocumentState.Authorized);
        await fx.Build().ApplyOnConfirmationAsync(inv, Today, BranchId, UserId, CancellationToken.None);
        fx.CreditNote(advance, SalesReturnStatus.Cancelled, ElectronicDocumentState.Cancelled);

        await fx.Build().ReverseOnCancellationAsync(inv, "Error de digitación", Today, BranchId, UserId, CancellationToken.None);

        advance.AvailableAmount.Should().Be(40m);
        var reversal = advance.Movements.Single(m => m.MovementType == CustomerAdvanceMovementType.ReversalOfInvoiceApplication);
        reversal.Reason.Should().Be("Error de digitación");
        reversal.Reference.Should().Be(inv.InvoiceNumber);
        // Segunda restitución: la clave determinista del reverso y el vínculo a la aplicación
        // original la rechazan; el saldo no cambia.
        await fx.Build().Invoking(h => h.ReverseOnCancellationAsync(inv, "Otra vez", Today, BranchId, UserId, CancellationToken.None))
            .Should().ThrowAsync<DomainRuleViolationException>();
        advance.AvailableAmount.Should().Be(40m);
    }

    // ── Forma de pago SRI de los anticipos ──────────────────────────────

    [Theory]
    [InlineData(EmissionType.Electronic, "20", true, "20", false)]
    [InlineData(EmissionType.Electronic, null, true, null, true)]
    [InlineData(EmissionType.Electronic, "99", false, null, true)]
    [InlineData(EmissionType.Physical, null, true, null, false)]
    [InlineData(EmissionType.Physical, "20", true, "20", false)]
    public async Task Codigo_SRI_se_exige_solo_a_la_factura_electronica_con_anticipos(
        EmissionType emission,
        string? configured,
        bool active,
        string? expectedCode,
        bool blocked
    )
    {
        var advance = Direct(50m);
        var inv = Invoice(50m, emission);
        inv.ReplaceAdvanceApplications([(advance.Id, 50m)], UserId);
        var fx = new Fixture(advance);
        fx.Configured(configured, active);

        var (code, error) = await fx.Build().ResolveSriPaymentMethodCodeAsync(inv, CancellationToken.None);

        code.Should().Be(expectedCode);
        (error is not null).Should().Be(blocked);
    }

    [Fact]
    public async Task Venta_sin_anticipos_no_consulta_la_configuracion()
    {
        var fx = new Fixture();
        var (code, error) = await fx.Build().ResolveSriPaymentMethodCodeAsync(Invoice(50m), CancellationToken.None);

        code.Should().BeNull();
        error.Should().BeNull();
        fx.Settings.VerifyNoOtherCalls();
    }

    // ── Comprobante electrónico ─────────────────────────────────────────

    private static (SalesInvoice Invoice, Dictionary<Guid, PaymentMethod> Methods, Dictionary<Guid, string> Codes) Authorized(
        decimal total, decimal advance, decimal cash, decimal credit)
    {
        var inv = Invoice(total);
        var methods = new Dictionary<Guid, PaymentMethod>();
        var codes = new Dictionary<Guid, string>();
        var payments = new List<SalesInvoicePayment>();
        void Add(bool financed, decimal amount, string sri)
        {
            var method = PaymentMethod.Create(TenantId, Guid.NewGuid().ToString("N")[..10], "Método", false, financed, 1, UserId);
            methods.Add(method.Id, method);
            var payment = SalesInvoicePayment.Create(inv.Id, TenantId, method.Id, method.Code, method.Name, amount);
            payments.Add(payment);
            codes.Add(payment.Id, sri);
        }
        if (cash > 0) Add(false, cash, "01");
        if (credit > 0) Add(true, credit, "20");
        inv.ReplacePayments(payments, UserId);
        if (credit > 0)
            inv.ReplacePaymentSchedule([(1, inv.IssueDate.AddDays(30), credit, null)], credit);
        inv.ReplaceAdvanceApplications([(Guid.NewGuid(), advance)], UserId);
        inv.Authorize(UserId, cash, advanceSriPaymentMethodCode: "19");
        return (inv, methods, codes);
    }

    [Theory]
    // Cubierta totalmente con anticipos.
    [InlineData(80, 80, 0, 0)]
    // Anticipo + cobro + crédito con plazo.
    [InlineData(200, 50, 30, 120)]
    public void XML_declara_el_anticipo_con_el_codigo_congelado_y_cuadra_con_el_total(
        decimal total, decimal advance, decimal cash, decimal credit)
    {
        var (inv, methods, codes) = Authorized(total, advance, cash, credit);

        var result = SalesElectronicPaymentProjection.Project(inv, methods, codes);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Sum(p => p.Amount).Should().Be(inv.GrandTotal);
        result.Value!.Should().ContainSingle(p => p.PaymentMethodCode == "19" && p.Amount == advance && p.Term == null);
        result.Value!.Where(p => p.Term.HasValue).Sum(p => p.Amount).Should().Be(credit);
        if (cash > 0) result.Value!.Should().ContainSingle(p => p.PaymentMethodCode == "01" && p.Amount == cash);
    }

    [Fact]
    public void XML_sin_codigo_congelado_para_los_anticipos_no_se_emite()
    {
        var (inv, methods, codes) = Authorized(80m, 80m, 0m, 0m);
        typeof(SalesInvoice).GetProperty(nameof(SalesInvoice.AdvanceSriPaymentMethodCode))!.SetValue(inv, null);

        SalesElectronicPaymentProjection.Project(inv, methods, codes).IsSuccess.Should().BeFalse();
    }
}
