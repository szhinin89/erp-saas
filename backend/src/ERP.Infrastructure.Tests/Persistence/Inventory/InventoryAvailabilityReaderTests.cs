using System.Data.Common;
using ERP.Application.Common;
using ERP.Application.Modules.Inventory.Stock.Availability;
using ERP.Application.Modules.Inventory.Stock.UseCases.GetItemWarehouseAvailability;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories;
using ERP.Infrastructure.Persistence.Repositories.Inventory;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence.Inventory;

/// <summary>
/// INVENTORY-AVAILABILITY-SSOT-01 — PostgreSQL 16 real: semántica de cantidades del lector único
/// (existencias/reservas, ausencia de registro → 0, saldo cero y negativo, no inventariable, pares no
/// determinables), aislamiento tenant/empresa/bodega, lectura masiva deduplicada en un solo comando
/// SQL, e integración en el buscador POS y en la disponibilidad por bodega.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class InventoryAvailabilityReaderTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    private readonly Guid _actor = Guid.NewGuid();
    private Guid _tenantId;
    private Guid _companyId;
    private Guid _foreignTenantId;
    private Guid _foreignCompanyId;
    private Guid _warehouseA;
    private Guid _warehouseB;
    private Guid _foreignCompanyWarehouse;
    private Guid _foreignTenantWarehouse;
    private Guid _stocked;      // 10 físico, 3 reservado
    private Guid _noRecord;     // sin CurrentStock
    private Guid _zero;         // CurrentStock en 0
    private Guid _negative;     // -2.5 físico
    private Guid _service;      // ItemNature.Service
    private Guid _foreignCompanyProduct;
    private Guid _foreignTenantProduct;
    private Guid _typeId;
    private Guid _branchId;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = Context(Guid.Empty, Guid.Empty);
        await db.Database.MigrateAsync();

        var tenant = ERP.Domain.Tenants.Entities.Tenant.Create("AV", $"av-{Guid.NewGuid():N}"[..16], _actor);
        var foreignTenant = ERP.Domain.Tenants.Entities.Tenant.Create("AV2", $"av-{Guid.NewGuid():N}"[..16], _actor);
        var company = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(tenant.Id, "1790012345001", "AV", createdBy: _actor);
        var foreignCompany = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(tenant.Id, "1790012345002", "AV other", createdBy: _actor);
        var foreignTenantCompany = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(foreignTenant.Id, "1790012345003", "AV tenant", createdBy: _actor);
        _tenantId = tenant.Id;
        _companyId = company.Id;
        _foreignTenantId = foreignTenant.Id;
        _foreignCompanyId = foreignCompany.Id;
        var branch = NewBranch(tenant.Id, company.Id, "001");
        var foreignCompanyBranch = NewBranch(tenant.Id, foreignCompany.Id, "002");
        var foreignTenantBranch = NewBranch(foreignTenant.Id, foreignTenantCompany.Id, "003");
        var a = NewWarehouse(tenant.Id, company.Id, branch.Id, "A");
        var b = NewWarehouse(tenant.Id, company.Id, branch.Id, "B");
        var fc = NewWarehouse(tenant.Id, foreignCompany.Id, foreignCompanyBranch.Id, "FC");
        var ft = NewWarehouse(foreignTenant.Id, foreignTenantCompany.Id, foreignTenantBranch.Id, "FT");
        _warehouseA = a.Id; _warehouseB = b.Id; _foreignCompanyWarehouse = fc.Id; _foreignTenantWarehouse = ft.Id;

        var type = ItemTypeDefinition.Create(tenant.Id, company.Id, "AV", "AV", 0, _actor);
        var foreignCompanyType = ItemTypeDefinition.Create(tenant.Id, foreignCompany.Id, "AV", "AV", 0, _actor);
        _typeId = type.Id;
        _branchId = branch.Id;
        var foreignType = ItemTypeDefinition.Create(foreignTenant.Id, foreignTenantCompany.Id, "AV", "AV", 0, _actor);
        var stocked = NewItem(tenant.Id, company.Id, type.Id, "AV-STOCK", "Producto stock");
        var noRecord = NewItem(tenant.Id, company.Id, type.Id, "AV-NOREC", "Producto sin registro");
        var zero = NewItem(tenant.Id, company.Id, type.Id, "AV-ZERO", "Producto cero");
        var negative = NewItem(tenant.Id, company.Id, type.Id, "AV-NEG", "Producto negativo");
        var service = NewItem(tenant.Id, company.Id, type.Id, "AV-SERV", "Servicio", ItemNature.Service);
        var foreignCompanyProduct = NewItem(tenant.Id, foreignCompany.Id, foreignCompanyType.Id, "AV-FC", "Producto otra empresa");
        var foreignTenantProduct = NewItem(foreignTenant.Id, foreignTenantCompany.Id, foreignType.Id, "AV-FT", "Producto otro tenant");
        _stocked = stocked.Id; _noRecord = noRecord.Id; _zero = zero.Id; _negative = negative.Id; _service = service.Id;
        _foreignCompanyProduct = foreignCompanyProduct.Id; _foreignTenantProduct = foreignTenantProduct.Id;

        db.AddRange(tenant, foreignTenant, company, foreignCompany, foreignTenantCompany,
            branch, foreignCompanyBranch, foreignTenantBranch, a, b, fc, ft, type, foreignCompanyType, foreignType,
            stocked, noRecord, zero, negative, service, foreignCompanyProduct, foreignTenantProduct);
        await db.SaveChangesAsync();

        AddStock(db, tenant.Id, company.Id, _stocked, _warehouseA, 10m, 3m);
        AddStock(db, tenant.Id, company.Id, _stocked, _warehouseB, 1.25m, 0m);
        AddStock(db, tenant.Id, company.Id, _zero, _warehouseA, 0m, 0m);
        AddStock(db, tenant.Id, company.Id, _negative, _warehouseA, -2.5m, 0m);
        AddStock(db, tenant.Id, foreignCompany.Id, _foreignCompanyProduct, _foreignCompanyWarehouse, 7m, 0m);
        AddStock(db, foreignTenant.Id, foreignTenantCompany.Id, _foreignTenantProduct, _foreignTenantWarehouse, 9m, 0m);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    // ── Semántica de cantidades ─────────────────────────────────────────

    [Fact]
    public async Task ReadMany_returns_exact_base_quantities_and_normalizes_only_missing_records()
    {
        await using var db = Context(_tenantId, _companyId);
        var result = await new InventoryAvailabilityReader(db).ReadManyAsync(_tenantId, _companyId,
        [
            Key(_stocked, _warehouseA), Key(_noRecord, _warehouseA), Key(_zero, _warehouseA),
            Key(_negative, _warehouseA), Key(_service, _warehouseA),
        ]);

        result[Key(_stocked, _warehouseA)].Should().Be(
            new InventoryAvailabilitySnapshot(Key(_stocked, _warehouseA), 10m, 3m, true));
        result[Key(_stocked, _warehouseA)].AvailableQuantity.Should().Be(7m);
        result[Key(_noRecord, _warehouseA)].Should().Be(
            new InventoryAvailabilitySnapshot(Key(_noRecord, _warehouseA), 0m, 0m, false));
        result[Key(_zero, _warehouseA)].Should().Be(
            new InventoryAvailabilitySnapshot(Key(_zero, _warehouseA), 0m, 0m, true));
        result[Key(_negative, _warehouseA)].AvailableQuantity.Should().Be(-2.5m, "el saldo negativo se preserva");
        result.Should().NotContainKey(Key(_service, _warehouseA), "un no inventariable nunca es cero");
    }

    [Fact]
    public async Task Undeterminable_pairs_are_omitted_never_zero()
    {
        await using var db = Context(_tenantId, _companyId);
        var reader = new InventoryAvailabilityReader(db);
        var result = await reader.ReadManyAsync(_tenantId, _companyId,
        [
            Key(Guid.NewGuid(), _warehouseA), Key(_stocked, Guid.NewGuid()),
            Key(_stocked, _foreignCompanyWarehouse), Key(_foreignCompanyProduct, _foreignCompanyWarehouse),
            Key(_foreignTenantProduct, _foreignTenantWarehouse), Key(_stocked, _foreignTenantWarehouse),
        ]);
        result.Should().BeEmpty();
        (await reader.ReadAsync(_tenantId, _companyId, Key(_service, _warehouseA))).Should().BeNull();
        (await reader.ReadAsync(_tenantId, _companyId, Key(_stocked, _warehouseB)))!.AvailableQuantity.Should().Be(1.25m);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("company")]
    public async Task Explicit_scope_isolates_tenant_and_company(string foreign)
    {
        // Contexto ambiente de la empresa propia; el ámbito explícito ajeno no ve sus pares.
        await using var db = Context(_tenantId, _companyId);
        var (tenant, company) = foreign == "tenant" ? (_foreignTenantId, _companyId) : (_tenantId, _foreignCompanyId);
        var result = await new InventoryAvailabilityReader(db).ReadManyAsync(tenant, company,
            [Key(_stocked, _warehouseA), Key(_noRecord, _warehouseA)]);
        result.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Missing_context_throws_instead_of_returning_zero(bool emptyTenant, bool emptyCompany)
    {
        await using var db = Context(_tenantId, _companyId);
        var act = () => new InventoryAvailabilityReader(db).ReadManyAsync(
            emptyTenant ? Guid.Empty : _tenantId, emptyCompany ? Guid.Empty : _companyId, [Key(_stocked, _warehouseA)]);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ── Lectura masiva ──────────────────────────────────────────────────

    [Fact]
    public async Task Bulk_read_deduplicates_and_uses_a_single_sql_command()
    {
        var counter = new CommandCounter();
        await using var db = Context(_tenantId, _companyId, counter);
        var keys = new[]
        {
            Key(_stocked, _warehouseA), Key(_stocked, _warehouseA), Key(_stocked, _warehouseB),
            Key(_noRecord, _warehouseA), Key(_noRecord, _warehouseA), Key(_zero, _warehouseA),
            Key(_negative, _warehouseA), Key(_negative, _warehouseB),
        };
        var result = await new InventoryAvailabilityReader(db).ReadManyAsync(_tenantId, _companyId, keys);

        counter.Count.Should().Be(1, "una sola consulta, sin N+1");
        result.Keys.Should().BeEquivalentTo(keys.Distinct());
        result[Key(_stocked, _warehouseB)].AvailableQuantity.Should().Be(1.25m);
        result[Key(_negative, _warehouseB)].Should().Be(
            new InventoryAvailabilitySnapshot(Key(_negative, _warehouseB), 0m, 0m, false),
            "un par pedido sin registro vale 0");
    }

    [Fact]
    public async Task Empty_request_runs_no_query()
    {
        var counter = new CommandCounter();
        await using var db = Context(_tenantId, _companyId, counter);
        (await new InventoryAvailabilityReader(db).ReadManyAsync(_tenantId, _companyId, [])).Should().BeEmpty();
        counter.Count.Should().Be(0);
    }

    [Fact]
    public async Task Five_hundred_scattered_pairs_are_read_exactly_in_one_parameterized_command()
    {
        var counter = new CommandCounter();
        await using var db = Context(_tenantId, _companyId, counter);
        // Pares cruzados reales + dispersos inexistentes: ~500 productos × ~500 bodegas potenciales (250 000
        // combinaciones) que antes se rechazaban; ahora solo se leen los 500 pares pedidos.
        var real = new[]
        {
            Key(_stocked, _warehouseA), Key(_negative, _warehouseB), Key(_noRecord, _warehouseB), Key(_zero, _warehouseA),
        };
        var keys = real.Concat(Enumerable.Range(0, 496).Select(_ => Key(Guid.NewGuid(), Guid.NewGuid()))).ToList();
        keys.Should().HaveCount(IInventoryAvailabilityReader.MaxKeys);

        var result = await new InventoryAvailabilityReader(db).ReadManyAsync(_tenantId, _companyId, keys);

        counter.Count.Should().Be(1);
        counter.LastCommandText.Should().Contain("unnest").And.NotContainAny("CROSS JOIN", keys[10].ProductId.ToString());
        result.Keys.Should().BeEquivalentTo(real, "solo los pares pedidos; nunca stocked@B ni negative@A");
        result[Key(_stocked, _warehouseA)].AvailableQuantity.Should().Be(7m);
        result[Key(_negative, _warehouseB)].Should().Be(
            new InventoryAvailabilitySnapshot(Key(_negative, _warehouseB), 0m, 0m, false));
        result[Key(_zero, _warehouseA)].HasStockRecord.Should().BeTrue();
    }

    [Fact]
    public async Task More_than_max_distinct_pairs_is_rejected()
    {
        await using var db = Context(_tenantId, _companyId);
        var keys = Enumerable.Range(0, IInventoryAvailabilityReader.MaxKeys + 1)
            .Select(_ => Key(Guid.NewGuid(), _warehouseA)).ToList();
        var act = () => new InventoryAvailabilityReader(db).ReadManyAsync(_tenantId, _companyId, keys);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    // ── Integración: buscador POS ───────────────────────────────────────

    [Fact]
    public async Task Pos_search_shows_zero_negative_and_keeps_services_and_no_warehouse_unknown()
    {
        await using var db = Context(_tenantId, _companyId);
        var repo = new InvoiceItemSearchRepository(db, new InventoryAvailabilityReader(db));

        var withWarehouse = (await repo.SearchAsync(_tenantId, _companyId, "AV-", _warehouseA, 20)).ToDictionary(m => m.Id);
        withWarehouse[_stocked].AvailableStock.Should().Be(new ExactDecimal(7m));
        withWarehouse[_noRecord].AvailableStock.Should().Be(new ExactDecimal(0m), "sin registro el POS muestra 0");
        withWarehouse[_zero].AvailableStock.Should().Be(new ExactDecimal(0m));
        withWarehouse[_negative].AvailableStock.Should().Be(new ExactDecimal(-2.5m));
        withWarehouse[_service].AvailableStock.Should().BeNull("no aplica inventario");
        withWarehouse[_service].WarehouseName.Should().BeNull();
        withWarehouse[_stocked].WarehouseName.Should().Be("A");
        withWarehouse.Should().NotContainKey(_foreignCompanyProduct);

        var noWarehouse = await repo.SearchAsync(_tenantId, _companyId, "AV-", null, 20);
        noWarehouse.Should().OnlyContain(m => m.AvailableStock == null, "sin bodega la disponibilidad es desconocida");
    }

    [Fact]
    public async Task Pos_search_sql_round_trips_do_not_grow_with_result_size()
    {
        async Task<int> CountFor(int pageSize)
        {
            var counter = new CommandCounter();
            await using var db = Context(_tenantId, _companyId, counter);
            var matches = await new InvoiceItemSearchRepository(db, new InventoryAvailabilityReader(db))
                .SearchAsync(_tenantId, _companyId, "AV-", _warehouseA, pageSize);
            matches.Should().HaveCount(pageSize);
            return counter.Count;
        }

        var single = await CountFor(1);
        var many = await CountFor(5);
        many.Should().Be(single, "la disponibilidad se lee en lote, no por producto");
    }

    // ── Integración: disponibilidad por bodega ──────────────────────────

    [Fact]
    public async Task Warehouse_availability_keeps_per_warehouse_behavior()
    {
        await using var db = Context(_tenantId, _companyId);
        var company = new FixedCompany(_companyId);
        GetItemWarehouseAvailabilityQueryHandler Handler() => new(new WarehouseRepository(db, company),
            new InventoryAvailabilityReader(db), new FixedTenant(_tenantId), company, new ItemRepository(db));

        var stocked = await Handler().Handle(new GetItemWarehouseAvailabilityQuery(_stocked), CancellationToken.None);
        stocked.Value!.Select(d => (d.WarehouseName, d.Available.Value, d.Reserved.Value, d.CanSell))
            .Should().BeEquivalentTo(new[] { ("A", 7m, 3m, true), ("B", 1.25m, 0m, true) });

        var noRecord = await Handler().Handle(new GetItemWarehouseAvailabilityQuery(_noRecord), CancellationToken.None);
        noRecord.Value!.Should().HaveCount(2).And.OnlyContain(d => d.Available.Value == 0m && !d.CanSell);

        var negative = await Handler().Handle(new GetItemWarehouseAvailabilityQuery(_negative), CancellationToken.None);
        negative.Value!.Single(d => d.WarehouseId == _warehouseA).Available.Value.Should().Be(-2.5m);

        (await Handler().Handle(new GetItemWarehouseAvailabilityQuery(_service), CancellationToken.None))
            .Value.Should().BeEmpty();
        (await Handler().Handle(new GetItemWarehouseAvailabilityQuery(_foreignCompanyProduct), CancellationToken.None))
            .IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task Warehouse_availability_over_max_keys_reads_in_batches_preserving_order()
    {
        await using (var seed = Context(_tenantId, _companyId))
        {
            var extra = Enumerable.Range(0, IInventoryAvailabilityReader.MaxKeys + 1)
                .Select(n => NewWarehouse(_tenantId, _companyId, _branchId, $"X{n:D3}")).ToList();
            seed.AddRange(extra);
            await seed.SaveChangesAsync();
            AddStock(seed, _tenantId, _companyId, _stocked, extra[^1].Id, 4m, 1m);
            await seed.SaveChangesAsync();
        }

        await using var db = Context(_tenantId, _companyId);
        var company = new FixedCompany(_companyId);
        var reader = new BatchRecordingReader(new InventoryAvailabilityReader(db));
        var result = await new GetItemWarehouseAvailabilityQueryHandler(new WarehouseRepository(db, company), reader,
            new FixedTenant(_tenantId), company, new ItemRepository(db))
            .Handle(new GetItemWarehouseAvailabilityQuery(_stocked), CancellationToken.None);

        var expectedOrder = (await new WarehouseRepository(db, company).GetAsync(_tenantId, true, null, null))
            .Select(w => w.Id).ToList();
        expectedOrder.Should().HaveCount(IInventoryAvailabilityReader.MaxKeys + 3);
        result.Value!.Select(d => d.WarehouseId).Should().Equal(expectedOrder, "sin truncar y en el orden de bodegas");
        reader.BatchSizes.Should().Equal(IInventoryAvailabilityReader.MaxKeys, 3);
        var byWarehouse = result.Value!.ToDictionary(d => d.WarehouseName);
        byWarehouse["A"].Available.Value.Should().Be(7m);
        byWarehouse[$"X{IInventoryAvailabilityReader.MaxKeys:D3}"].Available.Value.Should().Be(3m);
        byWarehouse["X000"].Available.Value.Should().Be(0m, "sin registro en una bodega válida vale 0");
    }

    [Fact]
    public async Task Pos_search_labels_availability_with_base_unit_not_presentation()
    {
        var kilo = Item.Create(_tenantId, "AV-KG", "Queso kilo", "Queso por kilo", _typeId, "KG",
            ItemTaxConfig.Create(null, null), ItemSaleConfig.Create(), ItemStockConfig.Create(), _actor, companyId: _companyId);
        var baseLevel = ItemPackagingLevel.Create(kilo.Id, _tenantId, null, "KILO", 1, 1m, "KG", null, null, true, false, false, _actor);
        var box = ItemPackagingLevel.Create(kilo.Id, _tenantId, null, "CAJA", 2, 12m, "KG", "7861111111111", null, false, false, true, _actor);
        await using (var seed = Context(_tenantId, _companyId))
        {
            seed.Items.Add(kilo);
            seed.Set<ItemPackagingLevel>().AddRange(baseLevel, box);
            seed.Entry(baseLevel).Property<Guid>("CompanyId").CurrentValue = _companyId;
            seed.Entry(box).Property<Guid>("CompanyId").CurrentValue = _companyId;
            await seed.SaveChangesAsync();
            AddStock(seed, _tenantId, _companyId, kilo.Id, _warehouseA, 30m, 0m);
            await seed.SaveChangesAsync();
        }

        await using var db = Context(_tenantId, _companyId);
        var expectedAbbrev = await db.SriUoms.Where(u => u.Code == "KG").Select(u => u.Abbrev ?? u.Name).FirstOrDefaultAsync() ?? "KG";
        var match = (await new InvoiceItemSearchRepository(db, new InventoryAvailabilityReader(db))
            .SearchAsync(_tenantId, _companyId, "7861111111111", _warehouseA, 5)).Should().ContainSingle().Subject;

        match.MatchedPackagingLevelId.Should().Be(box.Id, "el escaneo selecciona la presentación comercial");
        match.AvailableStock.Should().Be(new ExactDecimal(30m), "la disponibilidad sigue en unidad base");
        match.BaseUomCode.Should().Be("KG");
        match.UomAbbrev.Should().Be(expectedAbbrev, "rotula la unidad base, nunca la presentación");
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    /// <summary>Decorador que registra el tamaño de cada lote pedido al lector real.</summary>
    private sealed class BatchRecordingReader(IInventoryAvailabilityReader inner) : IInventoryAvailabilityReader
    {
        public List<int> BatchSizes { get; } = [];

        public Task<IReadOnlyDictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>> ReadManyAsync(
            Guid tenantId, Guid companyId, IReadOnlyCollection<InventoryAvailabilityKey> keys, CancellationToken ct = default)
        {
            BatchSizes.Add(keys.Count);
            return inner.ReadManyAsync(tenantId, companyId, keys, ct);
        }

        public Task<InventoryAvailabilitySnapshot?> ReadAsync(
            Guid tenantId, Guid companyId, InventoryAvailabilityKey key, CancellationToken ct = default) =>
            inner.ReadAsync(tenantId, companyId, key, ct);
    }

    private static InventoryAvailabilityKey Key(Guid product, Guid warehouse) => new(product, warehouse);

    private ErpDbContext Context(Guid tenantId, Guid companyId, CommandCounter? counter = null)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString());
        if (counter is not null)
            options.AddInterceptors(counter);
        return new ErpDbContext(options.Options, new FixedTenant(tenantId), new NoOpPublisher(), new FixedCompany(companyId));
    }

    private Branch NewBranch(Guid tenant, Guid company, string code) =>
        Branch.Create(tenant, code, "Address", code, null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, code == "001", _actor, companyId: company);

    private Warehouse NewWarehouse(Guid tenant, Guid company, Guid branch, string code) =>
        Warehouse.Create(tenant, branch, code, code, null, null, null, null, null, null, null, null, null, _actor, company);

    private Item NewItem(Guid tenant, Guid company, Guid type, string sku, string name, ItemNature nature = ItemNature.Product) =>
        Item.Create(tenant, sku, name, name, type, "UNIT", ItemTaxConfig.Create(null, null), ItemSaleConfig.Create(),
            ItemStockConfig.Create(), _actor, companyId: company, nature: nature);

    private void AddStock(ErpDbContext db, Guid tenant, Guid company, Guid product, Guid warehouse, decimal quantity, decimal reserved)
    {
        var stock = CurrentStock.Create(tenant, product, warehouse, _actor, company);
        db.CurrentStocks.Add(stock);
        // Estado de prueba: el saldo negativo real solo lo produce una venta autorizada (ADR-041).
        db.Entry(stock).Property(s => s.Quantity).CurrentValue = quantity;
        db.Entry(stock).Property(s => s.ReservedQuantity).CurrentValue = reserved;
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }
        public string LastCommandText { get; private set; } = "";

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            LastCommandText = command.CommandText;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FixedTenant(Guid id) : ICurrentTenant { public Guid TenantId => id; public string? Slug => null; }

    private sealed class FixedCompany(Guid id) : ICurrentCompany
    {
        public Guid CompanyId => id;
        public bool IsAuthenticated => id != Guid.Empty;
        public bool HasCompanyContext => id != Guid.Empty;
    }

    private sealed class NoOpPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
