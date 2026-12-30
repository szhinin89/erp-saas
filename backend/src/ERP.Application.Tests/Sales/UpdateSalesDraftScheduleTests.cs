using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// ADR-033, Fase 4 — reglas de regeneración/bloqueo del cronograma en UpdateSalesDraftHandler.
/// </summary>
public sealed class UpdateSalesDraftScheduleTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();

    private sealed class Fixture
    {
        public Mock<ISalesInvoiceRepository> Repo { get; } = new();
        public Mock<IBusinessPartnerRepository> BpRepo { get; } = new();
        public Mock<IBusinessPartnerRoleRepository> RoleRepo { get; } = new();
        public Mock<IBusinessPartnerContactRepository> BpContactRepo { get; } = new();
        public Mock<IBusinessPartnerLocationRepository> BpLocationRepo { get; } = new();
        public Mock<IPaymentTermDefaultResolver> PtResolver { get; } = new();
        public Mock<IPaymentMethodRepository> PmRepo { get; } = new();
        public Mock<IItemRepository> ItemRepo { get; } = new();
        public Mock<ISriTaxResolver> Tax { get; } = new();
        public Mock<IPricingResolver> Pricing { get; } = new();
        public Mock<IPriceListSelectionResolver> PriceListSelection { get; } = new();
        public Mock<ICompanySpecialTaxResponsibilityRepository> CompanyTaxRepo { get; } = new();
        public Mock<ERP.Domain.Modules.Inventory.Interfaces.IWarehouseRepository> WarehouseRepo { get; } =
            new();
        public Mock<ERP.Application.Common.Interfaces.IAverageCostService> CostService { get; } =
            new();
        public Mock<ICurrentTenant> Tenant { get; } = new();
        public Mock<ICurrentCompany> Company { get; } = new();
        public Mock<ICurrentBranch> Branch { get; } = new();
        public Mock<ICurrentUser> User { get; } = new();
        public Mock<IOperationalPreferencesResolver> Preferences { get; } = new();
        public Mock<ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy> CreditPolicy { get; } =
            new();
        public Mock<ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository> BankAccountRepo { get; } =
            new();

        // A3 — UpdateSalesDraftHandler ahora delega toda la mutación a IUnitOfWork.
        // ExecuteInTransactionAsync. Fake pass-through (mismo patrón ya existente en
        // CreateInitialAdminHandlerTests): corre el delegate inline, sin transacción real.
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();

        public PaymentTerm DefaultPt { get; } =
            PaymentTerm.Create(TenantId, "CONT", "Contado", 1, 0, UserId);

        public Fixture()
        {
            UnitOfWork
                .Setup(u =>
                    u.ExecuteInTransactionAsync(
                        It.IsAny<Func<CancellationToken, Task>>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (Func<CancellationToken, Task> operation, CancellationToken ct) => operation(ct)
                );

            // SALES-CONTEXTUAL-PRICING-DRAFT-06B: default "sin pricing resuelto" (diccionario
            // vacío) para los tests de esta suite que no le importa el pricing contextual — evita
            // depender del comportamiento de Moq para mocks sin configurar en un método nuevo.
            Pricing
                .Setup(p =>
                    p.ResolveManyPresentationsAsync(
                        It.IsAny<PresentationPricingBatchContext>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                    PresentationPricingTestDouble.Proportional(
                        batch,
                        new Dictionary<Guid, PricingResult>()
                    )
                );
            // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: default "cliente sin lista propia".
            PriceListSelection
                .Setup(p => p.ResolveAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PriceListSelectionResult>());
            CreditPolicy
                .Setup(p => p.GetCashFallbackAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PaymentTerm>.Success(DefaultPt));
            CreditPolicy
                .Setup(p =>
                    p.ResolveCompanyOrManualAsync(
                        It.IsAny<DateOnly?>(),
                        It.IsAny<bool>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Result<PaymentTerm?>.Success(DefaultPt));
            Tenant.Setup(t => t.TenantId).Returns(TenantId);
            Company.Setup(c => c.CompanyId).Returns(CompanyId);
            Branch.Setup(b => b.BranchId).Returns(BranchId);
            User.Setup(u => u.UserId).Returns(UserId);
            Preferences
                .Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(DefaultPreferences());

            var bp = BusinessPartner.Create(
                TenantId,
                "05",
                "1710034065",
                1,
                "Cliente Test",
                UserId
            );
            BpRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(bp);
            BpContactRepo
                .Setup(r =>
                    r.GetByBusinessPartnerAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<bool?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Array.Empty<BusinessPartnerContact>());
            BpLocationRepo
                .Setup(r =>
                    r.GetByBusinessPartnerAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<bool?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Array.Empty<BusinessPartnerLocation>());

            PtResolver
                .Setup(r =>
                    r.ResolveForSaleAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<Guid?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Result<PaymentTerm>.Success(DefaultPt));

            Tax.Setup(t => t.GetVatRateWithNameAsync("10", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TaxRateResult(15m, "IVA 15%"));

            CompanyTaxRepo
                .Setup(r =>
                    r.GetResponsibleSriTaxCategoryCodesAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Array.Empty<string>());
        }

        private static OperationalPreferences DefaultPreferences() =>
            new(
                SalesPos: new SalesPosPreferences(
                    true,
                    false,
                    true,
                    0m,
                    null,
                    false,
                    false,
                    null,
                    null
                ),
                Cash: new CashPreferences(true, true, 0m, true, true, true),
                Purchases: new PurchasesPreferences(null, true, true, true, false),
                Inventory: new InventoryPreferences(false, true, false, 0m),
                Printing: new PrintingPreferences(
                    "AskBeforePrint",
                    1,
                    "80mm",
                    false,
                    true,
                    true,
                    false
                ),
                ElectronicDocuments: new ElectronicDocumentsPreferences(true, 3, true, true),
                Notifications: new NotificationsPreferences(false, "es")
            );

        public UpdateSalesDraftHandler BuildHandler() =>
            new(
                UnitOfWork.Object,
                Repo.Object,
                BpRepo.Object,
                RoleRepo.Object,
                BpContactRepo.Object,
                BpLocationRepo.Object,
                PtResolver.Object,
                PmRepo.Object,
                ItemRepo.Object,
                Tax.Object,
                Pricing.Object,
                PriceListSelection.Object,
                CompanyTaxRepo.Object,
                WarehouseRepo.Object,
                CostService.Object,
                Tenant.Object,
                Company.Object,
                Branch.Object,
                User.Object,
                Preferences.Object,
                CreditPolicy.Object,
                BankAccountRepo.Object,
                PrecisionPolicyTestDouble.Mock(),
                SalesCustomerAdvanceTestDoubles.NoAdvances()
            );

        /// <summary>Factura Draft existente con una línea de 100 (VAT 15% => GrandTotal 115).</summary>
        public SalesInvoice ExistingInvoice(bool manualSchedule = false, decimal unitPrice = 100m)
        {
            var pt = PaymentTermSnapshot.Create(
                DefaultPt.Id,
                DefaultPt.Name,
                DefaultPt.Installments,
                DefaultPt.DaysBetweenInstallments
            );
            var inv = SalesInvoice.CreateDraft(
                TenantId,
                CompanyId,
                BranchId,
                CustomerId,
                CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
                "DRAFT-TEST",
                new DateOnly(2026, 1, 1),
                UserId,
                pt,
                cashSessionId: Guid.NewGuid(),
                emissionType: EmissionType.Physical
            );
            var line = SalesInvoiceDetail.Create(
                inv.Id,
                TenantId,
                "Producto Test",
                1,
                unitPrice,
                "10",
                "UNIT"
            );
            line.ApplyTaxes("10", 15m, "IVA 15%", null, 0m, null);
            inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, UserId);

            if (manualSchedule)
                inv.ReplacePaymentSchedule(
                    new List<(int, DateOnly, decimal, string?)>
                    {
                        (1, inv.IssueDate, inv.GrandTotal, null),
                    }
                );
            else
                inv.GeneratePaymentSchedule();

            return inv;
        }

        public static UpdateSalesDraftCommand BaseCommand(
            SalesInvoice inv,
            decimal? newUnitPrice = null,
            Guid? paymentTermId = null,
            List<SalesScheduleInput>? schedule = null,
            DateOnly? dueDate = null,
            List<SalesPaymentInput>? payments = null
        ) =>
            new(
                inv.Id,
                CustomerId,
                inv.IssueDate,
                new List<SalesLineInput>
                {
                    new(null, "Producto Test", 1, newUnitPrice ?? 100m, "10"),
                },
                DueDate: dueDate,
                PaymentTermId: paymentTermId,
                Payments: payments,
                Schedule: schedule
            );

        // ── SALES-SETTLEMENT-FLOW-ROBUST-01 ─────────────────────────────
        // Métodos de pago reales (no mockeados como "siempre éxito") para ejercer
        // SalesSettlementPolicy/SalesPaymentHelper.CalculateCashAppliedAsync igual que Create.
        public Guid CashMethodId { get; } = Guid.NewGuid();
        public Guid CreditMethodId { get; } = Guid.NewGuid();

        public void SetupPaymentMethods()
        {
            var cash = PaymentMethod.Create(
                TenantId,
                "EFECTIVO",
                "Efectivo",
                false,
                false,
                1,
                UserId
            );
            var credit = PaymentMethod.Create(
                TenantId,
                "CREDITO",
                "Crédito",
                false,
                true,
                2,
                UserId
            );
            PmRepo
                .Setup(r => r.GetByIdAsync(TenantId, CashMethodId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cash);
            PmRepo
                .Setup(r => r.GetByIdAsync(TenantId, CreditMethodId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(credit);
        }

        /// <summary>Factura Draft existente SIN cronograma (saldada por completo con un pago en
        /// efectivo que cubre el GrandTotal) — línea de 100 (VAT 15% => GrandTotal 115).</summary>
        public SalesInvoice ExistingInvoicePaidInFull(decimal unitPrice = 100m)
        {
            var pt = PaymentTermSnapshot.Create(
                DefaultPt.Id,
                DefaultPt.Name,
                DefaultPt.Installments,
                DefaultPt.DaysBetweenInstallments
            );
            var inv = SalesInvoice.CreateDraft(
                TenantId,
                CompanyId,
                BranchId,
                CustomerId,
                CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
                "DRAFT-TEST",
                new DateOnly(2026, 1, 1),
                UserId,
                pt,
                cashSessionId: Guid.NewGuid(),
                emissionType: EmissionType.Physical
            );
            var line = SalesInvoiceDetail.Create(
                inv.Id,
                TenantId,
                "Producto Test",
                1,
                unitPrice,
                "10",
                "UNIT"
            );
            line.ApplyTaxes("10", 15m, "IVA 15%", null, 0m, null);
            inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, UserId);

            var payment = SalesInvoicePayment.Create(
                inv.Id,
                TenantId,
                CashMethodId,
                "EFECTIVO",
                "Efectivo",
                inv.GrandTotal
            );
            inv.ReplacePayments(new[] { payment }, UserId);
            // Saldo cubierto en su totalidad: sin cronograma, igual que CreateSalesDraftHandler.
            return inv;
        }
    }

    [Fact]
    public async Task CambioDeTotal_ScheduleAutomatico_Regenera()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: false, unitPrice: 100m); // GrandTotal 115
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(inv, newUnitPrice: 200m); // GrandTotal 230
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(inv.GrandTotal);
        inv.IsPaymentScheduleManual.Should().BeFalse();
    }

    [Fact]
    public async Task CambioDeTotal_ScheduleManual_SinNuevoSchedule_Bloquea()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);
        var originalSchedule = inv.PaymentSchedules.ToList();

        var cmd = Fixture.BaseCommand(inv, newUnitPrice: 200m);
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("personalizado");
        inv.PaymentSchedules.Should().BeEquivalentTo(originalSchedule);
        f.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CambioDeTotal_ScheduleManual_ConNuevoScheduleValido_Permite()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(
            inv,
            newUnitPrice: 200m, // GrandTotal 230
            schedule: new List<SalesScheduleInput>
            {
                new(1, inv.IssueDate.AddDays(10), 130m),
                new(2, inv.IssueDate.AddDays(20), 100m),
            }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().HaveCount(2);
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(230m);
        inv.IsPaymentScheduleManual.Should().BeTrue();
    }

    [Fact]
    public async Task CambioDePaymentTerm_Regenera_Automatico_Y_ManualFalse()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m); // manual=true inicialmente

        var newPt = PaymentTerm.Create(TenantId, "30D", "30 días", 2, 15, UserId);
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, newPt.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.Success(newPt));
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(inv, paymentTermId: newPt.Id);
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().HaveCount(2); // nueva condición: 2 cuotas
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(inv.GrandTotal);
        inv.IsPaymentScheduleManual.Should().BeFalse();
    }

    [Fact]
    public async Task CambioDeCliente_ConDefaultValido_Regenera_Y_ManualFalse()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var newCustomerId = Guid.NewGuid();
        var newPt = PaymentTerm.Create(TenantId, "45D", "45 días", 3, 15, UserId);
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(newCustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.Success(newPt));

        var cmd = new UpdateSalesDraftCommand(
            inv.Id,
            newCustomerId,
            inv.IssueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentTerm.Id.Should().Be(newPt.Id);
        inv.PaymentSchedules.Should().HaveCount(3);
        inv.IsPaymentScheduleManual.Should().BeFalse();
    }

    [Fact]
    public async Task CambioDeCliente_SinDefaultValido_MantienePaymentTermYNoCorrompeScheduleManual()
    {
        // ADR-033, Fase 4, regla aprobada punto 7: sin default válido para el nuevo cliente, se
        // mantiene el PaymentTerm actual del borrador y el cronograma manual existente NO se toca.
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m);
        var originalPtId = inv.PaymentTerm.Id;
        var originalSchedule = inv.PaymentSchedules.ToList();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var newCustomerId = Guid.NewGuid();
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(newCustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PaymentTerm>.ValidationFailure(
                    "Debe seleccionar una condición de pago; no hay una configurada para esta empresa."
                )
            );

        var cmd = new UpdateSalesDraftCommand(
            inv.Id,
            newCustomerId,
            inv.IssueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") } // mismo total
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentTerm.Id.Should().Be(originalPtId);
        inv.PaymentSchedules.Should().BeEquivalentTo(originalSchedule);
        inv.IsPaymentScheduleManual.Should().BeTrue();
    }

    [Fact]
    public async Task BorradorLegacySinSchedule_SeGeneraTransparenteSinError()
    {
        // Simula un borrador persistido antes de Fase 4: sin filas de cronograma.
        var f = new Fixture();
        var pt = PaymentTermSnapshot.Create(
            f.DefaultPt.Id,
            f.DefaultPt.Name,
            f.DefaultPt.Installments,
            f.DefaultPt.DaysBetweenInstallments
        );
        var inv = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
            "DRAFT-TEST",
            new DateOnly(2026, 1, 1),
            UserId,
            pt,
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Physical
        );
        var line = SalesInvoiceDetail.Create(
            inv.Id,
            TenantId,
            "Producto Test",
            1,
            100m,
            "10",
            "UNIT"
        );
        line.ApplyTaxes(line.VatCode, 0m, null, line.IceCode, 0m, null);
        inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, UserId);
        // Deliberadamente SIN GeneratePaymentSchedule() — simula el estado legacy.
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(inv);
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().NotBeEmpty();
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(inv.GrandTotal);
    }

    // ── SALES-SETTLEMENT-FLOW-ROBUST-01 — paridad Update vs Create ──────────
    // A diferencia de los tests de arriba (que mockean CreditPolicy con éxito garantizado para
    // aislar la mecánica del cronograma), estos ejercen SalesSettlementPolicy +
    // SalesCreditRequirementPolicy con métodos de pago reales, igual que
    // CreateSalesDraftHandlerTests (sección SALES-SETTLEMENT-CREDIT-01).

    [Fact]
    public async Task PaymentCondition01_MismoIdNoReescribeSnapshotCongelado()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.DefaultPt.Update("Changed catalogue metadata", 1, 30, UserId);
        f.CreditPolicy.Setup(p => p.IsPaymentTermLockedAsync(inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inv);
        var result = await f.BuildHandler().Handle(Fixture.BaseCommand(inv, paymentTermId: inv.PaymentTerm.Id,
            payments: [new(f.CashMethodId, 115m)]), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(result.Error);
        inv.CreditTermDays.Should().Be(0);
        inv.PaymentTerm.Name.Should().NotBe(f.DefaultPt.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PaymentCondition01_ParcialACompleta_ConservaContratoDePedido(bool locked)
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoice();
        var credit = PaymentTerm.Create(TenantId, "D30", "Credit 30", 1, 30, UserId);
        inv.UpdatePaymentTerm(PaymentTermSnapshot.Create(credit.Id, credit.Name, 1, 30));
        f.CreditPolicy.Setup(p => p.IsPaymentTermLockedAsync(inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(locked);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inv);
        var result = await f.BuildHandler().Handle(Fixture.BaseCommand(inv,
            payments: [new(f.CashMethodId, 115m)], dueDate: inv.IssueDate.AddDays(30)), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(result.Error);
        inv.CreditTermDays.Should().Be(locked ? 30 : 0);
        inv.PaymentSchedules.Should().BeEmpty();
        if (!locked) inv.DueDate.Should().BeNull();
        inv.GrandTotal.Should().Be(115m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PaymentCondition01_CompletaAParcial_RecuperaOSeleccionaCredito(bool explicitTerm)
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        var credit = PaymentTerm.Create(TenantId, "D30", "Credit 30", 1, 30, UserId);
        f.PtResolver.Setup(r => r.ResolveForSaleAsync(CustomerId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaymentTerm>.Success(credit));
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inv);
        var result = await f.BuildHandler().Handle(Fixture.BaseCommand(inv,
            paymentTermId: explicitTerm ? credit.Id : null,
            payments: [new(f.CashMethodId, 40m), new(f.CreditMethodId, 75m)]), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentTerm.Id.Should().Be(credit.Id);
        inv.PaymentSchedules.Should().ContainSingle().Which.Amount.Should().Be(75m);
        inv.PaymentSchedules.Single().DueDate.Should().Be(inv.IssueDate.AddDays(30));
        inv.GrandTotal.Should().Be(115m);
    }

    [Fact]
    public async Task PaymentCondition01_MismoIdExplicitoInactivo_ConservaRechazo()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inv);
        f.PtResolver.Setup(r => r.ResolveForSaleAsync(CustomerId, inv.PaymentTerm.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("Inactive term"));
        var result = await f.BuildHandler().Handle(Fixture.BaseCommand(inv, paymentTermId: inv.PaymentTerm.Id), CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be("Inactive term");
    }

    [Fact]
    public async Task ContadoCompleto_SinPagosPendientes_NoExigeReglaDeCredito()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        // Mismo precio (GrandTotal 115) y mismo pago en efectivo por 115 — sigue contado completo.
        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 115m) }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().BeEmpty();
    }

    [Fact]
    public async Task ContadoCompleto_A_Parcial_SinReglaDeCredito_Rechaza422ConMensajeDeCreate()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        // Sin default de empresa configurado (comportamiento por defecto del mock): un abono que
        // ya no cubre el total, sin dueDate/schedule/paymentTermId, debe exigir la misma regla que
        // CreateSalesDraftHandler.
        f.CreditPolicy.Setup(p =>
                p.ResolveCompanyOrManualAsync(null, false, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PaymentTerm?>.ValidationFailure(
                    "Debe definir una fecha de vencimiento, cuotas o una condición de pago para el saldo pendiente."
                )
            );

        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 60m) } // saldo pendiente 55
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result
            .Error.Should()
            .Be(
                "Debe definir una fecha de vencimiento, cuotas o una condición de pago para el saldo pendiente."
            );
        f.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Parcial_SinRegla_A_Parcial_ConDueDateManual_GeneraCronogramaPorElSaldo()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 60m) }, // saldo 55
            dueDate: inv.IssueDate.AddDays(30)
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().ContainSingle();
        inv.PaymentSchedules[0].Amount.Should().Be(55m);
        inv.PaymentSchedules[0].DueDate.Should().Be(inv.IssueDate.AddDays(30));
        // No debió consultarse la política de crédito: dueDate manual ya satisface (paridad Create).
        f.CreditPolicy.Verify(
            p =>
                p.ResolveCompanyOrManualAsync(
                    It.IsAny<DateOnly?>(),
                    It.IsAny<bool>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Parcial_ConDueDateManual_A_PagoCompleto_LimpiaElScheduleViejo()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        // Estado inicial: saldo pendiente 55 con dueDate manual (simulando una edición anterior).
        inv.ReplacePayments(
            new[]
            {
                SalesInvoicePayment.Create(
                    inv.Id,
                    TenantId,
                    f.CashMethodId,
                    "EFECTIVO",
                    "Efectivo",
                    60m
                ),
            },
            UserId
        );
        inv.ReplacePaymentSchedule(
            new List<(int, DateOnly, decimal, string?)>
            {
                (1, inv.IssueDate.AddDays(30), 55m, null),
            },
            55m
        );
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 115m) } // cubre el total
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Should().BeEmpty();
        inv.IsPaymentScheduleManual.Should().BeFalse();
        f.Repo.Verify(
            r => r.RemovePaymentSchedulesByInvoiceAsync(inv.Id, It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Fact]
    public async Task ScheduleManual_PrevaleceAunConCambioDePaymentTermEnElMismoComando()
    {
        // SALES-SETTLEMENT-FLOW-ROBUST-01: antes del fix, `paymentTermChanged` se evaluaba ANTES
        // que cmd.Schedule y descartaba en silencio el cronograma manual enviado por el usuario.
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var newPt = PaymentTerm.Create(TenantId, "30D", "30 días", 2, 15, UserId);
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, newPt.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.Success(newPt));

        var cmd = Fixture.BaseCommand(
            inv,
            paymentTermId: newPt.Id,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 60m) }, // saldo 55
            schedule: new List<SalesScheduleInput>
            {
                new(1, inv.IssueDate.AddDays(10), 30m),
                new(2, inv.IssueDate.AddDays(20), 25m),
            }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentTerm.Id.Should().Be(newPt.Id); // el PaymentTerm sí cambió (metadata)
        inv.PaymentSchedules.Should().HaveCount(2); // pero el cronograma manual prevalece
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(55m);
        inv.IsPaymentScheduleManual.Should().BeTrue();
    }

    [Fact]
    public async Task DefaultDeEmpresa_CubreSaldoPendiente_CuandoNoHayReglaManual()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var companyPt = PaymentTerm.Create(TenantId, "30D", "Crédito 30 días", 1, 30, UserId);
        f.CreditPolicy.Setup(p =>
                p.ResolveCompanyOrManualAsync(null, false, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm?>.Success(companyPt));

        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 60m) } // saldo 55
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentTerm.Id.Should().Be(companyPt.Id);
        inv.PaymentSchedules.Should().ContainSingle();
        inv.PaymentSchedules[0].Amount.Should().Be(55m);
        inv.IsPaymentScheduleManual.Should().BeFalse();
    }

    [Fact]
    public async Task PaymentTermExplicitoInactivo_Rechaza_ConElMismoMensajeQueCreate()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var inactivePtId = Guid.NewGuid();
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, inactivePtId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PaymentTerm>.ValidationFailure("La condición de pago se encuentra inactiva.")
            );

        var cmd = Fixture.BaseCommand(inv, paymentTermId: inactivePtId);
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("inactiva");
        f.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TrasAbono_CronogramaSeDimensionaPorElSaldo_NoPorElTotal()
    {
        var f = new Fixture();
        f.SetupPaymentMethods();
        var inv = f.ExistingInvoicePaidInFull(); // GrandTotal 115
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        f.CreditPolicy.Setup(p =>
                p.ResolveCompanyOrManualAsync(null, false, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm?>.Success(f.DefaultPt));

        var cmd = Fixture.BaseCommand(
            inv,
            payments: new List<SalesPaymentInput> { new(f.CashMethodId, 60m) } // saldo pendiente 55
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.PaymentSchedules.Sum(s => s.Amount).Should().Be(55m);
        inv.PaymentSchedules.Sum(s => s.Amount).Should().NotBe(inv.GrandTotal);
    }

    // ── SALES-CONTEXTUAL-PRICING-DRAFT-06B ──────────────────────────────────────────────────
    // Update comparte SalesLineBuilder.BuildAsync con Create: mismo comportamiento de pricing
    // contextual. Este escenario cubre el caso propio de Update que Create no puede ejercer:
    // el CustomerId cambia entre el estado existente del Draft y el comando de actualización, y
    // el pricing de las líneas reprocesadas debe resolverse con el CustomerId NUEVO (del
    // comando), sin recalcular automáticamente el UnitPrice enviado.

    private static Item ContextualItem() =>
        Item.Create(
            TenantId,
            "SKU-CTX-UPD",
            "Item contextual update",
            "Item contextual update",
            Guid.NewGuid(),
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(stockControlEnabled: false),
            UserId,
            companyId: CompanyId, nature: ItemNature.Service
        );

    [Fact]
    public async Task Escenario7_cambio_de_CustomerId_en_Update_usa_el_CustomerId_nuevo_para_pricing()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var newCustomerId = Guid.NewGuid();
        var newCustomerBp = BusinessPartner.Create(
            TenantId,
            "05",
            "1710034065",
            1,
            "Cliente Nuevo",
            UserId
        );
        f.BpRepo.Setup(r => r.GetByIdAsync(newCustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(newCustomerBp);

        var item = ContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        var oldCustomerListId = Guid.NewGuid();
        var newCustomerListId = Guid.NewGuid();
        f.Pricing.Setup(p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c =>
                        c.Presentations.Contains(new PresentationPriceKey(item.Id, null)) && c.CustomerId == CustomerId
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                    PresentationPricingTestDouble.Proportional(
                        batch,
                        new Dictionary<Guid, PricingResult>
                    {
                        [item.Id] = new PricingResult(
                            item.Id,
                            oldCustomerListId,
                            "MAYORISTA",
                            "Lista Mayorista",
                            "USD",
                            BasePrice: 100m,
                            RuleApplied: null,
                            UnitPrice: 90m
                        ),
                    }
                )
            );
        f.Pricing.Setup(p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c =>
                        c.Presentations.Contains(new PresentationPriceKey(item.Id, null)) && c.CustomerId == newCustomerId
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                    PresentationPricingTestDouble.Proportional(
                        batch,
                        new Dictionary<Guid, PricingResult>
                    {
                        [item.Id] = new PricingResult(
                            item.Id,
                            newCustomerListId,
                            "DEFAULT",
                            "Lista General",
                            "USD",
                            BasePrice: 80m,
                            RuleApplied: null,
                            UnitPrice: 80m
                        ),
                    }
                )
            );

        var cmd = new UpdateSalesDraftCommand(
            inv.Id,
            newCustomerId,
            inv.IssueDate,
            new List<SalesLineInput> { new(item.Id, "Item contextual update", 1, 80m, "10") }
        );

        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = inv.Lines.Single();
        line.PriceListId.Should().Be(newCustomerListId);
        line.PriceListName.Should().Be("Lista General");
        line.UnitPrice.Should().Be(80m); // UnitPrice del comando, no sobrescrito
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.CustomerId == newCustomerId),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.CustomerId == CustomerId),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Escenario07B_6_Update_Draft_refresca_el_snapshot_de_cabecera_mientras_sigue_Draft()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice();
        // SALES-PRICING-TRACEABILITY-VERSION-07B1: la factura existente nunca pasó por
        // SetPreferredPriceListSnapshot (fixture previa a 07B) — arranca en null.
        inv.PricingTraceabilityVersion.Should().BeNull();
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        // Estado inicial: sin lista propia asignada.
        f.PriceListSelection.Setup(p => p.ResolveAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PriceListSelectionResult>());

        var newListId = Guid.NewGuid();
        f.PriceListSelection.Setup(p =>
                p.ResolveAsync(NewCustomerIdForSnapshotTest, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new[]
                {
                    new PriceListSelectionResult(
                        newListId,
                        "MAYORISTA001",
                        PriceListSelectionSource.Customer
                    ),
                }
            );

        var newCustomerBp = BusinessPartner.Create(
            TenantId,
            "05",
            "1710034065",
            1,
            "Cliente Con Lista",
            UserId
        );
        f.BpRepo.Setup(r =>
                r.GetByIdAsync(NewCustomerIdForSnapshotTest, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(newCustomerBp);

        var cmd = Fixture.BaseCommand(inv) with { CustomerId = NewCustomerIdForSnapshotTest };

        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        inv.CustomerPreferredPriceListId.Should().Be(newListId);
        inv.CustomerPreferredPriceListName.Should().Be("MAYORISTA001");
        // SALES-PRICING-TRACEABILITY-VERSION-07B1: Update Draft establece v1 (pasó de null a 1).
        inv.PricingTraceabilityVersion.Should().Be(1);
    }

    private static readonly Guid NewCustomerIdForSnapshotTest = Guid.NewGuid();

    // ── A3 — Atomic Sales Draft Update: boundary transaccional ──────────────
    // Estos tests verifican el CONTRACTO de atomicidad del handler con la infraestructura
    // de tests YA existente (Moq + Fixture pass-through). NO sustituyen el test PostgreSQL
    // real de rollback, que sigue pendiente de ejecución cuando Docker esté disponible:
    // el DELETE directo (RemoveLinesByInvoiceAsync) y su rollback solo pueden probarse de
    // verdad contra una base real.

    [Fact]
    public async Task A3_Update_DelegaTodaMutacionAExecuteInTransactionAsync()
    {
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: false, unitPrice: 100m);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var cmd = Fixture.BaseCommand(inv, newUnitPrice: 200m);
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        // Toda la mutación (UpdateDraft, Lines+Taxes, Payments, Schedules) corrió DENTRO
        // del único boundary transaccional proveído por IUnitOfWork.
        f.UnitOfWork.Verify(
            u =>
                u.ExecuteInTransactionAsync(
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        // El SaveChanges final lo ejecuta el propio UoW antes del Commit — el handler ya no
        // persiste por su cuenta (único punto de persistencia del agregado).
        f.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        // Los DELETEs directos de hijos forman parte del mismo boundary.
        f.Repo.Verify(
            r => r.RemoveLinesByInvoiceAsync(inv.Id, It.IsAny<IEnumerable<SalesInvoiceDetail>>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Fact]
    public async Task A3_RechazoPosteriorAMutacion_RetornaElMismoResult_Y_AbandonaTransaccionRollback()
    {
        // Escenario del bug original: un rechazo de validación ocurre DESPUÉS de que los
        // DELETEs directos de hijos ya se ejecutaron. Antes de A3 eso dejaba el Draft
        // parcialmente alterado; ahora el rechazo se propaga como excepción interna a través
        // de ExecuteInTransactionAsync (que en producción hace rollback completo) y el
        // handler devuelve exactamente el mismo Result de ValidationFailure que antes.
        var f = new Fixture();
        var inv = f.ExistingInvoice(manualSchedule: true, unitPrice: 100m);
        f.Repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);
        var originalSchedule = inv.PaymentSchedules.ToList();

        var cmd = Fixture.BaseCommand(inv, newUnitPrice: 200m); // cambia el total sin nuevo schedule
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("personalizado");
        // La mutación ocurrió dentro del boundary (el fake corre el delegate; en producción
        // cualquier excepción lanzada desde él provoca rollback completo de la transacción).
        f.UnitOfWork.Verify(
            u =>
                u.ExecuteInTransactionAsync(
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        // Con rechazo, nada se persiste: ni SaveChanges del handler ni del agregado.
        f.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        inv.PaymentSchedules.Should().BeEquivalentTo(originalSchedule);
    }

    [Fact]
    public async Task Escenario8_autorizacion_no_recalcula_snapshots_de_pricing()
    {
        // AuthorizeSalesInvoiceHandler no participa en absoluto de SalesLineBuilder — el snapshot
        // se congela únicamente en Create/Update. Confirmación estructural: el tipo no depende
        // de IPricingResolver.
        var authorizeHandlerType =
            typeof(ERP.Application.Modules.Sales.UseCases.AuthorizeSalesInvoiceHandler);
        var ctorParams = authorizeHandlerType.GetConstructors().Single().GetParameters();
        ctorParams.Should().NotContain(p => p.ParameterType == typeof(IPricingResolver));
    }
}
