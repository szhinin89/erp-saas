using ERP.Application.Common;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Tenants.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Inventory;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence.Sales;

/// <summary>
/// Suite de integración (PostgreSQL 16 real vía Testcontainers) para
/// <c>InvoiceItemSearchRepository</c> — SALES-RETAIL-READY-01-FIX01. Cubre búsqueda por
/// SKU/nombre/descripción (comportamiento preexistente), búsqueda por código de barras real
/// (ItemVariantBarcode.Code) y el ranking de prioridad barcode/SKU exacto &gt; parcial &gt; nombre.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class InvoiceItemSearchRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_invoice_item_search_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private Guid _tenantId;
    private Guid _companyId;
    private Guid _createdBy;
    private Guid _itemTypeId;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateContext(Guid.Empty);
        await db.Database.MigrateAsync();

        _createdBy = Guid.NewGuid();
        var tenant = Tenant.Create("Test Tenant", $"test-{Guid.NewGuid():N}"[..16], _createdBy);
        var company = Company.CreateManaged(tenant.Id, "1790012345001", "Item Test Company", createdBy: _createdBy);
        var itemType = ItemTypeDefinition.Create(tenant.Id, company.Id, "PHYSICAL", "Fisico", 1, _createdBy);
        _companyId = company.Id;
        db.Companies.Add(company);
        db.Tenants.Add(tenant);
        db.ItemTypes.Add(itemType);
        await db.SaveChangesAsync();

        _tenantId = tenant.Id;
        _itemTypeId = itemType.Id;
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    private ErpDbContext CreateContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new ErpDbContext(
            options,
            new FixedCurrentTenant(tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(_companyId)
        );
    }

    /// <summary>Crea un ítem para venta, opcionalmente con un código de barras real asignado
    /// vía la única puerta de entrada del dominio (ItemVariant.AddBarcode).</summary>
    private Item SeedItem(
        Guid tenantId,
        string sku,
        string shortName,
        string description,
        string? barcode = null
    )
    {
        var item = Item.Create(
            tenantId,
            sku,
            shortName,
            description,
            _itemTypeId,
            "UNIT",
            ItemTaxConfig.Create(null, null),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(stockControlEnabled: false),
            _createdBy, companyId: _companyId
        );

        if (barcode is not null)
        {
            var variant = item.AddVariant([], null, 0, _createdBy);
            variant.AddBarcode(barcode, "EAN13", tenantId, _createdBy, isPrimary: true);
        }

        return item;
    }

    // ── a) SKU search sigue funcionando ───────────────────────────────

    [Fact]
    public async Task SearchAsync_encuentra_por_coincidencia_parcial_de_sku()
    {
        await using (var db = CreateContext(_tenantId))
        {
            db.Items.Add(SeedItem(_tenantId, "COLA-300", "Cola 300ml", "Bebida gaseosa 300ml"));
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, "COLA-3", null, 10);

        results.Should().ContainSingle(r => r.Sku == "COLA-300");
    }

    // ── b) Búsqueda por nombre sigue funcionando ──────────────────────

    [Fact]
    public async Task SearchAsync_encuentra_por_coincidencia_parcial_de_nombre()
    {
        await using (var db = CreateContext(_tenantId))
        {
            db.Items.Add(
                SeedItem(_tenantId, "SKU-GALLETA-01", "Galleta de Chocolate", "Galleta rellena")
            );
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, "Chocolate", null, 10);

        results.Should().ContainSingle(r => r.Sku == "SKU-GALLETA-01");
    }

    // ── c) Búsqueda por barcode real funciona ─────────────────────────

    [Fact]
    public async Task SearchAsync_encuentra_por_codigo_de_barras_real_aunque_no_coincida_con_sku_ni_nombre()
    {
        const string barcode = "7861234567890";

        await using (var db = CreateContext(_tenantId))
        {
            db.Items.Add(
                SeedItem(
                    _tenantId,
                    "ARR-01",
                    "Arroz Superior 1kg",
                    "Arroz blanco superior, funda 1kg",
                    barcode: barcode
                )
            );
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, barcode, null, 10);

        results.Should().ContainSingle(r => r.Sku == "ARR-01");
    }

    // ── d) Ranking: barcode exacto antes que coincidencias parciales ──

    [Fact]
    public async Task SearchAsync_prioriza_barcode_exacto_sobre_coincidencia_parcial_de_texto()
    {
        const string scannedCode = "7899988877766";

        await using (var db = CreateContext(_tenantId))
        {
            // El código escaneado coincide EXACTO con el barcode de este ítem.
            var exactMatch = SeedItem(
                _tenantId,
                "LECHE-01",
                "Leche Entera 1L",
                "Leche entera pasteurizada",
                barcode: scannedCode
            );
            // Este otro ítem solo coincide PARCIALMENTE (el código escaneado aparece como
            // substring de su descripción) — no debe ganarle al match exacto de barcode.
            var partialMatch = SeedItem(
                _tenantId,
                "PROMO-01",
                "Combo Promocional",
                $"Combo válido con cupón {scannedCode} en caja",
                barcode: null
            );

            db.Items.AddRange(exactMatch, partialMatch);
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, scannedCode, null, 10);

        results.Should().HaveCount(2);
        results[0].Sku.Should().Be("LECHE-01");
        results[1].Sku.Should().Be("PROMO-01");
    }

    // ── e) No devuelve barcodes de otro tenant ────────────────────────

    [Fact]
    public async Task SearchAsync_no_encuentra_barcode_registrado_en_otro_tenant()
    {
        const string barcode = "7770001112223";

        Guid otherTenantId;
        await using (var db = CreateContext(Guid.Empty))
        {
            var otherTenant = Tenant.Create(
                "Other Tenant",
                $"other-{Guid.NewGuid():N}"[..16],
                _createdBy
            );
            var otherCompany = Company.CreateManaged(otherTenant.Id, "1790012345002", "Other Company", createdBy: _createdBy);
            var otherItemType = ItemTypeDefinition.Create(
                otherTenant.Id,
                otherCompany.Id,
                "PHYSICAL",
                "Fisico",
                1,
                _createdBy
            );
            db.Companies.Add(otherCompany);
            db.Tenants.Add(otherTenant);
            db.ItemTypes.Add(otherItemType);
            await db.SaveChangesAsync();

            var otherItem = Item.Create(
                otherTenant.Id,
                "OTHER-SKU",
                "Producto de otro tenant",
                "Producto de otro tenant",
                otherItemType.Id,
                "UNIT",
                ItemTaxConfig.Create(null, null),
                ItemSaleConfig.Create(),
                ItemStockConfig.Create(stockControlEnabled: false),
                _createdBy, companyId: otherCompany.Id
            );
            var variant = otherItem.AddVariant([], null, 0, _createdBy);
            variant.AddBarcode(barcode, "EAN13", otherTenant.Id, _createdBy, isPrimary: true);
            db.Items.Add(otherItem);
            await db.SaveChangesAsync();

            otherTenantId = otherTenant.Id;
        }

        // Búsqueda ejecutada en el contexto del tenant original (_tenantId), que no tiene
        // ningún ítem con ese código de barras.
        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, barcode, null, 10);

        results.Should().BeEmpty();
        otherTenantId.Should().NotBe(_tenantId); // guarda de sanity del setup
    }

    // ── f) No rompe pageSize ───────────────────────────────────────────

    [Fact]
    public async Task SearchAsync_respeta_pageSize_incluso_con_ranking_por_barcode()
    {
        await using (var db = CreateContext(_tenantId))
        {
            for (var i = 0; i < 5; i++)
                db.Items.Add(
                    SeedItem(
                        _tenantId,
                        $"PAN-0{i}",
                        $"Pan Integral {i}",
                        $"Pan integral variedad {i}"
                    )
                );
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));

        var results = await repo.SearchAsync(_tenantId, _companyId, "Pan Integral", null, 2);

        results.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A5_packaging_barcode_finds_and_selects_presentation_before_text_match(bool padded)
    {
        const string barcode = "7869876543210";
        var item = SeedItem(_tenantId, "A5-BOX", "Z Producto", "Producto para venta");
        var packaging = ItemPackagingLevel.Create(item.Id, _tenantId, null, "CAJA", 2,
            12m, "UNIT", barcode, null, false, false, false, _createdBy);
        await using (var db = CreateContext(_tenantId))
        {
            db.Items.Add(item);
            db.Set<ItemPackagingLevel>().Add(packaging);
            db.Entry(packaging).Property<Guid>("CompanyId").CurrentValue = _companyId;
            db.Items.Add(SeedItem(_tenantId, "A5-TEXT", "A Coincidencia textual", $"Cupón {barcode}"));
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var repo = new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb));
        var results = await repo.SearchAsync(_tenantId, _companyId,
            padded ? $"  {barcode}  " : barcode, null, 1);

        var match = results.Should().ContainSingle().Subject;
        match.Id.Should().Be(item.Id);
        match.MatchedPackagingLevelId.Should().Be(packaging.Id);
        match.PackagingLevels.Should().ContainSingle(p => p.Id == packaging.Id && p.BaseQuantity == 12m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A5_packaging_barcode_respects_explicit_tenant_and_company(bool foreignTenant)
    {
        const string barcode = "7869876543210";
        var item = SeedItem(_tenantId, "A5-SCOPE", "Producto", "Producto para venta");
        var packaging = ItemPackagingLevel.Create(item.Id, _tenantId, null, "CAJA", 2,
            12m, "UNIT", barcode, null, false, false, false, _createdBy);
        await using (var db = CreateContext(_tenantId))
        {
            db.Items.Add(item);
            db.Set<ItemPackagingLevel>().Add(packaging);
            db.Entry(packaging).Property<Guid>("CompanyId").CurrentValue = _companyId;
            await db.SaveChangesAsync();
        }

        await using var readDb = CreateContext(_tenantId);
        var results = await new InvoiceItemSearchRepository(readDb, new InventoryAvailabilityReader(readDb)).SearchAsync(
            foreignTenant ? Guid.NewGuid() : _tenantId,
            foreignTenant ? _companyId : Guid.NewGuid(), barcode, null, 10);

        results.Should().BeEmpty();
    }

    // ── F4-C-C01) El código exacto se compara de forma literal ─────────

    /// <summary>Producto con código de unidad y, por cada código indicado, una presentación.</summary>
    private async Task<IReadOnlyDictionary<string, Guid>> SeedPresentationsAsync(
        string sku,
        string? unitBarcode,
        params string[] barcodes
    )
    {
        var item = SeedItem(_tenantId, sku, $"Producto {sku}", "Producto para venta", unitBarcode);
        var levels = barcodes
            .Select((code, i) => ItemPackagingLevel.Create(item.Id, _tenantId, null, $"EMP{i}", i + 2,
                (i + 2) * 6m, "UNIT", code, null, false, false, false, _createdBy))
            .ToList();
        await using var db = CreateContext(_tenantId);
        db.Items.Add(item);
        foreach (var level in levels)
        {
            db.Set<ItemPackagingLevel>().Add(level);
            db.Entry(level).Property<Guid>("CompanyId").CurrentValue = _companyId;
        }
        await db.SaveChangesAsync();
        return levels.ToDictionary(l => l.Barcode!, l => l.Id);
    }

    private async Task<IReadOnlyList<InvoiceItemMatch>> SearchAsync(string query, int pageSize = 10)
    {
        await using var db = CreateContext(_tenantId);
        return await new InvoiceItemSearchRepository(db, new InventoryAvailabilityReader(db))
            .SearchAsync(_tenantId, _companyId, query, null, pageSize);
    }

    [Fact]
    public async Task C01_exact_presentation_barcode_is_literal_and_case_insensitive()
    {
        var levels = await SeedPresentationsAsync(
            "C01-EXACT", null, "CAJA-ab12", "PAQX50", "PAQ%50", "PAQ_50", @"PAQ\50", @"PAQ50\");

        foreach (var (barcode, id) in levels)
        foreach (var scanned in new[] { barcode, barcode.ToLowerInvariant(), barcode.ToUpperInvariant() })
            (await SearchAsync(scanned)).Should().ContainSingle(scanned)
                .Which.MatchedPackagingLevelId.Should().Be(id, scanned);
    }

    [Fact]
    public async Task C01_wildcards_never_identify_a_presentation()
    {
        await SeedPresentationsAsync("C01-WILD", null, "7860000000001");

        // "%" y "_" siguen encontrando el producto por la búsqueda parcial, sin presentación identificada.
        foreach (var query in new[] { "%", "_" })
            (await SearchAsync(query)).Should().ContainSingle(query)
                .Which.MatchedPackagingLevelId.Should().BeNull(query);
        foreach (var query in new[] { "78%", "786000000000_", "%0001" })
            (await SearchAsync(query)).Should().BeEmpty(query);
    }

    [Fact]
    public async Task C01_unit_barcode_lookalike_does_not_take_exact_priority()
    {
        // "C01-A" precede por nombre: solo la comparación literal deja primero al código leído.
        await SeedPresentationsAsync("C01-A", "UNI-X9");
        await SeedPresentationsAsync("C01-B", "UNI-_9");

        (await SearchAsync("UNI-_9", pageSize: 1)).Should().ContainSingle().Which.Sku.Should().Be("C01-B");
        (await SearchAsync("uni-x9")).Should().ContainSingle().Which.Sku.Should().Be("C01-A");
    }

    [Fact]
    public async Task C01_partial_search_is_preserved_and_selects_no_presentation()
    {
        await SeedPresentationsAsync("C01-PARTIAL", "UNI-987", "7860000000001");

        // Código de unidad, SKU, nombre, descripción y comodines de la búsqueda parcial.
        foreach (var query in new[] { "I-9", "1-PAR", "cto c01-p", "para ven", "C0%PAR" })
            (await SearchAsync(query)).Should().ContainSingle(query)
                .Which.MatchedPackagingLevelId.Should().BeNull(query);
        // Un código de presentación solo se encuentra completo.
        (await SearchAsync("78600000")).Should().BeEmpty();
    }

    private sealed class FixedCurrentTenant(Guid tenantId) : ICurrentTenant
    {
        public Guid TenantId { get; } = tenantId;
        public string? Slug => null;
    }

    private sealed class FixedCurrentCompany(Guid companyId) : ICurrentCompany
    {
        public Guid CompanyId => companyId;
        public bool IsAuthenticated => true;
        public bool HasCompanyContext => true;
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
