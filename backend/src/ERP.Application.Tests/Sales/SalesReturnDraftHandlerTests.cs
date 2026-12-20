using ERP.Application.Common;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.Common;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Entities;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// P0-01 Fase 4 — casos de uso de Draft (Create/Update/Cancel) de <c>SalesReturn</c>. No cubre
/// autorización (fase posterior): ningún test de este archivo invoca
/// <c>SalesReturn.Authorize()</c> a través de un handler, solo lo usa para construir un fixture
/// en estado <c>Authorized</c>/<c>Cancelled</c> y verificar que Draft/Update/Cancel lo rechazan.
/// </summary>
public sealed class SalesReturnDraftHandlerTests
{
    [Theory]
    [InlineData(ElectronicDocumentState.Draft, false)]
    [InlineData(ElectronicDocumentState.Failed, false)]
    [InlineData(ElectronicDocumentState.XmlGenerated, false)]
    [InlineData(ElectronicDocumentState.Signed, true)]
    [InlineData(ElectronicDocumentState.Dispatching, true)]
    [InlineData(ElectronicDocumentState.Sent, true)]
    [InlineData(ElectronicDocumentState.Received, true)]
    [InlineData(ElectronicDocumentState.Authorized, true)]
    [InlineData(ElectronicDocumentState.Rejected, true)]
    [InlineData(ElectronicDocumentState.Cancelled, true)]
    [InlineData(ElectronicDocumentState.AnnulmentPending, true)]
    [InlineData(ElectronicDocumentState.Discarded, false)]
    public async Task ConsumerFinal_create_y_update_validan_estado_electronico_y_cancel_permitido(
        ElectronicDocumentState state, bool blocked)
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto", 2m, 10m));
        typeof(SalesInvoice).GetProperty(nameof(SalesInvoice.Customer))!.SetValue(invoice,
            CustomerSnapshot.Create("Nombre original", "9999999999999", "07"));
        var document = ElectronicDocument.Create(TenantId, CompanyId,
            ElectronicDocumentType.Invoice, "Sales", invoice.Id, UserId);
        typeof(ElectronicDocument).GetProperty(nameof(ElectronicDocument.CurrentState))!.SetValue(document, state);
        var electronic = new Mock<IElectronicDocumentRepository>();
        electronic.Setup(r => r.GetBySourceAsync(TenantId, "Sales", invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(document);
        var draft = BuildDraftReturn(invoice.Id);
        var returns = MockReturnRepo(existing: draft);
        var invoices = MockInvoiceRepo(invoice);
        var inputs = new List<SalesReturnLineInput> { new(lines[0].Id, 1m) };
        var create = new CreateSalesReturnDraftHandler(returns.Object, invoices.Object,
            Tenant(), Company(), Branch(), User(), PrecisionPolicyTestDouble.Mock(), electronic.Object);
        var update = new UpdateSalesReturnDraftHandler(returns.Object, invoices.Object,
            Tenant(), Branch(), User(), PrecisionPolicyTestDouble.Mock(), electronic.Object);

        var created = await create.Handle(new(invoice.Id, "Devolución", inputs), default);
        var updated = await update.Handle(new(draft.Id, inputs), default);
        created.IsSuccess.Should().Be(!blocked);
        updated.IsSuccess.Should().Be(!blocked);
        if (blocked)
        {
            created.Error.Should().Contain("NAC-DGERCGC25-00000014");
            updated.Error.Should().Be(created.Error);
            returns.Verify(r => r.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()), Times.Never);
            returns.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
        var cancel = new CancelSalesReturnDraftHandler(returns.Object, invoices.Object, Tenant(), Branch(), User());
        (await cancel.Handle(new(draft.Id), default)).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(2025, 12, 31, "07", "9999999999999", true)]
    [InlineData(2026, 1, 1, "07", "9999999999999", false)]
    [InlineData(2026, 1, 1, "05", "1710034065", true)]
    [InlineData(2026, 1, 1, "07", "otro", true)]
    public async Task ConsumerFinal_respeta_vigencia_y_snapshot(int year, int month, int day,
        string type, string number, bool allowed)
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto", 2m, 10m));
        typeof(SalesInvoice).GetProperty(nameof(SalesInvoice.Customer))!.SetValue(invoice,
            CustomerSnapshot.Create("Consumidor Final", number, type));
        typeof(SalesInvoice).GetProperty(nameof(SalesInvoice.IssueDate))!.SetValue(invoice, new DateOnly(year, month, day));
        var document = ElectronicDocument.Create(TenantId, CompanyId, ElectronicDocumentType.Invoice, "Sales", invoice.Id, UserId);
        typeof(ElectronicDocument).GetProperty(nameof(ElectronicDocument.CurrentState))!.SetValue(document, ElectronicDocumentState.Authorized);
        var electronic = new Mock<IElectronicDocumentRepository>();
        electronic.Setup(r => r.GetBySourceAsync(TenantId, "Sales", invoice.Id, It.IsAny<CancellationToken>())).ReturnsAsync(document);
        var handler = new CreateSalesReturnDraftHandler(MockReturnRepo().Object, MockInvoiceRepo(invoice).Object,
            Tenant(), Company(), Branch(), User(), PrecisionPolicyTestDouble.Mock(), electronic.Object);
        var result = await handler.Handle(new(invoice.Id, "Devolución", [new(lines[0].Id, 1m)]), default);
        result.IsSuccess.Should().Be(allowed);
    }

    [Theory]
    [InlineData(ElectronicDocumentState.Draft, true, true)]
    [InlineData(ElectronicDocumentState.Failed, true, true)]
    [InlineData(ElectronicDocumentState.XmlGenerated, true, true)]
    [InlineData(ElectronicDocumentState.Signed, true, false)]
    [InlineData(ElectronicDocumentState.Received, true, false)]
    [InlineData(null, true, false)]
    [InlineData(null, false, true)]
    public async Task ConsumerFinal_deadletter_y_ausencia_de_documento(
        ElectronicDocumentState? previous, bool hasDocument, bool allowed)
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto", 2m, 10m));
        typeof(SalesInvoice).GetProperty(nameof(SalesInvoice.Customer))!.SetValue(invoice,
            CustomerSnapshot.Create("Snapshot original", "9999999999999", "07"));
        var document = ElectronicDocument.Create(TenantId, CompanyId, ElectronicDocumentType.Invoice, "Sales", invoice.Id, UserId);
        typeof(ElectronicDocument).GetProperty(nameof(ElectronicDocument.CurrentState))!.SetValue(document, ElectronicDocumentState.DeadLetter);
        typeof(ElectronicDocument).GetProperty(nameof(ElectronicDocument.PreDeadLetterState))!.SetValue(document, previous);
        var electronic = new Mock<IElectronicDocumentRepository>();
        electronic.Setup(r => r.GetBySourceAsync(TenantId, "Sales", invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasDocument ? document : null);
        var handler = new CreateSalesReturnDraftHandler(MockReturnRepo().Object, MockInvoiceRepo(invoice).Object,
            Tenant(), Company(), Branch(), User(), PrecisionPolicyTestDouble.Mock(), electronic.Object);

        var result = await handler.Handle(new(invoice.Id, "Devolución", [new(lines[0].Id, 1m)]), default);
        result.IsSuccess.Should().Be(allowed);
    }

    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid PaymentTermId = Guid.NewGuid();
    private static readonly Guid CashSessionId = Guid.NewGuid();

    // ── Fixtures de dominio ───────────────────────────────────────────

    private static (SalesInvoice Invoice, List<SalesInvoiceDetail> Lines) BuildAuthorizedInvoice(
        params (string Description, decimal Quantity, decimal UnitPrice)[] lineSpecs
    )
    {
        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(
            PaymentTermId,
            "Contado",
            installments: 1,
            daysBetween: 0
        );

        var inv = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            customer,
            invoiceNumber: "001-001-000000001",
            issueDate: new DateOnly(2026, 7, 25),
            createdBy: UserId,
            paymentTerm: paymentTerm,
            cashSessionId: CashSessionId,
            emissionType: EmissionType.Electronic
        );

        var lines = lineSpecs
            .Select(s =>
                SalesInvoiceDetail.Create(
                    inv.Id,
                    TenantId,
                    s.Description,
                    s.Quantity,
                    s.UnitPrice,
                    vatCode: "0",
                    uomCode: "UNIT"
                )
            )
            .ToList();
        // Configuración tributaria explícita (IVA 0 % con el código de la línea): la misma que el
        // cálculo anterior asumía en silencio; el documento la exige para calcular (ADR-053).
        foreach (var l in lines)
            l.ApplyTaxes(l.VatCode, 0m, null, l.IceCode, 0m, null);
        inv.ReplaceLines(lines, SalesTestFiscalScale.Maximum, UserId);

        var total = inv.GrandTotal; // ADR-053 §20: se cobra el total declarado
        var payment = SalesInvoicePayment.Create(
            inv.Id,
            TenantId,
            Guid.NewGuid(),
            "01",
            "Efectivo",
            total
        );
        inv.ReplacePayments(new[] { payment }, UserId);

        inv.Authorize(UserId);
        return (inv, inv.Lines.ToList());
    }

    private static SalesReturn BuildDraftReturn(
        Guid invoiceId,
        string returnNumber = "DEV-000001"
    ) =>
        SalesReturn.CreateDraft(
            TenantId,
            CompanyId,
            invoiceId,
            CustomerId,
            returnNumber,
            "Producto en mal estado",
            UserId
        );

    // ── Mocks ──────────────────────────────────────────────────────────

    private static Mock<ISalesInvoiceRepository> MockInvoiceRepo(SalesInvoice invoice)
    {
        var repo = new Mock<ISalesInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);
        return repo;
    }

    private static Mock<ISalesReturnRepository> MockReturnRepo(
        decimal alreadyReturned = 0m,
        SalesReturn? existing = null
    )
    {
        var repo = new Mock<ISalesReturnRepository>();
        repo.Setup(r =>
                r.GetReturnedBalanceByInvoiceDetailAsync(
                    TenantId,
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new ERP.Domain.Common.FiscalLineBalance(alreadyReturned, 0m, 0m, []));
        if (existing is not null)
            repo.Setup(r => r.GetByIdAsync(TenantId, existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
        return repo;
    }

    private static ICurrentTenant Tenant() => Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId);

    private static ICurrentCompany Company() =>
        Mock.Of<ICurrentCompany>(c => c.CompanyId == CompanyId);

    private static ICurrentBranch Branch() => Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId);

    private static ICurrentUser User() => Mock.Of<ICurrentUser>(u => u.UserId == UserId);

    // ══════════════════════════════ CreateSalesReturnDraft ══════════════════════════════

    [Fact]
    public async Task Create_con_una_linea_crea_el_borrador()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo();

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                invoice.Id,
                "Producto en mal estado",
                new List<SalesReturnLineInput> { new(lines[0].Id, 3m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        result.Value!.Lines.Should().ContainSingle();
        result.Value.Lines[0].Quantity.Should().Be(3m);
        result.Value.Status.Should().Be(SalesReturnStatus.Draft.ToString());
        returnRepo.Verify(
            r => r.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        returnRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_con_multiples_lineas_crea_el_borrador()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(
            ("Producto A", 10m, 5m),
            ("Producto B", 4m, 20m)
        );
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo();

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                invoice.Id,
                "Producto en mal estado",
                new List<SalesReturnLineInput> { new(lines[0].Id, 2m), new(lines[1].Id, 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        result.Value!.Lines.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_rechaza_factura_inexistente()
    {
        var invoiceRepo = new Mock<ISalesInvoiceRepository>();
        invoiceRepo
            .Setup(r => r.GetByIdAsync(TenantId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SalesInvoice?)null);
        var returnRepo = MockReturnRepo();

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                Guid.NewGuid(),
                "Motivo",
                new List<SalesReturnLineInput> { new(Guid.NewGuid(), 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
    }

    [Fact]
    public async Task Create_rechaza_factura_en_borrador()
    {
        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(PaymentTermId, "Contado", 1, 0);
        var invoice = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            customer,
            "DRAFT-TEST",
            new DateOnly(2026, 7, 25),
            UserId,
            paymentTerm,
            CashSessionId,
            emissionType: EmissionType.Electronic
        );
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo();

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                invoice.Id,
                "Motivo",
                new List<SalesReturnLineInput> { new(Guid.NewGuid(), 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("autorizadas");
    }

    [Fact]
    public async Task Create_rechaza_factura_anulada()
    {
        var (invoice, _) = BuildAuthorizedInvoice(("Producto A", 5m, 10m));
        invoice.Cancel("Anulación de prueba", UserId);
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo();

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                invoice.Id,
                "Motivo",
                new List<SalesReturnLineInput> { new(Guid.NewGuid(), 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("autorizadas");
    }

    [Fact]
    public async Task Create_rechaza_cantidad_mayor_al_remanente()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 5m, 10m));
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(alreadyReturned: 3m); // remanente = 5 - 3 = 2

        var handler = new CreateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new CreateSalesReturnDraftCommand(
                invoice.Id,
                "Motivo",
                new List<SalesReturnLineInput> { new(lines[0].Id, 3m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("remanente");
    }

    [Fact]
    public void Validator_rechaza_cantidad_cero_o_negativa()
    {
        var validator = new CreateSalesReturnDraftValidator();
        var cmd = new CreateSalesReturnDraftCommand(
            Guid.NewGuid(),
            "Motivo",
            new List<SalesReturnLineInput> { new(Guid.NewGuid(), 0m) }
        );

        validator.Validate(cmd).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_rechaza_motivo_vacio()
    {
        var validator = new CreateSalesReturnDraftValidator();
        var cmd = new CreateSalesReturnDraftCommand(
            Guid.NewGuid(),
            " ",
            new List<SalesReturnLineInput> { new(Guid.NewGuid(), 1m) }
        );

        validator.Validate(cmd).IsValid.Should().BeFalse();
    }

    // ══════════════════════════════ UpdateSalesReturnDraft ══════════════════════════════

    [Fact]
    public async Task Update_modifica_un_borrador_correctamente()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        salesReturn.AddLine(
            SalesTestReturnLines.Return(salesReturn.Id, TenantId, lines[0], 2m),
            UserId
        );

        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);

        var handler = new UpdateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.Handle(
            new UpdateSalesReturnDraftCommand(
                salesReturn.Id,
                new List<SalesReturnLineInput> { new(lines[0].Id, 4m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        result.Value!.Lines.Should().ContainSingle();
        result.Value.Lines[0].Quantity.Should().Be(4m);
        returnRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_rechaza_devolucion_autorizada()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        salesReturn.AddLine(
            SalesTestReturnLines.Return(salesReturn.Id, TenantId, lines[0], 2m),
            UserId
        );
        salesReturn.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(
                salesReturn.Id,
                TenantId,
                SalesReturnRefundMethod.Cash,
                salesReturn.GrandTotal
            ),
            UserId
        );
        salesReturn.Authorize(UserId);

        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);

        var handler = new UpdateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.HandleWithDomainRules(
            new UpdateSalesReturnDraftCommand(
                salesReturn.Id,
                new List<SalesReturnLineInput> { new(lines[0].Id, 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.DomainRuleViolation);
    }

    [Fact]
    public async Task Update_rechaza_devolucion_cancelada()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        salesReturn.Cancel(UserId);

        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);

        var handler = new UpdateSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

        var result = await handler.HandleWithDomainRules(
            new UpdateSalesReturnDraftCommand(
                salesReturn.Id,
                new List<SalesReturnLineInput> { new(lines[0].Id, 1m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.DomainRuleViolation);
    }

    // ══════════════════════════════ CancelSalesReturnDraft ══════════════════════════════

    [Fact]
    public async Task Cancel_cancela_un_borrador()
    {
        var (invoice, _) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);

        var handler = new CancelSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User()
        );

        var result = await handler.Handle(
            new CancelSalesReturnDraftCommand(salesReturn.Id),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(SalesReturnStatus.Cancelled.ToString());
        returnRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Cancel_rechaza_devolucion_autorizada()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        salesReturn.AddLine(
            SalesTestReturnLines.Return(salesReturn.Id, TenantId, lines[0], 2m),
            UserId
        );
        salesReturn.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(
                salesReturn.Id,
                TenantId,
                SalesReturnRefundMethod.Cash,
                salesReturn.GrandTotal
            ),
            UserId
        );
        salesReturn.Authorize(UserId);

        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);
        var handler = new CancelSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User()
        );

        var result = await handler.HandleWithDomainRules(
            new CancelSalesReturnDraftCommand(salesReturn.Id),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.DomainRuleViolation);
    }

    [Fact]
    public async Task Cancel_rechaza_devolucion_ya_cancelada()
    {
        var (invoice, _) = BuildAuthorizedInvoice(("Producto A", 10m, 5m));
        var salesReturn = BuildDraftReturn(invoice.Id);
        salesReturn.Cancel(UserId);

        var invoiceRepo = MockInvoiceRepo(invoice);
        var returnRepo = MockReturnRepo(existing: salesReturn);
        var handler = new CancelSalesReturnDraftHandler(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Branch(),
            User()
        );

        var result = await handler.HandleWithDomainRules(
            new CancelSalesReturnDraftCommand(salesReturn.Id),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.DomainRuleViolation);
    }

    // ══════════════════════════════ ADR-053 §15 — saldo pendiente ══════════════════════════════

    private CreateSalesReturnDraftHandler CreateHandler(
        Mock<ISalesReturnRepository> returnRepo,
        Mock<ISalesInvoiceRepository> invoiceRepo
    ) =>
        new(
            returnRepo.Object,
            invoiceRepo.Object,
            Tenant(),
            Company(),
            Branch(),
            User(),
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>()
        );

    [Fact]
    public async Task Create_asigna_los_importes_desde_el_saldo_pendiente_de_devoluciones_autorizadas()
    {
        // Factura 0.333333 × 3 → base 1.00; ya devuelta 1 u con base 0.33 → pendiente 2 u / 0.67.
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 3m, 0.333333m));
        var returnRepo = new Mock<ISalesReturnRepository>();
        returnRepo
            .Setup(r =>
                r.GetReturnedBalanceByInvoiceDetailAsync(TenantId, lines[0].Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new ERP.Domain.Common.FiscalLineBalance(
                    1m,
                    0m,
                    0.33m,
                    [new ERP.Domain.Common.FiscalTaxBalance("2", "0", 0m)]
                )
            );

        var result = await CreateHandler(returnRepo, MockInvoiceRepo(invoice))
            .Handle(
                new CreateSalesReturnDraftCommand(
                    invoice.Id,
                    "Producto en mal estado",
                    new List<SalesReturnLineInput> { new(lines[0].Id, 1m) }
                ),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = result.Value!.Lines.Single();
        line.TaxableBase.Should().Be(0.34m, "r2(0.67 × 1 / 2) = 0.34");
        line.LineSubtotal.Should().Be(0.34m);
        line.UnitPrice.Should().Be(0.333333m);
    }

    [Fact]
    public async Task Create_con_la_misma_linea_repetida_acumula_lo_asignado_en_el_documento()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 3m, 0.333333m));

        var result = await CreateHandler(MockReturnRepo(), MockInvoiceRepo(invoice))
            .Handle(
                new CreateSalesReturnDraftCommand(
                    invoice.Id,
                    "Producto en mal estado",
                    new List<SalesReturnLineInput> { new(lines[0].Id, 1m), new(lines[0].Id, 2m) }
                ),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Lines.Select(l => l.TaxableBase).Should().Equal(0.33m, 0.67m);
        result.Value.GrandTotal.Should().Be(1.00m);
    }

    [Fact]
    public async Task Create_con_la_misma_linea_repetida_rechaza_exceder_la_cantidad_original()
    {
        var (invoice, lines) = BuildAuthorizedInvoice(("Producto A", 3m, 0.333333m));

        var result = await CreateHandler(MockReturnRepo(), MockInvoiceRepo(invoice))
            .Handle(
                new CreateSalesReturnDraftCommand(
                    invoice.Id,
                    "Producto en mal estado",
                    new List<SalesReturnLineInput> { new(lines[0].Id, 2m), new(lines[0].Id, 2m) }
                ),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("excede el remanente devolvible");
    }
}
