using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;
using static ERP.API.Tests.Pricing.PresentationPricesHttpTests;

namespace ERP.API.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F3-B2-C03 — precio general de varias presentaciones en una consulta (guardadas y en
/// borrador) y rentabilidad con precio cero o sin costo.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class GeneralPresentationPricesHttpTests(Fixture f) : IClassFixture<Fixture>
{
    private const string Preview = "/api/v1/items/general-presentation-prices-preview";
    private const string SimulationPreview = "/api/v1/items/pricing-simulation-preview";

    private static string Url(Product item) => $"/api/v1/items/{item.Id}/general-presentation-prices";
    private static string Simulation(Product item) => $"/api/v1/items/{item.Id}/pricing-simulation";
    private static string Prices(Product item) => $"/api/v1/items/{item.Id}/presentation-prices";

    private static Guid[] Levels(Product item) => [item.Unit, item.Box, item.Big, item.Plain];

    private static (decimal Price, string Origin, decimal Factor) Of(JsonElement prices, string key)
    {
        var row = prices.EnumerateArray().Single(p => p.GetProperty("key").GetString() == key);
        return (row.GetProperty("netPrice").GetDecimal(), row.GetProperty("origin").GetString()!, row.GetProperty("conversionFactor").GetDecimal());
    }

    /// <summary>Fila sin lista de la simulación individual.</summary>
    private static async Task<(decimal, string, decimal)> IndividualAsync(HttpClient client, string url, decimal? basePrice, object presentation)
    {
        var rows = await Data(await client.PostAsJsonAsync(url, new { baseSalePrice = basePrice, presentation }));
        var row = rows.EnumerateArray().Single(r => r.GetProperty("priceListId").ValueKind == JsonValueKind.Null).GetProperty("presentation");
        return (row.GetProperty("normal").GetProperty("netPrice").GetDecimal(), row.GetProperty("origin").GetString()!, row.GetProperty("conversionFactor").GetDecimal());
    }

    [Fact]
    public async Task El_lote_guardado_equivale_a_la_consulta_individual_sin_persistir()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        // Propio, cero válido y desactivado; el precio de lista nunca es el general.
        await Data(await client.PostAsJsonAsync(Prices(item), new { packagingLevelId = item.Box, price = 20.15m }), HttpStatusCode.Created);
        await Data(await client.PostAsJsonAsync(Prices(item), new { packagingLevelId = item.Box, priceListId = f.List, price = 3m }), HttpStatusCode.Created);
        await Data(await client.PostAsJsonAsync(Prices(item), new { packagingLevelId = item.Big, price = 0m }), HttpStatusCode.Created);
        var off = await Data(await client.PostAsJsonAsync(Prices(item), new { packagingLevelId = item.Plain, price = 99m }), HttpStatusCode.Created);
        await Data(await client.PatchAsJsonAsync($"{Prices(item)}/{off.GetProperty("id").GetGuid()}", new { isActive = false, rowVersion = off.GetProperty("rowVersion").GetUInt32() }));
        var before = await f.SnapshotAsync();

        foreach (var basePrice in new decimal?[] { null, 3.33m, 0m })
        {
            var batch = await Data(await client.PostAsJsonAsync(Url(item), new { baseSalePrice = basePrice, packagingLevelIds = Levels(item) }));
            batch.GetArrayLength().Should().Be(4);
            foreach (var level in Levels(item))
                Of(batch, level.ToString()).Should().Be(
                    await IndividualAsync(client, Simulation(item), basePrice, new { packagingLevelId = level }), $"{level} / {basePrice}");
        }

        var saved = await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelIds = Levels(item) }));
        Of(saved, item.Unit.ToString()).Should().Be((2m, "ProportionalBasePrice", 1m));
        Of(saved, item.Box.ToString()).Should().Be((20.15m, "GeneralPresentationPrice", 12m));
        Of(saved, item.Big.ToString()).Should().Be((0m, "GeneralPresentationPrice", 60m));
        Of(saved, item.Plain.ToString()).Should().Be((12m, "ProportionalBasePrice", 6m));
        (await f.SnapshotAsync()).Should().Equal(before);
    }

    [Fact]
    public async Task El_lote_en_borrador_equivale_a_la_simulacion_individual_y_distingue_claves_con_igual_factor()
    {
        using var client = f.Client(f.Admin);
        var drafts = new (string Key, decimal Factor, decimal? Price)[] { ("base", 1m, null), ("a", 6m, null), ("b", 6m, 7.5m), ("c", 0.333333m, null), ("d", 24m, 0m) };

        var batch = await Data(await client.PostAsJsonAsync(Preview, new
        {
            baseSalePrice = 1.55m,
            presentations = drafts.Select(d => new { key = d.Key, conversionFactor = d.Factor, generalPrice = d.Price }),
        }));

        batch.EnumerateArray().Select(p => p.GetProperty("key").GetString()).Should().Equal(drafts.Select(d => d.Key));
        foreach (var d in drafts)
            Of(batch, d.Key).Should().Be(await IndividualAsync(client, SimulationPreview, 1.55m, new
            {
                conversionFactor = d.Factor,
                generalPrice = d.Price is null ? null : new { price = d.Price },
                taxes = new { vatCode = Fixture.VatCode },
            }), d.Key);
        (Of(batch, "a").Price, Of(batch, "b").Price, Of(batch, "d").Price).Should().Be((9.3m, 7.5m, 0m));
    }

    [Fact]
    public async Task Exige_permisos_de_items_y_no_revela_datos_de_otra_empresa()
    {
        var item = await f.ItemAsync();
        var foreign = await f.ItemAsync();
        var body = new { packagingLevelIds = Levels(item) };
        var draft = new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 6m } } };

        using (var anonymous = f.Anonymous())
            (await anonymous.PostAsJsonAsync(Url(item), body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using (var viewer = f.Client(await f.UserAsync(InventoryPermissions.ItemsView)))
        {
            (await Data(await viewer.PostAsJsonAsync(Url(item), body))).GetArrayLength().Should().Be(4, "el precio general no exige pricing.view");
            (await viewer.PostAsJsonAsync(Preview, draft)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        using (var creator = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate)))
        {
            Of(await Data(await creator.PostAsJsonAsync(Preview, draft)), "a").Price.Should().Be(6m);
            (await creator.PostAsJsonAsync(Url(item), body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        using (var admin = f.Client(f.Admin))
            (await admin.PostAsJsonAsync(Url(item), new { packagingLevelIds = new[] { item.Box, foreign.Box } }))
                .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "la presentación es de otro ítem");
        using var stranger = f.Client(f.OtherAdmin, other: true);
        await Fails(await stranger.PostAsJsonAsync(Url(item), body), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Las_solicitudes_invalidas_responden_422()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        foreach (var (url, body) in new (string, object)[]
        {
            (Url(item), new { }),
            (Url(item), new { packagingLevelIds = Array.Empty<Guid>() }),
            (Url(item), new { packagingLevelIds = new[] { item.Box }, baseSalePrice = -1m }),
            (Preview, new { baseSalePrice = 1m }),
            (Preview, new { baseSalePrice = -1m, presentations = new[] { new { key = "a", conversionFactor = 6m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new object?[] { null } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = " ", conversionFactor = 6m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 6m }, new { key = "a", conversionFactor = 7m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 0m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 0.3333333m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 6m, generalPrice = -1m } } }),
            (Preview, new { baseSalePrice = 1m, presentations = new[] { new { key = "a", conversionFactor = 6m, generalPrice = 1.001m } } }),
        })
        {
            var response = await client.PostAsJsonAsync(url, body);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity,
                $"{url} {JsonSerializer.Serialize(body)} → {await response.Content.ReadAsStringAsync()}");
        }
    }

    [Fact]
    public async Task La_rentabilidad_con_precio_cero_es_el_costo_en_negativo_y_sin_costo_no_se_informa()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);

        async Task<(decimal? Cost, decimal? Amount, decimal? Percent, string? Status)> SaleAsync(decimal price)
        {
            var rows = await Data(await client.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box, generalPrice = new { price } } }));
            var sale = rows.EnumerateArray().First(r => r.GetProperty("priceListId").ValueKind == JsonValueKind.Null).GetProperty("presentation").GetProperty("normal");
            decimal? Value(string name) => sale.GetProperty(name).ValueKind == JsonValueKind.Null ? null : sale.GetProperty(name).GetDecimal();
            return (Value("cost"), Value("marginAmount"), Value("marginPercent"), sale.GetProperty("marginStatus").GetString());
        }

        (await SaleAsync(30m)).Should().Be((null, null, null, null), "sin existencias no hay costo disponible");
        await f.StockAsync(item.Id, quantity: 100m, unitCost: 1.25m);
        (await SaleAsync(0m)).Should().Be((15m, -15m, null, "NEGATIVO"));
        (await SaleAsync(30m)).Should().Be((15m, 15m, 50m, "SALUDABLE"));
    }
}
