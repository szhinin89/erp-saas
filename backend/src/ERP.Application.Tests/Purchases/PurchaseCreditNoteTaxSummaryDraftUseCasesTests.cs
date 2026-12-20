using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Application.Modules.Purchases.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Payables.Enums;
using ERP.Domain.Modules.Payables.Interfaces;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.Purchases.Interfaces;
using ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Purchases;

/// <summary>
/// FLOW-READY-02C-R1.2 — CreateDraftPurchaseCreditNoteHandler/UpdatePurchaseCreditNoteDraftHandler:
/// flujo principal de Discount por resumen fiscal de compra (<c>PurchaseCreditNoteTaxSummary</c>).
/// Nunca acepta VatCode/VatRate/IceCode/IceRate del cliente — siempre heredados del
/// <c>PurchaseInvoiceTaxSummary</c> real; recalcula IceAmount/VatAmount server-side; bloquea si la
/// base excede la disponible (base de compra − ya acreditado por NC Discount no canceladas).
/// </summary>
public sealed class PurchaseCreditNoteTaxSummaryDraftUseCasesTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid SupplierId = Guid.NewGuid();
    private static readonly Guid PaymentTermId = Guid.NewGuid();
    private static readonly Guid WarehouseId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();

    private sealed record Fixture(PurchaseInvoice Invoice, AccountsPayable Payable);

    private static Fixture BuildFixture(
        decimal unitPrice = 1000m,
        decimal vatRate = 15m,
        string vatCode = "10"
    )
    {
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            $"001-001-{Random.Shared.Next(100000000, 999999999)}",
            DateOnly.FromDateTime(DateTime.UtcNow),
            UserId,
            PaymentTermId,
            "Contado",
            1,
            30,
            globalWarehouseId: WarehouseId
        );
        var line = PurchaseInvoiceDetail.Create(
            invoice.Id,
            TenantId,
            "Producto 1",
            quantity: 1,
            unitPrice: unitPrice,
            vatCode: vatCode,
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        invoice.ReplaceLines(new[] { line }, UserId);
        line.ApplyTaxes(vatCode, vatRate, "IVA 15%", null, 0m, null);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));

        var payable = AccountsPayable.CreateFromOrigin(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            AccountsPayableOriginType.PurchaseInvoice,
            invoice.Id,
            "01",
            "001-001-000000001",
            invoice.IssueDate,
            invoice.IssueDate,
            UserId
        );
        payable.AddInstallment(1, invoice.IssueDate.AddDays(30), invoice.GrandTotal);

        return new Fixture(invoice, payable);
    }

    private sealed class Mocks
    {
        public Mock<IPurchaseCreditNoteRepository> CreditNoteRepo { get; } = new();
        public Mock<IPurchaseInvoiceRepository> InvoiceRepo { get; } = new();
        public Mock<IAccountsPayableRepository> PayableRepo { get; } = new();
        public Mock<IPurchaseReceptionDocumentRepository> ReceptionRepo { get; } = new();
        public Mock<IDatabaseExceptionTranslator> DbEx { get; } = new();

        public Mocks(Fixture f, IReadOnlyDictionary<Guid, decimal>? creditedBySourceId = null)
        {
            InvoiceRepo
                .Setup(r => r.GetByIdAsync(TenantId, f.Invoice.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(f.Invoice);
            PayableRepo
                .Setup(r =>
                    r.GetByOriginAsync(
                        TenantId,
                        CompanyId,
                        AccountsPayableOriginType.PurchaseInvoice,
                        f.Invoice.Id,
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(f.Payable);
            CreditNoteRepo
                .Setup(r =>
                    r.GetByCreateClientRequestIdAsync(
                        TenantId,
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync((PurchaseCreditNote?)null);
            CreditNoteRepo
                .Setup(r =>
                    r.ExistsByAccessKeyAsync(
                        TenantId,
                        It.IsAny<string>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(false);
            CreditNoteRepo
                .Setup(r =>
                    r.ExistsBySupplierAndCreditNoteNumberAsync(
                        TenantId,
                        CompanyId,
                        It.IsAny<Guid>(),
                        It.IsAny<string>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(false);
            CreditNoteRepo
                .Setup(r =>
                    r.ExistsByReceptionDocumentIdAsync(
                        TenantId,
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(false);
            CreditNoteRepo
                .Setup(r =>
                    r.GetCreditedTaxableBaseByPurchaseTaxSummaryIdsAsync(
                        TenantId,
                        It.IsAny<IReadOnlyCollection<Guid>>(),
                        It.IsAny<Guid?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(creditedBySourceId ?? new Dictionary<Guid, decimal>());
        }

        public CreateDraftPurchaseCreditNoteHandler BuildCreateHandler() =>
            new(
                CreditNoteRepo.Object,
                InvoiceRepo.Object,
                PayableRepo.Object,
                ReceptionRepo.Object,
                DbEx.Object,
                FixedTenant(),
                FixedCompany(),
                FixedBranch(),
                FixedUser(),
                PrecisionPolicyTestDouble.Mock()
            );
    }

    private static ICurrentTenant FixedTenant()
    {
        var m = new Mock<ICurrentTenant>();
        m.SetupGet(x => x.TenantId).Returns(TenantId);
        return m.Object;
    }

    private static ICurrentCompany FixedCompany()
    {
        var m = new Mock<ICurrentCompany>();
        m.SetupGet(x => x.CompanyId).Returns(CompanyId);
        m.SetupGet(x => x.HasCompanyContext).Returns(true);
        return m.Object;
    }

    private static ICurrentBranch FixedBranch()
    {
        var m = new Mock<ICurrentBranch>();
        m.SetupGet(x => x.BranchId).Returns(BranchId);
        return m.Object;
    }

    private static ICurrentUser FixedUser()
    {
        var m = new Mock<ICurrentUser>();
        m.SetupGet(x => x.UserId).Returns(UserId);
        return m.Object;
    }

    [Fact]
    public async Task CreateDraft_Discount_con_TaxSummaryLines_crea_resumenes_desde_invoice_tax_summaries()
    {
        var f = BuildFixture();
        var source = f.Invoice.TaxSummaries.Single();
        var m = new Mocks(f);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000020",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento por volumen",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 200m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue($"Error: {result.Error}");
        result.Value!.TaxSummaries.Should().ContainSingle();
        var dtoSummary = result.Value.TaxSummaries.Single();
        dtoSummary.SourcePurchaseInvoiceTaxSummaryId.Should().Be(source.Id);
        dtoSummary.VatCode.Should().Be(source.VatCode);
        dtoSummary.VatRate.Should().Be(source.VatRate);
        dtoSummary.TaxableBase.Should().Be(200m);
        dtoSummary.VatAmount.Should().Be(30m); // 200 * 15%
        dtoSummary.TotalAmount.Should().Be(230m);
    }

    // ── TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Subfase 5D-2) ─────────────────

    private static Fixture BuildFixtureWithIrbpnr(
        decimal unitPrice = 1000m,
        decimal vatRate = 15m,
        string vatCode = "10",
        string irbpnrCode = "5001",
        decimal irbpnrRate = 0.02m,
        decimal irbpnrAmount = 1.00m
    )
    {
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            $"001-001-{Random.Shared.Next(100000000, 999999999)}",
            DateOnly.FromDateTime(DateTime.UtcNow),
            UserId,
            PaymentTermId,
            "Contado",
            1,
            30,
            globalWarehouseId: WarehouseId
        );
        var line = PurchaseInvoiceDetail.Create(
            invoice.Id,
            TenantId,
            "Producto con IRBPNR",
            quantity: 1,
            unitPrice: unitPrice,
            vatCode: vatCode,
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        invoice.ReplaceLines(new[] { line }, UserId);
        // ReplaceTaxes ANTES de ApplyTaxes (mismo orden que ReceptionTaxHelper en producción) —
        // ApplyTaxes solo re-sincroniza IVA/ICE, nunca toca IRBPNR ya presente.
        line.ReplaceTaxes([
            ERP.Domain.Modules.Purchases.Entities.PurchaseInvoiceDetailTax.Create(
                line.Id,
                TenantId,
                "5",
                irbpnrCode,
                "IRBPNR",
                irbpnrRate,
                ERP.Domain.Modules.SriCatalogs.Enums.SriTaxCalculationType.Specific,
                line.TaxableBase,
                irbpnrAmount,
                ERP.Domain.Modules.Purchases.Enums.PurchaseTaxSource.Xml
            ),
        ]);
        line.ApplyTaxes(vatCode, vatRate, "IVA 15%", null, 0m, null);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));

        var payable = AccountsPayable.CreateFromOrigin(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            AccountsPayableOriginType.PurchaseInvoice,
            invoice.Id,
            "01",
            "001-001-000000002",
            invoice.IssueDate,
            invoice.IssueDate,
            UserId
        );
        payable.AddInstallment(1, invoice.IssueDate.AddDays(30), invoice.GrandTotal);

        return new Fixture(invoice, payable);
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_propaga_IRBPNR_prorrateado_desde_el_resumen_fiscal_original()
    {
        var f = BuildFixtureWithIrbpnr(unitPrice: 1000m, irbpnrAmount: 1.00m);
        var source = f.Invoice.TaxSummaries.Single();
        source.IrbpnrAmount.Should().Be(1.00m); // precondición: la factura sí tiene IRBPNR agregado
        var m = new Mocks(f);
        PurchaseCreditNote? captured = null;
        m.CreditNoteRepo.Setup(r =>
                r.AddAsync(It.IsAny<PurchaseCreditNote>(), It.IsAny<CancellationToken>())
            )
            .Callback<PurchaseCreditNote, CancellationToken>((cn, _) => captured = cn)
            .Returns(Task.CompletedTask);
        var handler = m.BuildCreateHandler();

        // Crédito parcial: 300 de los 1000 de TaxableBase → fracción 0.3 sobre IRBPNR también.
        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000021",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento parcial con IRBPNR",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 300m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue($"Error: {result.Error}");
        captured.Should().NotBeNull();
        var summary = captured!.TaxSummaries.Single();
        summary.IrbpnrCode.Should().Be("5001");
        summary.IrbpnrAmount.Should().Be(0.30m); // fracción 300/1000 = 0.3 sobre 1.00
        captured.IrbpnrAmount.Should().Be(0.30m);
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_sin_IRBPNR_en_la_factura_no_genera_IRBPNR_falso()
    {
        var f = BuildFixture(); // sin IRBPNR
        var source = f.Invoice.TaxSummaries.Single();
        var m = new Mocks(f);
        PurchaseCreditNote? captured = null;
        m.CreditNoteRepo.Setup(r =>
                r.AddAsync(It.IsAny<PurchaseCreditNote>(), It.IsAny<CancellationToken>())
            )
            .Callback<PurchaseCreditNote, CancellationToken>((cn, _) => captured = cn)
            .Returns(Task.CompletedTask);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000022",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento sin IRBPNR",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 200m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue($"Error: {result.Error}");
        var summary = captured!.TaxSummaries.Single();
        summary.IrbpnrCode.Should().BeNull();
        summary.IrbpnrAmount.Should().Be(0m);
    }

    [Fact]
    public void CreateDraftPurchaseCreditNoteHandler_no_depende_de_IItemRepository()
    {
        // TAX-LINE-SSOT-ICE-IRBPNR-01 (Subfase 5D-2, regla 6/7) — el flujo de NC de compra nunca
        // consulta la configuración tributaria ACTUAL del ítem: todo el snapshot fiscal viene de
        // PurchaseInvoiceTaxSummary (ya congelado en Confirm). Si el ítem cambia después de la
        // compra, la NC no puede verse afectada porque estructuralmente no puede leer Item.
        var ctor = typeof(CreateDraftPurchaseCreditNoteHandler).GetConstructors().Single();
        ctor.GetParameters()
            .Should()
            .NotContain(
                p => p.ParameterType.Name.Contains("ItemRepository"),
                "la NC de compra debe conservar el snapshot fiscal original aunque el ítem cambie después"
            );
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_ICE_e_IRBPNR_combinados_revierten_los_tres_impuestos()
    {
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            $"001-001-{Random.Shared.Next(100000000, 999999999)}",
            DateOnly.FromDateTime(DateTime.UtcNow),
            UserId,
            PaymentTermId,
            "Contado",
            1,
            30,
            globalWarehouseId: WarehouseId
        );
        var line = PurchaseInvoiceDetail.Create(
            invoice.Id,
            TenantId,
            "Producto con ICE e IRBPNR",
            quantity: 1,
            unitPrice: 1000m,
            vatCode: "10",
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        invoice.ReplaceLines(new[] { line }, UserId);
        line.ReplaceTaxes([
            ERP.Domain.Modules.Purchases.Entities.PurchaseInvoiceDetailTax.Create(
                line.Id,
                TenantId,
                "5",
                "5001",
                "IRBPNR",
                0.02m,
                ERP.Domain.Modules.SriCatalogs.Enums.SriTaxCalculationType.Specific,
                line.TaxableBase,
                1.00m,
                ERP.Domain.Modules.Purchases.Enums.PurchaseTaxSource.Xml
            ),
        ]);
        line.ApplyTaxes("10", 15m, "IVA 15%", "3023", 10m, "ICE 10%");
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));

        var payable = AccountsPayable.CreateFromOrigin(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            AccountsPayableOriginType.PurchaseInvoice,
            invoice.Id,
            "01",
            "001-001-000000003",
            invoice.IssueDate,
            invoice.IssueDate,
            UserId
        );
        payable.AddInstallment(1, invoice.IssueDate.AddDays(30), invoice.GrandTotal);

        var f = new Fixture(invoice, payable);
        var source = f.Invoice.TaxSummaries.Single();
        var m = new Mocks(f);
        PurchaseCreditNote? captured = null;
        m.CreditNoteRepo.Setup(r =>
                r.AddAsync(It.IsAny<PurchaseCreditNote>(), It.IsAny<CancellationToken>())
            )
            .Callback<PurchaseCreditNote, CancellationToken>((cn, _) => captured = cn)
            .Returns(Task.CompletedTask);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000023",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento total con ICE e IRBPNR",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, source.TaxableBase) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue($"Error: {result.Error}");
        var summary = captured!.TaxSummaries.Single();
        summary.IceAmount.Should().Be(source.IceAmount);
        summary.VatAmount.Should().Be(source.VatAmount);
        summary.IrbpnrAmount.Should().Be(source.IrbpnrAmount);
        summary.IceAmount.Should().BeGreaterThan(0m);
        summary.IrbpnrAmount.Should().BeGreaterThan(0m);
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_rechaza_source_que_no_pertenece_a_la_factura()
    {
        var f = BuildFixture();
        var m = new Mocks(f);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000021",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(Guid.NewGuid(), 100m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("no pertenece a la factura afectada");
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_rechaza_base_que_excede_la_disponible()
    {
        var f = BuildFixture(unitPrice: 100m);
        var source = f.Invoice.TaxSummaries.Single(); // TaxableBase = 100
        var m = new Mocks(f);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000022",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 150m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("excede la base disponible");
    }

    [Fact]
    public async Task CreateDraft_TaxSummaryLines_descuenta_lo_ya_acreditado_por_otras_NC_no_canceladas()
    {
        var f = BuildFixture(unitPrice: 100m);
        var source = f.Invoice.TaxSummaries.Single(); // TaxableBase = 100
        var credited = new Dictionary<Guid, decimal> { [source.Id] = 60m }; // disponible = 40
        var m = new Mocks(f, credited);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Discount,
                "001-001-000000023",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Descuento",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 50m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("excede la base disponible");
    }

    [Fact]
    public async Task CreateDraft_Return_con_TaxSummaryLines_es_rechazado()
    {
        var f = BuildFixture();
        var source = f.Invoice.TaxSummaries.Single();
        var m = new Mocks(f);
        var handler = m.BuildCreateHandler();

        var result = await handler.Handle(
            new CreateDraftPurchaseCreditNoteCommand(
                Guid.NewGuid(),
                f.Invoice.Id,
                null,
                PurchaseCreditNoteApplicationType.Return,
                "001-001-000000024",
                null,
                null,
                null,
                DateOnly.FromDateTime(DateTime.UtcNow),
                "Devolución",
                Array.Empty<PurchaseCreditNoteDraftLineInput>(),
                new[] { new PurchaseCreditNoteTaxSummaryLineInput(source.Id, 50m) }
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Devolución");
    }
}
