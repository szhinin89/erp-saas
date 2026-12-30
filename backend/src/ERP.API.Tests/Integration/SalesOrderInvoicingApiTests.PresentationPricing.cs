using System.Net;
using System.Text.Json;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PRICING-PRESENTATIONS-01 F4-A — Facturación y POS con precios independientes por presentación y lista:
/// resolución, piso comercial, aislamiento, permisos y efectos de la venta, sobre PostgreSQL y HTTP reales.
/// </summary>
public sealed partial class SalesOrderInvoicingApiTests
{
    /// <summary>Unidad 1.00 / Paquete ×3 2.80 / Caja ×6 5.00 / Paca ×24 18.00 y su lista mayorista.</summary>
    private sealed record PricedItem(Guid Id, Guid Unit, Guid Pack, Guid Box, Guid Bale, Guid List, Guid Wholesaler);

    [Fact]
    public async Task Venta_con_precios_independientes_registra_precio_impuestos_inventario_costo_asiento_y_cobro_una_sola_vez()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 40m, unitCost: 0.40m);
        (await PriceAsync(item, null), await PriceAsync(item, item.Unit), await PriceAsync(item, item.Pack),
            await PriceAsync(item, item.Box), await PriceAsync(item, item.Bale)).Should().Be((1m, 1m, 2.80m, 5m, 18m));

        // 2 cajas con 10 % de descuento manual + 1 unidad + 1 paquete = 16 unidades base.
        var lines = new[] { SaleLine(item, item.Box, 2m, 5m, 10m), SaleLine(item, null, 1m, 1m), SaleLine(item, item.Pack, 1m, 2.80m) };
        var totals = (await DataAsync(PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines }))).GetProperty("totals");
        (Dec(totals, "subtotal"), Dec(totals, "totalDiscount"), Dec(totals, "taxableBase"), Dec(totals, "totalTax"), Dec(totals, "totalAmount"))
            .Should().Be((13.80m, 1m, 12.80m, 1.92m, 14.72m));

        List<Guid> entriesBefore;
        int cashBefore;
        await using (var db = Db(out var scope))
        using (scope)
        {
            entriesBefore = await db.JournalEntries.Select(e => e.Id).ToListAsync();
            cashBefore = await db.CashMovements.CountAsync();
        }
        var draft = await SaleAsync(_f.CustomerId, lines, payment: 14.72m);
        var invoiceId = Id(draft);
        var authorized = await DataAsync(PostAsync($"{Invoices}/{invoiceId}/authorize", new { }));
        authorized.GetProperty("status").GetString().Should().Be("Authorized");
        var effects = await EffectsAsync();
        await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        (await EffectsAsync()).Should().Be(effects, "repetir la autorización no duplica efectos");

        // Un cambio posterior del catálogo no altera el documento.
        await SetPriceAsync(item.Box, null, 9m);
        var saved = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        Dec(saved, "grandTotal").Should().Be(14.72m);
        saved.GetProperty("lines").EnumerateArray()
            .Select(l => (Dec(l, "unitPrice"), Dec(l, "quantity"), decimal.Parse(l.GetProperty("quantityInBaseUom").ToString(), System.Globalization.CultureInfo.InvariantCulture),
                Dec(l, "listPriceAtSale"), l.GetProperty("pricingSource").GetString()))
            .Should().Equal(
                (5m, 2m, 12m, 5m, "GeneralPresentationPrice"),
                (1m, 1m, 1m, 1m, "BaseSalePrice"),
                (2.80m, 1m, 3m, 2.80m, "GeneralPresentationPrice"));

        await using var check = Db(out var checkScope);
        using var _ = checkScope;
        var movements = await check.StockMovements.Where(m => m.SourceDocId == invoiceId).ToListAsync();
        movements.Sum(m => Math.Abs(m.Quantity)).Should().Be(16m);
        movements.Sum(m => Math.Abs(m.TotalCost ?? 0m)).Should().Be(6.40m, "16 unidades base × 0.40");
        (await AvailableAsync(item.Id)).Should().Be(24m);
        var cash = await check.CashMovements.OrderByDescending(m => m.CreatedAt).ToListAsync();
        cash.Count.Should().Be(cashBefore + 1);
        (cash[0].Amount, cash[0].ReferenceId).Should().Be((14.72m, (Guid?)invoiceId));
        var entries = await check.JournalEntries.Where(e => !entriesBefore.Contains(e.Id)).Select(e => e.Id).ToListAsync();
        var posted = await check.JournalEntryLines.Where(l => entries.Contains(l.JournalEntryId)).ToListAsync();
        entries.Should().NotBeEmpty();
        posted.GroupBy(l => l.JournalEntryId).Should().OnlyContain(g => g.Sum(l => l.Debit) == g.Sum(l => l.Credit));
        // Ingreso bruto y descuento se registran por separado: 13.80 − 1.00 = 12.80 de base.
        posted.Select(l => (l.Debit, l.Credit)).Should().BeEquivalentTo(
            [(14.72m, 0m), (1.00m, 0m), (0m, 13.80m), (0m, 1.92m), (6.40m, 0m), (0m, 6.40m)]);
    }

    [Fact]
    public async Task Existencias_acumuladas_insuficientes_no_dejan_efectos_parciales()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 14m);
        // 12 + 3 = 15 > 14: cada línea cabe por separado, el acumulado no.
        var draft = await SaleAsync(_f.CustomerId, [SaleLine(item, item.Box, 2m, 5m), SaleLine(item, item.Pack, 1m, 2.80m)], payment: 14.72m);
        var before = await EffectsAsync();

        var reply = await PostAsync($"{Invoices}/{Id(draft)}/authorize", new { });

        reply.Status.Should().Be(HttpStatusCode.UnprocessableEntity, reply.Body);
        (await EffectsAsync()).Should().Be(before);
        (await DataAsync(GetAsync($"{Invoices}/{Id(draft)}"))).GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task El_cambio_de_cliente_resuelve_cada_presentacion_en_su_lista_y_respeta_estado_y_cero()
    {
        await SignInAsync();
        var item = await PricedItemAsync(maxDiscount: null, stock: 1m);

        // Mayorista: precio propio en la lista (final, sin regla) o, para la unidad, la regla −5 %.
        (await PriceAsync(item, null, item.Wholesaler), await PriceAsync(item, item.Pack, item.Wholesaler),
            await PriceAsync(item, item.Box, item.Wholesaler), await PriceAsync(item, item.Bale, item.Wholesaler))
            .Should().Be((0.95m, 2.60m, 4.70m, 17.10m), "la paca no tiene precio de lista: 18.00 −5 %");
        var box = await DataAsync(GetAsync(PricingUrl(item, item.Box, item.Wholesaler)));
        (Dec(box, "unitPrice"), Dec(box, "basePrice"), box.GetProperty("priceListId").GetGuid(), box.GetProperty("discountDescription").ValueKind)
            .Should().Be((0.95m, 1m, item.List, JsonValueKind.Null));

        var preview = (await DataAsync(PostAsync($"{Invoices}/pricing/repricing-preview", new
        {
            oldCustomerId = _f.CustomerId,
            newCustomerId = item.Wholesaler,
            lines = new Guid?[] { null, item.Pack, item.Box, item.Bale, item.Box }.Select(l => new { itemId = item.Id, packagingLevelId = l }),
        }))).EnumerateArray().ToList();
        preview.Select(p => (Dec(p, "newPresentationUnitPrice"), Dec(p, "oldResolvedPrice"), Dec(p, "newResolvedPrice"), p.GetProperty("changed").GetBoolean()))
            .Should().Equal((0.95m, 1m, 0.95m, true), (2.60m, 1m, 0.95m, true), (4.70m, 1m, 0.95m, true), (17.10m, 1m, 0.95m, true));

        await SetPriceAsync(item.Box, item.List, 0m);
        (await PriceAsync(item, item.Box, item.Wholesaler)).Should().Be(0m, "cero es un precio");
        await SetPriceAsync(item.Box, item.List, 4.70m, active: false);
        (await PriceAsync(item, item.Box, item.Wholesaler)).Should().Be(4.75m, "inactivo no participa: 5.00 −5 %");
        await SetPriceAsync(item.Box, null, 5m, active: false);
        (await PriceAsync(item, item.Box)).Should().Be(6m, "proporcional");
    }

    [Fact]
    public async Task El_piso_usa_el_precio_de_la_presentacion_y_no_se_elude_por_la_API()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 10m, stock: 100m);
        async Task Check(HttpStatusCode expected, object line, Guid? customer = null)
        {
            var body = new { customerId = customer ?? _f.CustomerId, lines = new[] { line }, fromSalesOrder = true, issueDate = Today(), paymentTermId = _f.CashPaymentTermId };
            var calculated = await PostAsync($"{Invoices}/calculate", body);
            var created = await PostAsync(Invoices, body);
            calculated.Status.Should().Be(expected, calculated.Body);
            created.Status.Should().Be(expected == HttpStatusCode.OK ? HttpStatusCode.Created : expected, created.Body);
        }

        await Check(HttpStatusCode.OK, SaleLine(item, item.Box, 1m, 4.50m));
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item, item.Box, 1m, 4.49m));
        await Check(HttpStatusCode.OK, SaleLine(item, item.Box, 1m, 4.23m), item.Wholesaler);
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item, item.Box, 1m, 4.22m), item.Wholesaler);
        await Check(HttpStatusCode.OK, SaleLine(item, item.Box, 1m, 9m)); // precio manual superior
        // Precio de caja declarado sobre una paca, presentación de otro ítem, inexistente e ítem ajeno.
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item, item.Bale, 1m, 5m));
        var other = await PricedItemAsync(maxDiscount: 10m, stock: 1m);
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item, other.Box, 1m, 5m));
        (await GetAsync(PricingUrl(item, other.Box))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var foreign = await CreateItemInAnotherCompanyAsync();
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item with { Id = foreign }, null, 1m, 5m));
        (await GetAsync(PricingUrl(item with { Id = foreign }, null))).Status.Should().Be(HttpStatusCode.NotFound);
        (await DataAsync(PostAsync($"{Invoices}/pricing/repricing-preview", new { lines = new[] { new { itemId = foreign } } })))
            .GetArrayLength().Should().Be(0);
        (await PostAsync($"{Invoices}/pricing/repricing-preview", new { lines = new[] { new { itemId = item.Id, packagingLevelId = other.Box } } }))
            .Status.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Presentación desactivada.
        await using (var db = Db(out var scope))
        using (scope)
        {
            var level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item.Id)).PackagingLevels.Single(l => l.Id == item.Box);
            db.Entry(level).Property(nameof(level.IsActive)).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Check(HttpStatusCode.UnprocessableEntity, SaleLine(item, item.Box, 1m, 5m));
        (await GetAsync(PricingUrl(item, item.Box))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>La lista de otra empresa o de otro tenant asignada al mismo cliente nunca interviene.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Datos_de_otra_empresa_u_otro_tenant_no_intervienen(bool otherTenant)
    {
        await SignInAsync();
        var item = await PricedItemAsync(maxDiscount: null, stock: 1m);
        Guid foreignItem, foreignLevel, customer;
        await using (var db = Db(out var scope))
        using (scope)
        {
            var by = Guid.NewGuid();
            var tenant = _f.TenantId;
            if (otherTenant)
            {
                var created = ERP.Domain.Tenants.Entities.Tenant.Create("Ajeno", $"aj-{Guid.NewGuid():N}"[..20], by);
                db.Add(created);
                await db.SaveChangesAsync();
                tenant = created.Id;
            }
            var company = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(tenant, $"177{Guid.NewGuid():N}"[..13], "Ajena S.A.", createdBy: by);
            db.Add(company);
            var type = ItemTypeDefinition.Create(tenant, $"T{Guid.NewGuid():N}"[..8], "Tipo", 1, by);
            db.Add(type);
            var partner = BusinessPartner.Create(tenant, "06", $"P{Guid.NewGuid():N}"[..12], 1, "Cliente ajeno", by);
            db.Add(partner);
            await db.SaveChangesAsync();
            customer = partner.Id;
            var list = PriceList.Create(tenant, company.Id, "AJENA", "AJENA", "USD", true, by, null, null, PricingRuleType.PercentDiscount, 90m);
            db.Add(list);
            db.Add(PriceListCustomer.Create(tenant, company.Id, list.Id, customer, by));
            var sku = $"AJ-{Guid.NewGuid():N}"[..14];
            var foreign = Item.Create(tenant, sku, sku, sku, type.Id, "UNIT",
                ERP.Domain.Modules.Items.ValueObjects.ItemTaxConfig.Create(_f.VatCode, null),
                ERP.Domain.Modules.Items.ValueObjects.ItemSaleConfig.Create(isForSale: true),
                ERP.Domain.Modules.Items.ValueObjects.ItemStockConfig.Create(stockControlEnabled: false), by, baseSalePrice: 1m, companyId: company.Id);
            foreign.ReplacePackagingLevels([("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("CAJA", 2, 6m, "CAJA", null, null, false, false, false)], by);
            db.Add(foreign);
            await db.SaveChangesAsync();
            (foreignItem, foreignLevel) = (foreign.Id, foreign.PackagingLevels.Single(l => l.Level == 2).Id);
        }

        (await PriceAsync(item, item.Box, customer)).Should().Be(5m);
        (await GetAsync(PricingUrl(item with { Id = foreignItem }, foreignLevel))).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync(PricingUrl(item, foreignLevel))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var sale = await PostAsync(Invoices, new { customerId = customer, issueDate = Today(), lines = new[] { SaleLine(item, item.Box, 1m, 5m) } });
        ((int)sale.Status).Should().BeOneOf([404, 422], sale.Body);
    }

    [Fact]
    public async Task Vender_no_exige_permisos_de_Pricing_y_consultar_exige_permiso_de_ventas()
    {
        var item = await PricedItemAsync(maxDiscount: 10m, stock: 10m);
        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync());
        (await GetAsync(PricingUrl(item, item.Box))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync($"{Invoices}/calculate", new { lines = new[] { SaleLine(item, item.Box, 1m, 5m) } })).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync($"{Invoices}/pricing/repricing-preview", new { lines = new[] { new { itemId = item.Id } } })).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(SalesPermissions.View, SalesPermissions.Create, SalesPermissions.Update,
            ERP.Domain.Kernel.Permissions.CajaPermissions.Open));
        (await PostAsync("/api/v1/cash-sessions/open", new { cashRegisterId = await _f.CreateCashRegisterAsync(), openingAmount = 10m }))
            .Status.Should().Be(HttpStatusCode.Created);
        var pricing = await DataAsync(GetAsync(PricingUrl(item, item.Box, item.Wholesaler)));
        Dec(pricing, "presentationUnitPrice").Should().Be(4.70m);
        pricing.EnumerateObject().Select(p => p.Name.ToLowerInvariant()).Should().NotContain(n => n.Contains("cost") || n.Contains("margin") || n.Contains("rule"));
        var draft = await SaleAsync(item.Wholesaler, [SaleLine(item, item.Box, 1m, 4.70m)], payment: 5.41m);
        (await PostAsync($"{Invoices}/{Id(draft)}/authorize", new { })).Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync($"/api/v1/items/{item.Id}/presentation-prices", new { packagingLevelId = item.Box, price = 1m }))
            .Status.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Pedidos conserva su referencia proporcional (F4-B): un precio independiente superior no cambia el pedido
    /// ni impide facturarlo; la misma línea en una venta directa sí queda sujeta al nuevo piso.
    /// </summary>
    [Fact]
    public async Task Un_pedido_con_precio_proporcional_se_factura_aunque_la_presentacion_tenga_precio_propio_superior()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 40m);
        await SetPriceAsync(item.Box, null, 7m);
        Dec(await DataAsync(GetAsync($"{Orders}/items/{item.Id}/pricing?packagingLevelId={item.Box}")), "presentationUnitPrice").Should().Be(6m);

        var line = SaleLine(item, item.Box, 1m, 6m);
        (await PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { line } })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var order = await CreateOrderAsync(Line(item.Id, 1m, 6m, _f.WarehouseId, packagingLevelId: item.Box));
        var invoiceId = await InvoiceAsync(Id(order));
        await DataAsync(PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { line }, invoiceId }));
        await PayAsync(invoiceId);
        await DataAsync(PostAsync($"{Invoices}/{invoiceId}/authorize", new { }));

        // Un borrador directo no obtiene la referencia del pedido.
        var direct = await SaleAsync(_f.CustomerId, [SaleLine(item, item.Box, 1m, 7m)]);
        (await PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { line }, invoiceId = Id(direct) }))
            .Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>Sin precios independientes, precio y piso coinciden con la ruta proporcional anterior (la de Pedidos).</summary>
    [Theory]
    [InlineData(1.25, 12, 0)]
    [InlineData(0.33, 0.5, 0)]
    [InlineData(0.33, 0.7, 0)]
    [InlineData(1.99, 0.333333, 7.5)]
    public async Task Sin_precio_independiente_hay_paridad_exacta_con_la_referencia_proporcional(decimal basePrice, decimal factor, decimal maxDiscount)
    {
        await SignInAsync();
        var id = await CreateItemAsync(basePrice, maxDiscount, configure: (i, by) => i.ReplacePackagingLevels(
            [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("OTRA", 2, factor, "CAJA", null, null, false, false, false)], by));
        Guid level;
        await using (var db = Db(out var scope))
        using (scope)
            level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == id)).PackagingLevels.Single(l => l.Level == 2).Id;
        var item = new PricedItem(id, Guid.Empty, Guid.Empty, level, Guid.Empty, Guid.Empty, Guid.Empty);

        var price = await PriceAsync(item, level);
        price.Should().Be(Dec(await DataAsync(GetAsync($"{Orders}/items/{id}/pricing?packagingLevelId={level}")), "presentationUnitPrice"));
        for (var candidate = Math.Max(0m, price - 0.02m); candidate <= price + 0.01m; candidate += 0.01m)
        {
            var sale = await PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { SaleLine(item, level, 1m, candidate) } });
            var order = await PostAsync($"{Orders}/calculate", new { customerId = _f.CustomerId, lines = new[] { Line(id, 1m, candidate, _f.WarehouseId, packagingLevelId: level) } });
            sale.Status.Should().Be(order.Status, $"{candidate}: {sale.Body}");
        }
    }

    // ── Datos ────────────────────────────────────────────────────────────

    private static decimal Dec(JsonElement node, string name) => node.GetProperty(name).GetDecimal();

    private static string PricingUrl(PricedItem item, Guid? level, Guid? customer = null) =>
        $"{Invoices}/items/{item.Id}/pricing?_=1"
        + (level is null ? "" : $"&packagingLevelId={level}")
        + (customer is null ? "" : $"&customerId={customer}");

    private async Task<decimal> PriceAsync(PricedItem item, Guid? level, Guid? customer = null) =>
        Dec(await DataAsync(GetAsync(PricingUrl(item, level, customer))), "presentationUnitPrice");

    private object SaleLine(PricedItem item, Guid? level, decimal quantity, decimal unitPrice, decimal discountPct = 0m) =>
        new
        {
            itemId = item.Id,
            description = "Producto con presentaciones",
            quantity,
            unitPrice,
            vatCode = _f.VatCode,
            discountPct,
            warehouseId = _f.WarehouseId,
            packagingLevelId = level,
        };

    private async Task<JsonElement> SaleAsync(Guid customerId, object[] lines, decimal? payment = null)
    {
        var reply = await PostAsync(Invoices, new
        {
            customerId,
            issueDate = Today(),
            paymentTermId = _f.CashPaymentTermId,
            lines,
            payments = payment is null ? null : new[] { new { paymentMethodId = _f.PaymentMethodId, amount = payment } },
        });
        reply.Status.Should().Be(HttpStatusCode.Created, reply.Body);
        return Data(reply.Body);
    }

    private async Task SetPriceAsync(Guid level, Guid? list, decimal price, bool active = true)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var row = await db.PresentationPrices.SingleAsync(p => p.PackagingLevelId == level && p.PriceListId == list);
        db.Entry(row).Property(nameof(row.Price)).CurrentValue = price;
        db.Entry(row).Property(nameof(row.IsActive)).CurrentValue = active;
        await db.SaveChangesAsync();
    }

    private async Task<PricedItem> PricedItemAsync(decimal? maxDiscount, decimal stock, decimal unitCost = 1m)
    {
        var id = await CreateItemAsync(1m, maxDiscount, configure: (i, by) => i.ReplacePackagingLevels(
            [
                ("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true),
                ("PAQUETE X3", 2, 3m, "PK", null, null, false, false, false),
                ("CAJA X6", 3, 6m, "CAJA", null, null, false, false, false),
                ("PACA X24", 4, 24m, "PACA", null, null, false, false, false),
            ], by));
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var levels = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == id)).PackagingLevels.ToDictionary(l => l.Level, l => l.Id);
        var code = $"M{Guid.NewGuid():N}"[..10];
        var list = PriceList.Create(_f.TenantId, _f.CompanyId, code, "Mayorista", "USD", false, by, null, null, PricingRuleType.PercentDiscount, 5m);
        var customer = BusinessPartner.Create(_f.TenantId, "06", $"P{Guid.NewGuid():N}"[..12], 1, "Cliente mayorista", by);
        db.AddRange(list, customer);
        await db.SaveChangesAsync();
        db.Add(BusinessPartnerRole.Create(_f.TenantId, customer.Id, RoleType.Customer, by));
        db.Add(PriceListCustomer.Create(_f.TenantId, _f.CompanyId, list.Id, customer.Id, by));
        db.Add(PriceListItem.Create(_f.TenantId, _f.CompanyId, list.Id, id, by));
        await db.SaveChangesAsync();
        foreach (var (level, target, price) in new[] { (2, (Guid?)null, 2.80m), (3, null, 5m), (4, null, 18m), (2, list.Id, 2.60m), (3, list.Id, 4.70m) })
            db.Add(PresentationPrice.Create(_f.TenantId, _f.CompanyId, id, levels[level], target, price, 2, by));
        await db.SaveChangesAsync();
        var repository = scope.ServiceProvider.GetRequiredService<IStockRepository>();
        await repository.AppendMovementAsync(_f.TenantId, _f.CompanyId, id, _f.WarehouseId, StockMovementType.PurchaseEntry, stock, "UNIT",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)), "STOCK-PRESENTACIONES", null, null, by, unitCost: unitCost);
        await repository.SaveChangesWithSequenceRetryAsync();
        return new(id, levels[1], levels[2], levels[3], levels[4], list.Id, customer.Id);
    }
}
