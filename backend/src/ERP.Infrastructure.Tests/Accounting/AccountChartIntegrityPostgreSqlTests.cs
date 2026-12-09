using ERP.Application.Modules.Caja.UseCases;
using ERP.Application.Modules.Expenses.UseCases.Categories;
using ERP.Application.Modules.Finance.UseCases;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Modules.Inventory.AdjustmentReasons.UseCases.SetInventoryAdjustmentReasonAccount;
using ERP.Domain.Modules.Expenses.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Infrastructure.MasterData.Repositories;
using ERP.Infrastructure.Persistence.Repositories;
using ERP.Infrastructure.Persistence.Repositories.Caja;
using ERP.Infrastructure.Persistence.Repositories.Expenses;
using ERP.Infrastructure.Persistence.Repositories.Finance;
using ERP.Infrastructure.Persistence.Repositories.Inventory;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using ERP.Infrastructure.Services;
using ERP.Application.Common;
using ERP.Application.Modules.Accounting.UseCases.Accounts;
using ERP.Application.Modules.Accounting.UseCases.PostingRules;
using ERP.Domain.Branches.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Accounting.ValueObjects;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Caja.Enums;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Expenses.Entities;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Accounting.Repositories;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Accounting;

/// <summary>
/// ACCOUNTING-CHART-INTEGRITY-01 — PostgreSQL 16 real (Testcontainers): <see cref="AccountUsageReader"/>
/// (ocho familias, vigentes frente a históricas, aislamiento tenant/empresa, asientos publicados,
/// borradores, descartes y reversos) y serialización de las operaciones del Plan de Cuentas con el
/// lock <c>pg_advisory_xact_lock</c> de <see cref="AccountRepository.AcquireChartLockAsync"/>.
/// Requiere Docker.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class AccountChartIntegrityPostgreSqlTests : IAsyncLifetime
{
    private static readonly TimeSpan BlockedProbe = TimeSpan.FromMilliseconds(700);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_account_chart_integrity_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private readonly Guid _userId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateContext(Guid.Empty, Guid.Empty);
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    // ── Lector: familias ────────────────────────────────────────────────

    [Fact]
    public async Task Lector_devuelve_las_siete_familias_con_configuraciones_activas_e_inactivas()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var account = await AddAccountAsync(tenantId, companyId, "1.1.01", true);

        await using (var db = CreateContext(tenantId, companyId))
        {
            var rule = PostingRule.Create(tenantId, companyId, "Sales", "InvoiceIssued", _userId);
            rule.AddLine(account.Id, AccountNature.Debit, PostingAmountKind.Subtotal);
            var method = PaymentMethod.Create(tenantId, $"PM{Suffix()}", "Transferencia", false, false, 1, _userId);
            method.Disable(_userId);
            var branch = NewBranch(tenantId, companyId);
            var register = CashRegister.Create(tenantId, companyId, branch.Id, "C1", "Caja Matriz", _userId);
            register.SetAccountingAccount(account.Id, _userId);
            register.Disable(_userId);
            var cashReason = CashMovementReason.Create(tenantId, companyId, "GASTO", "Gasto menor",
                CashMovementType.ManualExpense, 1, _userId);
            cashReason.SetAccountingAccount(account.Id, _userId);
            var type = ExpenseCategoryNode.CreateType(tenantId, companyId, "T1", "Operativos", _userId);
            var category = ExpenseCategoryNode.CreateCategory(tenantId, companyId, type, "C1", "Servicios", _userId);
            var subcategory = ExpenseCategoryNode.CreateSubcategory(tenantId, companyId, category, "S1",
                "Luz", account.Id, _userId);
            subcategory.SetActive(false, _userId);
            var bank = Bank.Create(tenantId, $"B{Suffix()}", "Banco Prueba", "Prueba", _userId);
            var reason = InventoryAdjustmentReason.Create(tenantId, companyId, "MERMA", "Merma", "Egreso",
                false, 1, _userId);
            reason.Disable(_userId);

            db.PostingRules.Add(rule);
            db.PaymentMethods.Add(method);
            db.Branches.Add(branch);
            db.CashRegisters.Add(register);
            db.CashMovementReasons.Add(cashReason);
            db.ExpenseCategoryNodes.AddRange(type, category, subcategory);
            db.Banks.Add(bank);
            db.InventoryAdjustmentReasons.Add(reason);
            await db.SaveChangesAsync();

            db.PaymentMethodAccounts.Add(PaymentMethodAccount.Create(tenantId, companyId, method.Id, account.Id, _userId));
            var bankAccount = CompanyBankAccount.Create(tenantId, companyId, bank.Id, BankAccountType.Checking,
                "2200123456", "Banco Prueba CTE", account.Id, _userId);
            bankAccount.Disable(_userId);
            db.CompanyBankAccounts.Add(bankAccount);
            db.InventoryAdjustmentReasonAccounts.Add(
                InventoryAdjustmentReasonAccount.Create(tenantId, companyId, reason.Id, account.Id, _userId));
            await db.SaveChangesAsync();
        }

        var references = await ReadReferencesAsync(tenantId, companyId, account.Id);

        references.Select(r => r.Family).Should().Equal(
            AccountReferenceFamily.PostingRule,
            AccountReferenceFamily.PaymentMethod,
            AccountReferenceFamily.CashRegister,
            AccountReferenceFamily.CashMovementReason,
            AccountReferenceFamily.ExpenseCategory,
            AccountReferenceFamily.CompanyBankAccount,
            AccountReferenceFamily.InventoryAdjustmentReason
        );
        references.Select(r => r.Label).Should().Equal(
            "Sales/InvoiceIssued", "Transferencia", "Caja Matriz", "Gasto menor", "Luz",
            "Banco Prueba CTE", "Merma");
    }

    [Fact]
    public async Task Lector_excluye_reglas_inactivas_y_cuentas_sin_vinculacion()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var account = await AddAccountAsync(tenantId, companyId, "1.1.01", true);
        var unrelated = await AddAccountAsync(tenantId, companyId, "1.1.02", true);

        await using (var db = CreateContext(tenantId, companyId))
        {
            var rule = PostingRule.Create(tenantId, companyId, "Sales", "InvoiceIssued", _userId);
            rule.AddLine(account.Id, AccountNature.Debit, PostingAmountKind.Subtotal);
            rule.Disable(_userId);
            var branch = NewBranch(tenantId, companyId);
            db.PostingRules.Add(rule);
            db.Branches.Add(branch);
            // Caja sin cuenta configurada: no es vinculación.
            db.CashRegisters.Add(CashRegister.Create(tenantId, companyId, branch.Id, "C1", "Caja", _userId));
            await db.SaveChangesAsync();
        }

        (await ReadReferencesAsync(tenantId, companyId, account.Id)).Should().BeEmpty();
        (await ReadReferencesAsync(tenantId, companyId, unrelated.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Lector_aisla_por_empresa_y_por_tenant()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var otherCompanyId = await NewCompanyInTenantAsync(tenantId);
        var (otherTenantId, otherTenantCompanyId) = await NewCompanyAsync();
        var otherCompanyAccount = await AddAccountAsync(tenantId, otherCompanyId, "1.1.01", true);
        var otherTenantAccount = await AddAccountAsync(otherTenantId, otherTenantCompanyId, "1.1.01", true);
        await AddCashRegisterAsync(tenantId, otherCompanyId, otherCompanyAccount.Id);
        await AddCashRegisterAsync(otherTenantId, otherTenantCompanyId, otherTenantAccount.Id);
        await AddPostedEntryAsync(tenantId, otherCompanyId, otherCompanyAccount.Id);

        (await ReadReferencesAsync(tenantId, companyId, otherCompanyAccount.Id)).Should().BeEmpty();
        (await ReadReferencesAsync(tenantId, otherTenantCompanyId, otherTenantAccount.Id)).Should().BeEmpty();
        (await HasPostedAsync(tenantId, companyId, otherCompanyAccount.Id)).Should().BeFalse();
        // Control positivo: en su propio ámbito las mismas vinculaciones sí se ven.
        (await ReadReferencesAsync(tenantId, otherCompanyId, otherCompanyAccount.Id)).Should().ContainSingle();
        (await ReadReferencesAsync(otherTenantId, otherTenantCompanyId, otherTenantAccount.Id)).Should().ContainSingle();
        (await HasPostedAsync(tenantId, otherCompanyId, otherCompanyAccount.Id)).Should().BeTrue();
    }

    // ── Lector: asientos ────────────────────────────────────────────────

    [Fact]
    public async Task Asientos_publicados_y_reversos_cuentan_borradores_y_descartes_no()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var posted = await AddAccountAsync(tenantId, companyId, "1.1.01", true);
        var draftOnly = await AddAccountAsync(tenantId, companyId, "1.1.02", true);
        var discardedOnly = await AddAccountAsync(tenantId, companyId, "1.1.03", true);
        var counterpart = await AddAccountAsync(tenantId, companyId, "4.1.01", true);
        var periodId = await AddPeriodAsync(tenantId, companyId);

        var originalId = await AddPostedEntryAsync(tenantId, companyId, posted.Id, counterpart.Id, periodId);
        await using (var db = CreateContext(tenantId, companyId))
        {
            var original = await db.JournalEntries.Include(e => e.Lines).SingleAsync(e => e.Id == originalId);
            var number = await new JournalEntrySequenceRepository(db).ReserveNextNumberAsync(tenantId, companyId, 2026, CancellationToken.None);
            db.JournalEntries.Add(original.Reverse(_userId, number, "Prueba", new DateOnly(2026, 7, 20), periodId, 2026));

            db.JournalEntries.Add(Manual(tenantId, companyId, periodId, draftOnly.Id, counterpart.Id));
            var discarded = Manual(tenantId, companyId, periodId, discardedOnly.Id, counterpart.Id);
            discarded.Discard(_userId, "Prueba");
            db.JournalEntries.Add(discarded);
            await db.SaveChangesAsync();

            (await db.JournalEntries.CountAsync(e => e.OriginalJournalEntryId == originalId
                && e.Status == JournalEntryStatus.Posted)).Should().Be(1, "el reverso queda publicado");
        }

        (await HasPostedAsync(tenantId, companyId, posted.Id)).Should().BeTrue();
        (await HasPostedAsync(tenantId, companyId, draftOnly.Id)).Should().BeFalse();
        (await HasPostedAsync(tenantId, companyId, discardedOnly.Id)).Should().BeFalse();
    }

    // ── Serialización ───────────────────────────────────────────────────

    [Fact]
    public async Task Lock_del_plan_serializa_por_empresa_y_no_bloquea_otra_empresa()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var otherCompanyId = await NewCompanyInTenantAsync(tenantId);

        await using var holder = CreateContext(tenantId, companyId);
        await using var holderTx = await holder.Database.BeginTransactionAsync();
        await new AccountRepository(holder).AcquireChartLockAsync(companyId);

        await using var other = CreateContext(tenantId, otherCompanyId);
        await using (await other.Database.BeginTransactionAsync())
        {
            await new AccountRepository(other).AcquireChartLockAsync(otherCompanyId)
                .WaitAsync(TimeSpan.FromSeconds(5));
        }

        await using var waiter = CreateContext(tenantId, companyId);
        await using var waiterTx = await waiter.Database.BeginTransactionAsync();
        var blocked = new AccountRepository(waiter).AcquireChartLockAsync(companyId);
        await Task.Delay(BlockedProbe);
        blocked.IsCompleted.Should().BeFalse("la misma empresa espera al titular del lock");

        await holderTx.CommitAsync();
        await blocked.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Lock_exige_transaccion_activa()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        await using var db = CreateContext(tenantId, companyId);

        var act = () => new AccountRepository(db).AcquireChartLockAsync(companyId);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Crear_subcuenta_y_marcar_movimiento_en_el_padre_se_serializan_sin_violar_I1()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var parent = await AddAccountAsync(tenantId, companyId, "1", false);

        // Un tercero retiene el lock: ambas operaciones quedan en espera y luego se ejecutan una
        // tras otra, cada una leyendo lo que la anterior confirmó.
        await using var holder = CreateContext(tenantId, companyId);
        await using var holderTx = await holder.Database.BeginTransactionAsync();
        await new AccountRepository(holder).AcquireChartLockAsync(companyId);

        await using var createDb = CreateContext(tenantId, companyId);
        await using var updateDb = CreateContext(tenantId, companyId);
        var create = CreateHandler(createDb, tenantId, companyId).Handle(
            new CreateAccountCommand("1.1", "Subcuenta", parent.Id, AccountType.Asset, AccountNature.Debit, true),
            CancellationToken.None);
        var update = UpdateHandler(updateDb, tenantId, companyId).Handle(
            new UpdateAccountCommand(parent.Id, "Activo", null, true), CancellationToken.None);
        await Task.Delay(BlockedProbe);
        create.IsCompleted.Should().BeFalse();
        update.IsCompleted.Should().BeFalse();

        await holderTx.CommitAsync();
        var results = await Task.WhenAll(create, update).WaitAsync(TimeSpan.FromSeconds(10));

        results.Count(r => r.IsSuccess).Should().Be(1);
        await using var verify = CreateContext(tenantId, companyId);
        var chart = await verify.Accounts.ToListAsync();
        var storedParent = chart.Single(a => a.Id == parent.Id);
        (storedParent.AllowsPosting && chart.Any(a => a.ParentAccountId == parent.Id))
            .Should().BeFalse("una cuenta con subcuentas no admite movimiento (I1)");
    }

    public static TheoryData<string> AssignmentHandlers => new()
    {
        "PaymentMethod", "CreateCashRegister", "UpdateCashRegister", "CashMovementReason",
        "CreateExpenseCategory", "UpdateExpenseCategory", "CreateBankAccount", "UpdateBankAccount",
        "InventoryAdjustmentReason"
    };

    [Theory]
    [MemberData(nameof(AssignmentHandlers))]
    public async Task Asignaciones_validan_cuenta_y_scope_sin_persistir_rechazos(string operation)
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
        var target = await AssignmentAccountAsync(tenantId, companyId, "6");
        var owners = await AssignmentOwnersAsync(tenantId, companyId, old.Id, inactive: true);
        var otherCompany = await NewCompanyInTenantAsync(tenantId);
        var foreignCompany = await AssignmentAccountAsync(tenantId, otherCompany, "6");
        var (otherTenant, otherTenantCompany) = await NewCompanyAsync();
        var foreignTenant = await AssignmentAccountAsync(otherTenant, otherTenantCompany, "6");

        // Preload the account just like the PaymentMethod validator, then change it in another context.
        await using var db = CreateContext(tenantId, companyId);
        await new AccountRepository(db).GetByIdAsync(tenantId, companyId, target.Id);
        foreach (var state in new[] { "inactive", "nonposting", "company", "tenant" })
        {
            await using (var edit = CreateContext(tenantId, companyId))
            {
                var account = await edit.Accounts.SingleAsync(a => a.Id == target.Id);
                if (!account.IsActive) account.Activate(_userId);
                account.SetAllowsPosting(state != "nonposting", _userId);
                if (state == "inactive") account.Disable(_userId);
                await edit.SaveChangesAsync();
            }
            var id = state == "company" ? foreignCompany.Id : state == "tenant" ? foreignTenant.Id : target.Id;
            (await AssignAsync(operation, db, tenantId, companyId, owners, id)).Should().BeFalse(state);
            (await ReadReferencesAsync(tenantId, companyId, id)).Should().NotContain(r => r.Family == Family(operation));
            (await ReadReferencesAsync(tenantId, companyId, old.Id)).Should().Contain(r => r.Family == Family(operation));
            db.Database.CurrentTransaction.Should().BeNull();
        }
        await using (var edit = CreateContext(tenantId, companyId))
        {
            var account = await edit.Accounts.SingleAsync(a => a.Id == target.Id);
            if (!account.IsActive) account.Activate(_userId);
            account.SetAllowsPosting(true, _userId);
            await edit.SaveChangesAsync();
        }
        (await AssignAsync(operation, db, tenantId, companyId, owners, target.Id)).Should().BeTrue();
        (await ReadReferencesAsync(tenantId, companyId, target.Id)).Should().Contain(r => r.Family == Family(operation));
    }

    [Theory]
    [MemberData(nameof(AssignmentHandlers))]
    public async Task Asignacion_y_restriccion_de_cuenta_se_serializan_en_ambos_ordenes(string operation)
    {
        foreach (var disable in new[] { true, false })
        foreach (var assignmentFirst in new[] { true, false })
        {
            var (tenantId, companyId) = await NewCompanyAsync();
            var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
            var target = await AssignmentAccountAsync(tenantId, companyId, "6");
            var owners = await AssignmentOwnersAsync(tenantId, companyId, old.Id, inactive: true);
            await using var firstDb = CreateContext(tenantId, companyId);
            await using var firstTx = await firstDb.Database.BeginTransactionAsync();
            await new AccountRepository(firstDb).AcquireChartLockAsync(companyId);
            await using var secondDb = CreateContext(tenantId, companyId);

            if (assignmentFirst)
            {
                // The handler participates in the existing transaction and must not release its lock.
                (await AssignAsync(operation, firstDb, tenantId, companyId, owners, target.Id)).Should().BeTrue();
                firstDb.Database.CurrentTransaction.Should().NotBeNull();
                var waiting = RestrictAccountAsync(secondDb, tenantId, companyId, target.Id, disable);
                await Task.Delay(BlockedProbe);
                waiting.IsCompleted.Should().BeFalse("the assignment holds the lock until its ambient commit");
                await firstTx.CommitAsync();
                (await waiting.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeFalse("the committed reference blocks the restriction");
            }
            else
            {
                // Queue the actual chart handler before the assigning handler under a third-party lock.
                await using var chartDb = CreateContext(tenantId, companyId);
                var restriction = RestrictAccountAsync(chartDb, tenantId, companyId, target.Id, disable);
                await Task.Delay(BlockedProbe);
                restriction.IsCompleted.Should().BeFalse();
                var assignment = AssignAsync(operation, secondDb, tenantId, companyId, owners, target.Id);
                await Task.Delay(BlockedProbe);
                assignment.IsCompleted.Should().BeFalse("no owner or account read may bypass the chart lock");
                await firstTx.CommitAsync();
                (await restriction.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
                (await assignment.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeFalse();
            }
            await using var verify = CreateContext(tenantId, companyId);
            var stored = await verify.Accounts.SingleAsync(a => a.Id == target.Id);
            var references = await new AccountUsageReader(verify).GetConfigurationReferencesAsync(tenantId, companyId, target.Id, CancellationToken.None);
            (references.Count > 0 && (!stored.IsActive || !stored.AllowsPosting)).Should().BeFalse();
            references.Any(r => r.Family == Family(operation)).Should().Be(assignmentFirst);
        }
    }

    [Fact]
    public async Task Rollback_ambiente_revierte_las_nueve_asignaciones()
    {
        var (tenant, company) = await NewCompanyAsync();
        var old = await AssignmentAccountAsync(tenant, company, "6.1");
        var target = await AssignmentAccountAsync(tenant, company, "6");
        var owners = await AssignmentOwnersAsync(tenant, company, old.Id, inactive: false);
        foreach (var data in AssignmentHandlers)
        {
            await using var db = CreateContext(tenant, company);
            await using var tx = await db.Database.BeginTransactionAsync();
            (await AssignAsync(data, db, tenant, company, owners, target.Id)).Should().BeTrue();
            await tx.RollbackAsync();
            (await ReadReferencesAsync(tenant, company, target.Id)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Conserva_desvinculacion_opcional_altas_de_links_y_rechazo_sin_cambios_pendientes()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
        var target = await AssignmentAccountAsync(tenantId, companyId, "6");
        var owner = await AssignmentOwnersAsync(tenantId, companyId, old.Id, inactive: false);
        var tenant = new FixedCurrentTenant(tenantId);
        var company = new FixedCurrentCompany(companyId);
        var user = new FixedCurrentUser(_userId);
        await using var db = CreateContext(tenantId, companyId);
        var accounts = new AccountRepository(db);
        var registers = new CashRegisterRepository(db, company);
        var uow = new UnitOfWork(db);
        var ct = CancellationToken.None;
        (await new CreateCashRegisterHandler(registers, new EmissionPointRepository(db), new BranchRepository(db),
            new WarehouseRepository(db, company), new BusinessPartnerRepository(db), accounts, uow, tenant, company, user)
            .Handle(new(owner.Branch, "OPTIONAL", "Sin cuenta"), ct)).IsSuccess.Should().BeTrue();
        (await new UpdateCashRegisterHandler(registers, new EmissionPointRepository(db), new WarehouseRepository(db, company),
            new BusinessPartnerRepository(db), accounts, new CashRegisterUsageGuard(new CashSessionRepository(db, company)), uow, tenant, company, user)
            .Handle(new(owner.Register, "Caja", null, null, AccountingAccountId: null), ct)).IsSuccess.Should().BeTrue();
        await using (var verify = CreateContext(tenantId, companyId))
            (await verify.CashRegisters.SingleAsync(x => x.Id == owner.Register)).AccountingAccountId.Should().BeNull();

        db.PaymentMethodAccounts.RemoveRange(await db.PaymentMethodAccounts.ToListAsync());
        db.InventoryAdjustmentReasonAccounts.RemoveRange(await db.InventoryAdjustmentReasonAccounts.ToListAsync());
        await db.SaveChangesAsync();
        (await AssignAsync("PaymentMethod", db, tenantId, companyId, owner, target.Id)).Should().BeTrue();
        (await AssignAsync("InventoryAdjustmentReason", db, tenantId, companyId, owner, target.Id)).Should().BeTrue();

        var rejected = await new UpdateExpenseCategoryNodeHandler(new ExpenseCategoryRepository(db, company), accounts,
            uow, tenant, company, user).Handle(new(owner.Subcategory, "OLD", "", target.Id), ct);
        rejected.IsSuccess.Should().BeFalse();
        await db.SaveChangesAsync(); // A rejected command cannot leak the reassignment into a later save.
        await using (var verify = CreateContext(tenantId, companyId))
            (await verify.ExpenseCategoryNodes.SingleAsync(x => x.Id == owner.Subcategory)).AccountingAccountId.Should().Be(old.Id);
    }

    // ── Reglas de contabilización (ACCOUNTING-POSTING-RULE-LOCK-01) ─────

    public static TheoryData<string> RuleOperations => new() { "CreateRule", "UpdateRule", "EnableRule" };

    [Theory]
    [MemberData(nameof(RuleOperations))]
    public async Task Regla_y_restriccion_de_cuenta_se_serializan_en_ambos_ordenes(string operation)
    {
        foreach (var disable in new[] { true, false })
        foreach (var ruleFirst in new[] { true, false })
        {
            var (tenantId, companyId) = await NewCompanyAsync();
            var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
            var target = await AssignmentAccountAsync(tenantId, companyId, "6");
            var revenue = await AssignmentAccountAsync(tenantId, companyId, "4");
            var ruleId = await RuleOwnerAsync(tenantId, companyId, operation, old.Id, target.Id, revenue.Id);
            await using var firstDb = CreateContext(tenantId, companyId);
            await using var firstTx = await firstDb.Database.BeginTransactionAsync();
            await new AccountRepository(firstDb).AcquireChartLockAsync(companyId);
            await using var secondDb = CreateContext(tenantId, companyId);

            if (ruleFirst)
            {
                // El handler participa en la transacción ambiente y no libera el lock antes de su commit.
                (await RuleAsync(operation, firstDb, tenantId, companyId, ruleId, target.Id, revenue.Id)).Should().BeTrue();
                firstDb.Database.CurrentTransaction.Should().NotBeNull();
                var waiting = RestrictAccountAsync(secondDb, tenantId, companyId, target.Id, disable);
                await Task.Delay(BlockedProbe);
                waiting.IsCompleted.Should().BeFalse("la regla retiene el lock hasta el commit ambiente");
                await firstTx.CommitAsync();
                (await waiting.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeFalse("la regla activa confirmada bloquea la restricción");
            }
            else
            {
                await using var chartDb = CreateContext(tenantId, companyId);
                var restriction = RestrictAccountAsync(chartDb, tenantId, companyId, target.Id, disable);
                await Task.Delay(BlockedProbe);
                restriction.IsCompleted.Should().BeFalse();
                var rule = RuleAsync(operation, secondDb, tenantId, companyId, ruleId, target.Id, revenue.Id);
                await Task.Delay(BlockedProbe);
                rule.IsCompleted.Should().BeFalse("ninguna lectura de la regla o de cuentas evita el lock del plan");
                await firstTx.CommitAsync();
                (await restriction.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
                (await rule.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeFalse("la cuenta ya no es válida al revalidar bajo el lock");
            }
            await using var verify = CreateContext(tenantId, companyId);
            var stored = await verify.Accounts.SingleAsync(a => a.Id == target.Id);
            var references = await new AccountUsageReader(verify).GetConfigurationReferencesAsync(tenantId, companyId, target.Id, CancellationToken.None);
            (references.Count > 0 && (!stored.IsActive || !stored.AllowsPosting)).Should().BeFalse();
            references.Any(r => r.Family == AccountReferenceFamily.PostingRule).Should().Be(ruleFirst);
        }
    }

    [Fact]
    public async Task Desactivar_regla_espera_el_lock_y_reactivarla_revalida_la_cuenta()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var target = await AssignmentAccountAsync(tenantId, companyId, "6");
        var revenue = await AssignmentAccountAsync(tenantId, companyId, "4");
        var ruleId = await RuleOwnerAsync(tenantId, companyId, "UpdateRule", target.Id, target.Id, revenue.Id);

        await using (var holder = CreateContext(tenantId, companyId))
        await using (var holderTx = await holder.Database.BeginTransactionAsync())
        {
            await new AccountRepository(holder).AcquireChartLockAsync(companyId);
            await using var db = CreateContext(tenantId, companyId);
            var disabling = RuleAsync("DisableRule", db, tenantId, companyId, ruleId, target.Id, revenue.Id);
            await Task.Delay(BlockedProbe);
            disabling.IsCompleted.Should().BeFalse("desactivar la regla también espera el lock del plan");
            await holderTx.CommitAsync();
            (await disabling.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
        }

        // La regla inactiva no bloquea el Plan de Cuentas…
        await using (var chart = CreateContext(tenantId, companyId))
            (await RestrictAccountAsync(chart, tenantId, companyId, target.Id, disable: true)).Should().BeTrue();

        // …y se revalida al reactivarla: la cuenta inactiva lo impide sin persistir cambios.
        await using (var db = CreateContext(tenantId, companyId))
        {
            (await RuleAsync("EnableRule", db, tenantId, companyId, ruleId, target.Id, revenue.Id)).Should().BeFalse();
            db.Database.CurrentTransaction.Should().BeNull();
        }
        await using var verify = CreateContext(tenantId, companyId);
        (await verify.PostingRules.SingleAsync(r => r.Id == ruleId)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Rollback_ambiente_revierte_crear_editar_y_activar_reglas()
    {
        foreach (var operation in new[] { "CreateRule", "UpdateRule", "EnableRule" })
        {
            var (tenantId, companyId) = await NewCompanyAsync();
            var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
            var target = await AssignmentAccountAsync(tenantId, companyId, "6");
            var revenue = await AssignmentAccountAsync(tenantId, companyId, "4");
            var ruleId = await RuleOwnerAsync(tenantId, companyId, operation, old.Id, target.Id, revenue.Id);
            await using var db = CreateContext(tenantId, companyId);
            await using var tx = await db.Database.BeginTransactionAsync();
            (await RuleAsync(operation, db, tenantId, companyId, ruleId, target.Id, revenue.Id)).Should().BeTrue(operation);
            await tx.RollbackAsync();
            (await ReadReferencesAsync(tenantId, companyId, target.Id)).Should().BeEmpty(operation);
        }
    }

    [Fact]
    public async Task Editar_regla_reemplaza_lineas_conserva_identidad_y_rollback_preserva_original()
    {
        var (tenantId, companyId) = await NewCompanyAsync();
        var old = await AssignmentAccountAsync(tenantId, companyId, "6.1");
        var target = await AssignmentAccountAsync(tenantId, companyId, "6");
        var revenue = await AssignmentAccountAsync(tenantId, companyId, "4");
        var ruleId = await RuleOwnerAsync(tenantId, companyId, "UpdateRule", old.Id, target.Id, revenue.Id);
        var original = await StoredLinesAsync(tenantId, companyId, ruleId);

        // Rollback ambiente: la configuración original queda intacta (mismas filas, mismas cuentas).
        await using (var db = CreateContext(tenantId, companyId))
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            (await RuleAsync("UpdateRule", db, tenantId, companyId, ruleId, target.Id, revenue.Id)).Should().BeTrue();
            await tx.RollbackAsync();
        }
        (await StoredLinesAsync(tenantId, companyId, ruleId)).Should().Equal(original);

        // Edición confirmada (transacción propia del handler).
        await using (var db = CreateContext(tenantId, companyId))
            (await RuleAsync("UpdateRule", db, tenantId, companyId, ruleId, target.Id, revenue.Id)).Should().BeTrue();

        await using var verify = CreateContext(tenantId, companyId);
        var rules = await verify.PostingRules.Where(r => r.SourceModule == "Sales" && r.FactType == "InvoiceIssued").ToListAsync();
        rules.Should().ContainSingle().Which.Id.Should().Be(ruleId, "la identidad de la regla no cambia");
        rules[0].IsActive.Should().BeTrue();
        var stored = await StoredLinesAsync(tenantId, companyId, ruleId);
        stored.Select(l => (l.AccountId, l.Nature, l.AmountKind)).Should().Equal(
            (target.Id, AccountNature.Debit, PostingAmountKind.PendingBalance),
            (revenue.Id, AccountNature.Credit, PostingAmountKind.Subtotal));
        stored.Select(l => l.Id).Should().NotIntersectWith(original.Select(l => l.Id), "las líneas nuevas se insertan");
        (await verify.PostingRuleLines.CountAsync(l => original.Select(o => o.Id).Contains(l.Id)))
            .Should().Be(0, "las líneas anteriores se eliminan");
        var accounts = await verify.Accounts.Where(a => stored.Select(l => l.AccountId).Contains(a.Id)).ToListAsync();
        accounts.Should().HaveCount(2).And.OnlyContain(a => a.IsActive && a.AllowsPosting && a.CompanyId == companyId,
            "no quedan referencias contables inválidas");
        (await ReadReferencesAsync(tenantId, companyId, old.Id)).Should().BeEmpty();
    }

    private async Task<List<(Guid Id, Guid AccountId, AccountNature Nature, PostingAmountKind AmountKind)>> StoredLinesAsync(
        Guid tenantId, Guid companyId, Guid ruleId)
    {
        await using var db = CreateContext(tenantId, companyId);
        return (await db.PostingRuleLines.Where(l => l.PostingRuleId == ruleId).OrderBy(l => l.SortOrder).ToListAsync())
            .Select(l => (l.Id, l.AccountId, l.Nature, l.AmountKind)).ToList();
    }

    /// <summary>
    /// Prepara la regla Sales/InvoiceIssued según la operación: ninguna (crear), activa con la cuenta
    /// anterior (editar) o inactiva ya apuntando a la cuenta objetivo (activar).
    /// </summary>
    private async Task<Guid> RuleOwnerAsync(Guid tenant, Guid company, string operation, Guid old, Guid target, Guid revenue)
    {
        if (operation == "CreateRule")
            return Guid.Empty;
        await using var db = CreateContext(tenant, company);
        var rule = PostingRule.Create(tenant, company, "Sales", "InvoiceIssued", _userId);
        rule.AddLine(operation == "EnableRule" ? target : old, AccountNature.Debit, PostingAmountKind.PendingBalance);
        rule.AddLine(revenue, AccountNature.Credit, PostingAmountKind.Subtotal);
        if (operation == "EnableRule")
            rule.Disable(_userId);
        db.PostingRules.Add(rule);
        await db.SaveChangesAsync();
        return rule.Id;
    }

    private async Task<bool> RuleAsync(string operation, ErpDbContext db, Guid tenantId, Guid companyId,
        Guid ruleId, Guid accountId, Guid revenueId)
    {
        var repo = new PostingRuleRepository(db);
        var accounts = new AccountRepository(db);
        var uow = new UnitOfWork(db);
        var tenant = new FixedCurrentTenant(tenantId);
        var company = new FixedCurrentCompany(companyId);
        var user = new FixedCurrentUser(_userId);
        var ct = CancellationToken.None;
        PostingRuleLineInput[] lines =
        [
            new(accountId, AccountNature.Debit, PostingAmountKind.PendingBalance),
            new(revenueId, AccountNature.Credit, PostingAmountKind.Subtotal),
        ];
        return operation switch
        {
            "CreateRule" => (await new CreatePostingRuleHandler(repo, accounts, uow, tenant, company, user,
                new PostgresDatabaseExceptionTranslator()).Handle(new("Sales", "InvoiceIssued", lines), ct)).IsSuccess,
            "UpdateRule" => (await new UpdatePostingRuleHandler(repo, accounts, uow, tenant, company, user)
                .Handle(new(ruleId, lines), ct)).IsSuccess,
            "EnableRule" => (await new EnablePostingRuleHandler(repo, accounts, uow, tenant, company, user)
                .Handle(new(ruleId), ct)).IsSuccess,
            _ => (await new DisablePostingRuleHandler(repo, accounts, uow, tenant, company, user)
                .Handle(new(ruleId), ct)).IsSuccess,
        };
    }

    private async Task<bool> RestrictAccountAsync(ErpDbContext db, Guid tenant, Guid company, Guid account, bool disable)
    {
        if (!disable)
            return (await UpdateHandler(db, tenant, company).Handle(
                new UpdateAccountCommand(account, "Cuenta", null, false), CancellationToken.None)).IsSuccess;
        var handler = new DisableAccountHandler(new AccountRepository(db), new AccountUsageReader(db), new UnitOfWork(db),
            new FixedCurrentTenant(tenant), new FixedCurrentCompany(company), new FixedCurrentUser(_userId));
        return (await handler.Handle(new DisableAccountCommand(account), CancellationToken.None)).IsSuccess;
    }

    private static AccountReferenceFamily Family(string operation) => operation switch
    {
        "PaymentMethod" => AccountReferenceFamily.PaymentMethod,
        "CreateCashRegister" or "UpdateCashRegister" => AccountReferenceFamily.CashRegister,
        "CashMovementReason" => AccountReferenceFamily.CashMovementReason,
        "CreateExpenseCategory" or "UpdateExpenseCategory" => AccountReferenceFamily.ExpenseCategory,
        "CreateBankAccount" or "UpdateBankAccount" => AccountReferenceFamily.CompanyBankAccount,
        _ => AccountReferenceFamily.InventoryAdjustmentReason
    };

    private sealed record AssignmentOwners(Guid Method, Guid Register, Guid Branch, Guid CashReason,
        Guid Category, Guid Subcategory, Guid Bank, Guid BankAccount, Guid InventoryReason);

    private async Task<Account> AssignmentAccountAsync(Guid tenant, Guid company, string code)
    {
        await using var db = CreateContext(tenant, company);
        var account = Account.Create(tenant, company, AccountCode.Create(code), "Cuenta", null,
            AccountType.Expense, AccountNature.Debit, true, _userId);
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    private async Task<AssignmentOwners> AssignmentOwnersAsync(Guid tenant, Guid company, Guid account, bool inactive)
    {
        await using var db = CreateContext(tenant, company);
        var method = PaymentMethod.Create(tenant, "CARD", "Tarjeta", true, false, 1, _userId, PaymentMethodDetailType.Card);
        var branch = NewBranch(tenant, company);
        var register = CashRegister.Create(tenant, company, branch.Id, "OLD", "Caja", _userId);
        register.SetAccountingAccount(account, _userId);
        var cashReason = CashMovementReason.Create(tenant, company, "REASON", "Motivo", CashMovementType.ManualExpense, 1, _userId);
        cashReason.SetAccountingAccount(account, _userId);
        var type = ExpenseCategoryNode.CreateType(tenant, company, "TYPE", "Tipo", _userId);
        var category = ExpenseCategoryNode.CreateCategory(tenant, company, type, "CAT", "Categoria", _userId);
        var subcategory = ExpenseCategoryNode.CreateSubcategory(tenant, company, category, "OLD", "Subcategoria", account, _userId);
        var bank = Bank.Create(tenant, "BANK", "Banco", "Banco", _userId);
        var bankAccount = CompanyBankAccount.Create(tenant, company, bank.Id, BankAccountType.Checking, "123", "Banco", account, _userId);
        var inventoryReason = InventoryAdjustmentReason.Create(tenant, company, "REASON", "Motivo", "Egreso", false, 1, _userId);
        if (inactive)
        {
            method.Disable(_userId);
            register.Disable(_userId);
            cashReason.Disable(_userId);
            subcategory.SetActive(false, _userId);
            bankAccount.Disable(_userId);
            inventoryReason.Disable(_userId);
        }
        db.AddRange(method, branch, register, cashReason, type, category, subcategory, bank, bankAccount, inventoryReason);
        db.PaymentMethodAccounts.Add(PaymentMethodAccount.Create(tenant, company, method.Id, account, _userId));
        db.InventoryAdjustmentReasonAccounts.Add(InventoryAdjustmentReasonAccount.Create(tenant, company, inventoryReason.Id, account, _userId));
        await db.SaveChangesAsync();
        return new(method.Id, register.Id, branch.Id, cashReason.Id, category.Id, subcategory.Id, bank.Id, bankAccount.Id, inventoryReason.Id);
    }

    private async Task<bool> AssignAsync(string operation, ErpDbContext db, Guid tenantId, Guid companyId,
        AssignmentOwners owner, Guid accountId)
    {
        var tenant = new FixedCurrentTenant(tenantId);
        var company = new FixedCurrentCompany(companyId);
        var user = new FixedCurrentUser(_userId);
        var accounts = new AccountRepository(db);
        var uow = new UnitOfWork(db);
        var registers = new CashRegisterRepository(db, company);
        var expenses = new ExpenseCategoryRepository(db, company);
        var banks = new CompanyBankAccountRepository(db, company);
        var ct = CancellationToken.None;
        switch (operation)
        {
            case "PaymentMethod":
                return (await new SetPaymentMethodAccountHandler(new PaymentMethodRepository(db), new PaymentMethodAccountRepository(db),
                    accounts, uow, tenant, company, user).Handle(new(owner.Method, accountId), ct)).IsSuccess;
            case "CreateCashRegister":
                return (await new CreateCashRegisterHandler(registers, new EmissionPointRepository(db), new BranchRepository(db),
                    new WarehouseRepository(db, company), new BusinessPartnerRepository(db), accounts, uow, tenant, company, user)
                    .Handle(new(owner.Branch, "NEW", "Nueva", AccountingAccountId: accountId), ct)).IsSuccess;
            case "UpdateCashRegister":
                return (await new UpdateCashRegisterHandler(registers, new EmissionPointRepository(db), new WarehouseRepository(db, company),
                    new BusinessPartnerRepository(db), accounts, new CashRegisterUsageGuard(new CashSessionRepository(db, company)), uow, tenant, company, user)
                    .Handle(new(owner.Register, "Caja", null, null, AccountingAccountId: accountId), ct)).IsSuccess;
            case "CashMovementReason":
                return (await new SetCashMovementReasonAccountHandler(new CashMovementReasonRepository(db), accounts, uow, tenant, company, user)
                    .Handle(new(owner.CashReason, accountId), ct)).IsSuccess;
            case "CreateExpenseCategory":
                return (await new CreateExpenseCategoryNodeHandler(expenses, accounts, uow, tenant, company, user)
                    .Handle(new("NEW", "Nueva", ExpenseCategoryNodeLevel.Subcategory, owner.Category, accountId), ct)).IsSuccess;
            case "UpdateExpenseCategory":
                return (await new UpdateExpenseCategoryNodeHandler(expenses, accounts, uow, tenant, company, user)
                    .Handle(new(owner.Subcategory, "OLD", "Subcategoria", accountId), ct)).IsSuccess;
            case "CreateBankAccount":
                return (await new CreateCompanyBankAccountHandler(banks, new BankRepository(db), accounts, uow, tenant, company, user)
                    .Handle(new(owner.Bank, BankAccountType.Checking, "456", "Nuevo", accountId), ct)).IsSuccess;
            case "UpdateBankAccount":
                return (await new UpdateCompanyBankAccountHandler(banks, accounts, uow, tenant, company, user)
                    .Handle(new(owner.BankAccount, "Banco", accountId), ct)).IsSuccess;
            default:
                return (await new SetInventoryAdjustmentReasonAccountHandler(new InventoryAdjustmentReasonRepository(db),
                    new InventoryAdjustmentReasonAccountRepository(db), accounts, uow, tenant, company, user)
                    .Handle(new(owner.InventoryReason, accountId), ct)).IsSuccess;
        }
    }

    // ── Apoyo ───────────────────────────────────────────────────────────

    private CreateAccountHandler CreateHandler(ErpDbContext db, Guid tenantId, Guid companyId) =>
        new(new AccountRepository(db), new AccountUsageReader(db), new UnitOfWork(db),
            new FixedCurrentTenant(tenantId), new FixedCurrentCompany(companyId),
            new FixedCurrentUser(_userId), new PostgresDatabaseExceptionTranslator());

    private UpdateAccountHandler UpdateHandler(ErpDbContext db, Guid tenantId, Guid companyId) =>
        new(new AccountRepository(db), new AccountUsageReader(db), new UnitOfWork(db),
            new FixedCurrentTenant(tenantId), new FixedCurrentCompany(companyId), new FixedCurrentUser(_userId));

    private async Task<IReadOnlyList<AccountConfigurationReference>> ReadReferencesAsync(
        Guid tenantId, Guid companyId, Guid accountId)
    {
        await using var db = CreateContext(tenantId, companyId);
        return await new AccountUsageReader(db).GetConfigurationReferencesAsync(tenantId, companyId, accountId, CancellationToken.None);
    }

    private async Task<bool> HasPostedAsync(Guid tenantId, Guid companyId, Guid accountId)
    {
        await using var db = CreateContext(tenantId, companyId);
        return await new AccountUsageReader(db).HasPostedJournalLinesAsync(tenantId, companyId, accountId, CancellationToken.None);
    }

    private async Task<(Guid TenantId, Guid CompanyId)> NewCompanyAsync()
    {
        await using var db = CreateContext(Guid.Empty, Guid.Empty);
        var tenant = Tenant.Create("Tenant prueba", $"t-{Guid.NewGuid():N}"[..16], _userId);
        var company = Company.CreateManaged(tenant.Id, NextRuc(), "Empresa A", createdBy: _userId);
        db.Tenants.Add(tenant);
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        return (tenant.Id, company.Id);
    }

    private async Task<Guid> NewCompanyInTenantAsync(Guid tenantId)
    {
        await using var db = CreateContext(tenantId, Guid.Empty);
        var company = Company.CreateManaged(tenantId, NextRuc(), "Empresa B", createdBy: _userId);
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        return company.Id;
    }

    private async Task<Account> AddAccountAsync(Guid tenantId, Guid companyId, string code, bool allowsPosting)
    {
        await using var db = CreateContext(tenantId, companyId);
        var account = Account.Create(tenantId, companyId, AccountCode.Create(code), $"Cuenta {code}", null,
            AccountType.Asset, AccountNature.Debit, allowsPosting, _userId);
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    private async Task AddCashRegisterAsync(Guid tenantId, Guid companyId, Guid accountId)
    {
        await using var db = CreateContext(tenantId, companyId);
        var branch = NewBranch(tenantId, companyId);
        var register = CashRegister.Create(tenantId, companyId, branch.Id, "C1", "Caja", _userId);
        register.SetAccountingAccount(accountId, _userId);
        db.Branches.Add(branch);
        db.CashRegisters.Add(register);
        await db.SaveChangesAsync();
    }

    private async Task<Guid> AddPeriodAsync(Guid tenantId, Guid companyId)
    {
        await using var db = CreateContext(tenantId, companyId);
        var period = AccountingPeriod.Create(tenantId, companyId, 2026, 7, new DateOnly(2026, 7, 1),
            new DateOnly(2026, 7, 31), _userId);
        db.AccountingPeriods.Add(period);
        await db.SaveChangesAsync();
        return period.Id;
    }

    private async Task<Guid> AddPostedEntryAsync(Guid tenantId, Guid companyId, Guid debitAccountId,
        Guid? creditAccountId = null, Guid? periodId = null)
    {
        periodId ??= await AddPeriodAsync(tenantId, companyId);
        creditAccountId ??= (await AddAccountAsync(tenantId, companyId, $"4.{Suffix()}", true)).Id;
        await using var db = CreateContext(tenantId, companyId);
        var number = await new JournalEntrySequenceRepository(db).ReserveNextNumberAsync(tenantId, companyId, 2026, CancellationToken.None);
        var entry = JournalEntry.Create(tenantId, companyId, new DateOnly(2026, 7, 15), periodId, 2026,
            "Sales", "InvoiceIssued", Guid.NewGuid(), "Asiento original", _userId);
        entry.AddLine(debitAccountId, "Débito", 100m, 0m);
        entry.AddLine(creditAccountId.Value, "Crédito", 0m, 100m);
        entry.Post(_userId, number);
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    private JournalEntry Manual(Guid tenantId, Guid companyId, Guid periodId, Guid debitId, Guid creditId) =>
        JournalEntry.CreateManual(tenantId, companyId, Guid.NewGuid(), new DateOnly(2026, 7, 16), periodId, 2026,
            "Manual de prueba", null,
            new[] { new ManualJournalLine(debitId, null, 10m, 0m), new ManualJournalLine(creditId, null, 0m, 10m) },
            2, _userId);

    private Branch NewBranch(Guid tenantId, Guid companyId) =>
        Branch.Create(tenantId, "Matriz", "Dirección", $"B{Suffix()}",
            description: null, reference: null, postalCode: null, phone: null, secondaryPhone: null,
            email: null, website: null, managerName: null, managerPosition: null, managerEmail: null,
            managerPhone: null, countryId: null, provinceId: null, cantonId: null, parishId: null,
            latitude: null, longitude: null, openingDate: null, internalNotes: null,
            isMainBranch: true, createdBy: _userId, companyId: companyId);

    private static int _ruc = Random.Shared.Next(1_000_000, 9_000_000);

    private static string NextRuc() => $"17{Interlocked.Increment(ref _ruc):D8}001";

    private static string Suffix() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private ErpDbContext CreateContext(Guid tenantId, Guid companyId) =>
        new(
            new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options,
            new FixedCurrentTenant(tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(companyId)
        );

    private sealed class FixedCurrentTenant(Guid tenantId) : ICurrentTenant
    {
        public Guid TenantId => tenantId;
        public string? Slug => null;
    }

    private sealed class FixedCurrentCompany(Guid companyId) : ICurrentCompany
    {
        public Guid CompanyId => companyId;
        public bool IsAuthenticated => true;
        public bool HasCompanyContext => companyId != Guid.Empty;
    }

    private sealed class FixedCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId => userId;
        public bool IsAuthenticated => true;
        public string? Username => null;
        public string? Email => null;
        public string? FullName => null;
        public string? Role => null;
    }

    private sealed class NoOpPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
