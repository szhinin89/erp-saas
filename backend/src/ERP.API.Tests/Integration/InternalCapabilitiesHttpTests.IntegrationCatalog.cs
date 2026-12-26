using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Modules.Integration.Security;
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
/// contrato v1 determinista, operaciones derivadas de los endpoints reales y ninguna escritura en base
/// de datos. No requiere ZH Platform. ZH-PLATFORM-F2: solo token técnico <c>IntegrationBearer</c> con
/// el scope <c>integration.catalog.read</c>, por HTTPS.
/// </summary>
public sealed partial class InternalCapabilitiesHttpTests
{
    private const string CatalogRoute = "/api/integration/v1/catalog";

    private HttpClient IntegrationCatalogClient(bool integrationClaim) =>
        IntegrationTestSecurity.HttpsClient(
            _app,
            integrationClaim
                ? IntegrationTestSecurity.AdminToken([IntegrationScopes.CatalogRead])
                // Sesión humana de administrador, incluso con el antiguo claim integration_api=true.
                : TestJwtFactory.CreateSessionJwt(
                    _f.TenantId,
                    _f.MultiCompanyUserId,
                    role: "Admin",
                    extraClaims: [new Claim("integration_api", "true")]
                )
        );

    [Fact]
    public async Task Catalogo_de_integracion_rechaza_acceso_anonimo_humano_y_sin_scope()
    {
        using var anonymous = IntegrationTestSecurity.HttpsClient(_app);
        using var anonymousResponse = await anonymous.GetAsync(CatalogRoute);
        anonymousResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // ZH-PLATFORM-F2: una sesión humana de administrador no autentica en la integración (401),
        // aunque traiga el antiguo claim integration_api=true.
        using var admin = IntegrationCatalogClient(integrationClaim: false);
        using var human = await admin.GetAsync(CatalogRoute);
        human.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Identidad técnica válida sin integration.catalog.read: 403.
        using var noScope = IntegrationTestSecurity.HttpsClient(
            _app,
            IntegrationTestSecurity.AdminToken([IntegrationScopes.TenantsRead])
        );
        using var forbidden = await noScope.GetAsync(CatalogRoute);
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
        first.GetProperty("capabilities").GetArrayLength().Should().Be(KernelRegistry.Capabilities.Count);

        // Pantallas publicadas por HTTP = pantallas autorizadas del registro: misma identidad, ruta,
        // permiso y capacidad, correspondencia completa y sin duplicados (no solo la misma cantidad).
        var registryScreens = KernelRegistry
            .Navigation.Where(n => n.PermissionKey is not null)
            .Select(n => (n.Id, n.RoutePath, n.PermissionKey, n.FeatureKey, n.RequiresExternalEntitlement))
            .ToList();
        var publishedScreens = first
            .GetProperty("screens")
            .EnumerateArray()
            .Select(s => (
                Id: s.GetProperty("id").GetGuid(),
                RoutePath: s.GetProperty("route").GetString()!,
                PermissionKey: s.GetProperty("accessPermission").GetString(),
                FeatureKey: s.GetProperty("capability").GetString(),
                RequiresExternalEntitlement: s.GetProperty("requiresExternalEntitlement").GetBoolean()
            ))
            .ToList();
        registryScreens.Select(s => s.Id).Should().OnlyHaveUniqueItems();
        publishedScreens.Select(s => s.Id).Should().OnlyHaveUniqueItems();
        publishedScreens.Should().BeEquivalentTo(registryScreens);

        // Operaciones tomadas de los endpoints reales, con su permiso y capacidad.
        var operations = first
            .GetProperty("operations")
            .EnumerateArray()
            .ToDictionary(o => o.GetProperty("id").GetString()!);
        var payment = operations["POST /api/v1/supplier-payments"];
        payment.GetProperty("handler").GetString().Should().Be("SupplierPayments.Register");
        Strings(payment, "permissions").Should().Equal(SupplierPaymentsPermissions.Create);
        AssertFunctional(payment, ErpCapabilities.SuppliersPayments, "inferred");
        Strings(payment, "relatedCapabilities").Should().BeEmpty();

        // finance.view compartido: funcional acreditada por el controlador real; la otra, solo relacionada.
        var supplierCredits = operations["GET /api/v1/finance/supplier-credits"];
        AssertFunctional(supplierCredits, ErpCapabilities.SuppliersCredits, "accredited");
        Strings(supplierCredits, "relatedCapabilities").Should().Equal(ErpCapabilities.CustomersAdvances);
        var customerAdvances = operations["GET /api/v1/finance/customer-advances"];
        AssertFunctional(customerAdvances, ErpCapabilities.CustomersAdvances, "accredited");
        Strings(customerAdvances, "relatedCapabilities").Should().Equal(ErpCapabilities.SuppliersCredits);

        // Maestro de socios: operación compartida explícita, sin capacidad funcional principal.
        var partners = operations["GET /api/v1/master/business-partners"];
        partners.GetProperty("resolution").GetString().Should().Be("shared");
        partners.GetProperty("functionalCapability").ValueKind.Should().Be(JsonValueKind.Null);
        Strings(partners, "sharedCapabilities").Should().Equal(ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement);
        operations.Keys.Should().NotContain(k => k.Contains("/api/integration/", StringComparison.Ordinal));

        // ZH-PLATFORM-F3: sin ambigüedades; la consulta de asientos por documento de origen se acreditó al
        // diario por evidencia (mismo caso de uso y DTO que la lista de asientos).
        operations.Values.Should().NotContain(o => o.GetProperty("resolution").GetString() == "ambiguous");
        AssertFunctional(
            operations["GET /api/v1/accounting/journal-entries/by-source/{sourceModule}/{sourceDocumentId:guid}"],
            ErpCapabilities.AccountingJournal,
            "accredited"
        );

        // Integridad de la evidencia: cada declaración existe y sigue teniendo efecto en endpoints reales.
        foreach (var capability in KernelRegistry.Capabilities)
        {
            foreach (var declared in capability.Handlers)
                operations.Values.Should().Contain(
                    o => HandlerMatches(o.GetProperty("handler").GetString()!, declared)
                        && o.GetProperty("resolution").GetString() == "accredited"
                        && o.GetProperty("functionalCapability").GetString() == capability.Key,
                    $"{capability.Key} declara {declared}: debe acreditar al menos un endpoint real"
                );
            foreach (var declared in capability.SharedHandlers)
                operations.Values.Should().Contain(
                    o => HandlerMatches(o.GetProperty("handler").GetString()!, declared)
                        && o.GetProperty("resolution").GetString() == "shared"
                        && Strings(o, "sharedCapabilities").Contains(capability.Key),
                    $"{capability.Key} comparte {declared}: debe compartir al menos un endpoint real"
                );
        }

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

    private static bool HandlerMatches(string handler, string declared) =>
        declared.Contains('.') ? handler == declared : handler.StartsWith(declared + ".", StringComparison.Ordinal);

    private static void AssertFunctional(JsonElement operation, string capability, string resolution)
    {
        operation.GetProperty("functionalCapability").GetString().Should().Be(capability);
        operation.GetProperty("resolution").GetString().Should().Be(resolution);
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
