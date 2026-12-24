using System.Net;
using System.Text.Json;
using ERP.Application.Access.Caching;
using ERP.Application.Access.UseCases.Permissions;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;
using ERP.Infrastructure.CommercialEntitlements;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F3 — cumplimiento comercial con HTTP, JWT y PostgreSQL reales en ManagedSaaS:
/// publicación atómica e idempotente, versiones antiguas y concurrentes, vigencia, suspensión y
/// recuperación, techo del Admin, conservación RBAC, decisiones A–D, cobertura de TODAS las acciones,
/// evasión por API directa, fallo de invalidación tras el commit, modalidad persistente e instalación
/// nueva con la baseline. Sin Platform: Platform se simula con la identidad técnica de F2.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class CommercialEntitlementsHttpTests : IClassFixture<CommercialEntitlementsFixture>
{
    private const string Entitlements = "/api/integration/v1/tenants/{0}/entitlements";
    private readonly CommercialEntitlementsFixture _f;

    public CommercialEntitlementsHttpTests(CommercialEntitlementsFixture fixture) => _f = fixture;

    private static bool IsCommercialDenial((HttpStatusCode Status, string? Code) r) =>
        r.Status == HttpStatusCode.Forbidden
        && r.Code is ApiResponseCodes.Commercial.CapabilityUnavailable or ApiResponseCodes.Commercial.AccessRestricted;

    private async Task<JsonElement> StatusOf(Guid tenantId)
    {
        using var client = _f.Integration(IntegrationScopes.EntitlementsRead);
        var (status, _, root) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Get, string.Format(Entitlements, tenantId));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        return root.GetProperty("data");
    }

    private async Task<int> ChangesOf(Guid tenantId)
    {
        using var scope = _f.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>()
            .TenantEntitlementProjectionChanges.CountAsync(c => c.TenantId == tenantId);
    }

    // ── Instalación nueva y modalidad ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Instalacion_nueva_crea_las_tablas_con_integridad_y_marca_la_modalidad()
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        db.Database.HasPendingModelChanges().Should().BeFalse("la baseline única refleja el modelo");

        var marker = await db.DeploymentModeStates.AsNoTracking().SingleAsync();
        marker.Mode.Should().Be(DeploymentMode.ManagedSaaS);
        marker.LockedBy.Should().Be("api");

        // Integridad referencial: una proyección de un tenant inexistente se rechaza en la base.
        var act = () => db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO tenant_entitlement_projections (tenant_id, version, catalog_contract_version, catalog_fingerprint,
                commercial_status, capabilities, historical_capabilities, issued_at_utc, expires_at_utc, received_at_utc,
                content_hash, entitlement_hash, published_by_client_id, published_by_actor_id)
            VALUES ({Guid.NewGuid()}, 1, '1.0', 'x', 'Active', ARRAY[]::text[], ARRAY[]::text[], now(), now() + interval '1 hour', now(), 'h', 'e', 'c', {Guid.NewGuid()})
            """
        );
        await act.Should().ThrowAsync<Npgsql.PostgresException>().Where(e => e.SqlState == "23503");
    }

    [Fact]
    public async Task Standalone_no_admite_proyecciones_y_una_base_ManagedSaaS_no_baja_a_Standalone()
    {
        using var scope = _f.CreateScope();
        var services = scope.ServiceProvider;
        DeploymentModeGuard Guard(Dictionary<string, string?> settings, out DeploymentModeProvider provider)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            provider = new DeploymentModeProvider(config);
            return new DeploymentModeGuard(
                services.GetRequiredService<ErpDbContext>(),
                provider,
                config,
                NullLoggerFactory.Instance,
                TimeProvider.System
            );
        }

        var protectedZh = _f.ManagedSettings().Where(kv => kv.Key.StartsWith("Integration:ProtectedTenantIds", StringComparison.Ordinal))
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        // Marca presente: ausente o inválida → sigue ManagedSaaS; Standalone explícito → no arranca.
        (await Guard(new(), out var p1).EnsureAsync("test")).Should().Be(DeploymentMode.ManagedSaaS);
        p1.Contingency.Should().Be(TimeSpan.FromHours(72));
        (await Guard(new() { ["Erp:DeploymentMode"] = "managedsaas" }, out _).EnsureAsync("test")).Should().Be(DeploymentMode.ManagedSaaS);
        await FluentActions.Awaiting(() => Guard(new() { ["Erp:DeploymentMode"] = "Standalone" }, out _).EnsureAsync("test"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*deployment-mode-release*");

        // Configuración comercial inválida en ManagedSaaS: no arranca (nunca se sustituye en silencio).
        await FluentActions.Awaiting(() => Guard(new() { ["CommercialEntitlements:ContingencyHours"] = "169" }, out _).EnsureAsync("test"))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => Guard(new(protectedZh) { ["CommercialEntitlements:ExemptTenantIds:0"] = _f.TenantA.ToString() }, out _).EnsureAsync("test"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*ProtectedTenantIds*");
        var exempt = Guard(new(protectedZh) { ["CommercialEntitlements:ExemptTenantIds:0"] = _f.ZhTenant.ToString() }, out var p2);
        await exempt.EnsureAsync("test");
        p2.ExemptTenantIds.Should().Equal(_f.ZhTenant);

        // Liberación explícita fuera de línea: conserva la fila (sin borrado) y permite Standalone.
        (await Guard(new(), out _).ReleaseAsync("test-owner")).Should().BeTrue();
        var db = services.GetRequiredService<ErpDbContext>();
        (await db.DeploymentModeStates.AsNoTracking().SingleAsync()).Mode.Should().Be(DeploymentMode.Standalone);
        (await Guard(new(), out _).EnsureAsync("test")).Should().Be(DeploymentMode.Standalone);
        await FluentActions.Awaiting(() => Guard(new() { ["Erp:DeploymentMode"] = "Saas" }, out _).EnsureAsync("test"))
            .Should().ThrowAsync<InvalidOperationException>();

        // Se vuelve a marcar (estado del fixture) y persiste tras un reinicio sin la clave configurada.
        (await Guard(new() { ["Erp:DeploymentMode"] = "ManagedSaaS" }, out _).EnsureAsync("api")).Should().Be(DeploymentMode.ManagedSaaS);
        var restartSettings = _f.ManagedSettings();
        restartSettings.Remove("Erp:DeploymentMode");
        await using var restarted = _f.AppWith(restartSettings);
        var status = await IntegrationSecurityFixture.SendAsync(
            Support.IntegrationTestSecurity.HttpsClient(restarted, Support.IntegrationTestSecurity.AdminToken()),
            HttpMethod.Get,
            string.Format(Entitlements, _f.TenantA)
        );
        status.Root.GetProperty("data").GetProperty("deploymentMode").GetString().Should().Be("ManagedSaaS");
    }

    // ── Publicación: idempotencia, versiones, validación, ámbito y auditoría ─────────────────

    [Fact]
    public async Task Publicacion_atomica_idempotente_y_monotonica_con_historial_de_cambios_efectivos()
    {
        var tenant = _f.TenantA;
        var before = await ChangesOf(tenant);
        var version = _f.NextVersion();
        var body = CommercialEntitlementsFixture.Body(version, "active", CommercialEntitlementsFixture.InvoicingPlan);

        var applied = await _f.PublishAsync(tenant, body);
        applied.Status.Should().Be(HttpStatusCode.OK, applied.Root.ToString());
        applied.Root.GetProperty("data").GetProperty("outcome").GetString().Should().Be("applied");
        var hash = applied.Root.GetProperty("data").GetProperty("contentHash").GetString();
        hash.Should().MatchRegex("^sha256:[0-9a-f]{64}$");

        // Reintento idéntico: idempotente, sin ampliar vigencia ni historial.
        var duplicate = await _f.PublishAsync(tenant, body);
        duplicate.Status.Should().Be(HttpStatusCode.OK);
        duplicate.Root.GetProperty("data").GetProperty("outcome").GetString().Should().Be("duplicate");
        duplicate.Root.GetProperty("data").GetProperty("contentHash").GetString().Should().Be(hash);

        // Misma versión con contenido distinto y versión anterior: rechazadas con la versión vigente.
        var conflict = await _f.PublishAsync(tenant, CommercialEntitlementsFixture.Body(version, "suspended", CommercialEntitlementsFixture.InvoicingPlan));
        conflict.Status.Should().Be(HttpStatusCode.Conflict);
        conflict.Code.Should().Be(ApiResponseCodes.Entitlements.VersionConflict);
        var stale = await _f.PublishAsync(tenant, CommercialEntitlementsFixture.Body(version - 1, "active", CommercialEntitlementsFixture.InvoicingPlan));
        stale.Status.Should().Be(HttpStatusCode.Conflict);
        stale.Code.Should().Be(ApiResponseCodes.Entitlements.VersionStale);
        stale.Root.ToString().Should().Contain($"currentVersion={version}");

        // Renovación (solo vigencia): se aplica sin fila de historial; cambio efectivo: con fila.
        var renewed = _f.NextVersion();
        (await _f.PublishAsync(tenant, CommercialEntitlementsFixture.Body(renewed, "active", CommercialEntitlementsFixture.InvoicingPlan))).Status.Should().Be(HttpStatusCode.OK);
        var afterRenewal = await ChangesOf(tenant);
        await _f.ApplyAsync(tenant, "active", [.. CommercialEntitlementsFixture.InvoicingPlan, ErpCapabilities.SalesReports]);
        (await ChangesOf(tenant)).Should().Be(afterRenewal + 1);
        (afterRenewal - before).Should().BeLessThanOrEqualTo(1, "la renovación no crea historial si nada cambió");

        var data = await StatusOf(tenant);
        data.GetProperty("effectiveState").GetString().Should().Be("active");
        data.GetProperty("capabilities").EnumerateArray().Select(c => c.GetString()).Should().Contain(ErpCapabilities.SalesReports);
        data.GetProperty("catalogFingerprintMatches").GetBoolean().Should().BeFalse("el cuerpo de prueba usa otro fingerprint");

        _f.Logs.AllText().Should().Contain("integration.entitlements.published client_id=zh-platform-admin");
    }

    [Fact]
    public async Task Publicacion_invalida_fuera_de_ambito_o_sin_scope_se_rechaza_sin_efectos()
    {
        var before = await StatusOf(_f.TenantB);
        var invalid = await _f.PublishAsync(_f.TenantB, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", [ErpCapabilities.SalesOrders]));
        invalid.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        invalid.Code.Should().Be(ApiResponseCodes.Entitlements.Invalid);
        invalid.Root.ToString().Should().Contain("missing_dependency");

        var nonCommercial = await _f.PublishAsync(_f.TenantB, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", [ErpCapabilities.AccountingAutomaticPosting]));
        nonCommercial.Code.Should().Be(ApiResponseCodes.Entitlements.Invalid);

        var tooLong = await _f.PublishAsync(_f.TenantB, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", [], expires: DateTime.UtcNow.AddHours(80)));
        tooLong.Code.Should().Be(ApiResponseCodes.Entitlements.Invalid);

        // Tenant protegido de ZH: nunca en ámbito (404, igual que inexistente).
        (await _f.PublishAsync(_f.ZhTenant, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", []))).Status.Should().Be(HttpStatusCode.NotFound);
        (await _f.PublishAsync(Guid.NewGuid(), CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", []))).Status.Should().Be(HttpStatusCode.NotFound);

        // Sin el scope de escritura: 403; un token humano: 401.
        using var reader = _f.Integration(IntegrationScopes.EntitlementsRead);
        (await _f.PublishAsync(_f.TenantB, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", []), reader)).Status.Should().Be(HttpStatusCode.Forbidden);
        using var human = _f.AdminOfB();
        human.BaseAddress = new Uri("https://localhost");
        (await CommercialEntitlementsFixture.CallAsync(human, HttpMethod.Get, string.Format(Entitlements, _f.TenantB))).Status.Should().Be(HttpStatusCode.Unauthorized);

        (await StatusOf(_f.TenantB)).GetProperty("hasProjection").GetBoolean().Should().Be(before.GetProperty("hasProjection").GetBoolean());
    }

    [Fact]
    public async Task Publicaciones_concurrentes_conservan_la_version_mayor_sin_errores()
    {
        var versions = Enumerable.Range(0, 12).Select(_ => _f.NextVersion()).ToList();
        var results = await Task.WhenAll(
            versions.OrderBy(_ => Guid.NewGuid()).Select(v =>
                _f.PublishAsync(_f.TenantA, CommercialEntitlementsFixture.Body(v, "active", CommercialEntitlementsFixture.InvoicingPlan))
            )
        );

        results.Should().OnlyContain(r =>
            r.Status == HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Code == ApiResponseCodes.Entitlements.VersionStale));
        (await StatusOf(_f.TenantA)).GetProperty("version").GetInt64().Should().Be(versions.Max());
    }

    // ── Planes personalizados, techo del Admin y evasión ─────────────────────────────────────

    [Fact]
    public async Task Facturacion_sin_contabilidad_pedidos_ni_listas_de_precios_con_admin_bajo_el_techo()
    {
        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        using var admin = _f.AdminOfA();

        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/sales")).Should().BeFalse();
        var report = await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/accounting/reports/trial-balance");
        report.Should().Be((HttpStatusCode.Forbidden, ApiResponseCodes.Commercial.CapabilityUnavailable));
        // Pedidos y listas de precios: no contratados (otra prueba pudo contratarlos antes: limitados).
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales/orders")).Should().BeTrue();
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales/orders/calculate"))
            .Should().BeTrue("acción de sesión sin perm: de Pedidos");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/pricing/price-lists"))
            .Should().BeTrue("listas de precios no contratadas (pueden haberlo estado antes: limitada)");
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/purchases")).Code
            .Should().Be(ApiResponseCodes.Commercial.CapabilityUnavailable, "compras no contratadas");

        // Sesión y menú: el Admin recibe la lista concreta del techo (no '*') y no ve pantallas no contratadas.
        var session = await Data(admin, "/api/v1/session/context");
        var permissions = session.GetProperty("authorization").GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToList();
        permissions.Should().NotContain("*").And.Contain(SalesPermissions.Create).And.NotContain(PricingPermissions.Create);
        session.GetProperty("commercial").GetProperty("state").GetString().Should().Be("active");
        var menu = (await Data(admin, "/api/v1/me/menu")).ToString();
        // SALES-POS-WORKSPACE-01: Punto de venta y Facturas de venta comparten capability/entitlement.
        menu.Should().Contain("/sales").And.Contain("/sales/invoices").And.NotContain("/accounting/reports").And.NotContain("/purchases");
        _f.Logs.AllText().Should().Contain("commercial.access.denied");
    }

    [Fact]
    public async Task Ningun_endpoint_comercial_es_accesible_por_API_directa_sin_derechos()
    {
        // Tenant B sin proyección (ManagedSaaS): toda acción gobernada por una capacidad comercial se
        // rechaza en el servidor antes de RBAC y del cuerpo, también para su Admin.
        var provider = _f.App.Services.GetRequiredService<CommercialOperationPolicyProvider>();
        var actions = _f.App.Services.GetRequiredService<IIntegrationOperationSource>().GetActions();
        using var admin = _f.AdminOfB();
        var failures = new List<string>();
        var checkedCount = 0;
        foreach (var action in actions)
        {
            var rule = provider.Policy.RuleFor(action.Handler);
            if (rule is null || rule.Source is CommercialRuleSource.NonCommercial or CommercialRuleSource.Exempt or CommercialRuleSource.Unresolved)
                continue;
            foreach (var method in action.HttpMethods)
            {
                checkedCount++;
                var response = await CommercialEntitlementsFixture.CallAsync(admin, new HttpMethod(method), Concrete(action.Route));
                // Acciones con [Consumes] multipart: sin ese tipo de contenido el enrutamiento ni siquiera
                // selecciona la acción (415); se repite con multipart para alcanzar el cumplimiento.
                if (response.Status == HttpStatusCode.UnsupportedMediaType)
                    response = await CommercialEntitlementsFixture.CallMultipartAsync(admin, new HttpMethod(method), Concrete(action.Route));
                if (response.Status != HttpStatusCode.Forbidden || response.Code != ApiResponseCodes.Commercial.CapabilityUnavailable)
                    failures.Add($"{method} {action.Route} ({action.Handler}) → {(int)response.Status} {response.Code}");
            }
        }

        checkedCount.Should().BeGreaterThan(300);
        failures.Should().BeEmpty();
    }

    private static string Concrete(string template) =>
        "/" + System.Text.RegularExpressions.Regex.Replace(
            template,
            @"\{(?<name>[^}:]+)(?<constraint>:[^}]*)?\}",
            m => m.Groups["constraint"].Value switch
            {
                var c when c.Contains("guid", StringComparison.Ordinal) => Guid.NewGuid().ToString(),
                var c when c.Contains("job-positions", StringComparison.Ordinal) => "job-positions",
                var c when c.Contains("int", StringComparison.Ordinal) => "1",
                _ => "x",
            }
        );

    [Fact]
    public async Task Proyeccion_ausente_aplica_la_politica_minima_y_el_tenant_exento_no_tiene_techo()
    {
        using var b = _f.AdminOfB();
        (await StatusOf(_f.TenantB)).GetProperty("effectiveState").GetString().Should().Be("missing");
        (await CommercialEntitlementsFixture.CallAsync(b, HttpMethod.Get, "/api/v1/sales")).Code
            .Should().Be(ApiResponseCodes.Commercial.CapabilityUnavailable);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(b, HttpMethod.Get, "/api/v1/admin/iam/profiles"))
            .Should().BeFalse("dependencia operativa: usuarios y perfiles");
        (await Data(b, "/api/v1/session/context")).GetProperty("commercial").GetProperty("state").GetString().Should().Be("missing");

        // Decisión D: tenant propio de ZH exento por configuración protegida (sin proyección).
        using var zh = _f.AdminOfZh();
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(zh, HttpMethod.Get, "/api/v1/sales")).Should().BeFalse();
        var zhSession = await Data(zh, "/api/v1/session/context");
        zhSession.GetProperty("authorization").GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).Should().Contain("*");
        zhSession.GetProperty("commercial").GetProperty("state").GetString().Should().Be("unrestricted");
    }

    // ── Decisiones A, B y C, recuperación y RBAC ─────────────────────────────────────────────

    [Fact]
    public async Task Suspension_conserva_consulta_y_correcciones_bloquea_operaciones_nuevas_y_se_recupera()
    {
        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        using var admin = _f.AdminOfA();
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Should().BeFalse();

        await _f.ApplyAsync(_f.TenantA, "suspended", CommercialEntitlementsFixture.InvoicingPlan);
        // Efecto inmediato (sin esperar TTL): nueva venta bloqueada; consulta, corrección y continuidad no.
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Code
            .Should().Be(ApiResponseCodes.Commercial.AccessRestricted);
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales/calculate")).Code
            .Should().Be(ApiResponseCodes.Commercial.AccessRestricted, "decisión B: prepara una venta nueva");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/sales")).Should().BeFalse("decisión C: consulta");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales/returns")).Should().BeFalse(
            "decisión A: devolución vinculada (la valida su caso de uso)");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/ride/regenerate")).Should().BeFalse("continuidad");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/admin/iam/profiles")).Should().BeFalse("seguridad");
        (await Data(admin, "/api/v1/session/context")).GetProperty("commercial").GetProperty("allowsNewOperations").GetBoolean().Should().BeFalse();

        // Recuperación automática con una publicación válida.
        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Should().BeFalse();

        // Aislamiento: la suspensión de A nunca afectó a B (sigue sin proyección) ni a ZH.
        (await StatusOf(_f.TenantB)).GetProperty("hasProjection").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Capacidad_retirada_conserva_historico_y_RBAC_impide_nuevas_concesiones_y_se_recupera_sin_conceder()
    {
        string[] withOrders = [.. CommercialEntitlementsFixture.InvoicingPlan, ErpCapabilities.SalesOrders];
        await _f.ApplyAsync(_f.TenantA, "active", withOrders);
        using var seller = _f.SellerOfA();
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(seller, HttpMethod.Post, "/api/v1/sales/orders")).Should().BeFalse();

        // Se retiran los Pedidos: la consulta histórica sigue; crear pedidos no.
        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(seller, HttpMethod.Get, "/api/v1/sales/orders")).Should().BeFalse("decisión B");
        (await CommercialEntitlementsFixture.CallAsync(seller, HttpMethod.Post, "/api/v1/sales/orders")).Code
            .Should().Be(ApiResponseCodes.Commercial.AccessRestricted);
        (await CommercialEntitlementsFixture.CallAsync(seller, HttpMethod.Post, "/api/v1/sales/orders/calculate")).Code
            .Should().Be(ApiResponseCodes.Commercial.AccessRestricted, "acción de sesión que prepara un pedido nuevo");

        // RBAC: las asignaciones se conservan; la auditoría las marca restringidas; una concesión nueva
        // fuera del techo se rechaza (también para el Admin) y revocar se permite.
        using var admin = _f.AdminOfA();
        var audit = await Data(admin, $"/api/v1/admin/iam/profiles/{_f.SellerProfileA}/permission-audit");
        var ordersCreate = audit.GetProperty("permissions").EnumerateArray()
            .Single(p => p.GetProperty("permissionKey").GetString() == SalesOrderPermissions.Create);
        ordersCreate.GetProperty("isAllowed").GetBoolean().Should().BeTrue("la asignación se conserva");
        ordersCreate.GetProperty("auditStatus").GetString().Should().Be("CommerciallyRestricted");

        var upsert = await Data(admin, $"/api/v1/admin/iam/profiles/{_f.SellerProfileA}/permissions", HttpMethod.Put, new
        {
            profileId = _f.SellerProfileA,
            items = new[]
            {
                new { permissionKey = SalesOrderPermissions.Create, isAllowed = true },
                new { permissionKey = SalesOrderPermissions.Update, isAllowed = true },
                new { permissionKey = SalesPermissions.View, isAllowed = true },
            },
        });
        upsert.GetProperty("rejected").EnumerateArray().Select(r => r.GetProperty("permissionKey").GetString())
            .Should().Equal(SalesOrderPermissions.Update);
        upsert.GetProperty("rejected")[0].GetProperty("rejectionCode").GetString().Should().Be(RejectionCodes.CommercialCapabilityUnavailable);

        var catalog = (await Data(admin, "/api/v1/admin/permissions/catalog")).ToString();
        catalog.Should().Contain("\"commercialAccess\":\"limited\"");

        // Recuperación: vuelve a ser efectiva la asignación conservada; no aparece ningún permiso nuevo.
        await _f.ApplyAsync(_f.TenantA, "active", withOrders);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(seller, HttpMethod.Post, "/api/v1/sales/orders")).Should().BeFalse();
        using var scope = _f.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<ErpDbContext>().AccessProfilePermissions.IgnoreQueryFilters()
                .Where(p => p.ProfileId == _f.SellerProfileA && p.IsAllowed).Select(p => p.PermissionKey).ToListAsync())
            .Should().Contain(SalesOrderPermissions.Create).And.NotContain(SalesOrderPermissions.Update,
                "la recuperación no concede permisos nuevos");
    }

    // ── Caché: fallo de invalidación tras el commit ──────────────────────────────────────────

    [Fact]
    public async Task Fallo_de_la_invalidacion_tras_el_commit_no_prolonga_derechos_revocados()
    {
        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        using var admin = _f.AdminOfA();
        // Caché caliente con derechos activos.
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Should().BeFalse();

        _f.Invalidator.FailCompleteForEntitlements = true;
        try
        {
            var suspended = await _f.PublishAsync(
                _f.TenantA,
                CommercialEntitlementsFixture.Body(_f.NextVersion(), "suspended", CommercialEntitlementsFixture.InvoicingPlan)
            );
            suspended.Status.Should().Be(HttpStatusCode.ServiceUnavailable, "persistida pero sin confirmación de la invalidación");
            suspended.Code.Should().Be(ApiResponseCodes.Access.PermissionsInvalidationIncomplete);

            // La marca de la fase Begin persiste: los lectores usan PostgreSQL, nunca la caché revocada.
            (await StatusOf(_f.TenantA)).GetProperty("effectiveState").GetString().Should().Be("suspended");
            (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Code
                .Should().Be(ApiResponseCodes.Commercial.AccessRestricted);
        }
        finally
        {
            _f.Invalidator.FailCompleteForEntitlements = false;
        }

        await _f.ApplyAsync(_f.TenantA, "active", CommercialEntitlementsFixture.InvoicingPlan);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Should().BeFalse();
    }

    // ── Cobertura verificable de la política ─────────────────────────────────────────────────

    [Fact]
    public void Toda_accion_esta_clasificada_y_cada_declaracion_comercial_existe_y_pertenece_a_su_capacidad()
    {
        var provider = _f.App.Services.GetRequiredService<CommercialOperationPolicyProvider>();
        var actions = _f.App.Services.GetRequiredService<IIntegrationOperationSource>().GetActions();
        var policy = provider.Policy;

        var unclassified = actions.Where(a => policy.RuleFor(a.Handler)?.Source is null or CommercialRuleSource.Unclassified)
            .Select(a => a.Handler).ToList();
        unclassified.Should().BeEmpty("toda acción sin perm: está exenta o declarada en SessionHandlersCsv");
        policy.Rules.Values.Should().NotContain(r => r.Source == CommercialRuleSource.Ambiguous || r.Source == CommercialRuleSource.Unresolved);

        var handlers = actions.Select(a => a.Handler).ToHashSet(StringComparer.Ordinal);
        foreach (var capability in KernelRegistry.Capabilities)
        {
            foreach (var declared in capability.LimitedAccessHandlers.Concat(capability.SessionHandlers))
            {
                var matches = handlers.Where(h => CommercialOperationPolicy.Matches(h, declared)).ToList();
                matches.Should().NotBeEmpty($"{capability.Key} declara '{declared}': debe existir");
                matches.Should().OnlyContain(
                    h => policy.RuleFor(h)!.Capabilities.Contains(capability.Key),
                    $"{capability.Key} declara '{declared}': la acción debe estar gobernada por la capacidad"
                );
            }
        }

        foreach (var entry in CommercialEnforcementExemptions.Entries.Keys)
            actions.Should().Contain(a => CommercialOperationPolicy.Matches(a.Handler, entry) || a.Handler == entry, $"exención '{entry}'");
        actions.Where(a => a.PermissionKeys.Count == 0 && policy.RuleFor(a.Handler)!.Source == CommercialRuleSource.Session)
            .Should().OnlyContain(a => !IsExempt(a.Handler), "nunca exenta y de sesión a la vez");
    }

    private static bool IsExempt(string handler) => CommercialEnforcementExemptions.TryGet(handler, out _);

    private static async Task<JsonElement> Data(HttpClient client, string path, HttpMethod? method = null, object? body = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        if (body is not null)
            request.Content = System.Net.Http.Json.JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue($"{path}: HTTP {(int)response.StatusCode} {text}");
        using var json = JsonDocument.Parse(text);
        return json.RootElement.GetProperty("data").Clone();
    }
}
