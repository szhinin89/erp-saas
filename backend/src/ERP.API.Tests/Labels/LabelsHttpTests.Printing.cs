using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ERP.Application.Modules.Labels;
using ERP.Domain.Access.Entities;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Labels;

/// <summary>LABELS-L3-C.2-A — API operativa de preparación y generación PDF sobre PostgreSQL real.</summary>
public sealed partial class LabelsHttpTests
{
    private const string Printing = "/api/v1/labels/printing/";
    /// <summary>Éxito esperado; si no, el cuerpo del envelope forma parte del fallo.</summary>
    private static async Task<HttpResponseMessage> Ok(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return response;
    }


    /// <summary>Concede permisos adicionales al perfil del usuario en la empresa indicada.</summary>
    private async Task Grant(Guid user, Guid companyId, params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var profile = await db.CompanyUserMemberships.IgnoreQueryFilters()
            .Where(m => m.IdentityUserId == user && m.CompanyId == companyId).Select(m => m.ProfileId).SingleAsync();
        foreach (var permission in permissions)
            db.AccessProfilePermissions.Add(AccessProfilePermission.Create(tenant, profile!.Value, permission, true, Guid.NewGuid()));
        await db.SaveChangesAsync();
    }

    private async Task<Guid> GeneratorIn(Guid companyId, Guid branchId, params string[] extra)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var user = await User(db, companyId, branchId, LabelsPermissions.Generate, Guid.NewGuid());
        if (extra.Length > 0) await Grant(user, companyId, extra);
        return user;
    }

    private async Task<Item> Product(Guid companyId, string sku, decimal price = 1.25m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var actor = Guid.NewGuid();
        var type = ItemTypeDefinition.Create(tenant, "L" + sku[..Math.Min(sku.Length, 8)], "Etiquetas " + sku, 0, actor);
        db.ItemTypes.Add(type);
        if (!await db.CompanyPrecisionPolicies.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == companyId))
            db.CompanyPrecisionPolicies.Add(ERP.Domain.Configuration.Entities.CompanyPrecisionPolicy.CreateStandardCommercial(tenant, companyId, actor));
        var item = Item.Create(tenant, sku, $"Nombre {sku}", sku, type.Id, "UNIT", ItemTaxConfig.Create("4", "4"),
            ItemSaleConfig.Create(), ItemStockConfig.Create(), actor, baseSalePrice: price, companyId: companyId);
        item.AddVariant([], sku, 0, actor).AddBarcode("5901234123457", "EAN13", tenant, actor, isPrimary: true);
        item.ReplacePackagingLevels([("Unidad", 1, 1m, "UNIT", null, null, true, true, true)], actor);
        db.Items.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    private string PrintDefinition(bool price, bool barcode = true)
    {
        using var scope = factory.Services.CreateScope();
        var font = scope.ServiceProvider.GetRequiredService<ILabelFontCatalog>().Families.First();
        var elements = new List<object>
        {
            new { id = Guid.NewGuid(), type = "Text", xMm = 0, yMm = 0, widthMm = 100, heightMm = 8, field = "product.name", fontFamily = font, fontSizePt = 8, alignment = "Left", bold = false, overflow = "Truncate" },
        };
        if (price)
            elements.Add(new { id = Guid.NewGuid(), type = "Text", xMm = 0, yMm = 9, widthMm = 100, heightMm = 8, field = "price.final", fontFamily = font, fontSizePt = 8, alignment = "Left", bold = true, overflow = "Reject" });
        if (barcode)
            elements.Add(new { id = Guid.NewGuid(), type = "Barcode", xMm = 0, yMm = 18, widthMm = 60, heightMm = 40, field = "barcode.value", showText = false });
        return JsonSerializer.Serialize(new { schemaVersion = 1, widthMm = 100, heightMm = 60, elements });
    }

    /// <summary>Plantilla publicada, formato activo y default Items creados por la API administrativa.</summary>
    private async Task<(Guid Template, Guid Version, Guid Paper, uint PaperRow)> Configure(string name, string definition, bool asDefault = true)
    {
        using var admin = Client(manager);
        var created = (await (await admin.PostAsJsonAsync("/api/v1/labels/templates", new { name, definitionJson = definition }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var id = created.GetProperty("id").GetGuid();
        var v = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/labels/templates/{id}/versions")).GetProperty("data")[0];
        var publish = await admin.PostAsJsonAsync($"/api/v1/labels/templates/{id}/changes", new { rowVersion = created.GetProperty("rowVersion").GetUInt32(),
            action = "Publish", versionId = v.GetProperty("id").GetGuid(), versionRowVersion = v.GetProperty("rowVersion").GetUInt32() });
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
        var paper = (await (await admin.PostAsJsonAsync("/api/v1/labels/paper-formats", new { name = "Rollo " + name, isRoll = true,
            widthMm = 100, heightMm = 60, leftMm = 0, topMm = 0, rightMm = 0, bottomMm = 0, columns = 1, rows = 1, gapXMm = 0, gapYMm = 0 }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var paperId = paper.GetProperty("id").GetGuid();
        if (asDefault)
        {
            var current = await admin.GetAsync("/api/v1/labels/defaults/Items");
            uint? row = current.StatusCode == HttpStatusCode.OK
                ? (await current.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("rowVersion").GetUInt32() : null;
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/labels/defaults/Items",
                new { templateId = id, paperFormatId = paperId, profileName = "Térmica", dpi = 203, rowVersion = row })).StatusCode);
        }
        return (id, v.GetProperty("id").GetGuid(), paperId, paper.GetProperty("rowVersion").GetUInt32());
    }

    private static object Request(Guid item, int copies = 2, string context = "Items", Guid? template = null, Guid? paper = null) => new
    {
        context, templateId = template, paperFormatId = paper,
        profileName = template is null ? null : "Láser", dpi = template is null ? (int?)null : 300,
        rows = new[] { new { selectionId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"), itemId = item, variantId = (Guid?)null, packagingLevelId = (Guid?)null, copies } },
    };

    private async Task<(int Labels, int Audits, int Items, DateTime? ItemUpdatedAt)> Snapshot(Guid itemId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var labels = await db.Set<LabelTemplate>().IgnoreQueryFilters().CountAsync() + await db.Set<LabelTemplateVersion>().IgnoreQueryFilters().CountAsync()
            + await db.Set<LabelPaperFormat>().IgnoreQueryFilters().CountAsync() + await db.Set<LabelContextDefault>().IgnoreQueryFilters().CountAsync();
        var item = await db.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == itemId);
        return (labels, await db.Set<LabelConfigurationAudit>().IgnoreQueryFilters().CountAsync(),
            await db.Items.IgnoreQueryFilters().CountAsync(), item.UpdatedAt);
    }

    [Fact]
    public async Task Printing_requires_generate_and_never_accepts_manage_alone()
    {
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Printing + "templates")).StatusCode);
        using var operational = Client(generator);
        Assert.Equal(HttpStatusCode.OK, (await operational.GetAsync(Printing + "templates")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await operational.GetAsync(Printing + "paper-formats")).StatusCode);
        using var admin = Client(manager);
        foreach (var path in new[] { "templates", "paper-formats", "defaults/Items" })
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Printing + path)).StatusCode);
        foreach (var path in new[] { "prepare", "generate" })
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(Printing + path, new { })).StatusCode);
    }

    [Fact]
    public async Task Operational_queries_expose_only_published_active_configuration_of_the_operating_company()
    {
        var published = await Configure("Operativa", PrintDefinition(price: false));
        var inactive = await Configure("Inactiva", PrintDefinition(price: false), asDefault: false);
        using var admin = Client(manager);
        var draftOnly = await admin.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Solo borrador", definitionJson = PrintDefinition(price: false) });
        Assert.Equal(HttpStatusCode.Created, draftOnly.StatusCode);
        var inactiveTemplate = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/labels/templates")).GetProperty("data").EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() == inactive.Template);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/labels/templates/{inactive.Template}/changes",
            new { rowVersion = inactiveTemplate.GetProperty("rowVersion").GetUInt32(), action = "Deactivate" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/labels/paper-formats/{inactive.Paper}/active",
            new { rowVersion = inactive.PaperRow, active = false })).StatusCode);

        using var client = Client(generator);
        var templates = (await client.GetFromJsonAsync<JsonElement>(Printing + "templates?skip=0&take=200")).GetProperty("data");
        var only = Assert.Single(templates.EnumerateArray());
        Assert.Equal(published.Template, only.GetProperty("id").GetGuid());
        Assert.Equal(published.Version, only.GetProperty("versionId").GetGuid());
        Assert.False(only.TryGetProperty("definitionJson", out _));
        var papers = (await client.GetFromJsonAsync<JsonElement>(Printing + "paper-formats")).GetProperty("data");
        Assert.Equal(published.Paper, Assert.Single(papers.EnumerateArray()).GetProperty("id").GetGuid());
        var defaults = (await client.GetFromJsonAsync<JsonElement>(Printing + "defaults/Items")).GetProperty("data");
        Assert.True(defaults.GetProperty("isValid").GetBoolean());
        Assert.Equal(published.Version, defaults.GetProperty("templateVersionId").GetGuid());
        Assert.False(defaults.TryGetProperty("rowVersion", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Printing + "defaults/Central")).StatusCode);
        var purchases = await client.GetAsync(Printing + "defaults/Purchases");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, purchases.StatusCode);
        Assert.Equal("application/json", purchases.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.GetAsync(Printing + "templates?take=0")).StatusCode);

        // Otra empresa del mismo tenant no ve la configuración ni puede usarla por referencia.
        var foreign = await GeneratorIn(otherCompany, otherBranch, InventoryPermissions.ItemsView);
        using var other = Client(foreign, other: true);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>(Printing + "templates")).GetProperty("data").EnumerateArray());
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>(Printing + "paper-formats")).GetProperty("data").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(Printing + "defaults/Items")).StatusCode);
        var item = await Product(company, "ISO-1");
        var stolen = await other.PostAsJsonAsync(Printing + "prepare", Request(item.Id, template: published.Template, paper: published.Paper));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stolen.StatusCode);
    }

    [Fact]
    public async Task Prepare_and_generate_deliver_a_real_pdf_with_documented_headers_and_no_writes()
    {
        var seller = await GeneratorIn(company, branch, InventoryPermissions.ItemsView, PricingPermissions.View);
        await Configure("Precio", PrintDefinition(price: true));
        var item = await Product(company, "PDF-1");
        var before = await Snapshot(item.Id);
        using var client = Client(seller);

        var prepared = await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id, copies: 3));
        Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        var data = (await prepared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(3, data.GetProperty("labelCount").GetInt32());
        Assert.Equal(3, data.GetProperty("pageCount").GetInt32());
        Assert.Equal("Default", data.GetProperty("configuration").GetProperty("templateSource").GetString());
        var row = Assert.Single(data.GetProperty("rows").EnumerateArray());
        Assert.Equal(3, row.GetProperty("copies").GetInt32());
        Assert.Equal("5901234123457", row.GetProperty("data").GetProperty("barcodeValue").GetString());
        Assert.True(row.GetProperty("data").GetProperty("finalPrice").GetDecimal() > 0);
        Assert.EndsWith("Z", data.GetProperty("resolvedAtUtc").GetString());
        var fingerprint = data.GetProperty("fingerprint").GetString()!;
        Assert.Matches("^[0-9a-f]{64}$", fingerprint);

        using var response = await client.PostAsJsonAsync(Printing + "generate", new { fingerprint, request = Request(item.Id, copies: 3) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(await response.Content.ReadAsByteArrayAsync()));
        Assert.Equal("3", response.Headers.GetValues("X-Label-Count").Single());
        Assert.Equal("3", response.Headers.GetValues("X-Label-Pages").Single());
        Assert.Equal("0", response.Headers.GetValues("X-Label-Notice-Count").Single());
        Assert.EndsWith("Z", response.Headers.GetValues("X-Label-Resolved-At").Single());
        var exposed = response.Headers.GetValues("Access-Control-Expose-Headers").Single();
        foreach (var header in new[] { "X-Label-Count", "X-Label-Pages", "X-Label-Resolved-At", "X-Label-Notice-Count" })
            Assert.Contains(header, exposed);
        Assert.Equal(before, await Snapshot(item.Id));
    }

    [Fact]
    public async Task Generate_rejects_material_changes_with_official_409_and_errors_stay_json()
    {
        var seller = await GeneratorIn(company, branch, InventoryPermissions.ItemsView, PricingPermissions.View);
        var config = await Configure("Cambios", PrintDefinition(price: true));
        var item = await Product(company, "STALE-1");
        using var client = Client(seller);
        async Task<string> Prepare() => (await (await Ok(await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id))))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("fingerprint").GetString()!;
        async Task Stale(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal("LABEL_PREPARATION_STALE", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }

        var fingerprint = await Prepare();
        await Stale(await client.PostAsJsonAsync(Printing + "generate", new { fingerprint, request = Request(item.Id, copies: 3) }));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var tracked = await db.Items.IgnoreQueryFilters().SingleAsync(i => i.Id == item.Id);
            tracked.UpdateBaseSalePrice(9.99m, Guid.NewGuid());
            await db.SaveChangesAsync();
        }
        await Stale(await client.PostAsJsonAsync(Printing + "generate", new { fingerprint, request = Request(item.Id) }));

        fingerprint = await Prepare();
        // Client() fija el usuario de la factoría: el administrador opera y luego se restablece el vendedor.
        using (var admin = Client(manager))
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/labels/paper-formats/{config.Paper}", new { rowVersion = config.PaperRow,
                definition = new { name = "Rollo Cambios", isRoll = true, widthMm = 102, heightMm = 60, leftMm = 1, topMm = 0, rightMm = 1, bottomMm = 0, columns = 1, rows = 1, gapXMm = 0, gapYMm = 0 } })).StatusCode);
        Client(seller).Dispose();
        await Stale(await client.PostAsJsonAsync(Printing + "generate", new { fingerprint, request = Request(item.Id) }));

        fingerprint = await Prepare();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Printing + "generate", new { fingerprint, request = Request(item.Id) })).StatusCode);
        var invalid = await client.PostAsJsonAsync(Printing + "generate", new { fingerprint = "xyz", request = Request(item.Id) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Equal("application/json", invalid.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Commercial_permissions_are_required_conditionally_and_rechecked_on_generate()
    {
        var item = await Product(company, "PERM-1");
        var withoutPrice = await Configure("Sin precio", PrintDefinition(price: false), asDefault: false);
        var withPrice = await Configure("Con precio", PrintDefinition(price: true), asDefault: false);
        using (var only = Client(generator))
        {
            var denied = await only.PostAsJsonAsync(Printing + "prepare", Request(item.Id, template: withoutPrice.Template, paper: withoutPrice.Paper));
            Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, await denied.Content.ReadAsStringAsync());
        }

        var viewer = await GeneratorIn(company, branch, InventoryPermissions.ItemsView);
        using var client = Client(viewer);
        var plain = await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id, template: withoutPrice.Template, paper: withoutPrice.Paper));
        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        var priced = await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id, template: withPrice.Template, paper: withPrice.Paper));
        Assert.Equal(HttpStatusCode.Forbidden, priced.StatusCode);
        Assert.Equal("application/json", priced.Content.Headers.ContentType!.MediaType);
        var generated = await client.PostAsJsonAsync(Printing + "generate", new { fingerprint = new string('a', 64),
            request = Request(item.Id, template: withPrice.Template, paper: withPrice.Paper) });
        Assert.Equal(HttpStatusCode.Forbidden, generated.StatusCode);
    }
}
