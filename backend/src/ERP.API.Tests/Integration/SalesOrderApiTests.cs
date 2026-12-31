using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Configuration.Constants;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// PEDIDOS-VENTA-V1 F1 — contrato HTTP de la Orden de Pedido en borrador sobre PostgreSQL real y
/// el pipeline completo: alta, numeración, idempotencia, concurrencia, reglas comerciales (las
/// mismas del borrador de factura), edición, cancelación, historial, alcance y ausencia de efectos.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesOrderApiTests : IClassFixture<SalesReturnFlowFixture>
{
    private const string Orders = "/api/v1/sales/orders";
    private readonly SalesReturnFlowFixture _f;

    public SalesOrderApiTests(SalesReturnFlowFixture fixture) => _f = fixture;

    // ── Alta y efectos ───────────────────────────────────────────────────

    [Fact]
    public async Task Crear_borrador_asigna_numero_y_no_produce_efectos_operativos()
    {
        await SignInAsync();
        var before = await EffectsAsync();

        var order = await CreateAsync(Payload(Line(_f.ItemId, 3m, 20m, _f.WarehouseId)));

        order.GetProperty("status").GetString().Should().Be("Draft");
        order.GetProperty("orderNumber").GetString().Should().MatchRegex("^PED-[0-9]{8}$");
        order.GetProperty("totals").GetProperty("taxableBase").GetDecimal().Should().Be(60m);
        order.GetProperty("rowVersion").GetUInt32().Should().BeGreaterThan(0u);
        order.GetProperty("lines")[0].GetProperty("vatCode").GetString().Should().Be(_f.VatCode);
        (await EffectsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Un_servicio_se_pide_sin_bodega()
    {
        await SignInAsync();
        var service = await CreateItemAsync(basePrice: 15m, service: true);

        var order = await CreateAsync(Payload(Line(service, 2m, 15m)));

        var line = order.GetProperty("lines")[0];
        line.GetProperty("warehouseId").ValueKind.Should().Be(JsonValueKind.Null);
        order.GetProperty("totals").GetProperty("taxableBase").GetDecimal().Should().Be(30m);
    }

    [Fact]
    public async Task La_presentacion_convierte_a_unidad_base_y_aplica_el_piso_escalado()
    {
        await SignInAsync();
        var (item, packaging) = await CreatePackagedItemAsync(basePrice: 10m, maxDiscount: 10m);

        var rejected = await PostAsync(
            Orders,
            Payload(Line(item, 2m, 107m, _f.WarehouseId, packagingLevelId: packaging))
        );
        var order = await CreateAsync(
            Payload(Line(item, 2m, 108m, _f.WarehouseId, packagingLevelId: packaging))
        );

        rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
        var line = order.GetProperty("lines")[0];
        line.GetProperty("conversionFactor").GetDecimal().Should().Be(12m);
        line.GetProperty("quantityInBaseUom").GetString().Should().Be("24"); // ExactDecimal (ADR-053 §21)
        line.GetProperty("uomCode").GetString().Should().Be("CAJA");
        line.GetProperty("listPrice").GetDecimal().Should().Be(120m);
    }

    // ── Numeración, idempotencia y rollback ──────────────────────────────

    [Fact]
    public async Task Altas_concurrentes_numeran_sin_duplicados_ni_huecos()
    {
        await SignInAsync();
        var first = Number(await CreateAsync(Payload(ValidLine())));

        var results = await Task.WhenAll(
            Enumerable.Range(0, 12).Select(_ => PostAsync(Orders, Payload(ValidLine())))
        );

        results.Should().OnlyContain(r => r.Status == HttpStatusCode.Created);
        results
            .Select(r => Number(Data(r.Body)))
            .Order()
            .Should()
            .Equal(Enumerable.Range(first + 1, 12));
    }

    [Fact]
    public async Task El_mismo_intento_concurrente_crea_un_solo_pedido_y_otra_intencion_conflicta()
    {
        await SignInAsync();
        var requestId = Guid.NewGuid();
        var payload = Payload(ValidLine(), clientRequestId: requestId);
        var previous = Number(await CreateAsync(Payload(ValidLine())));

        var results = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => PostAsync(Orders, payload))
        );
        var replay = await PostAsync(Orders, payload);
        var different = await PostAsync(
            Orders,
            Payload(Line(_f.ItemId, 9m, 20m, _f.WarehouseId), clientRequestId: requestId)
        );
        var next = Number(await CreateAsync(Payload(ValidLine())));

        results.Should().OnlyContain(r => r.Status == HttpStatusCode.Created);
        results
            .Append(replay)
            .Select(r => Data(r.Body).GetProperty("id").GetGuid())
            .Distinct()
            .Should()
            .ContainSingle();
        different.Status.Should().Be(HttpStatusCode.Conflict, different.Body);
        next.Should().Be(previous + 2, "los reintentos y el conflicto no consumen número");
        await using var db = Db(out var scope);
        using (scope)
            (await db.SalesOrders.CountAsync(o => o.ClientRequestId == requestId)).Should().Be(1);
    }

    [Fact]
    public async Task Un_alta_rechazada_no_persiste_ni_consume_numero()
    {
        await SignInAsync();
        var previous = Number(await CreateAsync(Payload(ValidLine())));
        var count = await OrderCountAsync();
        var service = await CreateItemAsync(basePrice: 5m, service: true);
        var foreignWarehouse = await CreateWarehouseInOtherBranchAsync();
        var inactiveCustomer = await CreateCustomerAsync(active: false);

        object[] invalid =
        [
            Payload(Line(service, 1m, 5m, _f.WarehouseId)),
            Payload(Line(_f.ItemId, 1m, 20m)),
            Payload(Line(_f.ItemId, 1m, 20m, foreignWarehouse)),
            Payload(ValidLine(), customerId: inactiveCustomer),
            // La primera línea es válida: el rechazo de la segunda no deja nada.
            Payload([ValidLine(), Line(Guid.NewGuid(), 1m, 1m, _f.WarehouseId)]),
        ];
        foreach (var payload in invalid)
        {
            var result = await PostAsync(Orders, payload);
            result.Status.Should().Be(HttpStatusCode.UnprocessableEntity, result.Body);
        }
        var unknown = await PostAsync(Orders, Payload(ValidLine(), customerId: Guid.NewGuid()));

        unknown.Status.Should().Be(HttpStatusCode.NotFound, unknown.Body);
        (await OrderCountAsync()).Should().Be(count);
        Number(await CreateAsync(Payload(ValidLine()))).Should().Be(previous + 1);
    }

    // ── D-1: mismas reglas que el borrador de factura ────────────────────

    [Fact]
    public async Task El_piso_de_precio_rechaza_igual_que_el_borrador_de_factura()
    {
        await SignInAsync();
        await OpenCashSessionAsync();
        var item = await CreateItemAsync(basePrice: 100m, maxDiscount: 10m);

        var order = await PostAsync(Orders, Payload(Line(item, 1m, 89.99m, _f.WarehouseId)));
        var invoice = await PostInvoiceDraftAsync(item, 89.99m, 0m);
        var accepted = await PostAsync(Orders, Payload(Line(item, 1m, 90m, _f.WarehouseId)));

        order.Status.Should().Be(HttpStatusCode.UnprocessableEntity, order.Body);
        invoice.Status.Should().Be(HttpStatusCode.UnprocessableEntity, invoice.Body);
        Message(order.Body).Should().Be(Message(invoice.Body));
        Message(order.Body).Should().Contain("descuento máximo permitido para este producto (10");
        accepted.Status.Should().Be(HttpStatusCode.Created, accepted.Body);
    }

    [Theory]
    [InlineData("False", "0", "no permite aplicar descuentos manuales")]
    [InlineData("True", "5", "el descuento máximo permitido es 5")]
    public async Task La_politica_de_descuento_manual_rechaza_igual_que_la_factura(
        string allowed,
        string max,
        string expected
    )
    {
        await SignInAsync();
        await OpenCashSessionAsync();
        var item = await CreateItemAsync(basePrice: 50m);
        await SetSettingsAsync(
            (OrgSettingKeys.SalesPos.AllowManualDiscount, allowed, SettingDataType.Bool),
            (OrgSettingKeys.SalesPos.MaxDiscountPercent, max, SettingDataType.Decimal)
        );
        try
        {
            var order = await PostAsync(
                Orders,
                Payload(Line(item, 1m, 50m, _f.WarehouseId, discountPct: 8m))
            );
            var invoice = await PostInvoiceDraftAsync(item, 50m, 8m);

            order.Status.Should().Be(HttpStatusCode.UnprocessableEntity, order.Body);
            invoice.Status.Should().Be(HttpStatusCode.UnprocessableEntity, invoice.Body);
            Message(order.Body).Should().Be(Message(invoice.Body));
            Message(order.Body).Should().Contain(expected);
        }
        finally
        {
            await ClearDiscountSettingsAsync();
        }
    }

    [Fact]
    public async Task La_precision_de_la_empresa_gobierna_cantidad_precio_y_descuento()
    {
        await SignInAsync();
        var item = await CreateItemAsync(basePrice: 10m);
        await using var db = Db(out var scope);
        using var _ = scope;
        var policy = await db.CompanyPrecisionPolicies.SingleAsync(p => p.CompanyId == _f.CompanyId);
        decimal Beyond(int decimals) => 1m + 1m / (decimal)Math.Pow(10, decimals + 1);
        var longPrice = 10m + 1m / (decimal)Math.Pow(10, policy.SalesUnitPriceDecimals + 1);

        var quantity = await PostAsync(
            Orders,
            Payload(Line(item, Beyond(policy.QuantityDecimals), 10m, _f.WarehouseId))
        );
        var discount = await PostAsync(
            Orders,
            Payload(
                Line(item, 1m, 10m, _f.WarehouseId, discountPct: Beyond(policy.PercentageDecimals))
            )
        );
        var order = await CreateAsync(Payload(Line(item, 3m, longPrice, _f.WarehouseId)));

        quantity.Status.Should().Be(HttpStatusCode.UnprocessableEntity, quantity.Body);
        discount.Status.Should().Be(HttpStatusCode.UnprocessableEntity, discount.Body);
        order
            .GetProperty("lines")[0]
            .GetProperty("unitPrice")
            .GetDecimal()
            .Should()
            .Be(
                Math.Round(longPrice, policy.SalesUnitPriceDecimals, MidpointRounding.AwayFromZero)
            );
    }

    [Fact]
    public async Task Consultar_no_recalcula_precios_y_editar_vuelve_a_validar_las_reglas()
    {
        await SignInAsync();
        var item = await CreateItemAsync(basePrice: 100m, maxDiscount: 10m);
        var order = await CreateAsync(Payload(Line(item, 1m, 95m, _f.WarehouseId)));
        var id = order.GetProperty("id").GetGuid();
        await using (var db = Db(out var scope))
        using (scope)
        {
            var entity = await db.Items.SingleAsync(i => i.Id == item);
            entity.UpdateBaseSalePrice(200m, Guid.NewGuid());
            await db.SaveChangesAsync();
        }

        var read = await GetDataAsync($"{Orders}/{id}");
        var update = await PutAsync(
            $"{Orders}/{id}",
            Payload(
                Line(item, 2m, 95m, _f.WarehouseId, id: LineId(order, 0)),
                rowVersion: Version(order)
            )
        );

        read.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal().Should().Be(95m);
        read.GetProperty("lines")[0].GetProperty("listPrice").GetDecimal().Should().Be(100m);
        update.Status.Should().Be(HttpStatusCode.UnprocessableEntity, update.Body);
    }

    // ── Edición, cancelación, historial ──────────────────────────────────

    [Fact]
    public async Task Editar_conserva_lineas_controla_la_version_y_registra_historial()
    {
        var userId = await SignInAsync();
        var order = await CreateAsync(
            Payload([ValidLine(), Line(_f.ItemId, 1m, 5m, _f.WarehouseId)])
        );
        var id = order.GetProperty("id").GetGuid();
        var kept = LineId(order, 0);
        var body = Payload(
            [
                Line(_f.ItemId, 4m, 25m, _f.WarehouseId, id: kept),
                Line(_f.ItemId, 1m, 7m, _f.WarehouseId),
            ],
            rowVersion: Version(order),
            notes: "Entregar en la mañana"
        );

        var updated = await PutAsync($"{Orders}/{id}", body);
        var stale = await PutAsync($"{Orders}/{id}", body);

        updated.Status.Should().Be(HttpStatusCode.OK, updated.Body);
        var result = Data(updated.Body);
        result.GetProperty("orderNumber").GetString()
            .Should()
            .Be(order.GetProperty("orderNumber").GetString());
        result.GetProperty("totals").GetProperty("taxableBase").GetDecimal().Should().Be(107m);
        result.GetProperty("lines").GetArrayLength().Should().Be(2);
        LineId(result, 0).Should().Be(kept);
        LineId(result, 1).Should().NotBe(LineId(order, 1));
        Version(result).Should().NotBe(Version(order));
        stale.Status.Should().Be(HttpStatusCode.Conflict, stale.Body);
        Code(stale.Body).Should().Be("CONCURRENCY_CONFLICT");

        var history = await GetDataAsync($"{Orders}/{id}/history");
        history.GetArrayLength().Should().Be(2);
        var edit = history[0];
        edit.GetProperty("action").GetString().Should().Be("Updated");
        edit.GetProperty("userName").GetString().Should().NotBeNullOrWhiteSpace();
        edit.GetProperty("previous").GetProperty("subtotal").GetDecimal().Should().Be(65m);
        edit.GetProperty("current").GetProperty("subtotal").GetDecimal().Should().Be(107m);
        history[1].GetProperty("action").GetString().Should().Be("Created");
        history[1].GetProperty("previous").ValueKind.Should().Be(JsonValueKind.Null);
        await using var db = Db(out var scope);
        using (scope)
            (await db.SalesOrderAudits.Where(a => a.EntityId == id).ToListAsync())
                .Should()
                .OnlyContain(a => a.UserId == userId && a.BranchId == _f.BranchId);
    }

    [Fact]
    public async Task Ediciones_concurrentes_con_la_misma_version_aceptan_solo_una()
    {
        await SignInAsync();
        var order = await CreateAsync(Payload(ValidLine()));
        var id = order.GetProperty("id").GetGuid();
        var lineId = LineId(order, 0);

        var results = await Task.WhenAll(
            Enumerable
                .Range(2, 6)
                .Select(quantity =>
                    PutAsync(
                        $"{Orders}/{id}",
                        Payload(
                            Line(_f.ItemId, quantity, 20m, _f.WarehouseId, id: lineId),
                            rowVersion: Version(order)
                        )
                    )
                )
        );

        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.Status == HttpStatusCode.Conflict).Should().Be(5);
        (await GetDataAsync($"{Orders}/{id}/history")).GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Cancelar_conserva_el_documento_exige_motivo_y_es_terminal()
    {
        await SignInAsync();
        var order = await CreateAsync(Payload(ValidLine()));
        var id = order.GetProperty("id").GetGuid();
        var before = await EffectsAsync();

        var blank = await CancelAsync(id, Version(order), "   ");
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => CancelAsync(id, Version(order), "Cliente desiste"))
        );
        var read = await GetDataAsync($"{Orders}/{id}");
        var again = await CancelAsync(id, Version(read), "Otra vez");
        var edit = await PutAsync(
            $"{Orders}/{id}",
            Payload(
                Line(_f.ItemId, 1m, 20m, _f.WarehouseId, id: LineId(order, 0)),
                rowVersion: Version(read)
            )
        );
        var next = await CreateAsync(Payload(ValidLine()));

        Code(blank.Body).Should().Be("SALES_ORDER_REASON_REQUIRED");
        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.Status == HttpStatusCode.Conflict).Should().Be(3);
        read.GetProperty("status").GetString().Should().Be("Cancelled");
        read.GetProperty("cancelledReason").GetString().Should().Be("Cliente desiste");
        read.GetProperty("lines").GetArrayLength().Should().Be(1);
        Code(again.Body).Should().Be("SALES_ORDER_INVALID_STATE");
        Code(edit.Body).Should().Be("SALES_ORDER_INVALID_STATE");
        Number(next).Should().BeGreaterThan(Number(order), "un número cancelado no se reutiliza");
        var history = await GetDataAsync($"{Orders}/{id}/history");
        history[0].GetProperty("action").GetString().Should().Be("Cancelled");
        history[0].GetProperty("reason").GetString().Should().Be("Cliente desiste");
        (await EffectsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task No_existen_operaciones_de_fases_posteriores()
    {
        await SignInAsync();
        var order = await CreateAsync(Payload(ValidLine()));
        var id = order.GetProperty("id").GetGuid();

        foreach (var operation in new[] { "confirm", "reserve", "prepare", "deliver" })
            (await PostAsync($"{Orders}/{id}/{operation}", new { }))
                .Status.Should()
                .Be(HttpStatusCode.NotFound, operation);
    }

    [Fact]
    public async Task El_detalle_ofrece_presentaciones_y_la_edicion_las_cambia_sin_cambiar_la_linea()
    {
        await SignInAsync();
        var (item, packagingLevelId) = await CreatePackagedItemAsync(basePrice: 10m, maxDiscount: 10m);
        var order = await CreateAsync(Payload(Line(item, 2m, 10m, _f.WarehouseId)));
        var id = order.GetProperty("id").GetGuid();
        var before = await EffectsAsync();

        var read = await GetDataAsync($"{Orders}/{id}");
        var update = await PutAsync(
            $"{Orders}/{id}",
            Payload(
                Line(
                    item,
                    2m,
                    120m,
                    _f.WarehouseId,
                    packagingLevelId: packagingLevelId,
                    id: LineId(order, 0)
                ),
                rowVersion: Version(read)
            )
        );
        var after = await GetDataAsync($"{Orders}/{id}");
        var history = await GetDataAsync($"{Orders}/{id}/history");

        read.GetProperty("lines")[0]
            .GetProperty("availablePresentations")
            .EnumerateArray()
            .Select(p => p.GetProperty("id").GetGuid())
            .Should()
            .Contain(packagingLevelId);
        update.Status.Should().Be(HttpStatusCode.OK, update.Body);
        var line = after.GetProperty("lines")[0];
        line.GetProperty("id").GetGuid().Should().Be(LineId(order, 0));
        line.GetProperty("packagingLevelId").GetGuid().Should().Be(packagingLevelId);
        line.GetProperty("conversionFactor").GetDecimal().Should().Be(12m);
        line.GetProperty("quantityInBaseUom").GetString().Should().Be("24"); // ExactDecimal (ADR-053 §21)
        after.GetProperty("totals").GetProperty("taxableBase").GetDecimal().Should().Be(240m);
        history[0].GetProperty("action").GetString().Should().Be("Updated");
        (await EffectsAsync()).Should().Be(before);
    }

    // ── Impuestos: paridad con Facturación, historia y cálculo sin guardar ─

    private const string IcePercentage = "3023";
    private const string IceSpecific = "3011";
    private const string Irbpnr = "5001";

    [Fact]
    public async Task Los_impuestos_del_pedido_son_los_mismos_del_borrador_de_factura()
    {
        await SignInAsync();
        await OpenCashSessionAsync();
        await SetSpecificIceValueAsync(0.1875m);
        await using var responsibility = await ResponsibleForAsync("3", "5");

        var plain = await CreateItemAsync(basePrice: 100m);
        var zeroRate = await CreateItemAsync(basePrice: 10m, vatCode: "0");
        var service = await CreateItemAsync(basePrice: 15m, service: true);
        var ice = await CreateItemAsync(basePrice: 33.33m, configure: Special(("3", IcePercentage)));
        var (specific, box) = await CreatePackagedItemAsync(basePrice: 1m, maxDiscount: 50m);
        await ConfigureSpecialAsync(specific, ("3", IceSpecific), ("5", Irbpnr));
        (Guid Item, decimal Quantity, decimal Price, decimal Discount, Guid? Warehouse, Guid? Packaging)[]
            lines =
            [
                (plain, 3m, 100m, 7.5m, _f.WarehouseId, null),
                (zeroRate, 3m, 0.335m * 100m, 0m, _f.WarehouseId, null),
                (service, 1m, 15.005m, 0m, null, null),
                (ice, 7m, 33.33m, 3.33m, _f.WarehouseId, null),
                (specific, 5m, 12.07m, 2.5m, _f.WarehouseId, box),
            ];

        var order = await CreateAsync(
            Payload(
                lines
                    .Select(l =>
                        Line(l.Item, l.Quantity, l.Price, l.Warehouse, l.Discount, l.Packaging)
                    )
                    .ToArray()
            )
        );
        var invoice = await PostAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = Today(),
                paymentTermId = _f.CashPaymentTermId,
                lines = lines.Select(l => new
                {
                    itemId = l.Item,
                    description = "Producto pedido",
                    quantity = l.Quantity,
                    unitPrice = l.Price,
                    discountPct = l.Discount,
                    vatCode = _f.VatCode,
                    warehouseId = l.Warehouse,
                    packagingLevelId = l.Packaging,
                }),
            }
        );
        invoice.Status.Should().Be(HttpStatusCode.Created, invoice.Body);

        await using var db = Db(out var scope);
        using var _ = scope;
        var invoiceId = Data(invoice.Body).GetProperty("id").GetGuid();
        var orderId = order.GetProperty("id").GetGuid();
        var billedInvoice = await db.SalesInvoices.AsNoTracking()
            .Include(i => i.Lines)
                .ThenInclude(l => l.Taxes)
            .SingleAsync(i => i.Id == invoiceId);
        var billed = billedInvoice.Lines.OrderBy(l => l.SortOrder).ToList();
        var ordered = (
            await db.SalesOrders.AsNoTracking()
                .Include(o => o.Lines)
                    .ThenInclude(l => l.Taxes)
                .SingleAsync(o => o.Id == orderId)
        ).Lines;

        ordered.Should().HaveCount(billed.Count);
        for (var i = 0; i < billed.Count; i++)
        {
            var expected = billed[i];
            var actual = ordered[i];
            actual.ItemId.Should().Be(expected.ItemId!.Value);
            actual.QuantityInBaseUom.Should().Be(expected.QuantityInBaseUom);
            actual.DiscountAmount.Should().Be(expected.DiscountAmount, "línea {0}", i);
            actual.TaxableBase.Should().Be(expected.TaxableBase, "línea {0}", i);
            actual.TaxInclusiveTotal.Should().Be(expected.TaxInclusiveTotal, "línea {0}", i);
            actual
                .Taxes.Select(t =>
                    $"{t.TaxCode}|{t.TaxRateCode}|{t.TaxName}|{t.Rate:0.####}|{t.CalculationType}|{t.TaxableBase:0.00}|{t.TaxAmount:0.00}"
                )
                .Should()
                .BeEquivalentTo(
                    expected.Taxes.Select(t =>
                        $"{t.TaxCode}|{t.TaxRateCode}|{t.TaxName}|{t.Rate:0.####}|{t.CalculationType}|{t.TaxableBase:0.00}|{t.TaxAmount:0.00}"
                    ),
                    "línea {0}",
                    i
                );
        }
        ordered[1].Taxes.Single().TaxAmount.Should().Be(0m);
        ordered[3].Taxes.Select(t => t.TaxCode).Should().Equal("2", "3");
        ordered[4].Taxes.Select(t => t.TaxCode).Should().Equal("2", "3", "5");
        ordered[4].Taxes[1].TaxAmount.Should().Be(11.25m, "0.1875 por 60 unidades base");
        ordered[4].Taxes[2].TaxAmount.Should().Be(1.20m, "0.02 por 60 unidades base");
        // ADR-053 §20: las líneas exactas coinciden (arriba) y los totales del pedido son la misma
        // proyección declarada que la factura.
        var declared = billedInvoice.FiscalDocument();
        var totals = order.GetProperty("totals");
        totals.GetProperty("totalAmount").GetDecimal().Should().Be(declared.Total);
        totals.GetProperty("subtotal").GetDecimal().Should().Be(declared.GrossAmount);
        totals.GetProperty("totalTax").GetDecimal().Should().Be(declared.TotalTax);
    }

    [Fact]
    public async Task Sin_responsabilidad_de_la_empresa_no_se_aplican_impuestos_especiales()
    {
        await SignInAsync();
        var item = await CreateItemAsync(
            basePrice: 10m,
            configure: Special(("3", IcePercentage), ("5", Irbpnr))
        );

        var order = await CreateAsync(Payload(Line(item, 1m, 10m, _f.WarehouseId)));

        order.GetProperty("lines")[0].GetProperty("taxes").EnumerateArray()
            .Select(t => t.GetProperty("taxCode").GetString())
            .Should()
            .Equal("2");
    }

    [Fact]
    public async Task Un_impuesto_que_el_catalogo_no_resuelve_rechaza_calculo_y_guardado_sin_efectos()
    {
        await SignInAsync();
        await using var responsibility = await ResponsibleForAsync("3");
        var item = await CreateItemAsync(basePrice: 10m, configure: Special(("3", "9999")));
        var before = await OrderCountAsync();

        var saved = await PostAsync(Orders, Payload(Line(item, 1m, 10m, _f.WarehouseId)));
        var calculated = await CalculateAsync(Line(item, 1m, 10m));

        saved.Status.Should().Be(HttpStatusCode.UnprocessableEntity, saved.Body);
        calculated.Status.Should().Be(HttpStatusCode.UnprocessableEntity, calculated.Body);
        Message(saved.Body).Should().Contain("Código ICE '9999' no encontrado o inactivo.");
        Message(calculated.Body).Should().Contain("Código ICE '9999' no encontrado o inactivo.");
        (await OrderCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task El_calculo_sin_guardar_coincide_con_lo_guardado_y_no_produce_efectos()
    {
        await SignInAsync();
        await using var responsibility = await ResponsibleForAsync("3", "5");
        var item = await CreateItemAsync(
            basePrice: 19.99m,
            configure: Special(("3", IcePercentage), ("5", Irbpnr))
        );
        var first = await CreateAsync(Payload(ValidLine()));
        var effects = await EffectsAsync();
        var orders = await OrderCountAsync();

        var calculated = await CalculateAsync(
            Line(item, 3m, 19.99m, discountPct: 5m),
            Line(_f.ItemId, 2m, 20m)
        );

        calculated.Status.Should().Be(HttpStatusCode.OK, calculated.Body);
        (await OrderCountAsync()).Should().Be(orders);
        (await EffectsAsync()).Should().Be(effects);
        var saved = await CreateAsync(
            Payload([
                Line(item, 3m, 19.99m, _f.WarehouseId, 5m),
                Line(_f.ItemId, 2m, 20m, _f.WarehouseId),
            ])
        );
        Number(saved).Should().Be(Number(first) + 1, "calcular no consume numeración");
        var preview = Data(calculated.Body);
        Canonical(preview.GetProperty("totals"))
            .Should()
            .Be(Canonical(saved.GetProperty("totals")));
        for (var i = 0; i < 2; i++)
            foreach (var field in new[] { "discountAmount", "taxableBase", "taxInclusiveTotal", "taxes" })
                Canonical(preview.GetProperty("lines")[i].GetProperty(field))
                    .Should()
                    .Be(Canonical(saved.GetProperty("lines")[i].GetProperty(field)), field);
    }

    [Fact]
    public async Task Consultar_y_cancelar_conservan_los_impuestos_guardados_y_editar_recalcula()
    {
        await SignInAsync();
        var item = await CreateItemAsync(basePrice: 100m);
        var order = await CreateAsync(Payload(Line(item, 1m, 100m, _f.WarehouseId)));
        var id = order.GetProperty("id").GetGuid();
        var totals = Canonical(order.GetProperty("totals"));
        await using (var db = Db(out var scope))
        using (scope)
        {
            var entity = await db.Items.SingleAsync(i => i.Id == item);
            db.Entry(entity).Reference(e => e.TaxConfig).CurrentValue = ItemTaxConfig.Create(
                saleVatCode: "0",
                purchaseVatCode: null
            );
            await db.SaveChangesAsync();
        }

        var read = await GetDataAsync($"{Orders}/{id}");
        var update = await PutAsync(
            $"{Orders}/{id}",
            Payload(
                Line(item, 1m, 100m, _f.WarehouseId, id: LineId(order, 0)),
                rowVersion: Version(read)
            )
        );
        var edited = await GetDataAsync($"{Orders}/{id}");
        await using (var db = Db(out var scope))
        using (scope)
        {
            var entity = await db.Items.SingleAsync(i => i.Id == item);
            db.Entry(entity).Reference(e => e.TaxConfig).CurrentValue = ItemTaxConfig.Create(
                saleVatCode: _f.VatCode,
                purchaseVatCode: null
            );
            await db.SaveChangesAsync();
        }
        var cancel = await CancelAsync(id, Version(edited), "Cliente desiste");

        Canonical(read.GetProperty("totals")).Should().Be(totals);
        update.Status.Should().Be(HttpStatusCode.OK, update.Body);
        edited.GetProperty("totals").GetProperty("totalAmount").GetDecimal().Should().Be(100m);
        Canonical(Data(cancel.Body).GetProperty("totals"))
            .Should()
            .Be(Canonical(edited.GetProperty("totals")));
        var history = await GetDataAsync($"{Orders}/{id}/history");
        history[1].GetProperty("previous").GetProperty("totalAmount").GetDecimal()
            .Should()
            .Be(order.GetProperty("totals").GetProperty("totalAmount").GetDecimal());
        history[1].GetProperty("current").GetProperty("totalAmount").GetDecimal().Should().Be(100m);
    }

    private static Action<Item, Guid> Special(params (string, string)[] configurations) =>
        (item, by) => item.ReplaceSpecialTaxConfigurations(configurations, by);

    private async Task ConfigureSpecialAsync(Guid itemId, params (string, string)[] configurations)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var item = await db.Items.Include(i => i.SpecialTaxConfigurations)
            .SingleAsync(i => i.Id == itemId);
        item.ReplaceSpecialTaxConfigurations(configurations, Guid.NewGuid());
        foreach (var added in item.SpecialTaxConfigurations)
            db.Entry(added).State = EntityState.Added;
        await db.SaveChangesAsync();
    }

    /// <summary>El catálogo sembrado no trae valor unitario para este código específico.</summary>
    private async Task SetSpecificIceValueAsync(decimal value)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var rate = await db.SriIceRates.SingleAsync(r => r.Code == IceSpecific);
        rate.UnitValue = value;
        await db.SaveChangesAsync();
    }

    private async Task<IAsyncDisposable> ResponsibleForAsync(params string[] categories)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var rows = categories
            .Select(c =>
                CompanySpecialTaxResponsibility.Create(_f.CompanyId, _f.TenantId, c, true, null)
            )
            .ToList();
        db.AddRange(rows);
        await db.SaveChangesAsync();
        return new Cleanup(async () =>
        {
            await using var other = Db(out var otherScope);
            using var _ = otherScope;
            other.RemoveRange(rows);
            await other.SaveChangesAsync();
        });
    }

    private sealed class Cleanup(Func<Task> action) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await action();
    }

    private Task<(HttpStatusCode Status, string Body)> CalculateAsync(params object[] lines) =>
        PostAsync($"{Orders}/calculate", new { customerId = _f.CustomerId, lines });

    // ── Consultas y alcance ──────────────────────────────────────────────

    [Fact]
    public async Task El_listado_filtra_por_numero_estado_y_cliente()
    {
        await SignInAsync();
        var customer = await CreateCustomerAsync(active: true);
        var order = await CreateAsync(Payload(ValidLine(), customerId: customer));
        var number = order.GetProperty("orderNumber").GetString();

        var byNumber = await GetDataAsync($"{Orders}?search={number}");
        var byCustomer = await GetDataAsync($"{Orders}?customerId={customer}&state=NotInvoiced");
        var cancelled = await GetDataAsync($"{Orders}?customerId={customer}&state=Cancelled");
        var invalid = await SendAsync(HttpMethod.Get, $"{Orders}?pageSize=500", null);

        byNumber.GetProperty("total").GetInt32().Should().Be(1);
        byCustomer.GetProperty("items")[0].GetProperty("orderNumber").GetString().Should().Be(number);
        byCustomer.GetProperty("items")[0].GetProperty("lineCount").GetInt32().Should().Be(1);
        cancelled.GetProperty("total").GetInt32().Should().Be(0);
        invalid.Status.Should().Be(HttpStatusCode.UnprocessableEntity, invalid.Body);
    }

    [Fact]
    public async Task Otra_sucursal_u_otra_empresa_no_ven_ni_modifican_el_pedido()
    {
        var userId = await SignInAsync();
        var order = await CreateAsync(Payload(ValidLine()));
        var id = order.GetProperty("id").GetGuid();
        var otherBranch = await CreateBranchForAsync(userId);

        _f.Client.DefaultRequestHeaders.Remove("X-Branch-Id");
        _f.Client.DefaultRequestHeaders.Add("X-Branch-Id", otherBranch.ToString());
        try
        {
            (await SendAsync(HttpMethod.Get, $"{Orders}/{id}", null))
                .Status.Should()
                .Be(HttpStatusCode.NotFound);
            (await SendAsync(HttpMethod.Get, $"{Orders}/{id}/history", null))
                .Status.Should()
                .Be(HttpStatusCode.NotFound);
            (await CancelAsync(id, Version(order), "ajeno"))
                .Status.Should()
                .Be(HttpStatusCode.NotFound);
            (await GetDataAsync($"{Orders}?search={order.GetProperty("orderNumber").GetString()}"))
                .GetProperty("total")
                .GetInt32()
                .Should()
                .Be(0);
        }
        finally
        {
            _f.SetActiveContext(userId);
        }

        // Aislamiento en persistencia: el repositorio, con otra empresa activa, no encuentra nada.
        using var scope = _f.CreateDbScope();
        var repository =
            scope.ServiceProvider.GetRequiredService<ERP.Domain.Modules.Sales.Interfaces.ISalesOrderRepository>();
        (await repository.GetByIdAsync(Guid.NewGuid(), _f.BranchId, id)).Should().BeNull();
        (await repository.GetByIdAsync(_f.TenantId, Guid.NewGuid(), id)).Should().BeNull();
        (await repository.GetByIdAsync(_f.TenantId, _f.BranchId, id)).Should().NotBeNull();
    }

    [Fact]
    public async Task La_busqueda_de_items_del_pedido_no_expone_costos()
    {
        await SignInAsync();

        var found = await GetDataAsync(
            $"{Orders}/item-search?q=Producto&warehouseId={_f.WarehouseId}&customerId={_f.CustomerId}"
        );

        found.GetArrayLength().Should().BeGreaterThan(0);
        var names = found[0].EnumerateObject().Select(p => p.Name).ToList();
        names.Should().Contain(["availableStock", "salePriceWithoutTax", "packagingLevels"]);
        names.Should().NotContain(n => n.Contains("cost", StringComparison.OrdinalIgnoreCase));
        found.GetRawText().Should().NotContainEquivalentOf("cost");
    }

    // ── Apoyo ────────────────────────────────────────────────────────────

    private async Task<Guid> SignInAsync()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        return userId;
    }

    private async Task OpenCashSessionAsync()
    {
        var cashRegisterId = await _f.CreateCashRegisterAsync();
        var response = await PostAsync(
            "/api/v1/cash-sessions/open",
            new { cashRegisterId, openingAmount = 10m }
        );
        response.Status.Should().Be(HttpStatusCode.Created, response.Body);
    }

    private Task<(HttpStatusCode Status, string Body)> PostInvoiceDraftAsync(
        Guid itemId,
        decimal unitPrice,
        decimal discountPct
    ) =>
        PostAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = Today(),
                paymentTermId = _f.CashPaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId,
                        description = "Producto pedido",
                        quantity = 1m,
                        unitPrice,
                        discountPct,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
            }
        );

    private object ValidLine() => Line(_f.ItemId, 3m, 20m, _f.WarehouseId);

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

    private object Payload(
        object line,
        Guid? customerId = null,
        Guid? clientRequestId = null,
        uint rowVersion = 0,
        string? notes = null
    ) => Payload(new[] { line }, customerId, clientRequestId, rowVersion, notes);

    private object Payload(
        object[] lines,
        Guid? customerId = null,
        Guid? clientRequestId = null,
        uint rowVersion = 0,
        string? notes = null
    ) =>
        new
        {
            orderDate = Today(),
            customerId = customerId ?? _f.CustomerId,
            paymentTermId = _f.CashPaymentTermId,
            notes,
            rowVersion,
            clientRequestId = clientRequestId ?? Guid.NewGuid(),
            lines,
        };

    private static string Today() =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)).ToString("yyyy-MM-dd");

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpMethod method,
        string url,
        object? body
    )
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await _f.Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<(HttpStatusCode Status, string Body)> PostAsync(string url, object body) =>
        SendAsync(HttpMethod.Post, url, body);

    private Task<(HttpStatusCode Status, string Body)> PutAsync(string url, object body) =>
        SendAsync(HttpMethod.Put, url, body);

    private Task<(HttpStatusCode Status, string Body)> CancelAsync(
        Guid id,
        uint rowVersion,
        string reason
    ) => PostAsync($"{Orders}/{id}/cancel", new { rowVersion, reason });

    private async Task<JsonElement> CreateAsync(object payload)
    {
        var (status, body) = await PostAsync(Orders, payload);
        status.Should().Be(HttpStatusCode.Created, body);
        return Data(body);
    }

    private async Task<JsonElement> GetDataAsync(string url)
    {
        var (status, body) = await SendAsync(HttpMethod.Get, url, null);
        status.Should().Be(HttpStatusCode.OK, body);
        return Data(body);
    }

    private static JsonElement Data(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("data");

    private static string? Code(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString();

    /// <summary>Detalle del rechazo: viaja en <c>data.errors</c>, no en el mensaje de catálogo.</summary>
    private static string Message(string body)
    {
        var texts = new List<string>();
        Collect(JsonDocument.Parse(body).RootElement.GetProperty("data"), texts);
        texts.Should().NotBeEmpty(body);
        return string.Join("|", texts);

        static void Collect(JsonElement node, List<string> found)
        {
            if (node.ValueKind == JsonValueKind.String)
                found.Add(node.GetString()!);
            else if (node.ValueKind == JsonValueKind.Array)
                foreach (var child in node.EnumerateArray())
                    Collect(child, found);
            else if (node.ValueKind == JsonValueKind.Object)
                foreach (var property in node.EnumerateObject())
                    Collect(property.Value, found);
        }
    }

    /// <summary>Mismo valor, sin depender de la escala con que la base devuelve un número.</summary>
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

    private static int Number(JsonElement order) =>
        int.Parse(
            order.GetProperty("orderNumber").GetString()![4..],
            System.Globalization.CultureInfo.InvariantCulture
        );

    private static uint Version(JsonElement order) =>
        order.GetProperty("rowVersion").GetUInt32();

    private static Guid LineId(JsonElement order, int index) =>
        order.GetProperty("lines")[index].GetProperty("id").GetGuid();

    private ErpDbContext Db(out IServiceScope scope)
    {
        scope = _f.CreateDbScope();
        return scope.ServiceProvider.GetRequiredService<ErpDbContext>();
    }

    private async Task<int> OrderCountAsync()
    {
        await using var db = Db(out var scope);
        using (scope)
            return await db.SalesOrders.CountAsync();
    }

    /// <summary>Huella de todo lo que un pedido en borrador no debe tocar.</summary>
    private async Task<string> EffectsAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var stock = await db
            .CurrentStocks.Where(s => s.ProductId == _f.ItemId)
            .Select(s => $"{s.Quantity}/{s.ReservedQuantity}/{s.TotalStockValue}")
            .ToListAsync();
        var sequences = await db
            .DocumentSequences.IgnoreQueryFilters()
            .SumAsync(s => (long)s.CurrentSeq);
        return string.Join(
            "|",
            await db.StockMovements.CountAsync(),
            string.Join(",", stock),
            await db.SalesInvoices.CountAsync(),
            await db.SalesReceivables.CountAsync(),
            await db.CashMovements.CountAsync(),
            await db.JournalEntries.CountAsync(),
            await db.ElectronicDocuments.CountAsync(),
            sequences
        );
    }

    private async Task<Guid> CreateItemAsync(
        decimal basePrice,
        decimal? maxDiscount = null,
        bool service = false,
        Action<Item, Guid>? configure = null,
        string? vatCode = null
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
            $"PV-{Guid.NewGuid():N}"[..14],
            "Item pedido",
            "Item pedido",
            typeId,
            "UNIT",
            ItemTaxConfig.Create(saleVatCode: vatCode ?? _f.VatCode, purchaseVatCode: null),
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
        decimal maxDiscount
    )
    {
        var itemId = await CreateItemAsync(
            basePrice,
            maxDiscount,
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
        var item = await db.Items.Include(i => i.PackagingLevels).SingleAsync(i => i.Id == itemId);
        return (itemId, item.PackagingLevels.Single(p => p.Name == "CAJA X12").Id);
    }

    private async Task<Guid> CreateCustomerAsync(bool active)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var customer = BusinessPartner.Create(
            _f.TenantId,
            "06",
            $"P{Guid.NewGuid():N}"[..12],
            1,
            "Cliente Pedidos",
            by
        );
        db.BusinessPartners.Add(customer);
        await db.SaveChangesAsync();
        db.BusinessPartnerRoles.Add(
            BusinessPartnerRole.Create(
                _f.TenantId,
                customer.Id,
                ERP.Domain.MasterData.Enums.RoleType.Customer,
                by
            )
        );
        if (!active)
            customer.Deactivate(by);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    private async Task<Guid> CreateBranchForAsync(Guid userId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var branch = NewBranch(_f.TenantId, _f.CompanyId, by);
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        var membership = await db
            .CompanyUserMemberships.IgnoreQueryFilters()
            .SingleAsync(m => m.CompanyId == _f.CompanyId && m.IdentityUserId == userId);
        db.CompanyUserBranches.Add(
            CompanyUserBranch.Create(_f.TenantId, _f.CompanyId, membership.Id, branch.Id, by)
        );
        await db.SaveChangesAsync();
        return branch.Id;
    }

    private async Task<Guid> CreateWarehouseInOtherBranchAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        var by = Guid.NewGuid();
        var branch = NewBranch(_f.TenantId, _f.CompanyId, by);
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        var warehouse = Warehouse.Create(
            _f.TenantId,
            branch.Id,
            "Bodega ajena",
            $"BA-{Guid.NewGuid():N}"[..10],
            storageType: null,
            address: null,
            phone: null,
            email: null,
            manager: null,
            latitude: null,
            longitude: null,
            capacity: null,
            dailyDispatchGoal: null,
            createdBy: by,
            companyId: _f.CompanyId
        );
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();
        return warehouse.Id;
    }

    private static Branch NewBranch(Guid tenantId, Guid companyId, Guid by)
    {
        var code = $"S{Guid.NewGuid():N}"[..8];
        return Branch.Create(
            tenantId,
            code,
            "Av. 2",
            code,
            description: null,
            reference: null,
            postalCode: null,
            phone: null,
            secondaryPhone: null,
            email: null,
            website: null,
            managerName: null,
            managerPosition: null,
            managerEmail: null,
            managerPhone: null,
            countryId: null,
            provinceId: null,
            cantonId: null,
            parishId: null,
            latitude: null,
            longitude: null,
            openingDate: null,
            internalNotes: null,
            isMainBranch: false,
            createdBy: by,
            companyId: companyId
        );
    }

    private async Task SetSettingsAsync(
        params (string Key, string Value, SettingDataType Type)[] settings
    )
    {
        await ClearDiscountSettingsAsync();
        await using var db = Db(out var scope);
        using var _ = scope;
        foreach (var (key, value, type) in settings)
            db.OrgSettings.Add(
                OrgSetting.Create(
                    _f.TenantId,
                    _f.CompanyId,
                    OrgScope.Company,
                    _f.CompanyId,
                    key,
                    value,
                    type,
                    Guid.NewGuid()
                )
            );
        await db.SaveChangesAsync();
    }

    private async Task ClearDiscountSettingsAsync()
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        await db
            .OrgSettings.IgnoreQueryFilters()
            .Where(s =>
                s.CompanyId == _f.CompanyId
                && (
                    s.Key == OrgSettingKeys.SalesPos.AllowManualDiscount
                    || s.Key == OrgSettingKeys.SalesPos.MaxDiscountPercent
                )
            )
            .ExecuteDeleteAsync();
    }
}

/// <summary>
/// PEDIDOS-VENTA-V1 F1 — los permisos de pedidos se asignan por la administración oficial de
/// perfiles (catálogo, perfil, permisos y membresía por HTTP) y gobiernan permisos efectivos, menú
/// y API de un usuario no administrador, sin conceder acceso a Facturación ni recibirlo de ella.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesOrderAccessHttpTests : IAsyncLifetime
{
    private const string Orders = "/api/v1/sales/orders";
    private const string Invoices = "/api/v1/sales";
    private const string Profiles = "/api/v1/admin/iam/profiles";
    private const string Route = "/sales/orders";

    private static readonly string[] OrderPermissions =
    [
        SalesOrderPermissions.View,
        SalesOrderPermissions.Create,
        SalesOrderPermissions.Update,
        SalesOrderPermissions.Invoice,
        SalesOrderPermissions.ReleaseSelection,
    ];

    private readonly PostgreSqlTestWebAppFactory _factory = new(useHttpCompanyContext: true);
    private HttpClient _client = null!;
    private Guid _tenantId;
    private Guid _companyId;
    private Guid _branchId;
    private Guid _adminId;
    private Guid _userId;
    private string _username = null!;
    private Guid _existingProfileId;

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
        Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
        Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");
        await _factory.InitializeAsync();
        await _factory.MigrateAsync();
        await SeedAsync();
        _client = _factory.CreateClient();
        _factory.MutableTenant.TenantId = _tenantId;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task El_catalogo_oficial_expone_Gestion_de_Ventas_solo_con_los_permisos_de_F1()
    {
        var catalog = await AdminAsync(HttpMethod.Get, "/api/v1/admin/permissions/catalog");

        var item = catalog
            .GetProperty("groups")
            .EnumerateArray()
            .SelectMany(g => g.GetProperty("categories").EnumerateArray())
            .SelectMany(c => c.GetProperty("items").EnumerateArray())
            .Single(i => i.GetProperty("route").GetString() == Route);
        item.GetProperty("permission").GetString().Should().Be(SalesOrderPermissions.View);
        var actions = item.GetProperty("actions").EnumerateArray().ToList();
        actions
            .Select(a => a.GetProperty("code").GetString())
            .Should()
            .BeEquivalentTo(OrderPermissions);
        actions
            .Select(a => a.GetProperty("label").GetString())
            .Should()
            .Equal(
                "Ver / Acceder",
                "Crear",
                "Actualizar",
                "Facturar pedidos",
                "Liberar factura de pedido"
            );
    }

    [Theory]
    [InlineData(SalesOrderPermissions.View)]
    [InlineData(SalesOrderPermissions.Create)]
    [InlineData(SalesOrderPermissions.Update)]
    [InlineData(SalesOrderPermissions.Invoice)]
    [InlineData(SalesOrderPermissions.ReleaseSelection)]
    public async Task Cada_permiso_habilita_solo_sus_operaciones(string granted)
    {
        var profile = await CreateProfileAsync([granted]);
        var stored = await AdminAsync(HttpMethod.Get, $"{Profiles}/{profile}/permissions");
        stored.GetRawText().Should().Contain(granted);
        await AssignProfileAsync(profile);

        var effective = await UserDataAsync("/api/v1/admin/iam/me/permissions");
        effective
            .GetProperty("permissions")
            .EnumerateArray()
            .Select(p => p.GetString())
            .Should()
            .Equal(granted);

        // Las consultas auxiliares sirven al alta y a la edición.
        var id = Guid.NewGuid();
        var view = granted == SalesOrderPermissions.View;
        var create = granted == SalesOrderPermissions.Create;
        var update = granted == SalesOrderPermissions.Update;
        var release = granted == SalesOrderPermissions.ReleaseSelection;
        (HttpMethod Method, string Url, bool Allowed)[] operations =
        [
            (HttpMethod.Get, Orders, view),
            (HttpMethod.Get, $"{Orders}/{id}", view),
            (HttpMethod.Get, $"{Orders}/{id}/history", view),
            (HttpMethod.Post, Orders, create),
            (HttpMethod.Get, $"{Orders}/item-search?q=a", create || update),
            (HttpMethod.Get, $"{Orders}/items/{id}/pricing", create || update),
            (HttpMethod.Post, $"{Orders}/calculate", create || update),
            (HttpMethod.Put, $"{Orders}/{id}", update),
            (HttpMethod.Post, $"{Orders}/{id}/cancel", update),
            (HttpMethod.Post, $"{Orders}/stock", view || create || update),
            (HttpMethod.Get, $"{Orders}/{id}/invoices", view),
            (HttpMethod.Post, $"{Orders}/{id}/invoices/{id}/release", release),
            // Facturar exige además crear en Facturación; ningún permiso de pedidos lo concede.
            (HttpMethod.Post, $"{Orders}/{id}/invoice-preview", false),
            (HttpMethod.Post, $"{Orders}/{id}/invoice", false),
            (HttpMethod.Get, $"{Orders}/by-invoice/{id}", false),
            (HttpMethod.Post, $"{Invoices}", false),
            (HttpMethod.Post, $"{Invoices}/{id}/authorize", false),
        ];
        foreach (var (method, url, allowed) in operations)
        {
            object? body = method == HttpMethod.Get ? null : new { };
            var status = await UserAsync(method, url, body);
            (status != HttpStatusCode.Forbidden).Should().Be(allowed, $"{method} {url}");
        }
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public async Task Facturar_un_pedido_exige_permiso_de_pedidos_y_de_Facturacion(
        bool orderPermission,
        bool billingPermission,
        bool allowed
    )
    {
        string[] granted =
        [
            .. orderPermission ? [SalesOrderPermissions.Invoice] : Array.Empty<string>(),
            .. billingPermission ? [SalesPermissions.Create] : Array.Empty<string>(),
        ];
        await AssignProfileAsync(await CreateProfileAsync(granted));
        var id = Guid.NewGuid();

        foreach (var url in new[] { $"{Orders}/{id}/invoice-preview", $"{Orders}/{id}/invoice" })
            (await UserAsync(HttpMethod.Post, url, new { }) != HttpStatusCode.Forbidden)
                .Should()
                .Be(allowed, url);
    }

    [Fact]
    public async Task Un_operador_de_pedidos_ve_su_menu_y_no_accede_a_Facturacion()
    {
        await AssignProfileAsync(await CreateProfileAsync(OrderPermissions));

        var menu = await MenuRoutesAsync();

        menu.Should()
            .Contain(Route)
            .And.NotContain(["/sales", "/sales/invoices", "/sales/returns", "/reportes/ventas"]);
        (await UserAsync(HttpMethod.Get, Orders)).Should().Be(HttpStatusCode.OK);
        (await UserAsync(HttpMethod.Get, $"{Orders}/item-search?q=a"))
            .Should()
            .Be(HttpStatusCode.OK);
        string[] forbidden =
        [
            Invoices,
            $"{Invoices}/{Guid.NewGuid()}",
            $"{Invoices}/report",
            $"{Invoices}/item-search?q=a",
            $"{Invoices}/items/{Guid.NewGuid()}/pricing",
            "/api/v1/sales/returns",
            "/api/v1/sales-receivables",
            // Los selectores con permiso propio lo siguen exigiendo.
            "/api/v1/master/business-partners",
            "/api/v1/master/payment-terms",
            "/api/v1/inventory/warehouses",
        ];
        foreach (var url in forbidden)
            (await UserAsync(HttpMethod.Get, url)).Should().Be(HttpStatusCode.Forbidden, url);
        (await UserAsync(HttpMethod.Post, Invoices, new { }))
            .Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_perfil_de_Facturacion_no_obtiene_acceso_a_pedidos()
    {
        await AssignProfileAsync(
            await CreateProfileAsync(
                [SalesPermissions.View, SalesPermissions.Create, SalesPermissions.Update]
            )
        );

        var menu = await MenuRoutesAsync();

        menu.Should().Contain("/sales").And.NotContain(Route);
        (await UserAsync(HttpMethod.Get, Orders)).Should().Be(HttpStatusCode.Forbidden);
        (await UserAsync(HttpMethod.Post, Orders, new { })).Should().Be(HttpStatusCode.Forbidden);
        (await UserAsync(HttpMethod.Get, $"{Orders}/item-search?q=a"))
            .Should()
            .Be(HttpStatusCode.Forbidden);
        (await UserAsync(HttpMethod.Post, $"{Orders}/calculate", new { }))
            .Should()
            .Be(HttpStatusCode.Forbidden);
        (await UserAsync(HttpMethod.Put, $"{Orders}/{Guid.NewGuid()}", new { }))
            .Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_perfil_existente_no_recibe_permisos_de_pedidos()
    {
        await AssignProfileAsync(_existingProfileId);

        (await MenuRoutesAsync()).Should().NotContain(Route);
        (await UserAsync(HttpMethod.Get, Orders)).Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Administración oficial ───────────────────────────────────────────

    private async Task<Guid> CreateProfileAsync(string[] permissions)
    {
        var created = await AdminAsync(
            HttpMethod.Post,
            Profiles,
            new { name = $"PV {Guid.NewGuid():N}"[..20], description = (string?)null },
            HttpStatusCode.Created
        );
        var id = created.GetProperty("id").GetGuid();
        var saved = await AdminAsync(
            HttpMethod.Put,
            $"{Profiles}/{id}/permissions",
            new
            {
                profileId = id,
                items = permissions.Select(p => new { permissionKey = p, isAllowed = true }),
            }
        );
        saved.GetProperty("rejected").GetArrayLength().Should().Be(0, saved.GetRawText());
        return id;
    }

    private Task AssignProfileAsync(Guid profileId) =>
        AdminAsync(
            HttpMethod.Post,
            "/api/v1/admin/iam/memberships",
            new
            {
                username = _username,
                role = "User",
                profileId,
                authorizedBranchIds = new[] { _branchId },
                defaultBranchId = _branchId,
            }
        );

    private async Task<List<string>> MenuRoutesAsync()
    {
        var menu = await UserDataAsync("/api/v1/me/menu");
        var routes = new List<string>();
        Collect(menu, routes);
        return routes;

        static void Collect(JsonElement node, List<string> found)
        {
            if (node.ValueKind == JsonValueKind.Array)
                foreach (var child in node.EnumerateArray())
                    Collect(child, found);
            else if (node.ValueKind == JsonValueKind.Object)
                foreach (var property in node.EnumerateObject())
                    if (property.Value.ValueKind == JsonValueKind.String)
                        found.Add(property.Value.GetString()!);
                    else
                        Collect(property.Value, found);
        }
    }

    // ── HTTP ─────────────────────────────────────────────────────────────

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        Guid userId,
        string role,
        HttpMethod method,
        string url,
        object? body
    )
    {
        _factory.MutableUser.UserId = userId;
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtFactory.CreateSessionJwt(_tenantId, userId, role: role)
        );
        request.Headers.Add("X-Company-Id", _companyId.ToString());
        request.Headers.Add("X-Branch-Id", _branchId.ToString());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await _client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<JsonElement> AdminAsync(
        HttpMethod method,
        string url,
        object? body = null,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        var (status, text) = await SendAsync(_adminId, "Admin", method, url, body);
        status.Should().Be(expected, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("data");
    }

    private async Task<HttpStatusCode> UserAsync(
        HttpMethod method,
        string url,
        object? body = null
    ) => (await SendAsync(_userId, "User", method, url, body)).Status;

    private async Task<JsonElement> UserDataAsync(string url)
    {
        var (status, text) = await SendAsync(_userId, "User", HttpMethod.Get, url, null);
        status.Should().Be(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("data");
    }

    private async Task SeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var seedBy = Guid.NewGuid();
        var tenant = Tenant.Create("PV-PERFILES", $"pv-p-{Guid.NewGuid():N}", seedBy);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        _tenantId = tenant.Id;
        _factory.MutableTenant.TenantId = _tenantId;
        var company = Company.CreateManaged(
            _tenantId,
            CompanyIdentityUpdateFixture.ValidRuc(),
            "Empresa Pedidos S.A.",
            createdBy: seedBy
        );
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        _companyId = company.Id;
        var branch = Branch.Create(
            _tenantId,
            "Matriz",
            "Av. 1",
            "B01",
            description: null,
            reference: null,
            postalCode: null,
            phone: null,
            secondaryPhone: null,
            email: null,
            website: null,
            managerName: null,
            managerPosition: null,
            managerEmail: null,
            managerPhone: null,
            countryId: null,
            provinceId: null,
            cantonId: null,
            parishId: null,
            latitude: null,
            longitude: null,
            openingDate: null,
            internalNotes: null,
            isMainBranch: true,
            createdBy: seedBy,
            companyId: _companyId
        );
        IdentityUser NewUser(string prefix) =>
            IdentityUser.Create(
                $"{prefix}-{Guid.NewGuid():N}"[..30],
                "Usuario",
                "Prueba",
                $"{prefix}-{Guid.NewGuid():N}@example.com",
                "hash",
                seedBy
            );
        var admin = NewUser("pv-admin");
        var user = NewUser("pv-user");
        var existing = AccessProfile.Create(_tenantId, _companyId, "Existente", null, seedBy);
        db.Branches.Add(branch);
        db.IdentityUsers.AddRange(admin, user);
        db.AccessProfiles.Add(existing);
        await db.SaveChangesAsync();
        db.AccessProfilePermissions.Add(
            AccessProfilePermission.Create(
                _tenantId,
                existing.Id,
                SalesPermissions.View,
                true,
                seedBy
            )
        );
        db.CompanyUserMemberships.AddRange(
            CompanyUserMembership.Create(_companyId, admin.Id, "Admin", null, seedBy),
            CompanyUserMembership.Create(_companyId, user.Id, "User", null, seedBy)
        );
        await db.SaveChangesAsync();
        (_branchId, _adminId, _userId, _username, _existingProfileId) = (
            branch.Id,
            admin.Id,
            user.Id,
            user.Username,
            existing.Id
        );
    }
}
