using ERP.Application;
using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Domain.Audit;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Audit;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Pricing;
using ERP.Infrastructure.Tests.Audit;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F1 — persistencia real de <see cref="PresentationPrice"/>: esquema de la
/// migración única, unicidad, integridad referencial, aislamiento, concurrencia y auditoría.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PresentationPricePostgreSqlTests(PresentationPricePostgreSqlTests.Fixture f)
    : IClassFixture<PresentationPricePostgreSqlTests.Fixture>
{
    // ── Esquema y migración ───────────────────────────────────────────────

    [Fact]
    public async Task El_esquema_coincide_con_el_modelo_y_declara_las_restricciones()
    {
        await using var s = f.Scope(f.A);
        s.Db.Database.HasPendingModelChanges().Should().BeFalse();
        (await s.Db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        s.Db.Database.GetMigrations().Should().Equal("20261101012214_InitialProductionBaseline");

        (await s.Strings("SELECT conname || '|' || confdeltype::text || '|' || pg_get_constraintdef(oid) AS \"Value\" "
            + "FROM pg_constraint WHERE conrelid = 'presentation_prices'::regclass AND contype IN ('f','c') ORDER BY conname"))
            .Should().Equal(
                "ck_presentation_prices_price_non_negative| |CHECK ((price >= (0)::numeric))",
                "fk_presentation_prices_item|r|FOREIGN KEY (item_id, tenant_id, company_id) REFERENCES items(id, tenant_id, company_id) ON DELETE RESTRICT",
                "fk_presentation_prices_packaging_level|r|FOREIGN KEY (packaging_level_id, item_id, tenant_id, company_id) REFERENCES item_packaging_levels(id, item_id, tenant_id, company_id) ON DELETE RESTRICT",
                "fk_presentation_prices_price_list|r|FOREIGN KEY (price_list_id, tenant_id, company_id) REFERENCES price_lists(id, tenant_id, company_id) ON DELETE RESTRICT",
                "fk_presentation_prices_price_list_item|r|FOREIGN KEY (price_list_id, item_id, tenant_id, company_id) REFERENCES price_list_items(price_list_id, item_id, tenant_id, company_id) ON DELETE RESTRICT");
        (await s.Strings("SELECT indexdef AS \"Value\" FROM pg_indexes WHERE indexname LIKE 'uq_presentation_prices%' ORDER BY indexname"))
            .Should().Equal(
                "CREATE UNIQUE INDEX uq_presentation_prices_general ON public.presentation_prices USING btree (tenant_id, company_id, item_id, packaging_level_id) WHERE (price_list_id IS NULL)",
                "CREATE UNIQUE INDEX uq_presentation_prices_price_list ON public.presentation_prices USING btree (tenant_id, company_id, item_id, packaging_level_id, price_list_id) WHERE (price_list_id IS NOT NULL)");
        (await s.Strings("SELECT numeric_precision || ',' || numeric_scale AS \"Value\" FROM information_schema.columns "
            + "WHERE table_name = 'presentation_prices' AND column_name = 'price'")).Should().Equal("18,6");
    }

    [Fact]
    public async Task La_clave_alternativa_no_impide_agregar_presentaciones_a_un_item_ya_persistido()
    {
        await using var db = f.Context();
        var item = Item.Create(f.A.TenantId, "PP-TRACKED", "PP-TRACKED", "PP-TRACKED", f.A.TypeId, "UNIT",
            ItemTaxConfig.Create("10", "10"), ItemSaleConfig.Create(), ItemStockConfig.Create(), f.Actor,
            companyId: f.A.CompanyId);
        db.Items.Add(item);
        await db.SaveChangesAsync();

        item.ReplacePackagingLevels([("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true)], f.Actor);
        await db.SaveChangesAsync();

        await using var s = f.Scope(f.A);
        (await s.Db.ItemPackagingLevels.Where(x => x.ItemId == item.Id)
            .Select(x => EF.Property<Guid>(x, "CompanyId")).ToListAsync()).Should().Equal(f.A.CompanyId);
    }

    // ── Ciclo de vida, auditoría y atomicidad ─────────────────────────────

    [Fact]
    public async Task Crear_modificar_desactivar_y_reactivar_persisten_y_auditan_cada_cambio()
    {
        var p = await f.NewPresentationAsync(f.A);
        var id = await f.CreateAsync(f.A, p, f.A.ListId, 24.123456m);
        await f.MutateAsync(f.A, id, x => x.ChangePrice(30m, 6, f.Actor));
        await f.MutateAsync(f.A, id, x => x.Disable(f.Actor));
        await f.MutateAsync(f.A, id, x => x.Enable(f.Actor));

        await using var s = f.Scope(f.A);
        var row = (await s.Repo.GetByIdAsync(f.A.TenantId, id))!;
        row.Price.Should().Be(30m);
        row.IsActive.Should().BeTrue();
        row.UpdatedBy.Should().Be(f.Actor);

        var audit = await s.Db.PresentationPriceAudits.Where(a => a.EntityId == id)
            .OrderBy(a => a.OccurredAtUtc).ToListAsync();
        audit.Select(a => (a.Action, a.OldPrice, a.NewPrice)).Should().Equal(
            ("Created", null, 24.123456m), ("Updated", 24.123456m, 30m),
            ("Disabled", 30m, 30m), ("Enabled", 30m, 30m));
        audit.Should().OnlyContain(a => a.TenantId == f.A.TenantId && a.CompanyId == f.A.CompanyId
            && a.ItemId == p.ItemId && a.PackagingLevelId == p.LevelId && a.PriceListId == f.A.ListId
            && a.UserId == f.Actor);

        await using var other = f.Scope(f.B);
        (await other.Db.PresentationPriceAudits.AnyAsync(a => a.EntityId == id)).Should().BeFalse();
    }

    [Fact]
    public async Task Si_la_auditoria_falla_no_se_persiste_el_precio_ni_su_evento()
    {
        var p = await f.NewPresentationAsync(f.A);
        Guid id;
        await using (var s = f.Scope(f.A, failAudit: true))
        {
            var price = f.Price(f.A, p, null, 5m);
            id = price.Id;
            await s.Repo.AddAsync(price);
            await ((Func<Task>)(() => s.Repo.SaveChangesAsync())).Should().ThrowAsync<InvalidOperationException>();
        }
        await using var check = f.Scope(f.A);
        (await check.Repo.GetByIdAsync(f.A.TenantId, id)).Should().BeNull();
        (await check.Db.OutboxMessages.CountAsync(m => m.Payload.Contains(id.ToString()))).Should().Be(0);
    }

    [Fact]
    public async Task La_base_rechaza_un_precio_negativo_escrito_por_fuera_del_dominio()
    {
        var p = await f.NewPresentationAsync(f.A);
        var id = await f.CreateAsync(f.A, p, null, 1m);
        await using var s = f.Scope(f.A);
        var act = () => s.Db.Database.ExecuteSqlAsync($"UPDATE presentation_prices SET price = -1 WHERE id = {id}");
        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName
            .Should().Be("ck_presentation_prices_price_non_negative");
    }

    // ── Unicidad ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, "uq_presentation_prices_general")]
    [InlineData(false, true, "uq_presentation_prices_general")]
    [InlineData(true, false, "uq_presentation_prices_price_list")]
    [InlineData(true, true, "uq_presentation_prices_price_list")]
    public async Task La_identidad_comercial_es_unica_tambien_si_la_existente_esta_inactiva(
        bool withList, bool inactive, string constraint)
    {
        var p = await f.NewPresentationAsync(f.A);
        Guid? list = withList ? f.A.ListId : null;
        var id = await f.CreateAsync(f.A, p, list, 10m);
        // El otro ámbito (general o por lista) de la misma presentación convive.
        var sibling = await f.CreateAsync(f.A, p, withList ? null : f.A.ListId, 11m);
        if (inactive)
            await f.MutateAsync(f.A, id, x => x.Disable(f.Actor));

        await f.ShouldViolate(() => f.CreateAsync(f.A, p, list, 12m), PostgresErrorCodes.UniqueViolation, constraint);

        await using var s = f.Scope(f.A);
        var found = await s.Repo.FindByKeyAsync(f.A.TenantId, p.ItemId, p.LevelId, list);
        found!.Id.Should().Be(id);
        found.IsActive.Should().Be(!inactive);
        (await s.Repo.GetByItemAsync(f.A.TenantId, p.ItemId)).Select(x => x.Id).Should().BeEquivalentTo([id, sibling]);
    }

    // ── Integridad referencial ────────────────────────────────────────────

    [Theory]
    [InlineData("item_de_otra_empresa", "fk_presentation_prices_item")]
    [InlineData("item_de_otro_tenant", "fk_presentation_prices_item")]
    [InlineData("presentacion_de_otro_item", "fk_presentation_prices_packaging_level")]
    [InlineData("presentacion_de_otra_empresa", "fk_presentation_prices_packaging_level")]
    [InlineData("lista_de_otra_empresa", "fk_presentation_prices_price_list")]
    [InlineData("lista_sin_asignacion", "fk_presentation_prices_price_list_item")]
    public async Task Las_referencias_cruzadas_se_rechazan_en_la_base(string scenario, string constraint)
    {
        var own = await f.NewPresentationAsync(f.A);
        var ownOther = await f.NewPresentationAsync(f.A);
        var company = await f.NewPresentationAsync(f.B);
        var tenant = await f.NewPresentationAsync(f.C);
        var (item, level, list) = scenario switch
        {
            "item_de_otra_empresa" => (company.ItemId, company.LevelId, (Guid?)null),
            "item_de_otro_tenant" => (tenant.ItemId, tenant.LevelId, null),
            "presentacion_de_otro_item" => (own.ItemId, ownOther.LevelId, null),
            "presentacion_de_otra_empresa" => (own.ItemId, company.LevelId, null),
            "lista_de_otra_empresa" => (own.ItemId, own.LevelId, f.B.ListId),
            _ => (own.ItemId, own.LevelId, f.A.UnassignedListId),
        };

        await f.ShouldViolate(() => f.CreateAsync(f.A, new(item, level), list, 1m),
            PostgresErrorCodes.ForeignKeyViolation, constraint);
    }

    [Fact]
    public async Task Un_precio_impide_borrar_su_presentacion_y_su_asignacion_a_la_lista()
    {
        var p = await f.NewPresentationAsync(f.A);
        await f.CreateAsync(f.A, p, f.A.ListId, 1m);
        await using var s = f.Scope(f.A);
        var level = () => s.Db.Database.ExecuteSqlAsync($"DELETE FROM item_packaging_levels WHERE id = {p.LevelId}");
        var assignment = () => s.Db.Database.ExecuteSqlAsync(
            $"DELETE FROM price_list_items WHERE price_list_id = {f.A.ListId} AND item_id = {p.ItemId}");
        (await level.Should().ThrowAsync<PostgresException>()).Which.ConstraintName
            .Should().Be("fk_presentation_prices_packaging_level");
        (await assignment.Should().ThrowAsync<PostgresException>()).Which.ConstraintName
            .Should().Be("fk_presentation_prices_price_list_item");
    }

    // ── Aislamiento ───────────────────────────────────────────────────────

    [Fact]
    public async Task Otra_empresa_otro_tenant_o_la_falta_de_contexto_no_ven_ni_crean_registros()
    {
        var p = await f.NewPresentationAsync(f.A);
        var id = await f.CreateAsync(f.A, p, null, 7m);
        await using (var own = f.Scope(f.A))
            (await Visible(own, f.A.TenantId)).Should().Equal(1, 1, 1, 1);

        Owner[] foreign =
        [
            f.B, // otra empresa del mismo tenant
            f.C, // otro tenant
            f.A with { CompanyId = Guid.Empty }, // sin empresa
            f.A with { TenantId = Guid.Empty }, // sin tenant
            f.A with { TenantId = Guid.Empty, CompanyId = Guid.Empty },
        ];
        foreach (var context in foreign)
        {
            await using var s = f.Scope(context);
            // Pedir expresamente el tenant dueño no amplía el alcance.
            (await Visible(s, f.A.TenantId)).Should().Equal(0, 0, 0, 0);
            (await Visible(s, context.TenantId)).Should().Equal(0, 0, 0, 0);
            (await s.Db.PresentationPrices.CountAsync(x => x.Id == id)).Should().Be(0);
            var add = () => s.Repo.AddAsync(f.Price(f.A, p, f.A.ListId, 1m));
            await add.Should().ThrowAsync<DomainRuleViolationException>();
        }

        async Task<int[]> Visible(TestScope s, Guid tenant) =>
        [
            await s.Repo.GetByIdAsync(tenant, id) is null ? 0 : 1,
            await s.Repo.FindByKeyAsync(tenant, p.ItemId, p.LevelId, null) is null ? 0 : 1,
            (await s.Repo.GetByItemAsync(tenant, p.ItemId)).Count,
            (await s.Repo.GetActiveByPresentationsAsync(tenant, [(p.ItemId, p.LevelId)], [])).Count,
        ];
    }

    [Fact]
    public async Task La_lectura_batch_devuelve_solo_activos_del_general_y_de_las_listas_pedidas()
    {
        var p1 = await f.NewPresentationAsync(f.A);
        var p2 = await f.NewPresentationAsync(f.A);
        var general1 = await f.CreateAsync(f.A, p1, null, 1m);
        var list1 = await f.CreateAsync(f.A, p1, f.A.ListId, 2m);
        var general2 = await f.CreateAsync(f.A, p2, null, 3m);
        var inactive2 = await f.CreateAsync(f.A, p2, f.A.ListId, 4m);
        await f.MutateAsync(f.A, inactive2, x => x.Disable(f.Actor));

        await using var s = f.Scope(f.A);
        (Guid, Guid)[] both = [(p1.ItemId, p1.LevelId), (p2.ItemId, p2.LevelId)];
        (await Ids(both, f.A.ListId)).Should().BeEquivalentTo([general1, list1, general2]);
        (await Ids(both, f.A.UnassignedListId, f.A.ListId)).Should().BeEquivalentTo([general1, list1, general2]);
        (await Ids(both)).Should().BeEquivalentTo([general1, general2]);
        (await Ids(both, f.A.UnassignedListId)).Should().BeEquivalentTo([general1, general2]);
        (await Ids([(p1.ItemId, p2.LevelId), (p2.ItemId, p1.LevelId)], f.A.ListId)).Should().BeEmpty();
        (await Ids([], f.A.ListId)).Should().BeEmpty();

        async Task<IEnumerable<Guid>> Ids((Guid, Guid)[] keys, params Guid[] lists) =>
            (await s.Repo.GetActiveByPresentationsAsync(f.A.TenantId, keys, lists)).Select(x => x.Id);
    }

    // ── Concurrencia ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dos_altas_simultaneas_de_la_misma_identidad_dejan_un_solo_registro(bool withList)
    {
        var p = await f.NewPresentationAsync(f.A);
        Guid? list = withList ? f.A.ListId : null;
        await using var s1 = f.Scope(f.A);
        await using var s2 = f.Scope(f.A);
        foreach (var s in new[] { s1, s2 })
        {
            // Ambas pasan la comprobación previa: solo el índice puede decidir.
            (await s.Repo.FindByKeyAsync(f.A.TenantId, p.ItemId, p.LevelId, list)).Should().BeNull();
            await s.Repo.AddAsync(f.Price(f.A, p, list, 1m));
        }

        var results = await Task.WhenAll(Try(s1), Try(s2));

        results.Count(e => e is null).Should().Be(1);
        results.Single(e => e is not null).Should().BeOfType<DbUpdateException>()
            .Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        await using var check = f.Scope(f.A);
        var row = (await check.Repo.GetByItemAsync(f.A.TenantId, p.ItemId)).Should().ContainSingle().Subject;
        (await check.Db.PresentationPriceAudits.Where(a => a.ItemId == p.ItemId).ToListAsync())
            .Should().ContainSingle().Which.EntityId.Should().Be(row.Id);

        static async Task<Exception?> Try(TestScope s)
        {
            try { await s.Repo.SaveChangesAsync(); return null; }
            catch (Exception e) { return e; }
        }
    }

    [Fact]
    public async Task Una_actualizacion_con_version_desactualizada_se_rechaza_sin_efectos()
    {
        var p = await f.NewPresentationAsync(f.A);
        var id = await f.CreateAsync(f.A, p, null, 10m);
        uint stale;
        await using (var reader = f.Scope(f.A))
            stale = reader.Repo.GetRowVersion((await reader.Repo.GetByIdAsync(f.A.TenantId, id))!);
        await f.MutateAsync(f.A, id, x => x.ChangePrice(11m, 2, f.Actor));

        // El cliente reenvía la versión que leyó, aunque la fila se recargue antes de guardar.
        await using (var late = f.Scope(f.A))
        {
            var price = (await late.Repo.GetByIdAsync(f.A.TenantId, id))!;
            late.Repo.GetRowVersion(price).Should().NotBe(stale);
            late.Repo.SetExpectedRowVersion(price, stale);
            price.ChangePrice(12m, 2, f.Actor);
            await ((Func<Task>)(() => late.Repo.SaveChangesAsync())).Should().ThrowAsync<DbUpdateConcurrencyException>();
        }

        await using var check = f.Scope(f.A);
        var current = (await check.Repo.GetByIdAsync(f.A.TenantId, id))!;
        current.Price.Should().Be(11m);
        (await check.Db.PresentationPriceAudits.CountAsync(a => a.EntityId == id)).Should().Be(2);

        // Con la versión vigente la misma modificación se acepta.
        check.Repo.SetExpectedRowVersion(current, check.Repo.GetRowVersion(current));
        current.ChangePrice(12m, 2, f.Actor);
        await check.Repo.SaveChangesAsync();
    }

    // ── Infraestructura de prueba ─────────────────────────────────────────

    public sealed record Owner(Guid TenantId, Guid CompanyId, Guid TypeId, Guid ListId, Guid UnassignedListId);

    public sealed record Presentation(Guid ItemId, Guid LevelId);

    public sealed class RequestContext
    {
        public Guid TenantId { get; set; }
        public Guid CompanyId { get; set; }
        public bool FailAudit { get; set; }
    }

    public sealed class TestScope(AsyncServiceScope scope) : IAsyncDisposable
    {
        public ErpDbContext Db { get; } = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        public IPresentationPriceRepository Repo { get; } =
            scope.ServiceProvider.GetRequiredService<IPresentationPriceRepository>();

        public Task<List<string>> Strings(string sql) => Db.Database.SqlQueryRaw<string>(sql).ToListAsync();

        public ValueTask DisposeAsync() => scope.DisposeAsync();
    }

    public sealed class Fixture : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine").Build();
        private ServiceProvider _provider = null!;
        private int _sequence;

        public Guid Actor { get; } = Guid.NewGuid();
        public Owner A { get; private set; } = null!;
        public Owner B { get; private set; } = null!;
        public Owner C { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();
            var services = new ServiceCollection();
            services.AddApplication();
            services.AddScoped<RequestContext>();
            services.AddScoped(typeof(IAuditWriter<>), typeof(EfAuditWriter<>));
            services.AddScoped<AuditService>();
            services.AddScoped<IAuditService>(sp => sp.GetRequiredService<RequestContext>().FailAudit
                ? new FailingAuditService()
                : sp.GetRequiredService<AuditService>());
            services.AddScoped<IAuditContext>(sp =>
            {
                var c = sp.GetRequiredService<RequestContext>();
                return new FixedAuditContext(() => c.TenantId, () => c.CompanyId, Actor);
            });
            services.AddScoped<ICurrentTenant>(sp =>
                new FixedCurrentTenant(() => sp.GetRequiredService<RequestContext>().TenantId));
            services.AddScoped<ICurrentCompany>(sp => new OperatingCompany(sp.GetRequiredService<RequestContext>()));
            services.AddDbContext<ErpDbContext>(o => o.UseNpgsql(_postgres.GetConnectionString()));
            services.AddScoped<IPresentationPriceRepository, PresentationPriceRepository>();
            _provider = services.BuildServiceProvider();

            await using var db = Context();
            await db.Database.MigrateAsync();
            (A, B) = await SeedAsync(db);
            (C, _) = await SeedAsync(db, firstRuc: 3);
        }

        public async Task DisposeAsync()
        {
            await _provider.DisposeAsync();
            await _postgres.DisposeAsync();
        }

        /// <summary>Contexto de siembra sin tenant ni publicación de eventos.</summary>
        public ErpDbContext Context() => new(
            new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options,
            new FixedCurrentTenant(() => Guid.Empty), new NoOpPublisher(), new OperatingCompany(new RequestContext()));

        /// <summary>Un tenant con dos empresas, cada una con un ítem de dos presentaciones y dos listas.</summary>
        public static async Task<(Owner First, Owner Second)> SeedAsync(ErpDbContext db, int firstRuc = 1)
        {
            var actor = Guid.NewGuid();
            var tenant = Tenant.Create("Presentation prices", $"pp-{Guid.NewGuid():N}"[..16], actor);
            db.Tenants.Add(tenant);
            var owners = new List<Owner>();
            foreach (var ruc in new[] { $"179001234500{firstRuc}", $"179001234500{firstRuc + 1}" })
            {
                var company = Company.CreateManaged(tenant.Id, ruc, $"Company {ruc}", createdBy: actor);
                var type = ItemTypeDefinition.Create(tenant.Id, company.Id, "PP", "PP", 0, actor);
                var list = PriceList.Create(tenant.Id, company.Id, "L1", "Lista 1", "USD", false, actor);
                var unassigned = PriceList.Create(tenant.Id, company.Id, "L2", "Lista 2", "USD", false, actor);
                db.Companies.Add(company);
                db.ItemTypes.Add(type);
                db.PriceLists.AddRange(list, unassigned);
                var owner = new Owner(tenant.Id, company.Id, type.Id, list.Id, unassigned.Id);
                AddPresentation(db, owner, $"SEED-{ruc}", actor);
                owners.Add(owner);
            }
            await db.SaveChangesAsync();
            return (owners[0], owners[1]);
        }

        public async Task<Presentation> NewPresentationAsync(Owner owner)
        {
            await using var db = Context();
            var presentation = AddPresentation(db, owner, $"PP-{Interlocked.Increment(ref _sequence)}", Actor);
            await db.SaveChangesAsync();
            return presentation;
        }

        private static Presentation AddPresentation(ErpDbContext db, Owner owner, string sku, Guid actor)
        {
            var item = Item.Create(owner.TenantId, sku, sku, sku, owner.TypeId, "UNIT",
                ItemTaxConfig.Create("10", "10"), ItemSaleConfig.Create(), ItemStockConfig.Create(), actor,
                companyId: owner.CompanyId);
            item.ReplacePackagingLevels(
                [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("CAJA", 2, 12m, "CJ", null, null, false, false, false)],
                actor);
            db.Items.Add(item);
            db.PriceListItems.Add(PriceListItem.Create(owner.TenantId, owner.CompanyId, owner.ListId, item.Id, actor));
            return new Presentation(item.Id, item.PackagingLevels.Single(x => x.Level == 2).Id);
        }

        public TestScope Scope(Owner owner, bool failAudit = false)
        {
            var scope = _provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<RequestContext>();
            (context.TenantId, context.CompanyId, context.FailAudit) = (owner.TenantId, owner.CompanyId, failAudit);
            return new TestScope(scope);
        }

        public PresentationPrice Price(Owner owner, Presentation p, Guid? list, decimal price) =>
            PresentationPrice.Create(owner.TenantId, owner.CompanyId, p.ItemId, p.LevelId, list, price, 6, Actor);

        public async Task<Guid> CreateAsync(Owner owner, Presentation p, Guid? list, decimal price)
        {
            await using var s = Scope(owner);
            var entity = Price(owner, p, list, price);
            await s.Repo.AddAsync(entity);
            await s.Repo.SaveChangesAsync();
            return entity.Id;
        }

        public async Task MutateAsync(Owner owner, Guid id, Action<PresentationPrice> change)
        {
            await using var s = Scope(owner);
            change((await s.Repo.GetByIdAsync(owner.TenantId, id))!);
            await s.Repo.SaveChangesAsync();
        }

        public async Task ShouldViolate(Func<Task> act, string sqlState, string constraint)
        {
            var pg = (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException
                .Should().BeOfType<PostgresException>().Subject;
            pg.SqlState.Should().Be(sqlState);
            pg.ConstraintName.Should().Be(constraint);
        }

        private sealed class OperatingCompany(RequestContext context) : ICurrentCompany
        {
            public Guid CompanyId => context.CompanyId;
            public bool IsAuthenticated => true;
            public bool HasCompanyContext => context.CompanyId != Guid.Empty;
        }

        private sealed class NoOpPublisher : MediatR.IPublisher
        {
            public Task Publish(object notification, CancellationToken ct = default) => Task.CompletedTask;
            public Task Publish<T>(T notification, CancellationToken ct = default) where T : MediatR.INotification =>
                Task.CompletedTask;
        }

        private sealed class FailingAuditService : IAuditService
        {
            public Task RecordAsync<TAudit>(TAudit audit, CancellationToken ct = default) where TAudit : AuditRecordBase =>
                throw new InvalidOperationException("Fallo de auditoría simulado.");
        }
    }
}
