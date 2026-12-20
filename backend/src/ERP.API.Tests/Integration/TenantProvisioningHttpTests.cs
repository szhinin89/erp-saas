using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Provisioning;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F4-B — aprovisionamiento automatizado sobre HTTP real y PostgreSQL desechable (ManagedSaaS):
/// flujo integral, idempotencia y concurrencia, conflicto de clave, recuperación tras fallos de etapa,
/// rollback por límite insuficiente, bloqueo del acceso operativo, invitaciones (reemisión, vencimiento,
/// reutilización, concurrencia), activación idempotente sin rehabilitación, ámbito y ausencia de secretos.
/// Cada prueba usa su propio slug, RUC e identidad: no dependen del orden.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class TenantProvisioningHttpTests : IClassFixture<CommercialEntitlementsFixture>
{
    private const string Base = "/api/integration/v1/provisioning";
    private const string Password = "Clave-Segura-2026";
    private readonly CommercialEntitlementsFixture _f;

    private static readonly string[] AllCommercial = KernelRegistry
        .Capabilities.Where(c => c.Kind == CapabilityKind.Commercial)
        .Select(c => c.Key)
        .ToArray();

    public TenantProvisioningHttpTests(CommercialEntitlementsFixture f) => _f = f;

    // ── Solicitudes ───────────────────────────────────────────────────────────────────────────

    private sealed record Req(Guid Key, string Slug, string Username, string Email, object Body);

    private Req NewRequest(object? limits = null, string status = "active", Guid? key = null, string? slug = null, string? email = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var k = key ?? Guid.NewGuid();
        var s = slug ?? $"f4b-{suffix}";
        var username = $"f4b-{suffix}";
        var mail = email ?? $"f4b-{suffix}@test.com";
        var body = new
        {
            idempotencyKey = k,
            tenant = new { name = "Cliente F4B", slug = s, preferredLanguage = "es" },
            company = new
            {
                taxId = CompanyIdentityUpdateFixture.ValidRuc(),
                legalName = "Empresa F4B",
                mainAddress = "Av. Principal 123",
            },
            administrator = new { username, email = mail, firstName = "Ana", lastName = "Admin" },
            entitlements = CommercialEntitlementsFixture.Body(_f.NextVersion(), status, AllCommercial, limits: limits),
        };
        return new Req(k, s, username, mail, body);
    }

    private static object Limits(object companies, object users, object branches, object warehouses) =>
        new { companies, users, branches, warehouses };

    private async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        HttpClient? client = null
    )
    {
        using var owned = client is null ? _f.Integration() : null;
        return await IntegrationSecurityFixture.SendAsync(client ?? owned!, method, path, body);
    }

    private async Task<JsonElement> StartOkAsync(Req req)
    {
        var (status, _, root) = await SendAsync(HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        return root.GetProperty("data");
    }

    private async Task<string> InviteOkAsync(Guid id)
    {
        using var client = _f.Integration();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Base}/{id}/invitation") { Content = JsonContent.Create(new { }) };
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        response.Headers.CacheControl!.NoStore.Should().BeTrue("el token solo viaja en esta respuesta");
        var data = JsonDocument.Parse(text).RootElement.GetProperty("data");
        data.GetProperty("expiresAtUtc").GetDateTime().Should().BeCloseTo(DateTime.UtcNow.AddHours(24), TimeSpan.FromMinutes(2));
        return data.GetProperty("token").GetString()!;
    }

    private async Task<(HttpStatusCode Status, string? Code)> AcceptAsync(string token, string password = Password)
    {
        using var client = _f.App.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new { token, newPassword = password });
        var text = await response.Content.ReadAsStringAsync();
        string? code = null;
        if (text.TrimStart().StartsWith('{') && JsonDocument.Parse(text).RootElement.TryGetProperty("code", out var c))
            code = c.GetString();
        return (response.StatusCode, code);
    }

    private async Task<HttpStatusCode> LoginAsync(string username, string password = Password)
    {
        using var client = _f.App.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        return response.StatusCode;
    }

    private async Task<JsonElement> StatusAsync(Guid id)
    {
        var (status, _, root) = await SendAsync(HttpMethod.Get, $"{Base}/{id}");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        return root.GetProperty("data");
    }

    private async Task<Guid> ReadyForActivationAsync(Req req)
    {
        var id = (await StartOkAsync(req)).GetProperty("id").GetGuid();
        var token = await InviteOkAsync(id);
        (await AcceptAsync(token)).Status.Should().Be(HttpStatusCode.OK);
        return id;
    }

    private async Task<T> DbAsync<T>(Func<ErpDbContext, Task<T>> query)
    {
        using var scope = _f.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }

    private Task<Tenant?> TenantBySlugAsync(string slug) =>
        DbAsync(db => db.Tenants.IgnoreQueryFilters().SingleOrDefaultAsync(t => t.Slug == slug));

    private Task<List<TenantProvisioningEvent>> EventsAsync(Guid id) =>
        DbAsync(db => db.TenantProvisioningEvents.Where(e => e.ProvisioningId == id).OrderBy(e => e.OccurredAtUtc).ToListAsync());

    private static string[] Errors(JsonElement root) =>
        root.GetProperty("data").GetProperty("errors").EnumerateArray()
            .SelectMany(e => e.GetString()!.Split("; ", StringSplitOptions.RemoveEmptyEntries))
            .ToArray();

    // ── Flujo integral ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Flujo_integral_prepara_bloqueado_invita_establece_credenciales_y_activa()
    {
        var req = NewRequest(Limits(1, 1, 1, 1));
        var started = await StartOkAsync(req);
        var id = started.GetProperty("id").GetGuid();
        started.GetProperty("stage").GetString().Should().Be("administrator_ready");
        started.GetProperty("operationalAccessEnabled").GetBoolean().Should().BeFalse();
        started.GetProperty("invitationStatus").GetString().Should().Be("none");
        var tenantId = started.GetProperty("tenantId").GetGuid();
        var companyId = started.GetProperty("companyId").GetGuid();
        var adminId = started.GetProperty("administratorUserId").GetGuid();

        // Tenant inactivo (bloqueo operativo), empresa con bootstrap oficial y administrador nuevo con
        // membresía Admin y acceso a la sucursal principal; los recursos obligatorios consumen cupo (1/1/1/1).
        (await TenantBySlugAsync(req.Slug))!.IsActive.Should().BeFalse();
        var membership = await DbAsync(db => db.CompanyUserMemberships.IgnoreQueryFilters()
            .SingleAsync(m => m.CompanyId == companyId && m.IdentityUserId == adminId));
        membership.Role.Should().Be("Admin");
        membership.IsActive.Should().BeTrue();
        (await DbAsync(db => db.CompanyUserBranches.IgnoreQueryFilters().CountAsync(b => b.CompanyUserMembershipId == membership.Id)))
            .Should().Be(1);
        (await DbAsync(db => db.Branches.IgnoreQueryFilters().CountAsync(b => b.CompanyId == companyId && b.IsMainBranch)))
            .Should().Be(1);
        (await DbAsync(db => db.TenantEntitlementProjections.CountAsync(p => p.TenantId == tenantId))).Should().Be(1);

        // Sin credenciales ni activación no hay acceso.
        (await LoginAsync(req.Username)).Should().Be(HttpStatusCode.Unauthorized);
        var early = await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate");
        early.Status.Should().Be(HttpStatusCode.Conflict);
        early.Code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);

        var token = await InviteOkAsync(id);
        (await StatusAsync(id)).GetProperty("invitationStatus").GetString().Should().Be("pending");
        (await AcceptAsync(token)).Status.Should().Be(HttpStatusCode.OK);
        var afterAccept = await StatusAsync(id);
        afterAccept.GetProperty("stage").GetString().Should().Be("credentials_established");
        afterAccept.GetProperty("invitationStatus").GetString().Should().Be("accepted");

        // Credenciales establecidas pero tenant aún bloqueado: el login no emite sesión.
        (await LoginAsync(req.Username)).Should().Be(HttpStatusCode.Unauthorized);

        var (status, _, root) = await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        root.GetProperty("data").GetProperty("stage").GetString().Should().Be("activated");
        root.GetProperty("data").GetProperty("operationalAccessEnabled").GetBoolean().Should().BeTrue();
        (await TenantBySlugAsync(req.Slug))!.IsActive.Should().BeTrue();
        (await LoginAsync(req.Username)).Should().Be(HttpStatusCode.OK);

        // Auditoría persistente de cada transición, con actor y correlación, sin secretos.
        var events = await EventsAsync(id);
        events.Select(e => e.EventType).Should().ContainInOrder(
            TenantProvisioningEvents.Requested,
            TenantProvisioningEvents.StageCompleted,
            TenantProvisioningEvents.InvitationIssued,
            TenantProvisioningEvents.InvitationAccepted,
            TenantProvisioningEvents.Activated
        );
        // El único fallo es la activación anticipada (sin credenciales), auditada como rechazo.
        events.Where(e => e.Outcome == TenantProvisioningEvents.Failure).Should().ContainSingle()
            .Which.Should().Match<TenantProvisioningEvent>(e =>
                e.EventType == TenantProvisioningEvents.ActivationRejected && e.Reason == "credentials_pending");
        events.Single(e => e.EventType == TenantProvisioningEvents.InvitationAccepted).ActorKind.Should().Be(TenantProvisioningEvent.ActorUser);
        events.Single(e => e.EventType == TenantProvisioningEvents.Activated).ActorId.Should().Be(IntegrationTestSecurity.AdminActorId);
    }

    [Fact]
    public async Task Consultas_auditoria_y_logs_nunca_exponen_el_token_ni_su_hash()
    {
        var req = NewRequest();
        var id = (await StartOkAsync(req)).GetProperty("id").GetGuid();
        var token = await InviteOkAsync(id);
        var hash = await DbAsync(db => db.TenantProvisioningInvitations.Where(i => i.ProvisioningId == id).Select(i => i.TokenHash).SingleAsync());
        hash.Should().NotBe(token, "solo se persiste el hash");

        var (_, _, status) = await SendAsync(HttpMethod.Get, $"{Base}/{id}");
        var replay = await SendAsync(HttpMethod.Post, Base, req.Body);
        foreach (var text in new[] { status.ToString(), replay.Root.ToString(), _f.Logs.AllText() })
        {
            text.Should().NotContain(token);
            text.Should().NotContain(hash);
        }
        foreach (var e in await EventsAsync(id))
            $"{e.Reason}|{e.CorrelationId}|{e.ClientId}".Should().NotContain(token).And.NotContain(hash);
    }

    // ── Idempotencia y concurrencia ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Misma_clave_y_contenido_recupera_el_mismo_proceso_y_otro_contenido_es_conflicto()
    {
        var req = NewRequest();
        var first = await StartOkAsync(req);
        var second = await StartOkAsync(req);
        second.GetProperty("id").GetGuid().Should().Be(first.GetProperty("id").GetGuid());
        second.GetProperty("tenantId").GetGuid().Should().Be(first.GetProperty("tenantId").GetGuid());
        second.GetProperty("attemptCount").GetInt32().Should().Be(2);

        var other = NewRequest(key: req.Key);
        var (status, code, _) = await SendAsync(HttpMethod.Post, Base, other.Body);
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Provisioning.IdempotencyConflict);
        (await TenantBySlugAsync(other.Slug)).Should().BeNull("un conflicto no crea recursos");
        (await EventsAsync(first.GetProperty("id").GetGuid()))
            .Should().Contain(e => e.EventType == TenantProvisioningEvents.IdempotencyConflict && e.Outcome == TenantProvisioningEvents.Failure);
    }

    [Fact]
    public async Task Solicitudes_simultaneas_no_duplican_tenant_empresa_ni_administrador()
    {
        var req = NewRequest();
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(HttpMethod.Post, Base, req.Body)));
        results.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, string.Join("\n", results.Select(r => r.Root.ToString())));
        results.Select(r => r.Root.GetProperty("data").GetProperty("id").GetGuid()).Distinct().Should().ContainSingle();

        var tenant = await TenantBySlugAsync(req.Slug);
        tenant.Should().NotBeNull();
        (await DbAsync(db => db.Tenants.IgnoreQueryFilters().CountAsync(t => t.Slug == req.Slug))).Should().Be(1);
        (await DbAsync(db => db.Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenant!.Id))).Should().Be(1);
        (await DbAsync(db => db.IdentityUsers.IgnoreQueryFilters().CountAsync(u => u.UsernameNormalized == req.Username))).Should().Be(1);
        (await DbAsync(db => db.TenantProvisionings.CountAsync(p => p.IdempotencyKey == req.Key))).Should().Be(1);
    }

    // ── Recuperación y rollback ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Limite_insuficiente_revierte_empresa_bootstrap_y_administrador_y_se_recupera_al_reintentar()
    {
        var req = NewRequest(Limits(1, 0, Unlimited, Unlimited));
        var (status, code, _) = await SendAsync(HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);

        var tenant = (await TenantBySlugAsync(req.Slug))!;
        tenant.IsActive.Should().BeFalse("el bloqueo operativo se mantiene ante el fallo");
        (await DbAsync(db => db.Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenant.Id))).Should().Be(0);
        (await DbAsync(db => db.Branches.IgnoreQueryFilters().CountAsync(b => b.TenantId == tenant.Id))).Should().Be(0);
        (await DbAsync(db => db.Warehouses.IgnoreQueryFilters().CountAsync(w => w.TenantId == tenant.Id))).Should().Be(0);
        (await DbAsync(db => db.IdentityUsers.IgnoreQueryFilters().CountAsync(u => u.UsernameNormalized == req.Username))).Should().Be(0);

        var provisioning = await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key));
        provisioning.Stage.Should().Be(TenantProvisioningStage.EntitlementsPublished, "se conservan solo las etapas confirmadas");
        provisioning.LastFailureCode.Should().Contain(ApiResponseCodes.Commercial.LimitExceeded);
        (await EventsAsync(provisioning.Id)).Should().Contain(e =>
            e.EventType == TenantProvisioningEvents.StageFailed && e.Reason!.StartsWith("administrator_ready:"));

        // Platform amplía los derechos (versión posterior) y reintenta la MISMA solicitud: continúa desde la etapa 4.
        var (published, _, root) = await _f.PublishAsync(
            tenant.Id,
            CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial, limits: CommercialEntitlementsFixture.UnlimitedLimits)
        );
        published.Should().Be(HttpStatusCode.OK, root.ToString());
        var resumed = await StartOkAsync(req);
        resumed.GetProperty("stage").GetString().Should().Be("administrator_ready");
        resumed.GetProperty("tenantId").GetGuid().Should().Be(tenant.Id);
        resumed.GetProperty("lastFailureCode").ValueKind.Should().Be(JsonValueKind.Null);
        (await DbAsync(db => db.Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenant.Id))).Should().Be(1);
    }

    [Fact]
    public async Task Fallo_tras_publicar_la_proyeccion_se_recupera_sin_duplicar_y_preserva_SEC06()
    {
        var req = NewRequest();
        _f.Invalidator.FailCompleteForEntitlements = true;
        try
        {
            var (status, code, _) = await SendAsync(HttpMethod.Post, Base, req.Body);
            status.Should().Be(HttpStatusCode.ServiceUnavailable);
            code.Should().Be(ApiResponseCodes.Access.PermissionsInvalidationIncomplete);
        }
        finally
        {
            _f.Invalidator.FailCompleteForEntitlements = false;
        }

        var tenant = (await TenantBySlugAsync(req.Slug))!;
        var provisioning = await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key));
        provisioning.Stage.Should().Be(TenantProvisioningStage.TenantCreated);

        var resumed = await StartOkAsync(req);
        resumed.GetProperty("stage").GetString().Should().Be("administrator_ready");
        (await DbAsync(db => db.TenantEntitlementProjections.CountAsync(p => p.TenantId == tenant.Id))).Should().Be(1);
        (await DbAsync(db => db.Tenants.IgnoreQueryFilters().CountAsync(t => t.Slug == req.Slug))).Should().Be(1);
    }

    [Fact]
    public async Task Nunca_adopta_recursos_existentes_por_slug_o_correo()
    {
        var existing = Tenant.Create("Existente", $"f4b-taken-{Guid.NewGuid():N}"[..24], Guid.NewGuid());
        await DbAsync(async db => { db.Tenants.Add(existing); return await db.SaveChangesAsync(); });
        var bySlug = NewRequest(slug: existing.Slug);
        var (status, code, root) = await SendAsync(HttpMethod.Post, Base, bySlug.Body);
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Provisioning.ResourceConflict);
        Errors(root).Should().Contain("tenant_slug_unavailable");
        (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == bySlug.Key)))
            .TenantId.Should().BeNull();

        var mail = $"f4b-mail-{Guid.NewGuid():N}@test.com";
        await DbAsync(async db =>
        {
            db.IdentityUsers.Add(IdentityUser.Create($"f4bm-{Guid.NewGuid():N}"[..14], "Otro", "Usuario", mail, "TEST_PASSWORD_HASH", Guid.NewGuid()));
            return await db.SaveChangesAsync();
        });
        var byEmail = NewRequest(email: mail);
        (status, code, root) = await SendAsync(HttpMethod.Post, Base, byEmail.Body);
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Provisioning.ResourceConflict);
        Errors(root).Should().Contain("administrator_identity_unavailable");
        var tenant = (await TenantBySlugAsync(byEmail.Slug))!;
        tenant.IsActive.Should().BeFalse();
        (await DbAsync(db => db.Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenant.Id))).Should().Be(0);
    }

    [Fact]
    public async Task Solicitud_invalida_se_rechaza_sin_registrar_nada()
    {
        var key = Guid.NewGuid();
        var (status, code, root) = await SendAsync(HttpMethod.Post, Base, new
        {
            idempotencyKey = key,
            tenant = new { name = "X", slug = "f4b-invalid" },
            company = new { taxId = "123", legalName = "X", mainAddress = "Y" },
            administrator = new { username = "con espacio", email = "no-es-correo", firstName = "A", lastName = "B" },
        });
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        code.Should().Be(ApiResponseCodes.Provisioning.Invalid);
        Errors(root).Should().Contain(["invalid_company_tax_id", "invalid_administrator", "missing_entitlements"]);
        (await DbAsync(db => db.TenantProvisionings.CountAsync(p => p.IdempotencyKey == key))).Should().Be(0);
    }

    // ── Invitaciones ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Reemision_revoca_la_anterior_y_cada_token_es_de_un_solo_uso()
    {
        var id = (await StartOkAsync(NewRequest())).GetProperty("id").GetGuid();
        var first = await InviteOkAsync(id);
        var second = await InviteOkAsync(id);
        second.Should().NotBe(first);

        var revoked = await AcceptAsync(first);
        revoked.Status.Should().Be(HttpStatusCode.BadRequest);
        revoked.Code.Should().Be(ApiResponseCodes.Provisioning.InvitationInvalid);

        (await AcceptAsync(second)).Status.Should().Be(HttpStatusCode.OK);
        var reused = await AcceptAsync(second, "Otra-Clave-2026x");
        reused.Code.Should().Be(ApiResponseCodes.Provisioning.InvitationInvalid);

        var afterAccept = await SendAsync(HttpMethod.Post, $"{Base}/{id}/invitation");
        afterAccept.Status.Should().Be(HttpStatusCode.Conflict);
        afterAccept.Code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);

        (await AcceptAsync("token-inexistente")).Code.Should().Be(ApiResponseCodes.Provisioning.InvitationInvalid);
        (await EventsAsync(id)).Should().Contain(e => e.EventType == TenantProvisioningEvents.InvitationRevoked)
            .And.Contain(e => e.EventType == TenantProvisioningEvents.InvitationRejected && e.Outcome == TenantProvisioningEvents.Failure);
    }

    [Fact]
    public async Task Invitacion_vencida_se_rechaza_y_aceptaciones_concurrentes_solo_ganan_una_vez()
    {
        var id = (await StartOkAsync(NewRequest())).GetProperty("id").GetGuid();
        var expired = await InviteOkAsync(id);
        await DbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE tenant_provisioning_invitations SET created_at_utc = now() - interval '2 days', expires_at_utc = now() - interval '1 day' WHERE provisioning_id = {id}"));
        (await AcceptAsync(expired)).Code.Should().Be(ApiResponseCodes.Provisioning.InvitationInvalid);
        (await StatusAsync(id)).GetProperty("invitationStatus").GetString().Should().Be("expired");

        var token = await InviteOkAsync(id);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => AcceptAsync(token, $"Clave-Concurrente-{i}x")));
        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1);
        results.Where(r => r.Status != HttpStatusCode.OK).Should().OnlyContain(r => r.Code == ApiResponseCodes.Provisioning.InvitationInvalid);
    }

    [Fact]
    public async Task Invitacion_exige_administrador_preparado()
    {
        var req = NewRequest(Limits(1, 0, Unlimited, Unlimited));
        await SendAsync(HttpMethod.Post, Base, req.Body);
        var id = (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key))).Id;
        var (status, code, _) = await SendAsync(HttpMethod.Post, $"{Base}/{id}/invitation");
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);
    }

    // ── Bloqueo y activación ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Ninguna_ruta_alternativa_habilita_un_tenant_en_preparacion()
    {
        var started = await StartOkAsync(NewRequest());
        var tenantId = started.GetProperty("tenantId").GetGuid();

        var activate = await SendAsync(HttpMethod.Put, $"/api/integration/v1/tenants/{tenantId}/activate");
        activate.Status.Should().Be(HttpStatusCode.Conflict);
        activate.Code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);

        var company = await SendAsync(HttpMethod.Post, "/api/integration/v1/companies", new
        {
            tenantId,
            taxId = CompanyIdentityUpdateFixture.ValidRuc(),
            legalName = "Alterna",
            mainAddress = "X",
            createdByUserId = started.GetProperty("administratorUserId").GetGuid(),
            creatorRole = "Admin",
        });
        company.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "el tenant en preparación está inactivo");
        (await DbAsync(db => db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == tenantId))).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Activacion_repetida_es_idempotente_y_no_rehabilita_un_tenant_suspendido_despues()
    {
        var req = NewRequest();
        var id = await ReadyForActivationAsync(req);
        (await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate")).Status.Should().Be(HttpStatusCode.OK);
        var tenant = (await TenantBySlugAsync(req.Slug))!;

        (await SendAsync(HttpMethod.Put, $"/api/integration/v1/tenants/{tenant.Id}/suspend")).Status.Should().Be(HttpStatusCode.OK);
        var (status, _, root) = await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate");
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        root.GetProperty("data").GetProperty("stage").GetString().Should().Be("activated");
        root.GetProperty("data").GetProperty("operationalAccessEnabled").GetBoolean().Should().BeFalse();
        (await TenantBySlugAsync(req.Slug))!.IsActive.Should().BeFalse("una repetición nunca reactiva");
        (await EventsAsync(id)).Should().Contain(e => e.EventType == TenantProvisioningEvents.ActivationReplayed);

        // La reactivación ordinaria del tenant (ya aprovisionado) sigue disponible.
        (await SendAsync(HttpMethod.Put, $"/api/integration/v1/tenants/{tenant.Id}/activate")).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Activacion_exige_derechos_vigentes_y_consumo_dentro_de_los_limites()
    {
        var req = NewRequest();
        var id = await ReadyForActivationAsync(req);
        var tenant = (await TenantBySlugAsync(req.Slug))!;

        var (published, _, root) = await _f.PublishAsync(
            tenant.Id,
            CommercialEntitlementsFixture.Body(_f.NextVersion(), "suspended", AllCommercial)
        );
        published.Should().Be(HttpStatusCode.OK, root.ToString());

        var (status, code, rejected) = await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate");
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Provisioning.ActivationRejected);
        Errors(rejected).Should().Contain("entitlements_unavailable");
        (await TenantBySlugAsync(req.Slug))!.IsActive.Should().BeFalse();
        (await EventsAsync(id)).Should().Contain(e => e.EventType == TenantProvisioningEvents.ActivationRejected);

        (await _f.PublishAsync(tenant.Id, CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial)))
            .Status.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate")).Status.Should().Be(HttpStatusCode.OK);
    }

    // ── Ámbito ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Scopes_ambito_y_clientes_ajenos_se_rechazan_de_forma_uniforme()
    {
        var req = NewRequest();
        var id = (await StartOkAsync(req)).GetProperty("id").GetGuid();

        using (var reader = _f.Integration(IntegrationScopes.ProvisioningRead))
        {
            (await SendAsync(HttpMethod.Post, Base, NewRequest().Body, reader)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Post, $"{Base}/{id}/invitation", null, reader)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate", null, reader)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Get, $"{Base}/{id}", null, reader)).Status.Should().Be(HttpStatusCode.OK);
        }

        // Otro cliente técnico (con todos los scopes): el aprovisionamiento ajeno no existe para él; uno
        // con ámbito de tenants restringido no puede aprovisionar. No se conceden ámbitos adicionales.
        var settings = _f.ManagedSettings();
        var otherActor = Guid.NewGuid();
        var limitedActor = Guid.NewGuid();
        IntegrationTestSecurity.AddClient(settings, 1, "zh-platform-other", otherActor, "other-secret-0123456789abcdef",
            IntegrationScopes.Administrative, ["*"], ["*"]);
        IntegrationTestSecurity.AddClient(settings, 2, "zh-platform-limited", limitedActor, "limited-secret-0123456789abcdef",
            IntegrationScopes.Administrative, [_f.TenantA.ToString()], ["*"]);
        await using var app = _f.AppWith(settings);
        using var other = IntegrationTestSecurity.HttpsClient(app,
            IntegrationTestSecurity.CreateToken("zh-platform-other", otherActor, IntegrationScopes.Administrative));
        using var limited = IntegrationTestSecurity.HttpsClient(app,
            IntegrationTestSecurity.CreateToken("zh-platform-limited", limitedActor, IntegrationScopes.Administrative));

        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Get, $"{Base}/{id}"),
                     (HttpMethod.Post, $"{Base}/{id}/invitation"),
                     (HttpMethod.Post, $"{Base}/{id}/activate"),
                     (HttpMethod.Get, $"{Base}/{Guid.NewGuid()}"),
                 })
            (await SendAsync(method, path, null, other)).Status.Should().Be(HttpStatusCode.NotFound, $"{method} {path}");

        (await SendAsync(HttpMethod.Post, Base, NewRequest().Body, limited)).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── F4B-01: recuperación e idempotencia después del vencimiento ───────────────────────────

    /// <summary>Reloj desplazado: vencimiento de los derechos originales sin esperar (vigencia 48 h + contingencia 72 h).</summary>
    private static readonly TimeSpan AfterExpiry = TimeSpan.FromHours(130);

    private sealed class ShiftedTimeProvider(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow() + offset;
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> ShiftedApp(TimeSpan offset) =>
        _f.App.WithWebHostBuilder(builder =>
            Microsoft.AspNetCore.TestHost.WebHostBuilderExtensions.ConfigureTestServices(builder, services =>
            {
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.RemoveAll<TimeProvider>(services);
                services.AddSingleton<TimeProvider>(new ShiftedTimeProvider(offset));
            }));

    private Task<(HttpStatusCode Status, string? Code, JsonElement Root)> SendOnAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        var client = IntegrationTestSecurity.HttpsClient(app, IntegrationTestSecurity.AdminToken());
        return SendAsync(method, path, body, client);
    }

    private sealed record Snapshot(int Attempts, string? LastFailure, TenantProvisioningStage Stage, int Events, int Companies, int Users, int Invitations, bool? TenantActive);

    private Task<Snapshot> SnapshotAsync(Guid key, string username) =>
        DbAsync(async db =>
        {
            var p = await db.TenantProvisionings.SingleAsync(x => x.IdempotencyKey == key);
            var tenant = p.TenantId is { } t ? await db.Tenants.IgnoreQueryFilters().SingleAsync(x => x.Id == t) : null;
            return new Snapshot(
                p.AttemptCount,
                p.LastFailureCode,
                p.Stage,
                await db.TenantProvisioningEvents.CountAsync(e => e.ProvisioningId == p.Id),
                p.TenantId is { } tid ? await db.Companies.IgnoreQueryFilters().CountAsync(c => c.TenantId == tid) : 0,
                await db.IdentityUsers.IgnoreQueryFilters().CountAsync(u => u.UsernameNormalized == username),
                await db.TenantProvisioningInvitations.CountAsync(i => i.ProvisioningId == p.Id),
                tenant?.IsActive
            );
        });

    [Fact]
    public async Task Replay_de_un_aprovisionamiento_completado_tras_vencer_los_derechos_devuelve_el_resultado_sin_cambios()
    {
        var req = NewRequest();
        var id = await ReadyForActivationAsync(req);
        (await SendAsync(HttpMethod.Post, $"{Base}/{id}/activate")).Status.Should().Be(HttpStatusCode.OK);
        var tenant = (await TenantBySlugAsync(req.Slug))!;
        (await SendAsync(HttpMethod.Put, $"/api/integration/v1/tenants/{tenant.Id}/suspend")).Status.Should().Be(HttpStatusCode.OK);
        var before = await SnapshotAsync(req.Key, req.Username);

        await using var later = ShiftedApp(AfterExpiry);
        var (status, _, root) = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = root.GetProperty("data");
        data.GetProperty("id").GetGuid().Should().Be(id);
        data.GetProperty("stage").GetString().Should().Be("activated");
        data.GetProperty("operationalAccessEnabled").GetBoolean().Should().BeFalse("el replay no reactiva el tenant");
        var after = await SnapshotAsync(req.Key, req.Username);
        after.Should().Be(before with { Attempts = before.Attempts + 1, Events = before.Events + 1 },
            "solo se registra el reintento; recursos, etapa y tenant no cambian");
        (await DbAsync(db => db.TenantEntitlementProjections.SingleAsync(p => p.TenantId == tenant.Id)))
            .ExpiresAtUtc.Should().BeBefore(DateTime.UtcNow.Add(AfterExpiry), "los derechos vencidos no se renuevan");
    }

    [Fact]
    public async Task Recuperacion_tras_vencer_sin_publicacion_confirmada_exige_una_proyeccion_posterior_valida()
    {
        // Etapa 3 sin confirmar: la proyección se persistió pero la invalidación no se completó (SEC-06).
        var req = NewRequest();
        _f.Invalidator.FailCompleteForEntitlements = true;
        try
        {
            (await SendAsync(HttpMethod.Post, Base, req.Body)).Status.Should().Be(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            _f.Invalidator.FailCompleteForEntitlements = false;
        }
        var tenant = (await TenantBySlugAsync(req.Slug))!;
        (await SnapshotAsync(req.Key, req.Username)).Stage.Should().Be(TenantProvisioningStage.TenantCreated);

        await using var later = ShiftedApp(AfterExpiry);

        // Derechos de la solicitud y proyección almacenada vencidos: no se aceptan ni se crean recursos.
        var expired = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);
        expired.Status.Should().Be(HttpStatusCode.Conflict, expired.Root.ToString());
        expired.Code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);
        Errors(expired.Root).Should().Contain("entitlements_expired");
        var blocked = await SnapshotAsync(req.Key, req.Username);
        blocked.Stage.Should().Be(TenantProvisioningStage.TenantCreated);
        blocked.Companies.Should().Be(0);
        blocked.Users.Should().Be(0);
        blocked.TenantActive.Should().BeFalse();

        // Platform publica por F3 una proyección posterior válida; la MISMA solicitud (mismo hash) continúa.
        var issued = DateTime.UtcNow.Add(AfterExpiry);
        var (published, _, pubRoot) = await SendOnAsync(later, HttpMethod.Put, $"/api/integration/v1/tenants/{tenant.Id}/entitlements",
            CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial, issued, issued.AddHours(48)));
        published.Should().Be(HttpStatusCode.OK, pubRoot.ToString());

        var (status, _, root) = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        root.GetProperty("data").GetProperty("stage").GetString().Should().Be("administrator_ready");
        root.GetProperty("data").GetProperty("tenantId").GetGuid().Should().Be(tenant.Id);
        var recovered = await SnapshotAsync(req.Key, req.Username);
        recovered.Companies.Should().Be(1);
        recovered.Users.Should().Be(1);
        (await DbAsync(db => db.Tenants.IgnoreQueryFilters().CountAsync(t => t.Slug == req.Slug))).Should().Be(1);
        (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key)))
            .RequestHash.Should().NotBeNullOrEmpty();
    }

    /// <summary>Etapa 3 sin confirmar: la proyección de la solicitud se persistió pero la invalidación no se completó (SEC-06).</summary>
    private async Task<(Req Req, Guid TenantId)> UnconfirmedPublicationAsync()
    {
        var req = NewRequest();
        _f.Invalidator.FailCompleteForEntitlements = true;
        try
        {
            (await SendAsync(HttpMethod.Post, Base, req.Body)).Status.Should().Be(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            _f.Invalidator.FailCompleteForEntitlements = false;
        }
        (await SnapshotAsync(req.Key, req.Username)).Stage.Should().Be(TenantProvisioningStage.TenantCreated);
        return (req, (await TenantBySlugAsync(req.Slug))!.Id);
    }

    private async Task ExpectExpiredRecoveryRejectedAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app,
        Req req
    )
    {
        var before = await SnapshotAsync(req.Key, req.Username);
        var (status, code, root) = await SendOnAsync(app, HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.Conflict, root.ToString());
        code.Should().Be(ApiResponseCodes.Provisioning.StageConflict);
        Errors(root).Should().Contain("entitlements_expired");
        var after = await SnapshotAsync(req.Key, req.Username);
        after.Stage.Should().Be(TenantProvisioningStage.TenantCreated, "la etapa 3 no se confirma");
        after.Companies.Should().Be(before.Companies).And.Be(0);
        after.Users.Should().Be(0);
        after.TenantActive.Should().BeFalse();
    }

    [Fact]
    public async Task Recuperacion_tras_vencer_rechaza_una_proyeccion_vigente_de_version_no_posterior()
    {
        var (req, tenantId) = await UnconfirmedPublicationAsync();
        // La proyección almacenada (la MISMA versión de la solicitud) se deja vigente en el reloj desplazado:
        // no es posterior, así que no satisface la etapa aunque esté vigente.
        var issued = DateTime.UtcNow.Add(AfterExpiry).AddHours(-1);
        await DbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE tenant_entitlement_projections SET issued_at_utc = {issued}, expires_at_utc = {issued.AddHours(40)} WHERE tenant_id = {tenantId}"));

        await using var later = ShiftedApp(AfterExpiry);
        await ExpectExpiredRecoveryRejectedAsync(later, req);
    }

    [Fact]
    public async Task Recuperacion_tras_vencer_rechaza_una_proyeccion_posterior_con_vigencia_ordinaria_vencida_aunque_este_en_contingencia()
    {
        var (req, tenantId) = await UnconfirmedPublicationAsync();

        // Proyección posterior válida al publicarla (+130 h, vigencia 48 h → vence a +178 h).
        await using (var publishAt = ShiftedApp(AfterExpiry))
        {
            var issued = DateTime.UtcNow.Add(AfterExpiry);
            (await SendOnAsync(publishAt, HttpMethod.Put, $"/api/integration/v1/tenants/{tenantId}/entitlements",
                CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial, issued, issued.AddHours(48))))
                .Status.Should().Be(HttpStatusCode.OK);
        }

        // A +200 h la vigencia ordinaria venció (+178 h) pero sigue en contingencia (72 h → +250 h): no basta.
        await using var later = ShiftedApp(TimeSpan.FromHours(200));
        await ExpectExpiredRecoveryRejectedAsync(later, req);
    }

    [Fact]
    public async Task Recuperacion_incompleta_tras_vencer_continua_con_la_proyeccion_posterior_y_aplica_sus_limites()
    {
        var req = NewRequest(Limits(1, 0, Unlimited, Unlimited));
        (await SendAsync(HttpMethod.Post, Base, req.Body)).Code.Should().Be(ApiResponseCodes.Commercial.LimitExceeded);
        var tenant = (await TenantBySlugAsync(req.Slug))!;
        var hash = (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key))).RequestHash;

        await using var later = ShiftedApp(AfterExpiry);
        // Etapa 3 ya confirmada; vencida la contingencia, el control F4-A no admite incrementos.
        var expired = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);
        expired.Code.Should().Be(ApiResponseCodes.Commercial.LimitUnavailable);
        (await SnapshotAsync(req.Key, req.Username)).Companies.Should().Be(0);

        var issued = DateTime.UtcNow.Add(AfterExpiry);
        (await SendOnAsync(later, HttpMethod.Put, $"/api/integration/v1/tenants/{tenant.Id}/entitlements",
            CommercialEntitlementsFixture.Body(_f.NextVersion(), "active", AllCommercial, issued, issued.AddHours(48))))
            .Status.Should().Be(HttpStatusCode.OK);

        var (status, _, root) = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        root.GetProperty("data").GetProperty("stage").GetString().Should().Be("administrator_ready");
        (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == req.Key)))
            .RequestHash.Should().Be(hash, "el hash original no cambia");
    }

    [Fact]
    public async Task Solicitud_nueva_con_derechos_vencidos_se_rechaza_sin_registrar()
    {
        var req = NewRequest();
        await using var later = ShiftedApp(AfterExpiry);
        var (status, code, root) = await SendOnAsync(later, HttpMethod.Post, Base, req.Body);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        code.Should().Be(ApiResponseCodes.Provisioning.Invalid);
        Errors(root).Should().Contain("entitlements:already_expired");
        (await DbAsync(db => db.TenantProvisionings.CountAsync(p => p.IdempotencyKey == req.Key))).Should().Be(0);
        (await TenantBySlugAsync(req.Slug)).Should().BeNull();
    }

    // ── F4B-02: ámbito técnico durante la recuperación ────────────────────────────────────────

    [Theory]
    [InlineData("excluded")]
    [InlineData("protected")]
    public async Task Recuperacion_de_un_tenant_excluido_o_protegido_responde_404_sin_efectos(string kind)
    {
        // Uno incompleto (sin cupo de usuarios) y uno preparado, ambos con tenant asociado.
        var incomplete = NewRequest(Limits(1, 0, Unlimited, Unlimited));
        await SendAsync(HttpMethod.Post, Base, incomplete.Body);
        var ready = NewRequest();
        var readyId = (await StartOkAsync(ready)).GetProperty("id").GetGuid();
        var incompleteId = (await DbAsync(db => db.TenantProvisionings.SingleAsync(p => p.IdempotencyKey == incomplete.Key))).Id;
        var tenants = new[] { (await TenantBySlugAsync(incomplete.Slug))!.Id, (await TenantBySlugAsync(ready.Slug))!.Id };

        var settings = _f.ManagedSettings();
        for (var i = 0; i < tenants.Length; i++)
        {
            if (kind == "excluded")
                settings[$"Integration:Clients:0:ExcludedTenantIds:{i}"] = tenants[i].ToString();
            else
                settings[$"Integration:ProtectedTenantIds:{i + 1}"] = tenants[i].ToString();
        }
        var beforeIncomplete = await SnapshotAsync(incomplete.Key, incomplete.Username);
        var beforeReady = await SnapshotAsync(ready.Key, ready.Username);

        await using var restricted = _f.AppWith(settings);
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Post, Base, incomplete.Body),
                     (HttpMethod.Post, Base, ready.Body),
                     (HttpMethod.Get, $"{Base}/{incompleteId}", null),
                     (HttpMethod.Get, $"{Base}/{readyId}", null),
                     (HttpMethod.Post, $"{Base}/{readyId}/invitation", null),
                     (HttpMethod.Post, $"{Base}/{readyId}/activate", null),
                     (HttpMethod.Post, $"{Base}/{incompleteId}/activate", null),
                 })
        {
            var (status, _, root) = await SendOnAsync(restricted, method, path, body);
            status.Should().Be(HttpStatusCode.NotFound, $"{kind} {method} {path}");
            root.ToString().Should().NotContain(tenants[0].ToString()).And.NotContain(tenants[1].ToString());
        }

        (await SnapshotAsync(incomplete.Key, incomplete.Username)).Should().Be(beforeIncomplete, "sin reintentos, eventos ni recursos");
        (await SnapshotAsync(ready.Key, ready.Username)).Should().Be(beforeReady, "sin invitaciones, activación ni eventos");
    }

    private const string Unlimited = "unlimited";
}
