using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Accounting.Posting;
using ERP.Application.Modules.Purchases.UseCases;
using ERP.Application.Tests.Common;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Payables.Enums;
using ERP.Domain.Modules.Payables.Interfaces;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.Purchases.Interfaces;
using ERP.Domain.Modules.Retentions.Entities;
using ERP.Domain.Modules.Retentions.Enums;
using ERP.Domain.Modules.Retentions.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Purchases;

/// <summary>
/// P0-02 Fase 6 — <c>AuthorizePurchaseReturnHandler</c>: autorización feliz (impaga/parcial/
/// totalmente pagada), rechazos PR-005/PR-006, cálculo exacto de <c>CostVarianceTotal</c> (ejemplo
/// (g) de §11.3), herencia de <c>BranchId</c> en <c>SupplierCredit</c>, e idempotencia (§16.2).
/// </summary>
public sealed class AuthorizePurchaseReturnHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid SupplierId = Guid.NewGuid();
    private static readonly Guid WarehouseId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly Guid PaymentTermId = Guid.NewGuid();

    private sealed record Fixture(
        PurchaseInvoice Invoice,
        PurchaseInvoiceDetail Line,
        AccountsPayable Payable,
        PurchaseReturn Return
    );

    private static Fixture BuildFixture(
        decimal quantity = 10,
        decimal unitPrice = 100m,
        decimal vatRate = 12m,
        decimal landedUnitCost = 100m,
        decimal paidAmount = 0m,
        decimal returnQuantity = 3m,
        decimal conversionFactor = 1m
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
            "001-001-000000001",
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
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: "10",
            uomCode: conversionFactor == 1m ? "UNIT" : "CAJA",
            itemId: ItemId,
            warehouseId: WarehouseId,
            conversionFactor: conversionFactor,
            baseUomCode: "UNIT"
        );
        line.ApplyTaxes("10", vatRate, "IVA", null, 0m, null);
        invoice.ReplaceLines(new[] { line }, UserId);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));
        var confirmedLine = invoice.Lines.Single();

        // LandedUnitCost se congela en Confirm() vía FreezeCosts() a partir de UnitPrice (sin
        // flete/otros costos distribuidos en este fixture) — para simular el ejemplo (g) de §11.3
        // (LandedUnitCost=115 > UnitPrice=100), el caller ajusta manualmente si lo necesita.
        _ = landedUnitCost;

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
        payable.AddInstallment(
            1,
            invoice.IssueDate.AddDays(30),
            invoice.ConfirmedGrandTotal ?? confirmedLine.TaxInclusiveTotal
        );
        if (paidAmount > 0)
            payable.RegisterPayment(paidAmount, UserId);

        var purchaseReturn = PurchaseReturn.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            invoice.Id,
            SupplierId,
            "Producto en mal estado",
            new[]
            {
                new PurchaseReturn.DraftLineInput(
                    confirmedLine.Id,
                    ItemId,
                    returnQuantity,
                    WarehouseId
                ),
            },
            UserId,
            Guid.NewGuid(),
            "create-hash"
        );

        return new Fixture(invoice, confirmedLine, payable, purchaseReturn);
    }

    private sealed class Mocks
    {
        public Mock<IPurchaseCreditNoteRepository> CreditNoteRepo { get; } = new();
        public Mock<ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces.IPurchaseReceptionDocumentRepository> ReceptionRepo { get; } =
            new();
        public Mock<IPurchaseReturnRepository> ReturnRepo { get; } = new();
        public Mock<IPurchaseInvoiceRepository> InvoiceRepo { get; } = new();
        public Mock<IAccountsPayableRepository> PayableRepo { get; } = new();
        public Mock<IRetentionDocumentRepository> RetentionRepo { get; } = new();
        public Mock<IPurchaseReturnSequenceRepository> SequenceRepo { get; } = new();
        public Mock<IStockRepository> StockRepo { get; } = new();

        /// <summary>Promedio ponderado vigente simulado del Kardex (PURCHASE-RETURN-COST-FIX-01).</summary>
        public decimal KardexAverageCost { get; set; } = 100m;
        public List<(decimal Quantity, string UomCode, decimal? UnitCost)> AppendedMovements { get; } = new();
        public Mock<ISupplierCreditRepository> CreditRepo { get; } = new();
        public Mock<IUnitOfWork> Uow { get; } = new();
        public Mock<IDatabaseExceptionTranslator> DbEx { get; } = new();
        public Mock<IPostingEngine> PostingEngine { get; } = new();
        public List<Guid> AppendedItemWarehouses { get; } = new();

        public Mocks(Fixture f, decimal availableStock = 1000m, string? returnNumber = "00000001")
        {
            ReturnRepo
                .Setup(r =>
                    r.GetPurchaseInvoiceIdAsync(
                        TenantId,
                        f.Return.Id,
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(f.Invoice.Id);
            ReturnRepo
                .Setup(r => r.GetByIdAsync(TenantId, f.Return.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(f.Return);
            ReturnRepo
                .Setup(r =>
                    r.GetReturnedQuantitiesByInvoiceDetailIdsAsync(
                        TenantId,
                        It.IsAny<IReadOnlyCollection<Guid>>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(new Dictionary<Guid, decimal>());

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
            RetentionRepo
                .Setup(r =>
                    r.GetBySourceAsync(
                        TenantId,
                        CompanyId,
                        RetentionSourceDocumentType.PurchaseInvoice,
                        f.Invoice.Id,
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync((RetentionDocument?)null);

            if (returnNumber is not null)
                SequenceRepo
                    .Setup(r =>
                        r.CaptureNextAsync(TenantId, CompanyId, It.IsAny<CancellationToken>())
                    )
                    .ReturnsAsync(returnNumber);

            StockRepo
                .Setup(s =>
                    s.GetStockAsync(TenantId, WarehouseId, ItemId, It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(
                    CurrentStock
                        .Create(TenantId, ItemId, WarehouseId, UserId, CompanyId)
                        .Also(cs => cs.ApplyMovement(availableStock, UserId, 1m))
                );
            StockRepo
                .Setup(s =>
                    s.AppendMovementAsync(
                        TenantId,
                        CompanyId,
                        It.IsAny<Guid>(),
                        It.IsAny<Guid>(),
                        StockMovementType.PurchaseReturn,
                        It.IsAny<decimal>(),
                        It.IsAny<string>(),
                        It.IsAny<DateOnly>(),
                        It.IsAny<string>(),
                        It.IsAny<Guid>(),
                        "PurchaseReturn",
                        UserId,
                        It.IsAny<decimal?>(),
                        null,
                        null,
                        It.IsAny<CancellationToken>(),
                        It.IsAny<Guid?>()
                    )
                )
                .Returns(
                    (IInvocation invocation) =>
                    {
                        var args = invocation.Arguments;
                        var tid = (Guid)args[0]!;
                        var cid = (Guid)args[1]!;
                        var productId = (Guid)args[2]!;
                        var warehouseId = (Guid)args[3]!;
                        var type = (StockMovementType)args[4]!;
                        var qty = (decimal)args[5]!;
                        var uom = (string)args[6]!;
                        var date = (DateOnly)args[7]!;
                        var reference = (string?)args[8];
                        var sourceDocId = (Guid?)args[9];
                        var sourceDocType = (string?)args[10];
                        var actorId = (Guid)args[11]!;
                        var unitCost = (decimal?)args[12];
                        var lotId = (Guid?)args[13];
                        var serialId = (Guid?)args[14];
                        var sourceDocLineId = (Guid?)args[16];

                        AppendedItemWarehouses.Add(warehouseId);
                        AppendedMovements.Add((qty, uom, unitCost));

                        return Task.FromResult(
                            StockMovement.Create(
                                tid,
                                BranchId,
                                productId,
                                warehouseId,
                                type,
                                qty,
                                uom,
                                0m,
                                1,
                                0m,
                                0m,
                                date,
                                reference,
                                sourceDocId,
                                sourceDocType,
                                actorId,
                                cid,
                                unitCost,
                                lotId,
                                serialId,
                                sourceDocLineId,
                                valuationUnitCost: unitCost ?? KardexAverageCost
                            )
                        );
                    }
                );

            Uow.SetupGet(u => u.HasActiveTransaction).Returns(true);
            PostingEngine
                .Setup(p =>
                    p.IsAmountKindConfiguredAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<Guid>(),
                        It.IsAny<string>(),
                        It.IsAny<string>(),
                        It.IsAny<PostingAmountKind>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(true);
        }

        public AuthorizePurchaseReturnHandler BuildHandler(ICurrentUser? user = null)
        {
            var t = new Mock<ICurrentTenant>();
            t.SetupGet(x => x.TenantId).Returns(TenantId);
            var b = new Mock<ICurrentBranch>();
            b.SetupGet(x => x.BranchId).Returns(BranchId);
            var u = new Mock<ICurrentUser>();
            u.SetupGet(x => x.UserId).Returns(UserId);
            var companyClock = new Mock<ICompanyClock>();
            companyClock
                .Setup(c =>
                    c.TodayAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(new DateOnly(2026, 9, 17));

            return new AuthorizePurchaseReturnHandler(
                ReturnRepo.Object,
                InvoiceRepo.Object,
                PayableRepo.Object,
                RetentionRepo.Object,
                SequenceRepo.Object,
                StockRepo.Object,
                CreditRepo.Object,
                Uow.Object,
                DbEx.Object,
                t.Object,
                b.Object,
                user ?? u.Object,
                companyClock.Object,
                PrecisionPolicyTestDouble.Mock(),
                CreditNoteRepo.Object,
                ReceptionRepo.Object
            );
        }
    }

    // ── Autorización feliz ────────────────────────────────────────────────

    [Fact]
    public async Task Editing_and_cancelling_linked_return_keeps_the_fiscal_note_in_sync()
    {
        var f = BuildFixture();
        var m = new Mocks(f);
        var note = PurchaseCreditNote.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            f.Invoice.Id,
            null,
            PurchaseCreditNoteApplicationType.Return,
            "001-001-000000099",
            null,
            null,
            null,
            f.Invoice.IssueDate,
            "Devolucion",
            [new("Producto 1", 300m, "10", 12m, 36m, f.Line.Id, 3m)],
            [],
            UserId,
            Guid.NewGuid(),
            "hash"
        );
        note.LinkPurchaseReturn(f.Return.Id, UserId);
        m.CreditNoteRepo.Setup(r =>
                r.GetByLinkedPurchaseReturnIdAsync(
                    TenantId,
                    f.Return.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(note);
        var tenant = Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId);
        var user = Mock.Of<ICurrentUser>(u => u.UserId == UserId);
        var update = new UpdatePurchaseReturnDraftHandler(
            m.ReturnRepo.Object,
            m.InvoiceRepo.Object,
            tenant,
            user,
            PrecisionPolicyTestDouble.Mock(),
            m.CreditNoteRepo.Object,
            m.ReceptionRepo.Object
        );
        var result = await update.Handle(
            new(f.Return.Id, "Cantidad corregida", [new(f.Line.Id, 2m)]),
            CancellationToken.None
        );
        result.IsSuccess.Should().BeTrue();
        note.TotalAmount.Should().Be(224m);
        note.Lines.Single().Quantity.Should().Be(2m);
        f.Return.Lines.Single().Quantity.Should().Be(2m);
        var cancel = new CancelPurchaseReturnDraftHandler(
            m.ReturnRepo.Object,
            tenant,
            user,
            m.CreditNoteRepo.Object
        );
        var cancelled = await cancel.Handle(
            new(f.Return.Id, Guid.NewGuid(), "Cancelada"),
            CancellationToken.None
        );
        cancelled.IsSuccess.Should().BeTrue();
        note.Status.Should().Be(PurchaseCreditNoteStatus.Cancelled);
        note.DomainEvents.Should()
            .NotContain(e =>
                e is ERP.Domain.Modules.Purchases.Events.PurchaseCreditNoteCancelledEvent
            );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Linked_credit_note_authorizes_inventory_payable_accounting_event_and_reception(
        bool xmlMismatch
    )
    {
        var f = BuildFixture();
        var m = new Mocks(f);
        var doc =
            ERP.Domain.Modules.Purchases.PurchaseReception.Entities.PurchaseReceptionDocument.Create(
                TenantId,
                CompanyId,
                BranchId,
                ERP.Domain
                    .Modules
                    .Purchases
                    .PurchaseReception
                    .Enums
                    .PurchaseReceptionSourceDocType
                    .CreditNote,
                "1234567890001",
                "Proveedor",
                SupplierId,
                "AK-TEST",
                "001-001-000000099",
                f.Invoice.IssueDate,
                DateTime.UtcNow,
                300m,
                36m,
                xmlMismatch ? 400m : 336m,
                UserId
            );
        doc.MarkVerified(UserId);
        var note = PurchaseCreditNote.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            f.Invoice.Id,
            doc.Id,
            PurchaseCreditNoteApplicationType.Return,
            doc.InvoiceNumber,
            doc.AccessKey,
            null,
            null,
            f.Invoice.IssueDate,
            "Devolucion",
            [new("Producto 1", 300m, "10", 12m, 36m, f.Line.Id, 3m)],
            [],
            UserId,
            Guid.NewGuid(),
            "hash"
        );
        note.LinkPurchaseReturn(f.Return.Id, UserId);
        m.CreditNoteRepo.Setup(r =>
                r.GetByLinkedPurchaseReturnIdAsync(
                    TenantId,
                    f.Return.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(note);
        m.ReceptionRepo.Setup(r => r.GetByIdAsync(TenantId, doc.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doc);
        var before = f.Payable.OutstandingAmount;
        var command = new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid());
        var result = await m.BuildHandler().HandleWithDomainRules(command, CancellationToken.None);
        result.IsSuccess.Should().Be(!xmlMismatch);
        if (xmlMismatch)
        {
            f.Payable.OutstandingAmount.Should().Be(before);
            m.AppendedItemWarehouses.Should().BeEmpty();
            m.Uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            return;
        }
        note.Status.Should().Be(PurchaseCreditNoteStatus.Authorized);
        f.Return.FiscalStatus.Should().Be(PurchaseReturnFiscalStatus.SupplierCreditNoteRegistered);
        doc.Status.Should()
            .Be(
                ERP.Domain
                    .Modules
                    .Purchases
                    .PurchaseReception
                    .Enums
                    .PurchaseReceptionDocumentStatus
                    .Processed
            );
        doc.PurchaseId.Should().Be(f.Invoice.Id);
        f.Payable.OutstandingAmount.Should().Be(before - 336m);
        m.AppendedItemWarehouses.Should().HaveCount(1);
        f.Return.DomainEvents.Should()
            .ContainSingle(e =>
                e is ERP.Domain.Modules.Purchases.Events.PurchaseReturnAuthorizedEvent
            );
        note.DomainEvents.Should()
            .NotContain(e =>
                e is ERP.Domain.Modules.Purchases.Events.PurchaseCreditNoteAuthorizedEvent
            );
        var retry = await m.BuildHandler().HandleWithDomainRules(command, CancellationToken.None);
        retry.IsSuccess.Should().BeTrue();
        m.AppendedItemWarehouses.Should().HaveCount(1);
        f.Payable.OutstandingAmount.Should().Be(before - 336m);
    }

    [Fact]
    public async Task Linked_credit_note_revalidates_prior_returns_before_any_inventory_movement()
    {
        var f = BuildFixture();
        var m = new Mocks(f);
        m.ReturnRepo.Setup(r =>
                r.GetReturnedQuantitiesByInvoiceDetailIdsAsync(
                    TenantId,
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new Dictionary<Guid, decimal> { [f.Line.Id] = 8m });
        var result = await m.BuildHandler()
            .Handle(new(f.Return.Id, Guid.NewGuid()), CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        m.AppendedItemWarehouses.Should().BeEmpty();
        m.ReturnRepo.Verify(
            r => r.AcquireFinancialLockAsync(TenantId, f.Invoice.Id, It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Fact]
    public async Task Autorizacion_feliz_factura_impaga_no_crea_SupplierCredit()
    {
        var f = BuildFixture(paidAmount: 0m);
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        f.Return.Status.Should().Be(PurchaseReturnStatus.Authorized);
        f.Return.SupplierCreditAmount.Should().Be(0m);
        m.CreditRepo.Verify(
            r => r.AddAsync(It.IsAny<SupplierCredit>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        m.Uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Subfase 5D-1) ─────────────────

    [Fact]
    public async Task Autorizacion_propaga_IRBPNR_desde_originalLine_Taxes_prorrateado_por_fraccion()
    {
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            "001-001-000000002",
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
            quantity: 10m,
            unitPrice: 100m,
            vatCode: "10",
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        // ReplaceTaxes (Compras) reemplaza TODA la colección — debe llamarse ANTES de ApplyTaxes,
        // que re-sincroniza IVA/ICE sin tocar otras filas (mismo orden que ReceptionTaxHelper en
        // producción). IRBPNR: monto original 1.00 sobre la línea completa (10 unidades).
        line.ReplaceTaxes([
            PurchaseInvoiceDetailTax.Create(
                line.Id,
                TenantId,
                "5",
                "5001",
                "IRBPNR",
                0.1m,
                ERP.Domain.Modules.SriCatalogs.Enums.SriTaxCalculationType.Specific,
                line.TaxableBase,
                1.00m,
                PurchaseTaxSource.Xml
            ),
        ]);
        line.ApplyTaxes("10", 12m, "IVA", null, 0m, null);
        invoice.ReplaceLines(new[] { line }, UserId);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));
        var confirmedLine = invoice.Lines.Single();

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
        payable.AddInstallment(
            1,
            invoice.IssueDate.AddDays(30),
            invoice.ConfirmedGrandTotal ?? confirmedLine.TaxInclusiveTotal
        );

        var purchaseReturn = PurchaseReturn.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            invoice.Id,
            SupplierId,
            "Producto en mal estado",
            new[] { new PurchaseReturn.DraftLineInput(confirmedLine.Id, ItemId, 3m, WarehouseId) },
            UserId,
            Guid.NewGuid(),
            "create-hash-irbpnr"
        );

        var f = new Fixture(invoice, confirmedLine, payable, purchaseReturn);
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        var returnedLine = f.Return.Lines.Single();
        // fraction = 3/10 = 0.3 → IRBPNR prorrateado = 0.30
        returnedLine.IrbpnrAmount.Should().Be(0.30m);
        returnedLine.Taxes.Should().Contain(t => t.TaxCode == "5" && t.TaxAmount == 0.30m);
        f.Return.AuthorizedIrbpnrTotal.Should().Be(0.30m);
        f.Return.AuthorizedGrandTotal.Should()
            .Be(f.Return.AuthorizedSubtotal + f.Return.AuthorizedVatTotal + 0.30m);
    }

    [Fact]
    public async Task Autorizacion_con_IRBPNR_sin_PostingRuleLine_configurada_no_bloquea_la_devolucion()
    {
        // TAX-LINE-SSOT-ICE-IRBPNR-01 Fase 5E — mismo criterio que el guard IRBPNR de
        // ConfirmPurchaseUseCases: si hay IRBPNR y no existe PostingRuleLine configurada, la
        // autorización debe bloquear ANTES de consumir el secuencial/persistir efectos.
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            "001-001-000000004",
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
            quantity: 10m,
            unitPrice: 100m,
            vatCode: "10",
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        line.ReplaceTaxes([
            PurchaseInvoiceDetailTax.Create(
                line.Id,
                TenantId,
                "5",
                "5001",
                "IRBPNR",
                0.1m,
                ERP.Domain.Modules.SriCatalogs.Enums.SriTaxCalculationType.Specific,
                line.TaxableBase,
                1.00m,
                PurchaseTaxSource.Xml
            ),
        ]);
        line.ApplyTaxes("10", 12m, "IVA", null, 0m, null);
        invoice.ReplaceLines(new[] { line }, UserId);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));
        var confirmedLine = invoice.Lines.Single();

        var payable = AccountsPayable.CreateFromOrigin(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            AccountsPayableOriginType.PurchaseInvoice,
            invoice.Id,
            "01",
            "001-001-000000004",
            invoice.IssueDate,
            invoice.IssueDate,
            UserId
        );
        payable.AddInstallment(
            1,
            invoice.IssueDate.AddDays(30),
            invoice.ConfirmedGrandTotal ?? confirmedLine.TaxInclusiveTotal
        );

        var purchaseReturn = PurchaseReturn.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            invoice.Id,
            SupplierId,
            "Producto en mal estado",
            new[] { new PurchaseReturn.DraftLineInput(confirmedLine.Id, ItemId, 3m, WarehouseId) },
            UserId,
            Guid.NewGuid(),
            "create-hash-irbpnr-blocked"
        );

        var f = new Fixture(invoice, confirmedLine, payable, purchaseReturn);
        var m = new Mocks(f);
        m.PostingEngine.Setup(p =>
                p.IsAmountKindConfiguredAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    ERP.Domain.Modules.Accounting.Enums.PostingAmountKind.TaxIrbpnr,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        // ACCOUNTING-CONTINUITY-04: configuración exclusivamente contable → obligación Failed.
        result.IsSuccess.Should().BeTrue(result.Error);
        f.Return.Status.Should().Be(PurchaseReturnStatus.Authorized);
    }

    [Fact]
    public async Task Autorizacion_sin_impuesto_IVA_en_originalLine_Taxes_falla_con_mensaje_claro()
    {
        // Simula una línea de factura pre-existente al ADR-032 cuyo _taxes nunca se sincronizó
        // (caso teórico — el backfill de Fase 4 ya cubre el caso real). El handler debe rechazar
        // explícitamente en vez de autorizar con un IVA inventado o en cero silencioso.
        var invoice = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            SupplierId,
            "Proveedor Test",
            "1234567890001",
            "01",
            "001-001-000000003",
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
            "Producto sin taxes",
            quantity: 10m,
            unitPrice: 100m,
            vatCode: "10",
            uomCode: "UNIT",
            itemId: ItemId,
            warehouseId: WarehouseId
        );
        // No se llama ApplyTaxes: _taxes queda vacío (escenario forzado, no alcanzable en el flujo
        // real desde que existe el backfill de Fase 4).
        invoice.ReplaceLines(new[] { line }, UserId);
        invoice.Confirm(UserId, PurchaseConfirmationTestScope.AllLineItems(invoice));
        var confirmedLine = invoice.Lines.Single();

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
        payable.AddInstallment(1, invoice.IssueDate.AddDays(30), 1000m);

        var purchaseReturn = PurchaseReturn.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            invoice.Id,
            SupplierId,
            "Producto en mal estado",
            new[] { new PurchaseReturn.DraftLineInput(confirmedLine.Id, ItemId, 3m, WarehouseId) },
            UserId,
            Guid.NewGuid(),
            "create-hash-sin-taxes"
        );

        var f = new Fixture(invoice, confirmedLine, payable, purchaseReturn);
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("IVA");
    }

    [Fact]
    public async Task Autorizacion_feliz_factura_parcialmente_pagada_aplica_contra_saldo_sin_excedente()
    {
        // BalanceDue = 1000 - 600 = 400; devolución (3 uds de 10 a 100 c/u + 12% IVA) = 336 < 400
        var f = BuildFixture(
            quantity: 10,
            unitPrice: 100m,
            vatRate: 12m,
            paidAmount: 600m,
            returnQuantity: 3m
        );
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        f.Return.SupplierCreditAmount.Should().Be(0m);
        f.Payable.OutstandingAmount.Should().BeGreaterThanOrEqualTo(0m);
    }

    [Fact]
    public async Task Autorizacion_feliz_factura_totalmente_pagada_crea_SupplierCredit_por_el_total()
    {
        // TotalAmount=1120 (1000+120 IVA), PaidAmount=1120 → BalanceDue=0. Devolución completa (10
        // uds) → GrandTotal=1120 → todo se convierte en SupplierCredit (mismo criterio ejemplo (e) §11.3).
        var f = BuildFixture(
            quantity: 10,
            unitPrice: 100m,
            vatRate: 12m,
            paidAmount: 1120m,
            returnQuantity: 10m
        );
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        f.Return.AppliedToPayableAmount.Should().Be(0m);
        f.Return.SupplierCreditAmount.Should().BeGreaterThan(0m);
        m.CreditRepo.Verify(
            r => r.AddAsync(It.IsAny<SupplierCredit>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    // ── SupplierCredit hereda BranchId ───────────────────────────────────

    [Fact]
    public async Task SupplierCredit_creado_hereda_literalmente_el_BranchId_de_PurchaseReturn()
    {
        var f = BuildFixture(paidAmount: 1120m, returnQuantity: 10m);
        var m = new Mocks(f);
        SupplierCredit? captured = null;
        m.CreditRepo.Setup(r =>
                r.AddAsync(It.IsAny<SupplierCredit>(), It.IsAny<CancellationToken>())
            )
            .Callback<SupplierCredit, CancellationToken>((c, _) => captured = c)
            .Returns(Task.CompletedTask);
        var handler = m.BuildHandler();

        await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        captured.Should().NotBeNull();
        captured!.BranchId.Should().Be(f.Return.BranchId);
        captured.BranchId.Should().Be(BranchId);
    }

    // ── Rechazos ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Rechazo_por_retencion_Issued_PR_006_no_muta_nada()
    {
        var f = BuildFixture();
        var m = new Mocks(f);
        var retention = RetentionDocument.Create(
            TenantId,
            CompanyId,
            BranchId,
            RetentionSourceDocumentType.PurchaseInvoice,
            f.Invoice.Id,
            SupplierId,
            Guid.NewGuid(),
            UserId
        );
        retention.AddLine(
            RetentionDocumentLine.Create(
                retention.Id,
                TenantId,
                RetentionTaxType.Vat,
                "1",
                "Retención IVA",
                100m,
                30m,
                30m
            )
        );
        retention.Issue("001-001-000000001", DateOnly.FromDateTime(DateTime.UtcNow), UserId);
        m.RetentionRepo.Setup(r =>
                r.GetBySourceAsync(
                    TenantId,
                    CompanyId,
                    RetentionSourceDocumentType.PurchaseInvoice,
                    f.Invoice.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(retention);
        var handler = m.BuildHandler();

        var result = await handler.HandleWithDomainRules(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        f.Return.Status.Should().Be(PurchaseReturnStatus.Draft);
        m.Uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        m.Uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Rechazo_por_stock_insuficiente_PR_005_en_la_bodega_original_no_muta_nada()
    {
        var f = BuildFixture(returnQuantity: 5m);
        var m = new Mocks(f, availableStock: 2m); // menos que las 5 unidades solicitadas
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        f.Return.Status.Should().Be(PurchaseReturnStatus.Draft);
        m.StockRepo.Verify(
            s =>
                s.AppendMovementAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<StockMovementType>(),
                    It.IsAny<decimal>(),
                    It.IsAny<string>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid>(),
                    It.IsAny<decimal?>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Guid?>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Validacion_de_stock_siempre_usa_la_bodega_original_de_la_linea_nunca_otra()
    {
        var f = BuildFixture(returnQuantity: 3m);
        var otherWarehouseId = Guid.NewGuid();
        var m = new Mocks(f);
        // Si el handler consultara otra bodega, este stub no aplicaría y GetStockAsync devolvería
        // null (0 disponible) → falso rechazo — la prueba falla si eso ocurre.
        m.StockRepo.Setup(s =>
                s.GetStockAsync(TenantId, otherWarehouseId, ItemId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((CurrentStock?)null);
        var handler = m.BuildHandler();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue();
        m.StockRepo.Verify(
            s => s.GetStockAsync(TenantId, WarehouseId, ItemId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        m.AppendedItemWarehouses.Should().OnlyContain(w => w == WarehouseId);
    }

    // ── PURCHASE-RETURN-COST-FIX-01 — unidad base + promedio ponderado ──────

    [Fact]
    public async Task Presentacion_sale_del_Kardex_en_unidad_base_al_promedio_y_la_NC_sigue_la_factura()
    {
        // 10 cajas x 12 a $100 la caja; devolución de 3 cajas = 36 unidades base.
        var f = BuildFixture(returnQuantity: 3m, conversionFactor: 12m);
        var m = new Mocks(f) { KardexAverageCost = 7.5m };

        var result = await m.BuildHandler()
            .Handle(new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        m.AppendedMovements.Should().ContainSingle()
            .Which.Should().Be((-36m, "UNIT", (decimal?)null), "sale en unidad base y sin LandedUnitCost");
        var line = f.Return.Lines.Single();
        line.UnitCost.Should().Be(7.5m);
        line.HistoricalCostAmount.Should().Be(270.00m);
        // NC comercial: 3/10 de la factura original, nunca el costo de Kardex.
        f.Return.AuthorizedSubtotal.Should().Be(300.00m);
        f.Return.HistoricalCostTotal.Should().Be(270.00m);
        f.Return.CostVarianceTotal.Should().Be(-30.00m);
    }

    [Fact]
    public async Task Devolucion_parcial_al_promedio_vigente_fija_HistoricalCost_y_CostVariance()
    {
        var f = BuildFixture(quantity: 10m, unitPrice: 10m, returnQuantity: 1m);
        var m = new Mocks(f) { KardexAverageCost = 2.7272727273m };

        var result = await m.BuildHandler()
            .Handle(new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        m.AppendedMovements.Single().Quantity.Should().Be(-1m);
        f.Return.Lines.Single().UnitCost.Should().Be(2.7272727273m);
        f.Return.HistoricalCostTotal.Should().Be(2.73m);
        f.Return.AuthorizedSubtotal.Should().Be(10.00m);
        f.Return.CostVarianceTotal.Should().Be(-7.27m);
    }

    [Fact]
    public async Task PR_005_compara_el_stock_en_unidad_base()
    {
        // 1 caja = 12 unidades base; solo hay 11 en la bodega.
        var f = BuildFixture(returnQuantity: 1m, conversionFactor: 12m);
        var m = new Mocks(f, availableStock: 11m);

        var result = await m.BuildHandler()
            .Handle(new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        f.Return.Status.Should().Be(PurchaseReturnStatus.Draft);
        m.AppendedMovements.Should().BeEmpty();
    }

    // ── CostVarianceTotal exacto — ejemplo (g) de §11.3 ──────────────────

    [Fact]
    public void CostVarianceTotal_reproduce_exactamente_el_ejemplo_g_de_11_3()
    {
        // Reproduce el cálculo de dominio directamente (sin mocks de infraestructura): Quantity=10,
        // LineSubtotal=1000, VatAmount=120 (12%), LandedUnitCost=115. Devolución de 3 unidades.
        var original = new PurchaseReturn.OriginalLineSnapshot(
            OriginalQuantity: 10m,
            LineSubtotal: 1000m,
            DiscountAmount: 0m,
            VatAmount: 120m,
            IceAmount: 0m,
            VatCode: "10",
            VatRate: 12m,
            IceCode: null,
            IceRate: 0m,
            Taxes: []
        );
        var purchaseReturn = PurchaseReturn.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            Guid.NewGuid(),
            SupplierId,
            "Motivo",
            new[] { new PurchaseReturn.DraftLineInput(Guid.NewGuid(), ItemId, 3m, WarehouseId) },
            UserId,
            Guid.NewGuid(),
            "hash"
        );
        var detailId = purchaseReturn.Lines.Single().OriginalInvoiceDetailId;

        purchaseReturn.Authorize(
            "00000001",
            new Dictionary<Guid, PurchaseReturn.OriginalLineSnapshot> { [detailId] = original },
            balanceDueBeforeApplication: 1120m,
            currencyCode: "USD",
            hasIssuedRetention: false,
            UserId,
            Guid.NewGuid(),
            "authorize-hash",
            inventoryExitByLineId: purchaseReturn.Lines.ToDictionary(l => l.Id, l => new PurchaseReturn.InventoryExitValuation(115m, l.Quantity * 115m))
        );

        purchaseReturn.AuthorizedSubtotal.Should().Be(300.00m);
        purchaseReturn.AuthorizedVatTotal.Should().Be(36.00m);
        purchaseReturn.AuthorizedGrandTotal.Should().Be(336.00m);
        purchaseReturn.HistoricalCostTotal.Should().Be(345.00m);
        purchaseReturn.CostVarianceTotal.Should().Be(45.00m);

        var debitTotal =
            purchaseReturn.AppliedToPayableAmount!.Value
            + purchaseReturn.SupplierCreditAmount!.Value
            + Math.Max(purchaseReturn.CostVarianceTotal!.Value, 0m);
        var creditTotal =
            purchaseReturn.HistoricalCostTotal!.Value
            + purchaseReturn.AuthorizedVatTotal!.Value
            + purchaseReturn.AuthorizedIceTotal!.Value
            + Math.Max(-purchaseReturn.CostVarianceTotal!.Value, 0m);

        debitTotal.Should().Be(381.00m);
        creditTotal.Should().Be(381.00m);
        debitTotal.Should().Be(creditTotal);
    }

    // ── Idempotencia (§16.2) ──────────────────────────────────────────────

    [Fact]
    public async Task Reintento_con_mismo_ClientRequestId_retorna_snapshot_ya_confirmado_sin_duplicar_efectos()
    {
        var f = BuildFixture(paidAmount: 0m);
        var clientRequestId = Guid.NewGuid();
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var first = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, clientRequestId),
            CancellationToken.None
        );
        first.IsSuccess.Should().BeTrue();

        // segunda llamada: el mock de GetByIdAsync ahora devuelve la MISMA instancia ya Authorized
        var retry = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, clientRequestId),
            CancellationToken.None
        );

        retry.IsSuccess.Should().BeTrue();
        retry.Value!.Id.Should().Be(first.Value!.Id);
        m.SequenceRepo.Verify(
            s => s.CaptureNextAsync(TenantId, CompanyId, It.IsAny<CancellationToken>()),
            Times.Once,
            "el reintento idempotente nunca debe consumir un segundo número de secuencia"
        );
        m.StockRepo.Verify(
            s =>
                s.AppendMovementAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<StockMovementType>(),
                    It.IsAny<decimal>(),
                    It.IsAny<string>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid>(),
                    It.IsAny<decimal?>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Guid?>()
                ),
            Times.Once,
            "el reintento idempotente nunca debe duplicar el movimiento de inventario"
        );
    }

    [Fact]
    public async Task Mismo_ClientRequestId_contra_devolucion_ya_autorizada_con_otro_ClientRequestId_rechaza_PR_012()
    {
        var f = BuildFixture(paidAmount: 0m);
        var m = new Mocks(f);
        var handler = m.BuildHandler();

        var first = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()),
            CancellationToken.None
        );
        first.IsSuccess.Should().BeTrue();

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(f.Return.Id, Guid.NewGuid()), // CRI distinto
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
    }
}

file static class TestExtensions
{
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
