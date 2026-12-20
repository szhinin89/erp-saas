using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Caja.UseCases;
using ERP.Application.Modules.Companies.UseCases.GetCompanyOperationalReadiness;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Caja.Enums;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Integration;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ERP.API.Tests.Integration;

/// <summary>Operación-sonda (solo pruebas): devuelve el contexto que ven los servicios de contexto.</summary>
public sealed record FinancialContextProbe : IRequest<Result<FinancialContextProbeSnapshot>>, IBranchScopedRequest;

public sealed record FinancialContextProbeSnapshot(
    Guid UserId,
    string? Username,
    string? Role,
    bool IsAuthenticated,
    Guid TenantId,
    Guid CompanyId,
    Guid BranchId
);

public sealed class FinancialContextProbeHandler(
    ICurrentUser user,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentBranch branch
) : IRequestHandler<FinancialContextProbe, Result<FinancialContextProbeSnapshot>>
{
    public async Task<Result<FinancialContextProbeSnapshot>> Handle(
        FinancialContextProbe request,
        CancellationToken cancellationToken
    )
    {
        await Task.Yield(); // cruza un punto asíncrono: el contexto debe seguir siendo el propio.
        return Result<FinancialContextProbeSnapshot>.Success(
            new(user.UserId, user.Username, user.Role, user.IsAuthenticated, tenant.TenantId, company.CompanyId, branch.BranchId)
        );
    }
}

/// <summary>
/// ZH-PLATFORM-F5-B1 — PostgreSQL real con la política fiscal física satisfecha (la apertura de caja es
/// ejercitable): tenant protegido de ZH con la empresa facturadora (matriz, punto físico 001-001, cinco cajas
/// asociadas), una segunda empresa de ZH y un suscriptor. Identidades operativas de servicio aprovisionadas con
/// el aprovisionador protegido real (actor AdminGlobalCore): A (perfil ver+abrir caja, caja 1), B (solo ver,
/// caja 2), C (revocación, caja 3), E (membresía adicional en otra empresa: no exclusiva), F (sucursal no
/// autorizada) y G (caja 4 abierta por un humano). El host usa los servicios de contexto de PRODUCCIÓN y una
/// operación-sonda registrada solo en pruebas.
/// </summary>
public sealed class FinancialServiceIdentityFixture : IAsyncLifetime
{
    public static readonly (string ClientId, Guid ActorId) FinA = ("zh-fin-a", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b501"));
    public static readonly (string ClientId, Guid ActorId) FinB = ("zh-fin-b", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b502"));
    public static readonly (string ClientId, Guid ActorId) FinC = ("zh-fin-c", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b503"));
    public static readonly (string ClientId, Guid ActorId) FinE = ("zh-fin-e", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b505"));
    public static readonly (string ClientId, Guid ActorId) FinF = ("zh-fin-f", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b506"));
    public static readonly (string ClientId, Guid ActorId) FinG = ("zh-fin-g", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b507"));
    public static readonly (string ClientId, Guid ActorId) FinHuman = ("zh-fin-human", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b508"));
    // F5B1-01 — cliente Financial de solo lectura (configuración: solo context.read) sobre la caja de A.
    public static readonly (string ClientId, Guid ActorId) FinRead = ("zh-fin-read", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b509"));
    // F5B1-02 — perfil inactivo (H) y perfil de otro tenant (I).
    public static readonly (string ClientId, Guid ActorId) FinH = ("zh-fin-h", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b50a"));
    public static readonly (string ClientId, Guid ActorId) FinI = ("zh-fin-i", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000b50b"));

    private readonly PostgreSqlTestWebAppFactory _factory = new(physicalEmissionPolicy: PhysicalEmissionTestData.Satisfied());
    private readonly Guid _seedActor = Guid.NewGuid();

    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public CapturingLoggerFactory Logs { get; } = new();

    public Guid ZhTenant { get; private set; }
    public Guid SubscriberTenant { get; private set; }
    public Guid Issuer { get; private set; }
    public Guid ZhSecondCompany { get; private set; }
    public Guid MainBranch { get; private set; }
    public Guid MainPoint { get; private set; }
    public Guid[] Registers { get; private set; } = [];
    public Guid GlobalAdmin { get; private set; }
    public Guid HumanAdmin { get; private set; }
    public string HumanAdminUsername { get; private set; } = null!;
    public Guid ProfileFull { get; private set; }
    public Guid ProfileView { get; private set; }
    public Guid OperatorA { get; private set; }
    public string OperatorAUsername { get; private set; } = null!;
    public Guid OperatorB { get; private set; }
    public Guid OperatorC { get; private set; }
    public Guid OperatorE { get; private set; }
    public Guid OperatorF { get; private set; }
    public Guid OperatorG { get; private set; }
    public Guid OperatorH { get; private set; }
    public Guid OperatorI { get; private set; }
    public Guid ProfileToDeactivate { get; private set; }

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
            var zh = Tenant.Create("ZH Technologies", $"f5b1-zh-{Guid.NewGuid():N}", _seedActor);
            var subscriber = Tenant.Create("F5-B1 suscriptor", $"f5b1-s-{Guid.NewGuid():N}", _seedActor);
            db.Tenants.AddRange(zh, subscriber);
            await db.SaveChangesAsync();
            (ZhTenant, SubscriberTenant) = (zh.Id, subscriber.Id);

            var issuer = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH emisora", createdBy: _seedActor);
            var second = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH segunda", createdBy: _seedActor);
            db.Companies.AddRange(issuer, second);
            await db.SaveChangesAsync();
            (Issuer, ZhSecondCompany) = (issuer.Id, second.Id);

            var main = Branch.Create(zh.Id, "Matriz ZH", "Av. Principal 123", "ZH-M",
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                isMainBranch: true, _seedActor, companyId: issuer.Id);
            db.Branches.Add(main);
            await db.SaveChangesAsync();
            MainBranch = main.Id;

            var establishment = Establishment.Create(zh.Id, main.Id, issuer.Id, "001", "Establecimiento", "Av. Principal 123", null, true, _seedActor);
            db.Establishments.Add(establishment);
            await db.SaveChangesAsync();
            var point = EmissionPoint.Create(zh.Id, issuer.Id, establishment.Id, "001", null, EmissionType.Physical, true, _seedActor);
            db.EmissionPoints.Add(point);
            await db.SaveChangesAsync();
            MainPoint = point.Id;
            await PhysicalEmissionTestData.AuthorizeInvoicesAsync(db, zh.Id, issuer.Id, point.Id, _seedActor);

            var registers = Enumerable.Range(1, 5)
                .Select(n => CashRegister.Create(zh.Id, issuer.Id, main.Id, $"ZH-SVC-{n}", $"Caja servicio {n}", _seedActor, point.Id))
                .ToList();
            db.CashRegisters.AddRange(registers);
            await db.SaveChangesAsync();
            Registers = [.. registers.Select(r => r.Id)];

            var global = IdentityUser.Create($"f5b1g-{Guid.NewGuid():N}"[..14], "Global", "Admin", null, "TEST_PASSWORD_HASH", _seedActor);
            var admin = IdentityUser.Create($"f5b1a-{Guid.NewGuid():N}"[..14], "Admin", "Empresa", null, "TEST_PASSWORD_HASH", _seedActor);
            db.IdentityUsers.AddRange(global, admin);
            await db.SaveChangesAsync();
            db.GlobalUserRoles.Add(GlobalUserRole.Create(global.Id, "Admin", _seedActor));
            var adminMembership = CompanyUserMembership.Create(issuer.Id, admin.Id, "Admin", null, _seedActor);
            db.CompanyUserMemberships.Add(adminMembership);
            db.CompanyUserBranches.Add(CompanyUserBranch.Create(zh.Id, issuer.Id, adminMembership.Id, main.Id, _seedActor));
            (GlobalAdmin, HumanAdmin, HumanAdminUsername) = (global.Id, admin.Id, admin.Username);

            var full = AccessProfile.Create(zh.Id, issuer.Id, "Servicio financiero", null, _seedActor);
            var view = AccessProfile.Create(zh.Id, issuer.Id, "Servicio solo lectura", null, _seedActor);
            var toDeactivate = AccessProfile.Create(zh.Id, issuer.Id, "Servicio a desactivar", null, _seedActor);
            db.AccessProfiles.AddRange(full, view, toDeactivate);
            db.AccessProfilePermissions.AddRange(
                AccessProfilePermission.Create(zh.Id, full.Id, CajaPermissions.View, true, _seedActor),
                AccessProfilePermission.Create(zh.Id, full.Id, CajaPermissions.Open, true, _seedActor),
                AccessProfilePermission.Create(zh.Id, view.Id, CajaPermissions.View, true, _seedActor),
                AccessProfilePermission.Create(zh.Id, toDeactivate.Id, CajaPermissions.View, true, _seedActor),
                AccessProfilePermission.Create(zh.Id, toDeactivate.Id, CajaPermissions.Open, true, _seedActor));
            await db.SaveChangesAsync();
            (ProfileFull, ProfileView, ProfileToDeactivate) = (full.Id, view.Id, toDeactivate.Id);

            // Sesión humana abierta en la caja 4 (nunca se usa ni se apropia).
            db.CashSessions.Add(CashSession.Open(zh.Id, issuer.Id, main.Id, admin.Id, registers[3].Id,
                registers[3].Code, registers[3].Name, point.Id, "001", 0m, admin.Id));
            await db.SaveChangesAsync();
        }

        // Aprovisionamiento protegido real (configuración con el tenant protegido de ZH).
        await using (var provisioningHost = AppWith(IntegrationTestSecurity.BaseSettings(ZhTenant)))
        {
            OperatorA = await ProvisionAsync(provisioningHost, "svc-f5b1-a", ProfileFull);
            OperatorB = await ProvisionAsync(provisioningHost, "svc-f5b1-b", ProfileView);
            OperatorC = await ProvisionAsync(provisioningHost, "svc-f5b1-c", ProfileFull);
            OperatorE = await ProvisionAsync(provisioningHost, "svc-f5b1-e", ProfileFull);
            OperatorF = await ProvisionAsync(provisioningHost, "svc-f5b1-f", ProfileFull);
            OperatorG = await ProvisionAsync(provisioningHost, "svc-f5b1-g", ProfileFull);
            OperatorH = await ProvisionAsync(provisioningHost, "svc-f5b1-h", ProfileToDeactivate);
            OperatorI = await ProvisionAsync(provisioningHost, "svc-f5b1-i", ProfileFull);
        }
        OperatorAUsername = "svc-f5b1-a";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            // E: membresía adicional en otra empresa (escrita directamente; IAM la rechazaría) → no exclusiva.
            db.CompanyUserMemberships.Add(CompanyUserMembership.Create(ZhSecondCompany, OperatorE, "User", null, _seedActor));
            // F: autorización de sucursal desactivada.
            var fMembership = await db.CompanyUserMemberships.IgnoreQueryFilters()
                .SingleAsync(m => m.IdentityUserId == OperatorF);
            var fBranch = await db.CompanyUserBranches.IgnoreQueryFilters()
                .SingleAsync(b => b.CompanyUserMembershipId == fMembership.Id);
            fBranch.Deactivate(_seedActor);
            // H: su perfil se desactiva después del aprovisionamiento.
            (await db.AccessProfiles.IgnoreQueryFilters().SingleAsync(p => p.Id == ProfileToDeactivate)).Deactivate(_seedActor);
            // I: perfil de la empresa facturadora pero registrado con otro tenant (ajeno al configurado).
            var foreign = AccessProfile.Create(SubscriberTenant, Issuer, "Perfil ajeno", null, _seedActor);
            db.AccessProfiles.Add(foreign);
            await db.SaveChangesAsync();
            var iMembership = await db.CompanyUserMemberships.IgnoreQueryFilters()
                .SingleAsync(m => m.IdentityUserId == OperatorI);
            iMembership.Activate("User", foreign.Id, _seedActor);
            await db.SaveChangesAsync();
        }

        App = AppWith(MainSettings(), captureLogs: true);
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private async Task<Guid> ProvisionAsync(WebApplicationFactory<Program> host, string username, Guid profileId)
    {
        using var scope = host.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
            .ProvisionAsync(new(ZhTenant, Issuer, MainBranch, username, "Servicio", username, profileId), GlobalAdmin);
        result.Rejection.Should().BeNull();
        return result.UserId!.Value;
    }

    public Dictionary<string, string?> MainSettings(int finACredentialVersion = 1)
    {
        var s = IntegrationTestSecurity.BaseSettings(ZhTenant);
        IntegrationTestSecurity.AddClient(s, 0, IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
            IntegrationTestSecurity.AdminSecret, IntegrationScopes.Administrative, ["*"], ["*"]);
        var i = 1;
        Financial(s, i++, FinA, OperatorA, Registers[0], finACredentialVersion);
        Financial(s, i++, FinB, OperatorB, Registers[1]);
        Financial(s, i++, FinC, OperatorC, Registers[2]);
        Financial(s, i++, FinE, OperatorE, Registers[4]);
        Financial(s, i++, FinF, OperatorF, Registers[4]);
        Financial(s, i++, FinG, OperatorG, Registers[3]);
        Financial(s, i++, FinHuman, HumanAdmin, Registers[0]);
        Financial(s, i++, FinRead, OperatorA, Registers[0], scopes: [IntegrationScopes.FinanceContextRead]);
        Financial(s, i++, FinH, OperatorH, Registers[4]);
        Financial(s, i++, FinI, OperatorI, Registers[4]);
        return s;
    }

    private void Financial(
        Dictionary<string, string?> s,
        int index,
        (string ClientId, Guid ActorId) client,
        Guid operatorUserId,
        Guid register,
        int credentialVersion = 1,
        IEnumerable<string>? scopes = null
    )
    {
        IntegrationTestSecurity.AddClient(s, index, client.ClientId, client.ActorId,
            $"zhis_test-{client.ClientId}-0123456789abcdefghijklmnopqrstuvwxyz",
            scopes ?? IntegrationScopes.Financial, [ZhTenant.ToString()], [Issuer.ToString()],
            credentialVersion: credentialVersion, kind: "Financial");
        var p = $"Integration:Clients:{index}:Finance";
        s[$"{p}:BranchId"] = MainBranch.ToString();
        s[$"{p}:CashRegisterId"] = register.ToString();
        s[$"{p}:EmissionPointId"] = MainPoint.ToString();
        s[$"{p}:OperatorUserId"] = operatorUserId.ToString();
    }

    public WebApplicationFactory<Program> AppWith(Dictionary<string, string?>? settings, bool captureLogs = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                // Servicios de contexto de PRODUCCIÓN (la factoría los sustituye por dobles mutables).
                services.AddScoped<ICurrentTenant, CurrentTenantService>();
                services.AddScoped<ICurrentCompany, CurrentCompanyService>();
                services.AddScoped<ICurrentBranch, CurrentBranchService>();
                services.AddScoped<ICurrentUser, CurrentUserService>();
                // Operación-sonda (solo pruebas) en la lista cerrada, con permiso de ver caja.
                services.AddTransient<IRequestHandler<FinancialContextProbe, Result<FinancialContextProbeSnapshot>>, FinancialContextProbeHandler>();
                services.AddSingleton(new FinancialAutomationOperation(typeof(FinancialContextProbe),
                    IntegrationScopes.FinanceContextRead, CajaPermissions.View, (_, _) => null));
                if (captureLogs)
                    services.AddSingleton<ILoggerFactory>(Logs);
            });
        });

    /// <summary>
    /// Ejecuta <paramref name="action"/> en un ámbito de petición cuyo principal es el token técnico ya
    /// validado de <paramref name="client"/> (mismo principal que produce <c>IntegrationBearer</c>; el registro
    /// lo revalida contra la configuración del host).
    /// </summary>
    public async Task<T> AsTechnicalAsync<T>(
        (string ClientId, Guid ActorId) client,
        Func<IServiceProvider, Task<T>> action,
        Action<DefaultHttpContext>? configure = null,
        int credentialVersion = 1,
        WebApplicationFactory<Program>? app = null,
        IEnumerable<Claim>? extraClaims = null,
        IEnumerable<string>? tokenScopes = null
    )
    {
        using var scope = (app ?? App).Services.CreateScope();
        var claims = new List<Claim>
        {
            new("client_id", client.ClientId),
            new("cver", credentialVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("sub", client.ActorId.ToString()),
        };
        claims.AddRange((tokenScopes ?? IntegrationScopes.Financial).Select(s => new Claim("scp", s)));
        claims.AddRange(extraClaims ?? []);
        var http = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, IntegrationTokenConstants.AuthenticationScheme)),
        };
        configure?.Invoke(http);
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = http;
        try
        {
            return await action(scope.ServiceProvider);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    public IServiceScope CreateScope() => App.Services.CreateScope();

    public async Task<List<CashSession>> OpenSessionsAsync(Guid registerId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>().CashSessions.IgnoreQueryFilters()
            .AsNoTracking().Where(s => s.CashRegisterId == registerId && s.Status == CashSessionStatus.Open).ToListAsync();
    }

    public async Task<T> ReadAsync<T>(Func<ErpDbContext, Task<T>> read)
    {
        using var scope = _factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }
}

/// <summary>
/// ZH-PLATFORM-F5-B1 — identidad operativa financiera de servicio: persistencia y clasificación, exclusión de
/// toda vía interactiva (login, login global, IAM, tokens, sesiones, membresías y roles globales), ejecución en
/// contexto validado con guards de empresa/sucursal y permiso de la identidad operativa, prioridad sobre
/// encabezados y claims, aislamiento concurrente y limpieza, caja dedicada (compatible, incompatible, ocupada,
/// sin efectivo físico), revocación y configuraciones inválidas.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class FinancialServiceIdentityHttpTests : IClassFixture<FinancialServiceIdentityFixture>
{
    private readonly FinancialServiceIdentityFixture _f;

    public FinancialServiceIdentityHttpTests(FinancialServiceIdentityFixture f) => _f = f;

    private Task<Result<T>> SendAsync<T>((string, Guid) client, IRequest<Result<T>> request,
        Action<DefaultHttpContext>? configure = null, int cver = 1, WebApplicationFactory<Program>? app = null,
        IEnumerable<Claim>? extraClaims = null, IEnumerable<string>? tokenScopes = null) =>
        _f.AsTechnicalAsync(client,
            sp => sp.GetRequiredService<IFinancialOperationExecutor>().SendAsync(request, CancellationToken.None),
            configure, cver, app, extraClaims, tokenScopes);

    private Task<Result<FinancialCashSessionInspection>> InspectAsync((string, Guid) client) =>
        _f.AsTechnicalAsync(client,
            sp => sp.GetRequiredService<IFinancialOperationExecutor>().InspectDedicatedCashSessionAsync(CancellationToken.None));

    private HttpClient FinanceHttp((string ClientId, Guid ActorId) client) =>
        IntegrationTestSecurity.HttpsClient(_f.App,
            IntegrationTestSecurity.CreateToken(client.ClientId, client.ActorId, IntegrationScopes.Financial));

    private static async Task<(HttpStatusCode Status, JsonElement Root)> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    // ── Persistencia y clasificación ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Aprovisionamiento_persiste_una_identidad_de_servicio_con_membresia_User_exclusiva_y_sucursal()
    {
        var (kind, human, membership, branches) = await _f.ReadAsync(async db =>
        {
            var kinds = await db.Database
                .SqlQuery<int>($"SELECT kind AS \"Value\" FROM identity_users WHERE id = {_f.OperatorA}")
                .ToListAsync();
            var humanKind = await db.Database
                .SqlQuery<int>($"SELECT kind AS \"Value\" FROM identity_users WHERE id = {_f.HumanAdmin}")
                .ToListAsync();
            var m = await db.CompanyUserMemberships.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.IdentityUserId == _f.OperatorA).ToListAsync();
            var b = await db.CompanyUserBranches.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyUserMembershipId == m[0].Id).ToListAsync();
            return (kinds.Single(), humanKind.Single(), m, b);
        });

        kind.Should().Be((int)IdentityUserKind.Service);
        human.Should().Be((int)IdentityUserKind.Human, "las identidades existentes conservan el tipo humano");
        membership.Should().ContainSingle().Which.Should().Match<CompanyUserMembership>(m =>
            m.CompanyId == _f.Issuer && m.Role == "User" && m.ProfileId == _f.ProfileFull && m.IsActive && m.CreatedBy == _f.GlobalAdmin);
        branches.Should().ContainSingle().Which.BranchId.Should().Be(_f.MainBranch);

        var user = await _f.ReadAsync(db => db.IdentityUsers.AsNoTracking().SingleAsync(u => u.Id == _f.OperatorA));
        user.IsService.Should().BeTrue();
        user.Email.Should().BeNull();
        user.PasswordHash.Should().Be(IdentityUser.ServicePasswordHashMarker);
        (await _f.ReadAsync(db => db.GlobalUserRoles.AnyAsync(r => r.UserId == _f.OperatorA))).Should().BeFalse();
    }

    [Fact]
    public async Task Aprovisionamiento_protegido_rechaza_sin_efectos()
    {
        await using var host = _f.AppWith(IntegrationTestSecurity.BaseSettings(_f.ZhTenant));
        var before = await _f.ReadAsync(db => db.IdentityUsers.CountAsync());

        async Task<string?> Provision(Guid tenant, Guid company, string username, Guid actor)
        {
            using var scope = host.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
                .ProvisionAsync(new(tenant, company, _f.MainBranch, username, "S", "X", null), actor)).Rejection;
        }

        (await Provision(_f.ZhTenant, _f.Issuer, "svc-f5b1-x", _f.HumanAdmin)).Should().Be("actor_not_allowed");
        (await Provision(_f.ZhTenant, _f.Issuer, "svc-f5b1-x", _f.OperatorA)).Should().Be("actor_not_allowed");
        (await Provision(_f.SubscriberTenant, _f.Issuer, "svc-f5b1-x", _f.GlobalAdmin)).Should().Be("tenant_not_protected");
        (await Provision(_f.ZhTenant, Guid.NewGuid(), "svc-f5b1-x", _f.GlobalAdmin)).Should().Be("company_not_in_tenant");
        (await Provision(_f.ZhTenant, _f.Issuer, _f.OperatorAUsername, _f.GlobalAdmin)).Should().Be("username_taken");

        (await _f.ReadAsync(db => db.IdentityUsers.CountAsync())).Should().Be(before);
    }

    // ── Exclusión de toda vía interactiva ────────────────────────────────────────────────────

    [Theory]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/auth/global-login")]
    public async Task Login_trata_a_la_identidad_de_servicio_como_inexistente(string route)
    {
        using var client = _f.App.CreateClient();

        async Task<(HttpStatusCode, string)> Login(string username)
        {
            using var response = await client.PostAsJsonAsync(route, new { username, password = "Cualquier-Clave-1" });
            var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            return (response.StatusCode, root.GetProperty("code").GetString() + "|" + root.GetProperty("message").GetRawText());
        }

        var service = await Login(_f.OperatorAUsername);
        var unknown = await Login($"no-existe-{Guid.NewGuid():N}"[..20]);

        service.Should().Be(unknown, "misma respuesta antienumeración que un usuario inexistente");
        service.Item1.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task IAM_de_empresa_no_ve_ni_administra_la_identidad_de_servicio()
    {
        using var admin = _f.App.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            TestJwtFactory.CreateSessionJwt(_f.ZhTenant, _f.HumanAdmin, _f.Issuer));
        admin.DefaultRequestHeaders.Add("X-Company-Id", _f.Issuer.ToString());
        admin.DefaultRequestHeaders.Add("X-Branch-Id", _f.MainBranch.ToString());

        var (listStatus, list) = await GetJsonAsync(admin, "/api/v1/admin/iam/memberships");
        listStatus.Should().Be(HttpStatusCode.OK, list.ToString());
        list.GetRawText().Should().NotContain(_f.OperatorA.ToString()).And.Contain(_f.HumanAdmin.ToString());

        var (_, lookupService) = await GetJsonAsync(admin, $"/api/v1/admin/iam/memberships/lookup?username={_f.OperatorAUsername}");
        var (_, lookupUnknown) = await GetJsonAsync(admin, "/api/v1/admin/iam/memberships/lookup?username=no-existe-xyz");
        lookupService.GetProperty("data").GetRawText().Should().Be(lookupUnknown.GetProperty("data").GetRawText());

        using var assign = await admin.PostAsJsonAsync(
            $"/api/v1/admin/iam/users/{_f.OperatorAUsername}/assign-temporary-password",
            new { temporaryPassword = "Temporal-Segura-123!" });
        assign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _f.ReadAsync(db => db.IdentityUsers.AsNoTracking().SingleAsync(u => u.Id == _f.OperatorA)))
            .PasswordHash.Should().Be(IdentityUser.ServicePasswordHashMarker);
    }

    [Fact]
    public async Task Ningun_token_sesion_membresia_ni_rol_global_humano_se_persiste_para_el_servicio()
    {
        using var scope = _f.CreateScope();
        var sp = scope.ServiceProvider;
        var service = await sp.GetRequiredService<ErpDbContext>().IdentityUsers.SingleAsync(u => u.Id == _f.OperatorA);

        ((Action)(() => sp.GetRequiredService<IAccessTokenService>().GenerateSessionToken(service, _f.ZhTenant, "User")))
            .Should().Throw<InvalidOperationException>();
        await sp.GetRequiredService<IRefreshTokenService>()
            .Invoking(r => r.CreateAsync(_f.OperatorA, _f.ZhTenant, _f.Issuer, "User"))
            .Should().ThrowAsync<InvalidOperationException>();
        await sp.GetRequiredService<IRefreshTokenService>()
            .Invoking(r => r.CreateWithoutSaveAsync(_f.OperatorA, _f.ZhTenant, _f.Issuer, "User"))
            .Should().ThrowAsync<InvalidOperationException>();
        var access = sp.GetRequiredService<IAccessRepository>();
        await access.Invoking(a => a.AddCompanyUserMembershipAsync(
                CompanyUserMembership.Create(_f.ZhSecondCompany, _f.OperatorA, "User", null, _f.GlobalAdmin)))
            .Should().ThrowAsync<InvalidOperationException>();
        await access.Invoking(a => a.AddGlobalUserRoleAsync(GlobalUserRole.Create(_f.OperatorA, "Admin", _f.GlobalAdmin)))
            .Should().ThrowAsync<InvalidOperationException>();

        (await _f.ReadAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == _f.OperatorA))).Should().Be(0);
        (await _f.ReadAsync(db => db.UserSessions.IgnoreQueryFilters().CountAsync(s => s.IdentityUserId == _f.OperatorA))).Should().Be(0);
    }

    // ── Contexto de ejecución ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Ejecucion_valida_usa_el_contexto_configurado_y_el_actor_operativo_aunque_la_peticion_lo_manipule()
    {
        var result = await SendAsync(FinancialServiceIdentityFixture.FinA, new FinancialContextProbe(),
            http =>
            {
                http.Request.Headers["X-Company-Id"] = _f.ZhSecondCompany.ToString();
                http.Request.Headers["X-Branch-Id"] = Guid.NewGuid().ToString();
            },
            extraClaims: [new Claim("tenant_id", _f.SubscriberTenant.ToString()), new Claim("username", "intruso")]);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value.Should().Be(new FinancialContextProbeSnapshot(
            _f.OperatorA, _f.OperatorAUsername, "User", true, _f.ZhTenant, _f.Issuer, _f.MainBranch));
        result.Value!.UserId.Should().NotBe(FinancialServiceIdentityFixture.FinA.ActorId, "actor técnico y operativo separados");

        _f.Logs.AllText().Should().Contain(
            $"integration.finance.execution operation={nameof(FinancialContextProbe)} client_id={FinancialServiceIdentityFixture.FinA.ClientId} actor_id={FinancialServiceIdentityFixture.FinA.ActorId} operator_user_id={_f.OperatorA}");
    }

    [Fact]
    public async Task El_contexto_no_persiste_tras_la_ejecucion_ni_contamina_ejecuciones_concurrentes()
    {
        var after = await _f.AsTechnicalAsync(FinancialServiceIdentityFixture.FinA, async sp =>
        {
            var executed = await sp.GetRequiredService<IFinancialOperationExecutor>()
                .SendAsync(new FinancialContextProbe(), CancellationToken.None);
            executed.IsSuccess.Should().BeTrue(executed.Error);
            // Tras ejecutar, el ámbito de la petición vuelve a ser el técnico: sin tenant ni empresa operativa.
            return (sp.GetRequiredService<ICurrentUser>().UserId, sp.GetRequiredService<ICurrentTenant>().TenantId,
                sp.GetRequiredService<ICurrentCompany>().CompanyId);
        });
        after.Should().Be((FinancialServiceIdentityFixture.FinA.ActorId, Guid.Empty, Guid.Empty));

        var outsiders = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToList();
        var financial = Enumerable.Range(0, 8)
            .Select(_ => SendAsync(FinancialServiceIdentityFixture.FinA, new FinancialContextProbe()))
            .ToList();
        var human = outsiders.Select(async id =>
        {
            using var scope = _f.CreateScope();
            var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", id.ToString())], "Bearer")),
            };
            await Task.Delay(5);
            var seen = (scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId,
                scope.ServiceProvider.GetRequiredService<ICurrentTenant>().TenantId);
            accessor.HttpContext = null;
            return seen;
        }).ToList();

        var results = await Task.WhenAll(financial);
        var humans = await Task.WhenAll(human);

        results.Should().OnlyContain(r => r.IsSuccess && r.Value!.UserId == _f.OperatorA && r.Value.TenantId == _f.ZhTenant);
        humans.Select(h => h.UserId).Should().Equal(outsiders);
        humans.Should().OnlyContain(h => h.TenantId == Guid.Empty);
    }

    [Fact]
    public async Task Solo_identidades_Financial_vigentes_ejecutan()
    {
        var admin = await SendAsync((IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId), new FinancialContextProbe());
        admin.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        await using var rotated = _f.AppWith(_f.MainSettings(finACredentialVersion: 2));
        var revoked = await SendAsync(FinancialServiceIdentityFixture.FinA, new FinancialContextProbe(), cver: 1, app: rotated);
        revoked.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        var current = await SendAsync(FinancialServiceIdentityFixture.FinA, new FinancialContextProbe(), cver: 2, app: rotated);
        current.IsSuccess.Should().BeTrue(current.Error);
    }

    [Fact]
    public async Task Solo_operaciones_de_la_lista_cerrada_y_con_permiso_de_la_identidad_operativa()
    {
        var notAllowed = await SendAsync(FinancialServiceIdentityFixture.FinA, new GetCompanyOperationalReadinessQuery());
        notAllowed.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        // B tiene perfil de solo lectura: la sonda (ver caja) pasa; abrir caja no.
        (await SendAsync(FinancialServiceIdentityFixture.FinB, new FinancialContextProbe())).IsSuccess.Should().BeTrue();
        var denied = await SendAsync(FinancialServiceIdentityFixture.FinB, new OpenCashSessionCommand(_f.Registers[1], 0m));
        denied.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await _f.OpenSessionsAsync(_f.Registers[1])).Should().BeEmpty();
        _f.Logs.AllText().Should().Contain("result=rejected:permission_denied");
    }

    // ── Caja dedicada ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Caja_dedicada_se_prepara_en_cero_sin_efectivo_fisico_y_solo_en_la_caja_configurada()
    {
        var register = _f.Registers[0];
        var none = await InspectAsync(FinancialServiceIdentityFixture.FinA);
        none.IsSuccess.Should().BeTrue(none.Error);
        none.Value!.Status.Should().Be(FinancialCashSessionStatus.None);
        none.Value.PreparedOpening.Should().Be(new OpenCashSessionCommand(register, 0m,
            "ZH-PLATFORM: sesión de la identidad de servicio financiera"));

        var cash = await SendAsync(FinancialServiceIdentityFixture.FinA, new OpenCashSessionCommand(register, 10m));
        cash.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        var other = await SendAsync(FinancialServiceIdentityFixture.FinA, new OpenCashSessionCommand(_f.Registers[2], 0m));
        other.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await _f.OpenSessionsAsync(register)).Should().BeEmpty();
        (await _f.OpenSessionsAsync(_f.Registers[2])).Should().BeEmpty();

        var opened = await SendAsync(FinancialServiceIdentityFixture.FinA, none.Value.PreparedOpening!);
        opened.IsSuccess.Should().BeTrue(opened.Error);
        var session = (await _f.OpenSessionsAsync(register)).Should().ContainSingle().Subject;
        session.UserId.Should().Be(_f.OperatorA);
        (session.CompanyId, session.BranchId, session.EmissionPointId, session.OpeningAmount)
            .Should().Be((_f.Issuer, _f.MainBranch, _f.MainPoint, 0m));

        var compatible = await InspectAsync(FinancialServiceIdentityFixture.FinA);
        compatible.Value!.Status.Should().Be(FinancialCashSessionStatus.OpenCompatible);
        compatible.Value.CashSessionId.Should().Be(session.Id);
        compatible.Value.PreparedOpening.Should().BeNull();

        // La consulta F5-A sigue siendo de solo lectura e informa la sesión dedicada.
        using var http = FinanceHttp(FinancialServiceIdentityFixture.FinA);
        var (status, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        root.GetProperty("data").GetProperty("dedicatedCashSession").GetString().Should().Be("OpenCompatible");
        (await _f.OpenSessionsAsync(register)).Should().ContainSingle();
    }

    [Fact]
    public async Task Caja_abierta_por_otro_usuario_nunca_se_usa_ni_se_apropia()
    {
        var inspection = await InspectAsync(FinancialServiceIdentityFixture.FinG);
        inspection.IsSuccess.Should().BeTrue(inspection.Error);
        inspection.Value!.Status.Should().Be(FinancialCashSessionStatus.RegisterInUse);
        inspection.Value.PreparedOpening.Should().BeNull();

        var open = await SendAsync(FinancialServiceIdentityFixture.FinG, new OpenCashSessionCommand(_f.Registers[3], 0m));
        open.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        var sessions = await _f.OpenSessionsAsync(_f.Registers[3]);
        sessions.Should().ContainSingle().Which.UserId.Should().Be(_f.HumanAdmin);

        using var http = FinanceHttp(FinancialServiceIdentityFixture.FinG);
        var (_, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        root.GetProperty("data").GetProperty("blockingCodes").GetRawText().Should().Contain("finance.cashRegisterInUse");
    }

    // ── F5B1-01 — autorización técnica por operación ─────────────────────────────────────────

    [Fact]
    public async Task Cliente_Financial_de_solo_lectura_no_ejecuta_escrituras_y_no_deja_efectos()
    {
        var register = _f.Registers[0];
        var before = (await _f.OpenSessionsAsync(register)).Select(s => s.Id).ToList();

        // Lectura permitida (context.read): misma identidad operativa y contexto.
        (await SendAsync(FinancialServiceIdentityFixture.FinRead, new FinancialContextProbe())).IsSuccess.Should().BeTrue();

        // Su token trae todos los scopes financieros, pero la configuración vigente solo concede context.read.
        var open = await SendAsync(FinancialServiceIdentityFixture.FinRead, new OpenCashSessionCommand(register, 0m));
        open.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        (await _f.OpenSessionsAsync(register)).Select(s => s.Id).Should().Equal(before);
        _f.Logs.AllText().Should().Contain(
            $"client_id={FinancialServiceIdentityFixture.FinRead.ClientId} actor_id={FinancialServiceIdentityFixture.FinRead.ActorId} operator_user_id={_f.OperatorA}")
            .And.Contain($"result=rejected:scope_denied:{IntegrationScopes.FinanceInvoicesCreate}");
    }

    [Fact]
    public async Task Scope_ausente_en_el_token_se_rechaza_aunque_la_configuracion_lo_conceda()
    {
        var register = _f.Registers[0];
        var before = (await _f.OpenSessionsAsync(register)).Select(s => s.Id).ToList();

        var open = await SendAsync(FinancialServiceIdentityFixture.FinA, new OpenCashSessionCommand(register, 0m),
            tokenScopes: IntegrationScopes.Financial.Except([IntegrationScopes.FinanceInvoicesCreate]));
        open.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        // La sonda exige context.read: un token sin él tampoco la ejecuta.
        var probe = await SendAsync(FinancialServiceIdentityFixture.FinA, new FinancialContextProbe(),
            tokenScopes: [IntegrationScopes.FinanceInvoicesCreate]);
        probe.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        (await _f.OpenSessionsAsync(register)).Select(s => s.Id).Should().Equal(before);
    }

    // ── F5B1-02 — perfil operativo ───────────────────────────────────────────────────────────

    public static TheoryData<string, string> InvalidProfiles => new()
    {
        { FinancialServiceIdentityFixture.FinH.ClientId, "finance.operatorProfileInactive" },
        { FinancialServiceIdentityFixture.FinI.ClientId, "finance.operatorProfileInvalid" },
    };

    [Theory]
    [MemberData(nameof(InvalidProfiles))]
    public async Task Perfil_inactivo_o_ajeno_es_indisponibilidad_y_bloquea_la_ejecucion(string clientId, string code)
    {
        var client = new[] { FinancialServiceIdentityFixture.FinH, FinancialServiceIdentityFixture.FinI }
            .Single(c => c.ClientId == clientId);
        var register = _f.Registers[4];
        var before = (await _f.OpenSessionsAsync(register)).Count;

        (await SendAsync(client, new FinancialContextProbe())).Code
            .Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await SendAsync(client, new OpenCashSessionCommand(register, 0m))).Code
            .Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await _f.OpenSessionsAsync(register)).Should().HaveCount(before);

        using var http = FinanceHttp(client);
        var (status, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = root.GetProperty("data");
        data.GetProperty("availability").GetString().Should().Be("Unavailable");
        data.GetProperty("blockingCodes").GetRawText().Should().Contain(code);
    }

    // ── Revocación, membresía, sucursal y configuración inválida ─────────────────────────────

    [Fact]
    public async Task Revocar_la_identidad_de_servicio_bloquea_la_ejecucion_de_inmediato()
    {
        (await SendAsync(FinancialServiceIdentityFixture.FinC, new FinancialContextProbe())).IsSuccess.Should().BeTrue();

        await using (var host = _f.AppWith(IntegrationTestSecurity.BaseSettings(_f.ZhTenant)))
        using (var scope = host.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
                .DeactivateAsync(_f.OperatorC, _f.GlobalAdmin)).Rejection.Should().BeNull();

        var revoked = await SendAsync(FinancialServiceIdentityFixture.FinC, new FinancialContextProbe());
        revoked.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        using var http = FinanceHttp(FinancialServiceIdentityFixture.FinC);
        var (status, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        status.Should().Be(HttpStatusCode.OK);
        var blocking = root.GetProperty("data").GetProperty("blockingCodes").GetRawText();
        blocking.Should().Contain("finance.operatorInactive").And.Contain("finance.operatorMembershipInactive");
    }

    [Fact]
    public async Task Sucursal_no_autorizada_es_indisponibilidad_y_bloquea_la_ejecucion()
    {
        var result = await SendAsync(FinancialServiceIdentityFixture.FinF, new FinancialContextProbe());
        result.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);

        using var http = FinanceHttp(FinancialServiceIdentityFixture.FinF);
        var (status, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        status.Should().Be(HttpStatusCode.OK);
        root.GetProperty("data").GetProperty("blockingCodes").GetRawText().Should().Contain("finance.operatorBranchNotAuthorized");
    }

    public static TheoryData<string, string> InvalidOperators => new()
    {
        { FinancialServiceIdentityFixture.FinHuman.ClientId, "operator_not_service_identity" },
        { FinancialServiceIdentityFixture.FinE.ClientId, "operator_membership_not_exclusive" },
    };

    [Theory]
    [MemberData(nameof(InvalidOperators))]
    public async Task Identidad_operativa_humana_o_no_exclusiva_es_configuracion_invalida(string clientId, string reason)
    {
        var client = new[] { FinancialServiceIdentityFixture.FinHuman, FinancialServiceIdentityFixture.FinE }
            .Single(c => c.ClientId == clientId);

        var result = await SendAsync(client, new FinancialContextProbe());
        result.Code.Should().Be(ApiResponseCodes.Integration.FinanceContextInvalid);

        using var http = FinanceHttp(client);
        var (status, root) = await GetJsonAsync(http, "/api/integration/v1/finance/context");
        status.Should().Be(HttpStatusCode.Conflict);
        root.GetRawText().Should().NotContain(reason);
        _f.Logs.AllText().Should().Contain($"finance_context_invalid:{reason}");
    }
}
