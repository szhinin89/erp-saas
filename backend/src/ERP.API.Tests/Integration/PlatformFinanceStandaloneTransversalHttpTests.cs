using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Integration;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F6-A — validación transversal desde el ERP, reutilizando el fixture de F5-B2/F5-C (PostgreSQL
/// real, base nunca marcada ManagedSaaS, SRI simulado solo en sus puertos externos):
/// <list type="bullet">
/// <item>Standalone sin sección <c>Integration</c> ni modalidad: el ERP opera sin techo comercial ni límites y
/// toda la frontera de integración queda cerrada.</item>
/// <item>Matriz exhaustiva de identidades: ninguna ruta de integración acepta la identidad de la otra familia,
/// aunque el token declare scopes de ambas, y los rechazos no dejan efectos.</item>
/// <item>Flujo integrado factura → cartera → cobros → contabilidad con recuperación idempotente y sustitución
/// controlada del emisor por configuración (F5-D02) sin redirigir operaciones históricas (F5-D06).</item>
/// </list>
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PlatformFinanceStandaloneTransversalHttpTests : IClassFixture<FinancialInvoiceIntegrationFixture>
{
    private const string Base = "/api/integration/v1";
    private const string InvoiceRoute = Base + "/finance/invoices";
    private const string CollectionRoute = Base + "/finance/collections";
    private const string ContextRoute = Base + "/finance/context";
    private readonly FinancialInvoiceIntegrationFixture _f;

    public PlatformFinanceStandaloneTransversalHttpTests(FinancialInvoiceIntegrationFixture f) => _f = f;

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> SendAsync(
        HttpClient http, HttpMethod method, string path, object? body = null) =>
        await IntegrationSecurityFixture.SendAsync(http, method, path, body);

    private static JsonElement Data(JsonElement root) => root.GetProperty("data");

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private static HttpClient Technical(WebApplicationFactory<Program> app, (string ClientId, Guid ActorId) client,
        IEnumerable<string> scopes) =>
        IntegrationTestSecurity.HttpsClient(app, IntegrationTestSecurity.CreateToken(client.ClientId, client.ActorId, scopes));

    private object Collection(string id, string invoiceId, decimal amount, object[]? installments = null) => new
    {
        externalOperationId = id,
        invoiceExternalOperationId = invoiceId,
        amount,
        paymentDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)).ToString("yyyy-MM-dd"),
        paymentMethodId = _f.TransferMethod,
        companyBankAccountId = _f.IssuerBankAccount,
        paymentReference = "TRF-F6A",
        installments,
    };

    // ── Standalone ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Standalone_sin_configuracion_de_Platform_opera_sin_techo_ni_limites_y_cierra_la_integracion()
    {
        // Tenant ordinario sin proyección comercial alguna (en ManagedSaaS no podría crear recursos).
        var actor = _f.GlobalAdmin;
        var (tenantId, companyId, adminId) = await _f.ReadAsync(async db =>
        {
            var tenant = Tenant.Create("F6A Standalone", $"f6a-sa-{Guid.NewGuid():N}", actor);
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            var company = Company.CreateManaged(tenant.Id, CompanyIdentityUpdateFixture.ValidRuc(), "Empresa Standalone", createdBy: actor);
            var admin = IdentityUser.Create($"f6sa-{Guid.NewGuid():N}"[..14], "F6A", "Admin", $"f6sa-{Guid.NewGuid():N}@test.com",
                "TEST_PASSWORD_HASH", actor);
            db.Companies.Add(company);
            db.IdentityUsers.Add(admin);
            await db.SaveChangesAsync();
            db.CompanyUserMemberships.Add(CompanyUserMembership.Create(company.Id, admin.Id, "Admin", null, actor));
            await db.SaveChangesAsync();
            return (tenant.Id, company.Id, admin.Id);
        });

        // Host sin sección Integration ni Erp:DeploymentMode: nada de Platform configurado.
        await using var standalone = _f.AppWith(null);
        using var human = standalone.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        human.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            TestJwtFactory.CreateSessionJwt(tenantId, adminId, role: "Admin"));
        human.DefaultRequestHeaders.Add("X-Company-Id", companyId.ToString());

        (await _f.ReadAsync(db => db.DeploymentModeStates.AsNoTracking().AnyAsync(m => m.Mode == DeploymentMode.ManagedSaaS)))
            .Should().BeFalse("la base Standalone nunca queda marcada ManagedSaaS");

        // Sin techo comercial: capacidades que ManagedSaaS restringiría siguen disponibles conforme a RBAC.
        foreach (var path in new[] { "/api/v1/sales", "/api/v1/purchases", "/api/v1/accounting/reports/trial-balance" })
        {
            var (status, code, _) = await SendAsync(human, HttpMethod.Get, path);
            code.Should().NotBe(ApiResponseCodes.Commercial.CapabilityUnavailable, path);
            code.Should().NotBe(ApiResponseCodes.Commercial.AccessRestricted, path);
            status.Should().NotBe(HttpStatusCode.Unauthorized, path);
        }
        var (_, _, session) = await SendAsync(human, HttpMethod.Get, "/api/v1/session/context");
        Data(session).GetProperty("commercial").GetProperty("state").GetString().Should().Be("unrestricted");

        // Sin límites comerciales: altas sucesivas sin proyección ni cupo publicado.
        for (var i = 0; i < 3; i++)
        {
            var (status, code, root) = await SendAsync(human, HttpMethod.Post, "/api/v1/settings/branches",
                new { name = $"Sucursal {Guid.NewGuid():N}"[..20], address = "Av. Standalone 1", isActive = true, isMainBranch = false });
            status.Should().Be(HttpStatusCode.Created, root.ToString());
            code.Should().NotBe(ApiResponseCodes.Commercial.LimitUnavailable);
        }
        (await _f.ReadAsync(db => db.Branches.IgnoreQueryFilters().CountAsync(b => b.CompanyId == companyId && b.IsActive)))
            .Should().BeGreaterThanOrEqualTo(3);

        // La frontera de integración (administrativa y financiera) queda cerrada: no hay credenciales que aceptar.
        using var anonymous = IntegrationTestSecurity.HttpsClient(standalone);
        var token = await SendAsync(anonymous, HttpMethod.Post, $"{Base}/token",
            new { clientId = IntegrationTestSecurity.AdminClientId, clientSecret = IntegrationTestSecurity.AdminSecret });
        token.Status.Should().Be(HttpStatusCode.Unauthorized);
        token.Code.Should().Be(ApiResponseCodes.Integration.InvalidClient);
        using var admin = IntegrationTestSecurity.HttpsClient(standalone, IntegrationTestSecurity.AdminToken());
        (await SendAsync(admin, HttpMethod.Get, $"{Base}/tenants/{tenantId}/entitlements")).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(admin, HttpMethod.Post, $"{Base}/provisioning", new { idempotencyKey = Guid.NewGuid() }))
            .Status.Should().Be(HttpStatusCode.Unauthorized);
        using var finance = Technical(standalone, FinancialInvoiceIntegrationFixture.FinA, IntegrationScopes.Financial);
        (await SendAsync(finance, HttpMethod.Get, ContextRoute)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(finance, HttpMethod.Post, InvoiceRoute, _f.Request(NewId("f6-sa"))))
            .Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── Separación de identidades administrativas y financieras ─────────────────────────────

    private Task<string> SideEffectsAsync() => _f.ReadAsync(async db => string.Join("|",
        await db.Tenants.IgnoreQueryFilters().CountAsync(),
        await db.Companies.IgnoreQueryFilters().CountAsync(),
        await db.TenantEntitlementProjections.CountAsync(),
        await db.TenantProvisionings.CountAsync(),
        await db.FinancialInvoiceCorrelations.CountAsync(),
        await db.FinancialCollectionCorrelations.CountAsync(),
        await db.SalesInvoices.IgnoreQueryFilters().CountAsync(),
        await db.Payments.IgnoreQueryFilters().CountAsync(),
        await db.CashSessions.IgnoreQueryFilters().CountAsync(),
        await db.JournalEntries.IgnoreQueryFilters().CountAsync()));

    [Fact]
    public async Task Ninguna_ruta_de_integracion_acepta_la_identidad_de_la_otra_familia_ni_deja_efectos()
    {
        var operations = _f.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => (
                Route: e.RoutePattern.RawText!.TrimStart('/'),
                Methods: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [],
                Scope: e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy)
                    .SingleOrDefault(p => p?.StartsWith("integration-scope:", StringComparison.Ordinal) == true)))
            .Where(o => o.Route.StartsWith("api/integration/", StringComparison.Ordinal) && o.Scope is not null)
            .Select(o => (o.Route, o.Methods, Scope: o.Scope!["integration-scope:".Length..]))
            .ToList();
        operations.Where(o => IntegrationScopes.Administrative.Contains(o.Scope)).Select(o => o.Scope)
            .Should().BeEquivalentTo(IntegrationScopes.Administrative, "toda operación administrativa entra en la matriz");
        operations.Where(o => IntegrationScopes.Financial.Contains(o.Scope)).Select(o => o.Scope)
            .Should().BeEquivalentTo(IntegrationScopes.FinancialWithOperation, "toda operación financiera entra en la matriz");

        string[] both = [.. IntegrationScopes.Administrative, .. IntegrationScopes.Financial];
        var financialTokens = new[]
        {
            IntegrationTestSecurity.CreateToken(FinancialInvoiceIntegrationFixture.FinA.ClientId,
                FinancialInvoiceIntegrationFixture.FinA.ActorId, IntegrationScopes.Financial),
            IntegrationTestSecurity.CreateToken(FinancialInvoiceIntegrationFixture.FinA.ClientId,
                FinancialInvoiceIntegrationFixture.FinA.ActorId, both),
        };
        var administrativeTokens = new[] { IntegrationTestSecurity.AdminToken(), IntegrationTestSecurity.AdminToken(both) };

        var before = await SideEffectsAsync();
        var failures = new List<string>();
        foreach (var (route, methods, scope) in operations)
        {
            var path = "/" + System.Text.RegularExpressions.Regex.Replace(route, @"\{[^}]+\}", _ => Guid.NewGuid().ToString());
            var foreignTokens = IntegrationScopes.Financial.Contains(scope) ? administrativeTokens : financialTokens;
            foreach (var method in methods)
            foreach (var token in foreignTokens)
            {
                using var http = IntegrationTestSecurity.HttpsClient(_f.App, token);
                var (status, code, _) = await SendAsync(http, new HttpMethod(method), path, method == "GET" ? null : new { });
                if (status is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized))
                    failures.Add($"{method} {path} [{scope}] → {(int)status} {code}");
            }
        }

        failures.Should().BeEmpty("la identidad de otra familia se rechaza antes del caso de uso");
        (await SideEffectsAsync()).Should().Be(before, "los rechazos no crean tenants, derechos, facturas, cobros, cajas ni asientos");
    }

    // ── Flujo integrado factura → cartera → cobro → contabilidad ────────────────────────────

    private Task<int> SequenceAsync() => _f.ReadAsync(db => db.DocumentSequences.IgnoreQueryFilters()
        .Where(s => s.EmissionPointId == _f.ElectronicPoint && s.DocTypeCode == "01").Select(s => s.CurrentSeq).FirstOrDefaultAsync());

    private Task<string> FinancialFootprintAsync(Guid salesInvoiceId, Guid receivableId) => _f.ReadAsync(async db =>
    {
        var payments = await db.PaymentApplicationLines.IgnoreQueryFilters().Where(l => l.ReceivableId == receivableId)
            .Select(l => l.PaymentId).Distinct().ToListAsync();
        var sources = payments.Append(salesInvoiceId).ToList();
        var balance = (await db.SalesReceivables.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == receivableId)).BalanceDue;
        return string.Join("|", payments.Count, balance,
            await db.JournalEntries.IgnoreQueryFilters().CountAsync(e => sources.Contains(e.SourceEventId)),
            await db.SalesInvoices.IgnoreQueryFilters().CountAsync(i => i.Id == salesInvoiceId));
    });

    private Task<string> CompanyFootprintAsync(Guid companyId) => _f.ReadAsync(async db => string.Join("|",
        await db.SalesInvoices.IgnoreQueryFilters().CountAsync(i => i.CompanyId == companyId),
        await db.Payments.IgnoreQueryFilters().CountAsync(p => p.CompanyId == companyId),
        await db.JournalEntries.IgnoreQueryFilters().CountAsync(e => e.CompanyId == companyId),
        await db.FinancialInvoiceCorrelations.CountAsync(c => c.CompanyId == companyId),
        await db.FinancialCollectionCorrelations.CountAsync(c => c.CompanyId == companyId)));

    [Fact]
    public async Task Flujo_factura_cartera_cobros_y_contabilidad_es_conciliable_recuperable_y_nunca_se_redirige_de_emisor()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        // ── 1. Factura electrónica a crédito: cartera 115 ────────────────────────────────────────────────
        var obligation = NewId("f6-inv");
        var (invoiceStatus, _, invoiceRoot) = await SendAsync(http, HttpMethod.Post, InvoiceRoute, _f.Request(obligation, 100m));
        invoiceStatus.Should().Be(HttpStatusCode.OK, invoiceRoot.ToString());
        var invoice = Data(invoiceRoot);
        invoice.GetProperty("invoiceStatus").GetString().Should().Be("Authorized");
        invoice.GetProperty("companyId").GetGuid().Should().Be(_f.Issuer);
        invoice.GetProperty("receivableBalance").GetDecimal().Should().Be(115m);
        var salesInvoiceId = invoice.GetProperty("salesInvoiceId").GetGuid();
        var receivableId = invoice.GetProperty("receivableId").GetGuid();
        var invoiceNumber = invoice.GetProperty("invoiceNumber").GetString();
        var sequence = await SequenceAsync();

        // ── 2. Cobro parcial por cuota y cobro del saldo ─────────────────────────────────────────────────
        var partial = NewId("f6-col-a");
        var rest = NewId("f6-col-b");
        var (partialStatus, _, partialRoot) = await SendAsync(http, HttpMethod.Post, CollectionRoute,
            Collection(partial, obligation, 40m, [new { installmentNumber = 1, amount = 40m }]));
        partialStatus.Should().Be(HttpStatusCode.OK, partialRoot.ToString());
        Data(partialRoot).GetProperty("receivableBalance").GetDecimal().Should().Be(75m);
        var (restStatus, _, restRoot) = await SendAsync(http, HttpMethod.Post, CollectionRoute, Collection(rest, obligation, 75m));
        restStatus.Should().Be(HttpStatusCode.OK, restRoot.ToString());
        Data(restRoot).GetProperty("receivableBalance").GetDecimal().Should().Be(0m);
        var paymentIds = new[] { Data(partialRoot).GetProperty("paymentId").GetGuid(), Data(restRoot).GetProperty("paymentId").GetGuid() };

        // ── 3. Contabilidad conciliada con la cartera: la cuenta debitada al facturar queda saldada por los cobros ─
        var (invoiceLines, collectionLines) = await _f.ReadAsync(async db =>
        {
            var invoiceEntry = await db.JournalEntries.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(e => e.CompanyId == _f.Issuer && e.SourceModule == "Sales" && e.SourceEventType == "InvoiceIssued"
                    && e.SourceEventId == salesInvoiceId);
            var collectionEntries = await db.JournalEntries.IgnoreQueryFilters().AsNoTracking()
                .Where(e => paymentIds.Contains(e.SourceEventId) && e.SourceEventType == "CollectionApplied").ToListAsync();
            collectionEntries.Should().HaveCount(2, "un asiento por cobro, del motor existente");
            collectionEntries.Should().OnlyContain(e => e.CompanyId == _f.Issuer);
            var entryIds = collectionEntries.Select(e => e.Id).ToList();
            return (
                await db.JournalEntryLines.IgnoreQueryFilters().AsNoTracking().Where(l => l.JournalEntryId == invoiceEntry.Id).ToListAsync(),
                await db.JournalEntryLines.IgnoreQueryFilters().AsNoTracking().Where(l => entryIds.Contains(l.JournalEntryId)).ToListAsync());
        });
        invoiceLines.Sum(l => l.Debit).Should().Be(invoiceLines.Sum(l => l.Credit));
        collectionLines.Sum(l => l.Debit).Should().Be(collectionLines.Sum(l => l.Credit));
        var receivableAccount = invoiceLines.Should().ContainSingle(l => l.Debit == 115m).Subject.AccountId;
        collectionLines.Where(l => l.AccountId == receivableAccount).Sum(l => l.Credit - l.Debit)
            .Should().Be(115m, "los cobros cancelan contablemente la cartera de la factura");
        collectionLines.Where(l => l.AccountId == _f.IssuerBankLedgerAccount).Sum(l => l.Debit).Should().Be(115m);

        // ── 4. Recuperación idempotente de toda la cadena: sin secuenciales, cobros ni asientos nuevos ───
        var footprint = await FinancialFootprintAsync(salesInvoiceId, receivableId);
        var (replayStatus, _, replayRoot) = await SendAsync(http, HttpMethod.Post, InvoiceRoute, _f.Request(obligation, 100m));
        replayStatus.Should().Be(HttpStatusCode.OK, replayRoot.ToString());
        Data(replayRoot).GetProperty("salesInvoiceId").GetGuid().Should().Be(salesInvoiceId);
        Data(replayRoot).GetProperty("invoiceNumber").GetString().Should().Be(invoiceNumber);
        Data(replayRoot).GetProperty("receivableBalance").GetDecimal().Should().Be(0m, "la consulta refleja la cartera vigente");
        var (partialReplay, _, partialReplayRoot) = await SendAsync(http, HttpMethod.Post, CollectionRoute,
            Collection(partial, obligation, 40m, [new { installmentNumber = 1, amount = 40m }]));
        partialReplay.Should().Be(HttpStatusCode.OK, partialReplayRoot.ToString());
        Data(partialReplayRoot).GetProperty("paymentId").GetGuid().Should().Be(paymentIds[0]);
        var (restReplay, _, restReplayRoot) = await SendAsync(http, HttpMethod.Post, CollectionRoute, Collection(rest, obligation, 75m));
        restReplay.Should().Be(HttpStatusCode.OK, restReplayRoot.ToString());
        Data(restReplayRoot).GetProperty("paymentId").GetGuid().Should().Be(paymentIds[1]);
        var (overStatus, overCode, _) = await SendAsync(http, HttpMethod.Post, CollectionRoute, Collection(NewId("f6-col-over"), obligation, 1m));
        overStatus.Should().Be(HttpStatusCode.UnprocessableEntity);
        overCode.Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);
        (await SequenceAsync()).Should().Be(sequence);
        (await FinancialFootprintAsync(salesInvoiceId, receivableId)).Should().Be(footprint);

        // ── 5. Sustitución controlada del emisor por configuración (F5-D02), sin reconstruir el ERP ──────
        var (operatorId, branchId, registerId, pointId) = await PrepareSecondIssuerAsync();
        var substituted = IntegrationTestSecurity.BaseSettings(_f.ZhTenant);
        IntegrationTestSecurity.AddClient(substituted, 0, FinancialInvoiceIntegrationFixture.FinA.ClientId,
            FinancialInvoiceIntegrationFixture.FinA.ActorId,
            $"zhis_test-{FinancialInvoiceIntegrationFixture.FinA.ClientId}-0123456789abcdefghijklmnopqrstuvwxyz",
            IntegrationScopes.Financial, [_f.ZhTenant.ToString()], [_f.SecondCompany.ToString()], kind: "Financial");
        substituted["Integration:Clients:0:Finance:BranchId"] = branchId.ToString();
        substituted["Integration:Clients:0:Finance:CashRegisterId"] = registerId.ToString();
        substituted["Integration:Clients:0:Finance:EmissionPointId"] = pointId.ToString();
        substituted["Integration:Clients:0:Finance:OperatorUserId"] = operatorId.ToString();
        await using var host = _f.AppWith(substituted);
        using var next = Technical(host, FinancialInvoiceIntegrationFixture.FinA, IntegrationScopes.Financial);

        var (contextStatus, _, contextRoot) = await SendAsync(next, HttpMethod.Get, ContextRoute);
        contextStatus.Should().Be(HttpStatusCode.OK, contextRoot.ToString());
        Data(contextRoot).GetProperty("companyId").GetGuid().Should().Be(_f.SecondCompany);

        // ── 6. F5-D06: reintentos, consultas y cobros históricos nunca se redirigen al nuevo emisor ──────
        var issuerBefore = await CompanyFootprintAsync(_f.Issuer);
        var secondBefore = await CompanyFootprintAsync(_f.SecondCompany);
        var invoiceRetry = await SendAsync(next, HttpMethod.Post, InvoiceRoute, _f.Request(obligation, 100m));
        invoiceRetry.Status.Should().Be(HttpStatusCode.Conflict, invoiceRetry.Root.ToString());
        invoiceRetry.Code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceIssuerMismatch);
        (await SendAsync(next, HttpMethod.Get, $"{InvoiceRoute}/{obligation}")).Status.Should().Be(HttpStatusCode.NotFound);
        var collectionRetry = await SendAsync(next, HttpMethod.Post, CollectionRoute, Collection(rest, obligation, 75m));
        collectionRetry.Status.Should().Be(HttpStatusCode.Conflict, collectionRetry.Root.ToString());
        collectionRetry.Code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionIssuerMismatch);
        (await SendAsync(next, HttpMethod.Get, $"{CollectionRoute}/{rest}")).Status.Should().Be(HttpStatusCode.NotFound);
        var newCollection = await SendAsync(next, HttpMethod.Post, CollectionRoute, Collection(NewId("f6-col-new"), obligation, 1m));
        newCollection.Status.Should().Be(HttpStatusCode.UnprocessableEntity, newCollection.Root.ToString());
        newCollection.Code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);

        (await CompanyFootprintAsync(_f.SecondCompany)).Should().Be(secondBefore, "el nuevo emisor no recibe operaciones históricas");
        (await CompanyFootprintAsync(_f.Issuer)).Should().Be(issuerBefore);
        (await _f.ReadAsync(db => db.FinancialInvoiceCorrelations.AsNoTracking().SingleAsync(c => c.ExternalOperationId == obligation)))
            .CompanyId.Should().Be(_f.Issuer, "F5-D03: la operación conserva su empresa emisora");

        // La configuración original sigue recuperando su propia operación histórica.
        var (originalStatus, _, originalRoot) = await SendAsync(http, HttpMethod.Get, $"{InvoiceRoute}/{obligation}");
        originalStatus.Should().Be(HttpStatusCode.OK, originalRoot.ToString());
        Data(originalRoot).GetProperty("salesInvoiceId").GetGuid().Should().Be(salesInvoiceId);
    }

    /// <summary>
    /// Contexto facturador completo y coherente en la segunda empresa de ZH (matriz, establecimiento, punto
    /// electrónico, caja dedicada) y su identidad operativa de servicio, con el aprovisionador protegido.
    /// </summary>
    private async Task<(Guid OperatorId, Guid BranchId, Guid RegisterId, Guid PointId)> PrepareSecondIssuerAsync()
    {
        var actor = _f.GlobalAdmin;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (branchId, registerId, pointId) = await _f.ReadAsync(async db =>
        {
            var branch = Branch.Create(_f.ZhTenant, "Matriz segunda", "Av. Shyris N35-10", $"ZS-{suffix}",
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                isMainBranch: true, actor, companyId: _f.SecondCompany);
            db.Branches.Add(branch);
            await db.SaveChangesAsync();
            var establishment = Establishment.Create(_f.ZhTenant, branch.Id, _f.SecondCompany, "001", "Matriz segunda",
                "Av. Shyris N35-10", null, true, actor);
            db.Establishments.Add(establishment);
            await db.SaveChangesAsync();
            var point = EmissionPoint.Create(_f.ZhTenant, _f.SecondCompany, establishment.Id, "001", null, EmissionType.Electronic, true, actor);
            db.EmissionPoints.Add(point);
            await db.SaveChangesAsync();
            var register = CashRegister.Create(_f.ZhTenant, _f.SecondCompany, branch.Id, $"ZS-FAC-{suffix}", "Caja segunda", actor, point.Id);
            db.CashRegisters.Add(register);
            await db.SaveChangesAsync();
            return (branch.Id, register.Id, point.Id);
        });

        await using var provisioningHost = _f.AppWith(IntegrationTestSecurity.BaseSettings(_f.ZhTenant));
        using var scope = provisioningHost.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
            .ProvisionAsync(new(_f.ZhTenant, _f.SecondCompany, branchId, $"svc-f6a-{suffix}", "Servicio", "F6A", null), actor);
        result.Rejection.Should().BeNull();
        return (result.UserId!.Value, branchId, registerId, pointId);
    }
}
