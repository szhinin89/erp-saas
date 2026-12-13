using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using ERP.API.Tests.Support;
using ERP.Application.Modules.Integration.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using static ERP.API.Tests.Integration.IntegrationSecurityFixture;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — frontera segura ERP ↔ Platform con HTTP, JWT y PostgreSQL reales: emisión de tokens
/// técnicos, separación de esquemas humano/técnico, un scope por operación, aislamiento tenant/empresa
/// contra la pertenencia real, reglas del creador (D2), HTTPS, revocación, rotación, configuración
/// ausente o inválida y auditoría sin secretos.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class IntegrationSecurityHttpTests : IClassFixture<IntegrationSecurityFixture>
{
    private const string Base = "/api/integration/v1";
    private readonly IntegrationSecurityFixture _f;

    public IntegrationSecurityHttpTests(IntegrationSecurityFixture f) => _f = f;

    private HttpClient Client(string? bearer) => IntegrationTestSecurity.HttpsClient(_f.App, bearer);

    private static string AdminToken(params string[] scopes) =>
        IntegrationTestSecurity.AdminToken(scopes.Length == 0 ? IntegrationScopes.Administrative : scopes);

    private static string Token(string clientId, Guid actorId, IEnumerable<string>? scopes = null, int cver = 1) =>
        IntegrationTestSecurity.CreateToken(clientId, actorId, scopes ?? IntegrationScopes.Administrative, cver);

    private object CompanyBody(Guid? tenantId = null, Guid? creator = null, string role = "Admin") =>
        new
        {
            tenantId = tenantId ?? _f.TenantA,
            taxId = CompanyIdentityUpdateFixture.ValidRuc(),
            legalName = "Empresa F2",
            mainAddress = "Av. Principal 123",
            createdByUserId = creator ?? _f.MemberA,
            creatorRole = role,
        };

    /// <summary>Las operaciones (F2, derechos comerciales F3, consumo F4-A y aprovisionamiento F4-B): método, ruta, scope exigido y cuerpo.</summary>
    private IEnumerable<(HttpMethod Method, string Path, string Scope, object? Body)> Operations()
    {
        yield return (HttpMethod.Get, $"{Base}/catalog", IntegrationScopes.CatalogRead, null);
        yield return (HttpMethod.Post, $"{Base}/tenants", IntegrationScopes.TenantsCreate,
            new { name = "x", slug = $"f2-{Guid.NewGuid():N}" });
        yield return (HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/status", IntegrationScopes.TenantsRead, null);
        yield return (HttpMethod.Put, $"{Base}/tenants/{_f.TenantA}/activate", IntegrationScopes.TenantsActivate, null);
        yield return (HttpMethod.Put, $"{Base}/tenants/{_f.TenantA}/suspend", IntegrationScopes.TenantsSuspend, null);
        yield return (HttpMethod.Post, $"{Base}/companies", IntegrationScopes.CompaniesCreate, CompanyBody());
        yield return (HttpMethod.Get, $"{Base}/companies/{_f.CompanyA}/status", IntegrationScopes.CompaniesRead, null);
        yield return (HttpMethod.Put, $"{Base}/companies/{_f.CompanyA}/activate", IntegrationScopes.CompaniesActivate, null);
        yield return (HttpMethod.Put, $"{Base}/companies/{_f.CompanyA}/suspend", IntegrationScopes.CompaniesSuspend, null);
        yield return (HttpMethod.Put, $"{Base}/tenants/{_f.TenantA}/entitlements", IntegrationScopes.EntitlementsWrite,
            new { version = 1, catalogContractVersion = "1.0", catalogFingerprint = "sha256:" + new string('a', 64),
                commercialStatus = "active", capabilities = Array.Empty<string>(),
                issuedAtUtc = DateTime.UtcNow, expiresAtUtc = DateTime.UtcNow.AddHours(48),
                limits = new { companies = "unlimited", users = "unlimited", branches = "unlimited", warehouses = "unlimited" } });
        yield return (HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/entitlements", IntegrationScopes.EntitlementsRead, null);
        yield return (HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/usage", IntegrationScopes.UsageRead, null);
        // ZH-PLATFORM-F4-B — aprovisionamiento automatizado.
        var provisioningId = Guid.NewGuid();
        yield return (HttpMethod.Post, $"{Base}/provisioning", IntegrationScopes.ProvisioningCreate, new { idempotencyKey = Guid.NewGuid() });
        yield return (HttpMethod.Get, $"{Base}/provisioning/{provisioningId}", IntegrationScopes.ProvisioningRead, null);
        yield return (HttpMethod.Post, $"{Base}/provisioning/{provisioningId}/invitation", IntegrationScopes.ProvisioningInvite, null);
        yield return (HttpMethod.Post, $"{Base}/provisioning/{provisioningId}/activate", IntegrationScopes.ProvisioningActivate, null);
    }

    // ── Guardrail de la frontera ──────────────────────────────────────────────────────────────

    [Fact]
    public void Cada_operacion_de_integracion_declara_su_scope_y_la_politica_general_nunca_basta()
    {
        var endpoints = _f.App.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/integration/", StringComparison.Ordinal))
            .ToList();

        var scoped = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var route = endpoint.RoutePattern.RawText!.TrimStart('/');
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToList();
            if (route == "api/integration/v1/token")
            {
                endpoint.Metadata.GetMetadata<IAllowAnonymous>().Should().NotBeNull("emisión con credenciales");
                continue;
            }

            policies.Should().Contain("IntegrationApi", route);
            var scopePolicies = policies.Where(p => p?.StartsWith("integration-scope:", StringComparison.Ordinal) == true).ToList();
            scopePolicies.Should().ContainSingle($"{route} exige exactamente un scope");
            policies.Should().OnlyContain(p => p == "IntegrationApi" || scopePolicies.Contains(p), route);
            scoped.Add(scopePolicies[0]!["integration-scope:".Length..]);
        }

        // ZH-PLATFORM-F5-A/B2/C: + contexto financiero, facturas y cobros: un endpoint por scope financiero.
        scoped.Should().BeEquivalentTo(
            [.. IntegrationScopes.Administrative, .. IntegrationScopes.FinancialWithOperation],
            "una operación por scope, todos distintos");
        scoped.Intersect(IntegrationScopes.Financial.Except(IntegrationScopes.FinancialWithOperation)).Should().BeEmpty();
    }

    // ── Emisión ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Token_emitido_por_credenciales_da_acceso_al_catalogo_de_F1()
    {
        using var anonymous = Client(null);
        using var response = await anonymous.PostAsJsonAsync(
            $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
        var text = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var data = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("data");
        data.GetProperty("tokenType").GetString().Should().Be("Bearer");
        data.GetProperty("expiresIn").GetInt32().Should().Be(600);
        data.GetProperty("scopes").GetArrayLength().Should().Be(IntegrationScopes.Administrative.Count);
        text.Should().NotContain(IntegrationTestSecurity.AdminSecret);

        using var client = Client(data.GetProperty("accessToken").GetString());
        var catalog = await SendAsync(client, HttpMethod.Get, $"{Base}/catalog");
        catalog.Status.Should().Be(HttpStatusCode.OK);
        catalog.Root.GetProperty("data").GetProperty("contractVersion").GetString().Should().Be("1.0");
    }

    [Theory]
    [InlineData(IntegrationTestSecurity.AdminClientId, "zhis_wrong")]
    [InlineData("zh-platform-unknown", IntegrationTestSecurity.AdminSecret)]
    [InlineData(DisabledClientId, DisabledSecret)]
    [InlineData("", "")]
    public async Task Credenciales_rechazadas_responden_401_identico(string clientId, string secret)
    {
        using var client = Client(null);
        var result = await SendAsync(client, HttpMethod.Post, $"{Base}/token", new { clientId, clientSecret = secret });

        result.Status.Should().Be(HttpStatusCode.Unauthorized);
        result.Code.Should().Be("INTEGRATION_INVALID_CLIENT");
        result.Root.GetProperty("data").GetProperty("errors")[0].GetString()
            .Should().Be("Credenciales de integración no válidas.");
    }

    [Fact]
    public async Task Limite_por_IP_del_endpoint_de_token_responde_429()
    {
        var settings = _f.MainSettings();
        settings["Integration:TokenRequestsPerIpPerMinute"] = "3";
        await using var app = _f.AppWith(settings);
        using var client = IntegrationTestSecurity.HttpsClient(app);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            statuses.Add((await SendAsync(client, HttpMethod.Post, $"{Base}/token",
                new { clientId = "zh-platform-unknown", clientSecret = "x" })).Status);

        statuses.Take(3).Should().OnlyContain(s => s == HttpStatusCode.Unauthorized);
        statuses.Skip(3).Should().OnlyContain(s => s == HttpStatusCode.TooManyRequests);
    }

    // ── Transporte ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task HTTP_se_rechaza_antes_de_procesar_credenciales_aunque_un_proxy_no_confiable_diga_https()
    {
        using var http = _f.App.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false,
        });
        http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        http.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        var token = await SendAsync(http, HttpMethod.Post, $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
        http.DefaultRequestHeaders.Authorization = new("Bearer", AdminToken());
        var catalog = await SendAsync(http, HttpMethod.Get, $"{Base}/catalog");

        foreach (var result in new[] { token, catalog })
        {
            result.Status.Should().Be(HttpStatusCode.Forbidden, "sin redirección ni procesamiento");
            result.Code.Should().Be("INTEGRATION_HTTPS_REQUIRED");
            result.Root.TryGetProperty("data", out var data).Should().BeTrue();
            data.ToString().Should().NotContain("accessToken");
        }
        _f.Logs.AllText().Should().Contain("integration.transport.rejected reason=https_required");
    }

    // ── Separación de esquemas ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Token_humano_se_rechaza_en_todas_las_operaciones_aunque_traiga_claims_de_integracion()
    {
        var human = TestJwtFactory.CreateSessionJwt(
            Guid.Empty,
            _f.GlobalAdmin,
            role: "Admin",
            extraClaims:
            [
                new Claim("integration_api", "true"),
                new Claim("client_id", IntegrationTestSecurity.AdminClientId),
                new Claim("cver", "1"),
                new Claim("scp", IntegrationScopes.TenantsRead),
            ]
        );
        using var client = Client(human);

        foreach (var (method, path, _, body) in Operations())
            (await SendAsync(client, method, path, body)).Status
                .Should().Be(HttpStatusCode.Unauthorized, $"{method} {path}");
    }

    [Fact]
    public async Task Token_tecnico_se_rechaza_en_la_API_funcional_ordinaria_y_en_admin_core()
    {
        using var client = Client(AdminToken());

        foreach (var path in new[] { "/api/v1/companies/current", "/api/v1/admin-core/companies", "/api/v1/auth/my-companies" })
            (await SendAsync(client, HttpMethod.Get, path)).Status
                .Should().Be(HttpStatusCode.Unauthorized, path);
    }

    [Fact]
    public async Task Firma_emisor_audiencia_y_vigencia_se_validan_estrictamente()
    {
        var scopes = new[] { IntegrationScopes.CatalogRead };
        var cases = new Dictionary<string, string>
        {
            ["clave ajena"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId, scopes,
                key: IntegrationTestSecurity.ForeignKeyBytes),
            ["clave humana"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId, scopes,
                key: System.Text.Encoding.UTF8.GetBytes(IntegrationTestConstants.JwtSecretKey)),
            ["emisor humano"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId, scopes,
                issuer: "ZHTechnologies"),
            ["audiencia humana"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId, scopes,
                audience: "ERPUsers"),
            ["vencido"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId, scopes,
                expiresUtc: DateTime.UtcNow.AddMinutes(-2)),
            ["actor ajeno"] = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, Guid.NewGuid(), scopes),
            ["sin firma"] = UnsignedToken(),
        };

        foreach (var (name, token) in cases)
        {
            using var client = Client(token);
            (await SendAsync(client, HttpMethod.Get, $"{Base}/catalog")).Status
                .Should().Be(HttpStatusCode.Unauthorized, name);
        }
        _f.Logs.AllText().Should().Contain("integration.auth.rejected");
    }

    private static string UnsignedToken()
    {
        static string B64(string json) =>
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var exp = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        return B64("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "."
            + B64($"{{\"sub\":\"{IntegrationTestSecurity.AdminActorId}\",\"client_id\":\"{IntegrationTestSecurity.AdminClientId}\",\"cver\":\"1\",\"scp\":\"integration.catalog.read\",\"iss\":\"zh-erp-integration\",\"aud\":\"zh-erp-integration-api\",\"exp\":{exp}}}")
            + ".";
    }

    // ── Scopes ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cada_operacion_exige_su_propio_scope()
    {
        foreach (var (method, path, scope, body) in Operations())
        {
            var allButRequired = IntegrationScopes.Administrative.Where(s => s != scope).ToArray();
            using var client = Client(AdminToken(allButRequired));
            (await SendAsync(client, method, path, body)).Status
                .Should().Be(HttpStatusCode.Forbidden, $"{method} {path} sin {scope}");
        }
        _f.Logs.AllText().Should().Contain("integration.scope.denied client_id=zh-platform-admin");
    }

    [Fact]
    public async Task Lectura_no_autoriza_escrituras_y_crear_no_autoriza_activar_ni_suspender()
    {
        using var reader = Client(Token(ReaderClientId, ReaderActorId, ReadScopes));
        (await SendAsync(reader, HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/status")).Status.Should().Be(HttpStatusCode.OK);
        (await SendAsync(reader, HttpMethod.Get, $"{Base}/companies/{_f.CompanyA}/status")).Status.Should().Be(HttpStatusCode.OK);
        foreach (var (method, path, scope, body) in Operations().Where(o => !ReadScopes.Contains(o.Scope)))
            (await SendAsync(reader, method, path, body)).Status.Should().Be(HttpStatusCode.Forbidden, scope);

        using var creator = Client(AdminToken(IntegrationScopes.TenantsCreate, IntegrationScopes.CompaniesCreate));
        foreach (var (method, path, scope, body) in Operations().Where(o =>
                     o.Scope is not IntegrationScopes.TenantsCreate and not IntegrationScopes.CompaniesCreate))
            (await SendAsync(creator, method, path, body)).Status.Should().Be(HttpStatusCode.Forbidden, scope);
    }

    [Fact]
    public async Task Scope_en_el_token_que_la_configuracion_no_concede_se_rechaza()
    {
        // El lector solo tiene lecturas configuradas: un token que diga tener activate no sirve.
        using var client = Client(Token(ReaderClientId, ReaderActorId,
            [.. ReadScopes, IntegrationScopes.TenantsActivate]));
        (await SendAsync(client, HttpMethod.Put, $"{Base}/tenants/{_f.TenantA}/activate")).Status
            .Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Nueve operaciones autorizadas y actor técnico ─────────────────────────────────────────

    [Fact]
    public async Task Las_nueve_operaciones_funcionan_con_identidad_tecnica_autorizada_y_registran_el_actor()
    {
        using var client = Client(AdminToken());
        var actor = IntegrationTestSecurity.AdminActorId;

        (await SendAsync(client, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.OK);

        var created = await SendAsync(client, HttpMethod.Post, $"{Base}/tenants",
            new { name = "Cliente F2", slug = $"f2-new-{Guid.NewGuid():N}" });
        created.Status.Should().Be(HttpStatusCode.Created, created.Root.ToString());
        var tenantId = created.Root.GetProperty("data").GetProperty("id").GetGuid();
        (await _f.ReadTenantAsync(tenantId)).CreatedBy.Should().Be(actor);

        (await SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{tenantId}/status")).Status.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Put, $"{Base}/tenants/{tenantId}/suspend")).Status.Should().Be(HttpStatusCode.OK);
        (await _f.ReadTenantAsync(tenantId)).IsActive.Should().BeFalse();
        (await SendAsync(client, HttpMethod.Put, $"{Base}/tenants/{tenantId}/activate")).Status.Should().Be(HttpStatusCode.OK);
        var tenant = await _f.ReadTenantAsync(tenantId);
        tenant.IsActive.Should().BeTrue();
        tenant.UpdatedBy.Should().Be(actor);

        var company = await SendAsync(client, HttpMethod.Post, $"{Base}/companies", CompanyBody());
        company.Status.Should().Be(HttpStatusCode.Created, company.Root.ToString());
        var companyId = company.Root.GetProperty("data").GetProperty("id").GetGuid();

        (await SendAsync(client, HttpMethod.Get, $"{Base}/companies/{companyId}/status")).Status.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Put, $"{Base}/companies/{companyId}/suspend")).Status.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Put, $"{Base}/companies/{companyId}/activate")).Status.Should().Be(HttpStatusCode.OK);
        (await _f.ReadCompanyAsync(companyId)).UpdatedBy.Should().Be(actor);

        var logs = _f.Logs.AllText();
        logs.Should().Contain($"integration.operation.completed operation=tenants.create client_id=zh-platform-admin actor_id={actor} tenant_id={tenantId}");
        logs.Should().Contain($"operation=companies.create client_id=zh-platform-admin actor_id={actor} tenant_id={_f.TenantA} company_id={companyId} result=success");
    }

    // ── Aislamiento tenant/empresa ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Tenant_y_empresa_fuera_del_ambito_responden_404_sin_modificar_nada()
    {
        using var restricted = Client(Token(RestrictedClientId, RestrictedActorId));
        var beforeB = await _f.ReadTenantAsync(_f.TenantB);
        var beforeCompanyB = await _f.ReadCompanyAsync(_f.CompanyB);
        var beforeA2 = await _f.ReadCompanyAsync(_f.CompanyA2);

        (await SendAsync(restricted, HttpMethod.Get, $"{Base}/tenants/{_f.TenantB}/status")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(restricted, HttpMethod.Put, $"{Base}/tenants/{_f.TenantB}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(restricted, HttpMethod.Put, $"{Base}/companies/{_f.CompanyB}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        // Empresa del tenant en ámbito pero fuera de la lista de empresas.
        (await SendAsync(restricted, HttpMethod.Put, $"{Base}/companies/{_f.CompanyA2}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        // Inexistente: misma respuesta que fuera de ámbito.
        var missing = await SendAsync(restricted, HttpMethod.Get, $"{Base}/companies/{Guid.NewGuid()}/status");
        var foreign = await SendAsync(restricted, HttpMethod.Get, $"{Base}/companies/{_f.CompanyB}/status");
        missing.Status.Should().Be(HttpStatusCode.NotFound);
        foreign.Root.GetProperty("data").ToString().Should().Be(missing.Root.GetProperty("data").ToString());

        // Dentro del ámbito sí opera.
        (await SendAsync(restricted, HttpMethod.Get, $"{Base}/companies/{_f.CompanyA}/status")).Status.Should().Be(HttpStatusCode.OK);

        (await _f.ReadTenantAsync(_f.TenantB)).IsActive.Should().Be(beforeB.IsActive);
        (await _f.ReadCompanyAsync(_f.CompanyB)).OperationalStatus.Should().Be(beforeCompanyB.OperationalStatus);
        (await _f.ReadCompanyAsync(_f.CompanyA2)).OperationalStatus.Should().Be(beforeA2.OperationalStatus);
        _f.Logs.AllText().Should().Contain($"client_id={RestrictedClientId}").And.Contain("reason=out_of_scope");
    }

    [Fact]
    public async Task Cliente_restringido_no_crea_tenants_ni_empresas()
    {
        using var restricted = Client(Token(RestrictedClientId, RestrictedActorId));
        var before = await _f.CompaniesOfAsync(_f.TenantA);

        (await SendAsync(restricted, HttpMethod.Post, $"{Base}/tenants",
            new { name = "x", slug = $"f2-r-{Guid.NewGuid():N}" })).Status.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(restricted, HttpMethod.Post, $"{Base}/companies", CompanyBody())).Status
            .Should().Be(HttpStatusCode.NotFound, "una lista cerrada de empresas no admite altas");

        (await _f.CompaniesOfAsync(_f.TenantA)).Should().Be(before);
    }

    [Fact]
    public async Task Tenant_y_empresa_propios_de_ZH_estan_protegidos_incluso_con_comodin()
    {
        using var admin = Client(AdminToken());
        var zhCompany = await _f.ReadCompanyAsync(_f.CompanyZh);
        var zhCompanies = await _f.CompaniesOfAsync(_f.ZhTenant);

        (await SendAsync(admin, HttpMethod.Get, $"{Base}/tenants/{_f.ZhTenant}/status")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(admin, HttpMethod.Put, $"{Base}/tenants/{_f.ZhTenant}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(admin, HttpMethod.Put, $"{Base}/companies/{_f.CompanyZh}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(admin, HttpMethod.Post, $"{Base}/companies", CompanyBody(tenantId: _f.ZhTenant))).Status
            .Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(admin, HttpMethod.Get, $"{Base}/tenants/{Guid.Empty}/status")).Status
            .Should().Be(HttpStatusCode.NotFound, "el tenant global nunca entra en el ámbito");

        (await _f.ReadTenantAsync(_f.ZhTenant)).IsActive.Should().BeTrue();
        (await _f.ReadCompanyAsync(_f.CompanyZh)).OperationalStatus.Should().Be(zhCompany.OperationalStatus);
        (await _f.CompaniesOfAsync(_f.ZhTenant)).Should().Be(zhCompanies);
    }

    [Fact]
    public async Task Lista_explicita_que_nombra_la_empresa_de_ZH_no_obtiene_acceso()
    {
        using var client = Client(Token(MislistedClientId, MislistedActorId));
        var before = await _f.ReadCompanyAsync(_f.CompanyZh);

        (await SendAsync(client, HttpMethod.Get, $"{Base}/companies/{_f.CompanyZh}/status")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(client, HttpMethod.Put, $"{Base}/companies/{_f.CompanyZh}/suspend")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(client, HttpMethod.Put, $"{Base}/companies/{_f.CompanyZh}/activate")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{_f.ZhTenant}/status")).Status.Should().Be(HttpStatusCode.NotFound);
        // Su empresa legítima sí opera: el rechazo se debe a la protección, no al cliente.
        (await SendAsync(client, HttpMethod.Get, $"{Base}/companies/{_f.CompanyA}/status")).Status.Should().Be(HttpStatusCode.OK);

        (await _f.ReadCompanyAsync(_f.CompanyZh)).OperationalStatus.Should().Be(before.OperationalStatus);
        _f.Logs.AllText().Should().Contain($"client_id={MislistedClientId}").And.Contain($"tenant_id={_f.ZhTenant} company_id={_f.CompanyZh} reason=out_of_scope");
    }

    [Fact]
    public async Task Cliente_que_nombra_un_tenant_protegido_o_lo_excluye_y_permite_a_la_vez_queda_invalidado()
    {
        var settings = _f.MainSettings();
        // Cliente 5: lista explícita con el tenant de ZH. Cliente 6: permite y excluye el mismo tenant.
        IntegrationTestSecurity.AddClient(settings, 5, "zh-platform-zhlist", Guid.NewGuid(), "zhis_test-zhlist-secret-0123456789abcdefghijklmnopqrs",
            IntegrationScopes.Administrative, [_f.TenantA.ToString(), _f.ZhTenant.ToString()], ["*"]);
        var contradictoryActor = Guid.NewGuid();
        IntegrationTestSecurity.AddClient(settings, 6, "zh-platform-contradictory", contradictoryActor, "zhis_test-contra-secret-0123456789abcdefghijklmnopqrs",
            IntegrationScopes.Administrative, [_f.TenantA.ToString()], ["*"], excludedTenantIds: [_f.TenantA.ToString()]);
        await using var app = _f.AppWith(settings);

        foreach (var clientId in new[] { "zh-platform-zhlist", "zh-platform-contradictory" })
        {
            using var anonymous = IntegrationTestSecurity.HttpsClient(app);
            var secret = clientId == "zh-platform-zhlist"
                ? "zhis_test-zhlist-secret-0123456789abcdefghijklmnopqrs"
                : "zhis_test-contra-secret-0123456789abcdefghijklmnopqrs";
            (await SendAsync(anonymous, HttpMethod.Post, $"{Base}/token", new { clientId, clientSecret = secret })).Status
                .Should().Be(HttpStatusCode.Unauthorized, clientId);
        }
        using var contradictory = IntegrationTestSecurity.HttpsClient(app,
            IntegrationTestSecurity.CreateToken("zh-platform-contradictory", contradictoryActor, IntegrationScopes.Administrative));
        (await SendAsync(contradictory, HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/status")).Status.Should().Be(HttpStatusCode.Unauthorized);

        // El resto de la integración sigue operativa.
        using var admin = IntegrationTestSecurity.HttpsClient(app, AdminToken());
        (await SendAsync(admin, HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/status")).Status.Should().Be(HttpStatusCode.OK);
    }

    private static Dictionary<string, string?> Without(Dictionary<string, string?> settings, string key)
    {
        settings.Remove(key);
        return settings;
    }

    // ── Alta de empresa: creador (D2) ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Creador_invalido_o_rol_no_permitido_responde_422_sin_efectos_persistentes()
    {
        using var admin = Client(AdminToken());
        var cases = new (string Name, object Body)[]
        {
            ("creador de otro tenant", CompanyBody(creator: _f.MemberB)),
            ("creador inactivo", CompanyBody(creator: _f.InactiveA)),
            ("AdminGlobalCore", CompanyBody(creator: _f.GlobalAdmin)),
            ("creador inexistente", CompanyBody(creator: Guid.NewGuid())),
            ("rol User", CompanyBody(role: "User")),
            ("rol desconocido", CompanyBody(role: "SuperAdmin")),
            ("rol con otra capitalización", CompanyBody(role: "admin")),
        };
        var before = await _f.CompaniesOfAsync(_f.TenantA);
        var memberships = new Dictionary<Guid, int>();
        foreach (var user in new[] { _f.MemberB, _f.InactiveA, _f.GlobalAdmin })
            memberships[user] = await _f.MembershipsOfAsync(user);

        foreach (var (name, body) in cases)
        {
            var result = await SendAsync(admin, HttpMethod.Post, $"{Base}/companies", body);
            result.Status.Should().Be(HttpStatusCode.UnprocessableEntity, name);
        }

        (await _f.CompaniesOfAsync(_f.TenantA)).Should().Be(before, "ningún rechazo crea empresas");
        foreach (var (user, count) in memberships)
            (await _f.MembershipsOfAsync(user)).Should().Be(count, "ningún rechazo asigna membresías");
        _f.Logs.AllText().Should()
            .Contain("reason=creator_not_member_of_tenant")
            .And.Contain("reason=creator_inactive")
            .And.Contain("reason=creator_global_account");
    }

    [Fact]
    public async Task Tenant_suspendido_no_admite_altas_de_empresa()
    {
        using var admin = Client(AdminToken());
        var created = await SendAsync(admin, HttpMethod.Post, $"{Base}/tenants",
            new { name = "Suspendido", slug = $"f2-s-{Guid.NewGuid():N}" });
        var tenantId = created.Root.GetProperty("data").GetProperty("id").GetGuid();
        await SendAsync(admin, HttpMethod.Put, $"{Base}/tenants/{tenantId}/suspend");

        (await SendAsync(admin, HttpMethod.Post, $"{Base}/companies", CompanyBody(tenantId: tenantId))).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity);
        (await _f.CompaniesOfAsync(tenantId)).Should().Be(0);
    }

    // ── Revocación y rotación ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cliente_deshabilitado_o_version_revocada_invalida_tokens_ya_emitidos()
    {
        using (var disabled = Client(Token(DisabledClientId, DisabledActorId)))
            (await SendAsync(disabled, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.Unauthorized);

        var issuedBefore = AdminToken();
        await using var revoked = _f.AppWith(_f.MainSettings(adminCredentialVersion: 2));
        using var client = IntegrationTestSecurity.HttpsClient(revoked, issuedBefore);

        (await SendAsync(client, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.Unauthorized);
        using var renewed = IntegrationTestSecurity.HttpsClient(revoked,
            IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
                [IntegrationScopes.CatalogRead], credentialVersion: 2));
        (await SendAsync(renewed, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rotacion_de_clave_acepta_la_anterior_solo_durante_la_transicion()
    {
        var oldKeyToken = IntegrationTestSecurity.CreateToken(IntegrationTestSecurity.AdminClientId,
            IntegrationTestSecurity.AdminActorId, [IntegrationScopes.CatalogRead], key: IntegrationTestSecurity.SigningKeyBytes);

        Dictionary<string, string?> Rotated(DateTime notAfter)
        {
            var s = _f.MainSettings();
            s["Integration:SigningKey"] = IntegrationTestSecurity.PreviousSigningKey; // clave nueva
            s["Integration:PreviousSigningKey"] = IntegrationTestSecurity.SigningKey; // clave retirada
            s["Integration:PreviousSigningKeyNotAfterUtc"] = notAfter.ToString("O");
            return s;
        }

        await using (var transition = _f.AppWith(Rotated(DateTime.UtcNow.AddMinutes(15))))
        {
            using var client = IntegrationTestSecurity.HttpsClient(transition, oldKeyToken);
            (await SendAsync(client, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.OK);

            // Los tokens nuevos se firman con la clave vigente.
            using var anonymous = IntegrationTestSecurity.HttpsClient(transition);
            var issued = await SendAsync(anonymous, HttpMethod.Post, $"{Base}/token",
                new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
            using var fresh = IntegrationTestSecurity.HttpsClient(_f.App,
                issued.Root.GetProperty("data").GetProperty("accessToken").GetString());
            (await SendAsync(fresh, HttpMethod.Get, $"{Base}/catalog")).Status
                .Should().Be(HttpStatusCode.Unauthorized, "el host sin rotación no conoce la clave nueva");
        }

        await using var after = _f.AppWith(Rotated(DateTime.UtcNow.AddMinutes(-1)));
        using var expired = IntegrationTestSecurity.HttpsClient(after, oldKeyToken);
        (await SendAsync(expired, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── Configuración y ERP autónomo ──────────────────────────────────────────────────────────

    public static TheoryData<string> AbsentOrInvalidConfigurations() =>
    [
        "ausente", "deshabilitada", "clave corta", "clave humana",
        // OBS-01: valores no convertibles (binder real del host).
        "indicador no booleano", "versión no numérica", "fecha de transición inválida", "límite no numérico",
        // OBS-03: configuración incompleta.
        "sin tenants protegidos",
    ];

    [Theory]
    [MemberData(nameof(AbsentOrInvalidConfigurations))]
    public async Task Configuracion_ausente_o_invalida_cierra_la_integracion_sin_afectar_al_ERP(string name)
    {
        Dictionary<string, string?>? settings = name switch
        {
            "ausente" => null,
            "deshabilitada" => new(_f.MainSettings()) { ["Integration:Enabled"] = "false" },
            "clave corta" => new(_f.MainSettings()) { ["Integration:SigningKey"] = "c2hvcnQ=" },
            "indicador no booleano" => new(_f.MainSettings()) { ["Integration:Enabled"] = "maybe" },
            "versión no numérica" => new(_f.MainSettings(), StringComparer.OrdinalIgnoreCase) { ["Integration:Clients:0:CredentialVersion"] = "abc" },
            "fecha de transición inválida" => new(_f.MainSettings())
            {
                ["Integration:PreviousSigningKey"] = IntegrationTestSecurity.PreviousSigningKey,
                ["Integration:PreviousSigningKeyNotAfterUtc"] = "not-a-date",
            },
            "límite no numérico" => new(_f.MainSettings()) { ["Integration:TokenClientWindowMinutes"] = "diez" },
            "sin tenants protegidos" => Without(_f.MainSettings(), "Integration:ProtectedTenantIds:0"),
            _ => new(_f.MainSettings())
            {
                ["Integration:SigningKey"] = Convert.ToBase64String(
                    System.Text.Encoding.UTF8.GetBytes(IntegrationTestConstants.JwtSecretKey)),
            },
        };
        await using var app = _f.AppWith(settings);
        using var client = IntegrationTestSecurity.HttpsClient(app, AdminToken());

        // El host arranca y el ERP responde.
        (await SendAsync(client, HttpMethod.Get, "/health/live")).Status.Should().Be(HttpStatusCode.OK, name);
        using var human = IntegrationTestSecurity.HttpsClient(app,
            TestJwtFactory.CreateSessionJwt(Guid.Empty, _f.GlobalAdmin, role: "Admin"));
        (await SendAsync(human, HttpMethod.Get, "/api/v1/admin-core/companies")).Status
            .Should().Be(HttpStatusCode.OK, $"{name}: la autenticación humana no depende de la integración");

        // La integración queda cerrada (fail-closed).
        (await SendAsync(client, HttpMethod.Get, $"{Base}/catalog")).Status.Should().Be(HttpStatusCode.Unauthorized, name);
        var token = await SendAsync(client, HttpMethod.Post, $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
        token.Status.Should().Be(HttpStatusCode.Unauthorized, name);
        token.Code.Should().Be("INTEGRATION_INVALID_CLIENT");
    }

    // ── Auditoría ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task La_auditoria_no_contiene_secretos_verificadores_claves_ni_tokens()
    {
        using var anonymous = Client(null);
        var issued = await SendAsync(anonymous, HttpMethod.Post, $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
        await SendAsync(anonymous, HttpMethod.Post, $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = "zhis_definitely-wrong-secret" });
        var accessToken = issued.Root.GetProperty("data").GetProperty("accessToken").GetString()!;
        using var client = Client(accessToken);
        await SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/status");

        var logs = _f.Logs.AllText();
        logs.Should().Contain("integration.token.issued client_id=zh-platform-admin")
            .And.Contain("integration.token.denied client_id=zh-platform-admin reason=invalid_secret")
            .And.Contain($"operation=tenants.read client_id=zh-platform-admin actor_id={IntegrationTestSecurity.AdminActorId} tenant_id={_f.TenantA}");
        foreach (var secret in new[]
                 {
                     IntegrationTestSecurity.AdminSecret, "zhis_definitely-wrong-secret", ReaderSecret, RestrictedSecret,
                     IntegrationTestSecurity.Verifier(IntegrationTestSecurity.AdminSecret),
                     IntegrationTestSecurity.SigningKey, IntegrationTestSecurity.PreviousSigningKey, accessToken,
                     accessToken.Split('.')[2],
                 })
            logs.Should().NotContain(secret);
    }
}
