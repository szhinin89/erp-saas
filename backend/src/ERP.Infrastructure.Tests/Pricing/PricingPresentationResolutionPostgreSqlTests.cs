using System.Data.Common;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;
using ERP.Domain.Modules.Pricing.Services;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Persistence.Repositories.Pricing;
using ERP.Infrastructure.Tests.Audit;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F2 — resolución por presentación sobre PostgreSQL real: compatibilidad,
/// precedencia, estados, aislamiento, equivalencia individual/lote y consultas constantes.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PricingPresentationResolutionPostgreSqlTests(PricingPresentationResolutionPostgreSqlTests.Fixture f)
    : IClassFixture<PricingPresentationResolutionPostgreSqlTests.Fixture>
{
    private const decimal Box = 12m;

    // ── Compatibilidad ────────────────────────────────────────────────────

    [Fact]
    public async Task Sin_precios_especificos_equivale_al_motor_vigente_por_el_factor()
    {
        await using var db = f.Context();
        var resolver = f.Resolver(db, "CUSTOMER", "DEFAULT");
        foreach (var name in new[] { "PLAIN", "RULED", "UNASSIGNED", "ZERO", "ONLY_DEFAULT" })
        {
            var item = f.Items[name];
            foreach (var (level, factor) in new[] { ((Guid?)null, 1m), (item.Base, 1m), (item.Box, Box) })
            {
                Check((await resolver.ResolveAsync(new PricingContext(item.Id))).Value!,
                    await resolver.ResolvePresentationAsync(new(item.Id, level)));
                foreach (var list in f.Lists.Values)
                    Check((await resolver.ResolveAsync(item.Id, list)).Value!,
                        await resolver.ResolvePresentationForPriceListAsync(new(item.Id, level), list));

                void Check(PricingResult current, Result<PresentationPricingResult> result)
                {
                    var r = result.Value!;
                    r.NetPresentationPrice.Should().Be(SalesLineCommercialRules.PresentationUnitPrice(current.UnitPrice, factor, 2), name);
                    (r.ItemId, r.PackagingLevelId, r.ConversionFactor, r.BaseUnitPrice).Should().Be((item.Id, level, factor, current.BasePrice));
                    (r.PriceListId, r.PriceListCode, r.PriceListName, r.CurrencyCode, r.SelectionSource, r.RuleApplied, r.RuleDescription)
                        .Should().Be((current.PriceListId, current.PriceListCode, current.PriceListName, current.CurrencyCode,
                            current.SelectionSource, current.RuleApplied, current.RuleDescription));
                    r.GeneralPresentationPrice.Should().BeNull();
                    r.Origin.Should().BeOneOf(PresentationPriceOrigin.ItemRule, PresentationPriceOrigin.ListGeneralRule,
                        PresentationPriceOrigin.ProportionalBasePrice);
                }
            }
        }
    }

    // ── Precedencia y estados ─────────────────────────────────────────────

    [Fact]
    public async Task La_lista_seleccionada_usa_su_precio_y_ninguna_configuracion_de_otra_lista()
    {
        await using var db = f.Context();
        var item = f.Items["PRICED"]; // general 20; lista CUSTOMER 18 (inactivo en la caja grande); DEFAULT 15
        var resolver = f.Resolver(db, "CUSTOMER", "DEFAULT");

        var customer = (await resolver.ResolvePresentationAsync(new(item.Id, item.Box, Guid.NewGuid()))).Value!;
        (customer.NetPresentationPrice, customer.PriceListId, customer.Origin, customer.RuleApplied, customer.SelectionSource)
            .Should().Be((18m, f.Lists["CUSTOMER"], PresentationPriceOrigin.ListPresentationPrice, (string?)null, PriceListSelectionSource.Customer));

        // Sin precio activo en la lista del cliente se aplica SU regla (−10 %) al general 100; nunca el 70 de DEFAULT.
        var big = (await resolver.ResolvePresentationAsync(new(item.Id, item.Big))).Value!;
        (big.NetPresentationPrice, big.PriceListId, big.Origin, big.GeneralPresentationPrice)
            .Should().Be((90m, f.Lists["CUSTOMER"], PresentationPriceOrigin.ListGeneralRule, 100m));

        // Ítem asignado solo a la predeterminada: esa es la lista seleccionada.
        var other = f.Items["ONLY_DEFAULT_PRICED"];
        var byDefault = (await resolver.ResolvePresentationAsync(new(other.Id, other.Box))).Value!;
        (byDefault.NetPresentationPrice, byDefault.PriceListId, byDefault.SelectionSource)
            .Should().Be((15m, f.Lists["DEFAULT"], PriceListSelectionSource.CompanyDefault));
    }

    [Theory]
    [InlineData("EXPIRED")]
    [InlineData("FUTURE")]
    [InlineData("INACTIVE")]
    [InlineData("DISABLED_ASSIGNMENT")]
    [InlineData("MISSING")]
    [InlineData("FOREIGN")]
    public async Task Una_lista_o_asignacion_inaplicable_ignora_su_precio_y_usa_el_general(string list)
    {
        await using var db = f.Context();
        var item = f.Items["PRICED"];
        var result = (await f.Resolver(db).ResolvePresentationForPriceListAsync(new(item.Id, item.Box), f.Lists[list])).Value!;
        (result.NetPresentationPrice, result.PriceListId, result.PriceListCode, result.Origin)
            .Should().Be((20m, (Guid?)null, "PVP", PresentationPriceOrigin.GeneralPresentationPrice));
    }

    [Fact]
    public async Task Un_precio_general_inactivo_no_interviene()
    {
        await using var db = f.Context();
        var item = f.Items["INACTIVE_GENERAL"];
        var result = (await f.Resolver(db).ResolvePresentationForPriceListAsync(new(item.Id, item.Box), f.Lists["MISSING"])).Value!;
        (result.NetPresentationPrice, result.Origin).Should().Be((24m, PresentationPriceOrigin.ProportionalBasePrice));
    }

    [Fact]
    public async Task La_presentacion_base_explicita_y_null_tienen_el_mismo_precio_sin_perder_su_identidad()
    {
        await using var db = f.Context();
        var item = f.Items["PRICED"];
        foreach (var resolver in new[] { f.Resolver(db, "CUSTOMER"), f.Resolver(db) })
        {
            var implicitBase = (await resolver.ResolvePresentationAsync(new(item.Id))).Value!;
            var explicitBase = (await resolver.ResolvePresentationAsync(new(item.Id, item.Base))).Value!;
            explicitBase.PackagingLevelId.Should().Be(item.Base);
            implicitBase.PackagingLevelId.Should().BeNull();
            implicitBase.Should().Be(explicitBase with { PackagingLevelId = null });
        }
        (await f.Resolver(db).ResolvePresentationAsync(new(item.Id))).Value!.NetPresentationPrice.Should().Be(1.9m);
    }

    [Fact]
    public async Task Las_presentaciones_invalidas_y_el_precio_base_ausente_se_rechazan()
    {
        await using var db = f.Context();
        var resolver = f.Resolver(db, "CUSTOMER", "DEFAULT");
        var item = f.Items["PRICED"];
        foreach (var level in new[] { f.Items["PLAIN"].Box, item.Disabled, f.Foreign.Box, Guid.NewGuid(), Guid.Empty })
            (await resolver.ResolvePresentationAsync(new(item.Id, level))).Error
                .Should().Be("La presentación seleccionada no pertenece al ítem o está inactiva.");

        // El precio base sigue siendo obligatorio aunque la presentación tenga precio propio.
        var none = f.Items["NO_BASE_PRICE"];
        var missing = await resolver.ResolvePresentationAsync(new(none.Id, none.Box));
        missing.Error.Should().Be((await resolver.ResolveAsync(new PricingContext(none.Id))).Error).And.NotBeNull();
        missing.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
    }

    // ── Aislamiento ───────────────────────────────────────────────────────

    [Fact]
    public async Task Otra_empresa_otro_tenant_o_la_falta_de_contexto_no_resuelven_ni_exponen_precios()
    {
        var item = f.Items["PRICED"];
        var key = new PresentationPriceKey(item.Id, item.Box);
        foreach (var (tenant, company) in new[]
            { (f.Tenant, f.CompanyB), (Guid.NewGuid(), f.CompanyA), (f.Tenant, Guid.Empty), (Guid.Empty, f.CompanyA) })
        {
            await using var db = f.Context(tenant, company);
            var resolver = f.Resolver(db, tenant, company, "CUSTOMER", "DEFAULT");
            foreach (var result in new[]
            {
                await resolver.ResolvePresentationAsync(new(item.Id, item.Box)),
                await resolver.ResolvePresentationForPriceListAsync(key, f.Lists["CUSTOMER"]),
                (await resolver.ResolveManyPresentationsAsync(new([key])))[key],
                (await resolver.ResolveManyPresentationsForPriceListAsync([key], f.Lists["CUSTOMER"]))[key],
            })
            {
                result.IsSuccess.Should().BeFalse();
                result.Value.Should().BeNull();
                result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
            }
        }
        await using var own = f.Context();
        (await f.Resolver(own).ResolvePresentationAsync(new(f.Foreign.Id, f.Foreign.Box))).Code
            .Should().Be(ApiResponseCodes.Common.NotFound);
    }

    // ── Lote ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task El_lote_equivale_a_la_resolucion_individual_para_todas_las_claves_y_listas()
    {
        await using var db = f.Context();
        var keys = f.AllKeys();
        foreach (var candidates in new string[][] { [], ["DEFAULT"], ["CUSTOMER", "DEFAULT"] })
        {
            var resolver = f.Resolver(db, candidates);
            // Las claves repetidas producen una sola entrada.
            var batch = await resolver.ResolveManyPresentationsAsync(new([.. keys, .. keys]));
            batch.Keys.Should().BeEquivalentTo(keys);
            foreach (var key in keys)
                Same(batch[key], await resolver.ResolvePresentationAsync(new(key.ItemId, key.PackagingLevelId)), key);
        }
        foreach (var list in f.Lists.Values)
        {
            var resolver = f.Resolver(db);
            var batch = await resolver.ResolveManyPresentationsForPriceListAsync(keys, list);
            batch.Keys.Should().BeEquivalentTo(keys);
            foreach (var key in keys)
                Same(batch[key], await resolver.ResolvePresentationForPriceListAsync(key, list), key);
        }

        static void Same(Result<PresentationPricingResult> batch, Result<PresentationPricingResult> single, PresentationPriceKey key) =>
            (batch.IsSuccess, batch.Value, batch.Error, batch.Code)
                .Should().Be((single.IsSuccess, single.Value, single.Error, single.Code), key.ToString());
    }

    [Fact]
    public async Task Varias_presentaciones_del_mismo_producto_conservan_cada_una_su_precio()
    {
        await using var db = f.Context();
        var item = f.Items["PRICED"];
        PresentationPriceKey[] keys = [new(item.Id), new(item.Id, item.Base), new(item.Id, item.Box), new(item.Id, item.Big), new(item.Id, item.Disabled)];
        var batch = await f.Resolver(db, "CUSTOMER", "DEFAULT").ResolveManyPresentationsAsync(new(keys));
        // Base: general 1.90 − 10 % = 1.71; caja: precio de lista; caja grande: general 100 − 10 %.
        keys.Take(4).Select(k => batch[k].Value!.NetPresentationPrice).Should().Equal(1.71m, 1.71m, 18m, 90m);
        batch[keys[4]].IsSuccess.Should().BeFalse("una presentación inválida no invalida el lote");
        (await f.Resolver(db).ResolveManyPresentationsAsync(new([]))).Should().BeEmpty();
    }

    [Fact]
    public async Task El_numero_de_consultas_no_depende_de_las_presentaciones()
    {
        async Task<(int Contextual, int Explicit)> Count(params PresentationPriceKey[] keys)
        {
            var log = new CommandLog();
            await using var db = f.Context(log: log);
            await f.Resolver(db, "CUSTOMER", "DEFAULT").ResolveManyPresentationsAsync(new(keys));
            var contextual = log.Commands.Count;
            log.Commands.Count(sql => sql.Contains("presentation_prices")).Should().Be(1);
            await f.Resolver(db).ResolveManyPresentationsForPriceListAsync(keys, f.Lists["CUSTOMER"]);
            log.Commands.Should().OnlyContain(sql => sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
            return (contextual, log.Commands.Count - contextual);
        }
        var one = f.Items["PRICED"];
        (await Count(f.AllKeys())).Should().Be(await Count(new PresentationPriceKey(one.Id, one.Box)));
    }

    // ── Infraestructura de prueba ─────────────────────────────────────────

    public sealed record Product(Guid Id, Guid Base, Guid Box, Guid Big, Guid Disabled);

    public sealed class Fixture : IAsyncLifetime
    {
        private static readonly DateOnly Today = new(2026, 12, 29);
        private static readonly EffectivePrecisionPolicyDto Policy =
            new("StandardCommercial", 2, 4, 4, 2, 6, 6, 6, 0.01m, false, null, null, 2, 2, 2, 2, 2, 2);
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        private readonly Guid _actor = Guid.NewGuid();

        public Guid Tenant { get; private set; }
        public Guid CompanyA { get; private set; }
        public Guid CompanyB { get; private set; }
        public Product Foreign { get; private set; } = null!;
        public Dictionary<string, Product> Items { get; } = [];
        public Dictionary<string, Guid> Lists { get; } = [];

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();
            Guid type, foreignType;
            await using (var db = Context(Guid.Empty, Guid.Empty))
            {
                await db.Database.MigrateAsync();
                var t = ERP.Domain.Tenants.Entities.Tenant.Create("Presentation pricing", $"pr-{Guid.NewGuid():N}"[..16], _actor);
                var a = Company.CreateManaged(t.Id, "1790012345001", "Pricing A", createdBy: _actor);
                var b = Company.CreateManaged(t.Id, "1790012345002", "Pricing B", createdBy: _actor);
                var itemType = ItemTypeDefinition.Create(t.Id, a.Id, "PRP", "Pricing", 0, _actor);
                var itemTypeB = ItemTypeDefinition.Create(t.Id, b.Id, "PRP", "Pricing", 0, _actor);
                (Tenant, CompanyA, CompanyB, type, foreignType) = (t.Id, a.Id, b.Id, itemType.Id, itemTypeB.Id);
                db.Tenants.Add(t);
                db.Companies.AddRange(a, b);
                db.ItemTypes.AddRange(itemType, itemTypeB);
                await db.SaveChangesAsync();
            }

            await using (var db = Context())
            {
                PriceList List(string key, DateOnly? from = null, DateOnly? until = null, string currency = "USD")
                {
                    var list = PriceList.Create(Tenant, CompanyA, key, key, currency, false, _actor, from, until,
                        PricingRuleType.PercentDiscount, 10m);
                    db.PriceLists.Add(list);
                    Lists[key] = list.Id;
                    return list;
                }
                List("CUSTOMER", currency: "EUR");
                List("DEFAULT");
                List("EXPIRED", until: Today.AddDays(-1));
                List("FUTURE", from: Today.AddDays(1));
                List("INACTIVE").Disable(_actor);
                List("DISABLED_ASSIGNMENT");
                foreach (var name in new[] { "PLAIN", "RULED", "UNASSIGNED", "ONLY_DEFAULT", "PRICED", "ONLY_DEFAULT_PRICED", "INACTIVE_GENERAL" })
                    Items[name] = Add(db, name, name == "PLAIN" ? 1.115m : 2m, CompanyA, type);
                Items["ZERO"] = Add(db, "ZERO", 0m, CompanyA, type);
                Items["NO_BASE_PRICE"] = Add(db, "NO_BASE_PRICE", null, CompanyA, type);
                foreach (var (name, product) in Items.Where(x => x.Key != "UNASSIGNED"))
                    foreach (var (listName, list) in Lists.Where(x => x.Key == "DEFAULT" || !name.StartsWith("ONLY_DEFAULT", StringComparison.Ordinal)))
                    {
                        var assignment = PriceListItem.Create(Tenant, CompanyA, list, product.Id, _actor);
                        if (listName == "DISABLED_ASSIGNMENT")
                            assignment.Disable(_actor);
                        db.PriceListItems.Add(assignment);
                    }
                await db.SaveChangesAsync();

                db.PricingRules.Add(PricingRule.Create(Tenant, CompanyA, Lists["CUSTOMER"], Items["RULED"].Id,
                    PricingRuleType.FixedAdjustment, -0.115m, _actor));
                var priced = Items["PRICED"];
                Price(db, priced.Id, priced.Base, null, 1.9m);
                Price(db, priced.Id, priced.Box, null, 20m);
                Price(db, priced.Id, priced.Big, null, 100m);
                Price(db, priced.Id, priced.Box, "CUSTOMER", 18m);
                Price(db, priced.Id, priced.Big, "CUSTOMER", 80m).Disable(_actor);
                Price(db, priced.Id, priced.Big, "DEFAULT", 70m);
                Price(db, priced.Id, priced.Disabled, null, 5m);
                foreach (var list in new[] { "DEFAULT", "EXPIRED", "FUTURE", "INACTIVE", "DISABLED_ASSIGNMENT" })
                    Price(db, priced.Id, priced.Box, list, 15m);
                Price(db, Items["ONLY_DEFAULT_PRICED"].Id, Items["ONLY_DEFAULT_PRICED"].Box, "DEFAULT", 15m);
                Price(db, Items["INACTIVE_GENERAL"].Id, Items["INACTIVE_GENERAL"].Box, null, 7m).Disable(_actor);
                Price(db, Items["NO_BASE_PRICE"].Id, Items["NO_BASE_PRICE"].Box, "CUSTOMER", 9m);
                await db.SaveChangesAsync();
            }

            await using (var db = Context(Tenant, CompanyB))
            {
                Foreign = Add(db, "FOREIGN", 9m, CompanyB, foreignType);
                var list = PriceList.Create(Tenant, CompanyB, "B", "B", "USD", false, _actor);
                db.PriceLists.Add(list);
                await db.SaveChangesAsync();
                Lists["FOREIGN"] = list.Id;
            }
            Lists["MISSING"] = Guid.NewGuid();
        }

        public async Task DisposeAsync() => await _postgres.DisposeAsync();

        private Product Add(ErpDbContext db, string sku, decimal? price, Guid company, Guid type)
        {
            var item = Item.Create(Tenant, sku, sku, sku, type, "UNIT", ItemTaxConfig.Create("4", "4"),
                ItemSaleConfig.Create(), ItemStockConfig.Create(), _actor, baseSalePrice: price, companyId: company);
            item.ReplacePackagingLevels(
            [
                ("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true),
                ("CAJA", 2, Box, "CJ", null, null, false, false, false),
                ("CAJA GRANDE", 3, 60m, "CJ", null, null, false, false, false),
                ("RETIRADA", 4, 6m, "PK", null, null, false, false, false),
            ], _actor);
            db.Items.Add(item);
            Guid Level(int level) => item.PackagingLevels.Single(x => x.Level == level).Id;
            item.PackagingLevels.Single(x => x.Level == 4).Disable(_actor);
            return new(item.Id, Level(1), Level(2), Level(3), Level(4));
        }

        private PresentationPrice Price(ErpDbContext db, Guid item, Guid level, string? list, decimal price)
        {
            var entity = PresentationPrice.Create(Tenant, CompanyA, item, level, list is null ? null : Lists[list], price, 2, _actor);
            db.PresentationPrices.Add(entity);
            return entity;
        }

        /// <summary>Todas las presentaciones de todos los productos, más claves inválidas.</summary>
        public PresentationPriceKey[] AllKeys() =>
        [
            .. Items.Values.Append(Foreign).SelectMany(p => new PresentationPriceKey[]
                { new(p.Id), new(p.Id, p.Base), new(p.Id, p.Box), new(p.Id, p.Big), new(p.Id, p.Disabled) }),
            new(Items["PRICED"].Id, Items["PLAIN"].Box),
            new(Guid.NewGuid()),
        ];

        public ErpDbContext Context(DbCommandInterceptor? log = null) => Context(Tenant, CompanyA, log);

        public ErpDbContext Context(Guid tenant, Guid company, DbCommandInterceptor? log = null)
        {
            var options = new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString());
            if (log is not null)
                options.AddInterceptors(log);
            return new(options.Options, new FixedCurrentTenant(() => tenant), new NoOpPublisher(), new FixedCurrentCompany(() => company));
        }

        public PricingResolver Resolver(ErpDbContext db, params string[] candidates) => Resolver(db, Tenant, CompanyA, candidates);

        public PricingResolver Resolver(ErpDbContext db, Guid tenant, Guid company, params string[] candidates)
        {
            var currentCompany = new FixedCurrentCompany(() => company);
            var clock = new Mock<ICompanyClock>();
            clock.Setup(x => x.TodayAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Today);
            var precision = new Mock<ICompanyPrecisionPolicyProvider>();
            precision.Setup(x => x.GetEffectiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Policy);
            var selection = new Mock<IPriceListSelectionResolver>();
            selection.Setup(x => x.ResolveAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(candidates
                .Select(c => new PriceListSelectionResult(Lists[c], c,
                    c == "CUSTOMER" ? PriceListSelectionSource.Customer : PriceListSelectionSource.CompanyDefault)).ToList());
            return new(new ItemRepository(db), new PriceListRepository(db, currentCompany), new PricingRuleRepository(db, currentCompany),
                new PriceListItemRepository(db, currentCompany), selection.Object,
                new PricingAdjustmentStrategyResolver([new PercentDiscountStrategy(), new PercentMarkupStrategy(),
                    new FixedAdjustmentStrategy(), new FixedPriceStrategy()]),
                new FixedCurrentTenant(() => tenant), currentCompany, clock.Object, precision.Object,
                new PresentationPriceRepository(db, currentCompany));
        }
    }

    private sealed class CommandLog : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
