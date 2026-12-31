using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Enums;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PEDIDOS-VENTA-V1 F1-B — stock informativo, carga completa del pedido en el borrador oficial,
/// protección comercial, trazabilidad, liberación, anulación y concurrencia, sobre PostgreSQL real
/// y el pipeline HTTP completo.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed partial class SalesOrderInvoicingApiTests : IClassFixture<SalesReturnFlowFixture>
{
    private const string Orders = "/api/v1/sales/orders";
    private const string Invoices = "/api/v1/sales";
    private readonly SalesReturnFlowFixture _f;

    private readonly ITestOutputHelper _output;

    public SalesOrderInvoicingApiTests(SalesReturnFlowFixture fixture, ITestOutputHelper output) =>
        (_f, _output) = (fixture, output);

    // ── Stock informativo ────────────────────────────────────────────────

    [Fact]
    public async Task El_stock_respeta_bodega_y_presentacion_y_no_bloquea_el_pedido()
    {
        await SignInAsync();
        var (item, packaging) = await CreatePackagedItemAsync(basePrice: 10m, stock: 30m);
        var service = await CreateItemAsync(basePrice: 5m, service: true);
        var available = await AvailableAsync(_f.ItemId);
        var before = await EffectsAsync();

        var stock = await DataAsync(
            PostAsync(
                $"{Orders}/stock",
                new
                {
                    lines = new object[]
                    {
                        new { itemId = _f.ItemId, warehouseId = _f.WarehouseId },
                        new { itemId = item, warehouseId = _f.WarehouseId },
                        new { itemId = item, warehouseId = _f.WarehouseId, packagingLevelId = packaging },
                        new { itemId = service },
                        new { itemId = Guid.NewGuid(), warehouseId = _f.WarehouseId },
                    },
                }
            )
        );
        var foreign = await PostAsync(
            $"{Orders}/stock",
            new { lines = new[] { new { itemId = item, warehouseId = Guid.NewGuid() } } }
        );
        var excessive = await PostAsync(
            Orders,
            OrderPayload(Line(item, 999m, 10m, _f.WarehouseId))
        );

        var lines = stock.EnumerateArray().ToList();
        lines.Select(l => l.GetProperty("status").GetString())
            .Should()
            .Equal("Available", "Available", "Available", "NotTracked", "Unavailable");
        lines[0].GetProperty("quantity").GetDecimal().Should().Be(available);
        lines[1].GetProperty("quantity").GetDecimal().Should().Be(30m);
        lines[2].GetProperty("quantity").GetDecimal().Should().Be(2.5m);
        lines[2].GetProperty("uomCode").GetString().Should().Be("CAJA");
        lines[2].GetProperty("baseQuantity").GetString().Should().Be("30"); // ExactDecimal (ADR-053 §21)
        lines[4].GetProperty("quantity").ValueKind.Should().Be(JsonValueKind.Null);
        foreign.Status.Should().Be(HttpStatusCode.UnprocessableEntity, foreign.Body);
        excessive.Status.Should().Be(HttpStatusCode.Created, excessive.Body);
        (await EffectsAsync()).Should().Be(before);
    }

    // ── Carga completa ───────────────────────────────────────────────────

    [Fact]
    public async Task La_factura_recibe_el_pedido_completo_sin_efectos_operativos()
    {
        await SignInAndOpenCashAsync();
        var (item, packaging) = await CreatePackagedItemAsync(basePrice: 10m, stock: 120m);
        var service = await CreateItemAsync(basePrice: 15m, service: true);
        var order = await CreateOrderAsync(
            Line(_f.ItemId, 3m, 20m, _f.WarehouseId, discountPct: 5m),
            Line(item, 2m, 110m, _f.WarehouseId, packagingLevelId: packaging),
            Line(service, 1m, 15m)
        );
        var id = Id(order);
        var before = await EffectsAsync(includeInvoices: false);

        var preview = await DataAsync(PostAsync($"{Orders}/{id}/invoice-preview", new { }));
        var created = await DataAsync(PostAsync($"{Orders}/{id}/invoice", new { }));
        var invoiceId = created.GetProperty("invoiceId").GetGuid();
        var invoice = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));

        preview.GetProperty("hasDifferences").GetBoolean().Should().BeFalse();
        created.GetProperty("reused").GetBoolean().Should().BeFalse();
        invoice.GetProperty("status").GetString().Should().Be("Draft");
        invoice.GetProperty("customerId").GetGuid().Should().Be(_f.CustomerId);
        invoice.GetProperty("paymentTermId").GetGuid().Should().Be(_f.CashPaymentTermId);
        invoice.GetProperty("notes").GetString().Should().Be("Entregar en la tarde");
        invoice.GetProperty("payments").GetArrayLength().Should().Be(0);
        invoice.GetProperty("grandTotal").GetDecimal()
            .Should()
            .Be(order.GetProperty("totals").GetProperty("totalAmount").GetDecimal());
        var sent = order.GetProperty("lines").EnumerateArray().ToList();
        var loaded = invoice.GetProperty("lines").EnumerateArray().ToList();
        loaded.Should().HaveCount(3);
        foreach (var (source, target) in sent.Zip(loaded))
            foreach (
                var field in new[]
                {
                    "itemId", "description", "warehouseId", "packagingLevelId", "uomCode",
                    "conversionFactor", "quantity", "quantityInBaseUom", "unitPrice",
                    "discountPct", "discountAmount", "taxableBase", "vatCode",
                    "taxInclusiveTotal",
                }
            )
                Canonical(target.GetProperty(field))
                    .Should()
                    .Be(Canonical(source.GetProperty(field)), field);
        (await EffectsAsync(includeInvoices: false)).Should().Be(before);

        var read = await DataAsync(GetAsync($"{Orders}/{id}"));
        read.GetProperty("billing").GetProperty("state").GetString().Should().Be("Draft");
        read.GetProperty("billing").GetProperty("canEdit").GetBoolean().Should().BeFalse();
        read.GetProperty("billing").GetProperty("canCancel").GetBoolean().Should().BeFalse();
        var listed = await DataAsync(
            GetAsync($"{Orders}?search={order.GetProperty("orderNumber").GetString()}")
        );
        listed.GetProperty("items")[0].GetProperty("billing").GetProperty("state").GetString()
            .Should().Be("Draft");
        var origin = await DataAsync(GetAsync($"{Orders}/by-invoice/{invoiceId}"));
        origin.GetProperty("orderId").GetGuid().Should().Be(id);
        origin.GetProperty("released").GetBoolean().Should().BeFalse();
        var history = await DataAsync(GetAsync($"{Orders}/{id}/history"));
        history[0].GetProperty("action").GetString().Should().Be("InvoiceLinked");
    }

    /// <summary>
    /// ADR-053 etapa 2C — pedido, vista previa y factura calculan el documento completo con el mismo
    /// motor (criterio Eh): dos líneas de 0.10 con IVA 15 % dan IVA consolidado 0.03 (no 0.02 + 0.02),
    /// repartido 0.02 / 0.01, y DT-2 concilia sin diferencias ni excepciones.
    /// </summary>
    [Fact]
    public async Task Pedido_vista_previa_y_factura_calculan_el_mismo_documento_consolidado()
    {
        await SignInAndOpenCashAsync();
        var service = await CreateItemAsync(basePrice: 0.10m, service: true);
        var order = await CreateOrderAsync(Line(service, 1m, 0.10m), Line(service, 1m, 0.10m));
        var id = Id(order);
        var totals = order.GetProperty("totals");

        var preview = await DataAsync(PostAsync($"{Orders}/{id}/invoice-preview", new { }));
        var created = await DataAsync(PostAsync($"{Orders}/{id}/invoice", new { }));
        var invoice = await DataAsync(
            GetAsync($"{Invoices}/{created.GetProperty("invoiceId").GetGuid()}")
        );

        totals.GetProperty("taxableBase").GetDecimal().Should().Be(0.20m);
        totals.GetProperty("totalTax").GetDecimal().Should().Be(0.03m);
        totals.GetProperty("totalAmount").GetDecimal().Should().Be(0.23m);
        // ADR-053 §20: cada línea presenta su resultado exacto (iguales entre sí, sin centavos
        // redistribuidos); los totales del documento son los declarados.
        order.GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("taxInclusiveTotal").GetString())
            .Should().Equal("0.115", "0.115"); // ExactDecimal: texto decimal canónico
        preview.GetProperty("hasDifferences").GetBoolean().Should().BeFalse();
        Canonical(preview.GetProperty("currentTotals")).Should().Be(Canonical(totals));
        invoice.GetProperty("grandTotal").GetDecimal().Should().Be(0.23m);
        invoice.GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("vatAmount").GetString())
            .Should().Equal("0.015", "0.015");
    }

    /// <summary>
    /// ADR-053 etapa 7 — una sola autoridad de cálculo: la cotización de Productos, el buscador, el
    /// cálculo de la factura en edición, el pedido y la factura emitida dan el mismo precio final de
    /// una unidad; el total de varias líneas es el del documento completo (no PVP × cantidad). Con la
    /// política estándar (precio a 2 decimales) el objetivo 2.80 no es representable y se informa.
    /// </summary>
    [Fact]
    public async Task Productos_buscador_calculo_pedido_y_factura_usan_el_mismo_resultado_oficial()
    {
        await SignInAndOpenCashAsync();
        var item = await CreateItemAsync(basePrice: 0.10m, service: true);

        // Una sola solicitud cotiza todas las líneas, en orden.
        var quotes = (await DataAsync(
            PostAsync(
                "/api/v1/items/sale-price-quote",
                new
                {
                    lines = new object[]
                    {
                        QuoteLine(_f.VatCode, unitPrice: 0.10m),
                        QuoteLine(_f.VatCode, targetTotal: 0.12m),
                        QuoteLine(_f.VatCode, targetTotal: 2.80m),
                    },
                }
            )
        )).EnumerateArray().ToList();
        var (quote, reverse, unreachable) = (quotes[0], quotes[1], quotes[2]);
        quote.GetProperty("total").GetDecimal().Should().Be(0.12m);
        (reverse.GetProperty("unitPrice").GetDecimal(), reverse.GetProperty("representable").GetBoolean())
            .Should()
            .Be((0.10m, true));
        unreachable.GetProperty("unitPrice").GetDecimal().Should().Be(2.43m);
        unreachable.GetProperty("total").GetDecimal().Should().Be(2.79m);
        unreachable.GetProperty("representable").GetBoolean().Should().BeFalse();

        var found = (await DataAsync(GetAsync($"{Invoices}/item-search?q=Item%20pedido&pageSize=20")))
            .EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == item);
        found.GetProperty("finalSalePrice").GetDecimal().Should().Be(0.12m);

        object CalcLine() => new
        {
            itemId = item, description = "Producto", quantity = 1m, unitPrice = 0.10m, vatCode = _f.VatCode,
        };
        var oneUnit = await DataAsync(
            PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { CalcLine() } })
        );
        oneUnit.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(0.12m);
        var twoLines = await DataAsync(
            PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { CalcLine(), CalcLine() } })
        );
        twoLines.GetProperty("totals").GetProperty("totalTax").GetDecimal().Should().Be(0.03m);
        twoLines.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(0.23m, "no 2 × 0.12");

        var order = await CreateOrderAsync(Line(item, 1m, 0.10m));
        var created = await DataAsync(PostAsync($"{Orders}/{Id(order)}/invoice", new { }));
        var invoice = await DataAsync(GetAsync($"{Invoices}/{created.GetProperty("invoiceId").GetGuid()}"));
        order.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(0.12m);
        invoice.GetProperty("grandTotal").GetDecimal().Should().Be(0.12m);
    }

    /// <summary>
    /// ADR-032 — la responsabilidad de la empresa sobre ICE e IRBPNR se administra solo desde su
    /// configuración oficial: por defecto no es responsable, exige permiso para modificarla, valida los
    /// impuestos admitidos, escribe solo en la empresa activa y cada cambio real queda auditado.
    /// </summary>
    [Fact]
    public async Task La_responsabilidad_tributaria_se_administra_desde_la_empresa_con_permiso_y_auditoria()
    {
        var adminId = await SignInAsync();
        string State(JsonElement rows) => string.Join(",", rows.EnumerateArray()
            .Select(r => $"{r.GetProperty("name").GetString()}={r.GetProperty("isResponsibleOnSales").GetBoolean()}"));

        (State(await DataAsync(GetAsync(Responsibilities)))).Should().Be("ICE=False,IRBPNR=False",
            "ninguna empresa es responsable por defecto");
        var before = (await ResponsibilityLogAsync()).Count;

        var updated = await DataAsync(SetResponsibilityAsync(("3", true)));
        State(updated).Should().Be("ICE=True,IRBPNR=False");
        State(await DataAsync(GetAsync(Responsibilities))).Should().Be("ICE=True,IRBPNR=False");
        await DataAsync(SetResponsibilityAsync(("3", true)));   // sin cambio real: sin nuevo registro

        var log = (await ResponsibilityLogAsync()).Skip(before).ToList();
        log.Should().ContainSingle();
        (log[0].FieldName, log[0].OldValue, log[0].NewValue, log[0].ChangedBy, log[0].CompanyId)
            .Should().Be(("IsResponsibleOnSales:ICE", "false", "true", adminId, _f.CompanyId));

        foreach (var invalid in new[]
        {
            await SetResponsibilityAsync(("2", true)),
            await SetResponsibilityAsync(("3", true), ("3", false)),
            await PutAsync(Responsibilities, new { responsibilities = Array.Empty<object>() }),
        })
            ((int)invalid.Status).Should().BeOneOf([400, 422], invalid.Body);

        await using (var db = Db(out var scope))
        using (scope)
            (await db.CompanySpecialTaxResponsibilities.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.TenantId == _f.TenantId).Select(r => r.CompanyId).Distinct().ToListAsync())
                .Should().Equal([_f.CompanyId], "solo se escribe la empresa activa");

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync("erp.companies.view"));
        (await GetAsync(Responsibilities)).Status.Should().Be(HttpStatusCode.OK);
        (await SetResponsibilityAsync(("5", true))).Status.Should().Be(HttpStatusCode.Forbidden);
        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync());
        (await GetAsync(Responsibilities)).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.SetActiveContext(adminId);
        // Una empresa no responsable de ninguno: desmarcar ambos se guarda y solo audita lo que cambió.
        State(await DataAsync(SetResponsibilityAsync(("5", true)))).Should().Be("ICE=True,IRBPNR=True");
        State(await DataAsync(SetResponsibilityAsync(("3", false), ("5", false)))).Should().Be("ICE=False,IRBPNR=False");
        State(await DataAsync(GetAsync(Responsibilities))).Should().Be("ICE=False,IRBPNR=False");
        (await ResponsibilityLogAsync()).Skip(before).Select(l => $"{l.FieldName}:{l.OldValue}->{l.NewValue}")
            .Should().Equal(
                "IsResponsibleOnSales:ICE:false->true",
                "IsResponsibleOnSales:IRBPNR:false->true",
                "IsResponsibleOnSales:ICE:true->false",
                "IsResponsibleOnSales:IRBPNR:true->false");
    }

    /// <summary>
    /// ADR-053 §18 — un producto configurado con ICE e IRBPNR desde el flujo real de Productos (alta y
    /// edición por la API oficial de Ítems, catálogo SRI y responsabilidad de la empresa) los aplica en
    /// la cotización, el buscador, el pedido y la factura, con el mismo resultado oficial. La cotización
    /// representa la configuración en edición antes de guardar; una configuración no operable se rechaza.
    /// </summary>
    [Fact]
    public async Task Un_producto_configurado_desde_Productos_aplica_ICE_e_IRBPNR_en_toda_la_venta()
    {
        await SignInAndOpenCashAsync();
        await using var responsibility = await ResponsibleForAsync("3", "5");
        var (typeId, categoryId, brandId) = await ItemCatalogAsync();

        // Los catálogos informan la operabilidad en venta con la regla oficial del backend.
        string? SaleError(JsonElement rates, string code) => rates.EnumerateArray()
            .Single(r => r.GetProperty("code").GetString() == code).GetProperty("saleOperationalError").GetString();
        var iceRates = await DataAsync(GetAsync("/api/v1/catalog/sri-ice-rates"));
        SaleError(iceRates, "3023").Should().BeNull();
        SaleError(iceRates, "3054").Should().BeNull();
        SaleError(iceRates, "3011").Should().NotBeNullOrWhiteSpace("ICE específico sin base física por producto");
        SaleError(await DataAsync(GetAsync("/api/v1/catalog/sri-irbpnr-rates")), "5001").Should().BeNull();
        object ItemBody(string? ice, string? irbpnr, string sku) => new
        {
            sku, shortName = "Gaseosa ICE", description = "Gaseosa ICE", itemTypeId = typeId, defaultUomCode = "UNIT",
            categoryNodeId = categoryId, brandId, nature = "Service",
            barcodes = new[] { new { code = Ean13(), barcodeType = "EAN13", isPrimary = true } },
            saleVatCode = _f.VatCode, purchaseVatCode = _f.VatCode, exciseTaxCode = ice, irbpnrCode = irbpnr,
            baseSalePrice = 1m,
        };

        // Alta real con ICE ad valorem 150 % (3023) e IRBPNR 0.02 (5001); recuperación de la configuración.
        var created = await PostAsync("/api/v1/items", ItemBody("3023", "5001", $"ICE-{Guid.NewGuid():N}"[..14]));
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var itemId = Data(created.Body).GetProperty("id").GetGuid();
        var read = (await DataAsync(GetAsync($"/api/v1/items/{itemId}"))).GetProperty("taxConfig");
        (read.GetProperty("exciseTaxCode").GetString(), read.GetProperty("irbpnrCode").GetString())
            .Should().Be(("3023", "5001"));

        // Cotización de la configuración guardada = la que aplica la factura: base 1.00 + ICE 1.50 +
        // IVA 0.38 (15 % de 2.50) + IRBPNR 0.02 = 2.90.
        var quoted = (await DataAsync(PostAsync("/api/v1/items/sale-price-quote",
            new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 1m, ice: "3023", irbpnr: "5001") } })))[0];
        (quoted.GetProperty("iceAmount").GetDecimal(), quoted.GetProperty("irbpnrAmount").GetDecimal(),
            quoted.GetProperty("total").GetDecimal()).Should().Be((1.50m, 0.02m, 2.90m));

        var found = (await DataAsync(GetAsync($"{Invoices}/item-search?q=Gaseosa%20ICE&pageSize=20")))
            .EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == itemId);
        found.GetProperty("finalSalePrice").GetDecimal().Should().Be(2.90m);

        var calculated = await DataAsync(PostAsync($"{Invoices}/calculate", new
        {
            customerId = _f.CustomerId,
            lines = new[] { new { itemId, description = "Gaseosa", quantity = 1m, unitPrice = 1m, vatCode = _f.VatCode } },
        }));
        calculated.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(2.90m);

        var order = await CreateOrderAsync(Line(itemId, 1m, 1m));
        var invoiceId = (await DataAsync(PostAsync($"{Orders}/{Id(order)}/invoice", new { })))
            .GetProperty("invoiceId").GetGuid();
        var invoice = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        order.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(2.90m);
        (invoice.GetProperty("totalIce").GetDecimal(), invoice.GetProperty("grandTotal").GetDecimal())
            .Should().Be((1.50m, 2.90m));

        // Edición antes de guardar: la cotización usa el ICE 10 % (3054, LRTI art. 82) en edición.
        var editing = (await DataAsync(PostAsync("/api/v1/items/sale-price-quote",
            new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 2m, ice: "3054", irbpnr: null) } })))[0];
        // base 2.00 + ICE 0.20 + IVA 0.33 (15 % de 2.20) = 2.53, sin IRBPNR.
        (editing.GetProperty("iceAmount").GetDecimal(), editing.GetProperty("irbpnrAmount").GetDecimal(),
            editing.GetProperty("total").GetDecimal()).Should().Be((0.20m, 0m, 2.53m));

        // Guardar la edición reconfigura la fuente única: la venta aplica el ICE nuevo y deja el IRBPNR.
        var item = await DataAsync(GetAsync($"/api/v1/items/{itemId}"));
        var updated = await PutAsync($"/api/v1/items/{itemId}", new
        {
            id = itemId, sku = item.GetProperty("sku").GetString(), shortName = "Gaseosa ICE",
            description = "Gaseosa ICE", defaultUomCode = "UNIT", categoryNodeId = categoryId, brandId,
            saleVatCode = _f.VatCode, purchaseVatCode = _f.VatCode, exciseTaxCode = "3054", irbpnrCode = (string?)null,
            baseSalePrice = 1m,
        });
        updated.Status.Should().Be(HttpStatusCode.OK, updated.Body);
        var second = await CreateOrderAsync(Line(itemId, 1m, 2m));
        var secondInvoice = await DataAsync(GetAsync(
            $"{Invoices}/{(await DataAsync(PostAsync($"{Orders}/{Id(second)}/invoice", new { }))).GetProperty("invoiceId").GetGuid()}"));
        (secondInvoice.GetProperty("totalIce").GetDecimal(), secondInvoice.GetProperty("grandTotal").GetDecimal())
            .Should().Be((0.20m, 2.53m), "la factura aplica la configuración guardada: ICE 3054, sin IRBPNR");
        (await DataAsync(GetAsync($"{Invoices}/{invoiceId}"))).GetProperty("grandTotal").GetDecimal()
            .Should().Be(2.90m, "la factura emitida conserva sus importes");

        await using (var db = Db(out var scope))
        using (scope)
        {
            var rows = await db.ItemSpecialTaxConfigurations.AsNoTracking()
                .Where(c => c.ItemId == itemId).OrderBy(c => c.SriTaxCategoryCode)
                .Select(c => new { c.SriTaxCategoryCode, c.TaxCatalogCode, c.IsActive }).ToListAsync();
            rows.Should().BeEquivalentTo(new[]
            {
                new { SriTaxCategoryCode = "3", TaxCatalogCode = "3054", IsActive = true },
                new { SriTaxCategoryCode = "5", TaxCatalogCode = "5001", IsActive = false },
            }, o => o.WithStrictOrdering(), "una fila por impuesto: se reconfigura o desactiva, nunca se borra");
        }

        // Un producto existente sin impuestos especiales los gana al editarlo (fila nueva en la fuente única).
        var plainSku = $"PLN-{Guid.NewGuid():N}"[..14];
        var plain = Data((await PostAsync("/api/v1/items", ItemBody(null, null, plainSku))).Body).GetProperty("id").GetGuid();
        var taxed = await PutAsync($"/api/v1/items/{plain}", new
        {
            id = plain, sku = plainSku, shortName = "Gaseosa ICE", description = "Gaseosa ICE", defaultUomCode = "UNIT",
            categoryNodeId = categoryId, brandId, saleVatCode = _f.VatCode, purchaseVatCode = _f.VatCode,
            exciseTaxCode = "3023", irbpnrCode = "5001", baseSalePrice = 1m,
        });
        taxed.Status.Should().Be(HttpStatusCode.OK, taxed.Body);
        var third = await CreateOrderAsync(Line(plain, 1m, 1m));
        (await DataAsync(GetAsync(
            $"{Invoices}/{(await DataAsync(PostAsync($"{Orders}/{Id(third)}/invoice", new { }))).GetProperty("invoiceId").GetGuid()}")))
            .GetProperty("grandTotal").GetDecimal().Should().Be(2.90m);

        // Sin responsabilidad de IRBPNR la venta nueva deja de aplicarlo; las facturas emitidas no cambian.
        (await SetResponsibilityAsync(("5", false))).Status.Should().Be(HttpStatusCode.OK);
        var fourth = await CreateOrderAsync(Line(plain, 1m, 1m));
        (await DataAsync(GetAsync(
            $"{Invoices}/{(await DataAsync(PostAsync($"{Orders}/{Id(fourth)}/invoice", new { }))).GetProperty("invoiceId").GetGuid()}")))
            .GetProperty("grandTotal").GetDecimal().Should().Be(2.88m, "ICE 1.50 + IVA 0.38, sin IRBPNR");
        (await DataAsync(GetAsync($"{Invoices}/{invoiceId}"))).GetProperty("grandTotal").GetDecimal().Should().Be(2.90m);

        // Configuración no operable: ICE mixto 3031 (inactivo por catálogo), ICE específico 3011 (requiere
        // una base física por producto que el ítem no tiene: sin valor unitario operable) y código inexistente.
        foreach (var (ice, irbpnr) in new[] { ("3031", (string?)null), ("3011", null), (null, "5999") })
        {
            var rejected = await PostAsync("/api/v1/items", ItemBody(ice, irbpnr, $"REJ-{Guid.NewGuid():N}"[..14]));
            ((int)rejected.Status).Should().BeOneOf([400, 422], rejected.Body);
        }
    }

    /// <summary>
    /// ADR-053 etapa 7 — los endpoints de cálculo (cotización de precio y cálculo de factura) son de
    /// solo lectura: exigen su permiso, validan el contrato, no ven ítems de otra empresa y no dejan
    /// ningún efecto (inventario, cartera, caja, contabilidad, comprobantes, secuenciales, pedidos).
    /// </summary>
    [Fact]
    public async Task Los_calculos_exigen_permiso_validan_aislan_la_empresa_y_no_tienen_efectos()
    {
        await SignInAsync();
        var item = await CreateItemAsync(basePrice: 0.10m, service: true);
        var foreignItem = await CreateItemInAnotherCompanyAsync();
        object CalcLine(Guid itemId) =>
            new { itemId, description = "Producto", quantity = 1m, unitPrice = 0.10m, vatCode = _f.VatCode };
        var before = await EffectsAsync();
        var orders = await OrderCountAsync();

        (await DataAsync(PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 0.10m) } })))
            .EnumerateArray().Single().GetProperty("totalTax").GetDecimal().Should().Be(0.02m);
        await DataAsync(PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { CalcLine(item) } }));

        var invalid = new[]
        {
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = Array.Empty<object>() }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, 0.10m, 0.12m) } }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode) } }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: -1m) } }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = Enumerable.Repeat(QuoteLine(_f.VatCode, unitPrice: 1m), 201).ToArray() }),
            // Configuración especial incompleta o no operable: nunca se cotiza como si no existiera.
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 1m, ice: "9999") } }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 1m, ice: "3031") } }),
            await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 1m, irbpnr: "5999") } }),
        };
        foreach (var reply in invalid)
            ((int)reply.Status).Should().BeOneOf([400, 422], reply.Body);

        var foreignCalc = await PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { CalcLine(foreignItem) } });
        foreignCalc.Body.Should().NotContain("taxInclusiveTotal");
        ((int)foreignCalc.Status).Should().BeOneOf([404, 422], foreignCalc.Body);

        _f.SetActiveContext(await _f.CreateUserWithPermissionsAsync());
        var forbiddenQuote = await PostAsync("/api/v1/items/sale-price-quote", new { lines = new[] { QuoteLine(_f.VatCode, unitPrice: 1m) } });
        var forbiddenCalc = await PostAsync($"{Invoices}/calculate", new { customerId = _f.CustomerId, lines = new[] { CalcLine(item) } });
        forbiddenQuote.Status.Should().Be(HttpStatusCode.Forbidden, forbiddenQuote.Body);
        forbiddenCalc.Status.Should().Be(HttpStatusCode.Forbidden, forbiddenCalc.Body);

        (await EffectsAsync()).Should().Be(before);
        (await OrderCountAsync()).Should().Be(orders);
    }

    /// <summary>
    /// Solo «Generar factura» crea la factura: crear, guardar, abrir, consultar, recargar y comparar un
    /// pedido no generan facturas ni vínculos, aun con turno de caja abierto.
    /// </summary>
    [Fact]
    public async Task Crear_guardar_y_consultar_el_pedido_no_generan_factura_ni_vinculo()
    {
        await SignInAndOpenCashAsync();
        var invoices = await InvoiceCountAsync();
        var order = await CreateOrderAsync(Line(_f.ItemId, 2m, 20m, _f.WarehouseId));
        var id = Id(order);

        var saved = await PutAsync(
            $"{Orders}/{id}",
            OrderPayload([Line(_f.ItemId, 3m, 20m, _f.WarehouseId, id: LineId(order))], Version(order))
        );
        saved.Status.Should().Be(HttpStatusCode.OK, saved.Body);
        for (var reload = 0; reload < 2; reload++)
        {
            await DataAsync(GetAsync($"{Orders}/{id}"));
            await DataAsync(GetAsync($"{Orders}/{id}/invoices"));
            await DataAsync(GetAsync($"{Orders}/{id}/history"));
            await DataAsync(GetAsync($"{Orders}?search={order.GetProperty("orderNumber").GetString()}"));
            await DataAsync(
                PostAsync(
                    $"{Orders}/stock",
                    new { lines = new[] { new { itemId = _f.ItemId, warehouseId = _f.WarehouseId } } }
                )
            );
            await DataAsync(PostAsync($"{Orders}/{id}/invoice-preview", new { }));
        }

        (await InvoiceCountAsync()).Should().Be(invoices);
        await NoLinksAsync(id);
        var read = await DataAsync(GetAsync($"{Orders}/{id}"));
        read.GetProperty("billing").GetProperty("state").GetString().Should().Be("None");
        read.GetProperty("billing").GetProperty("canEdit").GetBoolean().Should().BeTrue();
        var actions = (await DataAsync(GetAsync($"{Orders}/{id}/history")))
            .EnumerateArray()
            .Select(h => h.GetProperty("action").GetString());
        actions.Should().NotContain(["InvoiceLinked", "InvoiceReleased"]);
    }

    /// <summary>
    /// El estado operativo (sin facturar, en proceso, facturado, cancelado) se filtra en servidor sobre
    /// todo el conjunto, con las mismas reglas que la situación de facturación del detalle.
    /// </summary>
    [Fact]
    public async Task El_listado_filtra_por_estado_operativo_sobre_todo_el_conjunto()
    {
        await SignInAndOpenCashAsync();
        var none = await CreateOrderAsync(Line(_f.ItemId, 1m, 20m, _f.WarehouseId));
        var (draft, _) = await InvoicedOrderAsync();
        var (invoiced, invoicedId) = await InvoicedOrderAsync(paid: true);
        (await PostAsync($"{Invoices}/{invoicedId}/authorize", new { }))
            .Status.Should().Be(HttpStatusCode.OK);
        var (annulled, annulledId) = await InvoicedOrderAsync(paid: true);
        (await PostAsync($"{Invoices}/{annulledId}/authorize", new { }))
            .Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync($"{Invoices}/{annulledId}/cancel", new { reason = "Error en la venta" }))
            .Status.Should().Be(HttpStatusCode.OK);
        var (released, releasedId) = await InvoicedOrderAsync();
        (await ReleaseAsync(Id(released), releasedId)).Status.Should().Be(HttpStatusCode.OK);
        var cancelled = await CreateOrderAsync(Line(_f.ItemId, 1m, 20m, _f.WarehouseId));
        (await PostAsync($"{Orders}/{Id(cancelled)}/cancel", new { rowVersion = Version(cancelled), reason = "x" }))
            .Status.Should().Be(HttpStatusCode.OK);

        var expected = new (JsonElement Order, string State)[]
        {
            (none, "NotInvoiced"), (draft, "InvoicingInProgress"), (invoiced, "Invoiced"),
            (annulled, "NotInvoiced"), (released, "NotInvoiced"), (cancelled, "Cancelled"),
        };
        var states = new[] { "NotInvoiced", "InvoicingInProgress", "Invoiced", "Cancelled" };
        foreach (var (order, state) in expected)
            foreach (var candidate in states)
            {
                var number = order.GetProperty("orderNumber").GetString();
                var page = await DataAsync(GetAsync($"{Orders}?search={number}&state={candidate}"));
                page.GetProperty("total").GetInt32()
                    .Should().Be(candidate == state ? 1 : 0, $"{number} es {state}, filtro {candidate}");
            }

        // Sobre todo el conjunto: el total filtrado con páginas de 1 coincide con la situación del
        // listado completo (estado del pedido + facturación) para cada estado.
        var all = new List<JsonElement>();
        for (var p = 1; ; p++)
        {
            var chunk = await DataAsync(GetAsync($"{Orders}?page={p}&pageSize=100"));
            all.AddRange(chunk.GetProperty("items").EnumerateArray());
            if (all.Count >= chunk.GetProperty("total").GetInt32()) break;
        }
        // Fuente única: el estado que devuelve el servidor (SalesOrderOperationalStates) debe coincidir
        // con su filtro SQL para cada pedido del conjunto.
        static string? Derived(JsonElement o) =>
            o.GetProperty("billing").GetProperty("operationalState").GetString();
        foreach (var (order, state) in expected)
            (await DataAsync(GetAsync($"{Orders}/{Id(order)}")))
                .GetProperty("billing").GetProperty("operationalState").GetString()
                .Should().Be(state);
        foreach (var state in states)
            (await DataAsync(GetAsync($"{Orders}?state={state}&pageSize=1")))
                .GetProperty("total").GetInt32()
                .Should().Be(all.Count(o => Derived(o) == state), state);
        // El estado persistido ya no es un filtro: valor fuera del contrato (422, como todo filtro inválido).
        (await GetAsync($"{Orders}?state=Draft")).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // ── Duplicados y atomicidad ──────────────────────────────────────────

    [Fact]
    public async Task Doble_clic_reintento_y_otro_usuario_reutilizan_el_mismo_borrador()
    {
        await SignInAndOpenCashAsync();
        var order = await CreateOrderAsync(Line(_f.ItemId, 1m, 20m, _f.WarehouseId));
        var id = Id(order);
        var invoices = await InvoiceCountAsync();

        var parallel = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => PostAsync($"{Orders}/{id}/invoice", new { }))
        );
        var retry = await PostAsync($"{Orders}/{id}/invoice", new { });
        await SignInAsync(); // otro usuario, sin turno de caja: reutiliza, no crea
        var other = await PostAsync($"{Orders}/{id}/invoice", new { });

        var all = parallel.Append(retry).Append(other).ToList();
        all.Should().OnlyContain(r => r.Status == HttpStatusCode.OK);
        all.Select(r => Data(r.Body).GetProperty("invoiceId").GetGuid())
            .Distinct().Should().ContainSingle();
        parallel.Count(r => !Data(r.Body).GetProperty("reused").GetBoolean()).Should().Be(1);
        (await InvoiceCountAsync()).Should().Be(invoices + 1);
        await using var db = Db(out var scope);
        using (scope)
            (await db.SalesOrderInvoiceLinks.CountAsync(l => l.OrderId == id)).Should().Be(1);
    }

    [Fact]
    public async Task Un_rechazo_de_Facturacion_no_deja_factura_ni_vinculo()
    {
        await SignInAsync(); // sin turno de caja
        var item = await CreateItemAsync(basePrice: 100m, maxDiscount: 10m);
        var order = await CreateOrderAsync(Line(item, 1m, 95m, _f.WarehouseId));
        var id = Id(order);
        var invoices = await InvoiceCountAsync();

        var withoutCash = await PostAsync($"{Orders}/{id}/invoice", new { });
        await SignInAndOpenCashAsync();
        await ChangeItemAsync(item, i => i.UpdateBaseSalePrice(200m, Guid.NewGuid()));
        var belowFloor = await PostAsync($"{Orders}/{id}/invoice", new { });
        var preview = await PostAsync($"{Orders}/{id}/invoice-preview", new { });

        withoutCash.Status.Should().Be(HttpStatusCode.UnprocessableEntity, withoutCash.Body);
        Message(withoutCash.Body).Should().Contain("caja abierta");
        belowFloor.Status.Should().Be(HttpStatusCode.UnprocessableEntity, belowFloor.Body);
        preview.Status.Should().Be(HttpStatusCode.UnprocessableEntity, preview.Body);
        Message(preview.Body).Should().Contain("descuento máximo permitido");
        (await InvoiceCountAsync()).Should().Be(invoices);
        await NoLinksAsync(id);
        // Sin vínculo vigente el pedido se corrige desde el propio pedido.
        var fixedOrder = await PutAsync(
            $"{Orders}/{id}",
            OrderPayload(
                [Line(item, 1m, 190m, _f.WarehouseId, id: LineId(order))],
                Version(order)
            )
        );
        fixedOrder.Status.Should().Be(HttpStatusCode.OK, fixedOrder.Body);
        (await PostAsync($"{Orders}/{id}/invoice", new { }))
            .Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Las_diferencias_exigen_confirmacion_y_no_reescriben_el_pedido()
    {
        await SignInAndOpenCashAsync();
        var item = await CreateItemAsync(basePrice: 20m);
        var order = await CreateOrderAsync(Line(item, 2m, 20m, _f.WarehouseId));
        var id = Id(order);
        await ChangeItemAsync(
            item,
            i => i.UpdateTaxConfig(ItemTaxConfig.Create("0", null), Guid.NewGuid())
        );
        var invoices = await InvoiceCountAsync();

        var preview = await DataAsync(PostAsync($"{Orders}/{id}/invoice-preview", new { }));
        var silent = await PostAsync($"{Orders}/{id}/invoice", new { });
        var wrong = await PostAsync(
            $"{Orders}/{id}/invoice",
            new { confirmationToken = "otro" }
        );
        var untouched = await InvoiceCountAsync();
        var confirmed = await PostAsync(
            $"{Orders}/{id}/invoice",
            new { confirmationToken = preview.GetProperty("confirmationToken").GetString() }
        );
        var read = await DataAsync(GetAsync($"{Orders}/{id}"));

        preview.GetProperty("hasDifferences").GetBoolean().Should().BeTrue();
        preview.GetProperty("currentTotals").GetProperty("totalTax").GetDecimal().Should().Be(0m);
        Code(silent.Body).Should().Be("SALES_ORDER_INVOICE_DIFFERENCES_UNCONFIRMED");
        Code(wrong.Body).Should().Be("SALES_ORDER_INVOICE_DIFFERENCES_UNCONFIRMED");
        untouched.Should().Be(invoices, "el borrador rechazado se revierte");
        confirmed.Status.Should().Be(HttpStatusCode.OK, confirmed.Body);
        Canonical(read.GetProperty("totals")).Should().Be(Canonical(order.GetProperty("totals")));
    }

    // ── Protección comercial ─────────────────────────────────────────────

    [Fact]
    public async Task Los_datos_comerciales_quedan_protegidos_y_el_cobro_se_completa()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync();
        var id = Id(order);
        var invoice = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        var otherWarehouse = Guid.NewGuid();

        object[] tampered =
        [
            Hydrated(invoice, quantity: 5m),
            Hydrated(invoice, unitPrice: 25m),
            Hydrated(invoice, discountPct: 1m),
            Hydrated(invoice, description: "Otro producto"),
            Hydrated(invoice, itemId: Guid.NewGuid()),
            Hydrated(invoice, customerId: Guid.NewGuid()),
            Hydrated(invoice, paymentTermId: _f.CreditPaymentTermId),
            Hydrated(invoice, extraLine: true),
        ];
        foreach (var payload in tampered)
        {
            var rejected = await PutAsync($"{Invoices}/{invoiceId}", payload);
            rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
        }
        var warehouse = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Hydrated(invoice, warehouseId: otherWarehouse)
        );
        var discount = await PostAsync(
            $"{Invoices}/{invoiceId}/apply-discount",
            new { discountPct = 5m }
        );
        var allowed = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Hydrated(invoice, withPayment: true, issueDate: Today(-2))
        );
        var editOrder = await PutAsync(
            $"{Orders}/{id}",
            OrderPayload(
                [Line(_f.ItemId, 9m, 20m, _f.WarehouseId, id: LineId(order))],
                Version(await DataAsync(GetAsync($"{Orders}/{id}")))
            )
        );
        var cancelOrder = await PostAsync(
            $"{Orders}/{id}/cancel",
            new { rowVersion = Version(await DataAsync(GetAsync($"{Orders}/{id}"))), reason = "x" }
        );

        warehouse.Status.Should().Be(HttpStatusCode.UnprocessableEntity, warehouse.Body);
        Code(discount.Body).Should().Be("SALES_INVOICE_COMMERCIAL_DATA_LOCKED");
        allowed.Status.Should().Be(HttpStatusCode.OK, allowed.Body);
        var saved = Data(allowed.Body);
        saved.GetProperty("issueDate").GetString().Should().Be(Today(-2));
        saved.GetProperty("payments").GetArrayLength().Should().Be(1);
        Canonical(saved.GetProperty("grandTotal"))
            .Should().Be(Canonical(invoice.GetProperty("grandTotal")));
        saved.GetProperty("lines")[0].GetProperty("quantity").GetDecimal().Should().Be(2m);
        Code(editOrder.Body).Should().Be("SALES_ORDER_HAS_ACTIVE_INVOICE");
        Code(cancelOrder.Body).Should().Be("SALES_ORDER_HAS_ACTIVE_INVOICE");
    }

    [Fact]
    public async Task Una_venta_directa_conserva_su_comportamiento()
    {
        await SignInAndOpenCashAsync();
        var created = await PostAsync(
            Invoices,
            new
            {
                customerId = _f.CustomerId,
                issueDate = Today(),
                paymentTermId = _f.CashPaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId = _f.ItemId,
                        description = "Venta directa",
                        quantity = 1m,
                        unitPrice = 20m,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
            }
        );
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var invoice = Data(created.Body);
        var invoiceId = invoice.GetProperty("id").GetGuid();

        var changed = await PutAsync($"{Invoices}/{invoiceId}", Hydrated(invoice, quantity: 7m));
        var discount = await PostAsync(
            $"{Invoices}/{invoiceId}/apply-discount",
            new { discountPct = 5m }
        );
        var current = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        var paid = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Hydrated(current, withPayment: true)
        );
        var authorized = await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        var origin = await GetAsync($"{Orders}/by-invoice/{invoiceId}");

        changed.Status.Should().Be(HttpStatusCode.OK, changed.Body);
        discount.Status.Should().Be(HttpStatusCode.OK, discount.Body);
        paid.Status.Should().Be(HttpStatusCode.OK, paid.Body);
        authorized.Status.Should().Be(HttpStatusCode.OK, authorized.Body);
        origin.Status.Should().Be(HttpStatusCode.OK, origin.Body);
        (!JsonDocument.Parse(origin.Body).RootElement.TryGetProperty("data", out var data)
                || data.ValueKind == JsonValueKind.Null)
            .Should().BeTrue(origin.Body);
    }

    // ── Liberación, autorización y anulación ─────────────────────────────

    [Fact]
    public async Task Un_borrador_liberado_no_se_autoriza_y_el_pedido_se_vuelve_a_facturar()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync(paid: true);
        var id = Id(order);
        var release = $"{Orders}/{id}/invoices/{invoiceId}/release";

        var blank = await PostAsync(release, new { reason = " " });
        var foreignInvoice = await PostAsync(
            $"{Orders}/{id}/invoices/{Guid.NewGuid()}/release",
            new { reason = "x" }
        );
        var released = await DataAsync(PostAsync(release, new { reason = "Cliente cambia datos" }));
        var before = await EffectsAsync();
        var authorize = await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        var invoice = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        var update = await PutAsync($"{Invoices}/{invoiceId}", Hydrated(invoice));
        var discount = await PostAsync(
            $"{Invoices}/{invoiceId}/apply-discount",
            new { discountPct = 0m }
        );
        var again = await PostAsync(release, new { reason = "otra vez" });

        Code(blank.Body).Should().Be("SALES_ORDER_REASON_REQUIRED");
        Code(foreignInvoice.Body).Should().Be("SALES_ORDER_LINK_NOT_ACTIVE");
        released.GetProperty("billing").GetProperty("state").GetString().Should().Be("None");
        released.GetProperty("billing").GetProperty("canCancel").GetBoolean().Should().BeTrue();
        var link = released.GetProperty("links")[0];
        link.GetProperty("linkState").GetString().Should().Be("Released");
        link.GetProperty("closeReason").GetString().Should().Be("Cliente cambia datos");
        foreach (var rejected in new[] { authorize, update, discount })
        {
            rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
            Code(rejected.Body).Should().Be("SALES_ORDER_INVOICE_RELEASED");
        }
        Code(again.Body).Should().Be("SALES_ORDER_LINK_NOT_ACTIVE");
        invoice.GetProperty("status").GetString().Should().Be("Draft");
        (await EffectsAsync()).Should().Be(before, "el rechazo no consume secuencial ni genera efectos");

        var second = await DataAsync(PostAsync($"{Orders}/{id}/invoice", new { }));
        second.GetProperty("invoiceId").GetGuid().Should().NotBe(invoiceId);
        var links = await DataAsync(GetAsync($"{Orders}/{id}/invoices"));
        links.GetProperty("links").GetArrayLength().Should().Be(2);
        var history = await DataAsync(GetAsync($"{Orders}/{id}/history"));
        history.EnumerateArray().Select(h => h.GetProperty("action").GetString())
            .Should().Equal("InvoiceLinked", "InvoiceReleased", "InvoiceLinked", "Created");
        history[1].GetProperty("userName").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Autorizar_factura_el_pedido_y_anular_permite_una_nueva_carga_manual()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync(paid: true);
        var id = Id(order);

        var authorized = await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        authorized.Status.Should().Be(HttpStatusCode.OK, authorized.Body);
        var invoiced = await DataAsync(GetAsync($"{Orders}/{id}/invoices"));
        var release = await PostAsync(
            $"{Orders}/{id}/invoices/{invoiceId}/release",
            new { reason = "x" }
        );
        var duplicate = await PostAsync($"{Orders}/{id}/invoice", new { });
        var cancelled = await PostAsync(
            $"{Invoices}/{invoiceId}/cancel",
            new { reason = "Error en la venta" }
        );
        cancelled.Status.Should().Be(HttpStatusCode.OK, cancelled.Body);
        var invoices = await InvoiceCountAsync();
        var annulled = await DataAsync(GetAsync($"{Orders}/{id}"));
        var cancelOrder = await PostAsync(
            $"{Orders}/{id}/cancel",
            new { rowVersion = Version(annulled), reason = "x" }
        );
        var untouched = await InvoiceCountAsync();
        var second = await DataAsync(PostAsync($"{Orders}/{id}/invoice", new { }));
        var secondId = second.GetProperty("invoiceId").GetGuid();
        var releasedSecond = await DataAsync(
            PostAsync($"{Orders}/{id}/invoices/{secondId}/release", new { reason = "x" })
        );

        invoiced.GetProperty("billing").GetProperty("state").GetString().Should().Be("Invoiced");
        Code(release.Body).Should().Be("SALES_ORDER_INVOICE_NOT_DRAFT");
        Code(duplicate.Body).Should().Be("SALES_ORDER_ALREADY_INVOICED");
        annulled.GetProperty("billing").GetProperty("state").GetString().Should().Be("Annulled");
        annulled.GetProperty("billing").GetProperty("canEdit").GetBoolean().Should().BeTrue();
        Code(cancelOrder.Body).Should().Be("SALES_ORDER_HAS_INVOICE_HISTORY");
        untouched.Should().Be(invoices, "anular no genera facturas");
        secondId.Should().NotBe(invoiceId);
        releasedSecond.GetProperty("billing").GetProperty("state").GetString()
            .Should().Be("Annulled");
        releasedSecond.GetProperty("billing").GetProperty("canCancel").GetBoolean()
            .Should().BeFalse();
        releasedSecond.GetProperty("links").EnumerateArray()
            .Select(l => l.GetProperty("linkState").GetString())
            .Should().Equal("Released", "InvoiceCancelled");
    }

    // ── Concurrencia liberación ↔ autorización (PostgreSQL real) ─────────

    [Fact]
    public async Task Si_la_liberacion_llega_primero_la_autorizacion_se_rechaza_sin_efectos()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync(paid: true);
        var before = await EffectsAsync();

        Task<Reply> release,
            authorize;
        await using (await HoldInvoiceAsync(invoiceId))
        {
            release = ReleaseAsync(Id(order), invoiceId);
            await WaitersAsync(invoiceId, 1);
            authorize = PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
            await WaitersAsync(invoiceId, 2);
        }
        var results = await Task.WhenAll(release, authorize);

        results[0].Status.Should().Be(HttpStatusCode.OK, results[0].Body);
        Code(results[1].Body).Should().Be("SALES_ORDER_INVOICE_RELEASED");
        (await EffectsAsync()).Should().Be(before);
        (await LockCountAsync(invoiceId, granted: true)).Should().Be(0);
    }

    [Fact]
    public async Task Si_la_autorizacion_llega_primero_la_liberacion_se_rechaza()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync(paid: true);

        Task<Reply> release,
            authorize;
        await using (await HoldInvoiceAsync(invoiceId))
        {
            authorize = PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
            await WaitersAsync(invoiceId, 1);
            release = ReleaseAsync(Id(order), invoiceId);
            await WaitersAsync(invoiceId, 2);
        }
        var results = await Task.WhenAll(authorize, release);

        results[0].Status.Should().Be(HttpStatusCode.OK, results[0].Body);
        Code(results[1].Body).Should().Be("SALES_ORDER_INVOICE_NOT_DRAFT");
        await AssertConsistentAsync(Id(order), invoiceId, authorized: true);
        (await LockCountAsync(invoiceId, granted: true)).Should().Be(0);
    }

    [Fact]
    public async Task La_exclusion_dura_toda_la_autorizacion_y_la_liberacion_espera()
    {
        await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync(paid: true);

        Task<Reply> release,
            authorize;
        // La fila de la factura retenida detiene la autorización dentro de su propio handler.
        await using (var db = Db(out var scope))
        using (scope)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM sales_invoices WHERE id = {invoiceId} FOR UPDATE"
            );
            authorize = PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
            await UntilAsync(async () => await BlockedBackendsAsync() > 0);
            (await LockCountAsync(invoiceId, granted: true)).Should().Be(1);
            release = ReleaseAsync(Id(order), invoiceId);
            await WaitersAsync(invoiceId, 1);
            authorize.IsCompleted.Should().BeFalse();
            release.IsCompleted.Should().BeFalse();
            await tx.RollbackAsync();
        }
        var results = await Task.WhenAll(authorize, release);

        results[0].Status.Should().Be(HttpStatusCode.OK, results[0].Body);
        Code(results[1].Body).Should().Be("SALES_ORDER_INVOICE_NOT_DRAFT");
        await AssertConsistentAsync(Id(order), invoiceId, authorized: true);
    }

    [Fact]
    public async Task Liberaciones_y_autorizaciones_simultaneas_nunca_prosperan_juntas()
    {
        await SignInAndOpenCashAsync();
        var winners = new List<string>();
        for (var round = 0; round < 8; round++)
        {
            var (order, invoiceId) = await InvoicedOrderAsync(paid: true);
            var before = await EffectsAsync();

            // Se alterna cuál sale primero, con un desfase creciente que nunca fija el resultado.
            Task<Reply> Authorize() => PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
            Task<Reply> Release() => ReleaseAsync(Id(order), invoiceId);
            var authorizeFirst = round % 2 == 0;
            var first = authorizeFirst ? Authorize() : Release();
            await Task.Delay(round / 2 * 4);
            var second = authorizeFirst ? Release() : Authorize();
            await Task.WhenAll(first, second);
            Reply[] results = authorizeFirst
                ? [await first, await second]
                : [await second, await first];

            results.Count(r => r.Status == HttpStatusCode.OK)
                .Should().Be(1, $"ronda {round}: {results[0].Body} / {results[1].Body}");
            var authorized = results[0].Status == HttpStatusCode.OK;
            winners.Add(authorized ? "autorización" : "liberación");
            Code(results[authorized ? 1 : 0].Body)
                .Should()
                .Be(authorized ? "SALES_ORDER_INVOICE_NOT_DRAFT" : "SALES_ORDER_INVOICE_RELEASED");
            await AssertConsistentAsync(Id(order), invoiceId, authorized);
            if (!authorized)
                (await EffectsAsync()).Should().Be(before, $"ronda {round}");
        }
        _output.WriteLine($"Ganadores por ronda: {string.Join(", ", winners)}");
    }

    [Fact]
    public async Task Un_fallo_de_la_autorizacion_libera_la_exclusion()
    {
        await SignInAndOpenCashAsync();
        var (item, _) = await CreatePackagedItemAsync(basePrice: 20m, stock: 1m);
        var order = await CreateOrderAsync(Line(item, 50m, 20m, _f.WarehouseId));
        var invoiceId = await InvoiceAsync(Id(order));
        await PayAsync(invoiceId);

        var authorize = await PostAsync($"{Invoices}/{invoiceId}/authorize", new { });
        var locks = await LockCountAsync(invoiceId, granted: true);
        var release = await ReleaseAsync(Id(order), invoiceId);

        authorize.Status.Should().Be(HttpStatusCode.UnprocessableEntity, authorize.Body);
        locks.Should().Be(0);
        release.Status.Should().Be(HttpStatusCode.OK, release.Body);
    }

    // ── Alcance ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Otra_sucursal_no_ve_ni_opera_la_facturacion_del_pedido()
    {
        var userId = await SignInAndOpenCashAsync();
        var (order, invoiceId) = await InvoicedOrderAsync();
        var id = Id(order);
        var other = await CreateBranchForAsync(userId);
        _f.Client.DefaultRequestHeaders.Remove("X-Branch-Id");
        _f.Client.DefaultRequestHeaders.Add("X-Branch-Id", other.ToString());

        var invoices = await GetAsync($"{Orders}/{id}/invoices");
        var preview = await PostAsync($"{Orders}/{id}/invoice-preview", new { });
        var create = await PostAsync($"{Orders}/{id}/invoice", new { });
        var release = await ReleaseAsync(id, invoiceId);
        var origin = await GetAsync($"{Orders}/by-invoice/{invoiceId}");

        foreach (var reply in new[] { invoices, preview, create, release })
            reply.Status.Should().Be(HttpStatusCode.NotFound, reply.Body);
        origin.Body.Should().NotContain(order.GetProperty("orderNumber").GetString());
    }

    // ── Utilidades ───────────────────────────────────────────────────────

    private sealed record Reply(HttpStatusCode Status, string Body);

    private async Task<Guid> SignInAsync()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        return userId;
    }

    private async Task<Guid> SignInAndOpenCashAsync()
    {
        var userId = await SignInAsync();
        var cashRegisterId = await _f.CreateCashRegisterAsync();
        var response = await PostAsync(
            "/api/v1/cash-sessions/open",
            new { cashRegisterId, openingAmount = 10m }
        );
        response.Status.Should().Be(HttpStatusCode.Created, response.Body);
        return userId;
    }

    private async Task<(JsonElement Order, Guid InvoiceId)> InvoicedOrderAsync(bool paid = false)
    {
        var order = await CreateOrderAsync(Line(_f.ItemId, 2m, 20m, _f.WarehouseId));
        var invoiceId = await InvoiceAsync(Id(order));
        if (paid)
            await PayAsync(invoiceId);
        return (order, invoiceId);
    }

    private async Task<Guid> InvoiceAsync(Guid orderId) =>
        (await DataAsync(PostAsync($"{Orders}/{orderId}/invoice", new { })))
            .GetProperty("invoiceId").GetGuid();

    private async Task PayAsync(Guid invoiceId)
    {
        var invoice = await DataAsync(GetAsync($"{Invoices}/{invoiceId}"));
        var reply = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Hydrated(invoice, withPayment: true)
        );
        reply.Status.Should().Be(HttpStatusCode.OK, reply.Body);
    }

    private Task<Reply> ReleaseAsync(Guid orderId, Guid invoiceId) =>
        PostAsync(
            $"{Orders}/{orderId}/invoices/{invoiceId}/release",
            new { reason = "Liberación" }
        );

    /// <summary>La misma solicitud de actualización que arma la pantalla desde el borrador.</summary>
    private object Hydrated(
        JsonElement invoice,
        decimal? quantity = null,
        decimal? unitPrice = null,
        decimal? discountPct = null,
        string? description = null,
        Guid? itemId = null,
        Guid? warehouseId = null,
        Guid? customerId = null,
        Guid? paymentTermId = null,
        string? issueDate = null,
        bool extraLine = false,
        bool withPayment = false
    )
    {
        static Guid? OptionalId(JsonElement node) =>
            node.ValueKind == JsonValueKind.Null ? null : node.GetGuid();

        var lines = invoice
            .GetProperty("lines")
            .EnumerateArray()
            .Select(l => new
            {
                itemId = itemId ?? OptionalId(l.GetProperty("itemId")),
                warehouseId = warehouseId ?? OptionalId(l.GetProperty("warehouseId")),
                description = description ?? l.GetProperty("description").GetString(),
                quantity = quantity ?? l.GetProperty("quantity").GetDecimal(),
                unitPrice = unitPrice ?? l.GetProperty("unitPrice").GetDecimal(),
                vatCode = l.GetProperty("vatCode").GetString(),
                discountPct = discountPct ?? l.GetProperty("discountPct").GetDecimal(),
                iceCode = l.GetProperty("iceCode").GetString(),
                notes = l.GetProperty("notes").GetString(),
                packagingLevelId = OptionalId(l.GetProperty("packagingLevelId")),
            })
            .ToList();
        if (extraLine)
            lines.Add(lines[0]);

        return new
        {
            id = invoice.GetProperty("id").GetGuid(),
            customerId = customerId ?? invoice.GetProperty("customerId").GetGuid(),
            issueDate = issueDate ?? invoice.GetProperty("issueDate").GetString(),
            lines,
            notes = invoice.GetProperty("notes").GetString(),
            paymentTermId = paymentTermId ?? invoice.GetProperty("paymentTermId").GetGuid(),
            payments = withPayment
                ? new[]
                {
                    new
                    {
                        paymentMethodId = _f.PaymentMethodId,
                        amount = invoice.GetProperty("grandTotal").GetDecimal(),
                    },
                }
                : null,
        };
    }

    private async Task<JsonElement> CreateOrderAsync(params object[] lines)
    {
        var reply = await PostAsync(Orders, OrderPayload(lines));
        reply.Status.Should().Be(HttpStatusCode.Created, reply.Body);
        return Data(reply.Body);
    }

    private object OrderPayload(params object[] lines) => OrderPayload(lines, 0u);

    private object OrderPayload(object[] lines, uint rowVersion) =>
        new
        {
            orderDate = Today(),
            customerId = _f.CustomerId,
            paymentTermId = _f.CashPaymentTermId,
            notes = "Entregar en la tarde",
            rowVersion,
            clientRequestId = Guid.NewGuid(),
            lines,
        };

    private static object Line(
        Guid itemId,
        decimal quantity,
        decimal unitPrice,
        Guid? warehouseId = null,
        decimal discountPct = 0m,
        Guid? packagingLevelId = null,
        Guid? id = null
    ) =>
        new
        {
            id,
            itemId,
            quantity,
            unitPrice,
            discountPct,
            warehouseId,
            packagingLevelId,
            description = "Producto pedido",
        };

    private static string Today(int offset = -1) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(offset)).ToString("yyyy-MM-dd");

    private async Task<Reply> SendAsync(HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await _f.Client.SendAsync(request);
        return new(response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<Reply> GetAsync(string url) => SendAsync(HttpMethod.Get, url, null);

    private Task<Reply> PostAsync(string url, object body) => SendAsync(HttpMethod.Post, url, body);

    private Task<Reply> PutAsync(string url, object body) => SendAsync(HttpMethod.Put, url, body);

    private static async Task<JsonElement> DataAsync(Task<Reply> request)
    {
        var reply = await request;
        reply.Status.Should().Be(HttpStatusCode.OK, reply.Body);
        return Data(reply.Body);
    }

    private static JsonElement Data(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("data");

    private static string? Code(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString();

    private static string Message(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("data").GetRawText();

    private static string Canonical(JsonElement node) =>
        node.ValueKind switch
        {
            JsonValueKind.Object =>
                $"{{{string.Join(",", node.EnumerateObject().Select(p => $"{p.Name}:{Canonical(p.Value)}"))}}}",
            JsonValueKind.Array => $"[{string.Join(",", node.EnumerateArray().Select(Canonical))}]",
            JsonValueKind.Number => node
                .GetDecimal()
                .ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture),
            _ => node.GetRawText(),
        };

    private static Guid Id(JsonElement order) => order.GetProperty("id").GetGuid();

    private static Guid LineId(JsonElement order) =>
        order.GetProperty("lines")[0].GetProperty("id").GetGuid();

    private static uint Version(JsonElement order) => order.GetProperty("rowVersion").GetUInt32();

    // ── Base de datos y bloqueos ─────────────────────────────────────────

    private ErpDbContext Db(out IServiceScope scope)
    {
        scope = _f.CreateDbScope();
        return scope.ServiceProvider.GetRequiredService<ErpDbContext>();
    }

    private static string LockKey(Guid invoiceId) => $"sales-order-invoice:{invoiceId:N}";

    /// <summary>Retiene la exclusión de la factura desde otra conexión hasta liberar el objeto.</summary>
    private async Task<IAsyncDisposable> HoldInvoiceAsync(Guid invoiceId)
    {
        var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var key = LockKey(invoiceId);
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_lock(hashtextextended({key}, 0))"
        );
        return new Held(async () =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_unlock(hashtextextended({key}, 0))"
            );
            await db.Database.CloseConnectionAsync();
            scope.Dispose();
        });
    }

    private sealed class Held(Func<Task> release) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await release();
    }

    private async Task<int> LockCountAsync(Guid invoiceId, bool granted)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var key = LockKey(invoiceId);
        return (
            await db
                .Database.SqlQuery<int>(
                    $"SELECT count(*)::int AS \"Value\" FROM pg_locks WHERE locktype = 'advisory' AND granted = {granted} AND ((classid::bigint << 32) | objid::bigint) = hashtextextended({key}, 0)"
                )
                .ToListAsync()
        )[0];
    }

    private async Task<int> BlockedBackendsAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return (
            await db
                .Database.SqlQueryRaw<int>(
                    "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'"
                )
                .ToListAsync()
        )[0];
    }

    private Task WaitersAsync(Guid invoiceId, int expected) =>
        UntilAsync(async () => await LockCountAsync(invoiceId, granted: false) == expected);

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 400; attempt++)
        {
            if (await condition())
                return;
            await Task.Delay(25);
        }
        throw new TimeoutException("La operación no llegó a esperar el bloqueo.");
    }

    /// <summary>Una factura autorizada conserva su vínculo; una liberada queda sin efectos.</summary>
    private async Task AssertConsistentAsync(Guid orderId, Guid invoiceId, bool authorized)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var invoice = await db.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
        var link = await db.SalesOrderInvoiceLinks.AsNoTracking()
            .SingleAsync(l => l.OrderId == orderId && l.InvoiceId == invoiceId);
        var movements = await db.StockMovements.CountAsync(m => m.SourceDocId == invoiceId);

        invoice.Status.ToString().Should().Be(authorized ? "Authorized" : "Draft");
        link.Closure.Should().Be(authorized ? null : SalesOrderInvoiceLinkClosure.Released);
        movements.Should().Be(authorized ? 1 : 0);
    }

    private async Task NoLinksAsync(Guid orderId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        (await db.SalesOrderInvoiceLinks.AnyAsync(l => l.OrderId == orderId)).Should().BeFalse();
    }

    private async Task<int> InvoiceCountAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return await db.SalesInvoices.CountAsync();
    }

    private static object QuoteLine(
        string vatCode,
        decimal? unitPrice = null,
        decimal? targetTotal = null,
        string? ice = null,
        string? irbpnr = null
    ) => new { vatCode, iceCode = ice, irbpnrCode = irbpnr, unitPrice, targetTotal };

    /// <summary>Tipo, categoría hoja y marca de ítems (catálogos de Productos, no configuración tributaria).</summary>
    private async Task<(Guid TypeId, Guid CategoryId, Guid BrandId)> ItemCatalogAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var typeId = await db.Set<ItemTypeDefinition>().Where(t => t.TenantId == _f.TenantId && t.CompanyId == _f.CompanyId)
            .Select(t => t.Id).FirstAsync();
        var category = ItemCategoryNode.Create(_f.TenantId, _f.CompanyId, $"C{Guid.NewGuid():N}"[..10], "Bebidas", CategoryNodeLevel.Category, by);
        category.SetPath("/" + category.Id);
        var brand = Brand.Create(_f.TenantId, _f.CompanyId, $"B{Guid.NewGuid():N}"[..10], "Marca bebidas", by);
        db.Set<ItemCategoryNode>().Add(category);
        db.Set<Brand>().Add(brand);
        await db.SaveChangesAsync();
        return (typeId, category.Id, brand.Id);
    }

    private static string Ean13()
    {
        var digits = string.Concat(Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)));
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return digits + (10 - sum % 10) % 10;
    }

    private const string Responsibilities = "/api/v1/companies/profile/special-tax-responsibilities";

    private Task<Reply> SetResponsibilityAsync(params (string Category, bool Responsible)[] changes) =>
        PutAsync(Responsibilities, new
        {
            responsibilities = changes.Select(c => new { sriTaxCategoryCode = c.Category, isResponsibleOnSales = c.Responsible }),
        });

    /// <summary>
    /// La empresa se declara responsable de esos impuestos especiales en ventas desde su configuración
    /// oficial (ADR-032); al terminar se revierte por el mismo endpoint.
    /// </summary>
    private async Task<IAsyncDisposable> ResponsibleForAsync(params string[] categories)
    {
        var reply = await SetResponsibilityAsync(categories.Select(c => (c, true)).ToArray());
        reply.Status.Should().Be(HttpStatusCode.OK, reply.Body);
        return new Cleanup(async () =>
            (await SetResponsibilityAsync(categories.Select(c => (c, false)).ToArray())).Status
                .Should().Be(HttpStatusCode.OK));
    }

    private async Task<List<ERP.Domain.Configuration.Entities.ConfigurationChangeLog>> ResponsibilityLogAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return await db.ConfigurationChangeLogs.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.EntityType == nameof(CompanySpecialTaxResponsibility))
            .OrderBy(l => l.ChangedAtUtc).ThenBy(l => l.FieldName).ToListAsync();
    }

    private sealed class Cleanup(Func<Task> action) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await action();
    }

    private async Task<int> OrderCountAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return await db.Set<SalesOrder>().IgnoreQueryFilters().CountAsync();
    }

    /// <summary>Ítem vendible del mismo tenant en otra empresa: nunca visible para la empresa activa.</summary>
    private async Task<Guid> CreateItemInAnotherCompanyAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var company = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(
            _f.TenantId,
            taxIdentificationNumber: $"178{Guid.NewGuid():N}"[..13],
            legalName: "Otra empresa S.A.",
            createdBy: by
        );
        db.Companies.Add(company);
        var type = ItemTypeDefinition.Create(_f.TenantId, company.Id, "MERCH", "Mercadería", 1, by);
        db.Add(type);
        await db.SaveChangesAsync();
        var item = Item.Create(
            _f.TenantId,
            $"PX-{Guid.NewGuid():N}"[..14],
            "Item ajeno",
            "Item ajeno",
            type.Id,
            "UNIT",
            ItemTaxConfig.Create(saleVatCode: _f.VatCode, purchaseVatCode: null),
            ItemSaleConfig.Create(isForSale: true, maxDiscountPercent: null),
            ItemStockConfig.Create(stockControlEnabled: false),
            by,
            companyId: company.Id,
            nature: ItemNature.Service
        );
        item.UpdateBaseSalePrice(1m, by);
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    /// <summary>Huella de inventario, cartera, caja, contabilidad, comprobantes y secuenciales.</summary>
    private async Task<string> EffectsAsync(bool includeInvoices = true)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var stock = await db.CurrentStocks.OrderBy(s => s.Id)
            .Select(s => $"{s.Quantity}/{s.ReservedQuantity}/{s.TotalStockValue}")
            .ToListAsync();
        var sequences = await db.DocumentSequences.IgnoreQueryFilters()
            .SumAsync(s => (long)s.CurrentSeq);
        return string.Join(
            "|",
            await db.StockMovements.CountAsync(),
            string.Join(",", stock),
            includeInvoices ? await db.SalesInvoices.CountAsync() : 0,
            await db.SalesReceivables.CountAsync(),
            await db.CashMovements.CountAsync(),
            await db.JournalEntries.CountAsync(),
            await db.ElectronicDocuments.CountAsync(),
            sequences
        );
    }

    private async Task<decimal> AvailableAsync(Guid itemId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return await db.CurrentStocks
            .Where(s => s.ProductId == itemId && s.WarehouseId == _f.WarehouseId)
            .SumAsync(s => s.Quantity - s.ReservedQuantity);
    }

    private async Task<Guid> CreateItemAsync(
        decimal basePrice,
        decimal? maxDiscount = null,
        bool service = false,
        Action<Item, Guid>? configure = null,
        string name = "Item pedido"
    )
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var typeId = await db.Set<ItemTypeDefinition>()
            .Where(t => t.TenantId == _f.TenantId && t.CompanyId == _f.CompanyId)
            .Select(t => t.Id)
            .FirstAsync();
        var item = Item.Create(
            _f.TenantId,
            $"PF-{Guid.NewGuid():N}"[..14],
            name,
            name,
            typeId,
            "UNIT",
            ItemTaxConfig.Create(saleVatCode: _f.VatCode, purchaseVatCode: null),
            ItemSaleConfig.Create(isForSale: true, maxDiscountPercent: maxDiscount),
            ItemStockConfig.Create(stockControlEnabled: !service),
            by,
            companyId: _f.CompanyId,
            nature: service ? ItemNature.Service : ItemNature.Product
        );
        item.UpdateBaseSalePrice(basePrice, by);
        configure?.Invoke(item, by);
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    private async Task<(Guid ItemId, Guid PackagingId)> CreatePackagedItemAsync(
        decimal basePrice,
        decimal stock
    )
    {
        var itemId = await CreateItemAsync(
            basePrice,
            configure: (item, by) =>
                item.ReplacePackagingLevels(
                    [
                        ("UNIDAD X1", 1, 1m, "UNIT", null, null, true, false, true),
                        ("CAJA X12", 2, 12m, "CAJA", null, null, false, false, false),
                    ],
                    by
                )
        );
        await using var db = Db(out var scope);
        using var _ = scope;
        var repository = scope.ServiceProvider.GetRequiredService<IStockRepository>();
        await repository.AppendMovementAsync(
            _f.TenantId,
            _f.CompanyId,
            itemId,
            _f.WarehouseId,
            StockMovementType.PurchaseEntry,
            stock,
            "UNIT",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)),
            "STOCK-PEDIDOS",
            null,
            null,
            Guid.NewGuid(),
            unitCost: 1m
        );
        await repository.SaveChangesWithSequenceRetryAsync();
        var created = await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == itemId);
        return (itemId, created.PackagingLevels.Single(p => p.Name == "CAJA X12").Id);
    }

    private async Task ChangeItemAsync(Guid itemId, Action<Item> change)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var item = await db.Items.SingleAsync(i => i.Id == itemId);
        change(item);
        await db.SaveChangesAsync();
    }

    private async Task<Guid> CreateBranchForAsync(Guid userId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var code = $"S{Guid.NewGuid():N}"[..8];
        var branch = Branch.Create(
            _f.TenantId, code, "Av. 2", code, description: null, reference: null,
            postalCode: null, phone: null, secondaryPhone: null, email: null, website: null,
            managerName: null, managerPosition: null, managerEmail: null, managerPhone: null,
            countryId: null, provinceId: null, cantonId: null, parishId: null, latitude: null,
            longitude: null, openingDate: null, internalNotes: null, isMainBranch: false,
            createdBy: by, companyId: _f.CompanyId
        );
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        var membership = await db.CompanyUserMemberships.IgnoreQueryFilters()
            .SingleAsync(m => m.CompanyId == _f.CompanyId && m.IdentityUserId == userId);
        db.CompanyUserBranches.Add(
            CompanyUserBranch.Create(_f.TenantId, _f.CompanyId, membership.Id, branch.Id, by)
        );
        await db.SaveChangesAsync();
        return branch.Id;
    }
}
