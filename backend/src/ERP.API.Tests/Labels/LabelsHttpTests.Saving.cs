using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
namespace ERP.API.Tests.Labels;

/// <summary>Guardar del diseñador único: publicación atómica, consulta sin escrituras, concurrencia y borradores previos.</summary>
public sealed partial class LabelsHttpTests
{
    private static string Rect(decimal width) => Definition.Replace("\"widthMm\":10,\"heightMm\":10", $"\"widthMm\":{width},\"heightMm\":10");

    private async Task<int> Audits(Guid id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Set<LabelConfigurationAudit>().IgnoreQueryFilters().CountAsync(x => x.EntityId == id);
    }
    private static async Task<JsonElement> Data(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    private static async Task<JsonElement> Template(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/templates?skip=0&take=200")).GetProperty("data").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
    private static async Task<JsonElement[]> History(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/labels/templates/{id}/versions")).GetProperty("data").EnumerateArray().ToArray();
    private static Task<HttpResponseMessage> Save(HttpClient client, Guid id, uint row, string name, string definition, Guid? draftId = null, uint? draftRow = null) =>
        client.PutAsJsonAsync($"/api/v1/labels/templates/{id}", new { rowVersion = row, name, definitionJson = definition, draftId, draftRowVersion = draftRow });

    [Fact]
    public async Task Save_publishes_atomically_preserves_history_and_never_writes_on_consultation()
    {
        using var client = Client(manager);
        var created = await Data(await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Precios", definitionJson = Definition }));
        var id = created.GetProperty("id").GetGuid(); var row = created.GetProperty("rowVersion").GetUInt32();
        Assert.Equal(1, await Audits(id));

        // Consultar (listado e historial) y guardar sin cambios no escriben.
        await History(client, id);
        Assert.Equal(row, (await Template(client, id)).GetProperty("rowVersion").GetUInt32());
        var unchanged = await Save(client, id, row, " Precios ", Definition);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(row, (await Data(unchanged)).GetProperty("rowVersion").GetUInt32());
        Assert.Single(await History(client, id)); Assert.Equal(1, await Audits(id));

        // El nombre se modifica en el diseñador sin crear versión.
        var renamed = await Data(await Save(client, id, row, "Precios A", Definition));
        Assert.Equal("Precios A", renamed.GetProperty("name").GetString()); Assert.Single(await History(client, id));

        // Modificar la definición publica una versión nueva; la anterior se conserva publicada e intacta.
        var v1 = (await History(client, id))[0];
        var saved = await Save(client, id, renamed.GetProperty("rowVersion").GetUInt32(), "Precios A", Rect(12));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var current = await Data(saved);
        var history = await History(client, id);
        Assert.Equal([(2, true), (1, true)], history.Select(x => (x.GetProperty("versionNumber").GetInt32(), x.GetProperty("isPublished").GetBoolean())).ToArray());
        Assert.Equal(history[0].GetProperty("id").GetGuid(), current.GetProperty("currentPublishedVersionId").GetGuid());
        Assert.Equal(v1.GetProperty("definitionJson").GetString(), history[1].GetProperty("definitionJson").GetString());
        Assert.True(current.GetProperty("isActive").GetBoolean());

        // Token obsoleto, definición sin elementos o nombre duplicado: nada se aplica, ni el nombre ni una publicación parcial.
        Assert.Equal(HttpStatusCode.Conflict, (await Save(client, id, row, "Precios A", Rect(14))).StatusCode);
        var currentRow = current.GetProperty("rowVersion").GetUInt32();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Save(client, id, currentRow, "Otro nombre",
            """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[]}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Ocupado", definitionJson = Definition })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Save(client, id, currentRow, "ocupado", Rect(16))).StatusCode);
        var after = await Template(client, id);
        Assert.Equal(("Precios A", currentRow), (after.GetProperty("name").GetString(), after.GetProperty("rowVersion").GetUInt32()));
        Assert.Equal(2, (await History(client, id)).Length);
        Assert.Equal(3, await Audits(id));
    }

    [Fact]
    public async Task Save_replaces_a_previous_draft_only_with_its_current_token_and_respects_inactive_state()
    {
        using var client = Client(manager);
        var created = await Data(await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Con borrador", definitionJson = Definition }));
        var id = created.GetProperty("id").GetGuid();
        // Borrador previo al diseñador único (dato existente), con cambios respecto de la publicada.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO label_template_versions (id,tenant_id,company_id,template_id,version_number,schema_version,width_mm,height_mm,definition_json,is_published,created_at,created_by)
                SELECT {0},tenant_id,company_id,template_id,2,schema_version,width_mm,height_mm,{1}::jsonb,false,created_at,created_by FROM label_template_versions WHERE template_id={2};
                UPDATE label_templates SET draft_version_number=2,last_version_number=2 WHERE id={2};
                """, Guid.NewGuid(), Rect(15), id);
        }
        var template = await Template(client, id);
        Assert.Equal(2, template.GetProperty("draftVersionNumber").GetInt32());
        var row = template.GetProperty("rowVersion").GetUInt32();
        var draft = (await History(client, id))[0];
        Assert.False(draft.GetProperty("isPublished").GetBoolean());

        // Sin identificar el borrador o con su token obsoleto se rechaza: nunca se descarta en silencio.
        Assert.Equal(HttpStatusCode.Conflict, (await Save(client, id, row, "Con borrador", Rect(20))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Save(client, id, row, "Con borrador", Rect(20), draft.GetProperty("id").GetGuid(), 1u)).StatusCode);
        Assert.False((await History(client, id))[0].GetProperty("isPublished").GetBoolean());

        var replaced = await Data(await Save(client, id, row, "Con borrador", Rect(20), draft.GetProperty("id").GetGuid(), draft.GetProperty("rowVersion").GetUInt32()));
        Assert.Equal(JsonValueKind.Null, replaced.GetProperty("draftVersionNumber").ValueKind);
        var history = await History(client, id);
        Assert.Equal([(2, true), (1, true)], history.Select(x => (x.GetProperty("versionNumber").GetInt32(), x.GetProperty("isPublished").GetBoolean())).ToArray());
        Assert.Contains("\"widthMm\": 20", history[0].GetProperty("definitionJson").GetString());

        // Guardar no altera el estado activo: una plantilla inactiva no publica versiones nuevas.
        var inactive = await Data(await client.PostAsJsonAsync($"/api/v1/labels/templates/{id}/changes", new { rowVersion = replaced.GetProperty("rowVersion").GetUInt32(), action = "Deactivate" }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Save(client, id, inactive.GetProperty("rowVersion").GetUInt32(), "Con borrador", Rect(25))).StatusCode);
        Assert.False((await Template(client, id)).GetProperty("isActive").GetBoolean());
        Assert.Equal(2, (await History(client, id)).Length);
    }

    [Fact]
    public async Task Save_requires_manage_and_never_reaches_another_company()
    {
        using var admin = Client(manager);
        var created = await Data(await admin.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Aislada", definitionJson = Definition }));
        var id = created.GetProperty("id").GetGuid(); var row = created.GetProperty("rowVersion").GetUInt32();
        using var generate = Client(generator);
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(generate, id, row, "Aislada", Rect(12))).StatusCode);
        using var other = Client(outsider, true);
        Assert.Equal(HttpStatusCode.NotFound, (await Save(other, id, row, "Aislada", Rect(12))).StatusCode);
        using var check = Client(manager);
        Assert.Single(await History(check, id));
        Assert.Equal(row, (await Template(check, id)).GetProperty("rowVersion").GetUInt32());
    }
}
