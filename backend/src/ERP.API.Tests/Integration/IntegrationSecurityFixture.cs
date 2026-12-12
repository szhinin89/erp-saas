using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — PostgreSQL real con tres tenants (A en ámbito, B ajeno, ZH protegido), una empresa
/// por tenant y los usuarios que prueban las reglas del creador. <see cref="App"/> habilita la
/// integración con cuatro clientes técnicos (comodín completo, solo lectura, restringido a A/empresa A
/// y deshabilitado); <see cref="AppWith"/> crea hosts con otra configuración (ausente, inválida,
/// rotación, revocación). Los logs del host principal se capturan para la auditoría.
/// </summary>
public sealed class IntegrationSecurityFixture : IAsyncLifetime
{
    public const string ReaderClientId = "zh-platform-reader";
    public const string ReaderSecret = "zhis_test-reader-secret-0123456789abcdefghijklmnopqrstu";
    public static readonly Guid ReaderActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000a002");
    public const string RestrictedClientId = "zh-platform-restricted";
    public const string RestrictedSecret = "zhis_test-restricted-secret-0123456789abcdefghijklmnop";
    public static readonly Guid RestrictedActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000a003");
    public const string DisabledClientId = "zh-platform-disabled";
    public const string DisabledSecret = "zhis_test-disabled-secret-0123456789abcdefghijklmnopq";
    public static readonly Guid DisabledActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000a004");
    public const string MislistedClientId = "zh-platform-mislisted";
    public const string MislistedSecret = "zhis_test-mislisted-secret-0123456789abcdefghijklmnop";
    public static readonly Guid MislistedActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000a005");

    public static readonly string[] ReadScopes =
    [
        IntegrationScopes.CatalogRead,
        IntegrationScopes.TenantsRead,
        IntegrationScopes.CompaniesRead,
    ];

    private readonly PostgreSqlTestWebAppFactory _factory = new();
    private readonly Guid _seedActor = Guid.NewGuid();

    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public CapturingLoggerFactory Logs { get; } = new();

    public Guid TenantA { get; private set; }
    public Guid TenantB { get; private set; }
    public Guid ZhTenant { get; private set; }
    public Guid CompanyA { get; private set; }
    public Guid CompanyA2 { get; private set; }
    public Guid CompanyB { get; private set; }
    public Guid CompanyZh { get; private set; }

    /// <summary>Activo, con membresía activa en una empresa de A.</summary>
    public Guid MemberA { get; private set; }

    /// <summary>Con membresía en A pero deshabilitado.</summary>
    public Guid InactiveA { get; private set; }

    /// <summary>Activo, con membresía solo en B.</summary>
    public Guid MemberB { get; private set; }

    /// <summary>Cuenta global (AdminGlobalCore) con membresía en A.</summary>
    public Guid GlobalAdmin { get; private set; }

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
        Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
        Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");
        await _factory.InitializeAsync();
        await _factory.MigrateAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var a = Tenant.Create("F2-A", $"f2-a-{Guid.NewGuid():N}", _seedActor);
            var b = Tenant.Create("F2-B", $"f2-b-{Guid.NewGuid():N}", _seedActor);
            var zh = Tenant.Create("ZH Technologies", $"f2-zh-{Guid.NewGuid():N}", _seedActor);
            db.Tenants.AddRange(a, b, zh);
            await db.SaveChangesAsync();
            (TenantA, TenantB, ZhTenant) = (a.Id, b.Id, zh.Id);

            var companyA = Company.CreateManaged(a.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa A", createdBy: _seedActor);
            var companyA2 = Company.CreateManaged(a.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa A2", createdBy: _seedActor);
            var companyB = Company.CreateManaged(b.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa B", createdBy: _seedActor);
            var companyZh = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH emisora", createdBy: _seedActor);
            db.Companies.AddRange(companyA, companyA2, companyB, companyZh);
            await db.SaveChangesAsync();
            (CompanyA, CompanyA2, CompanyB, CompanyZh) = (companyA.Id, companyA2.Id, companyB.Id, companyZh.Id);

            var memberA = User("f2ma");
            var inactiveA = User("f2ia");
            var memberB = User("f2mb");
            var global = User("f2ga");
            db.IdentityUsers.AddRange(memberA, inactiveA, memberB, global);
            await db.SaveChangesAsync();
            inactiveA.Deactivate(_seedActor);
            db.GlobalUserRoles.Add(GlobalUserRole.Create(global.Id, "Admin", _seedActor));
            db.CompanyUserMemberships.AddRange(
                CompanyUserMembership.Create(companyA.Id, memberA.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyA.Id, inactiveA.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyB.Id, memberB.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyA.Id, global.Id, "Admin", null, _seedActor)
            );
            await db.SaveChangesAsync();
            (MemberA, InactiveA, MemberB, GlobalAdmin) = (memberA.Id, inactiveA.Id, memberB.Id, global.Id);
        }

        App = AppWith(MainSettings(), captureLogs: true);
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private IdentityUser User(string prefix) =>
        IdentityUser.Create(
            $"{prefix}-{Guid.NewGuid():N}"[..14],
            "F2",
            prefix,
            $"{prefix}-{Guid.NewGuid():N}@test.com",
            "TEST_PASSWORD_HASH",
            _seedActor
        );

    /// <summary>Configuración principal: protegido ZH, límites altos y los cuatro clientes.</summary>
    public Dictionary<string, string?> MainSettings(int adminCredentialVersion = 1)
    {
        var s = IntegrationTestSecurity.BaseSettings(ZhTenant);
        s["Integration:TokenRequestsPerIpPerMinute"] = "1000";
        s["Integration:TokenRequestsPerClientPerWindow"] = "1000";
        s["Integration:TokenFailuresPerClientAndIpPerWindow"] = "1000";
        IntegrationTestSecurity.AddClient(s, 0, IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
            IntegrationTestSecurity.AdminSecret, IntegrationScopes.Administrative, ["*"], ["*"],
            credentialVersion: adminCredentialVersion);
        IntegrationTestSecurity.AddClient(s, 1, ReaderClientId, ReaderActorId, ReaderSecret, ReadScopes, ["*"], ["*"]);
        IntegrationTestSecurity.AddClient(s, 2, RestrictedClientId, RestrictedActorId, RestrictedSecret,
            IntegrationScopes.Administrative, [TenantA.ToString()], [CompanyA.ToString()]);
        IntegrationTestSecurity.AddClient(s, 3, DisabledClientId, DisabledActorId, DisabledSecret,
            IntegrationScopes.Administrative, ["*"], ["*"], enabled: false);
        // OBS-03: lista explícita que nombra la empresa de ZH (no contrastable al cargar): en ejecución manda
        // el tenant real de la empresa.
        IntegrationTestSecurity.AddClient(s, 4, MislistedClientId, MislistedActorId, MislistedSecret,
            IntegrationScopes.Administrative, [TenantA.ToString()], [CompanyA.ToString(), CompanyZh.ToString()]);
        return s;
    }

    /// <summary>Host adicional sobre la misma base con otra sección <c>Integration</c> (null = ausente).</summary>
    public WebApplicationFactory<Program> AppWith(Dictionary<string, string?>? settings, bool captureLogs = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            if (captureLogs)
                builder.ConfigureTestServices(services => services.AddSingleton<ILoggerFactory>(Logs));
        });

    public IServiceScope CreateScope() => _factory.Services.CreateScope();

    public async Task<Company> ReadCompanyAsync(Guid id)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>()
            .Companies.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id);
    }

    public async Task<Tenant> ReadTenantAsync(Guid id)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>()
            .Tenants.IgnoreQueryFilters().AsNoTracking().SingleAsync(t => t.Id == id);
    }

    public async Task<int> CompaniesOfAsync(Guid tenantId)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>()
            .Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenantId);
    }

    public async Task<int> MembershipsOfAsync(Guid userId)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>()
            .CompanyUserMemberships.IgnoreQueryFilters().CountAsync(m => m.IdentityUserId == userId);
    }

    public static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        else if (method == HttpMethod.Post)
            request.Content = JsonContent.Create(new { });
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var root = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) ? c.GetString() : null;
        return (response.StatusCode, code, root);
    }
}
