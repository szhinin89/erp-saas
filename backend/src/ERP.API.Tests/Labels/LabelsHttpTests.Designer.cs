using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ERP.Application.Modules.Labels;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Labels;

public sealed partial class LabelsHttpTests
{
    [Fact]
    public async Task Designer_fonts_preview_binary_notices_and_no_writes()
    {
        using var client = Client(manager);
        var fonts = await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/fonts");
        var actual = fonts.GetProperty("data").EnumerateArray().Select(v => v.GetString()!).ToArray();
        using var scope = factory.Services.CreateScope();
        Assert.Equal(scope.ServiceProvider.GetRequiredService<ILabelFontCatalog>().Families.Order(StringComparer.Ordinal), actual);
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var before = await db.Set<ERP.Domain.Modules.Labels.Entities.LabelTemplate>().IgnoreQueryFilters().CountAsync();
        var audits = await db.Set<ERP.Domain.Modules.Labels.Entities.LabelConfigurationAudit>().IgnoreQueryFilters().CountAsync();
        var json = Definition.Replace("Rectangle", "Logo").Replace(",\"strokeMm\":0.2", "");
        using var response = await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson = json, dpi = 203 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes));
        var box = System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(bytes), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
        Assert.True(box.Success);
        // Misma tolerancia física de L2-B para MediaBox (un cuarto de punto por eje).
        Assert.InRange(double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 50 * 72 / 25.4 - 0.251, 50 * 72 / 25.4 + 0.251);
        Assert.InRange(double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 30 * 72 / 25.4 - 0.251, 30 * 72 / 25.4 + 0.251);
        var notices = JsonDocument.Parse(response.Headers.GetValues("X-Label-Notices").Single());
        Assert.Equal("MissingLogo", notices.RootElement[0].GetProperty("code").GetString());
        Assert.Equal(before, await db.Set<ERP.Domain.Modules.Labels.Entities.LabelTemplate>().IgnoreQueryFilters().CountAsync());
        Assert.Equal(audits, await db.Set<ERP.Domain.Modules.Labels.Entities.LabelConfigurationAudit>().IgnoreQueryFilters().CountAsync());
    }

    [Theory]
    [InlineData("{}", 203)]
    [InlineData(Definition, 204)]
    [InlineData("{\"schemaVersion\":1,\"widthMm\":0,\"heightMm\":30,\"elements\":[]}", 203)]
    public async Task Designer_rejects_invalid_schema_geometry_or_dpi(string definitionJson, int dpi)
    {
        using var client = Client(manager);
        using var response = await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson, dpi });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Designer_requires_manage_permission()
    {
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/labels/fonts")).StatusCode);
        using var client = Client(generator);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/labels/fonts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson = Definition, dpi = 203 })).StatusCode);
    }

    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    public async Task Designer_composes_server_sample_text_and_valid_barcode(int dpi)
    {
        using var client = Client(manager);
        using var scope = factory.Services.CreateScope();
        var font = scope.ServiceProvider.GetRequiredService<ILabelFontCatalog>().Families.First();
        var json = JsonSerializer.Serialize(new { schemaVersion = 1, widthMm = 100, heightMm = 60, elements = new object[] {
            new { id = Guid.NewGuid(), type = "Text", xMm = 0, yMm = 0, widthMm = 100, heightMm = 10, field = "product.name", fontFamily = font, fontSizePt = 8, alignment = "Left", bold = false, overflow = "Reject" },
            new { id = Guid.NewGuid(), type = "Barcode", xMm = 0, yMm = 15, widthMm = 60, heightMm = 40, field = "barcode.value", showText = false }
        } });
        using var response = await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson = json, dpi });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadAsByteArrayAsync()).Length > 0);
    }

    [Fact]
    public async Task Designer_rejects_unknown_fonts_and_missing_operating_company()
    {
        using var client = Client(manager);
        var definition = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Text","xMm":0,"yMm":0,"widthMm":20,"heightMm":10,"text":"Texto","fontFamily":"No-Such-Label-Font","fontSizePt":8,"alignment":"Left","bold":false,"overflow":"Reject"}]}""";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson = definition, dpi = 203 })).StatusCode);
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        Assert.False((await client.PostAsJsonAsync("/api/v1/labels/designer/preview", new { definitionJson = Definition, dpi = 203 })).IsSuccessStatusCode);
    }
}
