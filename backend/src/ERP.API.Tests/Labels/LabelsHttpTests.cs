using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
namespace ERP.API.Tests.Labels;

[Trait("Category", "PostgreSql")]
public sealed partial class LabelsHttpTests : IAsyncLifetime
{
    private readonly PostgreSqlTestWebAppFactory factory = new(useHttpCompanyContext: true);
    private Guid tenant, company, branch, otherCompany, otherBranch, manager, generator, outsider;
    private const string Definition = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":1,"yMm":1,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""";
    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
        Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
        Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");
        await factory.InitializeAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var actor = Guid.NewGuid(); var t = Tenant.Create("Labels HTTP", "labels-" + Guid.NewGuid().ToString("N")[..8], actor);
        db.Tenants.Add(t); await db.SaveChangesAsync(); tenant = t.Id;
        var c = Company.CreateManaged(tenant, "1790000000001", "Labels Uno", createdBy: actor);
        var o = Company.CreateManaged(tenant, "1790016919001", "Labels Dos", createdBy: actor);
        db.Companies.AddRange(c, o); await db.SaveChangesAsync(); company = c.Id; otherCompany = o.Id;
        factory.MutableTenant.TenantId = tenant;
        branch = await Branch(db, company, actor); otherBranch = await Branch(db, otherCompany, actor);
        manager = await User(db, company, branch, LabelsPermissions.Manage, actor);
        generator = await User(db, company, branch, LabelsPermissions.Generate, actor);
        outsider = await User(db, otherCompany, otherBranch, LabelsPermissions.Manage, actor);
    }
    public async Task DisposeAsync() => await factory.DisposeAsync();
    private async Task<Guid> Branch(ErpDbContext db, Guid companyId, Guid actor)
    {
        var b = ERP.Domain.Branches.Entities.Branch.Create(tenant, "Matriz", "Principal", "001",
            null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, isMainBranch: true, actor, companyId: companyId);
        db.Branches.Add(b); await db.SaveChangesAsync(); return b.Id;
    }
    private async Task<Guid> User(ErpDbContext db, Guid companyId, Guid branchId, string permission, Guid actor)
    {
        var p = AccessProfile.Create(tenant, companyId, Guid.NewGuid().ToString(), null, actor);
        var u = IdentityUser.Create("labels-" + Guid.NewGuid().ToString("N"), "Labels", "Test", null, "hash", actor);
        db.AccessProfiles.Add(p); db.IdentityUsers.Add(u); await db.SaveChangesAsync();
        db.AccessProfilePermissions.Add(AccessProfilePermission.Create(tenant, p.Id, permission, true, actor));
        var m = CompanyUserMembership.Create(companyId, u.Id, SecurityRoles.User, p.Id, actor);
        db.CompanyUserMemberships.Add(m); await db.SaveChangesAsync();
        db.CompanyUserBranches.Add(CompanyUserBranch.Create(tenant, companyId, m.Id, branchId, actor));
        await db.SaveChangesAsync(); return u.Id;
    }
    private HttpClient Client(Guid user, bool other = false)
    {
        factory.MutableUser.UserId = user; factory.MutableUser.Role = SecurityRoles.User;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwtFactory.CreateSessionJwt(tenant, user, role: SecurityRoles.User));
        client.DefaultRequestHeaders.Add("X-Company-Id", (other ? otherCompany : company).ToString());
        client.DefaultRequestHeaders.Add("X-Branch-Id", (other ? otherBranch : branch).ToString()); return client;
    }
    [Fact]
    public async Task Permissions_are_registered_and_generation_never_grants_administration()
    {
        Assert.Contains(LabelsPermissions.Manage, KernelRegistry.Permissions); Assert.Contains(LabelsPermissions.Generate, KernelRegistry.Permissions);
        using var anonymous = factory.CreateClient(); Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/labels/templates")).StatusCode);
        using var client = Client(generator);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/labels/templates")).StatusCode);
        foreach (var path in new[] { "paper-formats", "defaults/Items", $"templates/{Guid.NewGuid()}/versions" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/labels/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Forbidden", definitionJson = Definition })).StatusCode);
    }
    [Fact]
    public async Task Lifecycle_conflicts_validation_and_company_isolation_use_official_HTTP_contract()
    {
        using var client = Client(manager);
        var create = await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Etiqueta", definitionJson = Definition });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var body = await create.Content.ReadFromJsonAsync<JsonElement>();
        var data = body.GetProperty("data"); var id = data.GetProperty("id").GetGuid();
        // Guardar crea y publica en la misma operación: sin borrador intermedio.
        Assert.NotEqual(JsonValueKind.Null, data.GetProperty("currentPublishedVersionId").ValueKind);
        Assert.Equal(JsonValueKind.Null, data.GetProperty("draftVersionNumber").ValueKind);
        Assert.True(data.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "  ETIQUETA ", definitionJson = Definition })).StatusCode);
        var invalid = await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "X", definitionJson = "{}" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var empty = await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Vacía", definitionJson = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[]}""" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        Assert.DoesNotContain((await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/templates")).GetProperty("data").EnumerateArray(),
            x => x.GetProperty("name").GetString() == "Vacía");
        var paperResponse = await client.PostAsJsonAsync("/api/v1/labels/paper-formats", new {
            name = "Rollo", isRoll = true, widthMm = 50, heightMm = 30, leftMm = 0, topMm = 0,
            rightMm = 0, bottomMm = 0, columns = 1, rows = 1, gapXMm = 0, gapYMm = 0 });
        Assert.Equal(HttpStatusCode.Created, paperResponse.StatusCode);
        var paperEnvelope = await paperResponse.Content.ReadFromJsonAsync<JsonElement>();
        var paper = paperEnvelope.GetProperty("data"); var paperId = paper.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/labels/defaults/Items", new {
            templateId = id, paperFormatId = paperId, profileName = "PDF", dpi = 203, rowVersion = (uint?)null })).StatusCode);
        var configured = await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/defaults/Items");
        Assert.True(configured.GetProperty("data").GetProperty("isValid").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/labels/paper-formats/{paperId}/active", new {
            rowVersion = paper.GetProperty("rowVersion").GetUInt32(), active = false })).StatusCode);
        var invalidDefault = await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/defaults/Items");
        Assert.False(invalidDefault.GetProperty("data").GetProperty("isValid").GetBoolean());
        using var other = Client(outsider, true);
        var missing = await other.GetAsync($"/api/v1/labels/templates/{id}/versions");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
    [Fact]
    public async Task Administrative_templates_expose_the_current_published_size_and_history_sizes()
    {
        using var client = Client(manager);
        var created = (await (await client.PostAsJsonAsync("/api/v1/labels/templates", new { name = "Tamaños", definitionJson = Definition }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal(50m, created.GetProperty("publishedSize").GetProperty("widthMm").GetDecimal());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("draftSize").ValueKind);
        var v1 = (await client.GetFromJsonAsync<JsonElement>($"/api/v1/labels/templates/{id}/versions")).GetProperty("data")[0];
        var smaller = Definition.Replace("\"widthMm\":50,\"heightMm\":30", "\"widthMm\":32,\"heightMm\":25");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/labels/templates/{id}", new {
            rowVersion = created.GetProperty("rowVersion").GetUInt32(), name = "Tamaños", definitionJson = smaller })).StatusCode);
        var listed = (await client.GetFromJsonAsync<JsonElement>("/api/v1/labels/templates?skip=0&take=50")).GetProperty("data").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal((32m, 25m), (listed.GetProperty("publishedSize").GetProperty("widthMm").GetDecimal(), listed.GetProperty("publishedSize").GetProperty("heightMm").GetDecimal()));
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("draftSize").ValueKind);
        var history = (await client.GetFromJsonAsync<JsonElement>($"/api/v1/labels/templates/{id}/versions")).GetProperty("data");
        Assert.Equal([(2, 32m, 25m, true), (1, 50m, 30m, true)], history.EnumerateArray().Select(x => (x.GetProperty("versionNumber").GetInt32(),
            x.GetProperty("widthMm").GetDecimal(), x.GetProperty("heightMm").GetDecimal(), x.GetProperty("isPublished").GetBoolean())).ToArray());
        Assert.Equal(v1.GetProperty("definitionJson").GetString(), history[1].GetProperty("definitionJson").GetString());
    }
}
