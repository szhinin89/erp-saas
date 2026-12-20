using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// SALES-OPERATIONAL-PRECISION-01 — una solicitud directa a la API de Facturación con cantidad o
/// porcentaje de descuento fuera de la escala de CompanyPrecisionPolicy se rechaza con 422 y no
/// deja ningún cambio, sobre PostgreSQL real y el pipeline HTTP completo. La empresa de la fixture
/// usa el perfil Estándar comercial; los perfiles Alta precisión y Personalizado se cubren en
/// Application (CreateSalesDraftHandlerTests / SalesDiscountAndDraftBranchScopeTests).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesOperationalPrecisionHttpTests : IClassFixture<SalesReturnFlowFixture>
{
    private const string Invoices = "/api/v1/sales";
    private readonly SalesReturnFlowFixture _f;

    public SalesOperationalPrecisionHttpTests(SalesReturnFlowFixture fixture) => _f = fixture;

    [Fact]
    public async Task Crear_borrador_fuera_de_escala_responde_422_sin_crear_factura()
    {
        await SignInAndOpenCashAsync();
        var (quantityDecimals, percentageDecimals) = await PolicyAsync();
        var before = await InvoiceCountAsync();

        var quantity = await PostAsync(Invoices, Draft(Beyond(quantityDecimals), 0m));
        var discount = await PostAsync(Invoices, Draft(1m, Beyond(percentageDecimals)));

        quantity.Status.Should().Be(HttpStatusCode.UnprocessableEntity, quantity.Body);
        Message(quantity.Body).Should().Contain($"la cantidad admite hasta {quantityDecimals} decimales");
        discount.Status.Should().Be(HttpStatusCode.UnprocessableEntity, discount.Body);
        Message(discount.Body).Should().Contain($"el descuento admite hasta {percentageDecimals} decimales");
        (await InvoiceCountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Crear_borrador_en_el_limite_de_la_escala_conserva_los_valores()
    {
        await SignInAndOpenCashAsync();
        var (quantityDecimals, percentageDecimals) = await PolicyAsync();
        var quantity = AtScale(quantityDecimals);
        var pct = AtScale(percentageDecimals);

        var created = await PostAsync(Invoices, Draft(quantity, pct));

        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var line = Data(created.Body).GetProperty("lines")[0];
        line.GetProperty("quantity").GetDecimal().Should().Be(quantity);
        line.GetProperty("discountPct").GetDecimal().Should().Be(pct);
    }

    [Fact]
    public async Task Editar_borrador_y_descuento_global_fuera_de_escala_responden_422_sin_cambios()
    {
        await SignInAndOpenCashAsync();
        var (quantityDecimals, percentageDecimals) = await PolicyAsync();
        var created = await PostAsync(Invoices, Draft(1m, 0m));
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var invoiceId = Data(created.Body).GetProperty("id").GetGuid();

        var update = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Draft(Beyond(quantityDecimals), 0m, invoiceId)
        );
        var updateDiscount = await PutAsync(
            $"{Invoices}/{invoiceId}",
            Draft(1m, Beyond(percentageDecimals), invoiceId)
        );
        var global = await PostAsync(
            $"{Invoices}/{invoiceId}/apply-discount",
            new { discountPct = Beyond(percentageDecimals) }
        );

        update.Status.Should().Be(HttpStatusCode.UnprocessableEntity, update.Body);
        updateDiscount.Status.Should().Be(HttpStatusCode.UnprocessableEntity, updateDiscount.Body);
        global.Status.Should().Be(HttpStatusCode.UnprocessableEntity, global.Body);
        Message(global.Body).Should().Contain($"El descuento admite hasta {percentageDecimals} decimales");

        var current = await GetAsync($"{Invoices}/{invoiceId}");
        current.Status.Should().Be(HttpStatusCode.OK, current.Body);
        var line = Data(current.Body).GetProperty("lines")[0];
        line.GetProperty("quantity").GetDecimal().Should().Be(1m);
        line.GetProperty("discountPct").GetDecimal().Should().Be(0m);

        var accepted = await PostAsync(
            $"{Invoices}/{invoiceId}/apply-discount",
            new { discountPct = AtScale(percentageDecimals) }
        );
        accepted.Status.Should().Be(HttpStatusCode.OK, accepted.Body);
        Data(accepted.Body)
            .GetProperty("lines")[0]
            .GetProperty("discountPct")
            .GetDecimal()
            .Should()
            .Be(AtScale(percentageDecimals));
    }

    // ── Utilidades ───────────────────────────────────────────────────────

    private sealed record Reply(HttpStatusCode Status, string Body);

    private Dictionary<string, object?> Draft(decimal quantity, decimal discountPct, Guid? id = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["customerId"] = _f.CustomerId,
            ["issueDate"] = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)).ToString("yyyy-MM-dd"),
            ["paymentTermId"] = _f.CashPaymentTermId,
            ["lines"] = Lines(quantity, discountPct),
        };
        if (id is { } invoiceId)
            body["id"] = invoiceId;
        return body;
    }

    private object[] Lines(decimal quantity, decimal discountPct) =>
        [
            new
            {
                itemId = _f.ItemId,
                description = "Precision operativa",
                quantity,
                unitPrice = 20m,
                vatCode = _f.VatCode,
                discountPct,
                warehouseId = _f.WarehouseId,
            },
        ];

    private static decimal Pow10(int exponent)
    {
        var value = 1m;
        for (var i = 0; i < exponent; i++)
            value *= 10m;
        return value;
    }

    private static decimal AtScale(int decimals) => 1m + 1m / Pow10(decimals);

    private static decimal Beyond(int decimals) => 1m + 1m / Pow10(decimals + 1);

    private async Task SignInAndOpenCashAsync()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        var cashRegisterId = await _f.CreateCashRegisterAsync();
        var response = await PostAsync(
            "/api/v1/cash-sessions/open",
            new { cashRegisterId, openingAmount = 10m }
        );
        response.Status.Should().Be(HttpStatusCode.Created, response.Body);
    }

    private async Task<(int Quantity, int Percentage)> PolicyAsync()
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var policy = await db.CompanyPrecisionPolicies.AsNoTracking()
            .SingleAsync(p => p.CompanyId == _f.CompanyId);
        return (policy.QuantityDecimals, policy.PercentageDecimals);
    }

    private async Task<int> InvoiceCountAsync()
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        return await db.Set<SalesInvoice>().IgnoreQueryFilters()
            .CountAsync(i => i.TenantId == _f.TenantId);
    }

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

    private static JsonElement Data(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("data");

    private static string Message(string body) =>
        JsonDocument.Parse(body).RootElement.GetRawText();
}
