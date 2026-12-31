using ERP.Application.Modules.InitialLoad.DTOs;
using ERP.Application.Modules.InitialLoad.Interfaces;
using ERP.Application.Modules.InitialLoad.Processors;
using ERP.Domain.Modules.InitialLoad.Entities;
using ERP.Domain.Modules.InitialLoad.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Enums;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ERP.Infrastructure.Tests.InitialLoad;

/// <summary>Códigos de marcas y categorías creadas automáticamente: Validate + Confirm reales.</summary>
public sealed partial class ConfirmItemsAtomicPostgreSqlTests
{
    // Mismo código derivado por espacio, apóstrofo y truncamiento a 20; "Existing" choca con el código previo
    // EXISTING de otra entrada; las variantes de mayúsculas reutilizan la entrada creada en el lote.
    private static readonly string[] CollidingNames =
    [
        "Van Camps", "Van Camp's", "VanCamps", "VAN CAMP'S",
        "Distribuidora Internacional Norte", "Distribuidora Internacional Sur", "Existing", "Única",
    ];

    private static readonly (string Name, string Code)[] ExpectedCatalog =
    [
        ("Van Camps", "VANCAMPS"), ("Van Camp's", "VANCAMPS-2"), ("VanCamps", "VANCAMPS-3"),
        ("Distribuidora Internacional Norte", "DISTRIBUIDORAINTERNA"),
        ("Distribuidora Internacional Sur", "DISTRIBUIDORAINTER-2"),
        ("Existing", "EXISTING-2"), ("Única", "ÚNICA"),
    ];

    private async Task<Guid> UploadedBatchAsync(params (string Sku, string Category, string Brand)[] items)
    {
        var rows = items.Select(i => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            [ItemImportColumns.Sku] = i.Sku, [ItemImportColumns.Name] = i.Sku,
            [ItemImportColumns.SaleVatCode] = "4", [ItemImportColumns.PurchaseVatCode] = "0",
            [ItemImportColumns.ItemTypeCode] = "Physical", [ItemImportColumns.UomCode] = "19",
            [ItemImportColumns.CategoryName] = i.Category, [ItemImportColumns.BrandName] = i.Brand,
            [ItemImportColumns.Barcode1] = "BC-" + i.Sku, [ItemImportColumns.BarcodeType1] = "Internal",
            [ItemImportColumns.AvailableOnPos] = "SI", [ItemImportColumns.Pvp] = "10",
        }).ToArray();
        Mock.Get(_services.GetRequiredService<IItemImportSheetReader>())
            .Setup(x => x.ReadAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ImportReadResult(rows));
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var batch = ImportBatch.Create(_tenant, _company, ImportType.Items, _user, autoCreateCatalogValues: true);
        batch.AttachFile("test.xlsx", "test.xlsx", 1, _user);
        batch.MarkUploaded(_user);
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync();
        return batch.Id;
    }

    [Fact]
    public async Task Colisiones_de_codigo_se_resuelven_con_sufijo_y_conservan_nombres()
    {
        var batch = await UploadedBatchAsync(CollidingNames.Select((n, i) => ("COL-" + i, n, n)).ToArray());
        var preview = await ValidateAsync(batch);
        preview.IsSuccess.Should().BeTrue(preview.Error);
        preview.Value!.IssueRows.Should().Be(0);

        var result = await ConfirmAsync(batch);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.ImportedRows.Should().Be(CollidingNames.Length);
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var brands = await db.Set<Brand>().Where(b => b.Id != _brand).ToListAsync();
        var categories = await db.Set<ItemCategoryNode>().Where(c => c.Id != _category).ToListAsync();
        brands.Select(b => (b.Name, b.Code)).Should().BeEquivalentTo(ExpectedCatalog);
        categories.Select(c => (c.Name, c.Code)).Should().BeEquivalentTo(ExpectedCatalog);
        var items = await db.Items.ToListAsync();
        for (var i = 0; i < CollidingNames.Length; i++)
        {
            var item = items.Single(x => x.Code.SKU == "COL-" + i);
            brands.Single(b => b.Id == item.BrandId).Name.Should().BeEquivalentTo(CollidingNames[i]);
            categories.Single(c => c.Id == item.CategoryNodeId).Name.Should().BeEquivalentTo(CollidingNames[i]);
        }
    }

    [Fact]
    public async Task Fallo_posterior_a_codigos_con_sufijo_revierte_el_lote_completo()
    {
        var batch = await UploadedBatchAsync(
            ("FIRST", "Van Camps", "Van Camps"), ("SECOND", "Van Camp's", "Van Camp's"), ("FAIL", "VanCamps", "VanCamps"));
        (await ValidateAsync(batch)).Value!.IssueRows.Should().Be(0);
        _failureSku = "FAIL";

        (await ConfirmAsync(batch)).IsSuccess.Should().BeFalse();

        _createdDuringConfirmation.Should().Be(2);
        await AssertRolledBackAsync(batch);
    }

    [Fact]
    public async Task Codigos_de_otro_tenant_no_generan_sufijo_ni_se_reutilizan()
    {
        var other = await UploadedBatchAsync(("OTHER", "Van Camps", "Van Camps"));
        await ValidateAsync(other);
        (await ConfirmAsync(other)).IsSuccess.Should().BeTrue();
        var otherTenant = _tenant;
        await InitializeAsync(); // segundo tenant y empresa
        _tenant.Should().NotBe(otherTenant);

        var batch = await UploadedBatchAsync(("OWN", "Van Camps", "Van Camps"));
        await ValidateAsync(batch);
        var result = await ConfirmAsync(batch);

        result.IsSuccess.Should().BeTrue(result.Error);
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var brands = await db.Set<Brand>().IgnoreQueryFilters().Where(b => b.Name == "Van Camps"
            && (b.TenantId == _tenant || b.TenantId == otherTenant)).ToListAsync();
        brands.Should().HaveCount(2).And.OnlyContain(b => b.Code == "VANCAMPS");
        (await db.Set<ItemCategoryNode>().SingleAsync(c => c.Name == "Van Camps")).Code.Should().Be("VANCAMPS");
    }

    [Theory]
    [InlineData("brand", "BRAND_INACTIVE")]
    [InlineData("category", "CATEGORY_INACTIVE")]
    public async Task Preview_bloquea_entrada_inactiva_que_confirm_rechazaria(string kind, string code)
    {
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            if (kind == "brand") (await db.Set<Brand>().SingleAsync(b => b.Id == _brand)).Disable(_user);
            else (await db.Set<ItemCategoryNode>().SingleAsync(c => c.Id == _category)).Disable(_user);
            await db.SaveChangesAsync();
        }
        var batch = await UploadedBatchAsync(("INACTIVE", "Existing Category", "Existing Brand"));

        (await ValidateAsync(batch)).Value!.IssueRows.Should().Be(1);

        await using var verify = _services.CreateAsyncScope();
        var issues = await verify.ServiceProvider.GetRequiredService<ErpDbContext>().ImportBatchIssues
            .Where(i => i.ImportBatchId == batch).ToListAsync();
        issues.Should().ContainSingle(i => i.Code == code && i.Severity == ImportSeverity.Error);
    }

    [Fact]
    public async Task Entrada_activa_prevalece_sobre_homonima_inactiva()
    {
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var brand = Brand.Create(_tenant, _company, "OLD", "existing brand", _user);
            brand.Disable(_user);
            var category = ItemCategoryNode.Create(_tenant, _company, "OLD", "existing category", CategoryNodeLevel.Category, _user);
            category.SetPath("/" + category.Id);
            category.Disable(_user);
            db.AddRange(brand, category);
            await db.SaveChangesAsync();
        }
        var batch = await UploadedBatchAsync(("REUSE", "EXISTING CATEGORY", "EXISTING BRAND"));
        (await ValidateAsync(batch)).Value!.IssueRows.Should().Be(0);

        var result = await ConfirmAsync(batch);

        result.IsSuccess.Should().BeTrue(result.Error);
        await using var verify = _services.CreateAsyncScope();
        var item = await verify.ServiceProvider.GetRequiredService<ErpDbContext>().Items.SingleAsync();
        (item.BrandId, item.CategoryNodeId).Should().Be((_brand, _category));
    }
}
