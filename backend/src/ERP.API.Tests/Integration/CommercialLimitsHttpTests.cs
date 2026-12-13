using System.Net;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F4-A — límites comerciales cuantitativos sobre HTTP real y PostgreSQL desechable
/// (ManagedSaaS; ZH protegido y exento). Cada prueba siembra su propio tenant: los conteos no dependen
/// del orden. Cubre conteos y aislamiento, usuario compartido, alta y reactivación al límite,
/// concurrencia por el último cupo, publicación concurrente de una reducción, rollback completo del
/// aprovisionamiento, validación de límites, estados comerciales y exención.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class CommercialLimitsHttpTests : IClassFixture<CommercialEntitlementsFixture>
{
    private const string Base = "/api/integration/v1";
    private const string Unlimited = "unlimited";
    private readonly CommercialEntitlementsFixture _f;
    private readonly Guid _actor = Guid.NewGuid();

    private static readonly string[] AllCommercial = KernelRegistry
        .Capabilities.Where(c => c.Kind == CapabilityKind.Commercial)
        .Select(c => c.Key)
        .ToArray();

    public CommercialLimitsHttpTests(CommercialEntitlementsFixture f) => _f = f;

    private sealed record Seed(Guid TenantId, Guid CompanyId, Guid AdminId, string AdminUsername);

    // ── Siembra ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Tenant con una empresa activa y su administrador: consumo inicial 1/1/0/0.</summary>
    private async Task<Seed> NewTenantAsync()
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var tenant = Tenant.Create("F4A", $"f4a-{Guid.NewGuid():N}", _actor);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        var company = Company.CreateManaged(tenant.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa F4A", createdBy: _actor);
        var admin = NewUser("f4aad");
        db.Companies.Add(company);
        db.IdentityUsers.Add(admin);
        await db.SaveChangesAsync();
        db.CompanyUserMemberships.Add(CompanyUserMembership.Create(company.Id, admin.Id, "Admin", null, _actor));
        await db.SaveChangesAsync();
        return new Seed(tenant.Id, company.Id, admin.Id, admin.Username);
    }

    private IdentityUser NewUser(string prefix) =>
        IdentityUser.Create($"{prefix}-{Guid.NewGuid():N}"[..14], "F4A", prefix, $"{prefix}-{Guid.NewGuid():N}@test.com", "TEST_PASSWORD_HASH", _actor);

    private async Task<Guid> AddCompanyAsync(Guid tenantId, bool active = true, bool operationallySuspended = false)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var company = Company.CreateManaged(tenantId, CompanyIdentityUpdateFixture.ValidRuc(), "Otra F4A", createdBy: _actor);
        company.IsActive = active;
        if (operationallySuspended)
            company.SuspendOperations();
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        return company.Id;
    }

    private async Task<Guid> AddUserAsync(Guid companyId, bool activeMembership = true, bool global = false)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var user = NewUser("f4aus");
        db.IdentityUsers.Add(user);
        await db.SaveChangesAsync();
        await AddMembershipAsync(companyId, user.Id, activeMembership);
        if (global)
        {
            db.GlobalUserRoles.Add(GlobalUserRole.Create(user.Id, "Admin", _actor));
            await db.SaveChangesAsync();
        }
        return user.Id;
    }

    private async Task AddMembershipAsync(Guid companyId, Guid userId, bool active = true, string role = "Admin")
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var membership = CompanyUserMembership.Create(companyId, userId, role, null, _actor);
        if (!active)
            membership.Deactivate(_actor);
        db.CompanyUserMemberships.Add(membership);
        await db.SaveChangesAsync();
    }

    private async Task<Guid> AddBranchAsync(Seed seed, bool active = true)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var branch = Branch.Create(
            tenantId: seed.TenantId, name: "Sucursal F4A", address: "", code: $"F4A-{Guid.NewGuid():N}"[..14],
            description: null, reference: null, postalCode: null, phone: null, secondaryPhone: null, email: null,
            website: null, managerName: null, managerPosition: null, managerEmail: null, managerPhone: null,
            countryId: null, provinceId: null, cantonId: null, parishId: null, latitude: null, longitude: null,
            openingDate: null, internalNotes: null, isMainBranch: false, createdBy: _actor, companyId: seed.CompanyId
        );
        if (!active)
            branch.Disable(_actor);
        db.Branches.Add(branch);
        await db.SaveChangesAsync();

        // Acceso explícito del administrador a la sucursal (operaciones con X-Branch-Id).
        var membership = await db.CompanyUserMemberships.IgnoreQueryFilters()
            .SingleAsync(m => m.CompanyId == seed.CompanyId && m.IdentityUserId == seed.AdminId);
        db.CompanyUserBranches.Add(CompanyUserBranch.Create(seed.TenantId, seed.CompanyId, membership.Id, branch.Id, _actor));
        await db.SaveChangesAsync();
        return branch.Id;
    }

    private async Task<Guid> AddWarehouseAsync(Seed seed, Guid branchId, bool active = true)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var warehouse = Warehouse.Create(
            tenantId: seed.TenantId, branchId: branchId, name: "Bodega F4A", code: $"WF4A-{Guid.NewGuid():N}"[..14],
            storageType: null, address: null, phone: null, email: null, manager: null, latitude: null, longitude: null,
            capacity: null, dailyDispatchGoal: null, createdBy: _actor, companyId: seed.CompanyId, isMain: false
        );
        if (!active)
            warehouse.Disable(_actor);
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();
        return warehouse.Id;
    }

    // ── Publicación y consumo ─────────────────────────────────────────────────────────────────

    private static object Limits(object companies, object users, object branches, object warehouses) =>
        new { companies, users, branches, warehouses };

    private Task<(HttpStatusCode Status, string? Code, JsonElement Root)> PublishAsync(
        Guid tenantId,
        object limits,
        string status = "active"
    ) =>
        _f.PublishAsync(
            tenantId,
            CommercialEntitlementsFixture.Body(_f.NextVersion(), status, AllCommercial, limits: limits)
        );

    private async Task ApplyLimitsAsync(Guid tenantId, object limits, string status = "active")
    {
        var (code, _, root) = await PublishAsync(tenantId, limits, status);
        code.Should().Be(HttpStatusCode.OK, root.ToString());
    }

    private async Task<JsonElement> UsageAsync(Guid tenantId)
    {
        using var client = _f.Integration();
        var (status, _, root) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{tenantId}/usage");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        return root.GetProperty("data");
    }

    private static JsonElement Resource(JsonElement usage, string name) =>
        usage.GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("resource").GetString() == name);

    private static int Used(JsonElement usage, string name) => Resource(usage, name).GetProperty("used").GetInt32();

    // data.errors lleva el texto del fallo; los motivos cerrados van separados por "; ".
    private static string[] Errors(JsonElement root) =>
        root.GetProperty("data").GetProperty("errors").EnumerateArray()
            .SelectMany(e => e.GetString()!.Split("; ", StringSplitOptions.RemoveEmptyEntries))
            .ToArray();

    // ── Operaciones humanas ───────────────────────────────────────────────────────────────────

    private HttpClient Admin(Seed seed, Guid? branchId = null)
    {
        var client = _f.Human(seed.TenantId, seed.AdminId, seed.CompanyId);
        if (branchId is { } branch)
            client.DefaultRequestHeaders.Add("X-Branch-Id", branch.ToString());
        return client;
    }

    private async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> CreateBranchAsync(Seed seed, bool isActive = true)
    {
        using var client = Admin(seed);
        return await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, "/api/v1/settings/branches",
            new { name = $"Sucursal {Guid.NewGuid():N}"[..20], address = "Av. F4A 1", isActive, isMainBranch = false });
    }

    private async Task<(HttpStatusCode Status, string? Code)> BranchActionAsync(Seed seed, Guid branchId, string action)
    {
        using var client = Admin(seed);
        var (status, code, _) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Patch, $"/api/v1/settings/branches/{branchId}/{action}");
        return (status, code);
    }

    private async Task<(HttpStatusCode Status, string? Code, string Username)> CreateUserAsync(Seed seed)
    {
        using var client = Admin(seed);
        var username = $"f4anu{Guid.NewGuid():N}"[..14];
        var (status, code, _) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, "/api/v1/admin/iam/users",
            new { username, firstName = "Nuevo", lastName = "F4A", email = $"{username}@test.com", password = "SyntheticF4a1!", role = "Admin" });
        return (status, code, username);
    }

    private async Task<bool> IdentityExistsAsync(string username)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        return await db.IdentityUsers.AsNoTracking().AnyAsync(u => u.Username == username);
    }

    private async Task<(HttpStatusCode Status, string? Code)> UpsertMembershipAsync(Seed actor, Guid companyId, string username)
    {
        using var client = _f.Human(actor.TenantId, actor.AdminId, companyId);
        var (status, code, _) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, "/api/v1/admin/iam/memberships",
            new { username, role = "Admin" });
        return (status, code);
    }

    private async Task<string> UsernameAsync(Guid userId)
    {
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        return (await db.IdentityUsers.AsNoTracking().SingleAsync(u => u.Id == userId)).Username;
    }

    private async Task<int> CountAsync(Guid tenantId, string table)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_f.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand($"SELECT count(*) FROM {table} WHERE tenant_id = @t", connection);
        command.Parameters.AddWithValue("t", tenantId);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    // ── Conteos reales y aislamiento ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Consumo_real_por_recurso_aislado_por_tenant_con_usuario_compartido_contado_una_vez()
    {
        var a = await NewTenantAsync();
        var b = await NewTenantAsync();

        // Empresas: activa + suspendida operativamente (cuenta) + inactiva (no cuenta) → 2.
        var suspended = await AddCompanyAsync(a.TenantId, operationallySuspended: true);
        await AddCompanyAsync(a.TenantId, active: false);
        // Usuarios: admin también en la segunda empresa (una sola vez), otro activo, uno revocado y uno
        // global (no cuentan) → 2.
        await AddMembershipAsync(suspended, a.AdminId);
        await AddUserAsync(suspended);
        await AddUserAsync(a.CompanyId, activeMembership: false);
        await AddUserAsync(a.CompanyId, global: true);
        // Sucursales y bodegas: activas cuentan, inactivas no.
        var branch = await AddBranchAsync(a);
        await AddBranchAsync(a, active: false);
        await AddWarehouseAsync(a, branch);
        await AddWarehouseAsync(a, branch, active: false);
        await ApplyLimitsAsync(a.TenantId, Limits(5, 5, Unlimited, 3));

        var usage = await UsageAsync(a.TenantId);
        usage.GetProperty("enforced").GetBoolean().Should().BeTrue();
        usage.GetProperty("allowsIncrease").GetBoolean().Should().BeTrue();
        Used(usage, "companies").Should().Be(2);
        Used(usage, "users").Should().Be(2);
        Used(usage, "branches").Should().Be(1);
        Used(usage, "warehouses").Should().Be(1);
        Resource(usage, "companies").GetProperty("available").GetInt32().Should().Be(3);
        Resource(usage, "branches").GetProperty("limit").GetString().Should().Be(Unlimited);
        Resource(usage, "branches").GetProperty("available").ValueKind.Should().Be(JsonValueKind.Null);
        Resource(usage, "warehouses").GetProperty("limit").GetInt32().Should().Be(3);

        // Otro tenant: solo lo suyo; sin proyección no autoriza incrementos.
        var other = await UsageAsync(b.TenantId);
        Used(other, "companies").Should().Be(1);
        Used(other, "users").Should().Be(1);
        Used(other, "branches").Should().Be(0);
        other.GetProperty("hasProjection").GetBoolean().Should().BeFalse();
        other.GetProperty("allowsIncrease").GetBoolean().Should().BeFalse();
        Resource(other, "companies").GetProperty("limit").ValueKind.Should().Be(JsonValueKind.Null);
        Resource(other, "companies").GetProperty("available").GetInt32().Should().Be(0);

        // Solo agregados: ninguna información operativa individual.
        usage.GetRawText().Should().NotContain(a.CompanyId.ToString()).And.NotContain(a.AdminUsername);
    }

    [Fact]
    public async Task Tenant_exento_de_ZH_no_esta_en_ambito_y_el_scope_de_uso_es_especifico()
    {
        using (var client = _f.Integration())
            (await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{_f.ZhTenant}/usage"))
                .Status.Should().Be(HttpStatusCode.NotFound);

        using var readOnly = _f.Integration(ERP.Application.Modules.Integration.Security.IntegrationScopes.EntitlementsRead);
        (await IntegrationSecurityFixture.SendAsync(readOnly, HttpMethod.Get, $"{Base}/tenants/{_f.TenantA}/usage"))
            .Status.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Validación de la publicación ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Limites_omitidos_nulos_o_invalidos_se_rechazan_y_cero_e_ilimitado_se_aceptan()
    {
        var seed = await NewTenantAsync();
        var raw = CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial);
        var withoutLimits = JsonSerializer.SerializeToNode(raw)!.AsObject();
        withoutLimits.Remove("limits");
        var (status, code, root) = await _f.PublishAsync(seed.TenantId, withoutLimits);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        code.Should().Be(ApiResponseCodes.Entitlements.Invalid);
        Errors(root).Should().Contain(["missing_limit:companies", "missing_limit:users", "missing_limit:branches", "missing_limit:warehouses"]);

        (status, _, root) = await PublishAsync(seed.TenantId, new { companies = 1, users = (int?)null, branches = 0, warehouses = Unlimited });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(root).Should().Equal("missing_limit:users");

        (status, _, root) = await PublishAsync(seed.TenantId, Limits(-1, 1.5, "infinite", true));
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(root).Should().Equal("invalid_limit:companies", "invalid_limit:users", "invalid_limit:branches", "invalid_limit:warehouses");

        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, 1, 0, Unlimited));
        using var client = _f.Integration();
        var (_, _, state) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Get, $"{Base}/tenants/{seed.TenantId}/entitlements");
        var limits = state.GetProperty("data").GetProperty("limits");
        limits.GetProperty("companies").GetString().Should().Be(Unlimited);
        limits.GetProperty("users").GetInt32().Should().Be(1);
        limits.GetProperty("branches").GetInt32().Should().Be(0);

        // Cero: ninguna sucursal.
        (await CreateBranchAsync(seed)).Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
    }

    [Fact]
    public async Task Limite_inferior_al_consumo_se_rechaza_sin_aplicar_y_el_cambio_de_limites_queda_en_historial()
    {
        var seed = await NewTenantAsync();

        // Sin proyección previa: tampoco se crea.
        var (status, _, root) = await PublishAsync(seed.TenantId, Limits(0, Unlimited, Unlimited, Unlimited));
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(root).Should().Equal("limit_below_usage:companies");
        (await UsageAsync(seed.TenantId)).GetProperty("hasProjection").GetBoolean().Should().BeFalse();

        await ApplyLimitsAsync(seed.TenantId, Limits(1, 1, Unlimited, Unlimited));
        var version = (await UsageAsync(seed.TenantId)).GetProperty("version").GetInt64();

        (status, _, root) = await PublishAsync(seed.TenantId, Limits(0, 0, Unlimited, Unlimited));
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        Errors(root).Should().Equal("limit_below_usage:companies", "limit_below_usage:users");
        (await UsageAsync(seed.TenantId)).GetProperty("version").GetInt64().Should().Be(version, "no se aplicó nada");

        // Solo cambian los límites: es un cambio efectivo (historial con los límites aplicados).
        await ApplyLimitsAsync(seed.TenantId, Limits(2, 1, Unlimited, Unlimited));
        using var scope = _f.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var changes = await db.TenantEntitlementProjectionChanges.AsNoTracking()
            .Where(c => c.TenantId == seed.TenantId).OrderBy(c => c.Version).ToListAsync();
        changes.Should().HaveCount(2);
        changes[^1].MaxCompanies.Should().Be(2);
        changes[^1].MaxBranches.Should().BeNull();
    }

    // ── Alta y reactivación al alcanzar el límite ─────────────────────────────────────────────

    [Fact]
    public async Task Sucursales_alta_y_reactivacion_al_limite_se_rechazan_y_editar_no_exige_cupo()
    {
        var seed = await NewTenantAsync();
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, 1, Unlimited));

        var first = await CreateBranchAsync(seed);
        first.Status.Should().Be(HttpStatusCode.Created, first.Root.ToString());
        var firstId = first.Root.GetProperty("data").GetProperty("id").GetGuid();

        var second = await CreateBranchAsync(seed);
        second.Status.Should().Be(HttpStatusCode.Conflict);
        second.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);

        // Creada inactiva: no consume. Habilitarla sí, y se rechaza.
        var inactive = await CreateBranchAsync(seed, isActive: false);
        inactive.Status.Should().Be(HttpStatusCode.Created, inactive.Root.ToString());
        var inactiveId = inactive.Root.GetProperty("data").GetProperty("id").GetGuid();
        (await BranchActionAsync(seed, inactiveId, "enable")).Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);

        // Editar una activa sin reactivarla no incrementa: permitido aunque el cupo esté lleno.
        using (var client = Admin(seed))
        {
            var edit = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Put, $"/api/v1/settings/branches/{firstId}",
                new { id = firstId, name = "Sucursal editada", address = "Av. F4A 9", isActive = true, isMainBranch = false });
            edit.Status.Should().Be(HttpStatusCode.OK, edit.Root.ToString());
        }

        // Liberar cupo: deshabilitar la primera permite reactivar la otra.
        (await BranchActionAsync(seed, firstId, "disable")).Status.Should().Be(HttpStatusCode.OK);
        (await BranchActionAsync(seed, inactiveId, "enable")).Status.Should().Be(HttpStatusCode.OK);
        Used(await UsageAsync(seed.TenantId), "branches").Should().Be(1);
        (await CountAsync(seed.TenantId, "branches")).Should().Be(2, "el rechazo no persistió la segunda");
    }

    [Fact]
    public async Task Bodegas_alta_y_reactivacion_al_limite_se_rechazan()
    {
        var seed = await NewTenantAsync();
        var branch = await AddBranchAsync(seed);
        var dormant = await AddWarehouseAsync(seed, branch, active: false);
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, Unlimited, 1));

        using var client = Admin(seed, branch);
        var created = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, "/api/v1/inventory/warehouses",
            new { branchId = branch, name = "Bodega F4A 1" });
        created.Status.Should().Be(HttpStatusCode.Created, created.Root.ToString());

        var rejected = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, "/api/v1/inventory/warehouses",
            new { branchId = branch, name = "Bodega F4A 2" });
        rejected.Status.Should().Be(HttpStatusCode.Conflict);
        rejected.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);

        var enable = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Patch, $"/api/v1/inventory/warehouses/{dormant}/enable");
        enable.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded, enable.Root.ToString());
        Used(await UsageAsync(seed.TenantId), "warehouses").Should().Be(1);
    }

    [Fact]
    public async Task Usuarios_alta_delegada_y_reactivacion_al_limite_se_rechazan_y_el_compartido_no_consume()
    {
        var seed = await NewTenantAsync();
        var second = await AddCompanyAsync(seed.TenantId);
        await AddMembershipAsync(second, seed.AdminId);
        var revoked = await AddUserAsync(seed.CompanyId, activeMembership: false);
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, 1, Unlimited, Unlimited));

        // Alta delegada (CreateSystemUserHandler → Upsert): rechazada y sin identidad huérfana.
        var create = await CreateUserAsync(seed);
        create.Status.Should().Be(HttpStatusCode.Conflict);
        create.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
        (await IdentityExistsAsync(create.Username)).Should().BeFalse("el alta completa se revierte");

        // Reactivación de una membresía revocada: también exige cupo.
        (await UpsertMembershipAsync(seed, seed.CompanyId, await UsernameAsync(revoked)))
            .Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);

        // El administrador ya consume: vincularlo a otra empresa del tenant no incrementa.
        var otherAdmin = await AddUserAsync(second);
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, 2, Unlimited, Unlimited));
        (await UpsertMembershipAsync(seed, seed.CompanyId, await UsernameAsync(otherAdmin)))
            .Status.Should().Be(HttpStatusCode.OK);
        Used(await UsageAsync(seed.TenantId), "users").Should().Be(2);

        // Con cupo, el alta delegada procede.
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, 3, Unlimited, Unlimited));
        var accepted = await CreateUserAsync(seed);
        accepted.Status.Should().Be(HttpStatusCode.OK, accepted.Code);
        (await IdentityExistsAsync(accepted.Username)).Should().BeTrue();
        Used(await UsageAsync(seed.TenantId), "users").Should().Be(3);
    }

    // ── Concurrencia ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dos_solicitudes_concurrentes_por_el_ultimo_cupo_solo_una_lo_obtiene()
    {
        var seed = await NewTenantAsync();
        await AddBranchAsync(seed);
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, 2, Unlimited));

        var outcomes = await Task.WhenAll(CreateBranchAsync(seed), CreateBranchAsync(seed), CreateBranchAsync(seed));

        outcomes.Count(o => o.Status == HttpStatusCode.Created).Should().Be(1);
        outcomes.Where(o => o.Status != HttpStatusCode.Created).Should()
            .OnlyContain(o => o.Code == ApiResponseCodes.Commercial.LimitExceeded);
        Used(await UsageAsync(seed.TenantId), "branches").Should().Be(2);
    }

    [Fact]
    public async Task Publicacion_concurrente_de_una_reduccion_frente_a_una_creacion_nunca_supera_el_limite()
    {
        for (var round = 0; round < 3; round++)
        {
            var seed = await NewTenantAsync();
            await AddBranchAsync(seed);
            await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, 2, Unlimited));

            var publish = PublishAsync(seed.TenantId, Limits(Unlimited, Unlimited, 1, Unlimited));
            var create = CreateBranchAsync(seed);
            await Task.WhenAll(publish, create);

            var published = publish.Result.Status == HttpStatusCode.OK;
            var created = create.Result.Status == HttpStatusCode.Created;
            (published ^ created).Should().BeTrue("exactamente una de las dos gana el bloqueo por tenant");
            if (published)
                create.Result.Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
            else
                Errors(publish.Result.Root).Should().Equal("limit_below_usage:branches");

            var usage = await UsageAsync(seed.TenantId);
            var limit = Resource(usage, "branches").GetProperty("limit").GetInt32();
            Used(usage, "branches").Should().BeLessThanOrEqualTo(limit);
        }
    }

    // ── Aprovisionamiento todo-o-nada ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("companies")]
    [InlineData("branches")]
    [InlineData("warehouses")]
    public async Task Aprovisionamiento_completo_se_revierte_si_un_recurso_obligatorio_excede_el_limite(string exhausted)
    {
        var seed = await NewTenantAsync();
        var usage = await UsageAsync(seed.TenantId);
        object Cap(string r) => r == exhausted ? Used(usage, r) : Unlimited;
        await ApplyLimitsAsync(seed.TenantId, Limits(Cap("companies"), Unlimited, Cap("branches"), Cap("warehouses")));
        var before = (await CountAsync(seed.TenantId, "company"), await CountAsync(seed.TenantId, "branches"), await CountAsync(seed.TenantId, "warehouses"));

        using var client = _f.Integration();
        var (status, code, root) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, $"{Base}/companies",
            new
            {
                tenantId = seed.TenantId,
                taxId = CompanyIdentityUpdateFixture.ValidRuc(),
                legalName = "Aprovisionada F4A",
                mainAddress = "Av. F4A 2",
                createdByUserId = seed.AdminId,
                creatorRole = "Admin",
            });

        status.Should().Be(HttpStatusCode.Conflict, root.ToString());
        code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
        (await CountAsync(seed.TenantId, "company"), await CountAsync(seed.TenantId, "branches"), await CountAsync(seed.TenantId, "warehouses"))
            .Should().Be(before, "empresa, sucursal y bodega obligatorias se revierten juntas");

        // Con cupo suficiente, el mismo aprovisionamiento consume exactamente 1/0/1/1.
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, Unlimited, Unlimited));
        var (ok, _, okRoot) = await IntegrationSecurityFixture.SendAsync(client, HttpMethod.Post, $"{Base}/companies",
            new
            {
                tenantId = seed.TenantId,
                taxId = CompanyIdentityUpdateFixture.ValidRuc(),
                legalName = "Aprovisionada F4A",
                mainAddress = "Av. F4A 2",
                createdByUserId = seed.AdminId,
                creatorRole = "Admin",
            });
        ok.Should().Be(HttpStatusCode.Created, okRoot.ToString());
        var after = await UsageAsync(seed.TenantId);
        Used(after, "companies").Should().Be(Used(usage, "companies") + 1);
        Used(after, "users").Should().Be(Used(usage, "users"), "el creador ya consumía");
        Used(after, "branches").Should().Be(Used(usage, "branches") + 1);
        Used(after, "warehouses").Should().Be(Used(usage, "warehouses") + 1);
    }

    // ── Estados comerciales y exención (control real dentro de una transacción real) ──────────

    private async Task<Exception?> TryIncreaseAsync(Guid tenantId, CommercialResource resource)
    {
        using var scope = _f.App.Services.CreateScope();
        var guard = scope.ServiceProvider.GetRequiredService<ICommercialLimitGuard>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(ct => guard.EnsureCanIncreaseAsync(tenantId, resource, ct));
            return null;
        }
        catch (CommercialLimitExceededException ex)
        {
            return ex;
        }
    }

    private async Task SetValidityAsync(Guid tenantId, TimeSpan expiresFromNow)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_f.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "UPDATE tenant_entitlement_projections SET issued_at_utc = now() + @e - interval '48 hours', expires_at_utc = now() + @e WHERE tenant_id = @t",
            connection
        );
        command.Parameters.AddWithValue("e", expiresFromNow);
        command.Parameters.AddWithValue("t", tenantId);
        (await command.ExecuteNonQueryAsync()).Should().Be(1);
    }

    [Theory]
    [InlineData("restricted")]
    [InlineData("suspended")]
    public async Task Estado_restringido_o_suspendido_no_admite_incrementos(string status)
    {
        var seed = await NewTenantAsync();
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, Unlimited, Unlimited), status);

        var rejection = await TryIncreaseAsync(seed.TenantId, CommercialResource.Branches);

        rejection.Should().BeOfType<CommercialLimitExceededException>()
            .Which.ApiCode.Should().Be(ApiResponseCodes.Commercial.LimitUnavailable);
        (await UsageAsync(seed.TenantId)).GetProperty("allowsIncrease").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Proyeccion_ausente_no_admite_incrementos_y_la_vencida_solo_dentro_de_la_contingencia()
    {
        var missing = await NewTenantAsync();
        (await TryIncreaseAsync(missing.TenantId, CommercialResource.Companies)).Should()
            .BeOfType<CommercialLimitExceededException>().Which.ApiCode.Should().Be(ApiResponseCodes.Commercial.LimitUnavailable);

        var seed = await NewTenantAsync();
        await ApplyLimitsAsync(seed.TenantId, Limits(Unlimited, Unlimited, Unlimited, Unlimited));
        await SetValidityAsync(seed.TenantId, TimeSpan.FromHours(-1)); // vencida, dentro de las 72 h
        (await TryIncreaseAsync(seed.TenantId, CommercialResource.Branches)).Should().BeNull();

        await SetValidityAsync(seed.TenantId, TimeSpan.FromHours(-100)); // contingencia agotada
        (await TryIncreaseAsync(seed.TenantId, CommercialResource.Branches)).Should()
            .BeOfType<CommercialLimitExceededException>().Which.ApiCode.Should().Be(ApiResponseCodes.Commercial.LimitUnavailable);
    }

    [Fact]
    public async Task Tenant_exento_no_tiene_restricciones_cuantitativas_aun_sin_proyeccion()
    {
        (await TryIncreaseAsync(_f.ZhTenant, CommercialResource.Companies)).Should().BeNull();
        (await TryIncreaseAsync(_f.ZhTenant, CommercialResource.Users)).Should().BeNull();
    }
}
