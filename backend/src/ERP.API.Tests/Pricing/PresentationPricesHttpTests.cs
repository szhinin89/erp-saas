using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Domain.Access.Entities;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Enums;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F3-A — contrato HTTP de los precios por presentación (permisos, errores,
/// aislamiento) y simulación comercial con los servicios reales de precio, impuestos y costo.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PresentationPricesHttpTests(PresentationPricesHttpTests.Fixture f)
    : IClassFixture<PresentationPricesHttpTests.Fixture>
{
    private const string IceSpecific = "3011";
    private const string Irbpnr = "5001";

    // ── Administración ────────────────────────────────────────────────────

    [Fact]
    public async Task Ciclo_por_HTTP_devuelve_identidad_estado_version_y_auditoria()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);

        var created = await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 0m }), HttpStatusCode.Created);
        created.GetProperty("priceListId").ValueKind.Should().Be(JsonValueKind.Null);
        (created.GetProperty("price").GetDecimal(), created.GetProperty("isActive").GetBoolean()).Should().Be((0m, true));
        created.GetProperty("itemId").GetGuid().Should().Be(item.Id);
        created.GetProperty("createdAt").GetString().Should().NotBeNullOrEmpty();
        var id = created.GetProperty("id").GetGuid();

        var updated = await Data(await client.PutAsJsonAsync(Url(item, id), new { price = 20.15m, rowVersion = Version(created) }));
        var stale = await client.PutAsJsonAsync(Url(item, id), new { price = 1m, rowVersion = Version(created) });
        await Fails(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        var disabled = await Data(await client.PatchAsJsonAsync(Url(item, id), new { isActive = false, rowVersion = Version(updated) }));
        await Fails(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 1m }), HttpStatusCode.Conflict, "UNIQUE_VIOLATION");
        var listed = await Data(await client.GetAsync(Url(item)));
        listed.EnumerateArray().Single().GetProperty("isActive").GetBoolean().Should().BeFalse();
        var enabled = await Data(await client.PatchAsJsonAsync(Url(item, id), new { isActive = true, rowVersion = Version(disabled) }));
        enabled.GetProperty("price").GetDecimal().Should().Be(20.15m);
        await Fails(await client.PatchAsJsonAsync(Url(item, id), new { isActive = true, rowVersion = Version(enabled) }),
            HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE_VIOLATION");
    }

    [Fact]
    public async Task Las_solicitudes_invalidas_responden_422_sin_persistir()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        foreach (var body in new object[]
        {
            new { packagingLevelId = item.Box, price = -1m },
            new { packagingLevelId = item.Box, price = 1.001m },
            new { packagingLevelId = item.Box, price = 1_000_000_000_000m },
            new { packagingLevelId = item.Unit, price = 1m },
            new { packagingLevelId = Guid.NewGuid(), price = 1m },
            new { packagingLevelId = item.Box },
            new { price = 1m },
            new { packagingLevelId = item.Box, priceListId = f.UnassignedList, price = 1m },
            new { packagingLevelId = item.Box, priceListId = Guid.Empty, price = 1m },
        })
            (await client.PostAsJsonAsync(Url(item), body)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, JsonSerializer.Serialize(body));
        var created = await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 1m }), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        foreach (var missingVersion in new[]
        {
            await client.PutAsJsonAsync(Url(item, id), new { price = 2m }),
            await client.PatchAsJsonAsync(Url(item, id), new { isActive = false }),
            await client.PatchAsJsonAsync(Url(item, id), new { rowVersion = Version(created) }),
        })
            missingVersion.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await Fails(await client.PutAsJsonAsync(Url(item, Guid.NewGuid()), new { price = 2m, rowVersion = 1u }), HttpStatusCode.NotFound, "NOT_FOUND");
        (await Data(await client.GetAsync(Url(item)))).EnumerateArray().Single().GetProperty("price").GetDecimal().Should().Be(1m);
    }

    [Fact]
    public async Task Los_permisos_de_items_no_bastan_para_los_precios_de_listas()
    {
        var item = await f.ItemAsync();
        using (var anonymous = f.Anonymous())
            (await anonymous.GetAsync(Url(item))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using (var pricingOnly = f.Client(await f.UserAsync(PricingPermissions.View, PricingPermissions.Create, PricingPermissions.Update, PricingPermissions.Delete)))
        {
            (await pricingOnly.GetAsync(Url(item))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await pricingOnly.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 1m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        using (var viewer = f.Client(await f.UserAsync(InventoryPermissions.ItemsView)))
        {
            (await viewer.GetAsync(Url(item))).StatusCode.Should().Be(HttpStatusCode.OK);
            (await viewer.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 1m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        JsonElement general, listed;
        using (var admin = f.Client(f.Admin))
            listed = await Data(await admin.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, priceListId = f.List, price = 9m }), HttpStatusCode.Created);
        var listedUrl = Url(item, listed.GetProperty("id").GetGuid());
        using (var editor = f.Client(await f.UserAsync(InventoryPermissions.ItemsView, InventoryPermissions.ItemsEdit)))
        {
            general = await Data(await editor.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 10m }), HttpStatusCode.Created);
            await Data(await editor.PutAsJsonAsync(Url(item, general.GetProperty("id").GetGuid()), new { price = 11m, rowVersion = Version(general) }));
            await Fails(await editor.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Big, priceListId = f.List, price = 9m }), HttpStatusCode.Forbidden, "FORBIDDEN");
            await Fails(await editor.PutAsJsonAsync(listedUrl, new { price = 1m, rowVersion = Version(listed) }), HttpStatusCode.Forbidden, "FORBIDDEN");
            await Fails(await editor.PatchAsJsonAsync(listedUrl, new { isActive = false, rowVersion = Version(listed) }), HttpStatusCode.Forbidden, "FORBIDDEN");
            (await Data(await editor.GetAsync(Url(item)))).EnumerateArray().Should().ContainSingle()
                .Which.GetProperty("priceListId").ValueKind.Should().Be(JsonValueKind.Null, "los precios de listas requieren pricing.view");
        }
        using var pricer = f.Client(await f.UserAsync(InventoryPermissions.ItemsView, InventoryPermissions.ItemsEdit, PricingPermissions.View, PricingPermissions.Update));
        var changed = await Data(await pricer.PutAsJsonAsync(listedUrl, new { price = 8m, rowVersion = Version(listed) }));
        await Fails(await pricer.PatchAsJsonAsync(listedUrl, new { isActive = false, rowVersion = Version(changed) }), HttpStatusCode.Forbidden, "FORBIDDEN");
        (await Data(await pricer.GetAsync(Url(item)))).GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Otra_empresa_recibe_404_sin_revelar_el_precio()
    {
        var item = await f.ItemAsync();
        JsonElement price;
        using (var admin = f.Client(f.Admin))
            price = await Data(await admin.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 5m }), HttpStatusCode.Created);
        var url = Url(item, price.GetProperty("id").GetGuid());
        using var stranger = f.Client(f.OtherAdmin, other: true);
        foreach (var response in new[]
        {
            await stranger.GetAsync(Url(item)),
            await stranger.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 1m }),
            await stranger.PutAsJsonAsync(url, new { price = 1m, rowVersion = Version(price) }),
            await stranger.PatchAsJsonAsync(url, new { isActive = false, rowVersion = Version(price) }),
            await stranger.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box } }),
        })
            await Fails(response, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ── Simulación ────────────────────────────────────────────────────────

    [Fact]
    public async Task Sin_presentacion_la_simulacion_conserva_su_contrato_anterior()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 5m }), HttpStatusCode.Created);

        var rows = await Data(await client.PostAsJsonAsync(Simulation(item), new { baseSalePrice = 3m }));

        rows.EnumerateArray().Should().OnlyContain(r => r.GetProperty("priceListId").ValueKind == JsonValueKind.String
            && r.GetProperty("presentation").ValueKind == JsonValueKind.Null);
        Row(rows, f.List).GetProperty("netPrice").GetDecimal().Should().Be(2.7m, "lista −10 % sobre el precio por unidad base");
        Row(rows, f.UnassignedList).GetProperty("netPrice").GetDecimal().Should().Be(3m);
    }

    [Fact]
    public async Task La_simulacion_coincide_con_la_resolucion_de_F2_en_cada_lista_y_presentacion()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        foreach (var (level, list, price) in new[] { (item.Box, (Guid?)null, 20m), (item.Box, f.List, 18m), (item.Big, null, 100m) })
            await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = level, priceListId = list, price }), HttpStatusCode.Created);

        foreach (var level in new Guid?[] { null, item.Unit, item.Box, item.Big, item.Plain })
        {
            var rows = await Data(await client.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = level } }));
            foreach (var list in new Guid?[] { null, f.List, f.OtherList, f.UnassignedList })
            {
                // Una lista inexistente resuelve como «sin lista».
                var expected = await f.ResolveAsync(new(item.Id, level), list ?? Guid.NewGuid());
                var actual = Row(rows, list).GetProperty("presentation");
                (Net(actual), actual.GetProperty("origin").GetString(), actual.GetProperty("conversionFactor").GetDecimal(),
                    actual.GetProperty("ruleDescription").GetString(), Nullable(actual, "generalPresentationPrice"))
                    .Should().Be((expected.NetPresentationPrice, expected.Origin.ToString(), expected.ConversionFactor,
                        expected.RuleDescription, expected.GeneralPresentationPrice), $"{level} / {list}");
            }
        }
    }

    [Fact]
    public async Task Los_valores_temporales_reemplazan_a_los_guardados_sin_persistir_nada()
    {
        var item = await f.ItemAsync();
        using var client = f.Client(f.Admin);
        await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, price = 20m }), HttpStatusCode.Created);
        await Data(await client.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, priceListId = f.List, price = 18m }), HttpStatusCode.Created);
        var before = await f.SnapshotAsync();

        async Task<JsonElement> Simulate(object presentation, decimal? basePrice = null) =>
            await Data(await client.PostAsJsonAsync(Simulation(item), new { baseSalePrice = basePrice, presentation }));

        var edited = await Simulate(new { packagingLevelId = item.Box, generalPrice = new { price = 30m }, listPrices = new[] { new { priceListId = f.OtherList, price = 25m } } });
        Net(Row(edited, null)).Should().Be(30m);
        Net(Row(edited, f.List)).Should().Be(18m, "la lista conserva su precio guardado");
        Net(Row(edited, f.OtherList)).Should().Be(25m);
        Net(Row(edited, f.UnassignedList)).Should().Be(30m);

        var removed = await Simulate(new { packagingLevelId = item.Box, generalPrice = new { price = (decimal?)null }, listPrices = new[] { new { priceListId = f.List, price = (decimal?)null } } }, 2m);
        Net(Row(removed, null)).Should().Be(24m, "12 × 2 al no haber precio general");
        Net(Row(removed, f.List)).Should().Be(21.6m, "regla de la lista −10 %");

        var zero = await Simulate(new { packagingLevelId = item.Box, generalPrice = new { price = 0m } });
        Net(Row(zero, null)).Should().Be(0m);
        Row(zero, null).GetProperty("presentation").GetProperty("origin").GetString().Should().Be("GeneralPresentationPrice");

        var factor = await Simulate(new { packagingLevelId = item.Plain, conversionFactor = 0.333333m }, 3m);
        Net(Row(factor, null)).Should().Be(1m);
        (await f.SnapshotAsync()).Should().Equal(before);
    }

    [Fact]
    public async Task Impuestos_total_costo_y_rentabilidad_son_los_oficiales_de_la_presentacion_completa()
    {
        await f.ResponsibleForSpecialTaxesAsync(IceSpecific, 0.1875m);
        var item = await f.ItemAsync(maxDiscount: 10m, configure: i => i.ReplaceSpecialTaxConfigurations([("3", IceSpecific), ("5", Irbpnr)], Guid.NewGuid()));
        await f.StockAsync(item.Id, quantity: 100m, unitCost: 1.25m);
        using var client = f.Client(f.Admin);

        var rows = await Data(await client.PostAsJsonAsync(Simulation(item), new
        {
            presentation = new { packagingLevelId = item.Box, generalPrice = new { price = 30m }, discountPercent = 10m },
        }));

        var presentation = Row(rows, null).GetProperty("presentation");
        var normal = presentation.GetProperty("normal");
        var expected = await f.QuoteAsync(item.Id, item.Box, 30m, 0m);
        Amounts(normal).Should().Be(expected);
        // ICE específico: 12 unidades base × 0.1875 = 2.25 (no 0.19 por caja).
        normal.GetProperty("iceAmount").GetDecimal().Should().Be(2.25m);
        normal.GetProperty("irbpnrAmount").GetDecimal().Should().BeGreaterThan(0m);
        (normal.GetProperty("cost").GetDecimal(), normal.GetProperty("marginAmount").GetDecimal()).Should().Be((15m, 15m));

        var discounted = presentation.GetProperty("discounted");
        Amounts(discounted).Should().Be(await f.QuoteAsync(item.Id, item.Box, 30m, 10m));
        (discounted.GetProperty("discountPercent").GetDecimal(), discounted.GetProperty("netPrice").GetDecimal(), discounted.GetProperty("marginAmount").GetDecimal())
            .Should().Be((10m, 27m, 12m));

        // Los impuestos en edición sustituyen a los del ítem.
        var edited = Row(await Data(await client.PostAsJsonAsync(Simulation(item), new
        {
            presentation = new { packagingLevelId = item.Box, generalPrice = new { price = 30m }, taxes = new { vatCode = Fixture.VatCode } },
        })), null).GetProperty("presentation");
        (edited.GetProperty("normal").GetProperty("iceAmount").GetDecimal(), edited.GetProperty("normal").GetProperty("total").GetDecimal())
            .Should().Be((0m, 34.5m));
        edited.GetProperty("discounted").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Sin_item_guardado_se_simula_con_factor_precio_e_impuestos_en_edicion()
    {
        using var client = f.Client(f.Admin);
        const string url = "/api/v1/items/pricing-simulation-preview";

        var rows = await Data(await client.PostAsJsonAsync(url, new
        {
            baseSalePrice = 1.5m,
            presentation = new { conversionFactor = 6m, taxes = new { vatCode = Fixture.VatCode }, listPrices = new[] { new { priceListId = f.List, price = 7m } } },
        }));

        Net(Row(rows, null)).Should().Be(9m);
        Net(Row(rows, f.List)).Should().Be(7m);
        var normal = Row(rows, null).GetProperty("presentation").GetProperty("normal");
        normal.GetProperty("total").GetDecimal().Should().Be(10.35m);
        normal.GetProperty("cost").ValueKind.Should().Be(JsonValueKind.Null);
        normal.GetProperty("marginAmount").ValueKind.Should().Be(JsonValueKind.Null);

        (await client.PostAsJsonAsync(url, new { baseSalePrice = 1.5m, presentation = new { conversionFactor = 6m } }))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "sin ítem los impuestos son obligatorios");
        (await Data(await client.PostAsJsonAsync(url, new { baseSalePrice = 1.5m }))).EnumerateArray()
            .Should().OnlyContain(r => r.GetProperty("presentation").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task Sin_pricing_view_solo_se_simula_el_precio_general_de_la_presentacion()
    {
        var item = await f.ItemAsync();
        JsonElement full, legacy;
        using (var admin = f.Client(f.Admin))
        {
            foreach (var (list, price) in new[] { ((Guid?)null, 20m), (f.List, 18m) })
                await Data(await admin.PostAsJsonAsync(Url(item), new { packagingLevelId = item.Box, priceListId = list, price }), HttpStatusCode.Created);
            full = await Data(await admin.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box } }));
            legacy = await Data(await admin.PostAsJsonAsync(Simulation(item), new { baseSalePrice = 3m }));
        }

        using (var viewer = f.Client(await f.UserAsync(InventoryPermissions.ItemsView)))
        {
            var rows = await Data(await viewer.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box, listPrices = Array.Empty<object>() } }));
            rows.GetArrayLength().Should().Be(1, "ninguna fila de lista es visible");
            Row(rows, null).GetRawText().Should().Be(Row(full, null).GetRawText());
            rows.GetRawText().Should().NotContain(f.List.ToString());

            // La edición del precio general sigue disponible; la de listas no, aunque solo consulte su ausencia.
            Net(Row(await Data(await viewer.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box, generalPrice = new { price = 30m } } })), null)).Should().Be(30m);
            foreach (var price in new decimal?[] { 1m, null })
                await Fails(await viewer.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box, listPrices = new[] { new { priceListId = f.List, price } } } }),
                    HttpStatusCode.Forbidden, "FORBIDDEN");
            var exceptionPreview = new { priceListId = f.List, itemId = item.Id, ruleType = "PercentDiscount", ruleValue = 50m };
            await Fails(await viewer.PostAsJsonAsync(Simulation(item), new { exceptionPreview, presentation = new { packagingLevelId = item.Box } }), HttpStatusCode.Forbidden, "FORBIDDEN");

            // Sin presentación, el contrato y los permisos son los anteriores.
            (await Data(await viewer.PostAsJsonAsync(Simulation(item), new { baseSalePrice = 3m }))).GetRawText().Should().Be(legacy.GetRawText());
            Row(await Data(await viewer.PostAsJsonAsync(Simulation(item), new { exceptionPreview })), f.List).GetProperty("netPrice").GetDecimal().Should().Be(1m);
        }

        using var authorized = f.Client(await f.UserAsync(InventoryPermissions.ItemsView, PricingPermissions.View));
        var complete = await Data(await authorized.PostAsJsonAsync(Simulation(item), new { presentation = new { packagingLevelId = item.Box } }));
        complete.GetRawText().Should().Be(full.GetRawText());
        Net(Row(complete, f.List)).Should().Be(18m);
    }

    [Fact]
    public async Task El_preview_de_creacion_aplica_las_mismas_restricciones()
    {
        const string url = "/api/v1/items/pricing-simulation-preview";
        var presentation = new { conversionFactor = 6m, taxes = new { vatCode = Fixture.VatCode } };
        var withList = new { conversionFactor = 6m, taxes = new { vatCode = Fixture.VatCode }, listPrices = new[] { new { priceListId = f.List, price = 7m } } };

        using (var creator = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate)))
        {
            var rows = await Data(await creator.PostAsJsonAsync(url, new { baseSalePrice = 1.5m, presentation }));
            rows.GetArrayLength().Should().Be(1);
            Net(Row(rows, null)).Should().Be(9m);
            await Fails(await creator.PostAsJsonAsync(url, new { baseSalePrice = 1.5m, presentation = withList }), HttpStatusCode.Forbidden, "FORBIDDEN");
            Row(await Data(await creator.PostAsJsonAsync(url, new { baseSalePrice = 1.5m })), f.List)
                .GetProperty("netPrice").GetDecimal().Should().Be(1.35m, "sin presentación se conservan las listas");
        }
        using var authorized = f.Client(await f.UserAsync(InventoryPermissions.ItemsCreate, PricingPermissions.View));
        Net(Row(await Data(await authorized.PostAsJsonAsync(url, new { baseSalePrice = 1.5m, presentation = withList })), f.List)).Should().Be(7m);
    }

    [Fact]
    public async Task Los_valores_de_simulacion_invalidos_se_rechazan()
    {
        var item = await f.ItemAsync(maxDiscount: 5m);
        using var client = f.Client(f.Admin);
        foreach (var presentation in new object[]
        {
            new { packagingLevelId = Guid.NewGuid() },
            new { packagingLevelId = item.Box, conversionFactor = 0m },
            new { packagingLevelId = item.Box, conversionFactor = 0.3333333m },
            new { packagingLevelId = item.Unit, conversionFactor = 2m },
            new { packagingLevelId = item.Unit, generalPrice = new { price = 1m } },
            new { packagingLevelId = item.Box, generalPrice = new { price = -1m } },
            new { packagingLevelId = item.Box, generalPrice = new { price = 1.001m } },
            new { packagingLevelId = item.Box, listPrices = new[] { new { priceListId = f.UnassignedList, price = 1m } } },
            new { packagingLevelId = item.Box, listPrices = new[] { new { priceListId = f.List, price = 1m }, new { priceListId = f.List, price = 2m } } },
            new { packagingLevelId = item.Box, discountPercent = 5.01m },
            new { packagingLevelId = item.Box, discountPercent = -1m },
            new { packagingLevelId = item.Box, discountPercent = 1.001m },
            new { packagingLevelId = item.Box, taxes = new { vatCode = "" } },
            new { packagingLevelId = item.Box, taxes = new { vatCode = Fixture.VatCode, iceCode = "NOPE" } },
        })
        {
            var response = await client.PostAsJsonAsync(Simulation(item), new { presentation });
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity,
                $"{JsonSerializer.Serialize(presentation)} → {await response.Content.ReadAsStringAsync()}");
        }
    }

    [Fact]
    public async Task El_descuento_maximo_distingue_omitido_vaciado_y_porcentaje()
    {
        var item = await f.ItemAsync(maxDiscount: 30m);
        using var client = f.Client(f.Admin);
        var before = await f.SnapshotAsync();

        foreach (var (max, clear, expectedMax, floor) in new (decimal?, bool?, decimal?, decimal)[]
        {
            (null, null, 30m, 7m),
            (null, false, 30m, 7m),
            // Sin límite del producto: la fila informa null y su piso es el de un producto sin descuento máximo.
            (null, true, null, 10m),
            (0m, null, 0m, 10m),
            (50m, false, 50m, 5m),
            (100m, null, 100m, 0m),
        })
        {
            var rows = await Data(await client.PostAsJsonAsync(Simulation(item), Body(max, clear, 0m)));
            var row = Row(rows, null);
            (Nullable(row, "maxDiscountPercent"), row.GetProperty("minAllowedPrice").GetDecimal())
                .Should().Be((expectedMax, floor), $"max={max}, clear={clear}");

            // El límite efectivo decide si el descuento temporal se acepta.
            if (expectedMax is { } limit and < 100m)
                (await client.PostAsJsonAsync(Simulation(item), Body(max, clear, limit + 1m)))
                    .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            else
                await Data(await client.PostAsJsonAsync(Simulation(item), Body(max, clear, 100m)));
        }

        const string preview = "/api/v1/items/pricing-simulation-preview";
        Nullable(Row(await Data(await client.PostAsJsonAsync(preview, Body(null, true, 90m))), null), "maxDiscountPercent")
            .Should().BeNull();
        foreach (var url in new[] { Simulation(item), preview })
            foreach (var (max, clear) in new[] { (-0.01m, false), (100.01m, false), (0m, true), (30m, true) })
                await Fails(await client.PostAsJsonAsync(url, Body(max, clear, 0m)), HttpStatusCode.UnprocessableEntity, "VALIDATION_ERROR");

        (await f.SnapshotAsync()).Should().Equal(before);
        (await f.QueryAsync(db => db.Items.IgnoreAutoIncludes().Where(i => i.Id == item.Id).Select(i => i.SaleConfig.MaxDiscountPercent).SingleAsync()))
            .Should().Be(30m);

        static object Body(decimal? max, bool? clear, decimal discount)
        {
            var body = new Dictionary<string, object?>
            {
                ["baseSalePrice"] = 10m,
                ["presentation"] = new { discountPercent = discount, taxes = new { vatCode = Fixture.VatCode } },
            };
            if (max is not null) body["maxDiscountPercent"] = max;
            if (clear is not null) body["clearMaxDiscountPercent"] = clear;
            return body;
        }
    }

    // ── Lectura de respuestas ─────────────────────────────────────────────

    private static string Url(Product item) => $"/api/v1/items/{item.Id}/presentation-prices";
    private static string Url(Product item, Guid price) => $"{Url(item)}/{price}";
    private static string Simulation(Product item) => $"/api/v1/items/{item.Id}/pricing-simulation";
    private static uint Version(JsonElement price) => price.GetProperty("rowVersion").GetUInt32();

    private static JsonElement Row(JsonElement rows, Guid? list) => rows.EnumerateArray().Single(r =>
        list is null ? r.GetProperty("priceListId").ValueKind == JsonValueKind.Null
            : r.GetProperty("priceListId").ValueKind == JsonValueKind.String && r.GetProperty("priceListId").GetGuid() == list);

    private static decimal Net(JsonElement row) =>
        (row.TryGetProperty("presentation", out var nested) ? nested : row).GetProperty("normal").GetProperty("netPrice").GetDecimal();

    private static decimal? Nullable(JsonElement e, string name) =>
        e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).GetDecimal();

    private static (decimal, decimal, decimal, decimal, decimal) Amounts(JsonElement sale) =>
        (sale.GetProperty("vatAmount").GetDecimal(), sale.GetProperty("iceAmount").GetDecimal(), sale.GetProperty("irbpnrAmount").GetDecimal(),
            sale.GetProperty("totalTax").GetDecimal(), sale.GetProperty("total").GetDecimal());

    internal static async Task<JsonElement> Data(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("data");
    }

    internal static async Task Fails(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().Should().Be(code);
    }

    public sealed record Product(Guid Id, Guid Unit, Guid Box, Guid Big, Guid Plain);

    // ── Infraestructura de prueba ─────────────────────────────────────────

    public sealed class Fixture : IAsyncLifetime
    {
        public const string VatCode = "TSTPP";
        private readonly PostgreSqlTestWebAppFactory _factory = new(useHttpCompanyContext: true);
        private readonly Guid _actor = Guid.NewGuid();
        private Guid _tenant, _company, _branch, _other, _otherBranch, _type, _warehouse;

        public Guid Admin { get; private set; }
        public Guid OtherAdmin { get; private set; }
        public Guid List { get; private set; }
        public Guid OtherList { get; private set; }
        public Guid UnassignedList { get; private set; }

        public async Task InitializeAsync()
        {
            Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
            Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
            Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");
            await _factory.InitializeAsync();
            using var scope = Scope(out var db);
            var tenant = Tenant.Create("Presentation HTTP", "pp-" + Guid.NewGuid().ToString("N")[..8], _actor);
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            _tenant = _factory.MutableTenant.TenantId = tenant.Id;
            var company = Company.CreateManaged(_tenant, "1790000000001", "Precios Uno", createdBy: _actor);
            var other = Company.CreateManaged(_tenant, "1790016919001", "Precios Dos", createdBy: _actor);
            db.Companies.AddRange(company, other);
            await db.SaveChangesAsync();
            (_company, _other) = (company.Id, other.Id);
            db.CompanyPrecisionPolicies.AddRange(
                CompanyPrecisionPolicy.CreateStandardCommercial(_tenant, _company, _actor),
                CompanyPrecisionPolicy.CreateStandardCommercial(_tenant, _other, _actor));
            _branch = await BranchAsync(db, _company);
            _otherBranch = await BranchAsync(db, _other);
            var type = ItemTypeDefinition.Create(_tenant, _company, "PP", "Precios", 1, _actor);
            db.Add(type);
            db.SriVatRates.Add(new() { Code = VatCode, Name = "IVA prueba 15%", Percentage = 15m, IsActive = true });
            var warehouse = Warehouse.Create(_tenant, _branch, "Bodega", "BOD-01", null, null, null, null, null, null, null, null, null, _actor, companyId: _company);
            db.Warehouses.Add(warehouse);
            var lists = new[] { "L1", "L2", "L3" }.Select(code => PriceList.Create(_tenant, _company, code, code, "USD", false, _actor,
                null, null, code == "L1" ? PricingRuleType.PercentDiscount : null, code == "L1" ? 10m : null)).ToArray();
            db.PriceLists.AddRange(lists);
            await db.SaveChangesAsync();
            (_type, _warehouse, List, OtherList, UnassignedList) = (type.Id, warehouse.Id, lists[0].Id, lists[1].Id, lists[2].Id);
            Admin = await UserAsync(_company, _branch, SecurityRoles.Admin);
            OtherAdmin = await UserAsync(_other, _otherBranch, SecurityRoles.Admin);
        }

        public async Task DisposeAsync() => await _factory.DisposeAsync();

        /// <summary>Tipo, categoría hoja y marca exigidos por el alta de ítems.</summary>
        public async Task<(Guid Type, Guid Category, Guid Brand)> CatalogAsync()
        {
            using var scope = Scope(out var db);
            var category = ItemCategoryNode.Create(_tenant, _company, $"C{Guid.NewGuid():N}"[..10], "Bebidas", CategoryNodeLevel.Category, _actor);
            category.SetPath("/" + category.Id);
            var brand = Brand.Create(_tenant, _company, $"B{Guid.NewGuid():N}"[..10], "Marca", _actor);
            db.AddRange(category, brand);
            await db.SaveChangesAsync();
            return (_type, category.Id, brand.Id);
        }

        public async Task<T> QueryAsync<T>(Func<ErpDbContext, Task<T>> query)
        {
            using var operating = JobExecutionContext.Begin(_tenant, _company);
            using var scope = Scope(out var db);
            return await query(db);
        }

        private IServiceScope Scope(out ErpDbContext db)
        {
            var scope = _factory.Services.CreateScope();
            db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            return scope;
        }

        private async Task<Guid> BranchAsync(ErpDbContext db, Guid company)
        {
            var branch = ERP.Domain.Branches.Entities.Branch.Create(_tenant, "Matriz", "Principal", "001",
                null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                null, null, null, null, null, isMainBranch: true, _actor, companyId: company);
            db.Branches.Add(branch);
            await db.SaveChangesAsync();
            return branch.Id;
        }

        public Task<Guid> UserAsync(params string[] permissions) => UserAsync(_company, _branch, SecurityRoles.User, permissions);

        private async Task<Guid> UserAsync(Guid company, Guid branch, string role, params string[] permissions)
        {
            using var scope = Scope(out var db);
            var profile = AccessProfile.Create(_tenant, company, Guid.NewGuid().ToString(), null, _actor);
            var user = IdentityUser.Create("pp-" + Guid.NewGuid().ToString("N"), "Precios", "Test", null, "hash", _actor);
            db.AddRange(profile, user);
            await db.SaveChangesAsync();
            foreach (var permission in permissions)
                db.AccessProfilePermissions.Add(AccessProfilePermission.Create(_tenant, profile.Id, permission, true, _actor));
            var membership = CompanyUserMembership.Create(company, user.Id, role, profile.Id, _actor);
            db.CompanyUserMemberships.Add(membership);
            await db.SaveChangesAsync();
            db.CompanyUserBranches.Add(CompanyUserBranch.Create(_tenant, company, membership.Id, branch, _actor));
            await db.SaveChangesAsync();
            return user.Id;
        }

        public HttpClient Anonymous() => _factory.CreateClient();

        public HttpClient Client(Guid user, bool other = false)
        {
            _factory.MutableUser.UserId = user;
            _factory.MutableUser.Role = SecurityRoles.User;
            var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                TestJwtFactory.CreateSessionJwt(_tenant, user, role: SecurityRoles.User));
            client.DefaultRequestHeaders.Add("X-Company-Id", (other ? _other : _company).ToString());
            client.DefaultRequestHeaders.Add("X-Branch-Id", (other ? _otherBranch : _branch).ToString());
            return client;
        }

        /// <summary>Unidad a 2.00 con caja ×12, caja grande ×60 y otra ×6, asignada a L1 (−10 %) y L2 (sin regla).</summary>
        public async Task<Product> ItemAsync(decimal? maxDiscount = null, Action<Item>? configure = null)
        {
            using var operating = JobExecutionContext.Begin(_tenant, _company);
            using var scope = Scope(out var db);
            var sku = $"PP-{Guid.NewGuid():N}"[..14];
            var item = Item.Create(_tenant, sku, sku, sku, _type, "UNIT", ItemTaxConfig.Create(VatCode, null),
                ItemSaleConfig.Create(isForSale: true, maxDiscountPercent: maxDiscount), ItemStockConfig.Create(stockControlEnabled: true),
                _actor, baseSalePrice: 2m, companyId: _company);
            item.ReplacePackagingLevels(
            [
                ("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true),
                ("CAJA X12", 2, 12m, "CJ", null, null, false, false, false),
                ("CAJA X60", 3, 60m, "CJ", null, null, false, false, false),
                ("PACK X6", 4, 6m, "PK", null, null, false, false, false),
            ], _actor);
            configure?.Invoke(item);
            db.Items.Add(item);
            foreach (var list in new[] { List, OtherList })
                db.PriceListItems.Add(PriceListItem.Create(_tenant, _company, list, item.Id, _actor));
            await db.SaveChangesAsync();
            Guid Level(int level) => item.PackagingLevels.Single(x => x.Level == level).Id;
            return new(item.Id, Level(1), Level(2), Level(3), Level(4));
        }

        /// <summary>Resolución vigente (F2) para una lista concreta, con la empresa operativa.</summary>
        public async Task<PresentationPricingResult> ResolveAsync(PresentationPriceKey key, Guid list)
        {
            using var operating = JobExecutionContext.Begin(_tenant, _company);
            using var scope = _factory.Services.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<IPricingResolver>()
                .ResolvePresentationForPriceListAsync(key, list);
            result.IsSuccess.Should().BeTrue(result.Error);
            return result.Value!;
        }

        /// <summary>Impuestos (IVA, ICE, IRBPNR, suma) y total de una presentación según el cálculo de Pedidos.</summary>
        public async Task<(decimal, decimal, decimal, decimal, decimal)> QuoteAsync(Guid item, Guid level, decimal price, decimal discount)
        {
            using var client = Client(Admin);
            var response = await client.PostAsJsonAsync("/api/v1/sales/orders/calculate", new
            {
                lines = new[]
                {
                    new { itemId = item, packagingLevelId = level, quantity = 1m, unitPrice = price, discountPct = discount, warehouseId = _warehouse, description = "Caja" },
                },
            });
            var totals = (await Data(response)).GetProperty("totals");
            decimal Of(string code) => totals.GetProperty("taxes").EnumerateArray()
                .Where(t => t.GetProperty("taxCode").GetString() == code).Sum(t => t.GetProperty("taxAmount").GetDecimal());
            return (Of("2"), Of("3"), Of("5"), totals.GetProperty("totalTax").GetDecimal(), totals.GetProperty("totalAmount").GetDecimal());
        }

        public async Task ResponsibleForSpecialTaxesAsync(string specificIceCode, decimal unitValue)
        {
            using var operating = JobExecutionContext.Begin(_tenant, _company);
            using var scope = Scope(out var db);
            (await db.SriIceRates.SingleAsync(r => r.Code == specificIceCode)).UnitValue = unitValue;
            db.AddRange(new[] { "3", "5" }.Select(c => CompanySpecialTaxResponsibility.Create(_company, _tenant, c, true, null)));
            await db.SaveChangesAsync();
        }

        public async Task StockAsync(Guid item, decimal quantity, decimal unitCost)
        {
            using var operating = JobExecutionContext.Begin(_tenant, _company);
            using var scope = Scope(out _);
            var stock = scope.ServiceProvider.GetRequiredService<IStockRepository>();
            await stock.AppendMovementAsync(_tenant, _company, item, _warehouse, StockMovementType.PurchaseEntry, quantity, "UNIT",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)), "INICIAL", null, null, _actor, unitCost: unitCost);
            await stock.SaveChangesWithSequenceRetryAsync();
        }

        /// <summary>Transacción más reciente que escribió cada tabla comercial y su número de filas.</summary>
        public async Task<List<string>> SnapshotAsync()
        {
            using var scope = Scope(out var db);
            return await db.Database.SqlQueryRaw<string>(string.Join(" UNION ALL ",
                new[] { "items", "item_packaging_levels", "presentation_prices", "price_lists", "price_list_items", "pricing_rules", "presentation_price_audit",
                    "price_list_item_audit", "item_audit", "item_variants", "item_variant_barcodes" }
                    .Select(t => $"SELECT '{t}|' || count(*) || '|' || coalesce(max(xmin::text::bigint), 0) AS \"Value\" FROM {t}"))).ToListAsync();
        }
    }
}
