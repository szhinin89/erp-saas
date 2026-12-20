using ERP.Application.Common;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Accounting.ValueObjects;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Accounting;

/// <summary>
/// Suite de integración (PostgreSQL 16 real vía Testcontainers) para la persistencia EF Core de
/// <see cref="JournalEntryLine"/> (Fase 3.5.4 — modelo de dominio aprobado en Fase 3.5.3). Solo
/// verifica el mapeo/las relaciones — no ejercita JournalFactory/JournalValidator/PostingPipeline/
/// PostingEngine, que siguen sin consumir estas líneas. Requiere Docker.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class JournalEntryLinePersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_journal_entry_line_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private Guid _tenantId;
    private Guid _companyId;
    private Guid _accountingPeriodId;
    private Guid _createdBy;
    private Guid _debitAccountId;
    private Guid _creditAccountId;

    [Fact]
    public async Task H1_journal_rejects_balanced_fractional_components_and_preserves_valid_entry()
    {
        var invalid = BuildBalancedEntry();
        var act = () => { invalid.AddLine(_debitAccountId, null, 10.005m, 0m); invalid.AddLine(_creditAccountId, null, 0m, 10.005m); };
        act.Should().Throw<ERP.Domain.Exceptions.DomainRuleViolationException>();
        await using (var db = CreateContext())
        {
            await db.SaveChangesAsync();
        }
        await using (var verify = CreateContext())
        {
            (await verify.JournalEntries.CountAsync()).Should().Be(0);
            (await verify.JournalEntryLines.CountAsync()).Should().Be(0);
        }
        var entry = BuildBalancedEntry();
        entry.AddLine(_debitAccountId, null, 10.0000m, 0m);
        entry.AddLine(_debitAccountId, null, 10.0100m, 0m);
        entry.AddLine(_creditAccountId, null, 0m, 20.0100m);
        entry.EnsureBalanced();
        await using (var db = CreateContext())
        {
            db.JournalEntries.Add(entry);
            await db.SaveChangesAsync();
        }
        await using var after = CreateContext();
        var stored = await after.JournalEntries.Include(e => e.Lines).SingleAsync();
        stored.Lines.Sum(l => l.Debit).Should().Be(entry.Lines.Sum(l => l.Debit)).And.Be(120.01m);
        stored.Lines.Sum(l => l.Credit).Should().Be(120.01m);
        stored.EnsureBalanced();
    }

    [Fact]
    public async Task AmountKind_is_nullable_persisted_and_queryable_on_fresh_baseline()
    {
        var entry = BuildBalancedEntry();
        entry.AddLine(_debitAccountId, "ICE", 1m, 0m, PostingAmountKind.TaxIce);
        entry.AddLine(_creditAccountId, "Manual", 0m, 1m);
        await using (var db = CreateContext())
        {
            db.JournalEntries.Add(entry);
            await db.SaveChangesAsync();
        }
        await using var verify = CreateContext();
        var classified = await verify.JournalEntryLines
            .Where(l => l.JournalEntryId == entry.Id && l.AmountKind == PostingAmountKind.TaxIce).SingleAsync();
        classified.Debit.Should().Be(1m);
        (await verify.JournalEntryLines.CountAsync(l => l.JournalEntryId == entry.Id && l.AmountKind == null))
            .Should().Be(3); // two original unclassified lines plus manual credit
    }

    [Fact]
    public async Task Owner_sql_matches_fresh_baseline_column_and_preserves_history_and_data()
    {
        await using var db = CreateContext();
        var entry = BuildBalancedEntry();
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        async Task<string> Scalar(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (await command.ExecuteScalarAsync())!.ToString()!;
        }
        const string column = "SELECT data_type || ':' || is_nullable || ':' || coalesce(column_default, '') FROM information_schema.columns WHERE table_schema='public' AND table_name='journal_entry_lines' AND column_name='amount_kind'";
        const string history = "SELECT md5(string_agg(\"MigrationId\" || ':' || \"ProductVersion\", ',' ORDER BY \"MigrationId\")) FROM \"__EFMigrationsHistory\"";
        // Canonical catalog signature ignores physical column order (ADD COLUMN appends).
        const string schema = """
            SELECT md5(string_agg(definition, E'\n' ORDER BY definition)) FROM (
              SELECT 'column:' || table_schema || '.' || table_name || '.' || column_name || ':' ||
                udt_name || ':' || is_nullable || ':' || coalesce(column_default, '') || ':' ||
                coalesce(numeric_precision::text, '') || ':' || coalesce(numeric_scale::text, '') || ':' ||
                coalesce(character_maximum_length::text, '') AS definition
              FROM information_schema.columns WHERE table_schema='public'
              UNION ALL SELECT 'constraint:' || conrelid::regclass::text || ':' || conname || ':' || pg_get_constraintdef(oid)
              FROM pg_constraint WHERE connamespace='public'::regnamespace
              UNION ALL SELECT 'index:' || indexdef FROM pg_indexes WHERE schemaname='public'
              UNION ALL SELECT 'routine:' || pg_get_functiondef(oid) FROM pg_proc WHERE pronamespace='public'::regnamespace AND prokind IN ('f', 'p')
              UNION ALL SELECT 'trigger:' || pg_get_triggerdef(oid) FROM pg_trigger WHERE NOT tgisinternal AND tgrelid IN (SELECT oid FROM pg_class WHERE relnamespace='public'::regnamespace)
              UNION ALL SELECT 'extension:' || extname || ':' || extversion FROM pg_extension
            ) definitions
            """;
        var baselineSchema = await Scalar(schema);
        var baselineColumn = await Scalar(column);
        var historyBefore = await Scalar(history);
        var rowsBefore = await Scalar("SELECT md5(string_agg(row_to_json(t)::text, ',' ORDER BY id)) FROM (SELECT id, tenant_id, journal_entry_id, account_id, description, debit, credit, sort_order FROM journal_entry_lines) t");
        // Disposable Testcontainer only: emulate the owner's pre-change baseline.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE journal_entry_lines DROP COLUMN amount_kind");
        // Self-contained equivalent of the temporary owner-only SQL; no local file dependency.
        const string sql = """
            -- Excepcion puntual autorizada: ejecutar SOLO por el propietario en su BD actual.
            -- No modifica datos, clasificaciones historicas ni __EFMigrationsHistory.
            BEGIN;
            SET LOCAL lock_timeout = '10s';
            SET LOCAL statement_timeout = '60s';
            LOCK TABLE public.journal_entry_lines IN ACCESS EXCLUSIVE MODE;
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM public."__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261101012214_InitialProductionBaseline') THEN
                    RAISE EXCEPTION 'Baseline oficial ausente; operacion cancelada';
                END IF;
            END $$;
            ALTER TABLE public.journal_entry_lines ADD COLUMN IF NOT EXISTS amount_kind integer NULL;
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'journal_entry_lines'
                      AND column_name = 'amount_kind' AND data_type = 'integer'
                      AND is_nullable = 'YES' AND column_default IS NULL
                      AND is_generated = 'NEVER' AND is_identity = 'NO'
                ) THEN
                    RAISE EXCEPTION 'amount_kind no cumple integer NULL sin default';
                END IF;
            END $$;
            SELECT current_database(), current_user;
            SELECT column_name, data_type, is_nullable, column_default
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'journal_entry_lines' AND column_name = 'amount_kind';
            SELECT count(*) AS total_lines, count(amount_kind) AS classified_lines FROM public.journal_entry_lines;
            SELECT "MigrationId", "ProductVersion" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId";
            COMMIT;
            """;
        await db.Database.ExecuteSqlRawAsync(sql);
        (await Scalar(column)).Should().Be(baselineColumn).And.Be("integer:YES:");
        (await Scalar(schema)).Should().Be(baselineSchema);
        (await Scalar(history)).Should().Be(historyBefore);
        (await Scalar("SELECT md5(string_agg(row_to_json(t)::text, ',' ORDER BY id)) FROM (SELECT id, tenant_id, journal_entry_id, account_id, description, debit, credit, sort_order FROM journal_entry_lines) t")).Should().Be(rowsBefore);
        (await Scalar("SELECT count(amount_kind) FROM journal_entry_lines")).Should().Be("0");
    }

    [Fact]
    public async Task AmountKind_ledger_projection_preserves_tenant_and_company_scope()
    {
        var entry = BuildBalancedEntry();
        entry.AddLine(_debitAccountId, "ICE", 1m, 0m, PostingAmountKind.TaxIce);
        entry.AddLine(_creditAccountId, null, 0m, 1m);
        entry.Post(_createdBy, 1);
        await using var db = CreateContext();
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        var repo = new ERP.Infrastructure.Accounting.Repositories.JournalEntryRepository(db);
        var from = new DateOnly(2026, 7, 1);
        var to = new DateOnly(2026, 7, 31);
        var own = await repo.GetPostedLinesByAccountAsync(_tenantId, _companyId, _debitAccountId, from, to);
        own.Single(l => l.AmountKind == PostingAmountKind.TaxIce).Debit.Should().Be(1m);
        (await repo.GetPostedLinesByAccountAsync(_tenantId, Guid.NewGuid(), _debitAccountId, from, to)).Should().BeEmpty();
        (await repo.GetPostedLinesByAccountAsync(Guid.NewGuid(), _companyId, _debitAccountId, from, to)).Should().BeEmpty();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateContext();
        await db.Database.MigrateAsync();

        _createdBy = Guid.NewGuid();
        var tenant = Tenant.Create("Test Tenant", $"test-{Guid.NewGuid():N}"[..16], _createdBy);
        var company = Company.CreateManaged(
            tenant.Id,
            "1790012345001",
            "Test S.A.",
            createdBy: _createdBy
        );
        var period = AccountingPeriod.Create(
            tenant.Id,
            company.Id,
            2026,
            7,
            new DateOnly(2026, 7, 1),
            new DateOnly(2026, 7, 31),
            _createdBy
        );
        var debitAccount = Account.Create(
            tenant.Id,
            company.Id,
            AccountCode.Create("1.1.01"),
            "Caja",
            null,
            AccountType.Asset,
            AccountNature.Debit,
            allowsPosting: true,
            createdBy: _createdBy
        );
        var creditAccount = Account.Create(
            tenant.Id,
            company.Id,
            AccountCode.Create("4.1.01"),
            "Ventas",
            null,
            AccountType.Income,
            AccountNature.Credit,
            allowsPosting: true,
            createdBy: _createdBy
        );

        db.Tenants.Add(tenant);
        db.Companies.Add(company);
        db.AccountingPeriods.Add(period);
        db.Accounts.AddRange(debitAccount, creditAccount);
        await db.SaveChangesAsync();

        _tenantId = tenant.Id;
        _companyId = company.Id;
        _accountingPeriodId = period.Id;
        _debitAccountId = debitAccount.Id;
        _creditAccountId = creditAccount.Id;
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    private ErpDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new ErpDbContext(
            options,
            new FixedCurrentTenant(_tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(_companyId)
        );
    }

    private JournalEntry BuildBalancedEntry()
    {
        var entry = JournalEntry.Create(
            _tenantId,
            _companyId,
            new DateOnly(2026, 7, 25),
            _accountingPeriodId,
            2026,
            "Sales",
            "InvoiceIssued",
            Guid.NewGuid(),
            "Asiento test",
            _createdBy
        );

        entry.AddLine(_debitAccountId, "Débito", 100m, 0m);
        entry.AddLine(_creditAccountId, "Crédito", 0m, 100m);
        return entry;
    }

    [Fact]
    public async Task Guardar_JournalEntry_con_lineas_persiste_las_lineas()
    {
        var entry = BuildBalancedEntry();

        await using var db = CreateContext();
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();

        await using var verifyDb = CreateContext();
        var count = await verifyDb.JournalEntryLines.CountAsync(x => x.JournalEntryId == entry.Id);
        count.Should().Be(2);
    }

    [Fact]
    public async Task Recuperar_JournalEntry_incluye_las_lineas_via_navegacion()
    {
        var entry = BuildBalancedEntry();

        await using var db = CreateContext();
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();

        await using var verifyDb = CreateContext();
        var loaded = await verifyDb
            .JournalEntries.Include(x => x.Lines)
            .FirstAsync(x => x.Id == entry.Id);

        loaded.Lines.Should().HaveCount(2);
        loaded.Lines.Should().Contain(l => l.AccountId == _debitAccountId && l.Debit == 100m);
        loaded.Lines.Should().Contain(l => l.AccountId == _creditAccountId && l.Credit == 100m);
        loaded.EnsureBalanced(); // no debe lanzar — Σ Debit == Σ Credit tras recargar desde BD
    }

    [Fact]
    public async Task Insertar_linea_con_AccountId_inexistente_viola_integridad_referencial()
    {
        var entry = JournalEntry.Create(
            _tenantId,
            _companyId,
            new DateOnly(2026, 7, 25),
            _accountingPeriodId,
            2026,
            "Sales",
            "InvoiceIssued",
            Guid.NewGuid(),
            "Asiento con cuenta inexistente",
            _createdBy
        );
        entry.AddLine(Guid.NewGuid(), "Cuenta inexistente", 100m, 0m);

        await using var db = CreateContext();
        db.JournalEntries.Add(entry);
        var act = async () => await db.SaveChangesAsync();

        await act.Should()
            .ThrowAsync<DbUpdateException>(
                because: "JournalEntryLine.AccountId tiene FK real a accounts (Restrict) — a diferencia de PostingRuleLine"
            );
    }

    [Fact]
    public async Task Eliminar_JournalEntry_elimina_sus_lineas_en_cascada()
    {
        var entry = BuildBalancedEntry();

        await using (var db = CreateContext())
        {
            db.JournalEntries.Add(entry);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext())
        {
            var loaded = await db.JournalEntries.FirstAsync(x => x.Id == entry.Id);
            db.JournalEntries.Remove(loaded);
            await db.SaveChangesAsync();
        }

        await using var verifyDb = CreateContext();
        var remaining = await verifyDb.JournalEntryLines.CountAsync(x =>
            x.JournalEntryId == entry.Id
        );
        remaining
            .Should()
            .Be(0, because: "ON DELETE CASCADE elimina las líneas junto con su asiento padre");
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
