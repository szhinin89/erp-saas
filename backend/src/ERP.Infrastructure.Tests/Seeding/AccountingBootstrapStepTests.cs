using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Accounting.Services;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Seeding.Steps;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace ERP.Infrastructure.Tests.Seeding;

/// <summary>
/// ACCOUNTING-INITIAL-CHART-SEED-11 — cubre lo que el diagnóstico previo (ACCOUNTING-DATA-SEED-
/// AND-SMOKE-10G) encontró vacío: sin este step, ninguna Company tiene Plan de Cuentas ni
/// AccountingPeriod, así que el Posting Engine nunca encuentra una PostingRule (no hay cuentas a
/// las que apuntar) — cero JournalEntry aun con documentos operativos reales. Usa InMemory (no
/// Testcontainers): el step solo hace LINQ/Add/SaveChanges estándar, sin SQL específico de
/// Postgres.
/// </summary>
public sealed class AccountingBootstrapStepTests
{
    /// <summary>
    /// ACCOUNTING-BOOTSTRAP-TESTS-FIX: <c>MinimalPostingRules</c> tiene 8 entradas desde
    /// SUPPLIER-PAYMENTS-POSTING-15D/SUPPLIER-PAYMENTS-REVERSE-16 (agregaron "Payables"/
    /// "SupplierPaymentConfirmed" y "Payables"/"SupplierPaymentReversed"). Antes eran 6 — los
    /// tests quedaron desactualizados y fallaban contra el código real, no al revés.
    ///
    /// RETENTIONS-POSTING-RULE-SEED-01H: pasa de 8 a 9 — agrega "Retentions"/"DocumentIssued".
    ///
    /// ERP-POSTING-RULES-EXPENSES-RETENTIONS-SEED-01: pasa de 9 a 10 — agrega
    /// "Expenses"/"DocumentConfirmed", que nunca había sido sembrada.
    ///
    /// PURCHASE-RETURN-ACCOUNTING-NOT-GENERATED-01: pasa de 10 a 11 — agrega
    /// "Purchases"/"PurchaseReturn", que nunca había sido sembrada (mismo tipo de gap que
    /// Expenses/DocumentConfirmed: el traductor real existía desde P0-02 Fase 6, la regla no).
    ///
    /// PURCHASE-RETURN-CANCELLED-POSTING-RULE-01: pasa de 11 a 12 — agrega
    /// "Purchases"/"PurchaseReturnCancelled", mismo tipo de gap (traductor real desde P0-02 Fase 10,
    /// regla nunca sembrada).
    ///
    /// PURCHASE-SUPPLIER-CREDIT-APPLIED-POSTING-RULE-01: pasa de 12 a 13 — agrega
    /// "Purchases"/"SupplierCreditApplied", mismo tipo de gap (traductor real desde P0-02 Fase 7,
    /// regla nunca sembrada).
    ///
    /// PURCHASE-SUPPLIER-CREDIT-APPLICATION-REVERSED-POSTING-RULE-01: pasa de 13 a 14 — agrega
    /// "Purchases"/"SupplierCreditApplicationReversed", mismo tipo de gap (traductor real desde
    /// P0-02 Fase 7, regla nunca sembrada).
    ///
    /// ZH-SUPPLIER-CREDIT-REFUND-POSTING-02D-B: pasa de 14 a 16 — agrega
    /// "Purchases"/"SupplierCreditRefunded" y "Purchases"/"SupplierCreditRefundReversed" (antes un
    /// FactType por destino sin regla sembrada → reembolsos sin asiento).
    ///
    /// IL-7A: pasa de 16 a 19 — agrega "InitialLoad"/"OpeningInventory", "OpeningReceivables" y
    /// "OpeningPayables" (apertura de la Carga Inicial contra "3.1.04.001 Saldos de apertura").
    ///
    /// IL-8A: pasa de 19 a 20 — agrega "InitialLoad"/"ASI" (ASI de apertura), regla habilitadora
    /// sin líneas fijas.
    ///
    /// ACCOUNTING-CONTINUITY-04: pasa de 20 a 17 — "PurchaseReturnCancelled",
    /// "SupplierCreditApplicationReversed" y "SupplierCreditRefundReversed" dejan de sembrarse (sus
    /// reversas espejan el asiento histórico, sin PostingRule).
    ///
    /// ACCOUNTING-10: pasa de 17 a 18 — se siembra "Sales"/"SalesReturn".
    ///
    /// ACCOUNTING-12A/12C: + 8 — "Inventory"/"StockAdjustmentIn|Out" y las seis reglas de "Caja" (el
    /// conteo no se había actualizado en esas entregas).
    ///
    /// ACCOUNTING-FINAL-FIX: − 1 — "Payables"/"SupplierPaymentReversed" deja de sembrarse (la reversa
    /// del pago espeja el asiento histórico, sin PostingRule). Total 25.
    ///
    /// CUSTOMER-ADVANCES-V1 CA-F2: + 3 — "Finance"/"CustomerAdvanceReceived", "CustomerAdvanceApplied"
    /// y "CustomerAdvanceRefunded". Total 28.
    /// </summary>
    private const int ExpectedPostingRulesCount = 28;

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _companyId = Guid.NewGuid();
    private readonly Guid _actorId = Guid.NewGuid();

    private ErpDbContext NewDbContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(warnings =>
                warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)
            )
            // RETENTIONS-TAX-COMPONENT-POSTING-02C — un test que
            // agrega/quita líneas de un PostingRule ya trackeado por una query previa en el mismo
            // DbContext (mismo patrón que otros tests de este repo que mutan hijos de un agregado
            // ya cargado, ver AuthorizePurchaseReturnConcurrencyTests) — sin este interceptor
            // (normalmente registrado solo vía DependencyInjection.cs en producción), EF clasifica
            // mal la línea nueva como Modified en vez de Added.
            .AddInterceptors(
                new ERP.Infrastructure.Persistence.Interceptors.NewChildEntityTrackingInterceptor()
            )
            .Options;

        return new ErpDbContext(
            options,
            new FixedCurrentTenant(_tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(_companyId)
        );
    }

    [Fact]
    public async Task Primera_ejecucion_crea_plantilla_retail_y_un_periodo_anual_abierto()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var clock = new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock();
        var step = new AccountingBootstrapStep(
            db,
            clock,
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var accounts = await db.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync();
        accounts.Should().HaveCount(AccountingBootstrapStep.RetailChartAccountCount);
        accounts.Should().OnlyContain(a => a.IsActive);
        accounts.Where(a => a.ParentAccountId is null).Should().OnlyContain(a => !a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "1.1.01.001" && a.Name == "Caja general");
        accounts.Should().Contain(a => a.Code.Value == "1.1.01.002" && a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "1.1.03.002" && a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "4.1.01.002" && a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "6.5.01.001" && a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "1" && !a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "2" && !a.AllowsPosting);
        accounts.Should().Contain(a => a.Code.Value == "4.1.01" && !a.AllowsPosting);
        var cashParent = accounts.Single(a => a.Code.Value == "1.1.01");
        accounts
            .Single(a => a.Code.Value == "1.1.01.001")
            .ParentAccountId.Should()
            .Be(cashParent.Id);
        accounts
            .Where(a =>
                a.AccountType is AccountType.Asset or AccountType.Cost or AccountType.Expense
            )
            .Should()
            .OnlyContain(a => a.Nature == AccountNature.Debit);
        accounts
            .Where(a =>
                a.AccountType is AccountType.Liability or AccountType.Equity or AccountType.Income
            )
            .Should()
            .OnlyContain(a => a.Nature == AccountNature.Credit);

        var periods = await db
            .AccountingPeriods.Where(p => p.CompanyId == _companyId)
            .ToListAsync();
        periods.Should().ContainSingle();
        var fiscalYear = (await clock.TodayAsync(_companyId, _tenantId)).Year;
        periods[0].FiscalYear.Should().Be(fiscalYear);
        periods[0].StartDate.Should().Be(new DateOnly(fiscalYear, 1, 1));
        periods[0].EndDate.Should().Be(new DateOnly(fiscalYear, 12, 31));
        periods[0].Status.Should().Be(PeriodStatus.Open);
    }

    /// <summary>
    /// Cambio de ejercicio con CompanyClock real e instante fijo: el ejercicio sembrado es el del día de
    /// la empresa (America/Guayaquil), aunque UTC ya esté en enero.
    /// </summary>
    [Theory]
    [InlineData("2027-01-01T04:59:59Z", "2026-12-31", 1)] // UTC en enero, Ecuador en diciembre
    [InlineData("2027-01-01T05:00:00Z", "2027-01-01", 12)] // Ecuador ya cambió de ejercicio
    [InlineData("2028-01-01T04:59:59Z", "2027-12-31", 12)]
    [InlineData("2028-01-01T05:00:00Z", "2028-01-01", 12)]
    public async Task Cambio_de_ejercicio_siembra_el_ano_del_dia_de_la_empresa_y_no_el_de_UTC(
        string utcInstant,
        string expectedToday,
        int expectedPeriods
    )
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        await using var db = NewDbContext(Guid.NewGuid().ToString());
        var company = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(
            _tenantId,
            "1790012345001",
            "Cambio de ejercicio S.A.",
            createdBy: _actorId
        );
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var clock = new ERP.Infrastructure.Persistence.Services.CompanyClock(
            db,
            new ERP.Infrastructure.Tests.Common.FixedTimeProvider(DateTimeOffset.Parse(utcInstant, culture))
        );

        await new AccountingBootstrapStep(db, clock, NullLogger<AccountingBootstrapStep>.Instance)
            .ExecuteAsync(new CompanyBootstrapContext(_tenantId, company.Id, _actorId));

        var today = DateOnly.ParseExact(expectedToday, "yyyy-MM-dd", culture);
        (await clock.TodayAsync(company.Id, _tenantId)).Should().Be(today);
        var periods = await db.AccountingPeriods.IgnoreQueryFilters()
            .Where(p => p.CompanyId == company.Id).ToListAsync();
        periods.Should().HaveCount(expectedPeriods);
        periods.Should().OnlyContain(p => p.FiscalYear == today.Year && p.Status == PeriodStatus.Open);
        periods.Should().ContainSingle(p => p.StartDate <= today && p.EndDate >= today);
    }

    [Fact]
    public async Task Ejecutar_dos_veces_no_duplica_cuentas_ni_periodo()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        (await verifyDb.Accounts.CountAsync(a => a.CompanyId == _companyId))
            .Should()
            .Be(AccountingBootstrapStep.RetailChartAccountCount);
        (await verifyDb.AccountingPeriods.CountAsync(p => p.CompanyId == _companyId))
            .Should()
            .Be(1);
    }

    [Fact]
    public async Task Si_falta_solo_una_cuenta_crea_unicamente_la_faltante()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using (var db = NewDbContext(dbName))
        {
            var toRemove = await db.Accounts.SingleAsync(a =>
                a.CompanyId == _companyId && a.Code.Value == "6.1.01.001"
            );
            db.Accounts.Remove(toRemove);
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var accounts = await verifyDb.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync();
        accounts.Should().HaveCount(AccountingBootstrapStep.RetailChartAccountCount);
        accounts
            .Should()
            .Contain(a =>
                a.Code.Value == "6.1.01.001" && a.Name == "Gastos administrativos generales"
            );
    }

    [Fact]
    public async Task Si_empresa_tenia_seed_minimo_crea_solo_las_cuentas_retail_faltantes()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            var legacyAccounts = new[]
            {
                ("1.1.01.001", "Caja General Legacy", AccountType.Asset, AccountNature.Debit),
                ("1.1.02.001", "Bancos Legacy", AccountType.Asset, AccountNature.Debit),
                (
                    "1.1.03.001",
                    "Cuentas por cobrar clientes Legacy",
                    AccountType.Asset,
                    AccountNature.Debit
                ),
                (
                    "1.1.04.001",
                    "Inventario mercaderías Legacy",
                    AccountType.Asset,
                    AccountNature.Debit
                ),
                (
                    "1.1.05.001",
                    "IVA crédito tributario Legacy",
                    AccountType.Asset,
                    AccountNature.Debit
                ),
                (
                    "2.1.01.001",
                    "Cuentas por pagar proveedores Legacy",
                    AccountType.Liability,
                    AccountNature.Credit
                ),
                ("2.1.02.001", "IVA por pagar Legacy", AccountType.Liability, AccountNature.Credit),
                ("2.1.03.001", "ICE por pagar Legacy", AccountType.Liability, AccountNature.Credit),
                ("3.1.01.001", "Capital Legacy", AccountType.Equity, AccountNature.Credit),
                (
                    "3.1.02.001",
                    "Resultados acumulados Legacy",
                    AccountType.Equity,
                    AccountNature.Credit
                ),
                ("4.1.01.001", "Ventas Legacy", AccountType.Income, AccountNature.Credit),
                ("5.1.01.001", "Costo de ventas Legacy", AccountType.Cost, AccountNature.Debit),
                (
                    "6.1.01.001",
                    "Gastos administrativos Legacy",
                    AccountType.Expense,
                    AccountNature.Debit
                ),
            };

            foreach (var (code, name, type, nature) in legacyAccounts)
            {
                db.Accounts.Add(
                    ERP.Domain.Modules.Accounting.Entities.Account.Create(
                        _tenantId,
                        _companyId,
                        ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create(code),
                        name,
                        parentAccountId: null,
                        accountType: type,
                        nature: nature,
                        allowsPosting: true,
                        createdBy: _actorId
                    )
                );
            }
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var accounts = await verifyDb.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync();
        accounts.Should().HaveCount(AccountingBootstrapStep.RetailChartAccountCount);
        accounts.Should().ContainSingle(a => a.Code.Value == "1.1.01.001");
        accounts.Single(a => a.Code.Value == "1.1.01.001").Name.Should().Be("Caja General Legacy");
        accounts.Single(a => a.Code.Value == "1.1.01.001").ParentAccountId.Should().BeNull();
        accounts.Should().Contain(a => a.Code.Value == "1.1.01.002" && a.Name == "Caja chica");
        accounts
            .Should()
            .Contain(a => a.Code.Value == "4.1.01.002" && a.Name == "Ventas tarifa 0%");
    }

    [Fact]
    public async Task No_sobrescribe_cuenta_existente_editada_por_usuario()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            db.Accounts.Add(
                ERP.Domain.Modules.Accounting.Entities.Account.Create(
                    _tenantId,
                    _companyId,
                    ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.01.001"),
                    "Caja editada por admin",
                    parentAccountId: null,
                    accountType: AccountType.Asset,
                    nature: AccountNature.Debit,
                    allowsPosting: false,
                    createdBy: _actorId
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var edited = await verifyDb.Accounts.SingleAsync(a =>
            a.CompanyId == _companyId && a.Code.Value == "1.1.01.001"
        );
        edited.Name.Should().Be("Caja editada por admin");
        edited.AllowsPosting.Should().BeFalse();
        edited.ParentAccountId.Should().BeNull();
    }

    /// <summary>
    /// ACCOUNTING-CONTINUITY-04 / ACCOUNTING-FINAL-FIX — los hechos de reverso sin consumidor productivo
    /// (incluido "Payables"/"SupplierPaymentReversed") no están en el catálogo ni se siembran; una regla
    /// existente se conserva intacta (nunca se borra ni se "corrige") y la reversa del pago sigue pidiendo
    /// el espejo del asiento persistido del pago confirmado.
    /// </summary>
    [Fact]
    public async Task No_siembra_reglas_de_reverso_reemplazadas_por_el_espejo_historico()
    {
        ERP.Application.Modules.Accounting.Posting.PostingFactCatalog.Find("Payables", "SupplierPaymentReversed")
            .Should().BeNull();

        var dbName = Guid.NewGuid().ToString();
        AccountingBootstrapStep Step(ErpDbContext db) => new(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );
        await using (var db = NewDbContext(dbName))
        {
            await Step(db).ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
            (await db.PostingRules.Where(r => r.CompanyId == _companyId).Select(r => r.FactType).ToListAsync())
                .Should().NotContain(["PurchaseReturnCancelled", "SupplierCreditApplicationReversed",
                    "SupplierCreditRefundReversed", "SupplierPaymentReversed"]);

            // Regla heredada (forma previa exacta) de una instalación anterior.
            var payables = await db.Accounts.SingleAsync(a => a.CompanyId == _companyId && a.Code.Value == "2.1.01.001");
            var legacy = ERP.Domain.Modules.Accounting.Entities.PostingRule.Create(
                _tenantId, _companyId, "Payables", "SupplierPaymentReversed", _actorId);
            legacy.AddLine(payables.Id, AccountNature.Credit, PostingAmountKind.GrandTotal);
            db.PostingRules.Add(legacy);
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
            await Step(db).ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        await using (var verify = NewDbContext(dbName))
        {
            var kept = await verify.PostingRules.Include(r => r.Lines)
                .SingleAsync(r => r.CompanyId == _companyId && r.FactType == "SupplierPaymentReversed");
            kept.Lines.Should().ContainSingle().Which.AmountKind.Should().Be(PostingAmountKind.GrandTotal);
        }

        var reversals = new Moq.Mock<ERP.Application.Modules.Accounting.Continuity.IAccountingReversalRecorder>();
        var paymentId = Guid.NewGuid();
        var reversedEvent = new ERP.Domain.Modules.Payables.Events.SupplierPaymentReversedEvent(
            _tenantId, paymentId, _companyId, Guid.NewGuid(), 10m, new DateOnly(2026, 10, 1), "error de digitación", [], []);
        await new ERP.Application.Modules.Accounting.Posting.Translators.SupplierPaymentReversedPostingTranslator(reversals.Object)
            .Handle(reversedEvent, CancellationToken.None);
        reversals.Verify(r => r.RecordSourceAsync(_tenantId, _companyId, "Payables", "SupplierPaymentConfirmed",
            paymentId, "error de digitación", reversedEvent.OccurredOn, Moq.It.IsAny<CancellationToken>()), Moq.Times.Once);
    }

    [Fact]
    public async Task Primera_ejecucion_crea_8_posting_rules_minimas_una_por_cada_traductor_real()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rules = await db
            .PostingRules.Include(r => r.Lines)
            .Where(r => r.CompanyId == _companyId)
            .ToListAsync();

        rules.Should().HaveCount(ExpectedPostingRulesCount);
        rules.Should().OnlyContain(r => r.IsActive);
        rules
            .Select(r => (r.SourceModule, r.FactType))
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    ("Sales", "InvoiceIssued"),
                    ("Sales", "SalesReturn"),
                    ("Sales", "CostOfGoodsSold"),
                    ("Sales", "CostOfGoodsSoldReversed"),
                    ("Purchases", "InvoiceReceived"),
                    ("Purchases", "PurchaseCreditNoteAuthorized"),
                    ("Finance", "CollectionApplied"),
                    ("Finance", "CustomerAdvanceReceived"),
                    ("Finance", "CustomerAdvanceApplied"),
                    ("Finance", "CustomerAdvanceRefunded"),
                    ("Payables", "SupplierPaymentConfirmed"),
                    ("Retentions", "DocumentIssued"),
                    ("Expenses", "DocumentConfirmed"),
                    ("Purchases", "PurchaseReturn"),
                    ("Purchases", "SupplierCreditApplied"),
                    ("Purchases", "SupplierCreditRefunded"),
                    ("InitialLoad", "OpeningInventory"),
                    ("InitialLoad", "OpeningReceivables"),
                    ("InitialLoad", "OpeningPayables"),
                    ("InitialLoad", "ASI"),
                    ("Inventory", "StockAdjustmentIn"),
                    ("Inventory", "StockAdjustmentOut"),
                    ("Caja", "ManualIncome"),
                    ("Caja", "ManualExpense"),
                    ("Caja", "Withdrawal"),
                    ("Caja", "BankDeposit"),
                    ("Caja", "CashCountSurplus"),
                    ("Caja", "CashCountShortage"),
                }
            );

        // ZH-SUPPLIER-CREDIT-REFUND-POSTING-02D-B — la regla de reembolso de SupplierCredit
        // tiene UNA sola línea fija (Anticipos a proveedores, GrandTotal): la contrapartida
        // Caja/Banco es siempre dinámica vía PostingFact.Allocations (cuenta real del destino).
        var refundRules = rules.Where(r => r.FactType.StartsWith("SupplierCreditRefund")).ToList();
        refundRules.Should().HaveCount(1);
        foreach (
            var (factType, nature) in new[]
            {
                ("SupplierCreditRefunded", AccountNature.Credit),
            }
        )
        {
            var line = refundRules
                .Single(r => r.FactType == factType)
                .Lines.Should()
                .ContainSingle()
                .Which;
            line.Nature.Should().Be(nature);
            line.AmountKind.Should().Be(PostingAmountKind.GrandTotal);
            (await db.Accounts.SingleAsync(a => a.Id == line.AccountId))
                .Code.Value.Should()
                .Be("1.1.03.004");
        }

        // El resto de reglas tiene sus líneas fijas (>=2). Las 2 reglas de Pagos a Proveedores
        // (ZH-SUPPLIER-PAYMENT-UNAPPLIED-ADVANCE-02C, ADR-035) fijan CxP (AppliedToPayable) +
        // "Anticipos a proveedores" (SupplierCredit); el Haber/Debe por cada medio de pago sigue
        // siendo dinámico vía PostingFact.Allocations.
        // IL-8A — el ASI de apertura es la única regla sin líneas fijas (todas son Allocations).
        var openingJournalRule = rules.Single(r => r.SourceModule == "InitialLoad" && r.FactType == "ASI");
        openingJournalRule.Lines.Should().BeEmpty();
        // ACCOUNTING-12A/12C — ajustes y arqueo fijan una línea (el otro lado es dinámico); los movimientos
        // de caja son reglas habilitadoras sin líneas fijas.
        var dynamicSideRules = rules.Where(r => r.SourceModule is "Inventory" or "Caja").ToList();
        dynamicSideRules.Should().OnlyContain(r => r.Lines.Count <= 1);
        rules.Except(refundRules).Except([openingJournalRule]).Except(dynamicSideRules)
            .Should().OnlyContain(r => r.Lines.Count >= 2);

        async Task AssertSupplierPaymentRuleAsync(string factType, AccountNature nature)
        {
            var rule = rules.Single(r => r.SourceModule == "Payables" && r.FactType == factType);
            rule.Lines.Should().HaveCount(2);
            rule.Lines.Should().OnlyContain(l => l.Nature == nature);
            var applied = rule.Lines.Single(l =>
                l.AmountKind == PostingAmountKind.AppliedToPayable
            );
            (await db.Accounts.SingleAsync(a => a.Id == applied.AccountId))
                .Code.Value.Should()
                .Be("2.1.01.001");
            var advance = rule.Lines.Single(l => l.AmountKind == PostingAmountKind.SupplierCredit);
            (await db.Accounts.SingleAsync(a => a.Id == advance.AccountId))
                .Code.Value.Should()
                .Be("1.1.03.004");
        }

        await AssertSupplierPaymentRuleAsync("SupplierPaymentConfirmed", AccountNature.Debit);

        // PAYABLES-PAYMENTS-LEGACY-CLEANUP-14 — "Finance"/"SupplierPaymentApplied" ya no se siembra
        // (sin RegisterPaymentCommand/traductor que lo dispare, sería configuración muerta).
        rules
            .Should()
            .NotContain(r => r.SourceModule == "Finance" && r.FactType == "SupplierPaymentApplied");
        rules
            .Should()
            .NotContain(r =>
                r.SourceModule == "Purchases" && r.FactType == "PurchaseCreditNoteCancelled"
            );
    }

    /// <summary>
    /// PURCHASE-CREDIT-NOTE-DISCOUNT-POSTING-ACCOUNT-01 — el seed de una company nueva crea la
    /// PostingRule "Purchases"/"PurchaseCreditNoteAuthorized" con Subtotal/TaxIce acreditando
    /// "4.2.01.002 Descuentos obtenidos en compras" — nunca "1.1.04.001 Inventario mercaderias" (NC
    /// por descuento no mueve inventario ni Kardex, a diferencia de NC por devolución).
    /// </summary>
    [Fact]
    public async Task Seed_crea_postingrule_purchasecreditnoteauthorized_acreditando_descuentos_no_inventario()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Purchases"
                && r.FactType == "PurchaseCreditNoteAuthorized"
            );
        rule.Lines.Should().HaveCount(4);

        var discountAccountId = (
            await db.Accounts.SingleAsync(a =>
                a.CompanyId == _companyId && a.Code.Value == "4.2.01.002"
            )
        ).Id;

        var subtotalLine = rule
            .Lines.Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.Subtotal)
            .Which;
        subtotalLine.Nature.Should().Be(AccountNature.Credit);
        subtotalLine.AccountId.Should().Be(discountAccountId);

        var iceLine = rule
            .Lines.Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.TaxIce)
            .Which;
        iceLine.Nature.Should().Be(AccountNature.Credit);
        iceLine.AccountId.Should().Be(discountAccountId);

        var accountCodesById = await db
            .Accounts.Where(a => a.CompanyId == _companyId)
            .ToDictionaryAsync(a => a.Id, a => a.Code.Value);
        rule.Lines.Select(l => accountCodesById[l.AccountId])
            .Should()
            .NotContain("1.1.04.001", "NC por descuento nunca debe tocar Inventario mercaderias");
    }

    /// <summary>
    /// RETENTIONS-POSTING-RULE-SEED-01H / RETENTIONS-TAX-COMPONENT-POSTING-02C — el seed crea la
    /// PostingRule de Retentions con las 3 líneas exactas del ejemplo conceptual de
    /// docs/specifications/retentions-module-design.md § "Impacto contable" separado por componente
    /// tributario: Debe CxP proveedor (total, <see cref="PostingAmountKind.Retention"/>), Haber
    /// Retenciones IVA por pagar (<see cref="PostingAmountKind.RetentionVat"/>), Haber Retenciones
    /// Renta por pagar (<see cref="PostingAmountKind.RetentionIncome"/>) — 01H sembraba solo 2
    /// líneas (IVA+Renta combinados bajo <c>Retention</c>); 02C separa el crédito.
    /// </summary>
    [Fact]
    public async Task Seed_crea_postingrule_retentions_documentissued_con_debe_cxp_y_haber_iva_y_renta_separados()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Retentions"
                && r.FactType == "DocumentIssued"
            );

        rule.IsActive.Should().BeTrue();
        rule.Lines.Should().HaveCount(3);

        var debitLine = rule
            .Lines.Should()
            .ContainSingle(l => l.Nature == AccountNature.Debit)
            .Which;
        debitLine.AmountKind.Should().Be(PostingAmountKind.Retention);
        (await db.Accounts.SingleAsync(a => a.Id == debitLine.AccountId))
            .Code.Value.Should()
            .Be(
                "2.1.01.001",
                because: "Debe = CxP proveedor, cuenta genérica ya usada por el resto del ERP"
            );

        var creditLines = rule.Lines.Where(l => l.Nature == AccountNature.Credit).ToList();
        creditLines.Should().HaveCount(2);

        var vatLine = creditLines
            .Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.RetentionVat)
            .Which;
        (await db.Accounts.SingleAsync(a => a.Id == vatLine.AccountId))
            .Code.Value.Should()
            .Be(
                "2.1.02.002",
                because: "Haber = Retenciones IVA por pagar, cuenta canónica del plan retail"
            );

        var incomeLine = creditLines
            .Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.RetentionIncome)
            .Which;
        (await db.Accounts.SingleAsync(a => a.Id == incomeLine.AccountId))
            .Code.Value.Should()
            .Be(
                "2.1.02.003",
                because: "Haber = Retenciones Renta por pagar, cuenta canónica del plan retail ya sembrada sin usar"
            );
    }

    /// <summary>
    /// ERP-POSTING-RULES-EXPENSES-RETENTIONS-SEED-01 — la PostingRule de "Expenses"/"DocumentConfirmed"
    /// nunca existió en MinimalPostingRules (a diferencia de Retentions/DocumentIssued, que 01H sí
    /// sembraba, aunque incompleta). Confirma las 2 líneas fijas esperadas: Debe IVA crédito
    /// tributario (si el gasto tiene IVA) y Haber CxP proveedores por el total — la línea Debe por
    /// cada categoría/subcategoría de gasto es dinámica vía PostingFact.Allocations en
    /// ExpenseDocumentConfirmedPostingTranslator, no representable como PostingRuleLine fija.
    /// </summary>
    [Fact]
    public async Task Seed_crea_postingrule_expenses_documentconfirmed_con_debe_iva_y_haber_cxp()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Expenses"
                && r.FactType == "DocumentConfirmed"
            );

        rule.IsActive.Should().BeTrue();
        rule.Lines.Should().HaveCount(2);

        var debitLine = rule
            .Lines.Should()
            .ContainSingle(l => l.Nature == AccountNature.Debit)
            .Which;
        debitLine.AmountKind.Should().Be(PostingAmountKind.TaxVat);
        (await db.Accounts.SingleAsync(a => a.Id == debitLine.AccountId))
            .Code.Value.Should()
            .Be(
                "1.1.05.001",
                because: "Debe = IVA crédito tributario, se omite en cero si el gasto no tiene IVA"
            );

        var creditLine = rule
            .Lines.Should()
            .ContainSingle(l => l.Nature == AccountNature.Credit)
            .Which;
        creditLine.AmountKind.Should().Be(PostingAmountKind.GrandTotal);
        (await db.Accounts.SingleAsync(a => a.Id == creditLine.AccountId))
            .Code.Value.Should()
            .Be("2.1.01.001", because: "Haber = CxP proveedores por el total del gasto");
    }

    /// <summary>
    /// PURCHASE-RETURN-ACCOUNTING-NOT-GENERATED-01 — la PostingRule de "Purchases"/"PurchaseReturn"
    /// nunca existió en MinimalPostingRules, aunque PurchaseReturnAuthorizedPostingTranslator existe
    /// desde P0-02 Fase 6: sin esta regla, AuthorizePurchaseReturnHandler autorizaba la devolución
    /// (Kardex/CxP/SupplierCredit ya aplicados por PurchaseReturn.Authorize()) pero el posting
    /// fallaba fail-closed "RULE_NOT_FOUND" en silencio (solo un warning de log, nunca revierte la
    /// autorización) — la devolución quedaba sin JournalEntry. Confirma las 8 líneas del hecho
    /// compuesto de §19.1bis: Debe CxP/Crédito proveedor/Variación de costo, Haber Inventario/IVA/
    /// ICE/IRBPNR/Variación de costo — espejo de InvoiceReceived + los 5 campos de PostingFact
    /// agregados en la Remediación 01.
    /// </summary>
    [Fact]
    public async Task Seed_crea_postingrule_purchases_purchasereturn_con_debe_cxp_y_haber_inventario()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Purchases"
                && r.FactType == "PurchaseReturn"
            );

        rule.IsActive.Should().BeTrue();
        rule.Lines.Should().HaveCount(8);

        var debitLines = rule.Lines.Where(l => l.Nature == AccountNature.Debit).ToList();
        debitLines.Should().HaveCount(3);

        var payableLine = debitLines
            .Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.AppliedToPayable)
            .Which;
        (await db.Accounts.SingleAsync(a => a.Id == payableLine.AccountId))
            .Code.Value.Should()
            .Be(
                "2.1.01.001",
                because: "Debe = CxP proveedores, se reduce por el monto aplicado de la devolución"
            );

        var creditLines = rule.Lines.Where(l => l.Nature == AccountNature.Credit).ToList();
        creditLines.Should().HaveCount(5);

        var inventoryLine = creditLines
            .Should()
            .ContainSingle(l => l.AmountKind == PostingAmountKind.HistoricalCost)
            .Which;
        (await db.Accounts.SingleAsync(a => a.Id == inventoryLine.AccountId))
            .Code.Value.Should()
            .Be(
                "1.1.04.001",
                because: "Haber = Inventario mercaderías, por el costo histórico de lo devuelto"
            );
    }

    /// <summary>
    /// PURCHASE-SUPPLIER-CREDIT-APPLIED-POSTING-RULE-01 — la PostingRule de
    /// "Purchases"/"SupplierCreditApplied" nunca existió en MinimalPostingRules, aunque
    /// SupplierCreditAppliedPostingTranslator existe desde P0-02 Fase 7. Confirma el hecho de una
    /// sola línea por lado (GrandTotal, sin IVA/ICE): Debe CxP proveedores (se reduce lo exigible de
    /// la factura destino), Haber "1.1.03.004 Anticipos a proveedores" (se reduce el crédito a favor
    /// ya reconocido como activo).
    /// </summary>
    [Fact]
    public async Task Seed_crea_postingrule_purchases_suppliercreditapplied_con_debe_cxp_y_haber_anticipos()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Purchases"
                && r.FactType == "SupplierCreditApplied"
            );

        rule.IsActive.Should().BeTrue();
        rule.Lines.Should().HaveCount(2);

        var debitLine = rule
            .Lines.Should()
            .ContainSingle(l => l.Nature == AccountNature.Debit)
            .Which;
        debitLine.AmountKind.Should().Be(PostingAmountKind.GrandTotal);
        (await db.Accounts.SingleAsync(a => a.Id == debitLine.AccountId))
            .Code.Value.Should()
            .Be(
                "2.1.01.001",
                because: "Debe = CxP proveedores, se reduce por el monto de crédito aplicado a la factura destino"
            );

        var creditLine = rule
            .Lines.Should()
            .ContainSingle(l => l.Nature == AccountNature.Credit)
            .Which;
        creditLine.AmountKind.Should().Be(PostingAmountKind.GrandTotal);
        (await db.Accounts.SingleAsync(a => a.Id == creditLine.AccountId))
            .Code.Value.Should()
            .Be(
                "1.1.03.004",
                because: "Haber = Anticipos a proveedores, se reduce el crédito a favor ya reconocido como activo"
            );
    }

    /// <summary>
    /// RETENTIONS-POSTING-RULE-SEED-01H — caso 6 del plan de tests: si a la empresa le falta (o
    /// no permite asiento en) la cuenta canónica de Retenciones IVA por pagar, el seed NO crea la
    /// PostingRule de Retentions — mismo criterio fail-closed ya usado por el resto de
    /// MinimalPostingRules (ver No_crea_posting_rule_si_una_cuenta_requerida_no_permite_asiento) —
    /// nunca crea una regla con una cuenta inválida/silenciosa. Las demás reglas no se ven afectadas.
    /// </summary>
    [Fact]
    public async Task No_crea_posting_rule_de_retentions_si_la_cuenta_de_retencion_iva_no_permite_asiento()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            db.Accounts.Add(
                ERP.Domain.Modules.Accounting.Entities.Account.Create(
                    _tenantId,
                    _companyId,
                    ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("2.1.02.002"),
                    "Retenciones IVA por pagar no postable",
                    parentAccountId: null,
                    accountType: AccountType.Liability,
                    nature: AccountNature.Credit,
                    allowsPosting: false,
                    createdBy: _actorId
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb.PostingRules.Where(r => r.CompanyId == _companyId).ToListAsync();
        rules
            .Should()
            .NotContain(r => r.SourceModule == "Retentions" && r.FactType == "DocumentIssued");
        rules.Should().Contain(r => r.SourceModule == "Sales" && r.FactType == "InvoiceIssued");
        rules
            .Should()
            .Contain(r => r.SourceModule == "Payables" && r.FactType == "SupplierPaymentConfirmed");
    }

    /// <summary>
    /// ERP-POSTING-RULES-EXPENSES-RETENTIONS-SEED-01 — mismo criterio fail-closed que el resto de
    /// MinimalPostingRules: si la cuenta canónica de IVA crédito tributario no permite asiento, el
    /// seed NO crea la PostingRule de Expenses (nunca con una cuenta inválida/silenciosa). Las
    /// demás reglas no se ven afectadas.
    /// </summary>
    [Fact]
    public async Task No_crea_posting_rule_de_expenses_si_la_cuenta_de_iva_no_permite_asiento()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            db.Accounts.Add(
                ERP.Domain.Modules.Accounting.Entities.Account.Create(
                    _tenantId,
                    _companyId,
                    ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.05.001"),
                    "IVA credito tributario no postable",
                    parentAccountId: null,
                    accountType: AccountType.Asset,
                    nature: AccountNature.Debit,
                    allowsPosting: false,
                    createdBy: _actorId
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb.PostingRules.Where(r => r.CompanyId == _companyId).ToListAsync();
        rules
            .Should()
            .NotContain(r => r.SourceModule == "Expenses" && r.FactType == "DocumentConfirmed");
        rules.Should().Contain(r => r.SourceModule == "Sales" && r.FactType == "InvoiceIssued");
        rules
            .Should()
            .Contain(r => r.SourceModule == "Retentions" && r.FactType == "DocumentIssued");
    }

    [Fact]
    public async Task No_crea_posting_rule_si_una_cuenta_requerida_no_permite_asiento()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            db.Accounts.Add(
                ERP.Domain.Modules.Accounting.Entities.Account.Create(
                    _tenantId,
                    _companyId,
                    ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.01.001"),
                    "Caja no postable",
                    parentAccountId: null,
                    accountType: AccountType.Asset,
                    nature: AccountNature.Debit,
                    allowsPosting: false,
                    createdBy: _actorId
                )
            );
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb.PostingRules.Where(r => r.CompanyId == _companyId).ToListAsync();
        rules
            .Should()
            .NotContain(r => r.SourceModule == "Finance" && r.FactType == "CollectionApplied");
        // SALES-CASH-VS-RECEIVABLE-POSTING-SPLIT-AND-CANCEL-REVERSAL-01 Lote 3 — "1.1.01.001 Caja
        // general" ahora también es la cuenta de la línea Debe CashApplied de "Sales"/
        // "InvoiceIssued" (antes solo la usaba "Finance"/"CollectionApplied"), así que una cuenta
        // "1.1.01.001" no postable ahora bloquea AMBAS reglas fail-closed, no solo CollectionApplied.
        rules
            .Should()
            .NotContain(r => r.SourceModule == "Sales" && r.FactType == "InvoiceIssued");
        // CUSTOMER-ADVANCES-V1 — recepción y devolución usan esa cuenta por defecto; la aplicación no.
        rules
            .Where(r => r.FactType.StartsWith("CustomerAdvance"))
            .Select(r => r.FactType)
            .Should()
            .Equal("CustomerAdvanceApplied");
    }

    [Theory]
    [InlineData("CustomerAdvanceReceived", "1.1.01.001", "2.1.01.002")]
    [InlineData("CustomerAdvanceApplied", "2.1.01.002", "1.1.03.001")]
    [InlineData("CustomerAdvanceRefunded", "2.1.01.002", "1.1.01.001")]
    public async Task Seed_crea_las_reglas_de_anticipos_de_clientes_con_cuentas_propias_de_la_empresa(
        string factType,
        string debitCode,
        string creditCode
    )
    {
        await using var db = NewDbContext(Guid.NewGuid().ToString());
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var rule = await db
            .PostingRules.Include(r => r.Lines)
            .SingleAsync(r => r.CompanyId == _companyId && r.SourceModule == "Finance" && r.FactType == factType);
        rule.Lines.Should().HaveCount(2);
        rule.Lines.Should().OnlyContain(l => l.AmountKind == PostingAmountKind.GrandTotal);
        var accounts = await db.Accounts.Where(a => a.CompanyId == _companyId).ToDictionaryAsync(a => a.Id);
        accounts[rule.Lines.Single(l => l.Nature == AccountNature.Debit).AccountId].Code.Value.Should().Be(debitCode);
        accounts[rule.Lines.Single(l => l.Nature == AccountNature.Credit).AccountId].Code.Value.Should().Be(creditCode);
        rule.Lines.Select(l => accounts[l.AccountId])
            .Should()
            .OnlyContain(a => a.IsActive && a.AllowsPosting);
        var advances = accounts.Values.Single(a => a.Code.Value == "2.1.01.002");
        advances.AccountType.Should().Be(AccountType.Liability);
        advances.Nature.Should().Be(AccountNature.Credit);
    }

    [Fact]
    public async Task Cada_posting_rule_referencia_solo_cuentas_del_plan_sembrado()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var accountIds = (await db.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync())
            .Select(a => a.Id)
            .ToHashSet();
        var rules = await db
            .PostingRules.Include(r => r.Lines)
            .Where(r => r.CompanyId == _companyId)
            .ToListAsync();

        rules.SelectMany(r => r.Lines).Should().OnlyContain(l => accountIds.Contains(l.AccountId));
    }

    [Fact]
    public async Task Ejecutar_dos_veces_no_duplica_posting_rules()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        (await verifyDb.PostingRules.CountAsync(r => r.CompanyId == _companyId))
            .Should()
            .Be(ExpectedPostingRulesCount);
    }

    [Fact]
    public async Task No_toca_una_posting_rule_ya_editada_por_el_admin()
    {
        var dbName = Guid.NewGuid().ToString();

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using (var db = NewDbContext(dbName))
        {
            var rule = await db.PostingRules.SingleAsync(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Sales"
                && r.FactType == "InvoiceIssued"
            );
            rule.Disable(_actorId);
            await db.SaveChangesAsync();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb
            .PostingRules.Where(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Sales"
                && r.FactType == "InvoiceIssued"
            )
            .ToListAsync();
        rules
            .Should()
            .ContainSingle(
                because: "la regla ya existe (aunque deshabilitada) — el seed nunca re-crea ni reactiva una regla existente"
            )
            .Which.IsActive.Should()
            .BeFalse();
    }

    /// <summary>
    /// ACCOUNTING-CHART-CANONICAL-HIERARCHY-01 Fase 8/Test de bootstrap: la plantilla RetailChart
    /// sembrada debe pasar el diagnóstico de invariantes sin ningún hallazgo — 0 padres
    /// faltantes/desalineados, 0 diferencias Level vs profundidad de código, 0 ciclos, 0 cuentas
    /// con hijas y AllowsPosting=true.
    /// </summary>
    [Fact]
    public async Task Plantilla_retail_sembrada_no_tiene_inconsistencias_de_jerarquia()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var accounts = await db.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync();
        var postingRules = await db
            .PostingRules.Include(r => r.Lines)
            .Where(r => r.CompanyId == _companyId)
            .ToListAsync();
        var report = AccountHierarchyDiagnostics.Analyze(accounts, postingRules);

        report.Issues.Should().BeEmpty();
    }

    /// <summary>
    /// ACCOUNTING-CHART-CANONICAL-HIERARCHY-01 Fase 2: las 10 cuentas agrupadoras intermedias
    /// faltantes (código de 4 segmentos parentado directo bajo uno de 2) quedan creadas con el
    /// padre canónico correcto, y el bug de dato preexistente ("5.1.02" bajo "5" en vez de "5.1")
    /// queda corregido.
    /// </summary>
    [Fact]
    public async Task Crea_las_10_cuentas_agrupadoras_intermedias_faltantes_con_padre_canonico()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var db = NewDbContext(dbName);
        var step = new AccountingBootstrapStep(
            db,
            new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
            NullLogger<AccountingBootstrapStep>.Instance
        );

        await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

        var accounts = await db.Accounts.Where(a => a.CompanyId == _companyId).ToListAsync();
        var byCode = accounts.ToDictionary(a => a.Code.Value);

        var expectedIntermediates = new[]
        {
            ("3.1.01", "3.1"),
            ("3.1.02", "3.1"),
            ("3.1.03", "3.1"),
            ("4.2.01", "4.2"),
            ("5.1.01", "5.1"),
            ("6.1.01", "6.1"),
            ("6.2.01", "6.2"),
            ("6.3.01", "6.3"),
            ("6.4.01", "6.4"),
            ("6.5.01", "6.5"),
        };

        foreach (var (code, parentCode) in expectedIntermediates)
        {
            byCode.Should().ContainKey(code);
            var account = byCode[code];
            account.AllowsPosting.Should().BeFalse();
            account.IsActive.Should().BeTrue();
            account.ParentAccountId.Should().Be(byCode[parentCode].Id);
        }

        byCode["5.1.02"].ParentAccountId.Should().Be(byCode["5.1"].Id);
    }

    // ══════════════════════════════════════════════════════════════════════
    // RETENTIONS-TAX-COMPONENT-POSTING-02C — idempotencia de la regla vigente de 3 líneas
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Escenario 5(c) del plan de tests: una company que ya tiene la forma vigente (3 líneas) no
    /// se modifica al volver a correr <c>ExecuteAsync</c> — mismos Ids de línea, sin duplicar ni
    /// re-insertar nada (mismo criterio de idempotencia del resto del seed).
    /// </summary>
    [Fact]
    public async Task Empresa_con_regla_ya_completa_de_3_lineas_no_se_modifica()
    {
        var dbName = Guid.NewGuid().ToString();
        List<Guid> originalLineIds;

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using (var db = NewDbContext(dbName))
        {
            var rule = await db
                .PostingRules.Include(r => r.Lines)
                .SingleAsync(r =>
                    r.CompanyId == _companyId
                    && r.SourceModule == "Retentions"
                    && r.FactType == "DocumentIssued"
                );
            originalLineIds = rule.Lines.Select(l => l.Id).OrderBy(id => id).ToList();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb
            .PostingRules.Include(r => r.Lines)
            .Where(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Retentions"
                && r.FactType == "DocumentIssued"
            )
            .ToListAsync();

        rules.Should().ContainSingle();
        var finalLineIds = rules[0].Lines.Select(l => l.Id).OrderBy(id => id).ToList();
        finalLineIds
            .Should()
            .BeEquivalentTo(
                originalLineIds,
                because: "no debe agregar, quitar ni recrear líneas ya correctas"
            );
    }

    /// <summary>
    /// Una company que ya tiene la forma vigente (5 líneas) no se modifica al volver a correr
    /// <c>ExecuteAsync</c> — mismos Ids de línea, sin duplicar ni re-insertar nada (idempotencia).
    /// </summary>
    [Fact]
    public async Task Empresa_con_regla_SalesInvoiceIssued_ya_vigente_no_se_modifica()
    {
        var dbName = Guid.NewGuid().ToString();
        List<Guid> originalLineIds;

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));

            var rule = await db
                .PostingRules.Include(r => r.Lines)
                .SingleAsync(r =>
                    r.CompanyId == _companyId
                    && r.SourceModule == "Sales"
                    && r.FactType == "InvoiceIssued"
                );
            originalLineIds = rule.Lines.Select(l => l.Id).OrderBy(id => id).ToList();
        }

        await using (var db = NewDbContext(dbName))
        {
            var step = new AccountingBootstrapStep(
                db,
                new ERP.Infrastructure.Tests.Seeding.AlwaysTodayCompanyClock(),
                NullLogger<AccountingBootstrapStep>.Instance
            );
            await step.ExecuteAsync(new CompanyBootstrapContext(_tenantId, _companyId, _actorId));
        }

        await using var verifyDb = NewDbContext(dbName);
        var rules = await verifyDb
            .PostingRules.Include(r => r.Lines)
            .Where(r =>
                r.CompanyId == _companyId
                && r.SourceModule == "Sales"
                && r.FactType == "InvoiceIssued"
            )
            .ToListAsync();

        rules.Should().ContainSingle();
        var finalLineIds = rules[0].Lines.Select(l => l.Id).OrderBy(id => id).ToList();
        finalLineIds
            .Should()
            .BeEquivalentTo(
                originalLineIds,
                because: "no debe agregar, quitar ni recrear líneas ya correctas"
            );
    }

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

    private sealed class NoOpPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task Publish<TNotification>(
            TNotification notification,
            CancellationToken cancellationToken = default
        )
            where TNotification : INotification => Task.CompletedTask;
    }
}
