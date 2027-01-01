using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static ERP.API.Tests.Pricing.PresentationPricesHttpTests;

namespace ERP.API.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F3-B1 — alta atómica de un ítem con sus presentaciones, listas y precios sobre
/// PostgreSQL real: contrato, permisos, aislamiento, auditoría y rollback.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class CreateItemCommercialConfigurationHttpTests(PresentationPricesHttpTests.Fixture f)
    : IClassFixture<PresentationPricesHttpTests.Fixture>
{
    private const string Url = "/api/v1/items";

    private static readonly object Unit = new
    {
        key = "unidad", name = "Botella", level = 1, baseQuantity = 1m, uomCode = "UNIT", isBaseUnit = true, isSaleDefault = true,
    };
    private static readonly object Box = new
    {
        key = "caja", name = "Caja x12", level = 2, baseQuantity = 12m, uomCode = "CJ", isPurchaseDefault = true,
    };
    private static readonly object Pack = new { key = "pack", name = "Pack x6", level = 3, baseQuantity = 6m, uomCode = "PK" };

    [Fact]
    public async Task Alta_tradicional_conserva_su_contrato_y_su_permiso()
    {
        using var client = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate));

        var id = (await Data(await client.PostAsJsonAsync(Url, await BodyAsync()), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var level = (await LevelsAsync(id)).Should().ContainSingle().Subject;
        (level.Name, level.Level, level.BaseQuantity, level.IsBaseUnit, level.IsPurchaseDefault, level.IsSaleDefault)
            .Should().Be(("Unidad", 1, 1m, true, true, true));
        (await f.QueryAsync(db => db.PriceListItems.CountAsync(x => x.ItemId == id))).Should().Be(0);
        (await f.QueryAsync(db => db.PresentationPrices.CountAsync(x => x.ItemId == id))).Should().Be(0);
        (await ItemAuditsAsync(id)).Should().Equal("Created");
    }

    [Fact]
    public async Task Crea_presentaciones_listas_y_precios_en_una_operacion_auditada()
    {
        using var client = f.Client(await f.UserAsync(
            InventoryPermissions.ItemsCreate, InventoryPermissions.ItemsEdit, PricingPermissions.Create));

        var id = (await Data(await client.PostAsJsonAsync(Url, await BodyAsync(new
        {
            presentations = new[] { Unit, Box, Pack },
            priceListIds = new[] { f.List, f.OtherList },
            presentationPrices = new object[]
            {
                new { presentationKey = "caja", price = 20.15m },
                new { presentationKey = "caja", priceListId = f.List, price = 0m },
                new { presentationKey = "caja", priceListId = f.OtherList, price = 19m },
            },
        })), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        // La base enviada configura la automática: no hay dos.
        var levels = await LevelsAsync(id);
        levels.Select(l => (l.Name, l.Level, l.BaseQuantity, l.IsBaseUnit, l.IsPurchaseDefault, l.IsSaleDefault)).Should().Equal(
            ("Botella", 1, 1m, true, false, true), ("Caja x12", 2, 12m, false, true, false), ("Pack x6", 3, 6m, false, false, false));

        // Los precios quedan en la identidad definitiva; el pack no tiene precio independiente.
        var prices = await f.QueryAsync(db => db.PresentationPrices.Where(p => p.ItemId == id).ToListAsync());
        prices.Should().OnlyContain(p => p.PackagingLevelId == levels[1].Id && p.IsActive);
        prices.Select(p => (p.PriceListId, p.Price)).Should().BeEquivalentTo(
            new (Guid?, decimal)[] { (null, 20.15m), (f.List, 0m), (f.OtherList, 19m) });
        (await f.QueryAsync(db => db.PriceListItems.Where(x => x.ItemId == id && x.IsActive).Select(x => x.PriceListId).ToListAsync()))
            .Should().BeEquivalentTo([f.List, f.OtherList]);

        // Mismos eventos que las operaciones individuales.
        (await ItemAuditsAsync(id)).Should().Equal("Created");
        (await f.QueryAsync(db => db.PriceListItemAudits.CountAsync(a => a.ItemId == id))).Should().Be(2);
        (await f.QueryAsync(db => db.PresentationPriceAudits.Where(a => a.ItemId == id).Select(a => a.NewPrice).ToListAsync()))
            .Should().BeEquivalentTo([20.15m, 0m, 19m]);
    }

    [Fact]
    public async Task Sin_base_en_la_solicitud_se_conserva_la_automatica()
    {
        using var client = f.Client(f.Admin);

        var id = (await Data(await client.PostAsJsonAsync(Url, await BodyAsync(new { presentations = new[] { Box } })),
            HttpStatusCode.Created)).GetProperty("id").GetGuid();

        (await LevelsAsync(id)).Select(l => (l.Name, l.IsBaseUnit, l.IsPurchaseDefault, l.IsSaleDefault)).Should().Equal(
            ("Unidad", true, false, true), ("Caja x12", false, true, false));
    }

    [Fact]
    public async Task Un_servicio_admite_presentaciones_sin_base()
    {
        using var client = f.Client(f.Admin);

        var id = (await Data(await client.PostAsJsonAsync(Url, await BodyAsync(new
        {
            presentations = new[] { Box },
            presentationPrices = new[] { new { presentationKey = "caja", price = 5m } },
        }, nature: "Service")), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        (await LevelsAsync(id)).Should().ContainSingle().Which.IsBaseUnit.Should().BeFalse();
        (await f.QueryAsync(db => db.PresentationPrices.CountAsync(p => p.ItemId == id))).Should().Be(1);
    }

    [Fact]
    public async Task Las_configuraciones_invalidas_responden_422_sin_persistir()
    {
        using var client = f.Client(f.Admin);
        object Price(string key, decimal price, Guid? list = null) => new { presentationKey = key, priceListId = list, price };
        var invalid = new object[]
        {
            new { presentations = new object[] { Box, new { key = "caja", name = "Otra", level = 3, baseQuantity = 6m, uomCode = "PK" } } },
            new { presentations = new object[] { Box, new { key = "otra", name = "Otra", level = 3, baseQuantity = 12m, uomCode = "CJ" } } },
            new { presentations = new object[] { Box, new { key = "otra", name = "Otra", level = 2, baseQuantity = 6m, uomCode = "PK" } } },
            new { presentations = new object[] { Unit, new { key = "b2", name = "Otra", level = 2, baseQuantity = 1m, uomCode = "PK", isBaseUnit = true } } },
            new { presentations = new object[] { new { key = "x", name = "Choca con la base", level = 1, baseQuantity = 6m, uomCode = "PK" } } },
            new { presentations = new object[] { new { key = "x", name = "Factor", level = 2, baseQuantity = 0.3333333m, uomCode = "PK" } } },
            new { presentations = new object[] { new { key = "", name = "Sin key", level = 2, baseQuantity = 6m, uomCode = "PK" } } },
            new { presentations = new object?[] { null } },
            new { priceListIds = new[] { f.List, f.List } },
            new { priceListIds = new[] { Guid.NewGuid() } },
            new { presentations = new[] { Box }, presentationPrices = new[] { Price("caja", 1m), Price("caja", 2m) } },
            new { presentations = new[] { Box }, presentationPrices = new[] { Price("inexistente", 1m) } },
            new { presentationPrices = new[] { Price("caja", 1m) } },
            new { presentations = new[] { Unit }, presentationPrices = new[] { Price("unidad", 1m) } },
            new { presentations = new[] { Box }, presentationPrices = new[] { Price("caja", 1.001m) } },
            new { presentations = new[] { Box }, presentationPrices = new[] { Price("caja", -1m) } },
            new { presentations = new[] { Box }, priceListIds = new[] { f.List }, presentationPrices = new[] { Price("caja", 1m, f.OtherList) } },
        };
        var body = await BodyAsync();
        var before = await f.SnapshotAsync();
        foreach (var configuration in invalid)
        {
            body["commercialConfiguration"] = configuration;
            var response = await client.PostAsJsonAsync(Url, body);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity,
                $"{JsonSerializer.Serialize(configuration)} → {await response.Content.ReadAsStringAsync()}");
        }
        (await f.SnapshotAsync()).Should().Equal(before);
    }

    [Fact]
    public async Task El_alta_no_elude_los_permisos_de_las_operaciones_individuales()
    {
        var before = await f.SnapshotAsync();
        var general = new { presentations = new[] { Box }, presentationPrices = new[] { new { presentationKey = "caja", price = 5m } } };
        var listed = new
        {
            presentations = new[] { Box }, priceListIds = new[] { f.List },
            presentationPrices = new[] { new { presentationKey = "caja", priceListId = f.List, price = 5m } },
        };

        using (var creator = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate, PricingPermissions.Create)))
            await Fails(await creator.PostAsJsonAsync(Url, await BodyAsync(general)), HttpStatusCode.Forbidden, "FORBIDDEN");
        using (var editor = f.Client(await f.UserAsync(InventoryPermissions.ItemsEdit, PricingPermissions.Create)))
            (await editor.PostAsJsonAsync(Url, await BodyAsync(general))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var both = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate, InventoryPermissions.ItemsEdit));
        await Fails(await both.PostAsJsonAsync(Url, await BodyAsync(listed)), HttpStatusCode.Forbidden, "FORBIDDEN");
        (await f.SnapshotAsync()).Should().Equal(before);

        // Precio general: basta el permiso de Ítems, como en su endpoint.
        await Data(await both.PostAsJsonAsync(Url, await BodyAsync(general)), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Las_listas_de_otra_empresa_no_son_asignables()
    {
        using var other = f.Client(f.OtherAdmin, other: true);
        var body = await BodyAsync(new { presentations = new[] { Box }, priceListIds = new[] { f.List } });
        // Clasificación propia de la otra empresa: lo único ajeno de la solicitud es la lista.
        async Task<Guid> OwnAsync(string url, object catalog) =>
            (await Data(await other.PostAsJsonAsync(url, catalog), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        body["itemTypeId"] = await OwnAsync("/api/v1/item-types", new { code = "PP", name = "Precios" });
        body["brandId"] = await OwnAsync("/api/v1/catalog/brands", new { code = "PP", name = "Marca" });
        body["categoryNodeId"] = await OwnAsync("/api/v1/catalog/category-nodes", new { code = "PP", name = "Bebidas", level = "Category" });
        var before = await f.SnapshotAsync();

        var rejected = await other.PostAsJsonAsync(Url, body);
        rejected.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await rejected.Content.ReadAsStringAsync()).Should().Contain("listas de precios seleccionadas no existen");
        (await f.SnapshotAsync()).Should().Equal(before);

        // Lo que crea la otra empresa no es visible desde esta.
        body["commercialConfiguration"] = new { presentations = new[] { Box }, presentationPrices = new[] { new { presentationKey = "caja", price = 5m } } };
        var id = (await Data(await other.PostAsJsonAsync(Url, body), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await f.QueryAsync(db => db.PresentationPrices.CountAsync(p => p.ItemId == id))).Should().Be(0);
        using var client = f.Client(f.Admin);
        (await client.GetAsync($"{Url}/{id}/presentation-prices")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_fallo_de_la_base_al_guardar_el_ultimo_precio_revierte_todo()
    {
        const decimal poisoned = 66.66m;
        await f.QueryAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION f3b1_fail() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'fallo simulado'; END $$;
            CREATE TRIGGER f3b1_fail BEFORE INSERT ON presentation_prices FOR EACH ROW WHEN (NEW.price = 66.66) EXECUTE FUNCTION f3b1_fail();
            """));
        using var client = f.Client(f.Admin);
        object Configuration(decimal last) => new
        {
            presentations = new[] { Unit, Box, Pack }, priceListIds = new[] { f.List },
            presentationPrices = new[] { new { presentationKey = "caja", price = 5m }, new { presentationKey = "pack", price = last } },
        };
        var body = await BodyAsync(Configuration(poisoned));
        var before = await f.SnapshotAsync();

        (await client.PostAsJsonAsync(Url, body)).StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await f.SnapshotAsync()).Should().Equal(before);

        // Nada quedó ocupado: el mismo SKU y código de barras se crean sin el fallo.
        body["commercialConfiguration"] = Configuration(6m);
        await Data(await client.PostAsJsonAsync(Url, body), HttpStatusCode.Created);
    }

    private async Task<Dictionary<string, object?>> BodyAsync(object? configuration = null, string nature = "Product")
    {
        var (type, category, brand) = await f.CatalogAsync();
        var sku = $"F3B-{Guid.NewGuid():N}"[..16];
        var body = new Dictionary<string, object?>
        {
            ["sku"] = sku, ["shortName"] = sku, ["description"] = sku, ["itemTypeId"] = type, ["defaultUomCode"] = "UNIT",
            ["categoryNodeId"] = category, ["brandId"] = brand, ["nature"] = nature, ["baseSalePrice"] = 2m,
            ["barcodes"] = new[] { new { code = Ean13(), barcodeType = "EAN13", isPrimary = true } },
            ["saleVatCode"] = Fixture.VatCode, ["purchaseVatCode"] = Fixture.VatCode,
        };
        if (configuration is not null)
            body["commercialConfiguration"] = configuration;
        return body;
    }

    private Task<List<ERP.Domain.Modules.Items.Entities.ItemPackagingLevel>> LevelsAsync(Guid item) =>
        f.QueryAsync(async db => (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item))
            .PackagingLevels.OrderBy(l => l.Level).ToList());

    private Task<List<string>> ItemAuditsAsync(Guid item) =>
        f.QueryAsync(db => db.ItemAudits.Where(a => a.EntityId == item).OrderBy(a => a.OccurredAtUtc).Select(a => a.Action).ToListAsync());

    private static string Ean13()
    {
        var digits = string.Concat(Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)));
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return digits + (10 - sum % 10) % 10;
    }

    [Fact]
    public async Task El_nombre_persiste_integro_hasta_300_caracteres_al_crear_y_actualizar()
    {
        using var client = f.Client(f.Admin);
        foreach (var length in new[] { 50, 51, 300 })
        {
            var name = string.Concat(Enumerable.Repeat("Ñandú café ", 30))[..(length - 1)] + "Z";
            var body = await BodyAsync();
            (body["shortName"], body["description"]) = (name, name);
            var id = (await Data(await client.PostAsJsonAsync(Url, body), HttpStatusCode.Created)).GetProperty("id").GetGuid();
            await AssertNameAsync(id, name);

            var renamed = "Y" + name[1..];
            var update = await client.PutAsJsonAsync($"{Url}/{id}", UpdateBody(body, id, renamed));
            update.StatusCode.Should().Be(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
            await AssertNameAsync(id, renamed);

            var rejected = await client.PutAsJsonAsync($"{Url}/{id}", UpdateBody(body, id, new string('N', 301)));
            rejected.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            await AssertNameAsync(id, renamed);
        }

        var before = await f.SnapshotAsync();
        foreach (var invalid in new[] { new string('N', 301), "", "   " })
        {
            var body = await BodyAsync();
            body["shortName"] = invalid;
            (await client.PostAsJsonAsync(Url, body)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        }
        (await f.SnapshotAsync()).Should().Equal(before);

        async Task AssertNameAsync(Guid id, string expected)
        {
            (await f.QueryAsync(db => db.Items.Where(i => i.Id == id).Select(i => i.Code.ShortName).SingleAsync())).Should().Be(expected);
            (await Data(await client.GetAsync($"{Url}/{id}"), HttpStatusCode.OK)).GetProperty("shortName").GetString().Should().Be(expected);
        }

        static Dictionary<string, object?> UpdateBody(Dictionary<string, object?> created, Guid id, string name) => new(created)
        {
            ["id"] = id, ["shortName"] = name, ["description"] = "Descripción",
        };
    }
}
