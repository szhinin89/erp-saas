using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F1 — <c>GET /api/integration/v1/catalog</c> con HTTP, JWT y PostgreSQL reales:
/// política <c>IntegrationApi</c> sin cambios (401/403), contrato v1 determinista, operaciones
/// derivadas de los endpoints reales y ninguna escritura en base de datos. No requiere ZH Platform.
/// </summary>
public sealed partial class InternalCapabilitiesHttpTests
{
    private const string CatalogRoute = "/api/integration/v1/catalog";

    private HttpClient IntegrationCatalogClient(bool integrationClaim)
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var jwt = TestJwtFactory.CreateSessionJwt(
            _f.TenantId,
            _f.MultiCompanyUserId,
            role: "Admin",
            extraClaims: integrationClaim ? [new Claim("integration_api", "true")] : null
        );
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    [Fact]
    public async Task Catalogo_de_integracion_rechaza_acceso_anonimo_y_sin_claim_de_integracion()
    {
        using var anonymous = _app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var anonymousResponse = await anonymous.GetAsync(CatalogRoute);
        anonymousResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Un administrador ERP sin integration_api=true no accede: la política no se relaja.
        using var admin = IntegrationCatalogClient(integrationClaim: false);
        using var forbidden = await admin.GetAsync(CatalogRoute);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Catalogo_de_integracion_es_versionado_determinista_trazable_y_no_escribe_datos()
    {
        var before = await CountRowsAsync();
        using var client = IntegrationCatalogClient(integrationClaim: true);

        var first = await Data(await client.GetAsync(CatalogRoute));
        var second = await Data(await client.GetAsync(CatalogRoute));

        first.GetProperty("contractVersion").GetString().Should().Be("1.0");
        var fingerprint = first.GetProperty("fingerprint").GetString();
        fingerprint.Should().MatchRegex("^sha256:[0-9a-f]{64}$");
        second.GetProperty("fingerprint").GetString().Should().Be(fingerprint);
        second.GetRawText().Should().Be(first.GetRawText());

        first.GetProperty("modules").GetArrayLength().Should().Be(KernelRegistry.Modules.Count);
        first.GetProperty("categories").GetArrayLength().Should().Be(32);
        first.GetProperty("screens").GetArrayLength().Should().Be(65);
        first.GetProperty("capabilities").GetArrayLength().Should().Be(KernelRegistry.Capabilities.Count);

        // Operaciones tomadas de los endpoints reales, con su permiso y capacidad.
        var operations = first
            .GetProperty("operations")
            .EnumerateArray()
            .ToDictionary(o => o.GetProperty("id").GetString()!);
        var payment = operations["POST /api/v1/supplier-payments"];
        payment.GetProperty("handler").GetString().Should().Be("SupplierPayments.Register");
        Strings(payment, "permissions").Should().Equal(SupplierPaymentsPermissions.Create);
        AssertFunctional(payment, ErpCapabilities.SuppliersPayments, "exclusivePermission");
        Strings(payment, "relatedCapabilities").Should().BeEmpty();

        // finance.view compartido: funcional acreditada por el controlador real; la otra, solo relacionada.
        var supplierCredits = operations["GET /api/v1/finance/supplier-credits"];
        AssertFunctional(supplierCredits, ErpCapabilities.SuppliersCredits, "declaredHandler");
        Strings(supplierCredits, "relatedCapabilities").Should().Equal(ErpCapabilities.CustomersAdvances);
        var customerAdvances = operations["GET /api/v1/finance/customer-advances"];
        AssertFunctional(customerAdvances, ErpCapabilities.CustomersAdvances, "declaredHandler");
        Strings(customerAdvances, "relatedCapabilities").Should().Equal(ErpCapabilities.SuppliersCredits);

        // Maestro de socios compartido: ambigüedad explícita, sin capacidad funcional.
        var partners = operations["GET /api/v1/master/business-partners"];
        partners.GetProperty("resolution").GetString().Should().Be("ambiguous");
        partners.GetProperty("functionalCapability").ValueKind.Should().Be(JsonValueKind.Null);
        operations.Keys.Should().NotContain(k => k.Contains("/api/integration/", StringComparison.Ordinal));

        // Toda acción declarada como evidencia existe entre los endpoints reales.
        var handlers = operations.Values.Select(o => o.GetProperty("handler").GetString()!).ToList();
        foreach (var declared in KernelRegistry.Capabilities.SelectMany(c => c.Handlers))
            handlers.Should().Contain(
                h => declared.Contains('.') ? h == declared : h.StartsWith(declared + ".", StringComparison.Ordinal),
                $"la acción declarada {declared} debe existir"
            );

        // Toda política perm:* de los endpoints reales existe en el registro y en el catálogo.
        var catalogPermissions = first
            .GetProperty("permissions")
            .EnumerateArray()
            .Select(p => p.GetProperty("key").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        operations.Values.SelectMany(o => Strings(o, "permissions"))
            .Should()
            .OnlyContain(p => catalogPermissions.Contains(p));

        (await CountRowsAsync()).Should().Be(before, "la consulta del catálogo no modifica datos");
    }

    private static void AssertFunctional(JsonElement operation, string capability, string basis)
    {
        operation.GetProperty("functionalCapability").GetString().Should().Be(capability);
        operation.GetProperty("functionalBasis").GetString().Should().Be(basis);
        operation.GetProperty("resolution").GetString().Should().Be("resolved");
    }

    private static IEnumerable<string> Strings(JsonElement element, string property) =>
        element.GetProperty(property).EnumerateArray().Select(e => e.GetString()!);

    private async Task<(int Tenants, int Companies, int NavItems)> CountRowsAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        return (
            await db.Tenants.IgnoreQueryFilters().CountAsync(),
            await db.Companies.IgnoreQueryFilters().CountAsync(),
            await db.UiNavItems.IgnoreQueryFilters().CountAsync()
        );
    }
}
