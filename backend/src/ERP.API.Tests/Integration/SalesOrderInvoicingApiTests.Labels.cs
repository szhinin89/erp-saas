using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ERP.Application.Modules.Labels;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PRICING-PRESENTATIONS-01 F4-D — Etiquetas con precios independientes por presentación y lista, en paridad
/// con Ventas para el mismo contexto comercial, sobre PostgreSQL y HTTP reales.
/// </summary>
public sealed partial class SalesOrderInvoicingApiTests
{
    private const string LabelPrinting = "/api/v1/labels/printing";

    private sealed record LabelSetup(Guid Template, Guid Paper);

    [Fact]
    public async Task Las_etiquetas_imprimen_el_precio_final_de_cada_presentacion_y_lista_igual_que_Ventas()
    {
        await SignInAsync();
        var item = await LabelItemAsync();
        await AddPricesAsync(item, item.List, (item.Unit, 0.95m), (item.Bale, 17m));
        var (distributor, distributorCustomer) = await ListAsync(item, "Distribuidor");
        await AddPricesAsync(item, distributor, (item.Unit, 0.90m), (item.Pack, 2.50m), (item.Box, 4.50m), (item.Bale, 16m));
        var setup = await LabelSetupAsync();
        // Orden propio, unidad base explícita e implícita, y una presentación repetida con otras copias.
        (Guid? Level, int Copies)[] rows = [(item.Bale, 1), (null, 2), (item.Box, 3), (item.Unit, 1), (item.Pack, 1), (item.Box, 1)];

        foreach (var (list, customer, net) in new (Guid?, Guid, decimal[])[]
        {
            (null, _f.CustomerId, [18m, 1m, 5m, 1m, 2.80m, 5m]),
            (item.List, item.Wholesaler, [17m, 0.95m, 4.70m, 0.95m, 2.60m, 4.70m]),
            (distributor, distributorCustomer, [16m, 0.90m, 4.50m, 0.90m, 2.50m, 4.50m]),
        })
        {
            var expected = new List<decimal>();
            for (var i = 0; i < rows.Length; i++)
            {
                (await PriceAsync(item, rows[i].Level, customer)).Should().Be(net[i], "precio neto que propone Ventas");
                expected.Add(await SaleTotalAsync(item, rows[i].Level, customer));
            }
            var request = LabelRequest(setup, list, rows.Select(r => (item.Id, r.Level, r.Copies)).ToArray());

            var prepared = await DataAsync(PostAsync($"{LabelPrinting}/prepare", request));

            LabelPrices(prepared).Should().Equal(expected);
            var printed = prepared.GetProperty("rows").EnumerateArray().ToList();
            printed.Select(r => (r.GetProperty("packagingLevelId").ToString(), r.GetProperty("copies").GetInt32()))
                .Should().Equal(rows.Select(r => (r.Level?.ToString() ?? "", r.Copies)));
            printed.Should().OnlyContain(r => r.GetProperty("data").GetProperty("currencyCode").GetString()!.Trim() == "USD");
            prepared.GetProperty("labelCount").GetInt32().Should().Be(9);

            using var pdf = await _f.Client.PostAsJsonAsync($"{LabelPrinting}/generate",
                new { fingerprint = prepared.GetProperty("fingerprint").GetString(), request });
            pdf.StatusCode.Should().Be(HttpStatusCode.OK);
            var content = await pdf.Content.ReadAsByteArrayAsync();
            Encoding.ASCII.GetString(content, 0, 5).Should().Be("%PDF-");
            pdf.Headers.GetValues("X-Label-Count").Single().Should().Be("9");
        }
    }

    [Fact]
    public async Task Las_etiquetas_sin_lista_usan_la_predeterminada_y_un_cambio_de_precio_exige_preparar_de_nuevo()
    {
        await SignInAsync();
        var item = await LabelItemAsync();
        var setup = await LabelSetupAsync();
        await using var restored = await DefaultListAsync(item.List);
        var request = LabelRequest(setup, null, (item.Id, item.Pack, 1), (item.Id, item.Bale, 1));

        var prepared = await DataAsync(PostAsync($"{LabelPrinting}/prepare", request));

        // 2.60 propio de la lista; la paca, su regla −5 % sobre 18.00.
        LabelPrices(prepared).Should().Equal(2.99m, 19.67m);
        LabelPrices(prepared).Should().Equal(await SaleTotalAsync(item, item.Pack, _f.CustomerId), await SaleTotalAsync(item, item.Bale, _f.CustomerId));

        await SetPriceAsync(item.Pack, item.List, 2.50m);
        var stale = await PostAsync($"{LabelPrinting}/generate", new { fingerprint = prepared.GetProperty("fingerprint").GetString(), request });
        stale.Status.Should().Be(HttpStatusCode.Conflict, stale.Body);
    }

    [Fact]
    public async Task Las_etiquetas_respetan_reglas_cero_inactivos_y_listas_no_aplicables()
    {
        await SignInAsync();
        var item = await LabelItemAsync();
        var setup = await LabelSetupAsync();
        async Task Check(Guid? list, params (Guid? Level, decimal Final)[] rows) =>
            LabelPrices(await DataAsync(PostAsync($"{LabelPrinting}/prepare", LabelRequest(setup, list, rows.Select(r => (item.Id, r.Level, 1)).ToArray()))))
                .Should().Equal(rows.Select(r => r.Final));

        // Regla general −5 %: 0.95 y 17.10; el precio propio de la lista es final.
        await Check(item.List, (null, 1.09m), (item.Box, 5.41m), (item.Bale, 19.67m));
        // Regla del ítem (fijo 0.80 por unidad base): × factor donde la lista no tiene precio propio.
        await using (var db = Db(out var scope))
        using (scope)
        {
            db.Add(PricingRule.Create(_f.TenantId, _f.CompanyId, item.List, item.Id, PricingRuleType.FixedPrice, 0.80m, Guid.NewGuid()));
            await db.SaveChangesAsync();
        }
        await Check(item.List, (null, 0.92m), (item.Box, 5.41m), (item.Bale, 22.08m));

        await SetPriceAsync(item.Box, item.List, 0m);
        await Check(item.List, (item.Box, 0m));
        await SetPriceAsync(item.Box, item.List, 4.70m, active: false);
        await Check(item.List, (item.Box, 5.52m)); // 0.80 × 6
        await SetPriceAsync(item.Box, null, 0m);
        await Check(null, (item.Box, 0m));
        await SetPriceAsync(item.Box, null, 5m, active: false);
        await Check(null, (item.Box, 6.90m)); // proporcional: 1.00 × 6

        // Lista inexistente o desactivada: precio general, como en el resto del motor.
        await Check(Guid.NewGuid(), (item.Pack, 3.22m));
        await using (var db = Db(out var scope))
        using (scope)
        {
            var list = await db.PriceLists.SingleAsync(l => l.Id == item.List);
            db.Entry(list).Property(nameof(list.IsActive)).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Check(item.List, (item.Pack, 3.22m), (item.Bale, 20.70m));
    }

    [Theory]
    [InlineData(1.25, 12)]
    [InlineData(0.33, 0.7)]
    [InlineData(1.99, 0.333333)]
    [InlineData(1.005, 7)] // la unidad se redondea antes de multiplicar: 1.01 × 7
    public async Task Sin_precio_propio_la_etiqueta_conserva_el_precio_proporcional(decimal basePrice, decimal factor)
    {
        await SignInAsync();
        var id = await CreateItemAsync(basePrice, configure: (i, by) => i.ReplacePackagingLevels(
            [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("OTRA", 2, factor, "CAJA", null, null, false, false, false)], by));
        await AddVariantAsync(id);
        Guid level;
        await using (var db = Db(out var scope))
        using (scope)
            level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == id)).PackagingLevels.Single(l => l.Level == 2).Id;

        var prepared = await DataAsync(PostAsync($"{LabelPrinting}/prepare", LabelRequest(await LabelSetupAsync(), null, (id, level, 1))));

        static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
        LabelPrices(prepared).Should().Equal(Round(Round(Round(basePrice) * factor) * 1.15m));
    }

    [Fact]
    public async Task La_etiqueta_incluye_los_impuestos_especiales_de_la_presentacion_igual_que_Ventas()
    {
        await SignInAsync();
        await using var responsibility = await ResponsibleForAsync("3", "5");
        var item = await LabelItemAsync();
        await using (var db = Db(out var scope))
        using (scope)
        {
            foreach (var (category, code) in new[] { ("3", "3054"), ("5", "5001") })
                db.Add(ItemSpecialTaxConfiguration.Create(item.Id, _f.TenantId, category, code, Guid.NewGuid()));
            await db.SaveChangesAsync();
        }

        var prepared = await DataAsync(PostAsync($"{LabelPrinting}/prepare", LabelRequest(await LabelSetupAsync(), null, (item.Id, item.Box, 1))));

        // 5.00 + ICE 10 % 0.50 + IVA 15 % de 5.50 = 0.83 + IRBPNR 6 × 0.02 = 0.12.
        LabelPrices(prepared).Should().Equal(6.45m);
        (await SaleTotalAsync(item, item.Box, _f.CustomerId)).Should().Be(6.45m);
    }

    [Fact]
    public async Task Referencias_invalidas_rechazan_todas_las_filas_afectadas_y_el_precio_exige_su_permiso()
    {
        await SignInAsync();
        var item = await LabelItemAsync();
        var other = await LabelItemAsync();
        var foreign = await CreateItemInAnotherCompanyAsync();
        await using (var db = Db(out var scope))
        using (scope)
        {
            var level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item.Id)).PackagingLevels.Single(l => l.Id == item.Box);
            db.Entry(level).Property(nameof(level.IsActive)).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        var (priced, plain) = (await LabelSetupAsync(), await LabelSetupAsync(price: false));

        var rejected = await PostAsync($"{LabelPrinting}/prepare", LabelRequest(priced, item.List,
            (item.Id, item.Pack, 1), (item.Id, other.Box, 1), (item.Id, item.Box, 1), (foreign, null, 1), (Guid.NewGuid(), null, 1)));

        rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
        Message(rejected.Body).Should().NotContain("Fila 1:").And.Contain("Fila 2:").And.Contain("Fila 3:").And.Contain("Fila 4:").And.Contain("Fila 5:");

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(LabelsPermissions.Generate, InventoryPermissions.ItemsView));
        (await PostAsync($"{LabelPrinting}/prepare", LabelRequest(priced, null, (item.Id, item.Pack, 1)))).Status.Should().Be(HttpStatusCode.Forbidden);
        var withoutPrice = await DataAsync(PostAsync($"{LabelPrinting}/prepare", LabelRequest(plain, null, (item.Id, item.Pack, 1))));
        withoutPrice.GetProperty("rows")[0].GetProperty("data").GetProperty("finalPrice").ValueKind.Should().Be(JsonValueKind.Null);
        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(LabelsPermissions.Generate, InventoryPermissions.ItemsView, PricingPermissions.View));
        LabelPrices(await DataAsync(PostAsync($"{LabelPrinting}/prepare", LabelRequest(priced, null, (item.Id, item.Pack, 1))))).Should().Equal(3.22m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Las_consultas_de_precio_de_etiquetas_no_dependen_de_filas_ni_presentaciones(bool explicitList)
    {
        await SignInAsync();
        var item = await LabelItemAsync();
        var other = await LabelItemAsync();

        async Task<int> ReadAsync(params SalesPresentationPriceReference[] references)
        {
            using var scope = _f.CreateDbScope();
            using var counter = new CommandCounter();
            var prices = await scope.ServiceProvider.GetRequiredService<ISalesPresentationPriceReader>()
                .ReadAsync(references, explicitList ? item.List : null, CancellationToken.None);
            prices.Should().HaveCount(references.Length).And.OnlyContain(p => p.Price != null);
            return counter.Count;
        }

        await ReadAsync(new SalesPresentationPriceReference(item.Id, item.Pack)); // calienta las lecturas con caché propia
        var one = await ReadAsync(new SalesPresentationPriceReference(item.Id, item.Pack));
        var many = await ReadAsync(new[] { item, other, item }.SelectMany(i => new Guid?[] { null, i.Unit, i.Pack, i.Box, i.Bale }
            .Select(level => new SalesPresentationPriceReference(i.Id, level))).ToArray());

        one.Should().BeGreaterThan(0);
        many.Should().Be(one);
    }

    // ── Datos ────────────────────────────────────────────────────────────

    /// <summary>Etiquetas exige una variante predeterminada activa.</summary>
    private async Task<PricedItem> LabelItemAsync()
    {
        var item = await PricedItemAsync(maxDiscount: null, stock: 1m);
        await AddVariantAsync(item.Id);
        return item;
    }

    private async Task AddVariantAsync(Guid itemId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        db.Add((await db.Items.SingleAsync(i => i.Id == itemId)).AddVariant([], null, 0, Guid.NewGuid()));
        await db.SaveChangesAsync();
    }

    /// <summary>Total oficial de la factura para una unidad de la presentación al precio que propone Ventas.</summary>
    private async Task<decimal> SaleTotalAsync(PricedItem item, Guid? level, Guid customer) =>
        Dec((await DataAsync(PostAsync($"{Invoices}/calculate", new
        {
            customerId = customer,
            lines = new[] { SaleLine(item, level, 1m, await PriceAsync(item, level, customer)) },
        }))).GetProperty("totals"), "totalAmount");

    private static decimal[] LabelPrices(JsonElement prepared) =>
        prepared.GetProperty("rows").EnumerateArray().Select(r => Dec(r.GetProperty("data"), "finalPrice")).ToArray();

    private static object LabelRequest(LabelSetup setup, Guid? list, params (Guid Item, Guid? Level, int Copies)[] rows) => new
    {
        context = "Items",
        templateId = setup.Template,
        paperFormatId = setup.Paper,
        profileName = "PDF",
        dpi = 203,
        priceListId = list,
        rows = rows.Select((r, i) => new
        {
            selectionId = new Guid(i + 1, 0, 0, new byte[8]),
            itemId = r.Item,
            packagingLevelId = r.Level,
            copies = r.Copies,
        }).ToArray(),
    };

    /// <summary>Plantilla publicada y papel creados por la API administrativa.</summary>
    private async Task<LabelSetup> LabelSetupAsync(bool price = true)
    {
        string font;
        using (var scope = _f.CreateDbScope())
            font = scope.ServiceProvider.GetRequiredService<ILabelFontCatalog>().Families.First();
        var fields = price ? new[] { "product.name", "presentation.name", "price.final" } : ["product.name", "presentation.name"];
        var definitionJson = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            widthMm = 60,
            heightMm = 30,
            elements = fields.Select((field, i) => new
            {
                id = Guid.NewGuid(),
                type = "Text",
                xMm = 0,
                yMm = i * 10,
                widthMm = 60,
                heightMm = 8,
                field,
                fontFamily = font,
                fontSizePt = 8,
                alignment = "Left",
                bold = false,
                overflow = field == "price.final" ? "Reject" : "Truncate",
            }),
        });
        var name = $"F4D {Guid.NewGuid():N}";
        var template = await PostAsync("/api/v1/labels/templates", new { name, definitionJson });
        template.Status.Should().Be(HttpStatusCode.Created, template.Body);
        var paper = await PostAsync("/api/v1/labels/paper-formats", new
        {
            name, isRoll = true, widthMm = 60, heightMm = 30, leftMm = 0, topMm = 0, rightMm = 0, bottomMm = 0,
            columns = 1, rows = 1, gapXMm = 0, gapYMm = 0,
        });
        paper.Status.Should().Be(HttpStatusCode.Created, paper.Body);
        return new(Id(Data(template.Body)), Id(Data(paper.Body)));
    }

    /// <summary>Lista sin regla con el ítem y un cliente asignados.</summary>
    private async Task<(Guid List, Guid Customer)> ListAsync(PricedItem item, string name)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var list = PriceList.Create(_f.TenantId, _f.CompanyId, $"D{Guid.NewGuid():N}"[..10], name, "USD", false, by, null, null, null, null);
        var customer = BusinessPartner.Create(_f.TenantId, "06", $"P{Guid.NewGuid():N}"[..12], 1, name, by);
        db.AddRange(list, customer);
        await db.SaveChangesAsync();
        db.Add(BusinessPartnerRole.Create(_f.TenantId, customer.Id, RoleType.Customer, by));
        db.Add(PriceListCustomer.Create(_f.TenantId, _f.CompanyId, list.Id, customer.Id, by));
        db.Add(PriceListItem.Create(_f.TenantId, _f.CompanyId, list.Id, item.Id, by));
        await db.SaveChangesAsync();
        return (list.Id, customer.Id);
    }

    private async Task AddPricesAsync(PricedItem item, Guid? list, params (Guid Level, decimal Price)[] prices)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        foreach (var (level, price) in prices)
            db.Add(PresentationPrice.Create(_f.TenantId, _f.CompanyId, item.Id, level, list, price, 2, Guid.NewGuid()));
        await db.SaveChangesAsync();
    }

    /// <summary>Convierte la lista en predeterminada mientras dura la prueba; el fixture es compartido.</summary>
    private async Task<IAsyncDisposable> DefaultListAsync(Guid list)
    {
        async Task SetAsync(bool value)
        {
            await using var db = Db(out var scope);
            using var _ = scope;
            (await db.PriceLists.CountAsync(l => l.IsDefault && l.Id != list)).Should().Be(0);
            var row = await db.PriceLists.SingleAsync(l => l.Id == list);
            db.Entry(row).Property(nameof(row.IsDefault)).CurrentValue = value;
            await db.SaveChangesAsync();
        }
        await SetAsync(true);
        return new Cleanup(() => SetAsync(false));
    }
}
