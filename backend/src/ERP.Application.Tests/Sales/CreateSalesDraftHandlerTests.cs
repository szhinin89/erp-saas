using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// Fase 4 (ADR — Rediseño del módulo de Caja) — CreateSalesDraftHandler ya no recibe
/// EmissionPointId del cliente: lo resuelve exclusivamente desde ICurrentCashSession, junto con
/// CashSessionId, y rechaza la operación si el usuario no tiene una caja abierta.
/// </summary>
public sealed class CreateSalesDraftHandlerTests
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
        public Mock<IEmissionPointRepository> EpRepo { get; } = new();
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
        public Mock<ICurrentCashSession> CashSession { get; } = new();
        public Mock<IOperationalPreferencesResolver> Preferences { get; } = new();
        public Mock<ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy> CreditPolicy { get; } =
            new();
        public Mock<ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository> BankAccountRepo { get; } =
            new();

        // ERP-PRECISION-OPERATIONAL-05B: política de precisión de la empresa (Estándar por defecto).
        public ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider Precision { get; set; } =
            PrecisionPolicyTestDouble.Mock();

        public Fixture()
        {
            // POS-EMISSION-TYPE-SNAPSHOT-01: la creación del borrador es fail-closed si el punto
            // de emisión de la caja no se resuelve — default "punto electrónico activo" para los
            // tests de esta suite que no se enfocan en el tipo de emisión.
            EpRepo
                .Setup(r =>
                    r.GetByIdForCompanyAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<Guid>(),
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(
                    ERP.Domain.Modules.Company.Entities.EmissionPoint.Create(
                        TenantId,
                        CompanyId,
                        Guid.NewGuid(),
                        "001",
                        "Punto 1",
                        ERP.Domain.Modules.Company.Enums.EmissionType.Electronic,
                        true,
                        Guid.NewGuid()
                    )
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
            // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: default "cliente sin lista propia" (lista
            // vacía de candidatos) — mismo motivo que el default de Pricing de arriba, evita
            // depender del comportamiento de Moq para un método sin configurar explícitamente.
            PriceListSelection
                .Setup(p => p.ResolveAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PriceListSelectionResult>());
            CreditPolicy
                .Setup(p => p.GetCashFallbackAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                    Result<PaymentTerm>.Success(
                        PaymentTerm.Create(TenantId, "CONTADO", "Contado", 1, 0, UserId)
                    )
                );
            // Réplica mínima del comportamiento real (b: dueDate manual, c: schedule manual, e:
            // sin default de empresa configurado por defecto) — suficiente para que los tests que
            // no mockean explícitamente esta política ejerzan la misma rama que produciría la
            // implementación real de SalesCreditRequirementPolicy.
            CreditPolicy
                .Setup(p =>
                    p.ResolveCompanyOrManualAsync(
                        It.IsAny<DateOnly?>(),
                        It.IsAny<bool>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(
                    (DateOnly? dueDate, bool hasManualSchedule, CancellationToken _) =>
                        dueDate.HasValue || hasManualSchedule
                            ? Result<PaymentTerm?>.Success(null)
                            : Result<PaymentTerm?>.ValidationFailure(
                                "Debe definir una fecha de vencimiento, cuotas o una condición de pago para el saldo pendiente."
                            )
                );
            Tenant.Setup(t => t.TenantId).Returns(TenantId);
            Preferences
                .Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                    new OperationalPreferences(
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
                        ElectronicDocuments: new ElectronicDocumentsPreferences(
                            true,
                            3,
                            true,
                            true
                        ),
                        Notifications: new NotificationsPreferences(false, "es")
                    )
                );
            Company.Setup(c => c.CompanyId).Returns(CompanyId);
            Branch.Setup(b => b.BranchId).Returns(BranchId);
            User.Setup(u => u.UserId).Returns(UserId);

            var bp = BusinessPartner.Create(
                TenantId,
                "05",
                "1710034065",
                1,
                "Cliente Test",
                UserId
            );
            BpRepo
                .Setup(r => r.GetByIdAsync(CustomerId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(bp);
            // El mock siempre devuelve `bp`, independientemente del Id pedido — suficiente para
            // este test, que solo crea un draft con un único cliente.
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

            var role = BusinessPartnerRole.Create(TenantId, bp.Id, RoleType.Customer, UserId);
            RoleRepo
                .Setup(r =>
                    r.GetByTypeAsync(
                        It.IsAny<Guid>(),
                        RoleType.Customer,
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(role);

            var pt = PaymentTerm.Create(TenantId, "CONT", "Contado", 1, 0, UserId);
            PtResolver
                .Setup(r =>
                    r.ResolveForSaleAsync(
                        CustomerId,
                        It.IsAny<Guid?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(Result<PaymentTerm>.Success(pt));

            Tax.Setup(t => t.GetVatRateWithNameAsync("10", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TaxRateResult(15m, "IVA 15%"));
            // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4) — por defecto la empresa no es responsable
            // de ningún impuesto especial en ventas (comportamiento por defecto: nunca ICE/IRBPNR
            // falso). Los tests de 5B lo sobreescriben explícitamente cuando lo necesitan.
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

        public CreateSalesDraftHandler BuildHandler() =>
            new(
                Repo.Object,
                BpRepo.Object,
                RoleRepo.Object,
                BpContactRepo.Object,
                BpLocationRepo.Object,
                PtResolver.Object,
                PmRepo.Object,
                ItemRepo.Object,
                EpRepo.Object,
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
                CashSession.Object,
                Preferences.Object,
                CreditPolicy.Object,
                BankAccountRepo.Object,
                Precision,
                SalesCustomerAdvanceTestDoubles.NoAdvances()
            );

        public static CreateSalesDraftCommand ValidCommand() =>
            new(
                CustomerId,
                DateOnly.FromDateTime(DateTime.UtcNow),
                new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }
            );
    }

    [Fact]
    public async Task Con_caja_abierta_crea_la_factura_y_asigna_CashSessionId_y_EmissionPointId_de_la_sesion()
    {
        var f = new Fixture();
        var cashSessionId = Guid.NewGuid();
        var emissionPointId = Guid.NewGuid();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(cashSessionId);
        f.CashSession.Setup(c => c.EmissionPointId).Returns(emissionPointId);
        f.EpRepo.Setup(r =>
                r.GetByIdAsync(emissionPointId, TenantId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((ERP.Domain.Modules.Company.Entities.EmissionPoint?)null);

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var handler = f.BuildHandler();
        var result = await handler.Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured.Should().NotBeNull();
        captured!.CashSessionId.Should().Be(cashSessionId);
        captured.EmissionPointId.Should().Be(emissionPointId);
        captured.BranchId.Should().Be(BranchId);
    }

    [Fact]
    public async Task Fase4_genera_cronograma_automatico_al_crear_el_borrador()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().ContainSingle();
        captured.PaymentSchedules[0].Amount.Should().Be(captured.GrandTotal);
        captured.IsPaymentScheduleManual.Should().BeFalse();
    }

    [Fact]
    public async Task Fase4_Schedule_explicito_persiste_exacto_y_marca_manual()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var issueDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var command = new CreateSalesDraftCommand(
            CustomerId,
            issueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") },
            Schedule: new List<SalesScheduleInput>
            {
                new(1, issueDate.AddDays(15), 60m),
                new(2, issueDate.AddDays(30), 55m),
            }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().HaveCount(2);
        captured.PaymentSchedules.Sum(s => s.Amount).Should().Be(captured.GrandTotal);
        captured.IsPaymentScheduleManual.Should().BeTrue();
    }

    [Theory]
    [InlineData("La condición de pago se encuentra inactiva.")]
    [InlineData("La condición de pago no existe.")]
    public async Task ADR033_rechaza_PaymentTermId_explicito_invalido_aun_con_pago_completo(string error)
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PaymentTerm>.ValidationFailure(error)
            );

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") },
            PaymentTermId: Guid.NewGuid(),
            Payments: [new(Guid.NewGuid(), 115m)]
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(error);
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    // ── SALES-TRANSFER-BANK-ACCOUNT-01 ──────────────────────────────────────────────────────

    private static readonly Guid TransferMethodId = Guid.NewGuid();
    private static readonly Guid BankId = Guid.NewGuid();
    private static readonly Guid AccountingAccountId = Guid.NewGuid();

    private static Domain.Modules.Sales.Entities.PaymentMethod TransferPaymentMethod() =>
        Domain.Modules.Sales.Entities.PaymentMethod.Create(
            TenantId,
            "TRANSFERENCIA",
            "Transferencia Bancaria",
            requiresReference: true,
            isCreditAllowed: false,
            sortOrder: 2,
            createdBy: UserId,
            detailType: Domain.Modules.Sales.Enums.PaymentMethodDetailType.Transfer
        );

    private static ERP.Domain.Modules.Finance.Entities.CompanyBankAccount ActiveBankAccount(
        bool isActive = true
    )
    {
        var bankAccount = ERP.Domain.Modules.Finance.Entities.CompanyBankAccount.Create(
            TenantId,
            CompanyId,
            BankId,
            ERP.Domain.Modules.Finance.Enums.BankAccountType.Checking,
            "2200123456",
            "Cuenta corriente Pichincha",
            AccountingAccountId,
            UserId
        );
        if (!isActive)
            bankAccount.Disable(UserId);
        return bankAccount;
    }

    private static CreateSalesDraftCommand CommandWithTransferPayment(Guid? companyBankAccountId) =>
        new(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") },
            Payments: new List<SalesPaymentInput>
            {
                new(
                    TransferMethodId,
                    115m,
                    Reference: "TRX-001",
                    TransferDetail: new TransferDetailInput(
                        companyBankAccountId,
                        "TRX-001",
                        DateOnly.FromDateTime(DateTime.UtcNow)
                    )
                ),
            }
        );

    [Fact]
    public async Task Transferencia_sin_CompanyBankAccountId_rechaza_el_borrador()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TransferMethodId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TransferPaymentMethod());

        var result = await f.BuildHandler()
            .Handle(CommandWithTransferPayment(companyBankAccountId: null), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("cuenta bancaria destino");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Transferencia_con_cuenta_bancaria_de_otra_empresa_rechaza_el_borrador()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TransferMethodId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TransferPaymentMethod());
        var bankAccountId = Guid.NewGuid();
        f.BankAccountRepo.Setup(r =>
                r.GetByIdAsync(TenantId, bankAccountId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((ERP.Domain.Modules.Finance.Entities.CompanyBankAccount?)null);

        var result = await f.BuildHandler()
            .Handle(CommandWithTransferPayment(bankAccountId), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("no existe o no pertenece a esta empresa");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Transferencia_con_cuenta_bancaria_inactiva_rechaza_el_borrador()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TransferMethodId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TransferPaymentMethod());
        var bankAccount = ActiveBankAccount(isActive: false);
        f.BankAccountRepo.Setup(r =>
                r.GetByIdAsync(TenantId, bankAccount.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(bankAccount);

        var result = await f.BuildHandler()
            .Handle(CommandWithTransferPayment(bankAccount.Id), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("inactiva");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Transferencia_valida_persiste_CompanyBankAccountId_en_el_detalle()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TransferMethodId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TransferPaymentMethod());
        var bankAccount = ActiveBankAccount();
        f.BankAccountRepo.Setup(r =>
                r.GetByIdAsync(TenantId, bankAccount.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(bankAccount);

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler()
            .Handle(CommandWithTransferPayment(bankAccount.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Payments.Should().ContainSingle();
        captured.Payments[0].TransferDetail.Should().NotBeNull();
        captured.Payments[0].TransferDetail!.CompanyBankAccountId.Should().Be(bankAccount.Id);
        captured.Payments[0].TransferDetail!.ReceiptNumber.Should().Be("TRX-001");
    }

    [Fact]
    public async Task TransferDetail_adjunto_a_un_metodo_que_no_es_Transferencia_rechaza_el_borrador()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        var cashMethodId = Guid.NewGuid();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, cashMethodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                Domain.Modules.Sales.Entities.PaymentMethod.Create(
                    TenantId,
                    "EFECTIVO",
                    "Efectivo",
                    requiresReference: false,
                    isCreditAllowed: false,
                    sortOrder: 1,
                    createdBy: UserId
                )
            );

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") },
            Payments: new List<SalesPaymentInput>
            {
                new(
                    cashMethodId,
                    115m,
                    TransferDetail: new TransferDetailInput(
                        Guid.NewGuid(),
                        "TRX-001",
                        new DateOnly(2026, 7, 13)
                    )
                ),
            }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("no admite datos de transferencia");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task SALES_SETTLEMENT_CREDIT_01_sin_default_ni_dueDate_ni_schedule_con_saldo_pendiente_exige_regla_de_credito()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        // Sin PaymentTermId explícito, sin CompanyBpSalesSettings válido para el cliente, sin
        // pagos (saldo pendiente = total), sin dueDate/schedule manual y sin default de empresa —
        // nunca cae al catálogo ("primer registro") ni a un fallback silencioso.
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                Result<PaymentTerm>.ValidationFailure(
                    "Debe seleccionar una condición de pago; no hay una configurada para esta empresa."
                )
            );

        var handler = f.BuildHandler();
        var result = await handler.Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result
            .Error.Should()
            .Be(
                "Debe definir una fecha de vencimiento, cuotas o una condición de pago para el saldo pendiente."
            );
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task ADR033_usa_default_de_CompanyBpSalesSettings_del_cliente()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var defaultPt = PaymentTerm.Create(TenantId, "30D", "Crédito 30 días", 1, 30, UserId);
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.Success(defaultPt));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var handler = f.BuildHandler();
        var result = await handler.Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentTerm.Id.Should().Be(defaultPt.Id);
    }

    [Fact]
    public async Task POS_DISCOUNT_RULES_01_rechaza_descuento_manual_por_linea_si_no_esta_permitido()
    {
        var f = new Fixture();
        f.Preferences.Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new OperationalPreferences(
                    SalesPos: new SalesPosPreferences(
                        true,
                        false,
                        false,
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
                )
            );
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10", DiscountPct: 10m) }
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("no permite aplicar descuentos manuales");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task POS_DISCOUNT_RULES_01_rechaza_descuento_manual_por_linea_por_encima_del_tope()
    {
        var f = new Fixture();
        f.Preferences.Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new OperationalPreferences(
                    SalesPos: new SalesPosPreferences(
                        true,
                        false,
                        true,
                        5m,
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
                )
            );
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10", DiscountPct: 10m) }
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("descuento máximo permitido es 5");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task POS_DISCOUNT_RULES_01_acepta_descuento_manual_por_linea_dentro_del_tope()
    {
        var f = new Fixture();
        f.Preferences.Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new OperationalPreferences(
                    SalesPos: new SalesPosPreferences(
                        true,
                        false,
                        true,
                        20m,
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
                )
            );
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        var emissionPointId = Guid.NewGuid();
        f.CashSession.Setup(c => c.EmissionPointId).Returns(emissionPointId);
        f.EpRepo.Setup(r =>
                r.GetByIdAsync(emissionPointId, TenantId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((ERP.Domain.Modules.Company.Entities.EmissionPoint?)null);
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10", DiscountPct: 10m) }
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
    }

    // ── POS-CASH-TENDERED-01: contrato HTTP de pagos — SalesPaymentInput.TenderedAmount ──────
    // El backend valida el efectivo entregado (no confía en el POS): solo formas de cobro que
    // mueven el cajón, >= importe aplicado, > 0, escala de dinero. Nunca altera el importe aplicado.

    private static readonly PaymentMethod TenderCashMethod = PaymentMethod.Create(
        TenantId,
        "EFECTIVO",
        "Efectivo",
        false,
        false,
        1,
        Guid.NewGuid(),
        affectsPhysicalCash: true
    );
    private static readonly PaymentMethod TenderCardMethod = PaymentMethod.Create(
        TenantId,
        "TARJETA",
        "Tarjeta",
        false,
        false,
        2,
        Guid.NewGuid(),
        affectsPhysicalCash: false
    );

    private static async Task<(
        Result<ERP.Application.Modules.Sales.DTOs.SalesInvoiceDto> Result,
        SalesInvoice? Captured
    )> CreateWithPaymentsAsync(params SalesPaymentInput[] payments)
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TenderCashMethod.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TenderCashMethod);
        f.PmRepo.Setup(r =>
                r.GetByIdAsync(TenantId, TenderCardMethod.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(TenderCardMethod);
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var cmd = Fixture.ValidCommand() with { Payments = payments.ToList() };
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);
        return (result, captured);
    }

    [Fact]
    public async Task Efectivo_entregado_se_persiste_en_el_pago_sin_cambiar_el_importe_aplicado()
    {
        var (result, inv) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCashMethod.Id, 14.66m, TenderedAmount: 20m)
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        var payment = inv!.Payments.Single();
        payment.Amount.Should().Be(14.66m);
        payment.TenderedAmount.Should().Be(20m);
        payment.ChangeAmount.Should().Be(5.34m);
        var dto = result.Value!.Payments.Single();
        dto.TenderedAmount.Should().Be(20m);
        dto.ChangeAmount.Should().Be(5.34m);
        dto.Amount.Should().Be(14.66m, "TenderedAmount nunca incrementa lo cobrado");
    }

    [Fact]
    public async Task Multipago_solo_la_porcion_efectivo_lleva_efectivo_entregado()
    {
        var (result, inv) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCardMethod.Id, 10m),
            new SalesPaymentInput(TenderCashMethod.Id, 4.66m, TenderedAmount: 10m)
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        inv!
            .Payments.Single(p => p.PaymentMethodId == TenderCardMethod.Id)
            .TenderedAmount.Should()
            .BeNull();
        inv.Payments.Single(p => p.PaymentMethodId == TenderCashMethod.Id)
            .ChangeAmount.Should()
            .Be(5.34m);
        inv.Payments.Sum(p => p.Amount).Should().Be(14.66m);
    }

    [Fact]
    public async Task Efectivo_entregado_en_forma_de_cobro_que_no_es_efectivo_se_rechaza()
    {
        var (result, inv) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCardMethod.Id, 14.66m, TenderedAmount: 20m)
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("solo aplica a cobros en efectivo");
        inv.Should().BeNull();
    }

    [Fact]
    public async Task Efectivo_entregado_menor_al_aplicado_se_rechaza()
    {
        var (result, _) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCashMethod.Id, 14.66m, TenderedAmount: 10m)
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("no puede ser menor al monto aplicado");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Efectivo_entregado_cero_o_negativo_se_rechaza(decimal tendered)
    {
        var (result, _) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCashMethod.Id, 14.66m, TenderedAmount: tendered)
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("mayor a cero");
    }

    [Fact]
    public async Task Efectivo_entregado_con_mas_de_dos_decimales_se_rechaza()
    {
        var (result, _) = await CreateWithPaymentsAsync(
            new SalesPaymentInput(TenderCashMethod.Id, 14.66m, TenderedAmount: 20.001m)
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("2 decimales");
    }

    // ── POS-EMISSION-TYPE-SNAPSHOT-01: tipo de emisión snapshot + fail-closed ──────────────

    [Theory]
    [InlineData(ERP.Domain.Modules.Company.Enums.EmissionType.Electronic)]
    [InlineData(ERP.Domain.Modules.Company.Enums.EmissionType.Physical)]
    public async Task El_borrador_toma_el_EmissionType_del_punto_de_emision_de_la_caja(
        ERP.Domain.Modules.Company.Enums.EmissionType type
    )
    {
        var f = new Fixture();
        var ep = ERP.Domain.Modules.Company.Entities.EmissionPoint.Create(
            TenantId,
            CompanyId,
            Guid.NewGuid(),
            "002",
            "Punto 2",
            type,
            false,
            Guid.NewGuid()
        );
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(ep.Id);
        f.EpRepo.Setup(r =>
                r.GetByIdForCompanyAsync(TenantId, CompanyId, ep.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(ep);
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.EmissionType.Should().Be(type);
        captured.EmissionPointId.Should().Be(ep.Id);
    }

    [Fact]
    public async Task Punto_de_emision_inexistente_rechaza_sin_fallback_silencioso_a_Electronic()
    {
        var f = new Fixture();
        var epId = Guid.NewGuid();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(epId);
        f.EpRepo.Setup(r =>
                r.GetByIdForCompanyAsync(TenantId, CompanyId, epId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((ERP.Domain.Modules.Company.Entities.EmissionPoint?)null);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("punto de emisión");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Caja_sin_punto_de_emision_rechaza_sin_crear_la_venta()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns((Guid?)null);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("punto de emisión");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Punto_de_emision_desactivado_rechaza_sin_crear_la_venta()
    {
        var f = new Fixture();
        var ep = ERP.Domain.Modules.Company.Entities.EmissionPoint.Create(
            TenantId,
            CompanyId,
            Guid.NewGuid(),
            "003",
            "Punto 3",
            ERP.Domain.Modules.Company.Enums.EmissionType.Physical,
            false,
            Guid.NewGuid()
        );
        ep.Disable(Guid.NewGuid());
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(ep.Id);
        f.EpRepo.Setup(r =>
                r.GetByIdForCompanyAsync(TenantId, CompanyId, ep.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(ep);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("desactivado");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Sin_caja_abierta_rechaza_con_el_mensaje_esperado()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(false);

        var handler = f.BuildHandler();
        var result = await handler.Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be("No existe una caja abierta para realizar ventas.");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        f.BpRepo.Verify(
            r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never,
            "debe rechazar antes de tocar cualquier otro repositorio si no hay caja abierta"
        );
    }

    // ── SALES-PRESENTATIONS-02 ──────────────────────────────────────────

    private static Item CreateItemWithPackaging()
    {
        var item = Item.Create(
            TenantId,
            "SKU-CAJA",
            "Item con presentación",
            "Item con presentación",
            Guid.NewGuid(),
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(stockControlEnabled: false),
            UserId,
            companyId: CompanyId, nature: ItemNature.Service
        );
        item.ReplacePackagingLevels(
            [
                ("UNIDAD X1", 1, 1m, "UNIT", null, null, true, false, true),
                ("CAJA X12", 2, 12m, "CAJA", null, null, false, false, false),
            ],
            UserId
        );
        return item;
    }

    [Fact]
    public async Task Con_PackagingLevelId_resuelve_ConversionFactor_y_QuantityInBaseUom()
    {
        var f = new Fixture();
        var item = CreateItemWithPackaging();
        var caja = item.PackagingLevels.Single(p => p.Name == "CAJA X12");

        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        // SALES-CONTEXTUAL-PRICING-DRAFT-06B: sin setup explícito de ResolveManyPresentationsAsync — usa el
        // default de la Fixture (diccionario vacío = "sin pricing resuelto"), equivalente al
        // Failure de antes; este test no evalúa el snapshot de pricing, solo la presentación.
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput>
            {
                new(item.Id, "Caja x12", 2m, 120m, "10", PackagingLevelId: caja.Id),
            }
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured.Should().NotBeNull();
        var line = captured!.Lines.Single();
        line.PackagingLevelId.Should().Be(caja.Id);
        line.UomCode.Should().Be("CAJA");
        line.BaseUomCode.Should().Be("UNIT");
        line.ConversionFactor.Should().Be(12m);
        line.Quantity.Should().Be(2m);
        line.QuantityInBaseUom.Should().Be(24m);
    }

    [Fact]
    public async Task Sin_PackagingLevelId_preserva_el_comportamiento_actual_venta_en_unidad_base()
    {
        var f = new Fixture();
        var item = CreateItemWithPackaging();

        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        // SALES-CONTEXTUAL-PRICING-DRAFT-06B: sin setup explícito de ResolveManyPresentationsAsync — usa el
        // default de la Fixture (diccionario vacío = "sin pricing resuelto").
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(item.Id, "Unidad suelta", 5m, 10m, "10") }
        );

        var handler = f.BuildHandler();
        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.PackagingLevelId.Should().BeNull();
        line.UomCode.Should().Be("UNIT");
        line.ConversionFactor.Should().Be(1m);
        line.QuantityInBaseUom.Should().Be(5m);
    }

    // ── SALES-SETTLEMENT-CREDIT-01 ──────────────────────────────────────

    private PaymentMethod CashMethod(Guid id) =>
        PaymentMethod.Create(TenantId, "EFECTIVO", "Efectivo", false, false, 1, UserId);

    private PaymentMethod CreditMethod(Guid id) =>
        PaymentMethod.Create(TenantId, "CREDITO", "Crédito", false, true, 2, UserId);

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public async Task PaymentCondition01_ClienteCredito_PagoCompleto_ResuelveContado(bool explicitTerm, int method)
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        var credit = PaymentTerm.Create(TenantId, "30D", "Credit 30 days", 1, 30, UserId);
        f.PtResolver.Setup(r => r.ResolveForSaleAsync(CustomerId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaymentTerm>.Success(credit));
        var cash = CashMethod(Guid.NewGuid());
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, cash.Id, It.IsAny<CancellationToken>())).ReturnsAsync(cash);
        var bank = ActiveBankAccount();
        f.BankAccountRepo.Setup(r => r.GetByIdAsync(TenantId, bank.Id, It.IsAny<CancellationToken>())).ReturnsAsync(bank);
        var transfer = TransferPaymentMethod();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, transfer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(transfer);
        var payments = method == 0 ? new List<SalesPaymentInput> { new(cash.Id, 115m) }
            : new List<SalesPaymentInput> { new(transfer.Id, method == 1 ? 115m : 75m,
                Reference: "TRX", TransferDetail: new(bank.Id, "TRX", new DateOnly(2026, 12, 7))) };
        if (method == 2) payments.Add(new(cash.Id, 40m));
        SalesInvoice? saved = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => saved = inv).Returns(Task.CompletedTask);
        var result = await f.BuildHandler().Handle(new CreateSalesDraftCommand(
            CustomerId, new DateOnly(2026, 12, 7), [new(null, "Producto", 1m, 100m, "10")],
            DueDate: new DateOnly(2027, 1, 6), PaymentTermId: explicitTerm ? credit.Id : null,
            Payments: payments), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(result.Error);
        saved!.CreditTermDays.Should().Be(0);
        saved.PaymentTerm.Installments.Should().Be(1);
        saved.PaymentSchedules.Should().BeEmpty();
        saved.DueDate.Should().BeNull();
        saved.GrandTotal.Should().Be(115m);
        credit.TotalDays.Should().Be(30);
    }

    [Fact]
    public async Task A_Contado_completo_en_efectivo_no_exige_condicion_de_pago_ni_genera_cronograma()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        // Sin default de cliente ni de empresa — un pago que cubre el total no debe necesitarlos.
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        var cashMethodId = Guid.NewGuid();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, cashMethodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CashMethod(cashMethodId));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") },
            Payments: new List<SalesPaymentInput> { new(cashMethodId, 115m) }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().BeEmpty();
        captured.Payments.Should().ContainSingle();
    }

    [Fact]
    public async Task F_Pago_parcial_con_dueDate_manual_genera_cronograma_por_el_saldo_pendiente()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        var cashMethodId = Guid.NewGuid();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, cashMethodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CashMethod(cashMethodId));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var issueDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var command = new CreateSalesDraftCommand(
            CustomerId,
            issueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }, // total 115
            DueDate: issueDate.AddDays(30),
            Payments: new List<SalesPaymentInput> { new(cashMethodId, 60m) }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().ContainSingle();
        captured.PaymentSchedules[0].Amount.Should().Be(55m); // 115 - 60
        captured.PaymentSchedules[0].DueDate.Should().Be(issueDate.AddDays(30));
    }

    [Fact]
    public async Task G_Pago_parcial_con_schedule_manual_usa_el_saldo_pendiente_no_el_total()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        var cashMethodId = Guid.NewGuid();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, cashMethodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CashMethod(cashMethodId));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var issueDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var command = new CreateSalesDraftCommand(
            CustomerId,
            issueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }, // total 115
            Payments: new List<SalesPaymentInput> { new(cashMethodId, 60m) },
            Schedule: new List<SalesScheduleInput>
            {
                new(1, issueDate.AddDays(15), 30m),
                new(2, issueDate.AddDays(30), 25m),
            }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().HaveCount(2);
        captured.PaymentSchedules.Sum(s => s.Amount).Should().Be(55m); // saldo pendiente, no el total (115)
        captured.IsPaymentScheduleManual.Should().BeTrue();
    }

    [Fact]
    public async Task H_Credito_puro_con_dueDate_genera_cronograma_por_el_total()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var issueDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var command = new CreateSalesDraftCommand(
            CustomerId,
            issueDate,
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }, // total 115
            DueDate: issueDate.AddDays(45)
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentSchedules.Should().ContainSingle();
        captured.PaymentSchedules[0].Amount.Should().Be(captured.GrandTotal);
        captured.Payments.Should().BeEmpty();
    }

    [Fact]
    public async Task L_Default_de_empresa_cubre_saldo_pendiente_cuando_el_cliente_no_tiene_default()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        var companyPt = PaymentTerm.Create(TenantId, "30D", "Crédito 30 días", 1, 30, UserId);
        f.CreditPolicy.Setup(p =>
                p.ResolveCompanyOrManualAsync(null, false, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm?>.Success(companyPt));

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(Fixture.ValidCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.PaymentTerm.Id.Should().Be(companyPt.Id);
        captured.PaymentSchedules.Should().ContainSingle();
        captured.PaymentSchedules[0].Amount.Should().Be(captured.GrandTotal);
    }

    [Fact]
    public async Task N_Metodo_credito_no_cuenta_como_pago_aplicado_deja_saldo_pendiente()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        // Sin default de cliente/empresa ni dueDate/schedule — si "Crédito" contara como pago
        // real, el saldo quedaría en 0 y esto pasaría sin exigir nada. Debe rechazar.
        f.PtResolver.Setup(r =>
                r.ResolveForSaleAsync(CustomerId, null, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Result<PaymentTerm>.ValidationFailure("no configurada"));

        var creditMethodId = Guid.NewGuid();
        f.PmRepo.Setup(r => r.GetByIdAsync(TenantId, creditMethodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreditMethod(creditMethodId));

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }, // total 115
            Payments: new List<SalesPaymentInput> { new(creditMethodId, 115m) }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result
            .Error.Should()
            .Be(
                "Debe definir una fecha de vencimiento, cuotas o una condición de pago para el saldo pendiente."
            );
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    // ── SALES-HISTORICAL-PRICING-SNAPSHOT-01 ────────────────────────────

    [Fact]
    public async Task Congela_el_snapshot_comercial_historico_con_bodega_costo_y_pricing_resueltos()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var item = Item.Create(
            TenantId,
            "SKU-HIST",
            "Item con historial",
            "Item con historial",
            Guid.NewGuid(),
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(stockControlEnabled: true),
            UserId,
            companyId: CompanyId
        );
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        var warehouse = ERP.Domain.Modules.Inventory.Entities.Warehouse.Create(
            TenantId,
            BranchId,
            "Bodega Central",
            "BOD-01",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            UserId,
            CompanyId
        );
        f.WarehouseRepo.Setup(r =>
                r.GetByIdAsync(TenantId, warehouse.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(warehouse);
        // SalesWarehouseGuard (A6) resuelve la bodega con scope de empresa antes de crear la venta.
        f.WarehouseRepo.Setup(r =>
                r.GetByIdForCompanyAsync(TenantId, CompanyId, warehouse.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(warehouse);

        var priceListId = Guid.NewGuid();
        // SALES-CONTEXTUAL-PRICING-DRAFT-06B: ResolveManyPresentationsAsync en batch, no ResolveAsync por
        // ítem — mismo PricingResult que antes, ahora envuelto en el diccionario por ItemId.
        f.Pricing.Setup(p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.Presentations.Contains(new PresentationPriceKey(item.Id, null))),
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
                            priceListId,
                            "MAYORISTA",
                            "Lista Mayorista",
                            "USD",
                            BasePrice: 100m,
                            RuleApplied: "PercentDiscount:5 (lista)",
                            UnitPrice: 95m,
                            RuleDescription: "Descuento 5% (regla general)"
                        ),
                    }
                )
            );

        f.CostService.Setup(s =>
                s.ObtenerCostoPromedioAsync(
                    TenantId,
                    item.Id,
                    warehouse.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(60.5m);

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput>
            {
                new(item.Id, "Item con historial", 3m, 95m, "10", WarehouseId: warehouse.Id),
            }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();

        line.WarehouseName.Should().Be("Bodega Central");
        line.UnitCostAtSale.Should().Be(60.5m);
        line.TotalCostAtSale.Should().Be(60.5m * line.QuantityInBaseUom);
        // BUGFIX-SALES-LIST-PRICE-AT-SALE-BASE-PRICE-01: ListPriceAtSale es el PVP/precio base
        // ANTES de cualquier descuento (BasePrice=100), nunca el precio ya descontado por la
        // regla (UnitPrice=95) — antes de este fix ambos quedaban en 95, ocultando que sí hubo
        // un descuento de regla real.
        line.ListPriceAtSale.Should().Be(100m);
        line.UnitPrice.Should().Be(95m);
        line.ListPriceAtSale.Should().NotBe(line.UnitPrice);
        line.PriceListId.Should().Be(priceListId);
        line.PriceListName.Should().Be("Lista Mayorista");
        line.PricingSource.Should().Be("PercentDiscount:5 (lista)");
        line.DiscountSource.Should().Be("PricingRule");
        line.DiscountDescription.Should().Be("Descuento 5% (regla general)");

        // GET /api/v1/sales/{id} — GetSalesInvoiceByIdHandler debe exponer exactamente lo ya
        // congelado en la línea (SalesMapper.MapDetail), sin recalcular nada.
        var repo = new Mock<ISalesInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, captured.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(captured);
        var edocRepo =
            new Mock<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>();
        edocRepo
            .Setup(r =>
                r.GetBySourceAsync(TenantId, "Sales", captured.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (ERP.Domain.Modules.ElectronicDocuments.Entities.ElectronicDocument?)null
            );

        var getHandler = new GetSalesInvoiceByIdHandler(
            repo.Object,
            edocRepo.Object,
            f.Tenant.Object,
            f.Branch.Object
        );
        var getResult = await getHandler.Handle(
            new GetSalesInvoiceByIdQuery(captured.Id),
            CancellationToken.None
        );

        getResult.IsSuccess.Should().BeTrue(getResult.Error);
        var lineDto = getResult.Value!.Lines.Single();
        lineDto.WarehouseName.Should().Be("Bodega Central");
        lineDto.UnitCostAtSale.Should().Be(60.5m);
        // La query de detalle expone exactamente lo persistido en el Draft — sin recalcular.
        lineDto.ListPriceAtSale.Should().Be(100m);
        lineDto.PriceListName.Should().Be("Lista Mayorista");
        lineDto.PricingSource.Should().Be("PercentDiscount:5 (lista)");
        lineDto.DiscountSource.Should().Be("PricingRule");
        lineDto.DiscountDescription.Should().Be("Descuento 5% (regla general)");
    }

    // ── SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01 (Fase 6D) — descuento de regla confiable ──

    [Fact]
    public async Task Regla_del_catalogo_sin_rebaja_real_no_marca_DiscountSource_PricingRule()
    {
        // Caso exacto del bug confirmado en auditoría: RuleApplied != null (la regla existe en el
        // catálogo del Pricing Engine), pero BasePrice == UnitPrice — no hubo ninguna rebaja
        // económica real. Antes de este fix, discount_description quedaba poblado ("Descuento 5%
        // (regla general)") aunque list_price_at_sale == unit_price.
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var item = Item.Create(
            TenantId,
            "SKU-NO-REBAJA",
            "Item sin rebaja real",
            "Item sin rebaja real",
            Guid.NewGuid(),
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(stockControlEnabled: false),
            UserId,
            companyId: CompanyId, nature: ItemNature.Service
        );
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        // SALES-CONTEXTUAL-PRICING-DRAFT-06B: ResolveManyPresentationsAsync en batch, no ResolveAsync por
        // ítem — mismo PricingResult que antes, ahora envuelto en el diccionario por ItemId.
        f.Pricing.Setup(p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.Presentations.Contains(new PresentationPriceKey(item.Id, null))),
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
                            Guid.NewGuid(),
                            "MAYORISTA",
                            "Lista Mayorista",
                            "USD",
                            BasePrice: 2.00m,
                            RuleApplied: "PercentDiscount:5 (lista)",
                            UnitPrice: 2.00m,
                            RuleDescription: "Descuento 5% (regla general)"
                        ),
                    }
                )
            );

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(item.Id, "Item sin rebaja real", 1m, 2.00m, "10") }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.ListPriceAtSale.Should().Be(2.00m);
        line.UnitPrice.Should().Be(2.00m);
        // PricingSource conserva la trazabilidad técnica de la regla (sin cambios) — solo
        // DiscountSource/DiscountDescription (semántica comercial) no deben mentir.
        line.PricingSource.Should().Be("PercentDiscount:5 (lista)");
        line.DiscountSource.Should().BeNull();
        line.DiscountDescription.Should().BeNull();
    }

    [Fact]
    public async Task Descuento_manual_de_linea_marca_DiscountSource_Manual_con_texto_legible()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10", DiscountPct: 5m) }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.DiscountSource.Should().Be("Manual");
        line.DiscountDescription.Should().Be("Descuento manual de 5% aplicado en la línea.");
        // Sin ItemId no hay Pricing Engine resuelto — ListPriceAtSale/PricingSource quedan null,
        // nunca inventados.
        line.ListPriceAtSale.Should().BeNull();
        line.PricingSource.Should().BeNull();
        // Línea sin ItemId: el ítem no controla inventario aquí (no aplica bodega/costo) —
        // ningún dato de stock se fabrica.
        line.WarehouseName.Should().BeNull();
        line.UnitCostAtSale.Should().BeNull();
        line.TotalCostAtSale.Should().BeNull();
    }

    // ── SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01 (Fase 6E) — CustomerSnapshot completo ──

    [Fact]
    public async Task Cliente_con_contacto_y_ubicacion_primarios_congela_email_y_direccion_en_el_snapshot()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        var bp = BusinessPartner.Create(
            TenantId,
            "05",
            "1710034065",
            1,
            "Cliente Con Datos",
            UserId
        );
        f.BpRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(bp);

        // El resolver se invoca con cmd.CustomerId (la constante CustomerId de la clase), no con
        // bp.Id — BpRepo.GetByIdAsync está mockeado con It.IsAny<Guid>() y siempre devuelve `bp`,
        // pero BpContactRepo/BpLocationRepo se consultan por el Id real pedido en el comando.
        var contact = BusinessPartnerContact.Create(
            TenantId,
            CustomerId,
            "Juan",
            ContactRole.Billing,
            UserId,
            email: "juan@cliente-test.com",
            isPrimary: true
        );
        f.BpContactRepo.Setup(r =>
                r.GetByBusinessPartnerAsync(CustomerId, true, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new[] { contact });

        var location = BusinessPartnerLocation.Create(
            TenantId,
            CustomerId,
            "Matriz",
            LocationType.Matrix,
            LocationPurpose.Fiscal,
            "Av. Siempre Viva 123",
            UserId,
            isPrimary: true
        );
        f.BpLocationRepo.Setup(r =>
                r.GetByBusinessPartnerAsync(CustomerId, true, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new[] { location });

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Customer.Email.Should().Be("juan@cliente-test.com");
        captured.Customer.Address.Should().Be("Av. Siempre Viva 123");
    }

    [Fact]
    public async Task Cliente_sin_contacto_ni_ubicacion_congela_snapshot_sin_fallar()
    {
        var f = new Fixture();
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        // Fixture por defecto ya deja BpContactRepo/BpLocationRepo devolviendo listas vacías.

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var command = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1, 100m, "10") }
        );

        var result = await f.BuildHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Customer.Email.Should().BeNull();
        captured.Customer.Address.Should().BeNull();
    }

    [Fact]
    public void El_cliente_nunca_puede_enviar_EmissionPointId_ni_CashSessionId()
    {
        typeof(CreateSalesDraftCommand)
            .GetProperty("EmissionPointId")
            .Should()
            .BeNull(
                "el punto de emisión se resuelve desde ICurrentCashSession, nunca desde el cliente"
            );
        typeof(CreateSalesDraftCommand)
            .GetProperty("CashSessionId")
            .Should()
            .BeNull(
                "la sesión de caja se resuelve desde ICurrentCashSession, nunca desde el cliente"
            );
    }

    // ── SALES-CONTEXTUAL-PRICING-DRAFT-06B ──────────────────────────────────────────────────
    // Create y Update comparten SalesLineBuilder.BuildAsync, así que estos escenarios validan
    // que el snapshot comercial de la línea (PriceListId/PriceListName/ListPriceAtSale/
    // PricingSource/DiscountSource/DiscountDescription) sale exclusivamente del PricingResult
    // contextual (PricingContext/PresentationPricingBatchContext con CustomerId), nunca de una lista
    // resuelta dentro de Sales. Nota: CustomerId es un Guid no-nullable tanto en
    // CreateSalesDraftCommand como en UpdateSalesDraftCommand — el escenario "CustomerId null
    // si el dominio lo permite" no aplica estructuralmente en Sales y no se fuerza con un test.

    private Item CreateContextualItem(string sku = "SKU-CTX") =>
        Item.Create(
            TenantId,
            sku,
            "Item contextual",
            "Item contextual",
            Guid.NewGuid(),
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(maxDiscountPercent: 20m),
            ItemStockConfig.Create(stockControlEnabled: false),
            UserId,
            companyId: CompanyId, nature: ItemNature.Service
        );

    private static CreateSalesDraftCommand CommandFor(Item item, decimal unitPrice) =>
        new(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(item.Id, "Item contextual", 1, unitPrice, "10") }
        );

    private static void SetupOpenCash(Fixture f)
    {
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
    }

    private static void SetupPricing(Fixture f, Item item, PricingResult pricing) =>
        f
            .Pricing.Setup(p =>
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
                        new Dictionary<Guid, PricingResult> { [item.Id] = pricing }
                )
            );

    [Fact]
    public async Task Escenario1_cliente_MAYORISTA_con_item_asignado_congela_snapshot_MAYORISTA()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var priceListId = Guid.NewGuid();
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                priceListId,
                "MAYORISTA",
                "Lista Mayorista",
                "USD",
                BasePrice: 100m,
                RuleApplied: "PriceListItem (lista)",
                UnitPrice: 90m,
                RuleDescription: "Precio de lista MAYORISTA"
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 90m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.PriceListId.Should().Be(priceListId);
        line.PriceListName.Should().Be("Lista Mayorista");
        line.ListPriceAtSale.Should().Be(100m);
    }

    [Fact]
    public async Task Escenario2_item_no_en_lista_del_cliente_pero_si_en_Default_usa_snapshot_Default()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var defaultListId = Guid.NewGuid();
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                defaultListId,
                "DEFAULT",
                "Lista General",
                "USD",
                BasePrice: 50m,
                RuleApplied: null,
                UnitPrice: 50m
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 50m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.PriceListId.Should().Be(defaultListId);
        line.PriceListName.Should().Be("Lista General");
    }

    [Fact]
    public async Task Escenario3_item_en_ninguna_lista_usa_PVP_con_PriceListId_null()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                null,
                "PVP",
                "Precio de venta al público",
                "USD",
                BasePrice: 30m,
                RuleApplied: null,
                UnitPrice: 30m
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 30m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.PriceListId.Should().BeNull();
        line.PriceListName.Should().Be("Precio de venta al público");
    }

    [Fact]
    public async Task Escenario4_excepcion_de_cliente_en_la_lista_congela_snapshot_de_la_excepcion()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var priceListId = Guid.NewGuid();
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                priceListId,
                "MAYORISTA",
                "Lista Mayorista",
                "USD",
                BasePrice: 100m,
                RuleApplied: "PriceListItemException (excepción cliente)",
                UnitPrice: 70m,
                RuleDescription: "Precio de excepción para este cliente"
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 70m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.DiscountDescription.Should().Be("Precio de excepción para este cliente");
        line.ListPriceAtSale.Should().Be(100m);
    }

    [Fact]
    public async Task Escenario5_cliente_sin_lista_asignada_usa_Default()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var defaultListId = Guid.NewGuid();
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                defaultListId,
                "DEFAULT",
                "Lista General",
                "USD",
                BasePrice: 40m,
                RuleApplied: null,
                UnitPrice: 40m
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 40m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().PriceListId.Should().Be(defaultListId);
    }

    [Fact]
    public async Task Escenario9a_precio_manual_dentro_del_descuento_maximo_se_conserva_sin_sobrescribir()
    {
        // El UnitPrice enviado por el frontend (manual, 85 — 15% de descuento sobre 100, dentro
        // del MaxDiscountPercent=20 configurado en CreateContextualItem) debe persistir tal cual,
        // aunque el PricingResult contextual devuelva un UnitPrice distinto (95).
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                Guid.NewGuid(),
                "MAYORISTA",
                "Lista Mayorista",
                "USD",
                BasePrice: 100m,
                RuleApplied: "PercentDiscount:5 (lista)",
                UnitPrice: 95m
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 85m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().UnitPrice.Should().Be(85m);
    }

    [Fact]
    public async Task Escenario9b_precio_manual_que_excede_el_descuento_maximo_es_rechazado()
    {
        // Referencia contextual = 95 (UnitPrice del PricingResult). MaxDiscountPercent=20 =>
        // mínimo permitido = 95 * 0.80 = 76. Un UnitPrice manual de 50 debe seguir rechazándose,
        // igual que antes de 06B — solo cambió DE DÓNDE sale la referencia (contextual en vez de
        // la resolución sin cliente), no la regla de validación en sí.
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                Guid.NewGuid(),
                "MAYORISTA",
                "Lista Mayorista",
                "USD",
                BasePrice: 100m,
                RuleApplied: "PercentDiscount:5 (lista)",
                UnitPrice: 95m
            )
        );

        var result = await f.BuildHandler().Handle(CommandFor(item, 50m), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("descuento máximo");
        f.Repo.Verify(
            r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Escenario10_pasa_CustomerId_del_comando_al_PricingBatchContext_fail_closed()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPricing(
            f,
            item,
            new PricingResult(item.Id, null, "PVP", "PVP", "USD", 10m, null, 10m)
        );
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 10m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.CustomerId == CustomerId),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    // ── SALES-PRICING-TRACEABILITY-SNAPSHOT-07B ─────────────────────────────────────────────
    // CustomerPreferredPriceListId/Name (cabecera) y SelectionSource (línea) — snapshot histórico
    // resuelto vía IPriceListSelectionResolver (mismo servicio de Pricing que ya consulta
    // PricingResolver internamente), nunca PriceListCustomer directo desde Sales.

    private static void SetupPreferredList(Fixture f, PriceListSelectionResult? candidate) =>
        f
            .PriceListSelection.Setup(p =>
                p.ResolveAsync(CustomerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                candidate is null ? Array.Empty<PriceListSelectionResult>() : new[] { candidate }
            );

    [Fact]
    public async Task Escenario07B_1_cliente_con_MAYORISTA_pero_ningun_item_la_usa_cabecera_conserva_MAYORISTA()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var mayoristaId = Guid.NewGuid();
        var defaultListId = Guid.NewGuid();
        // El cliente SÍ tiene MAYORISTA asignada (candidato Customer)...
        SetupPreferredList(
            f,
            new PriceListSelectionResult(
                mayoristaId,
                "MAYORISTA001",
                PriceListSelectionSource.Customer
            )
        );
        // ...pero el ítem no está asignado ahí — PricingResolver cae a CompanyDefault para la línea.
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                defaultListId,
                "DEFAULT",
                "Lista General",
                "USD",
                BasePrice: 50m,
                RuleApplied: null,
                UnitPrice: 50m,
                SelectionSource: PriceListSelectionSource.CompanyDefault
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 50m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.CustomerPreferredPriceListId.Should().Be(mayoristaId);
        captured.CustomerPreferredPriceListName.Should().Be("MAYORISTA001");
        // SALES-PRICING-TRACEABILITY-VERSION-07B1: toda factura nueva queda marcada v1.
        captured.PricingTraceabilityVersion.Should().Be(1);
        var line = captured.Lines.Single();
        line.PriceListId.Should().Be(defaultListId);
        line.SelectionSource.Should().Be("CompanyDefault");
    }

    [Fact]
    public async Task Escenario07B_2_item_usa_la_lista_del_cliente_SelectionSource_Customer()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var listId = Guid.NewGuid();
        SetupPreferredList(
            f,
            new PriceListSelectionResult(listId, "MAYORISTA001", PriceListSelectionSource.Customer)
        );
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                listId,
                "MAYORISTA001",
                "MAYORISTA001",
                "USD",
                BasePrice: 100m,
                RuleApplied: "PriceListItem (lista)",
                UnitPrice: 90m,
                SelectionSource: PriceListSelectionSource.Customer
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 90m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().SelectionSource.Should().Be("Customer");
    }

    [Fact]
    public async Task Escenario07B_3_fallback_a_CompanyDefault_SelectionSource_CompanyDefault()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPreferredList(f, null); // cliente sin lista propia
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                Guid.NewGuid(),
                "GENERAL",
                "Lista General",
                "USD",
                BasePrice: 40m,
                RuleApplied: null,
                UnitPrice: 40m,
                SelectionSource: PriceListSelectionSource.CompanyDefault
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 40m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().SelectionSource.Should().Be("CompanyDefault");
        captured.CustomerPreferredPriceListId.Should().BeNull();
        captured.CustomerPreferredPriceListName.Should().BeNull();
        // SALES-PRICING-TRACEABILITY-VERSION-07B1: version=1 confirma que el null de arriba es
        // "cliente sin lista" real, no trazabilidad no capturada.
        captured.PricingTraceabilityVersion.Should().Be(1);
    }

    [Fact]
    public async Task Escenario07B_4_PVP_sin_ninguna_lista_SelectionSource_null()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPreferredList(f, null);
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                null,
                "PVP",
                "Precio de venta al público",
                "USD",
                BasePrice: 25m,
                RuleApplied: null,
                UnitPrice: 25m,
                SelectionSource: null
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 25m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().SelectionSource.Should().BeNull();
        captured.Lines.Single().PriceListId.Should().BeNull();
        // SALES-PRICING-TRACEABILITY-VERSION-07B1: version=1 confirma que el null de
        // SelectionSource es PVP real, no trazabilidad no capturada.
        captured.PricingTraceabilityVersion.Should().Be(1);
    }

    [Fact]
    public async Task Escenario07B_5_renombrar_o_desactivar_la_lista_despues_no_altera_el_snapshot()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        var listId = Guid.NewGuid();
        SetupPreferredList(
            f,
            new PriceListSelectionResult(listId, "MAYORISTA001", PriceListSelectionSource.Customer)
        );
        SetupPricing(
            f,
            item,
            new PricingResult(
                item.Id,
                listId,
                "MAYORISTA001",
                "MAYORISTA001",
                "USD",
                BasePrice: 100m,
                RuleApplied: null,
                UnitPrice: 100m,
                SelectionSource: PriceListSelectionSource.Customer
            )
        );
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);
        await f.BuildHandler().Handle(CommandFor(item, 100m), CancellationToken.None);

        // La lista "cambia de nombre" después de vender — el snapshot ya persistido no se
        // recalcula ni vuelve a consultar Pricing al leer la factura (GetSalesInvoiceByIdHandler
        // solo mapea lo que ya está en el agregado, ver SalesMapper.ToDto).
        f.PriceListSelection.Setup(p => p.ResolveAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new[]
                {
                    new PriceListSelectionResult(
                        listId,
                        "MAYORISTA001-RENOMBRADA",
                        PriceListSelectionSource.Customer
                    ),
                }
            );

        var repo = new Mock<ISalesInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, captured!.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(captured);
        var edocRepo =
            new Mock<ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository>();
        edocRepo
            .Setup(r =>
                r.GetBySourceAsync(TenantId, "Sales", captured!.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                (ERP.Domain.Modules.ElectronicDocuments.Entities.ElectronicDocument?)null
            );
        var getHandler = new GetSalesInvoiceByIdHandler(
            repo.Object,
            edocRepo.Object,
            f.Tenant.Object,
            f.Branch.Object
        );

        var getResult = await getHandler.Handle(
            new GetSalesInvoiceByIdQuery(captured!.Id),
            CancellationToken.None
        );

        getResult.IsSuccess.Should().BeTrue(getResult.Error);
        getResult.Value!.CustomerPreferredPriceListName.Should().Be("MAYORISTA001");
        getResult.Value!.Lines.Single().PriceListName.Should().Be("MAYORISTA001");
    }

    [Fact]
    public async Task Escenario07B_8_TenantCompany_fail_closed_resuelve_una_sola_vez_con_el_cliente_correcto()
    {
        var f = new Fixture();
        SetupOpenCash(f);
        var item = CreateContextualItem();
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        SetupPreferredList(f, null);
        SetupPricing(
            f,
            item,
            new PricingResult(item.Id, null, "PVP", "PVP", "USD", 10m, null, 10m)
        );
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler().Handle(CommandFor(item, 10m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        // Ambiente Tenant+Company se resuelve dentro de IPriceListSelectionResolver (misma
        // garantía fail-closed que PricingResolver ya tiene, ver PricingContextualResolutionTests)
        // — Sales solo debe pasar el CustomerId correcto, una sola vez por request.
        f.PriceListSelection.Verify(
            p => p.ResolveAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    // ── SALES-PRICING-TRACEABILITY-VERSION-07B1 ─────────────────────────────────────────────

    [Fact]
    public void Escenario07B1_documento_legacy_sin_snapshot_de_pricing_queda_en_version_null()
    {
        // Una factura creada ANTES de 07B nunca llamó SetPreferredPriceListSnapshot — no hay
        // backfill, así que PricingTraceabilityVersion se queda null para siempre. Ese null NUNCA
        // debe leerse como "sin lista preferente": significa "no se sabe".
        var legacyInvoice = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            ERP.Domain.Modules.Sales.ValueObjects.CustomerSnapshot.Create(
                "Cliente Legacy",
                "1710034065",
                "05"
            ),
            invoiceNumber: "LEGACY-001",
            issueDate: DateOnly.FromDateTime(DateTime.UtcNow),
            createdBy: UserId,
            paymentTerm: ERP.Domain.Modules.Sales.ValueObjects.PaymentTermSnapshot.Create(
                Guid.NewGuid(),
                "Contado",
                1,
                0
            ),
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Physical
        );

        legacyInvoice.PricingTraceabilityVersion.Should().BeNull();
        legacyInvoice.CustomerPreferredPriceListId.Should().BeNull();
        legacyInvoice.CustomerPreferredPriceListName.Should().BeNull();
    }

    // ── ERP-PRECISION-OPERATIONAL-05B ─────────────────────────────────────────

    private static ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider PolicyWith(
        Func<
            ERP.Application.Modules.Companies.UseCases.PrecisionPolicy.EffectivePrecisionPolicyDto,
            ERP.Application.Modules.Companies.UseCases.PrecisionPolicy.EffectivePrecisionPolicyDto
        > customize
    )
    {
        var mock = new Mock<ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider>();
        mock.Setup(p => p.GetEffectiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(customize(PrecisionPolicyTestDouble.DefaultDto()));
        return mock.Object;
    }

    private static async Task<SalesInvoice> CreateDraftWithQuantityAsync(
        ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider? precision,
        decimal quantity
    )
    {
        var f = new Fixture();
        if (precision is not null)
            f.Precision = precision;
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());

        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var cmd = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", quantity, 1m, "10") }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        return captured!;
    }

    // SALES-OPERATIONAL-PRECISION-01 — cambio de contrato: estas dos pruebas enviaban 1.1234567
    // (7 decimales) y esperaban que el borrador se aceptara, redondeando solo QuantityInBaseUom
    // mientras Quantity quedaba con 7 decimales (fuera de la política y de la columna numeric(20,6)).
    // Ahora la cantidad fuera de escala se rechaza (ver pruebas de escala más abajo); aquí se
    // conserva lo que sí es contrato: la cantidad dentro de escala se persiste tal cual y la
    // cantidad base es su producto exacto por el factor (ADR-053 §21).
    [Fact]
    public async Task Cantidad_base_de_la_linea_es_exacta_con_quantityDecimals_6()
    {
        var invoice = await CreateDraftWithQuantityAsync(
            PolicyWith(p => p with { QuantityDecimals = 6 }),
            1.123457m
        );

        invoice.Lines.Single().Quantity.Should().Be(1.123457m);
        invoice.Lines.Single().QuantityInBaseUom.Should().Be(1.123457m);
    }

    [Fact]
    public async Task Cantidad_base_de_la_linea_con_perfil_Estandar_es_exacta()
    {
        var invoice = await CreateDraftWithQuantityAsync(null, 1.1235m);

        invoice.Lines.Single().Quantity.Should().Be(1.1235m);
        invoice.Lines.Single().QuantityInBaseUom.Should().Be(1.1235m);
    }

    /// <summary>
    /// ADR-053 §21: cantidad válida según la política × factor de presentación fraccionario válido →
    /// QuantityInBaseUom es el producto exacto (sin redondear a quantityDecimals); Quantity y
    /// ConversionFactor se conservan exactos.
    /// </summary>
    [Theory]
    [InlineData((short)4, (short)6, "1.2345", "1.333333", "1.6459995885")] // Estándar
    [InlineData((short)6, (short)8, "1.234567", "1.33333333", "1.64608932921811")] // Alta precisión
    public async Task Cantidad_base_con_factor_fraccionario_es_el_producto_exacto(
        short quantityDecimals,
        short factorDecimals,
        string quantityText,
        string factorText,
        string expectedBaseText
    )
    {
        var quantity = decimal.Parse(quantityText, System.Globalization.CultureInfo.InvariantCulture);
        var factor = decimal.Parse(factorText, System.Globalization.CultureInfo.InvariantCulture);
        var expectedBase = decimal.Parse(
            expectedBaseText,
            System.Globalization.CultureInfo.InvariantCulture
        );
        var item = CreateItemWithPackaging();
        item.ReplacePackagingLevels(
            [
                ("UNIDAD X1", 1, 1m, "UNIT", null, null, true, false, true),
                ("PAQUETE", 2, factor, "PAQ", null, null, false, false, false),
            ],
            UserId
        );
        var paquete = item.PackagingLevels.Single(p => p.Name == "PAQUETE");

        var f = new Fixture
        {
            Precision = PolicyWith(p =>
                p with
                {
                    QuantityDecimals = quantityDecimals,
                    ConversionFactorDecimals = factorDecimals,
                }
            ),
        };
        f.ItemRepo.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var result = await f.BuildHandler()
            .Handle(
                new CreateSalesDraftCommand(
                    CustomerId,
                    DateOnly.FromDateTime(DateTime.UtcNow),
                    new List<SalesLineInput>
                    {
                        new(item.Id, "Paquete", quantity, 10m, "10", PackagingLevelId: paquete.Id),
                    }
                ),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = captured!.Lines.Single();
        line.Quantity.Should().Be(quantity);
        line.ConversionFactor.Should().Be(factor);
        line.QuantityInBaseUom.Should().Be(expectedBase);
    }

    // ── SALES-OPERATIONAL-PRECISION-01: escala de cantidad y % de descuento por empresa ──────

    public static TheoryData<string, short, short> PrecisionProfiles =>
        new()
        {
            { "StandardCommercial", 4, 2 },
            { "HighPrecision", 6, 4 },
            { "Custom", 0, 3 },
        };

    private static ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider Profile(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    ) =>
        PolicyWith(p =>
            p with
            {
                ProfileType = profile,
                QuantityDecimals = quantityDecimals,
                PercentageDecimals = percentageDecimals,
            }
        );

    /// <summary>1 + 10^-decimals: el valor con exactamente <paramref name="decimals"/> decimales.</summary>
    private static decimal AtScale(short decimals) => 1m + 1m / Pow10(decimals);

    /// <summary>1 + 10^-(decimals+1): un decimal más de lo permitido.</summary>
    private static decimal BeyondScale(short decimals) => 1m + 1m / Pow10(decimals + 1);

    private static decimal Pow10(int exponent)
    {
        var value = 1m;
        for (var i = 0; i < exponent; i++)
            value *= 10m;
        return value;
    }

    private static async Task<(Result<SalesInvoiceDto> Result, SalesInvoice? Captured)> CreateDraftAsync(
        ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider precision,
        decimal quantity,
        decimal discountPct
    )
    {
        var f = new Fixture { Precision = precision };
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var cmd = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput>
            {
                new(null, "Producto Test", quantity, 1m, "10", DiscountPct: discountPct),
            }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);
        return (result, captured);
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task Cantidad_y_descuento_dentro_de_la_escala_de_la_empresa_se_aceptan_sin_alterarse(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var quantity = AtScale(quantityDecimals);
        var discount = AtScale(percentageDecimals);

        var (result, captured) = await CreateDraftAsync(
            Profile(profile, quantityDecimals, percentageDecimals),
            quantity,
            discount
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().Quantity.Should().Be(quantity);
        captured.Lines.Single().DiscountPct.Should().Be(discount);
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task Cantidad_fuera_de_la_escala_de_la_empresa_se_rechaza_sin_crear_el_borrador(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var (result, captured) = await CreateDraftAsync(
            Profile(profile, quantityDecimals, percentageDecimals),
            BeyondScale(quantityDecimals),
            0m
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        result.Error.Should().Be(
            $"Línea 'Producto Test': la cantidad admite hasta {quantityDecimals} decimales."
        );
        captured.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task Descuento_de_linea_fuera_de_la_escala_de_la_empresa_se_rechaza_sin_crear_el_borrador(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var (result, captured) = await CreateDraftAsync(
            Profile(profile, quantityDecimals, percentageDecimals),
            1m,
            BeyondScale(percentageDecimals)
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        result.Error.Should().Be(
            $"Línea 'Producto Test': el descuento admite hasta {percentageDecimals} decimales."
        );
        captured.Should().BeNull();
    }

    // ── ERP-PRECISION-OPERATIONAL-05B1: UnitPrice final = salesUnitPriceDecimals ──────────

    [Theory]
    [InlineData(2, 1.01)]
    [InlineData(4, 1.0051)]
    [InlineData(6, 1.005123)]
    public async Task UnitPrice_manual_de_la_linea_se_normaliza_a_salesUnitPriceDecimals(
        int decimals,
        double expected
    )
    {
        var f = new Fixture();
        f.Precision = PolicyWith(p => p with { SalesUnitPriceDecimals = decimals });
        f.CashSession.Setup(c => c.HasOpenSession).Returns(true);
        f.CashSession.Setup(c => c.CashSessionId).Returns(Guid.NewGuid());
        f.CashSession.Setup(c => c.EmissionPointId).Returns(Guid.NewGuid());
        SalesInvoice? captured = null;
        f.Repo.Setup(r => r.AddAsync(It.IsAny<SalesInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<SalesInvoice, CancellationToken>((inv, _) => captured = inv)
            .Returns(Task.CompletedTask);

        var cmd = new CreateSalesDraftCommand(
            CustomerId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            new List<SalesLineInput> { new(null, "Producto Test", 1m, 1.0051234m, "10") }
        );
        var result = await f.BuildHandler().Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        captured!.Lines.Single().UnitPrice.Should().Be((decimal)expected);
    }
}
