using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Access.Caching;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F3 — PostgreSQL real y PROPIO (la marca de modalidad es persistente y no debe afectar a
/// otros fixtures), instalado con la baseline vigente. Modalidad ManagedSaaS con:
/// <list type="bullet">
/// <item>tenant A (cliente) y tenant B (cliente sin proyección), una empresa y un Admin cada uno, y en A
/// un usuario con perfil (permisos de ventas y de pedidos) para probar la conservación RBAC;</item>
/// <item>tenant ZH protegido de integración y comercialmente exento (decisión D).</item>
/// </list>
/// Usuario y tenant salen del JWT HTTP (como en producción). <see cref="Invalidator"/> permite simular el
/// fallo de confirmación de la invalidación tras el commit.
/// </summary>
public sealed class CommercialEntitlementsFixture : IAsyncLifetime
{
    private readonly PostgreSqlTestWebAppFactory _factory = new(useHttpCompanyContext: true);
    private readonly Guid _seedActor = Guid.NewGuid();
    private long _version = 100;

    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public CapturingLoggerFactory Logs { get; } = new();
    public FlakyPermissionsCacheInvalidator Invalidator { get; } = new();

    public Guid TenantA { get; private set; }
    public Guid TenantB { get; private set; }
    public Guid ZhTenant { get; private set; }
    public Guid CompanyA { get; private set; }
    public Guid CompanyB { get; private set; }
    public Guid CompanyZh { get; private set; }
    public Guid AdminA { get; private set; }
    public Guid AdminB { get; private set; }
    public Guid AdminZh { get; private set; }
    public Guid SellerA { get; private set; }
    public Guid SellerProfileA { get; private set; }

    /// <summary>Versión monotónica para publicaciones de prueba (independiente del orden de ejecución).</summary>
    public long NextVersion() => Interlocked.Increment(ref _version);

    public string ConnectionString => _factory.ConnectionString;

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
            var a = Tenant.Create("F3-A", $"f3-a-{Guid.NewGuid():N}", _seedActor);
            var b = Tenant.Create("F3-B", $"f3-b-{Guid.NewGuid():N}", _seedActor);
            var zh = Tenant.Create("ZH Technologies F3", $"f3-zh-{Guid.NewGuid():N}", _seedActor);
            db.Tenants.AddRange(a, b, zh);
            await db.SaveChangesAsync();
            (TenantA, TenantB, ZhTenant) = (a.Id, b.Id, zh.Id);

            var companyA = Company.CreateManaged(a.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa F3 A", createdBy: _seedActor);
            var companyB = Company.CreateManaged(b.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa F3 B", createdBy: _seedActor);
            var companyZh = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH F3", createdBy: _seedActor);
            db.Companies.AddRange(companyA, companyB, companyZh);
            await db.SaveChangesAsync();
            (CompanyA, CompanyB, CompanyZh) = (companyA.Id, companyB.Id, companyZh.Id);

            var profile = AccessProfile.Create(a.Id, companyA.Id, "Vendedor F3", null, _seedActor);
            db.AccessProfiles.Add(profile);
            await db.SaveChangesAsync();
            SellerProfileA = profile.Id;
            // Asignaciones RBAC previas: se conservan aunque la capacidad deje de estar contratada.
            db.AccessProfilePermissions.AddRange(
                AccessProfilePermission.Create(a.Id, profile.Id, SalesPermissions.View, true, _seedActor),
                AccessProfilePermission.Create(a.Id, profile.Id, SalesPermissions.Create, true, _seedActor),
                AccessProfilePermission.Create(a.Id, profile.Id, SalesOrderPermissions.View, true, _seedActor),
                AccessProfilePermission.Create(a.Id, profile.Id, SalesOrderPermissions.Create, true, _seedActor)
            );

            var adminA = User("f3aa");
            var adminB = User("f3ab");
            var adminZh = User("f3az");
            var sellerA = User("f3sa");
            db.IdentityUsers.AddRange(adminA, adminB, adminZh, sellerA);
            await db.SaveChangesAsync();
            db.CompanyUserMemberships.AddRange(
                CompanyUserMembership.Create(companyA.Id, adminA.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyB.Id, adminB.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyZh.Id, adminZh.Id, "Admin", null, _seedActor),
                CompanyUserMembership.Create(companyA.Id, sellerA.Id, "User", profile.Id, _seedActor)
            );
            await db.SaveChangesAsync();
            (AdminA, AdminB, AdminZh, SellerA) = (adminA.Id, adminB.Id, adminZh.Id, sellerA.Id);
        }

        App = AppWith(ManagedSettings(), captureLogs: true);
        // Arranca el host (guard de modalidad: escribe la marca ManagedSaaS en esta base desechable).
        using var warmup = App.CreateClient();
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private IdentityUser User(string prefix) =>
        IdentityUser.Create(
            $"{prefix}-{Guid.NewGuid():N}"[..14],
            "F3",
            prefix,
            $"{prefix}-{Guid.NewGuid():N}@test.com",
            "TEST_PASSWORD_HASH",
            _seedActor
        );

    /// <summary>ManagedSaaS, contingencia 72 h, ZH protegido y exento, cliente técnico comodín.</summary>
    public Dictionary<string, string?> ManagedSettings()
    {
        var s = IntegrationTestSecurity.BaseSettings(ZhTenant);
        IntegrationTestSecurity.AddClient(s, 0, IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
            IntegrationTestSecurity.AdminSecret, IntegrationScopes.Administrative, ["*"], ["*"]);
        s["Erp:DeploymentMode"] = "ManagedSaaS";
        s["CommercialEntitlements:ContingencyHours"] = "72";
        s["CommercialEntitlements:ExemptTenantIds:0"] = ZhTenant.ToString();
        return s;
    }

    /// <summary>Host sobre la misma base con otra configuración (null = sin la sección de integración).</summary>
    public WebApplicationFactory<Program> AppWith(Dictionary<string, string?>? settings, bool captureLogs = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrentUser>();
                services.RemoveAll<ICurrentTenant>();
                services.AddScoped<ICurrentUser, CurrentUserService>();
                services.AddScoped<ICurrentTenant, CurrentTenantService>();
                // Invalidador real envuelto: permite simular el fallo de la confirmación (Redis) tras el commit.
                services.RemoveAll<IPermissionsCacheInvalidator>();
                services.AddScoped<IPermissionsCacheInvalidator>(sp =>
                    new FlakyInvalidator(
                        ActivatorUtilities.CreateInstance<ERP.Infrastructure.Access.Caching.PermissionsCacheInvalidator>(sp),
                        Invalidator
                    )
                );
                if (captureLogs)
                    services.AddSingleton<ILoggerFactory>(Logs);
            });
        });

    public IServiceScope CreateScope() => _factory.Services.CreateScope();

    // ── Clientes ──────────────────────────────────────────────────────────────────────────────

    public HttpClient Integration(params string[] scopes) =>
        IntegrationTestSecurity.HttpsClient(App, IntegrationTestSecurity.AdminToken(scopes.Length == 0 ? null : scopes));

    public HttpClient Human(Guid tenantId, Guid userId, Guid companyId, string role = "Admin", WebApplicationFactory<Program>? app = null)
    {
        var client = (app ?? App).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtFactory.CreateSessionJwt(tenantId, userId, role: role)
        );
        client.DefaultRequestHeaders.Add("X-Company-Id", companyId.ToString());
        return client;
    }

    public HttpClient AdminOfA() => Human(TenantA, AdminA, CompanyA);

    public HttpClient AdminOfB() => Human(TenantB, AdminB, CompanyB);

    public HttpClient AdminOfZh() => Human(ZhTenant, AdminZh, CompanyZh);

    public HttpClient SellerOfA() => Human(TenantA, SellerA, CompanyA, role: "User");

    // ── Publicación ───────────────────────────────────────────────────────────────────────────

    public static object Body(
        long version,
        string status,
        IEnumerable<string> capabilities,
        DateTime? issued = null,
        DateTime? expires = null,
        object? limits = null
    )
    {
        var issuedAt = issued ?? DateTime.UtcNow;
        return new
        {
            version,
            catalogContractVersion = "1.0",
            catalogFingerprint = "sha256:" + new string('f', 64),
            commercialStatus = status,
            capabilities = capabilities.ToArray(),
            issuedAtUtc = issuedAt,
            expiresAtUtc = expires ?? issuedAt.AddHours(48),
            limits = limits ?? UnlimitedLimits,
        };
    }

    /// <summary>ZH-PLATFORM-F4-A — los cuatro límites explícitamente ilimitados.</summary>
    public static readonly object UnlimitedLimits = new
    {
        companies = "unlimited",
        users = "unlimited",
        branches = "unlimited",
        warehouses = "unlimited",
    };

    public async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> PublishAsync(
        Guid tenantId,
        object body,
        HttpClient? client = null
    )
    {
        using var owned = client is null ? Integration() : null;
        return await IntegrationSecurityFixture.SendAsync(
            client ?? owned!,
            HttpMethod.Put,
            $"/api/integration/v1/tenants/{tenantId}/entitlements",
            body
        );
    }

    /// <summary>Publica (versión nueva) y exige que se aplique.</summary>
    public async Task<long> ApplyAsync(Guid tenantId, string status, params string[] capabilities)
    {
        var version = NextVersion();
        var (code, _, root) = await PublishAsync(tenantId, Body(version, status, capabilities));
        if (code != HttpStatusCode.OK)
            throw new InvalidOperationException($"Publicación rechazada ({(int)code}): {root}");
        return version;
    }

    public static async Task<(HttpStatusCode Status, string? Code)> CallAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        else if (method != HttpMethod.Get && method != HttpMethod.Delete)
            request.Content = JsonContent.Create(new { });
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        string? code = null;
        if (!string.IsNullOrWhiteSpace(text) && text.TrimStart().StartsWith('{'))
        {
            using var json = JsonDocument.Parse(text);
            if (json.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                code = c.GetString();
        }
        return (response.StatusCode, code);
    }

    public static async Task<(HttpStatusCode Status, string? Code)> CallMultipartAsync(
        HttpClient client,
        HttpMethod method,
        string path
    )
    {
        using var request = new HttpRequestMessage(method, path);
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([0x3C]), "file", "f.xml");
        request.Content = form;
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        string? code = null;
        if (!string.IsNullOrWhiteSpace(text) && text.TrimStart().StartsWith('{'))
        {
            using var json = JsonDocument.Parse(text);
            if (json.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                code = c.GetString();
        }
        return (response.StatusCode, code);
    }

    /// <summary>Plan de facturación mínimo (con sus dependencias comerciales obligatorias).</summary>
    public static readonly string[] InvoicingPlan =
    [
        ErpCapabilities.ProductsCatalog,
        ErpCapabilities.CustomersManagement,
        ErpCapabilities.SalesInvoicing,
    ];
}

/// <summary>
/// Envoltorio del invalidador real (SEC-06). Con <see cref="FailCompleteForEntitlements"/> la fase
/// Complete del alcance de derechos no se ejecuta (como si Redis cayera tras el commit): la marca de
/// Begin persiste y los lectores deben ir a la base de datos.
/// </summary>
public sealed class FlakyPermissionsCacheInvalidator
{
    public volatile bool FailCompleteForEntitlements;
}

internal sealed class FlakyInvalidator(IPermissionsCacheInvalidator inner, FlakyPermissionsCacheInvalidator switches)
        : IPermissionsCacheInvalidator
    {
        public Task<bool> TryBeginAsync(PermissionsCacheScope scope, CancellationToken cancellationToken = default) =>
            inner.TryBeginAsync(scope, cancellationToken);

        public Task<bool> TryCompleteAsync(PermissionsCacheScope scope, CancellationToken cancellationToken = default) =>
            switches.FailCompleteForEntitlements && scope.Key.StartsWith("entitlements:", StringComparison.Ordinal)
                ? Task.FromResult(false)
                : inner.TryCompleteAsync(scope, cancellationToken);
    }
