using System.Data.Common;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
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
/// LABELS-L3-C.1 — <see cref="IPricingResolver.ResolveManyForPriceListAsync"/> sobre PostgreSQL real:
/// misma decisión que ResolveAsync(item, lista) para cada ítem, aislamiento y consultas constantes.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PricingExplicitListBatchPostgreSqlTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly EffectivePrecisionPolicyDto Policy =
        new("StandardCommercial", 2, 4, 4, 2, 6, 6, 6, 0.01m, false, null, null, 2, 2, 2, 2, 2, 2);
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private readonly Guid actor = Guid.NewGuid();
    private Guid tenant, companyA, companyB, type, foreignType;
    private readonly Dictionary<string, Guid> items = [];
    private readonly Dictionary<string, Guid> lists = [];

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        await using (var db = Context(Guid.Empty, Guid.Empty))
        {
            await db.Database.MigrateAsync();
            var t = Tenant.Create("Pricing batch", $"pb-{Guid.NewGuid():N}"[..16], actor);
            var a = Company.CreateManaged(t.Id, "1790012345001", "Pricing A", createdBy: actor);
            var b = Company.CreateManaged(t.Id, "1790012345002", "Pricing B", createdBy: actor);
            var itemType = ItemTypeDefinition.Create(t.Id, a.Id, "PRB", "Pricing", 0, actor);
            var itemTypeB = ItemTypeDefinition.Create(t.Id, b.Id, "PRB", "Pricing", 0, actor);
            (tenant, companyA, companyB, type, foreignType) = (t.Id, a.Id, b.Id, itemType.Id, itemTypeB.Id);
            db.Tenants.Add(t);
            db.Companies.AddRange(a, b);
            db.ItemTypes.AddRange(itemType, itemTypeB);
            await db.SaveChangesAsync();
        }

        await using (var db = Context(tenant, companyA))
        {
            Item Add(string key, decimal? price)
            {
                var item = Item.Create(tenant, key, key, key, type, "UNIT", ItemTaxConfig.Create("4", "4"),
                    ItemSaleConfig.Create(), ItemStockConfig.Create(), actor, baseSalePrice: price, companyId: companyA);
                db.Items.Add(item);
                items[key] = item.Id;
                return item;
            }
            PriceList List(string key, DateOnly? from = null, DateOnly? until = null) =>
                Track(key, PriceList.Create(tenant, companyA, key, key, key == "ACTIVE" ? "EUR" : "USD", false, actor,
                    from, until, PricingRuleType.PercentDiscount, 10m));
            PriceList Track(string key, PriceList list) { db.PriceLists.Add(list); lists[key] = list.Id; return list; }

            var ruled = Add("RULED", 2.00m);
            var general = Add("GENERAL", 3.00m);
            Add("UNASSIGNED", 4.00m);
            var zero = Add("ZERO", 0m);
            var none = Add("NONE", null);
            var disabled = Add("DISABLED", 5.00m);
            var active = List("ACTIVE");
            var expired = List("EXPIRED", until: Today.AddDays(-1));
            var future = List("FUTURE", from: Today.AddDays(1));
            var inactive = List("INACTIVE");
            List("EMPTY");
            inactive.Disable(actor);
            foreach (var list in new[] { active, expired, future, inactive })
                foreach (var item in new[] { ruled, general, zero, none, disabled })
                    db.PriceListItems.Add(PriceListItem.Create(tenant, companyA, list.Id, item.Id, actor));
            await db.SaveChangesAsync();
            db.PricingRules.Add(PricingRule.Create(tenant, companyA, active.Id, ruled.Id, PricingRuleType.FixedPrice, 1.75m, actor));
            (await db.PriceListItems.SingleAsync(x => x.PriceListId == active.Id && x.ItemId == disabled.Id)).Disable(actor);
            await db.SaveChangesAsync();
        }

        await using (var db = Context(tenant, companyB))
        {
            var foreign = Item.Create(tenant, "FOREIGN", "FOREIGN", "FOREIGN", foreignType, "UNIT", ItemTaxConfig.Create("4", "4"),
                ItemSaleConfig.Create(), ItemStockConfig.Create(), actor, baseSalePrice: 9m, companyId: companyB);
            var list = PriceList.Create(tenant, companyB, "B", "B", "USD", false, actor);
            db.Items.Add(foreign);
            db.PriceLists.Add(list);
            await db.SaveChangesAsync();
            db.PriceListItems.Add(PriceListItem.Create(tenant, companyB, list.Id, foreign.Id, actor));
            await db.SaveChangesAsync();
            (items["FOREIGN"], lists["FOREIGN"]) = (foreign.Id, list.Id);
        }
        lists["MISSING"] = Guid.NewGuid();
    }

    public async Task DisposeAsync() => await postgres.DisposeAsync();

    private ErpDbContext Context(Guid tenantId, Guid companyId, CommandLog? log = null)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(postgres.GetConnectionString());
        if (log is not null)
            options.AddInterceptors(log);
        return new(options.Options, new FixedCurrentTenant(() => tenantId), new NoOpPublisher(), new FixedCurrentCompany(() => companyId));
    }

    private static PricingResolver Resolver(ErpDbContext db, Guid tenantId, Guid companyId)
    {
        var currentTenant = new FixedCurrentTenant(() => tenantId);
        var currentCompany = new FixedCurrentCompany(() => companyId);
        var clock = new Mock<ICompanyClock>();
        clock.Setup(x => x.TodayAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Today);
        var precision = new Mock<ICompanyPrecisionPolicyProvider>();
        precision.Setup(x => x.GetEffectiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Policy);
        return new(new ItemRepository(db), new PriceListRepository(db, currentCompany), new PricingRuleRepository(db, currentCompany),
            new PriceListItemRepository(db, currentCompany), Mock.Of<IPriceListSelectionResolver>(MockBehavior.Strict),
            new PricingAdjustmentStrategyResolver([new PercentDiscountStrategy(), new PercentMarkupStrategy(),
                new FixedAdjustmentStrategy(), new FixedPriceStrategy()]),
            currentTenant, currentCompany, clock.Object, precision.Object,
            new PresentationPriceRepository(db, currentCompany));
    }

    [Fact]
    public async Task Batch_matches_the_individual_explicit_resolution_for_every_list_and_item_state()
    {
        var ids = items.Values.ToArray();
        foreach (var (name, listId) in lists)
        {
            await using var db = Context(tenant, companyA);
            var resolver = Resolver(db, tenant, companyA);
            var batch = await resolver.ResolveManyForPriceListAsync(ids, listId);
            batch.IsSuccess.Should().BeTrue();
            foreach (var (key, itemId) in items)
            {
                var single = await resolver.ResolveAsync(itemId, listId);
                if (single.IsSuccess)
                    batch.Value!.Should().ContainKey(itemId).WhoseValue.Should().Be(single.Value, $"{name}/{key}");
                else
                    batch.Value!.Should().NotContainKey(itemId, $"{name}/{key}: {single.Error}");
            }
        }
    }

    [Fact]
    public async Task Applies_list_rules_only_when_active_valid_and_assigned_and_keeps_zero_distinct_from_absent()
    {
        await using var db = Context(tenant, companyA);
        var resolver = Resolver(db, tenant, companyA);
        async Task<IReadOnlyDictionary<Guid, PricingResult>> Batch(string list) =>
            (await resolver.ResolveManyForPriceListAsync(items.Values.ToArray(), lists[list])).Value!;

        var active = await Batch("ACTIVE");
        active[items["RULED"]].Should().Match<PricingResult>(r => r.UnitPrice == 1.75m && r.PriceListId == lists["ACTIVE"] && r.CurrencyCode == "EUR");
        active[items["GENERAL"]].UnitPrice.Should().Be(2.70m);
        active[items["UNASSIGNED"]].Should().Match<PricingResult>(r => r.PriceListId == null && r.UnitPrice == 4.00m && r.CurrencyCode == "EUR");
        active[items["DISABLED"]].PriceListId.Should().BeNull();
        active[items["ZERO"]].UnitPrice.Should().Be(0m);
        active.Should().NotContainKey(items["NONE"]).And.NotContainKey(items["FOREIGN"]);
        foreach (var list in new[] { "EXPIRED", "FUTURE", "INACTIVE", "EMPTY", "MISSING", "FOREIGN" })
            (await Batch(list))[items["GENERAL"]].Should().Match<PricingResult>(r => r.PriceListId == null && r.UnitPrice == 3.00m, list);
    }

    [Fact]
    public async Task Other_tenant_or_company_never_reads_prices()
    {
        foreach (var (tenantId, companyId) in new[] { (Guid.NewGuid(), companyA), (tenant, companyB), (tenant, Guid.Empty) })
        {
            await using var db = Context(tenantId, companyId);
            var result = await Resolver(db, tenantId, companyId).ResolveManyForPriceListAsync(
                [items["RULED"], items["GENERAL"]], lists["ACTIVE"]);
            result.Value.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Query_count_does_not_depend_on_the_number_of_products()
    {
        async Task<int> Count(params string[] keys)
        {
            var log = new CommandLog();
            await using var db = Context(tenant, companyA, log);
            await Resolver(db, tenant, companyA).ResolveManyForPriceListAsync(keys.Select(k => items[k]).ToArray(), lists["ACTIVE"]);
            log.Commands.Should().OnlyContain(sql => sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
            return log.Commands.Count;
        }
        (await Count("RULED", "GENERAL", "UNASSIGNED", "ZERO", "NONE", "DISABLED")).Should().Be(await Count("RULED"));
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
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
