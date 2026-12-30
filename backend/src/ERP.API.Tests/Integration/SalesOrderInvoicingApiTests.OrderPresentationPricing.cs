using System.Net;
using System.Text.Json;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PRICING-PRESENTATIONS-01 F4-B — Pedidos con precios independientes por presentación y lista, y su
/// conversión a factura con el precio acordado, sobre PostgreSQL y HTTP reales.
/// </summary>
public sealed partial class SalesOrderInvoicingApiTests
{
    [Fact]
    public async Task Pedido_mayorista_con_precios_independientes_se_factura_con_lo_acordado_y_sus_efectos_una_sola_vez()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 10m, stock: 40m, unitCost: 0.40m);
        Dec(await DataAsync(GetAsync(OrderPricingUrl(item, item.Box, item.Wholesaler))), "presentationUnitPrice").Should().Be(4.70m);

        // 2 cajas a 4.70 + 1 paquete a 2.60 con 10 % de descuento manual = 15 unidades base.
        var order = await PricedOrderAsync(item.Wholesaler,
            Line(item.Id, 2m, 4.70m, _f.WarehouseId, packagingLevelId: item.Box),
            Line(item.Id, 1m, 2.60m, _f.WarehouseId, 10m, item.Pack));
        var saved = order.GetProperty("lines").EnumerateArray().ToList();
        saved.Select(l => (Dec(l, "unitPrice"), Dec(l, "listPrice"), Exact(l, "quantityInBaseUom"), Exact(l, "taxableBase")))
            .Should().Equal((4.70m, 4.70m, 12m, 9.40m), (2.60m, 2.60m, 3m, 2.34m));

        // El catálogo cambia después: 4.70 sigue dentro del 10 % de 5.20 y no se sustituye.
        await SetPriceAsync(item.Box, item.List, 5.20m);
        await SetPriceAsync(item.Pack, item.List, 2.10m);
        var preview = await DataAsync(PostAsync($"{Orders}/{Id(order)}/invoice-preview", new { }));
        preview.GetProperty("hasDifferences").GetBoolean().Should().BeFalse();
        var invoiceId = await InvoiceAsync(Id(order));
        (await InvoiceAsync(Id(order))).Should().Be(invoiceId, "repetir la conversión reutiliza el borrador");

        var draft = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        draft.GetProperty("customerId").GetGuid().Should().Be(item.Wholesaler);
        draft.GetProperty("paymentTermId").GetGuid().Should().Be(_f.CashPaymentTermId);
        draft.GetProperty("lines").EnumerateArray()
            .Select(l => (l.GetProperty("packagingLevelId").GetGuid(), Dec(l, "quantity"), Exact(l, "quantityInBaseUom"), Dec(l, "unitPrice"), Dec(l, "discountPct"), l.GetProperty("warehouseId").GetGuid()))
            .Should().Equal((item.Box, 2m, 12m, 4.70m, 0m, _f.WarehouseId), (item.Pack, 1m, 3m, 2.60m, 10m, _f.WarehouseId));
        Dec(draft, "grandTotal").Should().Be(13.50m, "11.74 + IVA 15 %");

        // Ni el precio vigente ni otro distinto del acordado se admiten en la factura del pedido.
        foreach (var price in new[] { 5.20m, 4.69m })
            Code((await PutAsync($"{Invoices}/{invoiceId}", Hydrated(draft, unitPrice: price))).Body)
                .Should().Be("SALES_INVOICE_COMMERCIAL_DATA_LOCKED");

        List<Guid> entriesBefore;
        int cashBefore, invoicesBefore;
        await using (var db = Db(out var scope))
        using (scope)
        {
            entriesBefore = await db.JournalEntries.Select(e => e.Id).ToListAsync();
            cashBefore = await db.CashMovements.CountAsync();
            invoicesBefore = await db.SalesInvoices.CountAsync();
        }
        await PayAsync(invoiceId);
        (await DataAsync(PostAsync($"{Invoices}/{invoiceId}/authorize", new { }))).GetProperty("status").GetString().Should().Be("Authorized");
        var effects = await EffectsAsync();
        await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        Code((await PostAsync($"{Orders}/{Id(order)}/invoice", new { })).Body).Should().NotBe("OK");
        (await EffectsAsync()).Should().Be(effects, "repetir autorización o conversión no duplica efectos");

        await using var check = Db(out var checkScope);
        using var _ = checkScope;
        (await check.SalesInvoices.CountAsync()).Should().Be(invoicesBefore);
        (await check.SalesOrderInvoiceLinks.CountAsync(l => l.OrderId == Id(order))).Should().Be(1);
        var movements = await check.StockMovements.Where(m => m.SourceDocId == invoiceId).ToListAsync();
        movements.Sum(m => Math.Abs(m.Quantity)).Should().Be(15m);
        movements.Sum(m => Math.Abs(m.TotalCost ?? 0m)).Should().Be(6m, "15 unidades base × 0.40");
        (await AvailableAsync(item.Id)).Should().Be(25m);
        var cash = await check.CashMovements.OrderByDescending(m => m.CreatedAt).ToListAsync();
        cash.Count.Should().Be(cashBefore + 1);
        (cash[0].Amount, cash[0].ReferenceId).Should().Be((13.50m, (Guid?)invoiceId));
        var entries = await check.JournalEntries.Where(e => !entriesBefore.Contains(e.Id)).Select(e => e.Id).ToListAsync();
        var posted = await check.JournalEntryLines.Where(l => entries.Contains(l.JournalEntryId)).ToListAsync();
        posted.GroupBy(l => l.JournalEntryId).Should().OnlyContain(g => g.Sum(l => l.Debit) == g.Sum(l => l.Credit));
        posted.Select(l => (l.Debit, l.Credit)).Should().BeEquivalentTo(
            [(13.50m, 0m), (0.26m, 0m), (0m, 12m), (0m, 1.76m), (6m, 0m), (0m, 6m)]);
        Canonical((await DataAsync(GetAsync($"{Orders}/{Id(order)}"))).GetProperty("totals"))
            .Should().Be(Canonical(order.GetProperty("totals")), "el pedido no se reescribe");
    }

    [Fact]
    public async Task El_pedido_aplica_la_precedencia_y_el_piso_de_la_presentacion()
    {
        await SignInAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 1m);
        async Task Check(bool accepted, Guid? level, decimal price, Guid? customer = null)
        {
            var body = new { customerId = customer ?? _f.CustomerId, lines = new[] { Line(item.Id, 1m, price, _f.WarehouseId, packagingLevelId: level) }, agreedPrices = new[] { new { itemId = item.Id, packagingLevelId = level, unitPrice = price, listPrice = 6m } } };
            var reply = await PostAsync($"{Orders}/calculate", body);
            reply.Status.Should().Be(accepted ? HttpStatusCode.OK : HttpStatusCode.UnprocessableEntity, $"{price}: {reply.Body}");
        }

        async Task Resolves(Guid? level, decimal expected, Guid? customer = null)
        {
            Dec(await DataAsync(GetAsync(OrderPricingUrl(item, level, customer))), "presentationUnitPrice").Should().Be(expected);
            await Check(true, level, expected, customer);
            if (expected > 0m)
                await Check(false, level, expected - 0.01m, customer);
        }

        // Precio propio inferior al proporcional (3 / 6 / 24), por lista y regla de lista.
        await Resolves(null, 1m);
        await Resolves(item.Pack, 2.80m);
        await Resolves(item.Box, 5m);
        await Resolves(item.Bale, 18m);
        await Resolves(null, 0.95m, item.Wholesaler);
        await Resolves(item.Box, 4.70m, item.Wholesaler);
        await Resolves(item.Bale, 17.10m, item.Wholesaler);
        // Superior al proporcional, cero e inactivo.
        await SetPriceAsync(item.Box, null, 7m);
        await Resolves(item.Box, 7m);
        await SetPriceAsync(item.Box, item.List, 0m);
        await Resolves(item.Box, 0m, item.Wholesaler);
        await SetPriceAsync(item.Box, item.List, 4.70m, active: false);
        await SetPriceAsync(item.Box, null, 7m, active: false);
        await Resolves(item.Box, 6m);
        await Resolves(item.Box, 5.70m, item.Wholesaler);
        // Precio manual o acordado: se convierte entre presentaciones, no se sustituye.
        Dec(await DataAsync(GetAsync($"{OrderPricingUrl(item, item.Pack)}&sourceUnitPrice=9&sourcePackagingLevelId={item.Box}")), "presentationUnitPrice")
            .Should().Be(4.50m);
        // Mismo producto en varias presentaciones, cada una con su referencia.
        (await PostAsync($"{Orders}/calculate", new { customerId = _f.CustomerId, lines = new[] { Line(item.Id, 1m, 2.80m, packagingLevelId: item.Pack), Line(item.Id, 1m, 18m, packagingLevelId: item.Bale), Line(item.Id, 1m, 1m) } }))
            .Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// El pedido no registra si su precio nació de uno propio o del proporcional: un precio propio igual al
    /// proporcional y un pedido anterior a él son indistinguibles, y ambos se miden con el piso vigente.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Un_pedido_con_precio_igual_al_proporcional_no_elude_el_piso_vigente(bool independentWhenSaved)
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 40m);
        await SetPriceAsync(item.Box, null, 6m, active: independentWhenSaved);
        var order = await CreateOrderAsync(Line(item.Id, 1m, 6m, _f.WarehouseId, packagingLevelId: item.Box));
        Dec(order.GetProperty("lines")[0], "listPrice").Should().Be(6m, "coincide con el proporcional en ambos casos");
        await SetPriceAsync(item.Box, null, 7m);
        var before = await EffectsAsync();

        foreach (var step in new[] { "invoice-preview", "invoice" })
        {
            var rejected = await PostAsync($"{Orders}/{Id(order)}/{step}", new { });
            rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
            Message(rejected.Body).Should().Contain("descuento máximo permitido");
        }
        (await EffectsAsync()).Should().Be(before);
        await NoLinksAsync(Id(order));
        Dec((await DataAsync(GetAsync($"{Orders}/{Id(order)}"))).GetProperty("lines")[0], "unitPrice").Should().Be(6m, "no se sustituye");

        // Con el piso de nuevo al alcance se factura lo acordado; si sube después, tampoco lo elude el borrador.
        await SetPriceAsync(item.Box, null, 5.50m);
        var invoiceId = await InvoiceAsync(Id(order));
        var draft = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        Dec(draft.GetProperty("lines")[0], "unitPrice").Should().Be(6m);
        await SetPriceAsync(item.Box, null, 7m);
        (await PostAsync($"{Invoices}/calculate", new
        {
            customerId = _f.CustomerId, invoiceId, lines = new[] { SaleLine(item, item.Box, 1m, 6m) },
            agreedPrices = new[] { new { itemId = item.Id, packagingLevelId = item.Box, unitPrice = 6m, listPrice = 6m } },
        })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PutAsync($"{Invoices}/{invoiceId}", Hydrated(draft))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);

        await SetPriceAsync(item.Box, null, 6m);
        await PayAsync(invoiceId);
        (await DataAsync(PostAsync($"{Invoices}/{invoiceId}/authorize", new { }))).GetProperty("status").GetString().Should().Be("Authorized");
    }

    /// <summary>
    /// 0.33 la unidad: X = 0.5 (0.17) e Y = 3 (0.99). Convertir X a Y da 0.17 × 3 / 0.5 = 1.02, no 0.99: sin
    /// precios propios se conserva ese redondeo; si interviene uno, se propone el catálogo de la de destino.
    /// </summary>
    [Fact]
    public async Task El_cambio_de_presentacion_conserva_los_redondeos_salvo_que_intervenga_un_precio_propio()
    {
        await SignInAsync();
        var id = await CreateItemAsync(0.33m, null, configure: (i, by) => i.ReplacePackagingLevels(
            [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("X", 2, 0.5m, "PK", null, null, false, false, false),
             ("Y", 3, 3m, "CAJA", null, null, false, false, false)], by));
        Guid x, y;
        await using (var db = Db(out var scope))
        using (scope)
        {
            var levels = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == id)).PackagingLevels;
            (x, y) = (levels.Single(l => l.Level == 2).Id, levels.Single(l => l.Level == 3).Id);
        }
        async Task<decimal> Price(Guid? target, string source = "") =>
            Dec(await DataAsync(GetAsync($"{Orders}/items/{id}/pricing?customerId={_f.CustomerId}{(target is null ? "" : $"&packagingLevelId={target}")}{source}")), "presentationUnitPrice");
        string From(Guid level, string price, bool automatic) =>
            $"&sourceUnitPrice={price}&sourcePackagingLevelId={level}{(automatic ? "&sourcePriceIsAutomatic=true" : "")}";
        async Task SeedAsync(Guid level, decimal price)
        {
            await using var db = Db(out var scope);
            using var _ = scope;
            db.Add(ERP.Domain.Modules.Pricing.Entities.PresentationPrice.Create(_f.TenantId, _f.CompanyId, id, level, null, price, 2, Guid.NewGuid()));
            await db.SaveChangesAsync();
        }

        // Ninguna tiene precio propio: automático y manual se convierten igual, en ambos sentidos.
        (await Price(x), await Price(y)).Should().Be((0.17m, 0.99m));
        foreach (var automatic in new[] { true, false })
            (await Price(y, From(x, "0.17", automatic)), await Price(x, From(y, "1.02", automatic)), await Price(null, From(x, "0.17", automatic)))
                .Should().Be((1.02m, 0.17m, 0.34m));

        // Solo la de destino; después, vista desde ella, solo la de origen. El precio manual se convierte siempre.
        await SeedAsync(y, 0.90m);
        (await Price(y, From(x, "0.17", true)), await Price(y, From(x, "0.17", false))).Should().Be((0.90m, 1.02m));
        (await Price(x, From(y, "0.90", true)), await Price(x, From(y, "0.90", false))).Should().Be((0.17m, 0.15m));
        // Ajena a ambas presentaciones, no interviene.
        (await Price(null, From(x, "0.17", true))).Should().Be(0.34m);
        // Ambas.
        await SeedAsync(x, 0.16m);
        (await Price(x, From(y, "0.90", true)), await Price(y, From(x, "0.16", true)), await Price(y, From(x, "0.16", false)))
            .Should().Be((0.16m, 0.90m, 0.96m));
        // Inactivos no intervienen.
        await SetPriceAsync(x, null, 0.16m, active: false);
        await SetPriceAsync(y, null, 0.90m, active: false);
        (await Price(y, From(x, "0.17", true))).Should().Be(1.02m);

        // Declararlo automático no relaja nada: presentación de origen ajena o precio negativo se rechazan.
        foreach (var source in new[] { From(Guid.NewGuid(), "0.17", true), From(x, "-1", true) })
            (await GetAsync($"{Orders}/items/{id}/pricing?packagingLevelId={y}{source}")).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>ADR-049 D-1: la factura revalida el piso vigente; rechaza, nunca sustituye el precio acordado.</summary>
    [Fact]
    public async Task Si_el_catalogo_deja_lo_acordado_bajo_el_piso_se_rechaza_sin_persistir_nada()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 40m);
        var order = await CreateOrderAsync(Line(item.Id, 1m, 1m, _f.WarehouseId), Line(item.Id, 1m, 5m, _f.WarehouseId, packagingLevelId: item.Box));
        var foreign = await PricedItemAsync(maxDiscount: 0m, stock: 1m);
        await SetPriceAsync(item.Box, null, 5.50m);
        var before = await EffectsAsync();

        var rejected = await PostAsync($"{Orders}/{Id(order)}/invoice", new { });

        rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
        Message(rejected.Body).Should().Contain("descuento máximo permitido");
        (await EffectsAsync()).Should().Be(before);
        await NoLinksAsync(Id(order));
        (await DataAsync(GetAsync($"{Orders}/{Id(order)}"))).GetProperty("lines").EnumerateArray().Select(l => Dec(l, "unitPrice")).Should().Equal(1m, 5m);

        // Presentación ajena o desactivada: tampoco se guarda ni se factura.
        (await PostAsync(Orders, OrderPayload(Line(item.Id, 1m, 5m, _f.WarehouseId, packagingLevelId: foreign.Box)))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PostAsync(Orders, OrderPayload(Line(item.Id, 1m, 5.50m, Guid.NewGuid(), packagingLevelId: item.Box)))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        await SetPriceAsync(item.Box, null, 5m);
        await using (var db = Db(out var scope))
        using (scope)
        {
            var level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item.Id)).PackagingLevels.Single(l => l.Id == item.Box);
            db.Entry(level).Property(nameof(level.IsActive)).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        (await PostAsync($"{Orders}/{Id(order)}/invoice", new { })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await EffectsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Pedir_y_facturar_no_exige_permisos_de_Pricing_ni_expone_costos()
    {
        var item = await PricedItemAsync(maxDiscount: 10m, stock: 10m);
        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(SalesPermissions.View));
        (await GetAsync(OrderPricingUrl(item, item.Box))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(Orders, OrderPayload(Line(item.Id, 1m, 5m, _f.WarehouseId, packagingLevelId: item.Box)))).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(SalesOrderPermissions.View, SalesOrderPermissions.Create));
        var pricing = await DataAsync(GetAsync(OrderPricingUrl(item, item.Box, item.Wholesaler)));
        Dec(pricing, "presentationUnitPrice").Should().Be(4.70m);
        var order = await PricedOrderAsync(item.Wholesaler, Line(item.Id, 1m, 4.70m, _f.WarehouseId, packagingLevelId: item.Box));
        foreach (var body in new[] { pricing.GetRawText(), order.GetRawText() })
            body.ToLowerInvariant().Should().NotContain("cost").And.NotContain("margin").And.NotContain("ruleapplied");
        (await PostAsync($"{Orders}/{Id(order)}/invoice", new { })).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(SalesOrderPermissions.View, SalesOrderPermissions.Invoice,
            SalesPermissions.View, SalesPermissions.Create, CajaPermissions.Open));
        (await PostAsync("/api/v1/cash-sessions/open", new { cashRegisterId = await _f.CreateCashRegisterAsync(), openingAmount = 10m }))
            .Status.Should().Be(HttpStatusCode.Created);
        await InvoiceAsync(Id(order));
    }

    private static string OrderPricingUrl(PricedItem item, Guid? level, Guid? customer = null) =>
        PricingUrl(item, level, customer).Replace(Invoices, Orders);

    private static decimal Exact(JsonElement node, string name) =>
        decimal.Parse(node.GetProperty(name).ToString(), System.Globalization.CultureInfo.InvariantCulture);

    private async Task<JsonElement> PricedOrderAsync(Guid customerId, params object[] lines)
    {
        var reply = await PostAsync(Orders, new
        {
            orderDate = Today(), customerId, paymentTermId = _f.CashPaymentTermId, clientRequestId = Guid.NewGuid(), lines,
        });
        reply.Status.Should().Be(HttpStatusCode.Created, reply.Body);
        return Data(reply.Body);
    }
}
