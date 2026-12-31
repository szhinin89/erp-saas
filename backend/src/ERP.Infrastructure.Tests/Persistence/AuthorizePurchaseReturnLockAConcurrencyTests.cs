using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Application.Modules.Accounting.Posting;
using ERP.Application.Modules.Purchases.UseCases;
using ERP.Domain.Branches.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.ValueObjects;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Payables.Enums;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Inventory;
using ERP.Infrastructure.Persistence.Repositories.Payables;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using ERP.Infrastructure.Persistence.Repositories.Retentions;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence;

/// <summary>
/// P0-02 Fase 6 — Remediación 02, puntos 4/5 de la revisión fallida: escenarios de Lock A
/// (<c>"PurchaseInvoice.FinancialLock"</c>) cruzando <see cref="AuthorizePurchaseReturnHandler"/>
/// contra otros handlers reales que compiten por la misma factura — no simulados, ejecutados
/// contra PostgreSQL real (Testcontainers).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class AuthorizePurchaseReturnLockAConcurrencyTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_authorize_return_locka_concurrency_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private Guid _tenantId;
    private Guid _companyId;
    private Guid _branchId;
    private Guid _warehouseId;
    private Guid _supplierId;
    private Guid _paymentTermId;
    private Guid _itemId;
    private readonly Guid _userId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateContext();
        await db.Database.MigrateAsync();

        var tenant = Tenant.Create("Test Tenant", $"test-{Guid.NewGuid():N}"[..16], _userId);
        var company = Company.CreateManaged(
            tenant.Id,
            "1790012345001",
            "Test S.A.",
            createdBy: _userId
        );
        db.Tenants.Add(tenant);
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        _tenantId = tenant.Id;
        _companyId = company.Id;

        var branch = Branch.Create(
            tenantId: _tenantId,
            name: "Matriz",
            address: "Av. Principal 123",
            code: "B01",
            description: null,
            reference: null,
            postalCode: null,
            phone: null,
            secondaryPhone: null,
            email: null,
            website: null,
            managerName: null,
            managerPosition: null,
            managerEmail: null,
            managerPhone: null,
            countryId: null,
            provinceId: null,
            cantonId: null,
            parishId: null,
            latitude: null,
            longitude: null,
            openingDate: null,
            internalNotes: null,
            isMainBranch: true,
            createdBy: _userId,
            companyId: _companyId
        );
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        _branchId = branch.Id;

        var paymentTerm = PaymentTerm.Create(
            _tenantId,
            "CONT",
            "Contado",
            installments: 1,
            daysBetweenInstallments: 0,
            _userId
        );
        var warehouse = ERP.Domain.Modules.Inventory.Entities.Warehouse.Create(
            _tenantId,
            _branchId,
            "Bodega Principal",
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
            _userId,
            _companyId,
            isMain: true
        );
        db.Add(paymentTerm);
        db.Add(warehouse);
        await db.SaveChangesAsync();
        _paymentTermId = paymentTerm.Id;
        _warehouseId = warehouse.Id;

        var supplier = BusinessPartner.Create(
            _tenantId,
            TaxIdentification.SriRuc,
            "1791352688001",
            2,
            "Proveedor Test",
            _userId
        );
        db.BusinessPartners.Add(supplier);
        await db.SaveChangesAsync();
        _supplierId = supplier.Id;

        var supplierRole = Domain.MasterData.Entities.BusinessPartnerRole.Create(
            _tenantId,
            supplier.Id,
            Domain.MasterData.Enums.RoleType.Supplier,
            _userId,
            supplierConfig: SupplierRoleConfig.Create()
        );
        db.Set<Domain.MasterData.Entities.BusinessPartnerRole>().Add(supplierRole);
        await db.SaveChangesAsync();

        var itemType = ItemTypeDefinition.Create(_tenantId, _companyId, "MERCH", "Mercadería", 1, _userId);
        db.Set<ItemTypeDefinition>().Add(itemType);
        await db.SaveChangesAsync();

        var item = Item.Create(
            _tenantId,
            sku: $"SKU-{Guid.NewGuid():N}"[..12],
            shortName: "Producto Test",
            description: "Producto Test",
            itemTypeId: itemType.Id,
            defaultUomCode: "UNIT",
            taxConfig: ItemTaxConfig.Create(saleVatCode: "10", purchaseVatCode: "10"),
            saleConfig: ItemSaleConfig.Create(isForSale: true),
            stockConfig: ItemStockConfig.Create(stockControlEnabled: true),
            createdBy: _userId,
            companyId: _companyId
        );
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync();
        _itemId = item.Id;
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    private ErpDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .AddInterceptors(
                new ERP.Infrastructure.Persistence.Interceptors.NewChildEntityTrackingInterceptor()
            )
            .Options;
        return new ErpDbContext(
            options,
            new FixedCurrentTenant(() => _tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(() => _companyId)
        );
    }

    private async Task<(Guid InvoiceId, Guid LineId, Guid PayableId)> SeedConfirmedInvoiceAsync(
        decimal quantity = 10,
        decimal unitPrice = 35m
    )
    {
        await using var db = CreateContext();
        var inv = Domain.Modules.Purchases.Entities.PurchaseInvoice.CreateDraft(
            _tenantId,
            _companyId,
            _branchId,
            _supplierId,
            "Proveedor Test",
            "1791352688001",
            "01",
            $"001-001-{Random.Shared.Next(100000, 999999)}",
            DateOnly.FromDateTime(DateTime.UtcNow),
            _userId,
            _paymentTermId,
            "Contado",
            1,
            30,
            globalWarehouseId: _warehouseId
        );
        var line = Domain.Modules.Purchases.Entities.PurchaseInvoiceDetail.Create(
            inv.Id,
            _tenantId,
            "Producto Test",
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: "10",
            uomCode: "UNIT",
            itemId: _itemId,
            warehouseId: _warehouseId
        );
        line.ApplyTaxes("10", 10m, "IVA", null, 0m, null);
        inv.ReplaceLines(new[] { line }, _userId);
        inv.Confirm(_userId, PurchaseConfirmationTestScope.AllLineItems(inv));
        db.PurchaseInvoices.Add(inv);

        var payable = AccountsPayable.CreateFromOrigin(
            _tenantId,
            _companyId,
            _branchId,
            _supplierId,
            AccountsPayableOriginType.PurchaseInvoice,
            inv.Id,
            "01",
            inv.InvoiceNumber,
            inv.IssueDate,
            inv.IssueDate,
            _userId
        );
        payable.AddInstallment(1, inv.IssueDate.AddDays(30), inv.GrandTotal);
        db.Set<AccountsPayable>().Add(payable);
        await db.SaveChangesAsync();

        var stockRepo = new StockRepository(
            db,
            new FixedCurrentCompany(() => _companyId),
            new RealDatabaseExceptionTranslator(),
            StandardPrecisionPolicyProvider.Instance
        );
        await stockRepo.AppendMovementAsync(
            _tenantId,
            _companyId,
            _itemId,
            _warehouseId,
            ERP.Domain.Modules.Inventory.Enums.StockMovementType.PurchaseEntry,
            quantity,
            "UNIT",
            DateOnly.FromDateTime(DateTime.UtcNow),
            "Ingreso inicial",
            inv.Id,
            "PurchaseInvoice",
            _userId,
            unitCost: unitPrice,
            ct: CancellationToken.None
        );
        await stockRepo.SaveChangesWithSequenceRetryAsync();

        return (inv.Id, inv.Lines[0].Id, payable.Id);
    }

    private async Task<Guid> CreateDraftReturnAsync(Guid invoiceId, Guid lineId, decimal quantity)
    {
        await using var db = CreateContext();
        var returnRepo = new PurchaseReturnRepository(
            db,
            new FixedCurrentCompany(() => _companyId)
        );
        var invoiceRepo = new PurchaseInvoiceRepository(
            db,
            new FixedCurrentCompany(() => _companyId)
        );
        var createHandler = new CreatePurchaseReturnDraftHandler(
            returnRepo,
            invoiceRepo,
            new RealDatabaseExceptionTranslator(),
            new FixedCurrentTenant(() => _tenantId),
            new FixedCurrentCompany(() => _companyId),
            new FixedCurrentBranch(() => _branchId),
            new FixedCurrentUser(_userId)
        );

        var createResult = await createHandler.Handle(
            new CreatePurchaseReturnDraftCommand(
                Guid.NewGuid(),
                invoiceId,
                "Producto en mal estado",
                new[] { new PurchaseReturnDraftLineInput(lineId, quantity) }
            ),
            CancellationToken.None
        );

        return createResult.Value!.Id;
    }

    private async Task<(bool Success, PurchaseReturn? Value, string? Error)> ExecuteAuthorizeAsync(
        Guid purchaseReturnId,
        Guid clientRequestId
    )
    {
        await using var db = CreateContext();
        var returnRepo = new PurchaseReturnRepository(
            db,
            new FixedCurrentCompany(() => _companyId)
        );
        var invoiceRepo = new PurchaseInvoiceRepository(
            db,
            new FixedCurrentCompany(() => _companyId)
        );
        var sequenceRepo = new PurchaseReturnSequenceRepository(db);
        var stockRepo = new StockRepository(
            db,
            new FixedCurrentCompany(() => _companyId),
            new RealDatabaseExceptionTranslator(),
            StandardPrecisionPolicyProvider.Instance
        );
        var creditRepo = new SupplierCreditRepository(
            db,
            new FixedCurrentCompany(() => _companyId)
        );
        var uow = new UnitOfWork(db);

        var handler = new AuthorizePurchaseReturnHandler(
            returnRepo,
            invoiceRepo,
            new AccountsPayableRepository(db),
            new RetentionDocumentRepository(db, new FixedCurrentCompany(() => _companyId)),
            sequenceRepo,
            stockRepo,
            creditRepo,
            uow,
            new RealDatabaseExceptionTranslator(),
            new FixedCurrentTenant(() => _tenantId),
            new FixedCurrentBranch(() => _branchId),
            new FixedCurrentUser(_userId),
            new FixedCompanyClock(),
            StandardPrecisionPolicyProvider.Instance
        );

        var result = await handler.Handle(
            new AuthorizePurchaseReturnCommand(purchaseReturnId, clientRequestId),
            CancellationToken.None
        );

        if (!result.IsSuccess)
            return (false, null, result.Error);

        await using var verify = CreateContext();
        var reloaded = await returnRepo.GetByIdAsync(
            _tenantId,
            purchaseReturnId,
            CancellationToken.None
        );
        return (true, reloaded, null);
    }

    // ── Punto 4: dos autorizaciones concurrentes exceden el remanente ────

    [Fact]
    public async Task Punto4_Dos_autorizaciones_concurrentes_sobre_la_misma_factura_cuya_suma_excede_el_remanente_solo_una_autoriza()
    {
        var (invoiceId, lineId, _) = await SeedConfirmedInvoiceAsync(quantity: 10);

        // Dos Drafts sobre la MISMA línea (remanente total = 10): 6 + 6 = 12 > 10.
        var returnId1 = await CreateDraftReturnAsync(invoiceId, lineId, 6);
        var returnId2 = await CreateDraftReturnAsync(invoiceId, lineId, 6);

        var t1 = ExecuteAuthorizeAsync(returnId1, Guid.NewGuid());
        var t2 = ExecuteAuthorizeAsync(returnId2, Guid.NewGuid());
        var results = await Task.WhenAll(t1, t2);

        // Lock A serializa ambas autorizaciones sobre la MISMA PurchaseInvoiceId: la primera en
        // obtener el lock consume 6/10 y autoriza; la segunda revalida remanente bajo el lock
        // (4 disponibles < 6 solicitados) y se rechaza de forma determinista (PR-004) — nunca
        // ambas autorizan, nunca queda remanente negativo.
        results.Count(r => r.Success).Should().Be(1);
        results.Count(r => !r.Success).Should().Be(1);

        var rejected = results.First(r => !r.Success);
        rejected.Error.Should().Contain("remanente");

        await using var verify = CreateContext();
        var authorizedReturns = await verify
            .PurchaseReturns.Where(r => r.TenantId == _tenantId && r.PurchaseInvoiceId == invoiceId)
            .ToListAsync();
        authorizedReturns
            .Count(r => r.Status == Domain.Modules.Purchases.Enums.PurchaseReturnStatus.Authorized)
            .Should()
            .Be(1);

        var movements = await verify
            .Set<ERP.Domain.Modules.Inventory.Entities.StockMovement>()
            .Where(m => m.SourceDocType == "PurchaseReturn")
            .ToListAsync();
        movements.Should().HaveCount(1, "no debe haber doble movimiento de inventario");
    }

    // ── Punto 5: devolución y pago simultáneos ────────────────────────────
    // PAYABLES-PAYMENTS-LEGACY-CLEANUP-14 — eliminado junto con RegisterPaymentCommand (sin UI ni
    // endpoint activo desde PAYABLES-LEGACY-CLEANUP-13). La garantía de Lock A que este punto
    // cubría sigue demostrada por el Punto 4 (devolución+devolución) sobre el mismo mecanismo de
    // lock.

    // ── Puntos 6/7 (retirados en ZH-PURCHASE-RETENTION-CONFIRM-01) ───────
    // Cubrían la emisión de retención POSTERIOR a confirmar la compra (devolución + retención
    // simultáneas, doble emisión). La retención de Compras ahora solo se emite dentro de
    // ConfirmPurchase, cuando la compra todavía es Draft y no puede tener devoluciones: esa carrera
    // ya no existe. La concurrencia de la emisión integrada (doble confirmación) se cubre en
    // PurchaseRetentionConfirmIntegrationTests.

    // ── Test doubles mínimos ─────────────────────────────────────────────

    private sealed class FixedCurrentTenant(Func<Guid> tenantId) : ICurrentTenant
    {
        public Guid TenantId => tenantId();
        public string? Slug => null;
    }

    private sealed class FixedCurrentCompany(Func<Guid> companyId) : ICurrentCompany
    {
        public Guid CompanyId => companyId();
        public bool IsAuthenticated => true;
        public bool HasCompanyContext => true;
    }

    private sealed class FixedCurrentBranch(Func<Guid> branchId) : ICurrentBranch
    {
        public Guid BranchId => branchId();
        public bool IsAuthenticated => true;
        public bool HasBranchContext => true;
    }

    private sealed class FixedCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId => userId;
        public bool IsAuthenticated => true;
        public string? Username => "tester";
        public string? Email => null;
        public string? FullName => null;
        public string? Role => null;
    }

    private sealed class FixedCompanyClock : ERP.Application.Common.Services.ICompanyClock
    {
        public Task<DateOnly> TodayAsync(
            Guid companyId,
            Guid tenantId,
            CancellationToken ct = default
        ) => Task.FromResult(DateOnly.FromDateTime(DateTime.UtcNow));

        public Task<(DateTime StartUtc, DateTime EndUtc)> TodayUtcRangeAsync(
            Guid companyId,
            Guid tenantId,
            CancellationToken ct = default
        ) => Task.FromResult((DateTime.UtcNow.Date, DateTime.UtcNow.Date.AddDays(1).AddTicks(-1)));

        public Task<DateOnly> LocalDateAsync(
            Guid companyId,
            Guid tenantId,
            DateTime utcInstant,
            CancellationToken ct = default
        ) => Task.FromResult(DateOnly.FromDateTime(utcInstant));

        public Task<(DateTime StartUtc, DateTime EndUtc)> DayUtcRangeAsync(
            Guid companyId,
            Guid tenantId,
            DateOnly day,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                ERP.Application.Common.Services.CompanyTimeZone.DayUtcRange(
                    day,
                    ERP.Application.Common.Services.CompanyTimeZone.Resolve(
                        ERP.Application.Common.Services.CompanyTimeZone.DefaultTimezoneId
                    )
                )
            );

        public Task<DateTime> CompanyLocalToUtcAsync(
            Guid companyId,
            Guid tenantId,
            DateTime companyLocal,
            CancellationToken ct = default
        ) =>
            Task.FromResult(
                ERP.Application.Common.Services.CompanyTimeZone.ToUtc(
                    companyLocal,
                    ERP.Application.Common.Services.CompanyTimeZone.Resolve(
                        ERP.Application.Common.Services.CompanyTimeZone.DefaultTimezoneId
                    )
                )
            );
    }

    private sealed class NoOpPublisher : MediatR.IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task Publish<TNotification>(
            TNotification notification,
            CancellationToken cancellationToken = default
        )
            where TNotification : MediatR.INotification => Task.CompletedTask;
    }

    private sealed class RealDatabaseExceptionTranslator : IDatabaseExceptionTranslator
    {
        // ZH-BACKEND-SECURITY-ERROR-FINAL-HARDENING-01: clasificación técnica real (único punto).
        public string? ClassifyFailureCode(Exception exception) =>
            new ERP.Infrastructure.Persistence.PostgresDatabaseExceptionTranslator().ClassifyFailureCode(
                exception
            );

        public bool TryGetUniqueViolation(Exception exception, out DatabaseUniqueViolationInfo info)
        {
            for (var ex = exception; ex is not null; ex = ex.InnerException)
            {
                if (ex is Npgsql.PostgresException pg && pg.SqlState == "23505")
                {
                    info = new DatabaseUniqueViolationInfo(
                        pg.SqlState,
                        pg.ConstraintName,
                        pg.TableName,
                        pg.MessageText
                    );
                    return true;
                }
            }
            info = null!;
            return false;
        }
    }
}
