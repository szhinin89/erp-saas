using System.Data.Common;
using ERP.Application.Common;
using ERP.Application.Items.Commercial;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Tests.Audit;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>LABELS-L3-C.1 — fachada de Ítems sobre PostgreSQL real: aislamiento, lotes sin N+1 y solo lectura.</summary>
[Trait("Category", "PostgreSql")]
public sealed class LabelCommercialIdentityPostgreSqlTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private readonly Guid actor = Guid.NewGuid();
    private Guid tenant, companyA, companyB;
    private readonly Dictionary<Guid, Guid> types = [];

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        await using var db = Context(Guid.Empty, Guid.Empty);
        await db.Database.MigrateAsync();
        var t = Tenant.Create("Labels C1", $"lc1-{Guid.NewGuid():N}"[..16], actor);
        var a = Company.CreateManaged(t.Id, "1790012345001", "Labels A", createdBy: actor);
        var b = Company.CreateManaged(t.Id, "1790012345002", "Labels B", createdBy: actor);
        (tenant, companyA, companyB) = (t.Id, a.Id, b.Id);
        db.Tenants.Add(t);
        db.Companies.AddRange(a, b);
        foreach (var company in new[] { a.Id, b.Id })
        {
            var itemType = ItemTypeDefinition.Create(t.Id, company, "LBL", "Etiquetas", 0, actor);
            types[company] = itemType.Id;
            db.ItemTypes.Add(itemType);
        }
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await postgres.DisposeAsync();

    private ErpDbContext Context(Guid tenantId, Guid companyId, CommandLog? log = null)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(postgres.GetConnectionString());
        if (log is not null)
            options.AddInterceptors(log);
        return new(options.Options, new FixedCurrentTenant(() => tenantId), new NoOpPublisher(), new FixedCurrentCompany(() => companyId));
    }

    private async Task<Item> Save(Guid company, string sku, bool active = true)
    {
        await using var db = Context(tenant, company);
        var item = Item.Create(tenant, sku, $"Nombre {sku}", sku, types[company], "UNIT", ItemTaxConfig.Create("4", "4"),
            ItemSaleConfig.Create(), ItemStockConfig.Create(), actor, baseSalePrice: 1m, companyId: company);
        item.AddVariant([], sku, 0, actor).AddBarcode($"0012-{sku}", "Internal", tenant, actor, isPrimary: true);
        item.ReplacePackagingLevels([("Unidad", 1, 1m, "UNIT", null, null, true, true, true),
            ("Caja", 2, 12m, "CAJA", null, null, false, false, false)], actor);
        if (!active)
            item.Disable(actor);
        db.Items.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    private static ItemCommercialIdentityReader Reader(ErpDbContext db, Guid tenantId)
    {
        var current = new Mock<ICurrentTenant>();
        current.SetupGet(x => x.TenantId).Returns(tenantId);
        return new(new ItemRepository(db), Mock.Of<IItemCatalogRepository>(MockBehavior.Strict), current.Object);
    }

    [Fact]
    public async Task Reads_exact_registered_values_within_tenant_and_company_only()
    {
        var own = await Save(companyA, "OWN-1");
        var inactive = await Save(companyA, "OFF-1", active: false);
        var foreign = await Save(companyB, "FOREIGN-1");
        var expected = own.Variants[0].Barcodes[0].Code;

        await using var db = Context(tenant, companyA);
        var result = await Reader(db, tenant).ReadAsync([new(own.Id, null, null), new(foreign.Id, null, null),
            new(inactive.Id, null, null), new(own.Id, foreign.Variants[0].Id, null)], false, default);

        result[0].Identity!.Barcode.Should().Be(new ItemRegisteredBarcode(expected, "Internal"));
        expected.Should().StartWith("00");
        result[1].Error.Should().Be(ItemCommercialIdentityReader.NotFound);
        result[2].Error.Should().Contain("inactivo");
        result[3].Error.Should().Contain("variante");

        foreach (var (tenantId, companyId) in new[] { (Guid.NewGuid(), companyA), (tenant, Guid.Empty), (tenant, companyB) })
        {
            await using var other = Context(tenantId, companyId);
            (await Reader(other, tenantId).ReadAsync([new(own.Id, null, null)], false, default))
                .Single().Error.Should().Be(ItemCommercialIdentityReader.NotFound);
        }
    }

    [Fact]
    public async Task Query_count_is_independent_of_the_number_of_rows_and_nothing_is_written_or_tracked()
    {
        var first = await Save(companyA, "N1-0");
        var many = new List<Item> { first };
        for (var i = 1; i < 12; i++)
            many.Add(await Save(companyA, $"N1-{i}"));

        async Task<CommandLog> Run(IReadOnlyList<Item> selection)
        {
            var log = new CommandLog();
            await using var db = Context(tenant, companyA, log);
            var refs = selection.SelectMany(i => new ItemSelectionReference[] { new(i.Id, null, null),
                new(i.Id, i.Variants[0].Id, i.PackagingLevels.Single(p => !p.IsBaseUnit).Id) }).ToArray();
            var result = await Reader(db, tenant).ReadAsync(refs, false, default);
            result.Should().HaveCount(refs.Length).And.OnlyContain(r => r.Identity != null);
            db.ChangeTracker.Entries().Should().BeEmpty();
            return log;
        }

        var one = await Run([first]);
        var all = await Run(many);
        all.Commands.Should().HaveCount(one.Commands.Count);
        all.Commands.Concat(one.Commands).Should().OnlyContain(sql => sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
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
