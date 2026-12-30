using System.Diagnostics;
using System.Net;
using System.Text.Json;
using ERP.Application.Common;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PRICING-PRESENTATIONS-01 F4-C — búsqueda y códigos de barras de Facturación, POS y Pedidos con precios
/// por presentación, sobre PostgreSQL y HTTP reales.
/// </summary>
public sealed partial class SalesOrderInvoicingApiTests
{
    private sealed record Codes(string Sku, string Product, string Pack, string Box, string Bale);

    [Fact]
    public async Task La_busqueda_identifica_la_presentacion_y_su_precio_es_el_que_se_propone_y_se_valida_al_guardar()
    {
        await SignInAndOpenCashAsync();
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 200m);
        var codes = await CodesAsync(item);

        async Task Check(string query, Guid? level, decimal unit, decimal final, decimal list, string? listName, bool promo, Guid? customer = null)
        {
            foreach (var root in new[] { Invoices, Orders })
            {
                var row = await FindAsync(root, query, item.Id, customer ?? _f.CustomerId);
                (row.GetProperty("matchedPackagingLevelId").ToString()).Should().Be(level?.ToString() ?? "", query);
                var price = row.GetProperty("presentationPrice");
                (price.GetProperty("packagingLevelId").ToString(), Dec(price, "unitPrice"), Dec(price, "finalPrice"), Dec(price, "listPrice"))
                    .Should().Be((level?.ToString() ?? "", unit, final, list), $"{root} {query}");
                price.GetProperty("priceListName").GetString().Should().Be(listName);
                (price.GetProperty("discountDescription").ValueKind == JsonValueKind.String).Should().Be(promo, "un precio propio no es promoción");
                // Los precios anteriores siguen siendo por unidad base.
                (Dec(row, "salePriceWithoutTax"), Dec(row, "finalSalePrice")).Should().Be((1m, 1.15m));

                // El mismo precio al agregar la línea, y el único mínimo que admite el cálculo sin descuento.
                Dec(await DataAsync(GetAsync(PricingUrl(item, level, customer).Replace(Invoices, root))), "presentationUnitPrice").Should().Be(unit);
                object Body(decimal value) => new { customerId = customer ?? _f.CustomerId, lines = new[] { SaleLine(item, level, 1m, value) } };
                Dec((await DataAsync(PostAsync($"{root}/calculate", Body(unit)))).GetProperty("totals"), "totalAmount").Should().Be(final);
                if (unit > 0m)
                    (await PostAsync($"{root}/calculate", Body(unit - 0.01m))).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
            }
        }

        // SKU y código del producto: selección inicial en unidad base. Código propio: su presentación.
        await Check(codes.Sku, null, 1m, 1.15m, 1m, null, false);
        await Check(codes.Product, null, 1m, 1.15m, 1m, null, false);
        await Check(codes.Pack, item.Pack, 2.80m, 3.22m, 2.80m, null, false);
        await Check(codes.Box, item.Box, 5m, 5.75m, 5m, null, false);
        await Check($"  {codes.Bale} ", item.Bale, 18m, 20.70m, 18m, null, false);
        // Cliente mayorista: regla de la lista en la unidad y la paca; precio propio en paquete y caja.
        await Check(codes.Product, null, 0.95m, 1.09m, 1m, "Mayorista", true, item.Wholesaler);
        await Check(codes.Pack, item.Pack, 2.60m, 2.99m, 2.60m, "Mayorista", false, item.Wholesaler);
        await Check(codes.Box, item.Box, 4.70m, 5.41m, 4.70m, "Mayorista", false, item.Wholesaler);
        await Check(codes.Bale, item.Bale, 17.10m, 19.67m, 18m, "Mayorista", true, item.Wholesaler);
        // Cero es un precio; inactivos no participan y queda el proporcional.
        await SetPriceAsync(item.Box, item.List, 0m);
        await Check(codes.Box, item.Box, 0m, 0m, 0m, "Mayorista", false, item.Wholesaler);
        await SetPriceAsync(item.Box, item.List, 4.70m, active: false);
        await SetPriceAsync(item.Box, null, 5m, active: false);
        await Check(codes.Box, item.Box, 6m, 6.90m, 6m, null, false);
        await Check(codes.Box, item.Box, 5.70m, 6.56m, 6m, "Mayorista", true, item.Wholesaler);

        // Por nombre, el mismo resultado que por SKU.
        (await DataAsync(GetAsync($"{Invoices}/item-search?q=Producto%20con%20presentaciones&pageSize=20"))).GetArrayLength().Should().BeGreaterThan(0);
        // Código inexistente: nada que agregar.
        foreach (var root in new[] { Invoices, Orders })
            (await DataAsync(GetAsync($"{root}/item-search?q={Ean13()}X"))).GetArrayLength().Should().Be(0);

        // Lo encontrado se guarda tal cual en Facturación y en Pedidos.
        var found = await FindAsync(Invoices, codes.Pack, item.Id, item.Wholesaler);
        var proposed = Dec(found.GetProperty("presentationPrice"), "unitPrice");
        var draft = await SaleAsync(item.Wholesaler, [SaleLine(item, item.Pack, 1m, proposed)]);
        Dec(draft, "grandTotal").Should().Be(Dec(found.GetProperty("presentationPrice"), "finalPrice"));
        var order = await PricedOrderAsync(item.Wholesaler, Line(item.Id, 1m, proposed, _f.WarehouseId, packagingLevelId: item.Pack));
        Dec(order.GetProperty("lines")[0], "unitPrice").Should().Be(2.60m);
    }

    [Fact]
    public async Task Presentacion_inactiva_bodega_ajena_y_datos_de_otra_empresa_no_se_ofrecen_y_los_costos_no_se_exponen()
    {
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 5m);
        var codes = await CodesAsync(item);
        // Mismo código en una presentación de otra empresa.
        var foreignCode = Ean13();
        var foreign = await CreateItemInAnotherCompanyAsync();
        await using (var db = Db(out var scope))
        using (scope)
        {
            var other = await db.Items.IgnoreQueryFilters().SingleAsync(i => i.Id == foreign);
            var level = ItemPackagingLevel.Create(foreign, other.TenantId, null, "CAJA AJENA", 9, 6m, "CAJA", foreignCode, null, false, false, false, Guid.NewGuid());
            db.Add(level);
            db.Entry(level).Property<Guid>("CompanyId").CurrentValue = other.CompanyId;
            await db.SaveChangesAsync();
        }

        // Sin permiso de Pricing: Pedidos con el suyo y Facturación con el suyo; sin ninguno, 403.
        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync());
        foreach (var root in new[] { Invoices, Orders })
            (await GetAsync($"{root}/item-search?q={codes.Box}")).Status.Should().Be(HttpStatusCode.Forbidden);
        foreach (var (root, permission) in new[] { (Invoices, SalesPermissions.View), (Orders, SalesOrderPermissions.Create) })
        {
            _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync(permission));
            var row = await FindAsync(root, codes.Box, item.Id, item.Wholesaler);
            Dec(row.GetProperty("presentationPrice"), "unitPrice").Should().Be(4.70m);
            row.GetProperty("presentationPrice").EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
                ["packagingLevelId", "listPrice", "unitPrice", "finalPrice", "priceListName", "discountDescription"]);
            if (root == Orders)
                row.GetRawText().Should().NotContainEquivalentOf("cost");

            (await DataAsync(GetAsync($"{root}/item-search?q={foreignCode}"))).GetArrayLength().Should().Be(0);
            (await GetAsync($"{root}/item-search?q={codes.Box}&warehouseId={Guid.NewGuid()}")).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        }

        await using (var db = Db(out var scope))
        using (scope)
        {
            var level = (await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item.Id)).PackagingLevels.Single(l => l.Id == item.Box);
            db.Entry(level).Property(nameof(level.IsActive)).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        (await DataAsync(GetAsync($"{Orders}/item-search?q={codes.Box}"))).GetArrayLength().Should().Be(0);
        var bySku = await FindAsync(Orders, codes.Sku, item.Id, _f.CustomerId);
        bySku.GetProperty("packagingLevels").EnumerateArray().Select(l => l.GetProperty("id").GetGuid())
            .Should().Equal([item.Unit, item.Pack, item.Bale], "la inactiva tampoco se ofrece para elegirla a mano");
    }

    /// <summary>IRBPNR es por unidad base: el total de la presentación lo cobra por su factor, como la factura.</summary>
    [Fact]
    public async Task El_precio_final_de_la_presentacion_incluye_sus_impuestos_especiales()
    {
        await SignInAsync();
        await using var responsibility = await ResponsibleForAsync("3", "5");
        var item = await PricedItemAsync(maxDiscount: 0m, stock: 1m);
        var codes = await CodesAsync(item);
        await using (var db = Db(out var scope))
        using (scope)
        {
            foreach (var (category, code) in new[] { ("3", "3054"), ("5", "5001") })
                db.Add(ItemSpecialTaxConfiguration.Create(item.Id, _f.TenantId, category, code, Guid.NewGuid()));
            await db.SaveChangesAsync();
        }

        var price = (await FindAsync(Invoices, codes.Box, item.Id, _f.CustomerId)).GetProperty("presentationPrice");

        // 5.00 + ICE 10 % 0.50 + IVA 15 % de 5.50 = 0.83 + IRBPNR 6 × 0.02 = 0.12.
        (Dec(price, "unitPrice"), Dec(price, "finalPrice")).Should().Be((5m, 6.45m));
        Dec((await DataAsync(PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { SaleLine(item, item.Box, 1m, 5m) } })))
            .GetProperty("totals"), "totalAmount").Should().Be(6.45m);
    }

    /// <summary>Sin precios propios el resultado es el proporcional, con los mismos redondeos que la línea.</summary>
    [Theory]
    [InlineData(1.25, 12)]
    [InlineData(0.33, 0.7)]
    [InlineData(1.99, 0.333333)]
    public async Task Sin_precio_propio_la_busqueda_conserva_el_precio_proporcional(decimal basePrice, decimal factor)
    {
        await SignInAsync();
        var code = Ean13();
        var id = await CreateItemAsync(basePrice, configure: (i, by) => i.ReplacePackagingLevels(
            [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("OTRA", 2, factor, "CAJA", code, null, false, false, false)], by));

        var price = (await FindAsync(Invoices, code, id, _f.CustomerId)).GetProperty("presentationPrice");

        var expected = Math.Round(basePrice * factor, 2, MidpointRounding.AwayFromZero);
        (Dec(price, "unitPrice"), Dec(price, "listPrice"), Dec(price, "finalPrice"))
            .Should().Be((expected, expected, Math.Round(expected * 1.15m, 2, MidpointRounding.AwayFromZero)));
    }

    [Fact]
    public async Task La_cantidad_de_consultas_no_depende_de_la_cantidad_de_resultados()
    {
        await SignInAsync();
        var name = $"Lote {Guid.NewGuid():N}";
        for (var i = 0; i < 6; i++)
            await CreateItemAsync(1m + i, configure: (x, by) => x.ReplacePackagingLevels(
                [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("CAJA", 2, 6m, "CAJA", null, null, false, false, false)], by), name: name);

        async Task<(int Rows, int Commands)> SearchAsync(int pageSize)
        {
            using var scope = _f.CreateDbScope();
            using var counter = new CommandCounter();
            // Fuera de HTTP no hay sucursal activa: solo ella se sustituye; lo demás es lo registrado.
            var handler = ActivatorUtilities.CreateInstance<SearchItemsForInvoiceHandler>(scope.ServiceProvider, new ActiveBranch(_f.BranchId));
            var found = await handler.Handle(new(name, _f.WarehouseId, pageSize, _f.CustomerId), CancellationToken.None);
            found.IsSuccess.Should().BeTrue(found.Error);
            found.Value!.Should().OnlyContain(r => r.PresentationPrice != null && r.PresentationPrice.FinalPrice != null);
            return (found.Value!.Count, counter.Count);
        }

        await SearchAsync(1); // calienta las lecturas con caché propia
        var one = await SearchAsync(1);
        var many = await SearchAsync(6);

        (one.Rows, many.Rows).Should().Be((1, 6));
        one.Commands.Should().BeGreaterThan(0);
        many.Commands.Should().Be(one.Commands);
    }

    // ── Datos ────────────────────────────────────────────────────────────

    /// <summary>Códigos propios del producto (variante), del paquete, de la caja y de la paca.</summary>
    private async Task<Codes> CodesAsync(PricedItem item)
    {
        var (product, pack, box, bale) = (Ean13(), Ean13(), Ean13(), Ean13());
        await using var db = Db(out var scope);
        using var _ = scope;
        var saved = await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == item.Id);
        foreach (var (level, code) in new[] { (item.Pack, pack), (item.Box, box), (item.Bale, bale) })
            db.Entry(saved.PackagingLevels.Single(l => l.Id == level)).Property(nameof(ItemPackagingLevel.Barcode)).CurrentValue = code;
        var variant = saved.AddVariant([], null, 0, Guid.NewGuid());
        variant.AddBarcode(product, "EAN13", _f.TenantId, Guid.NewGuid(), isPrimary: true);
        db.Add(variant);
        await db.SaveChangesAsync();
        return new(saved.Code.SKU, product, pack, box, bale);
    }

    private async Task<JsonElement> FindAsync(string root, string query, Guid itemId, Guid customerId) =>
        (await DataAsync(GetAsync($"{root}/item-search?q={Uri.EscapeDataString(query)}&warehouseId={_f.WarehouseId}&customerId={customerId}")))
            .EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == itemId);

    private sealed class ActiveBranch(Guid id) : ICurrentBranch
    {
        public Guid BranchId => id;
        public bool IsAuthenticated => true;
        public bool HasBranchContext => true;
    }

    /// <summary>Cuenta los comandos SQL de EF del flujo asíncrono que lo crea; ignora los de otras pruebas.</summary>
    private sealed class CommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private static readonly AsyncLocal<CommandCounter?> Current = new();
        private readonly List<IDisposable> _subscriptions = [];
        private int _count;

        public CommandCounter()
        {
            Current.Value = this;
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public int Count => _count;

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == DbLoggerCategory.Name)
                _subscriptions.Add(listener.Subscribe(this));
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == RelationalEventId.CommandExecuted.Name && ReferenceEquals(Current.Value, this))
                Interlocked.Increment(ref _count);
        }

        public void OnCompleted() { }

        public void OnError(Exception error) { }

        public void Dispose()
        {
            Current.Value = null;
            foreach (var subscription in _subscriptions.ToArray())
                subscription.Dispose();
        }
    }
}
