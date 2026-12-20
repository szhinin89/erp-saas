using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using FluentAssertions;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F6-A — validación transversal ManagedSaaS sobre UN tenant aprovisionado por la integración
/// (F4-B), no sembrado: tras la activación, el mismo tenant queda bajo el techo comercial (F3), los límites
/// cuantitativos (F4-A) y la continuidad ante suspensión y recuperación (F3), sin afectar a otros tenants.
/// Platform se simula con la identidad técnica administrativa de F2; HTTP y PostgreSQL reales (fixture F3).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PlatformManagedSaasLifecycleHttpTests : IClassFixture<CommercialEntitlementsFixture>
{
    private const string Base = "/api/integration/v1";
    private const string Password = "Clave-Segura-2026";
    private readonly CommercialEntitlementsFixture _f;

    public PlatformManagedSaasLifecycleHttpTests(CommercialEntitlementsFixture f) => _f = f;

    private static object Limits(object companies, object users, object branches, object warehouses) =>
        new { companies, users, branches, warehouses };

    private async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> IntegrationAsync(
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var client = _f.Integration();
        return await IntegrationSecurityFixture.SendAsync(client, method, path, body);
    }

    private async Task<JsonElement> UsageAsync(Guid tenantId)
    {
        var (status, _, root) = await IntegrationAsync(HttpMethod.Get, $"{Base}/tenants/{tenantId}/usage");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        return root.GetProperty("data");
    }

    private static int Used(JsonElement usage, string resource) =>
        usage.GetProperty("resources").EnumerateArray()
            .Single(r => r.GetProperty("resource").GetString() == resource).GetProperty("used").GetInt32();

    private async Task PublishOkAsync(Guid tenantId, string status, string[] capabilities, object limits)
    {
        var (code, _, root) = await _f.PublishAsync(
            tenantId, CommercialEntitlementsFixture.Body(_f.NextVersion(), status, capabilities, limits: limits));
        code.Should().Be(HttpStatusCode.OK, root.ToString());
    }

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> CreateBranchAsync(HttpClient admin) =>
        await IntegrationSecurityFixture.SendAsync(admin, HttpMethod.Post, "/api/v1/settings/branches",
            new { name = $"Sucursal {Guid.NewGuid():N}"[..20], address = "Av. F6 1", isActive = true, isMainBranch = false });

    private static bool IsCommercialDenial((HttpStatusCode Status, string? Code) r) =>
        r.Status == HttpStatusCode.Forbidden
        && r.Code is ApiResponseCodes.Commercial.CapabilityUnavailable or ApiResponseCodes.Commercial.AccessRestricted;

    [Fact]
    public async Task Tenant_aprovisionado_opera_bajo_su_techo_sus_limites_y_su_continuidad_comercial()
    {
        // ── 1. Aprovisionamiento por la integración, con el plan de facturación y límites 1/1/1/1 ──────────
        var plan = CommercialEntitlementsFixture.InvoicingPlan;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var username = $"f6a-{suffix}";
        var (startStatus, _, started) = await IntegrationAsync(HttpMethod.Post, $"{Base}/provisioning", new
        {
            idempotencyKey = Guid.NewGuid(),
            tenant = new { name = "Cliente F6A", slug = $"f6a-{suffix}", preferredLanguage = "es" },
            company = new { taxId = CompanyIdentityUpdateFixture.ValidRuc(), legalName = "Empresa F6A", mainAddress = "Av. Principal 123" },
            administrator = new { username, email = $"{username}@test.com", firstName = "Ana", lastName = "Admin" },
            entitlements = CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", plan, limits: Limits(1, 1, 1, 1)),
        });
        startStatus.Should().Be(HttpStatusCode.OK, started.ToString());
        var data = started.GetProperty("data");
        var id = data.GetProperty("id").GetGuid();
        var tenantId = data.GetProperty("tenantId").GetGuid();
        var companyId = data.GetProperty("companyId").GetGuid();
        var adminId = data.GetProperty("administratorUserId").GetGuid();

        var (inviteStatus, _, invitation) = await IntegrationAsync(HttpMethod.Post, $"{Base}/provisioning/{id}/invitation");
        inviteStatus.Should().Be(HttpStatusCode.OK, invitation.ToString());
        var token = invitation.GetProperty("data").GetProperty("token").GetString()!;
        using (var anonymous = _f.App.CreateClient())
        using (var accepted = await anonymous.PostAsJsonAsync("/api/v1/auth/accept-invitation", new { token, newPassword = Password }))
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        var (activateStatus, _, activated) = await IntegrationAsync(HttpMethod.Post, $"{Base}/provisioning/{id}/activate");
        activateStatus.Should().Be(HttpStatusCode.OK, activated.ToString());
        using (var anonymous = _f.App.CreateClient())
        using (var login = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { username, password = Password }))
            login.StatusCode.Should().Be(HttpStatusCode.OK, "el administrador invitado accede tras la activación");

        using var admin = _f.Human(tenantId, adminId, companyId);

        // ── 2. Techo comercial aplicado al Admin del tenant aprovisionado ────────────────────────────────
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/sales"))
            .Should().BeFalse("facturación contratada");
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/accounting/reports/trial-balance"))
            .Should().Be((HttpStatusCode.Forbidden, ApiResponseCodes.Commercial.CapabilityUnavailable), "contabilidad no contratada");
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/purchases")).Code
            .Should().Be(ApiResponseCodes.Commercial.CapabilityUnavailable, "compras no contratadas");

        // ── 3. Límites: los recursos del aprovisionamiento ya consumen el cupo ───────────────────────────
        var usage = await UsageAsync(tenantId);
        Used(usage, "companies").Should().Be(1);
        Used(usage, "users").Should().Be(1);
        Used(usage, "branches").Should().Be(1);
        var rejected = await CreateBranchAsync(admin);
        rejected.Status.Should().Be(HttpStatusCode.Conflict, rejected.Root.ToString());
        rejected.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
        Used(await UsageAsync(tenantId), "branches").Should().Be(1, "el rechazo no persiste la sucursal");

        // ── 4. Suspensión expresa: bloquea operaciones nuevas, conserva consulta, seguridad y continuidad ─
        await PublishOkAsync(tenantId, "suspended", plan, Limits(1, 1, 2, 1));
        (await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Code
            .Should().Be(ApiResponseCodes.Commercial.AccessRestricted);
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/sales"))
            .Should().BeFalse("consulta histórica");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/ride/regenerate"))
            .Should().BeFalse("continuidad de documentos existentes");
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Get, "/api/v1/admin/iam/profiles"))
            .Should().BeFalse("seguridad");
        (await UsageAsync(tenantId)).GetProperty("allowsIncrease").GetBoolean().Should().BeFalse();
        (await CreateBranchAsync(admin)).Code.Should().BeOneOf(
            [ApiResponseCodes.Commercial.LimitUnavailable, ApiResponseCodes.Commercial.AccessRestricted],
            "aun con cupo publicado, la suspensión no admite incrementos");
        Used(await UsageAsync(tenantId), "branches").Should().Be(1);

        // ── 5. Recuperación automática con una publicación posterior válida ──────────────────────────────
        await PublishOkAsync(tenantId, "active", plan, Limits(1, 1, 2, 1));
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(admin, HttpMethod.Post, "/api/v1/sales")).Should().BeFalse();
        var created = await CreateBranchAsync(admin);
        created.Status.Should().Be(HttpStatusCode.Created, created.Root.ToString());
        Used(await UsageAsync(tenantId), "branches").Should().Be(2);
        (await CreateBranchAsync(admin)).Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded, "nuevo límite alcanzado");

        // ── 6. Aislamiento: nada de lo anterior alteró a otros tenants ───────────────────────────────────
        var (_, _, otherState) = await IntegrationAsync(HttpMethod.Get, $"{Base}/tenants/{_f.TenantB}/entitlements");
        otherState.GetProperty("data").GetProperty("hasProjection").GetBoolean().Should().BeFalse();
        using var zh = _f.AdminOfZh();
        IsCommercialDenial(await CommercialEntitlementsFixture.CallAsync(zh, HttpMethod.Get, "/api/v1/sales"))
            .Should().BeFalse("tenant propio de ZH exento");
    }
}
