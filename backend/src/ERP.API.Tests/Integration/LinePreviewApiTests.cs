using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ADR-053 §21 — vistas previas de líneas de Ajustes y Compras por HTTP: el servidor convierte con la
/// autoridad única y transporta la cantidad base como texto decimal exacto (ExactDecimal).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class LinePreviewApiTests(InventoryAdjustmentsFlowFixture f)
    : IClassFixture<InventoryAdjustmentsFlowFixture>
{
    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("data");
    }

    [Fact]
    public async Task Ajustes_devuelve_la_cantidad_base_exacta_como_texto()
    {
        var data = await DataAsync(
            await f.Client.PostAsJsonAsync(
                "/api/v1/inventory/stock/adjustments/lines/preview",
                new
                {
                    lines = new[]
                    {
                        new
                        {
                            itemId = f.ItemId,
                            itemName = "Producto Ajustes E2E",
                            packagingLevelId = (Guid?)f.BoxPackagingLevelId,
                            quantity = 1.5m,
                            unitCostBase = (decimal?)2m,
                            lineNotes = (string?)null,
                        },
                    },
                }
            )
        );

        var line = data.EnumerateArray().Single();
        line.GetProperty("quantityInBaseUom").GetString().Should().Be("18");
        line.GetProperty("totalCost").GetDecimal().Should().Be(36m);
    }

    [Fact]
    public async Task Compras_aplica_la_accion_y_devuelve_lo_que_se_registrara()
    {
        var data = await DataAsync(
            await f.Client.PostAsJsonAsync(
                "/api/v1/purchases/lines/preview",
                new
                {
                    lines = new[]
                    {
                        new
                        {
                            key = "7",
                            itemId = f.ItemId,
                            packagingLevelId = (Guid?)null,
                            quantity = 25m,
                            unitPrice = 2m,
                            discountPct = 0m,
                            freightAllocated = 0m,
                            otherCostsAllocated = 0m,
                            hasSupplierOrigin = false,
                            operation = new { kind = "ChangePackaging", packagingLevelId = f.BoxPackagingLevelId },
                        },
                    },
                }
            )
        );

        var result = data.EnumerateArray().Single();
        result.GetProperty("key").GetString().Should().Be("7");
        var line = result.GetProperty("line");
        line.GetProperty("quantityInBaseUom").GetString().Should().Be("25");
        line.GetProperty("packagingLevelId").GetGuid().Should().Be(f.BoxPackagingLevelId);
        line.GetProperty("presentationQuantityIsExact").GetBoolean().Should().BeFalse();
        var persistence = line.GetProperty("persistence");
        persistence.GetProperty("mode").GetString().Should().Be("base");
        persistence.GetProperty("quantity").GetString().Should().Be("25");
    }

    [Fact]
    public async Task Compras_informa_por_linea_una_presentacion_ajena_al_item()
    {
        var data = await DataAsync(
            await f.Client.PostAsJsonAsync(
                "/api/v1/purchases/lines/preview",
                new
                {
                    lines = new[]
                    {
                        new
                        {
                            key = "1",
                            itemId = f.ItemId,
                            packagingLevelId = (Guid?)Guid.NewGuid(),
                            quantity = 1m,
                            unitPrice = 1m,
                            discountPct = 0m,
                            freightAllocated = 0m,
                            otherCostsAllocated = 0m,
                            hasSupplierOrigin = false,
                        },
                    },
                }
            )
        );

        var result = data.EnumerateArray().Single();
        result.GetProperty("line").ValueKind.Should().Be(JsonValueKind.Null);
        result.GetProperty("error").GetString().Should().Contain("no pertenece al ítem");
    }
}
