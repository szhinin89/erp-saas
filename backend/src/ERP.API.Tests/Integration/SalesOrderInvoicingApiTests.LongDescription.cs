using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.API.Tests.Integration;

/// <summary>Límite de 300 caracteres de la descripción al facturar un pedido (`descripcion` del SRI).</summary>
public sealed partial class SalesOrderInvoicingApiTests
{
    [Theory]
    [InlineData(299, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    [InlineData(317, false)]
    public async Task El_pedido_con_nombre_extenso_se_factura_sin_truncar_y_conserva_el_SKU(int composedLength, bool keepsSku)
    {
        await SignInAndOpenCashAsync();
        const int prefixLength = 14 + 3; // SKU de la prueba y « — »
        var name = new string('Ñ', composedLength - prefixLength - 1) + "Z";
        var itemId = await CreateItemAsync(basePrice: 15m, service: true, name: name);
        var sku = await SkuAsync(itemId);
        var composed = $"{sku} — {name}";
        composed.Should().HaveLength(composedLength);
        var orderId = Id(await CreateOrderAsync(new { itemId, quantity = 1m, unitPrice = 15m, discountPct = 0m, description = composed }));

        var created = await DataAsync(PostAsync($"{Orders}/{orderId}/invoice", new { }));

        var invoice = await DataAsync(GetAsync($"{Invoices}/{created.GetProperty("invoiceId").GetGuid()}"));
        var line = invoice.GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("description").GetString().Should().Be(keepsSku ? composed : name);
        line.GetProperty("snapshotSku").GetString().Should().Be(sku);
        line.GetProperty("snapshotItemName").GetString().Should().Be(name);
        var order = await DataAsync(GetAsync($"{Orders}/{orderId}"));
        order.GetProperty("lines")[0].GetProperty("description").GetString().Should().Be(composed, "el pedido no se reescribe");
    }

    [Fact]
    public async Task Una_descripcion_propia_que_excede_el_limite_se_rechaza_sin_truncar()
    {
        await SignInAndOpenCashAsync();
        var itemId = await CreateItemAsync(basePrice: 15m, service: true);
        var orderId = Id(await CreateOrderAsync(
            new { itemId, quantity = 1m, unitPrice = 15m, discountPct = 0m, description = new string('D', 301) }));

        (await PostAsync($"{Orders}/{orderId}/invoice", new { })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        await NoLinksAsync(orderId);
    }

    private async Task<string> SkuAsync(Guid itemId)
    {
        await using var db = Db(out var scope);
        using var _ = scope;
        return await db.Items.Where(i => i.Id == itemId).Select(i => i.Code.SKU).SingleAsync();
    }
}
