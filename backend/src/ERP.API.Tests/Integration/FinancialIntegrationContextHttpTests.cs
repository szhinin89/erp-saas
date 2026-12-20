using System.Net;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F5-A — PostgreSQL real: tenant protegido de ZH con su empresa facturadora (sucursal
/// matriz, establecimiento 001, punto físico 001-001 autorizado, caja asociada y caja inactiva con el mismo
/// punto), una segunda sucursal (caja y punto propios), una segunda empresa de ZH y un suscriptor con su
/// propia empresa, sucursal y caja. El host usa los servicios de contexto de PRODUCCIÓN
/// (<see cref="CurrentTenantService"/>/<see cref="CurrentCompanyService"/>) para que los encabezados y el
/// contexto acotado se ejerzan de verdad. Clientes técnicos: uno administrativo y varios financieros, uno
/// por cada contexto configurado a probar.
/// </summary>
public sealed class FinancialIntegrationContextFixture : IAsyncLifetime
{
    public const string FinanceClientId = "zh-finance";
    public const string FinanceSecret = "zhis_test-finance-secret-0123456789abcdefghijklmnopqrstu";
    public static readonly Guid FinanceActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f501");

    public static readonly (string ClientId, Guid ActorId) Reserved = ("zh-finance-reserved", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f502"));
    public static readonly (string ClientId, Guid ActorId) ForeignCompany = ("zh-finance-foreign-company", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f503"));
    public static readonly (string ClientId, Guid ActorId) ForeignBranch = ("zh-finance-foreign-branch", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f504"));
    public static readonly (string ClientId, Guid ActorId) RegisterOtherBranch = ("zh-finance-register-other-branch", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f505"));
    public static readonly (string ClientId, Guid ActorId) PointMismatch = ("zh-finance-point-mismatch", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f506"));
    public static readonly (string ClientId, Guid ActorId) InactiveRegister = ("zh-finance-inactive-register", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f507"));
    public static readonly (string ClientId, Guid ActorId) SubscriberTenant = ("zh-finance-subscriber", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f508"));
    public static readonly (string ClientId, Guid ActorId) Wildcard = ("zh-finance-wildcard", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f509"));
    public static readonly (string ClientId, Guid ActorId) TwoCompanies = ("zh-finance-two-companies", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000f50a"));

    private readonly PostgreSqlTestWebAppFactory _factory = new();
    private readonly Guid _seedActor = Guid.NewGuid();

    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public CapturingLoggerFactory Logs { get; } = new();

    public Guid ZhTenant { get; private set; }
    public Guid SubscriberTenantId { get; private set; }
    public Guid Issuer { get; private set; }
    public Guid ZhSecondCompany { get; private set; }
    public Guid SubscriberCompany { get; private set; }
    public Guid MainBranch { get; private set; }
    public Guid SecondBranch { get; private set; }
    public Guid ZhSecondCompanyBranch { get; private set; }
    public Guid SubscriberBranch { get; private set; }
    public Guid MainPoint { get; private set; }
    public Guid SecondPoint { get; private set; }
    public Guid MainRegister { get; private set; }
    public Guid InactiveMainRegister { get; private set; }
    public Guid SecondRegister { get; private set; }
    public Guid SubscriberRegister { get; private set; }
    public Guid SubscriberPoint { get; private set; }
    public Guid HumanUser { get; private set; }
    public Guid ServiceOperator { get; private set; }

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
            var zh = Tenant.Create("ZH Technologies", $"f5a-zh-{Guid.NewGuid():N}", _seedActor);
            var subscriber = Tenant.Create("F5-A suscriptor", $"f5a-s-{Guid.NewGuid():N}", _seedActor);
            db.Tenants.AddRange(zh, subscriber);
            await db.SaveChangesAsync();
            (ZhTenant, SubscriberTenantId) = (zh.Id, subscriber.Id);

            var issuer = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH emisora", createdBy: _seedActor);
            var zhSecond = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH segunda", createdBy: _seedActor);
            var subscriberCompany = Company.CreateManaged(subscriber.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Suscriptor", createdBy: _seedActor);
            db.Companies.AddRange(issuer, zhSecond, subscriberCompany);
            await db.SaveChangesAsync();
            (Issuer, ZhSecondCompany, SubscriberCompany) = (issuer.Id, zhSecond.Id, subscriberCompany.Id);

            var main = NewBranch(zh.Id, issuer.Id, "Matriz ZH", "ZH-M", true);
            var second = NewBranch(zh.Id, issuer.Id, "Norte ZH", "ZH-N", false);
            var zhSecondBranch = NewBranch(zh.Id, zhSecond.Id, "Matriz ZH2", "ZH2-M", true);
            var subscriberBranch = NewBranch(subscriber.Id, subscriberCompany.Id, "Matriz S", "S-M", true);
            db.Branches.AddRange(main, second, zhSecondBranch, subscriberBranch);
            await db.SaveChangesAsync();
            (MainBranch, SecondBranch, ZhSecondCompanyBranch, SubscriberBranch) =
                (main.Id, second.Id, zhSecondBranch.Id, subscriberBranch.Id);

            MainPoint = await AddPhysicalPointAsync(db, zh.Id, issuer.Id, main.Id, "001", "001");
            SecondPoint = await AddPhysicalPointAsync(db, zh.Id, issuer.Id, second.Id, "002", "001", isMain: false);
            SubscriberPoint = await AddPhysicalPointAsync(db, subscriber.Id, subscriberCompany.Id, subscriberBranch.Id, "001", "001");
            await PhysicalEmissionTestData.AuthorizeInvoicesAsync(db, zh.Id, issuer.Id, MainPoint, _seedActor);

            var mainRegister = CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-CAJA-1", "Caja facturación ZH", _seedActor, MainPoint);
            var inactiveRegister = CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-CAJA-2", "Caja inactiva ZH", _seedActor, MainPoint);
            var secondRegister = CashRegister.Create(zh.Id, issuer.Id, second.Id, "ZH-CAJA-N", "Caja Norte ZH", _seedActor, SecondPoint);
            var subscriberRegister = CashRegister.Create(subscriber.Id, subscriberCompany.Id, subscriberBranch.Id, "S-CAJA", "Caja suscriptor", _seedActor, SubscriberPoint);
            db.CashRegisters.AddRange(mainRegister, inactiveRegister, secondRegister, subscriberRegister);
            await db.SaveChangesAsync();
            inactiveRegister.Disable(_seedActor);
            await db.SaveChangesAsync();
            (MainRegister, InactiveMainRegister, SecondRegister, SubscriberRegister) =
                (mainRegister.Id, inactiveRegister.Id, secondRegister.Id, subscriberRegister.Id);

            var human = IdentityUser.Create($"f5a-{Guid.NewGuid():N}"[..14], "F5", "A", $"f5a-{Guid.NewGuid():N}@test.com", "TEST_PASSWORD_HASH", _seedActor);
            db.IdentityUsers.Add(human);
            await db.SaveChangesAsync();
            db.CompanyUserMemberships.Add(CompanyUserMembership.Create(issuer.Id, human.Id, "Admin", null, _seedActor));
            await db.SaveChangesAsync();
            HumanUser = human.Id;

            // ZH-PLATFORM-F5-B1 — identidad operativa de servicio (membresía User exclusiva + sucursal).
            var service = IdentityUser.CreateService($"svc-f5a-{Guid.NewGuid():N}"[..16], "Servicio", "F5-A", _seedActor);
            db.IdentityUsers.Add(service);
            var serviceMembership = CompanyUserMembership.Create(issuer.Id, service.Id, "User", null, _seedActor);
            db.CompanyUserMemberships.Add(serviceMembership);
            db.CompanyUserBranches.Add(CompanyUserBranch.Create(zh.Id, issuer.Id, serviceMembership.Id, main.Id, _seedActor));
            await db.SaveChangesAsync();
            ServiceOperator = service.Id;
        }

        App = AppWith(MainSettings(), captureLogs: true);
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _factory.DisposeAsync();
    }

    /// <summary>Configuración principal: ZH protegido, un cliente administrativo y los financieros.</summary>
    public Dictionary<string, string?> MainSettings(int financeCredentialVersion = 1)
    {
        var s = IntegrationTestSecurity.BaseSettings(ZhTenant);
        s["Integration:TokenRequestsPerIpPerMinute"] = "1000";
        s["Integration:TokenRequestsPerClientPerWindow"] = "1000";
        s["Integration:TokenFailuresPerClientAndIpPerWindow"] = "1000";
        IntegrationTestSecurity.AddClient(s, 0, IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
            IntegrationTestSecurity.AdminSecret, IntegrationScopes.Administrative, ["*"], ["*"]);

        var i = 1;
        Financial(s, i++, (FinanceClientId, FinanceActorId), IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, MainRegister, MainPoint,
            FinanceSecret, financeCredentialVersion);
        Financial(s, i++, Reserved, IntegrationScopes.Financial.Except([IntegrationScopes.FinanceContextRead]),
            ZhTenant, Issuer, MainBranch, MainRegister, MainPoint);
        Financial(s, i++, ForeignCompany, IntegrationScopes.Financial, ZhTenant, SubscriberCompany, SubscriberBranch, SubscriberRegister, SubscriberPoint);
        Financial(s, i++, ForeignBranch, IntegrationScopes.Financial, ZhTenant, Issuer, ZhSecondCompanyBranch, MainRegister, MainPoint);
        Financial(s, i++, RegisterOtherBranch, IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, SecondRegister, SecondPoint);
        Financial(s, i++, PointMismatch, IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, MainRegister, SecondPoint);
        Financial(s, i++, InactiveRegister, IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, InactiveMainRegister, MainPoint);
        // Configuraciones inválidas: el registro las descarta al cargar (nunca autentican).
        Financial(s, i++, SubscriberTenant, IntegrationScopes.Financial, SubscriberTenantId, SubscriberCompany, SubscriberBranch, SubscriberRegister, SubscriberPoint);
        Financial(s, i++, Wildcard, IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, MainRegister, MainPoint, companyScope: ["*"]);
        Financial(s, i++, TwoCompanies, IntegrationScopes.Financial, ZhTenant, Issuer, MainBranch, MainRegister, MainPoint,
            companyScope: [Issuer.ToString(), ZhSecondCompany.ToString()]);
        return s;
    }

    private void Financial(
        Dictionary<string, string?> s,
        int index,
        (string ClientId, Guid ActorId) client,
        IEnumerable<string> scopes,
        Guid tenant,
        Guid company,
        Guid branch,
        Guid register,
        Guid point,
        string? secret = null,
        int credentialVersion = 1,
        IReadOnlyList<string>? companyScope = null
    )
    {
        IntegrationTestSecurity.AddClient(s, index, client.ClientId, client.ActorId,
            secret ?? $"zhis_test-{client.ClientId}-0123456789abcdefghijklmnopqrstuvwxyz",
            scopes, [tenant.ToString()], companyScope ?? [company.ToString()],
            credentialVersion: credentialVersion, kind: "Financial");
        var p = $"Integration:Clients:{index}:Finance";
        s[$"{p}:BranchId"] = branch.ToString();
        s[$"{p}:CashRegisterId"] = register.ToString();
        s[$"{p}:EmissionPointId"] = point.ToString();
        s[$"{p}:OperatorUserId"] = ServiceOperator.ToString();
    }

    /// <summary>
    /// Host sobre la misma base con otra sección <c>Integration</c> (null = ausente) y los servicios de
    /// contexto de producción (la factoría de pruebas los sustituye por dobles mutables).
    /// </summary>
    public WebApplicationFactory<Program> AppWith(Dictionary<string, string?>? settings, bool captureLogs = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<ICurrentTenant, CurrentTenantService>();
                services.AddScoped<ICurrentCompany, CurrentCompanyService>();
                if (captureLogs)
                    services.AddSingleton<ILoggerFactory>(Logs);
            });
        });

    public IServiceScope CreateScope() => _factory.Services.CreateScope();

    /// <summary>Huella de todo lo que una consulta financiera no debe tocar.</summary>
    public async Task<string> SideEffectFingerprintAsync()
    {
        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var sequences = await db.DocumentSequences.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == ZhTenant)
            .OrderBy(x => x.Id)
            .Select(x => $"{x.Id}:{x.CurrentSeq}:{x.HasBeenUsed}:{x.UpdatedAt:O}")
            .ToListAsync();
        var registers = await db.CashRegisters.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == ZhTenant)
            .OrderBy(x => x.Id)
            .Select(x => $"{x.Id}:{x.IsActive}:{x.EmissionPointId}:{x.UpdatedAt:O}")
            .ToListAsync();
        var sessions = await db.CashSessions.IgnoreQueryFilters().CountAsync(x => x.TenantId == ZhTenant);
        var journal = await db.JournalEntries.IgnoreQueryFilters().CountAsync(x => x.TenantId == ZhTenant);
        var invoices = await db.SalesInvoices.IgnoreQueryFilters().CountAsync(x => x.TenantId == ZhTenant);
        var companies = await db.Companies.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == ZhTenant)
            .OrderBy(x => x.Id)
            .Select(x => $"{x.Id}:{x.IsActive}:{x.OperationalStatus}:{x.UpdatedAt:O}")
            .ToListAsync();
        return string.Join('|', [.. sequences, .. registers, $"s{sessions}", $"j{journal}", $"i{invoices}", .. companies]);
    }

    private async Task<Guid> AddPhysicalPointAsync(
        ErpDbContext db,
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        string establishmentCode,
        string pointCode,
        bool isMain = true
    )
    {
        var establishment = Establishment.Create(tenantId, branchId, companyId, establishmentCode, "Establecimiento",
            "Av. Principal 123", null, isMain, _seedActor);
        db.Establishments.Add(establishment);
        await db.SaveChangesAsync();
        var point = EmissionPoint.Create(tenantId, companyId, establishment.Id, pointCode, null, EmissionType.Physical, true, _seedActor);
        db.EmissionPoints.Add(point);
        await db.SaveChangesAsync();
        return point.Id;
    }

    private Branch NewBranch(Guid tenantId, Guid companyId, string name, string code, bool isMainBranch) =>
        Branch.Create(
            tenantId, name, "Av. Principal 123", code,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            isMainBranch: isMainBranch, _seedActor, companyId: companyId
        );
}

/// <summary>
/// ZH-PLATFORM-F5-A — frontera de seguridad financiera: <c>GET /api/integration/v1/finance/context</c>
/// con HTTP, JWT y PostgreSQL reales. Identidad Financial sobre la empresa facturadora de ZH; rechazo de
/// identidad administrativa, token humano, credencial revocada, scopes insuficientes, configuraciones con
/// comodín/múltiples empresas/tenant no protegido, contextos incoherentes con la persistencia; encabezados
/// de contexto sin efecto; consulta sin efectos; ERP ordinario y Standalone sin cambios.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class FinancialIntegrationContextHttpTests : IClassFixture<FinancialIntegrationContextFixture>
{
    private const string Route = "/api/integration/v1/finance/context";
    private readonly FinancialIntegrationContextFixture _f;

    public FinancialIntegrationContextHttpTests(FinancialIntegrationContextFixture f) => _f = f;

    private HttpClient Client(string? bearer, WebApplicationFactory<Program>? app = null) =>
        IntegrationTestSecurity.HttpsClient(app ?? _f.App, bearer);

    private static string FinanceToken(IEnumerable<string>? scopes = null, int cver = 1) =>
        IntegrationTestSecurity.CreateToken(
            FinancialIntegrationContextFixture.FinanceClientId,
            FinancialIntegrationContextFixture.FinanceActorId,
            scopes ?? IntegrationScopes.Financial,
            cver);

    private static string TokenFor((string ClientId, Guid ActorId) client, IEnumerable<string>? scopes = null) =>
        IntegrationTestSecurity.CreateToken(client.ClientId, client.ActorId, scopes ?? IntegrationScopes.Financial);

    private static Task<(HttpStatusCode Status, string? Code, JsonElement Root)> GetContextAsync(
        HttpClient client,
        Action<HttpRequestMessage>? configure = null
    ) => SendAsync(client, Route, configure);

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> SendAsync(
        HttpClient client,
        string path,
        Action<HttpRequestMessage>? configure = null
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        configure?.Invoke(request);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var root = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) ? c.GetString() : null;
        return (response.StatusCode, code, root);
    }

    private static JsonElement Data(JsonElement root) => root.GetProperty("data");

    private static List<string> Codes(JsonElement data, string name) =>
        data.GetProperty(name).EnumerateArray().Select(e => e.GetString()!).ToList();

    // ── Identidad financiera válida ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Identidad_financiera_valida_obtiene_el_contexto_de_la_empresa_facturadora_autorizada()
    {
        using var client = Client(FinanceToken());

        var (status, _, root) = await GetContextAsync(client);

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = Data(root);
        data.GetProperty("tenantId").GetGuid().Should().Be(_f.ZhTenant);
        data.GetProperty("companyId").GetGuid().Should().Be(_f.Issuer);
        data.GetProperty("branchId").GetGuid().Should().Be(_f.MainBranch);
        data.GetProperty("cashRegisterId").GetGuid().Should().Be(_f.MainRegister);
        data.GetProperty("emissionPointId").GetGuid().Should().Be(_f.MainPoint);
        data.GetProperty("companyLegalName").GetString().Should().Be("ZH emisora");
        data.GetProperty("establishmentCode").GetString().Should().Be("001");
        data.GetProperty("emissionPointCode").GetString().Should().Be("001");
        data.GetProperty("emissionType").GetString().Should().Be(nameof(EmissionType.Physical));
        data.GetProperty("checkedAtUtc").GetString().Should().EndWith("Z");
        // ZH-PLATFORM-F5-B1 — identidad operativa configurada y caja dedicada sin sesión.
        data.GetProperty("operatorUserId").GetGuid().Should().Be(_f.ServiceOperator);
        data.GetProperty("dedicatedCashSession").GetString().Should().Be("None");

        // Precondiciones: disponibilidad coherente con los códigos que la bloquean; la caja configurada
        // tiene punto activo autorizado, así que ningún código propio de caja/punto la bloquea.
        var availability = data.GetProperty("availability").GetString();
        var blocking = Codes(data, "blockingCodes");
        availability.Should().Be(blocking.Count == 0 ? "Available" : "Unavailable");
        blocking.Should().NotContain(["finance.cashRegisterInactive", "finance.emissionPointInactive",
            "finance.branchInactive", "finance.companyInactive", "finance.tenantInactive"]);

        _f.Logs.AllText().Should().Contain(
            $"integration.operation.completed operation=finance.context.read client_id={FinancialIntegrationContextFixture.FinanceClientId}");
    }

    [Fact]
    public async Task Token_emitido_por_credenciales_de_la_identidad_financiera_consulta_el_contexto()
    {
        using var anonymous = Client(null);
        var (tokenStatus, _, tokenRoot) = await IntegrationSecurityFixture.SendAsync(anonymous, HttpMethod.Post,
            "/api/integration/v1/token",
            new { clientId = FinancialIntegrationContextFixture.FinanceClientId, clientSecret = FinancialIntegrationContextFixture.FinanceSecret });
        tokenStatus.Should().Be(HttpStatusCode.OK, tokenRoot.ToString());
        var token = Data(tokenRoot).GetProperty("accessToken").GetString();

        using var client = Client(token);
        (await GetContextAsync(client)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Los_encabezados_de_contexto_no_alteran_el_contexto_facturador()
    {
        using var client = Client(FinanceToken());
        var (_, _, plain) = await GetContextAsync(client);

        var (status, _, withHeaders) = await GetContextAsync(client, r =>
        {
            r.Headers.Add("X-Company-Id", _f.SubscriberCompany.ToString());
            r.Headers.Add("X-Branch-Id", _f.SubscriberBranch.ToString());
            r.Headers.Add("X-Tenant-Id", _f.SubscriberTenantId.ToString());
        });

        status.Should().Be(HttpStatusCode.OK, withHeaders.ToString());
        static string WithoutInstant(JsonElement root)
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(root.GetProperty("data").GetRawText())!;
            data.Remove("checkedAtUtc");
            return JsonSerializer.Serialize(data);
        }
        WithoutInstant(withHeaders).Should().Be(WithoutInstant(plain));
        Data(withHeaders).GetProperty("companyId").GetGuid().Should().Be(_f.Issuer);
    }

    [Fact]
    public async Task La_consulta_no_tiene_efectos_financieros_ni_operativos()
    {
        var before = await _f.SideEffectFingerprintAsync();

        using var client = Client(FinanceToken());
        for (var i = 0; i < 3; i++)
            (await GetContextAsync(client)).Status.Should().Be(HttpStatusCode.OK);
        using var inactive = Client(TokenFor(FinancialIntegrationContextFixture.InactiveRegister));
        (await GetContextAsync(inactive)).Status.Should().Be(HttpStatusCode.OK);

        (await _f.SideEffectFingerprintAsync()).Should().Be(before,
            "sin sesiones de caja, secuenciales, asientos, facturas ni cambios de estado");
    }

    // ── Rechazos de identidad, credencial y scope ─────────────────────────────────────────────

    [Fact]
    public async Task Identidad_administrativa_se_rechaza_aunque_su_token_traiga_scopes_financieros()
    {
        using var admin = Client(IntegrationTestSecurity.AdminToken());
        (await GetContextAsync(admin)).Status.Should().Be(HttpStatusCode.Forbidden);

        using var forged = Client(IntegrationTestSecurity.AdminToken(
            [.. IntegrationScopes.Administrative, .. IntegrationScopes.Financial]));
        (await GetContextAsync(forged)).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.Logs.AllText().Should().Contain(
            $"integration.finance.identity_denied client_id={IntegrationTestSecurity.AdminClientId}");
    }

    [Fact]
    public async Task Token_humano_se_rechaza_aunque_traiga_claims_de_integracion()
    {
        var human = TestJwtFactory.CreateSessionJwt(
            _f.ZhTenant,
            _f.HumanUser,
            _f.Issuer,
            extraClaims:
            [
                new("client_id", FinancialIntegrationContextFixture.FinanceClientId),
                new("scp", IntegrationScopes.FinanceContextRead),
                new("cver", "1"),
            ]);
        using var client = Client(human);

        (await GetContextAsync(client)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Credencial_revocada_se_rechaza_en_la_siguiente_peticion()
    {
        await using var rotated = _f.AppWith(_f.MainSettings(financeCredentialVersion: 2));
        using var oldToken = Client(FinanceToken(cver: 1), rotated);
        (await GetContextAsync(oldToken)).Status.Should().Be(HttpStatusCode.Unauthorized);

        using var newToken = Client(FinanceToken(cver: 2), rotated);
        (await GetContextAsync(newToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Scopes_insuficientes_se_rechazan()
    {
        // Configuración con los cuatro scopes reservados, sin context.read.
        using var reserved = Client(TokenFor(FinancialIntegrationContextFixture.Reserved));
        (await GetContextAsync(reserved)).Status.Should().Be(HttpStatusCode.Forbidden);

        // Configuración completa, token sin context.read.
        using var withoutRead = Client(FinanceToken(
            IntegrationScopes.Financial.Except([IntegrationScopes.FinanceContextRead])));
        (await GetContextAsync(withoutRead)).Status.Should().Be(HttpStatusCode.Forbidden);

        _f.Logs.AllText().Should().Contain(
            $"required_scope={IntegrationScopes.FinanceContextRead}");
    }

    [Fact]
    public async Task Configuraciones_con_comodin_multiples_empresas_o_tenant_no_protegido_nunca_autentican()
    {
        using var anonymous = Client(null);
        foreach (var invalid in new[]
                 {
                     FinancialIntegrationContextFixture.SubscriberTenant,
                     FinancialIntegrationContextFixture.Wildcard,
                     FinancialIntegrationContextFixture.TwoCompanies,
                 })
        {
            var (tokenStatus, tokenCode, _) = await IntegrationSecurityFixture.SendAsync(anonymous, HttpMethod.Post,
                "/api/integration/v1/token",
                new { clientId = invalid.ClientId, clientSecret = $"zhis_test-{invalid.ClientId}-0123456789abcdefghijklmnopqrstuvwxyz" });
            tokenStatus.Should().Be(HttpStatusCode.Unauthorized, invalid.ClientId);
            tokenCode.Should().Be(ApiResponseCodes.Integration.InvalidClient);

            using var forged = Client(TokenFor(invalid));
            (await GetContextAsync(forged)).Status.Should().Be(HttpStatusCode.Unauthorized, invalid.ClientId);
        }
    }

    [Fact]
    public async Task Integracion_ausente_o_deshabilitada_rechaza_la_frontera_financiera()
    {
        await using var absent = _f.AppWith(null);
        using var client = Client(FinanceToken(), absent);
        (await GetContextAsync(client)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HTTP_se_rechaza_antes_de_autenticar()
    {
        using var http = _f.App.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false,
        });
        http.DefaultRequestHeaders.Authorization = new("Bearer", FinanceToken());

        var (status, code, _) = await GetContextAsync(http);

        status.Should().Be(HttpStatusCode.Forbidden);
        code.Should().Be(ApiResponseCodes.Integration.HttpsRequired);
    }

    // ── Contexto incoherente con la persistencia (configuración inválida) ─────────────────────

    public static TheoryData<string, string> InvalidContexts => new()
    {
        { FinancialIntegrationContextFixture.ForeignCompany.ClientId, "company_not_in_tenant" },
        { FinancialIntegrationContextFixture.ForeignBranch.ClientId, "branch_not_in_company" },
        { FinancialIntegrationContextFixture.RegisterOtherBranch.ClientId, "cash_register_not_in_branch" },
        { FinancialIntegrationContextFixture.PointMismatch.ClientId, "emission_point_not_associated_to_cash_register" },
    };

    [Theory]
    [MemberData(nameof(InvalidContexts))]
    public async Task Contexto_configurado_incoherente_responde_409_uniforme_sin_revelar_el_motivo(string clientId, string reason)
    {
        var client = new[]
        {
            FinancialIntegrationContextFixture.ForeignCompany,
            FinancialIntegrationContextFixture.ForeignBranch,
            FinancialIntegrationContextFixture.RegisterOtherBranch,
            FinancialIntegrationContextFixture.PointMismatch,
        }.Single(c => c.ClientId == clientId);
        using var http = Client(TokenFor(client));

        var (status, code, root) = await GetContextAsync(http);

        status.Should().Be(HttpStatusCode.Conflict, root.ToString());
        code.Should().Be(ApiResponseCodes.Integration.FinanceContextInvalid);
        var body = root.GetRawText();
        body.Should().NotContain(reason);
        body.Should().NotContain(_f.SubscriberCompany.ToString());
        body.Should().NotContain(_f.SubscriberTenantId.ToString());
        _f.Logs.AllText().Should().Contain($"client_id={clientId}").And.Contain($"finance_context_invalid:{reason}");
    }

    // ── Indisponibilidad operativa (contexto coherente) ───────────────────────────────────────

    [Fact]
    public async Task Caja_inactiva_es_indisponibilidad_operativa_y_no_configuracion_invalida()
    {
        using var client = Client(TokenFor(FinancialIntegrationContextFixture.InactiveRegister));

        var (status, _, root) = await GetContextAsync(client);

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = Data(root);
        data.GetProperty("availability").GetString().Should().Be("Unavailable");
        Codes(data, "blockingCodes").Should().Contain("finance.cashRegisterInactive");
        data.GetProperty("cashRegisterId").GetGuid().Should().Be(_f.InactiveMainRegister);
    }

    // ── El ERP ordinario no acepta la identidad financiera ────────────────────────────────────

    [Fact]
    public async Task Identidad_financiera_no_autentica_en_el_ERP_ordinario_ni_en_la_integracion_administrativa()
    {
        using var client = Client(FinanceToken());

        (await SendAsync(client, "/api/v1/companies/operational-readiness", r =>
        {
            r.Headers.Add("X-Company-Id", _f.Issuer.ToString());
            r.Headers.Add("X-Branch-Id", _f.MainBranch.ToString());
        })).Status.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var path in new[] { "/api/v1/companies/current", "/api/v1/admin-core/companies", "/api/v1/auth/my-companies" })
            (await SendAsync(client, path)).Status.Should().Be(HttpStatusCode.Unauthorized, path);

        (await SendAsync(client, "/api/integration/v1/catalog")).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(client, $"/api/integration/v1/companies/{_f.Issuer}/status")).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(client, $"/api/integration/v1/tenants/{_f.ZhTenant}/status")).Status.Should().Be(HttpStatusCode.Forbidden);
    }
}
