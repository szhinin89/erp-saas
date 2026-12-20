using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Kernel.Permissions;
namespace ERP.API.Tests.Labels;

/// <summary>Predeterminado opcional por contexto: quitarlo es una baja lógica con permisos, concurrencia y aislamiento por empresa.</summary>
public sealed partial class LabelsHttpTests
{
    private const string ItemsDefault = "/api/v1/labels/defaults/Items";

    [Fact]
    public async Task Clearing_a_default_leaves_the_context_without_preference_and_explicit_printing_still_works()
    {
        var configured = await Configure("Opcional", PrintDefinition(price: false));
        var item = await Product(company, "OPT-1");
        // Client(...) fija el usuario actual de la factoría: cada cliente se crea justo antes de usarse.
        using var first = Client(manager);
        var row = (await Data(await Ok(await first.GetAsync(ItemsDefault)))).GetProperty("rowVersion").GetUInt32();

        // Permisos: labels.generate no administra; otra empresa no ve el default; el token obsoleto se rechaza.
        using var operatorClient = Client(generator);
        Assert.Equal(HttpStatusCode.Forbidden, (await operatorClient.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = row })).StatusCode);
        using var other = Client(outsider, true);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = row })).StatusCode);
        using var admin = Client(manager);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = row + 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = 0 })).StatusCode);

        Assert.True((await Data(await Ok(await admin.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = row })))).GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(ItemsDefault)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(ItemsDefault + "/clear", new { rowVersion = row })).StatusCode);
        // Plantilla y formato no se tocan: siguen disponibles para una selección explícita.
        var seller = await GeneratorIn(company, branch, InventoryPermissions.ItemsView);
        using var client = Client(seller);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Printing + "defaults/Items")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id))).StatusCode);
        await Ok(await client.PostAsJsonAsync(Printing + "prepare", Request(item.Id, template: configured.Template, paper: configured.Paper)));

        // Volver a asignarlo es un alta (rowVersion null); un token del default retirado se rechaza.
        using var manage = Client(manager);
        var assignment = new { templateId = configured.Template, paperFormatId = configured.Paper, profileName = "Térmica", dpi = 203 };
        Assert.Equal(HttpStatusCode.Conflict, (await manage.PutAsJsonAsync(ItemsDefault,
            new { assignment.templateId, assignment.paperFormatId, assignment.profileName, assignment.dpi, rowVersion = (uint?)row })).StatusCode);
        var restored = await Data(await Ok(await manage.PutAsJsonAsync(ItemsDefault,
            new { assignment.templateId, assignment.paperFormatId, assignment.profileName, assignment.dpi, rowVersion = (uint?)null })));
        Assert.True(restored.GetProperty("isValid").GetBoolean());
        using var reader = Client(seller);
        Assert.True((await Data(await Ok(await reader.GetAsync(Printing + "defaults/Items")))).GetProperty("isValid").GetBoolean());
    }
}
