using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// Hallazgo ALTO auditoría de aislamiento (Sales/Purchases cross-branch): ApplySalesDiscountCommand
/// y UpdateSalesDraftCommand están marcados IBranchScopedRequest, pero ese marker solo exige
/// sucursal activa autorizada — no que la factura cargada pertenezca a esa sucursal. Ambos handlers
/// deben rechazar con NotFound (nunca revelar existencia cross-branch) cuando la factura pertenece
/// a otra sucursal, y seguir funcionando normalmente cuando pertenece a la sucursal activa.
/// </summary>
public sealed class SalesDiscountAndDraftBranchScopeTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid PaymentTermId = Guid.NewGuid();

    private static SalesInvoice CreateDraftInvoice(Guid branchId)
    {
        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(PaymentTermId, "Contado", 1, 0);

        return SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            branchId,
            CustomerId,
            customer,
            invoiceNumber: "DRAFT-BRANCH-SCOPE",
            issueDate: new DateOnly(2026, 7, 25),
            createdBy: UserId,
            paymentTerm: paymentTerm,
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Physical
        );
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

    // A3 (Atomic Sales Draft Update): UoW de paso — ejecuta el delegate directamente y propaga
    // excepciones, imitando ExecuteInTransactionAsync sin BD. Suficiente para estos tests de
    // guards/branch-scope (que no escriben) y para la suite focalizada de atomicidad, que usa su
    // propio doble con control de commit/rollback.
    private static readonly Mock<ERP.Application.Common.IUnitOfWork> PassThroughUnitOfWork =
        new();

    static SalesDiscountAndDraftBranchScopeTests() =>
        PassThroughUnitOfWork
            .Setup(u =>
                u.ExecuteInTransactionAsync(
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns<Func<CancellationToken, Task>, CancellationToken>(async (op, ct) =>
                await op(ct)
            );

    // ── ApplySalesDiscountHandler ───────────────────────────────────────

    private static (ApplySalesDiscountHandler Handler, SalesInvoice Invoice) BuildDiscountHandler(
        Guid invoiceBranchId,
        Guid activeBranchId,
        ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider? precision = null,
        Mock<ISalesInvoiceRepository>? repoMock = null
    )
    {
        var inv = CreateDraftInvoice(invoiceBranchId);

        var repo = repoMock ?? new Mock<ISalesInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var preferences = new Mock<IOperationalPreferencesResolver>();
        preferences
            .Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(DefaultPreferences());

        var handler = new ApplySalesDiscountHandler(
            repo.Object,
            Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
            Mock.Of<ICurrentBranch>(b => b.BranchId == activeBranchId),
            Mock.Of<ICurrentUser>(u => u.UserId == UserId),
            preferences.Object,
            precision ?? PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ISriTaxResolver>()
        );

        return (handler, inv);
    }

    [Fact]
    public async Task ApplyDiscount_factura_de_otra_sucursal_retorna_NotFound()
    {
        var otherBranchId = Guid.NewGuid();
        var (handler, inv) = BuildDiscountHandler(
            invoiceBranchId: BranchId,
            activeBranchId: otherBranchId
        );

        var result = await handler.Handle(
            new ApplySalesDiscountCommand(inv.Id, 10m),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
        inv.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task ApplyDiscount_factura_de_la_misma_sucursal_se_aplica_correctamente()
    {
        var (handler, inv) = BuildDiscountHandler(
            invoiceBranchId: BranchId,
            activeBranchId: BranchId
        );

        var result = await handler.Handle(
            new ApplySalesDiscountCommand(inv.Id, 10m),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.Error);
    }

    // ── UpdateSalesDraftHandler ─────────────────────────────────────────

    private static (UpdateSalesDraftHandler Handler, SalesInvoice Invoice) BuildUpdateDraftHandler(
        Guid invoiceBranchId,
        Guid activeBranchId,
        ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider? precision = null
    )
    {
        var inv = CreateDraftInvoice(invoiceBranchId);

        var repo = new Mock<ISalesInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, inv.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inv);

        var bp = BusinessPartner.Create(
            TenantId,
            "05",
            "1710034065",
            legalEntityTypeCode: 1,
            legalName: "Cliente Test",
            createdBy: UserId
        );
        var bpRepo = new Mock<IBusinessPartnerRepository>();
        bpRepo
            .Setup(r => r.GetByIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bp);

        var bpContactRepo = new Mock<IBusinessPartnerContactRepository>();
        bpContactRepo
            .Setup(r =>
                r.GetByBusinessPartnerAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<bool?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(Array.Empty<BusinessPartnerContact>());
        var bpLocationRepo = new Mock<IBusinessPartnerLocationRepository>();
        bpLocationRepo
            .Setup(r =>
                r.GetByBusinessPartnerAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<bool?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(Array.Empty<BusinessPartnerLocation>());

        var companyTaxRepo = new Mock<ICompanySpecialTaxResponsibilityRepository>();
        companyTaxRepo
            .Setup(r =>
                r.GetResponsibleSriTaxCategoryCodesAsync(
                    CompanyId,
                    TenantId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(Array.Empty<string>());

        var preferences = new Mock<IOperationalPreferencesResolver>();
        preferences
            .Setup(p => p.ResolveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(DefaultPreferences());

        // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: default "cliente sin lista propia" — evita
        // depender del comportamiento de Moq para un método sin configurar explícitamente.
        var priceListSelection = new Mock<IPriceListSelectionResolver>();
        priceListSelection
            .Setup(p => p.ResolveAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PriceListSelectionResult>());

        // A3 — UpdateSalesDraftHandler ahora delega la mutación a IUnitOfWork.
        // ExecuteInTransactionAsync. Fake pass-through (mismo patrón ya existente en
        // CreateInitialAdminHandlerTests): corre el delegate inline, sin transacción real.
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork
            .Setup(u =>
                u.ExecuteInTransactionAsync(
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Func<CancellationToken, Task> operation, CancellationToken ct) => operation(ct)
            );

        var creditPolicy = new Mock<ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy>();
        creditPolicy.Setup(p => p.GetCashFallbackAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaymentTerm>.Success(PaymentTerm.Create(
                TenantId, ERP.Domain.MasterData.Constants.PaymentTermCodes.Cash,
                inv.PaymentTerm.Name, inv.PaymentTerm.Installments, inv.PaymentTerm.DaysBetween, UserId)));

        var handler = new UpdateSalesDraftHandler(
            unitOfWork.Object,
            repo.Object,
            bpRepo.Object,
            Mock.Of<IBusinessPartnerRoleRepository>(),
            bpContactRepo.Object,
            bpLocationRepo.Object,
            Mock.Of<IPaymentTermDefaultResolver>(),
            Mock.Of<IPaymentMethodRepository>(),
            Mock.Of<IItemRepository>(),
            Mock.Of<ISriTaxResolver>(),
            Mock.Of<IPricingResolver>(),
            priceListSelection.Object,
            companyTaxRepo.Object,
            Mock.Of<ERP.Domain.Modules.Inventory.Interfaces.IWarehouseRepository>(),
            Mock.Of<ERP.Application.Common.Interfaces.IAverageCostService>(),
            Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
            Mock.Of<ICurrentCompany>(c => c.CompanyId == CompanyId),
            Mock.Of<ICurrentBranch>(b => b.BranchId == activeBranchId),
            Mock.Of<ICurrentUser>(u => u.UserId == UserId),
            preferences.Object,
            creditPolicy.Object,
            Mock.Of<ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository>(),
            precision ?? PrecisionPolicyTestDouble.Mock(),
            SalesCustomerAdvanceTestDoubles.NoAdvances()
        );

        return (handler, inv);
    }

    private static UpdateSalesDraftCommand BuildCommand(SalesInvoice inv) =>
        new(inv.Id, CustomerId, inv.IssueDate, new List<SalesLineInput>());

    [Fact]
    public async Task UpdateDraft_factura_de_otra_sucursal_retorna_NotFound()
    {
        var otherBranchId = Guid.NewGuid();
        var (handler, inv) = BuildUpdateDraftHandler(
            invoiceBranchId: BranchId,
            activeBranchId: otherBranchId
        );

        var result = await handler.Handle(BuildCommand(inv), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
    }

    [Fact]
    public async Task UpdateDraft_factura_de_la_misma_sucursal_se_actualiza_correctamente()
    {
        var (handler, inv) = BuildUpdateDraftHandler(
            invoiceBranchId: BranchId,
            activeBranchId: BranchId
        );

        var result = await handler.Handle(BuildCommand(inv), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
    }

    // ── SALES-OPERATIONAL-PRECISION-01: escala de la política de la empresa ─────────────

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
    )
    {
        var dto = PrecisionPolicyTestDouble.DefaultDto() with
        {
            ProfileType = profile,
            QuantityDecimals = quantityDecimals,
            PercentageDecimals = percentageDecimals,
        };
        var mock = new Mock<ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider>();
        mock.Setup(p => p.GetEffectiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(dto);
        return mock.Object;
    }

    private static decimal Pow10(int exponent)
    {
        var value = 1m;
        for (var i = 0; i < exponent; i++)
            value *= 10m;
        return value;
    }

    /// <summary>Valor con exactamente <paramref name="decimals"/> decimales.</summary>
    private static decimal AtScale(short decimals) => 1m + 1m / Pow10(decimals);

    /// <summary>Un decimal más de lo permitido.</summary>
    private static decimal BeyondScale(short decimals) => 1m + 1m / Pow10(decimals + 1);

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task ApplyDiscount_global_dentro_de_la_escala_de_la_empresa_se_aplica(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var repo = new Mock<ISalesInvoiceRepository>();
        var (handler, inv) = BuildDiscountHandler(
            BranchId,
            BranchId,
            Profile(profile, quantityDecimals, percentageDecimals),
            repo
        );

        var result = await handler.Handle(
            new ApplySalesDiscountCommand(inv.Id, AtScale(percentageDecimals)),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task ApplyDiscount_global_fuera_de_la_escala_de_la_empresa_se_rechaza_sin_guardar(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var repo = new Mock<ISalesInvoiceRepository>();
        var (handler, inv) = BuildDiscountHandler(
            BranchId,
            BranchId,
            Profile(profile, quantityDecimals, percentageDecimals),
            repo
        );

        var result = await handler.Handle(
            new ApplySalesDiscountCommand(inv.Id, BeyondScale(percentageDecimals)),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        result.Error.Should().Be($"El descuento admite hasta {percentageDecimals} decimales.");
        repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task UpdateDraft_cantidad_fuera_de_la_escala_de_la_empresa_se_rechaza(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var (handler, inv) = BuildUpdateDraftHandler(
            BranchId,
            BranchId,
            Profile(profile, quantityDecimals, percentageDecimals)
        );
        var cmd = new UpdateSalesDraftCommand(
            inv.Id,
            CustomerId,
            inv.IssueDate,
            new List<SalesLineInput>
            {
                new(null, "Producto Test", BeyondScale(quantityDecimals), 1m, "10"),
            }
        );

        var result = await handler.Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        result.Error.Should().Be(
            $"Línea 'Producto Test': la cantidad admite hasta {quantityDecimals} decimales."
        );
        inv.Lines.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(PrecisionProfiles))]
    public async Task UpdateDraft_descuento_de_linea_fuera_de_la_escala_de_la_empresa_se_rechaza(
        string profile,
        short quantityDecimals,
        short percentageDecimals
    )
    {
        var (handler, inv) = BuildUpdateDraftHandler(
            BranchId,
            BranchId,
            Profile(profile, quantityDecimals, percentageDecimals)
        );
        var cmd = new UpdateSalesDraftCommand(
            inv.Id,
            CustomerId,
            inv.IssueDate,
            new List<SalesLineInput>
            {
                new(
                    null,
                    "Producto Test",
                    1m,
                    1m,
                    "10",
                    DiscountPct: BeyondScale(percentageDecimals)
                ),
            }
        );

        var result = await handler.Handle(cmd, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        result.Error.Should().Be(
            $"Línea 'Producto Test': el descuento admite hasta {percentageDecimals} decimales."
        );
        inv.Lines.Should().BeEmpty();
    }
}
