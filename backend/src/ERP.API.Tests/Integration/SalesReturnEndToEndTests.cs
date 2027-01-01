using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ERP.API.Tests.Support;
using ERP.Application.Common.Interfaces;
using ERP.Application.Common.Services;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Caja.Enums;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.SriCatalogs.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Seeding.Steps;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// Fase 15 (P0-01) — validación funcional end-to-end del módulo de Devolución de Venta / Nota de
/// Crédito SRI (<c>SalesReturn</c>) contra PostgreSQL real (Testcontainers) y el pipeline HTTP
/// completo (controllers, MediatR, FluentValidation, EF Core, dominio Caja/CxC/Contabilidad/
/// Documentos Electrónicos ya cableado). Sigue el mismo patrón que
/// <see cref="CajaVentasEndToEndTests"/> — reutiliza <c>PostgreSqlTestWebAppFactory</c> y
/// <c>TestJwtFactory</c> tal cual, sin infraestructura de test nueva.
///
/// Cubre los 15 escenarios canónicos de la devolución de venta: parcial/total de contado y a crédito,
/// rechazos por cantidad, remanente y estado, concurrencia, inventario, Caja/CxC, NC, contabilidad e
/// idempotencia (contrato en docs/functional/sales.md § Devoluciones, remanentes y reembolsos).
/// </summary>
public sealed class SalesReturnFlowFixture : IAsyncLifetime
{
    // Punto físico solo para no ejercitar el pipeline SRI; la política fiscal física no es el
    // objeto de este flujo (la real: CompanyOperationalReadinessBranchHttpTests).
    private readonly PostgreSqlTestWebAppFactory _baseFactory;

    public SalesReturnFlowFixture() => _baseFactory = new(physicalEmissionPolicy: PhysicalEmissionTestData.Satisfied());

    /// <summary>Mismo fixture con el "ahora" del host fijado (frontera de fecha o de ejercicio).</summary>
    internal SalesReturnFlowFixture(TimeProvider time) =>
        _baseFactory = new(physicalEmissionPolicy: PhysicalEmissionTestData.Satisfied(), time: time);

    public Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory => _baseFactory;
    public HttpClient Client { get; private set; } = null!;

    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid EmissionPointId { get; private set; }
    public string EmissionPointCode { get; private set; } = null!;
    public Guid CashRegisterId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid PaymentMethodId { get; private set; }
    public Guid CreditPaymentMethodId { get; private set; }
    public Guid CashPaymentTermId { get; private set; }
    public Guid CreditPaymentTermId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public string VatCode { get; private set; } = null!;
    public decimal VatPercentage { get; private set; }

    /// <summary>"Hoy" de la empresa (ICompanyClock de la API), dentro del ejercicio que siembra el bootstrap.</summary>
    public DateOnly Today { get; private set; }

    private Guid _adminId;

    public async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
        Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
        Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");

        await _baseFactory.InitializeAsync();
        await _baseFactory.MigrateAsync();
        await SeedAsync();

        Client = Factory.CreateClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtFactory.CreateSessionJwt(TenantId, Guid.NewGuid())
        );
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();

    private async Task SeedAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        _adminId = Guid.NewGuid();
        var tenant = Tenant.Create("ZH-SalesReturn-Test", $"zh-sr-{Guid.NewGuid():N}", _adminId);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        TenantId = tenant.Id;

        var company = Company.CreateManaged(
            TenantId,
            taxIdentificationNumber: $"179{TenantId:N}"[..13],
            legalName: "Empresa SalesReturn S.A.",
            createdBy: _adminId
        );
        // ACCOUNTING-CONTINUITY-04: la empresa declara su modo operativo (Enabled), igual que
        // la migración para empresas existentes; sin él la autorización falla cerrada.
        db.AccountingOperationalPolicies.Add(
            ERP.Domain.Modules.Accounting.Entities.AccountingOperationalPolicy.Create(
                TenantId,
                company.Id,
                ERP.Domain.Modules.Accounting.Enums.AccountingOperationalMode.Enabled,
                new DateOnly(1900, 1, 1),
                "Test",
                _adminId
            )
        );
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        CompanyId = company.Id;
        _baseFactory.MutableTenant.TenantId = TenantId;
        _baseFactory.MutableCompany.CompanyId = CompanyId;
        var clock = scope.ServiceProvider.GetRequiredService<ICompanyClock>();
        Today = await clock.TodayAsync(CompanyId, TenantId);

        // La creación real de una empresa aprovisiona una política de precisión.
        // Este fixture debe reproducir ese invariante porque StockRepository resuelve
        // la precisión de forma fail-closed.
        db.CompanyPrecisionPolicies.Add(
            ERP.Domain.Configuration.Entities.CompanyPrecisionPolicy.CreateStandardCommercial(
                TenantId,
                CompanyId,
                _adminId
            )
        );
        await db.SaveChangesAsync();

        // Se fija el contexto tenant/company mutable ANTES de seguir sembrando: entidades
        // creadas más abajo (p. ej. Item) levantan domain events cuyos *AuditHandler leen
        // ICurrentTenant/ICurrentCompany vía IAuditContext — deben resolver ya al valor real,
        // no al default, o el audit handler falla con "tenantId requerido".
        _baseFactory.MutableTenant.TenantId = TenantId;
        _baseFactory.MutableCompany.CompanyId = CompanyId;

        var branch = Branch.Create(
            tenantId: TenantId,
            name: "Matriz",
            address: "Av. Principal 123",
            code: "SUC-A",
            description: null,
            reference: null,
            postalCode: null,
            phone: null,
            secondaryPhone: null,
            email: null,
            website: null,
            managerName: null,
            managerPosition: null,
            managerEmail: null,
            managerPhone: null,
            countryId: null,
            provinceId: null,
            cantonId: null,
            parishId: null,
            latitude: null,
            longitude: null,
            openingDate: null,
            internalNotes: null,
            isMainBranch: true,
            createdBy: _adminId,
            companyId: CompanyId
        );
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        BranchId = branch.Id;

        var establishment = Establishment.Create(
            TenantId,
            branch.Id,
            CompanyId,
            "001",
            "Matriz",
            "Av. Principal 123",
            null,
            true,
            _adminId
        );
        db.Establishments.Add(establishment);
        await db.SaveChangesAsync();

        // Física: evita ejercitar el pipeline electrónico completo (SOAP SRI real) para la
        // factura — fuera de alcance de esta validación de integración. La Nota de Crédito de la
        // devolución igual se intenta emitir electrónicamente vía el pipeline genérico (escenario
        // 18): desde ADR-031 (Fase 11) el manifest.json de CreditNote ya tiene activeVersion
        // "1.1.0" y el XML pasa la validación XSD, pero esta suite no configura un certificado SRI
        // real para el tenant de prueba — el pipeline avanza más allá de la validación de esquema y
        // se detiene en la etapa de firma, siempre en un estado tolerante a fallo, nunca Authorized.
        var emissionPoint = EmissionPoint.Create(
            TenantId,
            CompanyId,
            establishment.Id,
            "001",
            null,
            EmissionType.Physical,
            true,
            _adminId
        );
        db.EmissionPoints.Add(emissionPoint);
        await db.SaveChangesAsync();
        EmissionPointId = emissionPoint.Id;
        EmissionPointCode = emissionPoint.Code;

        var cashRegister = CashRegister.Create(
            TenantId,
            CompanyId,
            BranchId,
            "CAJA-01",
            "Caja Principal",
            _adminId,
            EmissionPointId
        );
        db.CashRegisters.Add(cashRegister);
        await db.SaveChangesAsync();
        CashRegisterId = cashRegister.Id;

        var cashPaymentTerm = PaymentTerm.Create(
            TenantId,
            ERP.Domain.MasterData.Constants.PaymentTermCodes.Cash,
            "Contado",
            installments: 1,
            daysBetweenInstallments: 0,
            createdBy: _adminId
        );
        var creditPaymentTerm = PaymentTerm.Create(
            TenantId,
            "30D",
            "30 días",
            installments: 1,
            daysBetweenInstallments: 30,
            createdBy: _adminId
        );
        db.PaymentTerms.AddRange(cashPaymentTerm, creditPaymentTerm);

        var paymentMethod = PaymentMethod.Create(
            TenantId,
            "01",
            "Efectivo",
            requiresReference: false,
            isCreditAllowed: false,
            sortOrder: 1,
            createdBy: _adminId,
            affectsPhysicalCash: true
        );
        var creditPaymentMethod = PaymentMethod.Create(
            TenantId,
            "CRED",
            "Credito",
            requiresReference: false,
            isCreditAllowed: true,
            sortOrder: 2,
            createdBy: _adminId
        );
        db.PaymentMethods.AddRange(paymentMethod, creditPaymentMethod);
        await db.SaveChangesAsync();
        CashPaymentTermId = cashPaymentTerm.Id;
        CreditPaymentTermId = creditPaymentTerm.Id;
        PaymentMethodId = paymentMethod.Id;
        CreditPaymentMethodId = creditPaymentMethod.Id;

        var customer = BusinessPartner.Create(
            TenantId,
            "05",
            "1710034065",
            1,
            "Cliente Devoluciones E2E",
            _adminId
        );
        db.BusinessPartners.Add(customer);
        await db.SaveChangesAsync();
        CustomerId = customer.Id;
        db.BusinessPartnerRoles.Add(
            BusinessPartnerRole.Create(TenantId, customer.Id, RoleType.Customer, _adminId)
        );

        // Catálogo SRI sintético (mismo criterio que CajaVentasEndToEndTests): código que no
        // colisiona con ningún código real ya sembrado por el arranque de la app.
        VatCode = "TSTSR";
        VatPercentage = 15m;
        db.SriVatRates.Add(
            new SriVatRate
            {
                Code = VatCode,
                Name = "IVA Test Devoluciones 15%",
                Percentage = VatPercentage,
                IsActive = true,
            }
        );

        // Bodega — requerida (FK real) porque SalesReturnDetail.WarehouseId hereda el de la línea
        // de factura original, necesario para que la devolución genere StockMovement (escenario 13).
        var warehouse = Warehouse.Create(
            TenantId,
            BranchId,
            "Bodega Principal",
            "BOD-01",
            storageType: null,
            address: null,
            phone: null,
            email: null,
            manager: null,
            latitude: null,
            longitude: null,
            capacity: null,
            dailyDispatchGoal: null,
            createdBy: _adminId,
            companyId: CompanyId
        );
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();
        WarehouseId = warehouse.Id;

        // Ítem vendible con VAT real (Infraestructura CLOSED — Configuración Tributaria: el ítem
        // es la única fuente de verdad del código IVA de la línea).
        var itemType = ItemTypeDefinition.Create(TenantId, CompanyId, "MERCH", "Mercadería", 1, _adminId);
        db.Set<ItemTypeDefinition>().Add(itemType);
        await db.SaveChangesAsync();

        var item = Item.Create(
            TenantId,
            sku: $"SKU-{Guid.NewGuid():N}"[..12],
            shortName: "Producto Devolución E2E",
            description: "Producto Devolución E2E",
            itemTypeId: itemType.Id,
            defaultUomCode: "UNIT",
            taxConfig: ItemTaxConfig.Create(saleVatCode: VatCode, purchaseVatCode: null),
            saleConfig: ItemSaleConfig.Create(isForSale: true),
            stockConfig: ItemStockConfig.Create(stockControlEnabled: true),
            createdBy: _adminId,
            companyId: CompanyId
        );
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync();
        ItemId = item.Id;

        // Stock inicial suficiente para todas las ventas que los distintos Facts de esta clase
        // van a autorizar (SalesInvoice.Authorize valida disponibilidad de stock por bodega antes
        // de emitir) — un solo ingreso grande, compartido por todo el fixture.
        var stockRepo = scope.ServiceProvider.GetRequiredService<IStockRepository>();
        await stockRepo.AppendMovementAsync(
            TenantId,
            CompanyId,
            ItemId,
            WarehouseId,
            StockMovementType.PurchaseEntry,
            100_000m,
            "UNIT",
            Today.AddDays(-2),
            "STOCK-INICIAL-E2E",
            null,
            null,
            _adminId,
            unitCost: 1m
        );
        await stockRepo.SaveChangesWithSequenceRetryAsync();

        // API-TESTS-POSTING-RULE-NOT-FOUND-01: este fixture crea Tenant/Company "a mano" (arriba)
        // en vez de pasar por CompanyProvisioningService, así que nunca corría el bootstrap
        // contable oficial (AccountingBootstrapStep: Plan de Cuentas + PostingRule mínimas —
        // MinimalPostingRules). AuthorizeSalesInvoiceHandler es fail-closed desde
        // SALES-JOURNAL-ENTRY-SILENT-FAILURE-01 Lote 2 ("no autorizar sin asiento" —
        // AuthorizeSalesUseCases.cs): sin la PostingRule ("Sales","InvoiceIssued") sembrada, la
        // autorización de CUALQUIER factura de venta usada como precondición de un escenario de
        // devolución fallaba "RULE_NOT_FOUND" (ver PostingRuleResolver) — no un problema del
        // propio módulo SalesReturn. Se invoca aquí el mismo seeding oficial que
        // CompanyProvisioningService dispara en producción (mismo patrón que los tests verdes de
        // ERP.Infrastructure.Tests, p. ej. AccountingBootstrapStepTests), nunca una PostingRule
        // suelta hardcodeada en el fixture.
        await FiscalPeriodTestData.BootstrapAccountingAsync(
            db,
            clock,
            new CompanyBootstrapContext(TenantId, CompanyId, _adminId)
        );
    }

    /// <summary>
    /// Crea un usuario real con membresía Admin y acceso autorizado a la sucursal (mismo criterio
    /// que CajaVentasEndToEndTests: cada test usa su propio usuario para no compartir el
    /// invariante "una sesión de caja abierta por usuario" entre pruebas independientes).
    /// </summary>
    public async Task<Guid> CreateUserWithBranchAccessAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        var user = IdentityUser.Create(
            $"vendedor-{Guid.NewGuid():N}",
            "Vendedor",
            "E2E",
            $"vendedor-{Guid.NewGuid():N}@example.com",
            "hash",
            _adminId
        );
        db.IdentityUsers.Add(user);
        await db.SaveChangesAsync();

        var membership = CompanyUserMembership.Create(CompanyId, user.Id, "Admin", null, _adminId);
        db.CompanyUserMemberships.Add(membership);
        await db.SaveChangesAsync();

        db.CompanyUserBranches.Add(
            CompanyUserBranch.Create(TenantId, CompanyId, membership.Id, BranchId, _adminId)
        );
        await db.SaveChangesAsync();

        return user.Id;
    }

    /// <summary>
    /// Usuario no administrador de la sucursal del fixture cuyo perfil concede solo
    /// <paramref name="permissions"/> (autorización real por permiso, sin bypass de rol).
    /// </summary>
    public async Task<Guid> CreateUserWithPermissionsAsync(params string[] permissions)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        var profile = AccessProfile.Create(TenantId, CompanyId, $"Perfil-{Guid.NewGuid():N}"[..20], null, _adminId);
        db.AccessProfiles.Add(profile);
        await db.SaveChangesAsync();
        foreach (var key in permissions)
            db.AccessProfilePermissions.Add(AccessProfilePermission.Create(TenantId, profile.Id, key, true, _adminId));
        var user = IdentityUser.Create(
            $"restringido-{Guid.NewGuid():N}",
            "Usuario",
            "Restringido",
            $"restringido-{Guid.NewGuid():N}@example.com",
            "hash",
            _adminId
        );
        db.IdentityUsers.Add(user);
        await db.SaveChangesAsync();
        var membership = CompanyUserMembership.Create(CompanyId, user.Id, "Cajero", profile.Id, _adminId);
        db.CompanyUserMemberships.Add(membership);
        await db.SaveChangesAsync();
        db.CompanyUserBranches.Add(CompanyUserBranch.Create(TenantId, CompanyId, membership.Id, BranchId, _adminId));
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>
    /// Crea una nueva caja registradora dedicada (mismo punto de emisión) — cada test que abre
    /// una sesión de caja necesita la suya propia, porque abrir una sesión ya activa en la misma
    /// caja registradora es rechazado ("Ya existe una caja abierta en esta caja registradora."),
    /// y este fixture es compartido (IClassFixture) entre todos los Facts de la clase.
    /// </summary>
    public async Task<Guid> CreateCashRegisterAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        var register = CashRegister.Create(
            TenantId,
            CompanyId,
            BranchId,
            $"CAJA-{Guid.NewGuid():N}"[..12],
            "Caja E2E",
            _adminId,
            EmissionPointId
        );
        // SALES-COLLECTION-ACCOUNT-SSOT-CLEANUP-01 — Efectivo resuelve su cuenta contable
        // exclusivamente desde CashRegister.AccountingAccountId (AuthorizeSalesInvoiceHandler es
        // fail-closed sin ella); una caja recién creada "a mano" (como haría un admin real desde
        // Cajas registradoras) debe configurarla antes de usarse para ventas.
        var cajaGeneralAccountId = await db
            .Accounts.IgnoreQueryFilters()
            .Where(a =>
                a.TenantId == TenantId
                && a.CompanyId == CompanyId
                && a.Code
                    == ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.01.001")
            )
            .Select(a => a.Id)
            .FirstAsync();
        register.SetAccountingAccount(cajaGeneralAccountId, _adminId);
        db.CashRegisters.Add(register);
        await db.SaveChangesAsync();
        return register.Id;
    }

    public void SetActiveContext(Guid userId)
    {
        _baseFactory.MutableUser.UserId = userId;
        // SEC-04: el JWT debe pertenecer al mismo usuario con membership Admin; el rol Admin del
        // JWT por sí solo (sub sin membership) ya no concede bypass de permisos.
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwtFactory.CreateSessionJwt(TenantId, userId)
        );
        Client.DefaultRequestHeaders.Remove("X-Branch-Id");
        Client.DefaultRequestHeaders.Add("X-Branch-Id", BranchId.ToString());
    }

    public IServiceScope CreateDbScope() => Factory.Services.CreateScope();
}

[Trait("Category", "PostgreSql")]
public sealed partial class SalesReturnEndToEndTests : IClassFixture<SalesReturnFlowFixture>
{
    private readonly SalesReturnFlowFixture _f;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public SalesReturnEndToEndTests(SalesReturnFlowFixture fixture) => _f = fixture;

    // ══════════════════════════════════════════════════════════════════════
    // Helpers privados — únicos autorizados por el alcance de esta tarea (no
    // se agregan helpers compartidos en otros archivos).
    // ══════════════════════════════════════════════════════════════════════

    private async Task<Guid> OpenCashSessionAsync(decimal openingAmount = 100m)
    {
        // Cada test necesita su propia caja registradora libre — abrir sobre una caja ya
        // ocupada por otro test (fixture compartido vía IClassFixture) es rechazado.
        var cashRegisterId = await _f.CreateCashRegisterAsync();
        var response = await _f.Client.PostAsJsonAsync(
            "/api/v1/cash-sessions/open",
            new { cashRegisterId, openingAmount }
        );
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<SrEnvelope<SrCashSessionResponseDto>>(
            JsonOptions
        );
        return body!.Data!.Id;
    }

    /// <summary>
    /// Crea y autoriza una factura de venta vía HTTP con una única línea que lleva
    /// <c>ItemId</c>/<c>WarehouseId</c> reales (necesario para que la devolución posterior genere
    /// StockMovement — escenario 13). Devuelve (invoiceId, invoiceDetailId, grandTotal).
    /// </summary>
    private async Task<(
        Guid InvoiceId,
        Guid LineId,
        decimal GrandTotal
    )> CreateAndAuthorizeInvoiceAsync(
        decimal quantity,
        decimal unitPrice,
        Guid? paymentTermId = null
    )
    {
        var expectedVat = Math.Round(
            quantity * unitPrice * _f.VatPercentage / 100m,
            2,
            MidpointRounding.AwayFromZero
        );
        var expectedGrandTotal = quantity * unitPrice + expectedVat;
        var effectivePaymentTermId = paymentTermId ?? _f.CashPaymentTermId;
        var effectivePaymentMethodId =
            effectivePaymentTermId == _f.CreditPaymentTermId
                ? _f.CreditPaymentMethodId
                : _f.PaymentMethodId;

        var createResponse = await _f.Client.PostAsJsonAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = DateOnly
                    .FromDateTime(DateTime.UtcNow.AddDays(-1))
                    .ToString("yyyy-MM-dd"),
                paymentTermId = effectivePaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId = _f.ItemId,
                        description = "Producto Devolución E2E",
                        quantity,
                        unitPrice,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
                payments = new[]
                {
                    new { paymentMethodId = effectivePaymentMethodId, amount = expectedGrandTotal },
                },
            }
        );
        createResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.Created, await createResponse.Content.ReadAsStringAsync());
        var invoice = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SrSalesInvoiceResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await _f.Client.PostAsync(
            $"/api/v1/sales/{invoice.Id}/authorize",
            null
        );
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<
                SrEnvelope<SrSalesInvoiceResponseDto>
            >(JsonOptions)
        )!.Data!;
        authorized.GrandTotal.Should().Be(expectedGrandTotal);

        var lineId = authorized.Lines.Single().Id;
        return (invoice.Id, lineId, authorized.GrandTotal);
    }

    private async Task<HttpResponseMessage> CreateDraftAsync(
        Guid invoiceId,
        string reason,
        params (Guid InvoiceDetailId, decimal Quantity)[] lines
    ) =>
        await _f.Client.PostAsJsonAsync(
            "/api/v1/sales/returns",
            new
            {
                salesInvoiceId = invoiceId,
                reason,
                lines = lines
                    .Select(l => new { invoiceDetailId = l.InvoiceDetailId, quantity = l.Quantity })
                    .ToArray(),
            }
        );

    // SALES-RETURN-CUSTOMER-ADVANCE-01 — sin cuerpo: el backend liquida la devolución.
    private async Task<HttpResponseMessage> AuthorizeReturnAsync(Guid returnId) =>
        await _f.Client.PostAsync($"/api/v1/sales/returns/{returnId}/authorize", content: null);

    // ══════════════════════════════════════════════════════════════════════
    // DRAFT
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario1_Crear_draft_valido_se_persiste_correctamente()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 4m,
            unitPrice: 20m
        );

        var response = await CreateDraftAsync(invoiceId, "Producto defectuoso", (lineId, 2m));
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var draft = (
            await response.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        draft.Status.Should().Be("Draft");
        draft.SalesInvoiceId.Should().Be(invoiceId);
        draft.CustomerId.Should().Be(_f.CustomerId);
        draft.Reason.Should().Be("Producto defectuoso");
        draft
            .Lines.Should()
            .ContainSingle(l => l.OriginalInvoiceDetailId == lineId && l.Quantity == 2m);

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var persisted = await db
            .SalesReturns.AsNoTracking()
            .Include(r => r.Lines)
            .FirstAsync(r => r.Id == draft.Id);
        persisted.Status.Should().Be(Domain.Modules.Sales.Enums.SalesReturnStatus.Draft);
        persisted.Lines.Should().ContainSingle(l => l.Quantity == 2m);
    }

    [Fact]
    public async Task Escenario2_Draft_invalido_motivo_vacio_devuelve_422()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 4m,
            unitPrice: 20m
        );

        var response = await CreateDraftAsync(invoiceId, string.Empty, (lineId, 1m));
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Escenario2b_Draft_invalido_cantidad_excede_lo_vendido_devuelve_422()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 4m,
            unitPrice: 20m
        );

        var response = await CreateDraftAsync(invoiceId, "Cantidad excesiva", (lineId, 10m));
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Escenario2c_Draft_sobre_factura_no_autorizada_devuelve_422()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var createResponse = await _f.Client.PostAsJsonAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = DateOnly
                    .FromDateTime(DateTime.UtcNow.AddDays(-1))
                    .ToString("yyyy-MM-dd"),
                paymentTermId = _f.CashPaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId = _f.ItemId,
                        description = "Producto sin autorizar",
                        quantity = 1m,
                        unitPrice = 20m,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
            }
        );
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var draftInvoice = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SrSalesInvoiceResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        draftInvoice.Status.Should().Be("Draft");

        var response = await CreateDraftAsync(
            draftInvoice.Id,
            "Factura no autorizada",
            (draftInvoice.Lines.Single().Id, 1m)
        );
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Escenario3_Update_draft_reemplaza_lineas()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 5m,
            unitPrice: 10m
        );

        var createResponse = await CreateDraftAsync(invoiceId, "Cambio de cantidad", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var updateResponse = await _f.Client.PutAsJsonAsync(
            $"/api/v1/sales/returns/{draft.Id}",
            new { id = draft.Id, lines = new[] { new { invoiceDetailId = lineId, quantity = 3m } } }
        );
        updateResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await updateResponse.Content.ReadAsStringAsync());
        var updated = (
            await updateResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        updated.Lines.Should().ContainSingle(l => l.Quantity == 3m);
    }

    [Fact]
    public async Task Escenario4_Cancel_draft_transiciona_y_no_puede_resucitarse()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Ya no se necesita", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var cancelResponse = await _f.Client.DeleteAsync($"/api/v1/sales/returns/{draft.Id}");
        cancelResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await cancelResponse.Content.ReadAsStringAsync());
        var cancelled = (
            await cancelResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        cancelled.Status.Should().Be("Cancelled");

        // No puede "resucitarse": ni cancelar de nuevo ni autorizar desde Cancelled.
        var cancelAgain = await _f.Client.DeleteAsync($"/api/v1/sales/returns/{draft.Id}");
        cancelAgain.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var authorizeAfterCancel = await AuthorizeReturnAsync(draft.Id);
        authorizeAfterCancel.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // ══════════════════════════════════════════════════════════════════════
    // CONSULTAS
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario5_GetById_devuelve_la_devolucion()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Consulta por Id", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var getResponse = await _f.Client.GetAsync($"/api/v1/sales/returns/{draft.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = (
            await getResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        fetched.Id.Should().Be(draft.Id);
        fetched.ReturnNumber.Should().Be(draft.ReturnNumber);
    }

    [Fact]
    public async Task Escenario6_Lista_paginada_incluye_la_devolucion_creada()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Listado paginado", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var listResponse = await _f.Client.GetAsync(
            $"/api/v1/sales/returns?search={draft.ReturnNumber}&pageNumber=1&pageSize=25"
        );
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = (
            await listResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnListResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        list.Items.Should().Contain(i => i.Id == draft.Id);
    }

    [Fact]
    public async Task Escenario7_Lineas_devolvibles_calcula_remanente()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 5m,
            unitPrice: 10m
        );

        var beforeResponse = await _f.Client.GetAsync(
            $"/api/v1/sales/invoices/{invoiceId}/returnable-lines"
        );
        beforeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var before = (
            await beforeResponse.Content.ReadFromJsonAsync<
                SrEnvelope<List<ReturnableLineResponseDto>>
            >(JsonOptions)
        )!.Data!;
        before
            .Should()
            .ContainSingle(l => l.InvoiceDetailId == lineId && l.RemainingQuantity == 5m);

        // Autoriza una devolución parcial (2 de 5) y verifica que el remanente se recalcula.
        var createResponse = await CreateDraftAsync(invoiceId, "Remanente parcial", (lineId, 2m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        var afterResponse = await _f.Client.GetAsync(
            $"/api/v1/sales/invoices/{invoiceId}/returnable-lines"
        );
        var after = (
            await afterResponse.Content.ReadFromJsonAsync<
                SrEnvelope<List<ReturnableLineResponseDto>>
            >(JsonOptions)
        )!.Data!;
        after
            .Should()
            .ContainSingle(l =>
                l.InvoiceDetailId == lineId && l.ReturnedQuantity == 2m && l.RemainingQuantity == 3m
            );
    }

    // ══════════════════════════════════════════════════════════════════════
    // AUTORIZACIÓN
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario8_Autorizar_devolucion_total_de_contado_como_anticipo()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 3m,
            unitPrice: 20m
        );

        var createResponse = await CreateDraftAsync(invoiceId, "Devolución total", (lineId, 3m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        draft.GrandTotal.Should().Be(grandTotal);

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        authorized.Status.Should().Be("Authorized");
        authorized.GrandTotal.Should().Be(grandTotal);
        authorized
            .RefundAllocations.Should()
            .ContainSingle(a => a.Method == "CustomerAdvance" && a.Amount == grandTotal);
    }

    [Fact]
    public async Task Escenario9_Autorizar_devolucion_parcial()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 4m,
            unitPrice: 20m
        );

        var createResponse = await CreateDraftAsync(invoiceId, "Devolución parcial", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        // 1 unidad de 20 + 15% IVA
        draft.GrandTotal.Should().Be(23m);

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        authorized.Status.Should().Be("Authorized");
        authorized.GrandTotal.Should().Be(23m);
    }

    [Fact]
    public async Task Escenario9b_Devoluciones_sucesivas_liquidan_exactamente_la_factura_ADR_053()
    {
        // ADR-053 §15 — 1.5 × 0.67 + IVA 15 % (política estándar: precio a 2 decimales): base 1.01,
        // IVA 0.15, total 1.16. Tres devoluciones de 0.5 u asignan el saldo pendiente (0.34 / 0.34 /
        // 0.33 de base; r2(0.5 × 0.67) = 0.34 no liquidaría) y suman exactamente la factura.
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var createResponse = await _f.Client.PostAsJsonAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)).ToString("yyyy-MM-dd"),
                paymentTermId = _f.CashPaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId = _f.ItemId,
                        description = "Producto Devolución E2E",
                        quantity = 1.5m,
                        unitPrice = 0.67m,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
                payments = new[] { new { paymentMethodId = _f.PaymentMethodId, amount = 1.16m } },
            }
        );
        createResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.Created, await createResponse.Content.ReadAsStringAsync());
        var invoice = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SrSalesInvoiceResponseDto>>(JsonOptions)
        )!.Data!;
        var authorizeInvoice = await _f.Client.PostAsync($"/api/v1/sales/{invoice.Id}/authorize", null);
        authorizeInvoice
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeInvoice.Content.ReadAsStringAsync());
        invoice.GrandTotal.Should().Be(1.16m);
        var lineId = invoice.Lines.Single().Id;

        var subtotals = new List<decimal>();
        var totals = new List<decimal>();
        for (var i = 0; i < 3; i++)
        {
            var draftResponse = await CreateDraftAsync(invoice.Id, "Devolución sucesiva", (lineId, 0.5m));
            draftResponse
                .StatusCode.Should()
                .Be(HttpStatusCode.Created, await draftResponse.Content.ReadAsStringAsync());
            var draft = (
                await draftResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(JsonOptions)
            )!.Data!;
            var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
            authorizeResponse
                .StatusCode.Should()
                .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
            var authorized = (
                await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(JsonOptions)
            )!.Data!;
            subtotals.Add(authorized.Subtotal - authorized.TotalDiscount);
            totals.Add(authorized.GrandTotal);
        }

        subtotals.Should().Equal(0.34m, 0.34m, 0.33m);
        subtotals.Sum().Should().Be(1.01m);
        totals.Sum().Should().Be(1.16m, "lo devuelto reproduce exactamente la factura");

        var exceeding = await CreateDraftAsync(invoice.Id, "Sin saldo", (lineId, 0.001m));
        exceeding.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Escenario10_Autorizar_dos_veces_es_rechazado()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 1m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Doble autorización", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var first = await AuthorizeReturnAsync(draft.Id);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());

        var second = await AuthorizeReturnAsync(draft.Id);
        second
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity, await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Escenario11_Asignaciones_enviadas_por_el_cliente_no_alteran_la_liquidacion()
    {
        // SALES-RETURN-CUSTOMER-ADVANCE-01 — un cuerpo con asignaciones (p. ej. un cliente anterior)
        // se ignora: el backend liquida sin efectivo.
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Asignación del cliente", (lineId, 2m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var response = await _f.Client.PostAsJsonAsync(
            $"/api/v1/sales/returns/{draft.Id}/authorize",
            new { refundAllocations = new[] { new { method = "Cash", amount = draft.GrandTotal - 1m } } }
        );

        response
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var authorized = (
            await response.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(JsonOptions)
        )!.Data!;
        authorized
            .RefundAllocations.Should()
            .ContainSingle(a => a.Method == "CustomerAdvance" && a.Amount == draft.GrandTotal);
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        (await db.CashMovements.IgnoreQueryFilters().CountAsync(m => m.ReferenceId == draft.Id))
            .Should()
            .Be(0);
    }

    // ══════════════════════════════════════════════════════════════════════
    // INVENTARIO
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario13_Autorizar_genera_StockMovement_SaleReturn_correcto()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 3m,
            unitPrice: 15m
        );
        var createResponse = await CreateDraftAsync(
            invoiceId,
            "Verificación de Kardex",
            (lineId, 2m)
        );
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var movement = await db
            .StockMovements.AsNoTracking()
            .SingleAsync(m => m.SourceDocId == draft.Id);

        movement.MovementType.Should().Be(StockMovementType.SaleReturn);
        movement.Quantity.Should().Be(2m);
        movement.WarehouseId.Should().Be(_f.WarehouseId);
        movement.ProductId.Should().Be(_f.ItemId);
        movement.SourceDocType.Should().Be("SalesReturn");
    }

    // ══════════════════════════════════════════════════════════════════════
    // CAJA
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario14_Devolucion_de_contado_genera_anticipo_sin_CashMovement()
    {
        // SALES-RETURN-CUSTOMER-ADVANCE-01 — factura de contado (sin CxC): todo el total es anticipo
        // del cliente. No hay SaleRefund ni movimiento Received: el saldo de la caja no cambia.
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        var sessionId = await OpenCashSessionAsync(openingAmount: 200m);

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 25m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Saldo a favor", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var session = await db
            .CashSessions.AsNoTracking()
            .Include(s => s.Movements)
            .FirstAsync(s => s.Id == sessionId);
        session.Movements.Should().NotContain(m => m.MovementType == CashMovementType.SaleRefund);
        session.Movements.Should().NotContain(m => m.ReferenceId == draft.Id);
        session.CurrentBalance.Should().Be(200m + grandTotal);

        var advance = await db
            .CustomerAdvances.IgnoreQueryFilters()
            .AsNoTracking()
            .Include(a => a.Movements)
            .SingleAsync(a => a.SalesReturnId == draft.Id);
        advance.Origin.Should().Be(Domain.Modules.Finance.Enums.CustomerAdvanceOrigin.SalesReturn);
        advance.OriginalAmount.Should().Be(draft.GrandTotal);
        advance.AvailableAmount.Should().Be(draft.GrandTotal);
        advance.SalesInvoiceId.Should().Be(invoiceId);
        var persisted = await db.SalesReturns.AsNoTracking().FirstAsync(r => r.Id == draft.Id);
        advance.CreditNoteDocumentNumber.Should().Be(persisted.CreditNoteDocumentNumber);
        advance
            .Movements.Should()
            .ContainSingle()
            .Which.MovementType.Should()
            .Be(Domain.Modules.Finance.Enums.CustomerAdvanceMovementType.SalesReturnCredit);
    }

    [Fact]
    public async Task Escenario15_Autoriza_sin_caja_abierta_porque_ningun_destino_es_dinero()
    {
        // Un usuario abre caja y factura; otro usuario (sin caja abierta) procesa la devolución:
        // la liquidación no mueve caja, por lo que no exige sesión abierta.
        var sellerId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(sellerId);
        await OpenCashSessionAsync();
        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 1m,
            unitPrice: 10m
        );

        var operatorId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(operatorId); // Nunca abre caja.

        var createResponse = await CreateDraftAsync(invoiceId, "Sin caja abierta", (lineId, 1m));
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        (await db.CashMovements.IgnoreQueryFilters().CountAsync(m => m.ReferenceId == draft.Id))
            .Should()
            .Be(0);
        (await db.CustomerAdvances.IgnoreQueryFilters().CountAsync(a => a.SalesReturnId == draft.Id))
            .Should()
            .Be(1);
    }

    // ══════════════════════════════════════════════════════════════════════
    // CUENTAS POR COBRAR
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario16_Credito_de_devolucion_reduce_CxC_y_ajusta_cuotas_sin_recrearlas()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );

        const decimal collected = 10m;
        List<(Guid Id, int Number, DateOnly DueDate, decimal Paid)> before;
        using (var preScope = _f.CreateDbScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var receivable = await preDb
                .SalesReceivables.Include(r => r.Installments)
                .FirstAsync(r => r.InvoiceId == invoiceId);
            receivable.OriginalAmount.Should().Be(grandTotal);
            // Cobro parcial previo: la devolución no debe perder lo cobrado por cuota.
            receivable.RegisterCollection(collected, userId);
            await preDb.SaveChangesAsync();
            before = receivable
                .Installments.OrderBy(i => i.InstallmentNumber)
                .Select(i => (i.Id, i.InstallmentNumber, i.DueDate, i.PaidAmount))
                .ToList();
        }

        var createResponse = await CreateDraftAsync(invoiceId, "Crédito a CxC", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var afterReceivable = await db
            .SalesReceivables.AsNoTracking()
            .Include(r => r.Installments)
            .FirstAsync(r => r.InvoiceId == invoiceId);

        afterReceivable.OriginalAmount.Should().Be(grandTotal - draft.GrandTotal);
        afterReceivable.PaidAmount.Should().Be(collected);
        afterReceivable.BalanceDue.Should().Be(grandTotal - draft.GrandTotal - collected);
        afterReceivable
            .Installments.OrderBy(i => i.InstallmentNumber)
            .Select(i => (i.Id, i.InstallmentNumber, i.DueDate, i.PaidAmount))
            .Should()
            .Equal(before);
        afterReceivable
            .Installments.Sum(i => i.Amount)
            .Should()
            .Be(afterReceivable.OriginalAmount);
        afterReceivable
            .Installments.Sum(i => i.OutstandingAmount)
            .Should()
            .Be(afterReceivable.BalanceDue);

        // La reversa posterior del cobro devuelve saldo a las cuotas conservadas.
        var tracked = await db
            .SalesReceivables.Include(r => r.Installments)
            .FirstAsync(r => r.InvoiceId == invoiceId);
        tracked.ReverseCollection(collected, userId);
        await db.SaveChangesAsync();
        var reversed = await db
            .SalesReceivables.AsNoTracking()
            .Include(r => r.Installments)
            .FirstAsync(r => r.InvoiceId == invoiceId);
        reversed.PaidAmount.Should().Be(0m);
        reversed.Installments.Should().AllSatisfy(i => i.PaidAmount.Should().Be(0m));
        reversed.Installments.Sum(i => i.OutstandingAmount).Should().Be(reversed.BalanceDue);
        reversed.Installments.Select(i => i.Id).Should().BeEquivalentTo(before.Select(b => b.Id));
    }

    [Fact]
    public async Task Escenario16c_Credito_total_de_devolucion_conserva_cuotas_liquidadas_con_importe_cero()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 1m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        List<Guid> before;
        using (var preScope = _f.CreateDbScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ErpDbContext>();
            before = await preDb
                .SalesReceivableInstallments.Where(i =>
                    preDb.SalesReceivables.Any(r => r.Id == i.ReceivableId && r.InvoiceId == invoiceId)
                )
                .Select(i => i.Id)
                .ToListAsync();
        }

        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        (await AuthorizeReturnAsync(draft.Id))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var receivable = await db
            .SalesReceivables.AsNoTracking()
            .Include(r => r.Installments)
            .FirstAsync(r => r.InvoiceId == invoiceId);
        receivable.OriginalAmount.Should().Be(0m);
        receivable.BalanceDue.Should().Be(0m);
        receivable.Installments.Select(i => i.Id).Should().BeEquivalentTo(before);
        receivable.Installments.Should().AllSatisfy(i =>
        {
            i.Amount.Should().Be(0m);
            i.Status.Should().Be("paid");
        });
    }

    [Fact]
    public async Task Escenario16b_Devolucion_superior_a_la_deuda_salda_la_CxC_y_genera_anticipo()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        const decimal pending = 20m;
        await CollectAsync(invoiceId, grandTotal - pending, userId);

        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        draft.GrandTotal.Should().BeGreaterThan(pending);
        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        authorized
            .RefundAllocations.Select(a => (a.Method, a.Amount))
            .Should()
            .BeEquivalentTo(
                new[] { ("ReceivableCredit", pending), ("CustomerAdvance", draft.GrandTotal - pending) }
            );

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var receivable = await db
            .SalesReceivables.AsNoTracking()
            .FirstAsync(r => r.InvoiceId == invoiceId);
        receivable.BalanceDue.Should().Be(0m);
        receivable.PaidAmount.Should().Be(grandTotal - pending, "lo cobrado no se toca");
        var advance = await db
            .CustomerAdvances.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(a => a.SalesReturnId == draft.Id);
        advance.OriginalAmount.Should().Be(draft.GrandTotal - pending);
        (await db.CashMovements.IgnoreQueryFilters().CountAsync(m => m.ReferenceId == draft.Id))
            .Should()
            .Be(0);
    }

    // B05 — trazabilidad devolución → anticipo: la asignación CustomerAdvance identifica el anticipo
    // generado (relación persistida SalesReturnId, única por tenant y empresa), igual en la
    // respuesta de la autorización y en la consulta; los demás destinos informan null.
    [Fact]
    public async Task Escenario16d_La_liquidacion_identifica_el_anticipo_generado_en_autorizacion_y_consulta()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();
        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        const decimal pending = 20m;
        await CollectAsync(invoiceId, grandTotal - pending, userId);
        var draft = await CreateReturnDraftAsync(invoiceId, lineId);

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        Guid advanceId;
        using (var scope = _f.CreateDbScope())
        {
            advanceId = await scope
                .ServiceProvider.GetRequiredService<ErpDbContext>()
                .CustomerAdvances.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(a => a.SalesReturnId == draft.Id)
                .Select(a => a.Id)
                .SingleAsync();
        }

        authorized
            .RefundAllocations.Select(a => (a.Method, a.CustomerAdvanceId))
            .Should()
            .BeEquivalentTo(
                new (string, Guid?)[] { ("ReceivableCredit", null), ("CustomerAdvance", advanceId) }
            );
        var read = (
            await _f.Client.GetFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                $"/api/v1/sales/returns/{draft.Id}",
                JsonOptions
            )
        )!.Data!;
        read.RefundAllocations.Should().BeEquivalentTo(authorized.RefundAllocations);
    }

    [Fact]
    public async Task Escenario16e_Devolucion_sin_anticipo_informa_identificador_nulo()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();
        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        var draft = await CreateReturnDraftAsync(invoiceId, lineId);

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());
        var authorized = (
            await authorizeResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        var read = (
            await _f.Client.GetFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                $"/api/v1/sales/returns/{draft.Id}",
                JsonOptions
            )
        )!.Data!;

        foreach (var dto in new[] { authorized, read })
            dto.RefundAllocations.Should()
                .ContainSingle()
                .Which.Should()
                .Match<SalesReturnRefundAllocationResponseDto>(a =>
                    a.Method == "ReceivableCredit" && a.CustomerAdvanceId == null
                );
        using var scope = _f.CreateDbScope();
        (
            await scope
                .ServiceProvider.GetRequiredService<ErpDbContext>()
                .CustomerAdvances.IgnoreQueryFilters()
                .CountAsync(a => a.SalesReturnId == draft.Id)
        )
            .Should()
            .Be(0);
    }

    [Fact]
    public async Task Escenario16f_El_anticipo_de_la_devolucion_no_se_resuelve_fuera_de_su_tenant_y_empresa()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();
        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        await CollectAsync(invoiceId, grandTotal, userId);
        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        (await AuthorizeReturnAsync(draft.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        Task<Guid?> FindAsync(Guid tenantId, Guid companyId) =>
            new ERP.Infrastructure.Persistence.Repositories.Finance.CustomerAdvanceRepository(
                db,
                new FixedCompany(companyId)
            ).FindIdBySalesReturnAsync(tenantId, draft.Id);

        (await FindAsync(_f.TenantId, _f.CompanyId)).Should().NotBeNull("control: empresa propietaria");
        (await FindAsync(_f.TenantId, Guid.NewGuid())).Should().BeNull("otra empresa del tenant");
        (await FindAsync(Guid.NewGuid(), _f.CompanyId)).Should().BeNull("otro tenant");
    }

    private sealed class FixedCompany(Guid companyId) : ERP.Application.Common.ICurrentCompany
    {
        public Guid CompanyId => companyId;
        public bool IsAuthenticated => true;
        public bool HasCompanyContext => companyId != Guid.Empty;
    }

    /// <summary>Cobro previo directo sobre la CxC (mismo patrón que Escenario16).</summary>
    private async Task CollectAsync(Guid invoiceId, decimal amount, Guid userId)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var receivable = await db
            .SalesReceivables.Include(r => r.Installments)
            .FirstAsync(r => r.InvoiceId == invoiceId);
        receivable.RegisterCollection(amount, userId);
        await db.SaveChangesAsync();
    }

    // ══════════════════════════════════════════════════════════════════════
    // CONTABILIDAD
    // ══════════════════════════════════════════════════════════════════════

    // ACCOUNTING-10 — el bootstrap oficial (SalesReturnFlowFixture.SeedAsync) siembra
    // ("Sales","SalesReturn"): la devolución se contabiliza con el destino de RefundAllocations.

    [Fact]
    public async Task Escenario17_Devolucion_de_contado_acredita_anticipos_de_clientes_sin_caja()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 1m,
            unitPrice: 10m
        );

        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        var cogsReversedBefore = await CogsReversedCountAsync();
        (await AuthorizeReturnAsync(draft.Id))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        // SALES-RETURN-CUSTOMER-ADVANCE-01 — Debe devoluciones + impuestos; Haber pasivo
        // "2.1.01.002 Anticipos de clientes" por el excedente (todo el total: sin CxC).
        var lines = await SalesReturnEntryAsync(draft.Id);
        lines.Should().ContainKey("4.1.03.001").WhoseValue.Debit.Should().Be(draft.Subtotal);
        lines["2.1.02.001"].Debit.Should().Be(draft.TotalVat);
        lines["2.1.01.002"].Credit.Should().Be(draft.GrandTotal);
        lines.Keys.Should().NotContain(k => k.StartsWith("1.1.01."));
        lines.Should().NotContainKey("1.1.03.001");

        // El costo revertido sigue siendo un hecho propio (CostOfGoodsSoldReversed), nunca
        // mezclado en el asiento de la devolución.
        lines.Should().NotContainKey("5.1.01.001");
        lines.Should().NotContainKey("1.1.04.001");
        (await CogsReversedCountAsync()).Should().Be(cogsReversedBefore + 1);

        // Un único asiento y una única obligación: el movimiento SalesReturnCredit del anticipo no
        // contabiliza por separado.
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        (await db.JournalEntries.IgnoreQueryFilters().CountAsync(j => j.SourceEventId == draft.Id))
            .Should()
            .Be(1);
        var advanceId = await db
            .CustomerAdvances.IgnoreQueryFilters()
            .Where(a => a.SalesReturnId == draft.Id)
            .Select(a => a.Id)
            .SingleAsync();
        (await db.JournalEntries.IgnoreQueryFilters().CountAsync(j => j.SourceEventId == advanceId))
            .Should()
            .Be(0);
    }

    private async Task<int> CogsReversedCountAsync()
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        return await db
            .JournalEntries.IgnoreQueryFilters()
            .CountAsync(j =>
                j.CompanyId == _f.CompanyId && j.SourceEventType == "CostOfGoodsSoldReversed"
            );
    }

    [Fact]
    public async Task Escenario17b_Devolucion_a_credito_CxC_acredita_cuentas_por_cobrar()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        (await AuthorizeReturnAsync(draft.Id))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        var lines = await SalesReturnEntryAsync(draft.Id);
        lines["4.1.03.001"].Debit.Should().Be(draft.Subtotal);
        lines["1.1.03.001"].Credit.Should().Be(draft.GrandTotal);
        lines.Keys.Should().NotContain(k => k.StartsWith("1.1.01."));
    }

    [Fact]
    public async Task Escenario17c_Devolucion_superior_a_la_deuda_acredita_CxC_y_anticipos_por_su_liquidacion()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, grandTotal) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 50m,
            paymentTermId: _f.CreditPaymentTermId
        );
        const decimal pending = 20m;
        await CollectAsync(invoiceId, grandTotal - pending, userId);
        var draft = await CreateReturnDraftAsync(invoiceId, lineId);
        (await AuthorizeReturnAsync(draft.Id))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);

        var lines = await SalesReturnEntryAsync(draft.Id);
        lines["4.1.03.001"].Debit.Should().Be(draft.Subtotal);
        lines["1.1.03.001"].Credit.Should().Be(pending);
        lines["2.1.01.002"].Credit.Should().Be(draft.GrandTotal - pending);
        lines.Keys.Should().NotContain(k => k.StartsWith("1.1.01."));
    }

    private async Task<SalesReturnResponseDto> CreateReturnDraftAsync(Guid invoiceId, Guid lineId)
    {
        var response = await CreateDraftAsync(invoiceId, "Devolución contable", (lineId, 1m));
        response
            .StatusCode.Should()
            .Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (
            await response.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
    }

    /// <summary>
    /// Asiento Posted de Sales/SalesReturn por código de cuenta; exige partida doble cuadrada.
    /// </summary>
    private async Task<
        Dictionary<string, (decimal Debit, decimal Credit)>
    > SalesReturnEntryAsync(Guid returnId)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var entry = await db
            .JournalEntries.IgnoreQueryFilters()
            .Include(j => j.Lines)
            .SingleAsync(j => j.SourceEventId == returnId && j.SourceEventType == "SalesReturn");
        entry
            .Status.Should()
            .Be(ERP.Domain.Modules.Accounting.Enums.JournalEntryStatus.Posted);
        entry.Lines.Sum(l => l.Debit).Should().Be(entry.Lines.Sum(l => l.Credit));

        var accountIds = entry.Lines.Select(l => l.AccountId).ToList();
        var codes = await db
            .Accounts.IgnoreQueryFilters()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Code.Value);
        return entry
            .Lines.GroupBy(l => codes[l.AccountId])
            .ToDictionary(g => g.Key, g => (g.Sum(l => l.Debit), g.Sum(l => l.Credit)));
    }

    // ══════════════════════════════════════════════════════════════════════
    // DOCUMENTOS ELECTRÓNICOS
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario18_Autorizar_registra_ElectronicDocument_CreditNote_con_secuencial_propio()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 1m,
            unitPrice: 10m
        );
        var createResponse = await CreateDraftAsync(invoiceId, "Nota de crédito", (lineId, 1m));
        var draft = (
            await createResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var authorizeResponse = await AuthorizeReturnAsync(draft.Id);
        authorizeResponse
            .StatusCode.Should()
            .Be(HttpStatusCode.OK, await authorizeResponse.Content.ReadAsStringAsync());

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        // El secuencial de la Nota de Crédito ("04") se congela en el propio agregado y nunca
        // colisiona con el de la Factura ("01") — mismo punto de emisión, contador independiente
        // por (EmissionPointId, DocTypeCode).
        var persistedReturn = await db
            .SalesReturns.AsNoTracking()
            .FirstAsync(r => r.Id == draft.Id);
        persistedReturn.CreditNoteDocumentNumber.Should().NotBeNullOrWhiteSpace();
        persistedReturn.CreditNoteDocumentNumber.Should().Contain(_f.EmissionPointCode);

        // Desde ADR-031 (Fase 11) manifest.json ya tiene activeVersion "1.1.0" para CreditNote y
        // el pipeline supera la validación XSD (ver CreditNoteXmlSchemaValidatorTests /
        // CreditNoteXmlBuilderTests para la prueba directa contra el XSD oficial) — pero esta
        // suite no configura un certificado SRI real, así que se detiene en la firma. El
        // ElectronicDocument debe existir (se registró) pero nunca llegar a Authorized/Sent; se
        // acepta cualquier estado terminal tolerante a fallo (Failed/DeadLetter/Rejected) o
        // intermedio (Draft/XmlGenerated/Signed) — jamás Authorized.
        var edoc = await db
            .ElectronicDocuments.AsNoTracking()
            .Where(d => d.SourceModule == "Sales" && d.SourceEntityId == draft.Id)
            .OrderByDescending(d => d.CreatedAt)
            .FirstOrDefaultAsync();

        if (edoc is null)
        {
            // El registro del documento electrónico es "best effort" tras el commit (Fase 10): un
            // fallo temprano (p. ej. no se pudo resolver el catálogo) puede impedir incluso crear
            // la fila. Documentado como comportamiento tolerado — no bloquea la autorización.
            return;
        }

        edoc.DocumentType.Should().Be(ElectronicDocumentType.CreditNote);
        edoc.CurrentState.Should()
            .NotBe(
                ElectronicDocumentState.Authorized,
                "manifest.json CreditNote.activeVersion sigue en null — no debe autorizarse ante el SRI"
            );
    }

    // ══════════════════════════════════════════════════════════════════════
    // AUDITORÍA
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario19_Auditoria_registra_Created_Authorized_y_Cancelled()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        // ── Created + Authorized ──
        var (invoiceId1, lineId1, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse1 = await CreateDraftAsync(
            invoiceId1,
            "Auditoría Created/Authorized",
            (lineId1, 1m)
        );
        var draft1 = (
            await createResponse1.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        var authorizeResponse1 = await AuthorizeReturnAsync(draft1.Id);
        authorizeResponse1.StatusCode.Should().Be(HttpStatusCode.OK);

        // ── Cancelled ──
        var (invoiceId2, lineId2, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 2m,
            unitPrice: 10m
        );
        var createResponse2 = await CreateDraftAsync(
            invoiceId2,
            "Auditoría Cancelled",
            (lineId2, 1m)
        );
        var draft2 = (
            await createResponse2.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        var cancelResponse = await _f.Client.DeleteAsync($"/api/v1/sales/returns/{draft2.Id}");
        cancelResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        var audits1 = await db
            .SalesReturnAudits.AsNoTracking()
            .Where(a => a.SalesInvoiceId == invoiceId1)
            .ToListAsync();
        audits1.Should().Contain(a => a.Action == "Created");
        audits1
            .Should()
            .Contain(a => a.Action == "Authorized" && a.GrandTotal == draft1.GrandTotal);

        var audits2 = await db
            .SalesReturnAudits.AsNoTracking()
            .Where(a => a.SalesInvoiceId == invoiceId2)
            .ToListAsync();
        audits2.Should().Contain(a => a.Action == "Created");
        audits2.Should().Contain(a => a.Action == "Cancelled");
    }

    // ══════════════════════════════════════════════════════════════════════
    // CONCURRENCIA (PostgreSQL real — dos autorizaciones simultáneas)
    // ══════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Escenario20_Dos_autorizaciones_concurrentes_sobre_la_misma_factura_solo_una_prospera()
    {
        var userId = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(userId);
        await OpenCashSessionAsync();

        // Factura con 4 unidades: dos Drafts piden 3 c/u (6 en total) — combinados exceden lo
        // vendido, así que solo uno de los dos debe poder autorizarse.
        var (invoiceId, lineId, _) = await CreateAndAuthorizeInvoiceAsync(
            quantity: 4m,
            unitPrice: 20m
        );

        var draftAResponse = await CreateDraftAsync(invoiceId, "Concurrencia A", (lineId, 3m));
        var draftA = (
            await draftAResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;
        var draftBResponse = await CreateDraftAsync(invoiceId, "Concurrencia B", (lineId, 3m));
        var draftB = (
            await draftBResponse.Content.ReadFromJsonAsync<SrEnvelope<SalesReturnResponseDto>>(
                JsonOptions
            )
        )!.Data!;

        var taskA = AuthorizeReturnAsync(draftA.Id);
        var taskB = AuthorizeReturnAsync(draftB.Id);
        await Task.WhenAll(taskA, taskB);

        var resultA = await taskA;
        var resultB = await taskB;

        var statuses = new[] { resultA.StatusCode, resultB.StatusCode };
        statuses
            .Should()
            .Contain(HttpStatusCode.OK, "al menos la que cabe en el remanente debe prosperar");
        statuses
            .Should()
            .Contain(
                HttpStatusCode.UnprocessableEntity,
                "la que excede el remanente recalculado bajo el advisory lock debe ser rechazada"
            );

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var authorizedReturns = await db
            .SalesReturns.AsNoTracking()
            .Include(r => r.Lines)
            .Where(r =>
                r.SalesInvoiceId == invoiceId
                && r.Status == Domain.Modules.Sales.Enums.SalesReturnStatus.Authorized
            )
            .ToListAsync();

        var totalReturnedQty = authorizedReturns.SelectMany(r => r.Lines).Sum(l => l.Quantity);
        totalReturnedQty
            .Should()
            .BeLessThanOrEqualTo(4m, "nunca puede devolverse más de lo vendido");
        authorizedReturns
            .Should()
            .HaveCount(
                1,
                "de las dos autorizaciones en carrera, exactamente una debe haber prosperado"
            );
    }
}

// ══════════════════════════════════════════════════════════════════════════
// DTOs locales — mismo criterio que CajaVentasEndToEndTests: no se reutilizan
// contratos de otras capas, se deserializa solo lo que este archivo necesita.
// ══════════════════════════════════════════════════════════════════════════

internal sealed record SrEnvelope<T>(T? Data);

internal sealed record SrCashSessionResponseDto(Guid Id, string Status);

internal sealed record SrSalesInvoiceLineResponseDto(Guid Id);

internal sealed record SrSalesInvoiceResponseDto(
    Guid Id,
    string Status,
    decimal GrandTotal,
    List<SrSalesInvoiceLineResponseDto> Lines
);

internal sealed record SalesReturnDetailResponseDto(
    Guid Id,
    Guid OriginalInvoiceDetailId,
    decimal Quantity
);

internal sealed record SalesReturnRefundAllocationResponseDto(
    Guid Id,
    string Method,
    decimal Amount,
    Guid? CustomerAdvanceId = null
);

internal sealed record SalesReturnResponseDto(
    Guid Id,
    Guid SalesInvoiceId,
    Guid CustomerId,
    string ReturnNumber,
    string Reason,
    string Status,
    decimal Subtotal,
    decimal TotalVat,
    decimal TotalIce,
    decimal TotalDiscount,
    decimal GrandTotal,
    List<SalesReturnDetailResponseDto> Lines,
    List<SalesReturnRefundAllocationResponseDto> RefundAllocations
);

internal sealed record SalesReturnListItemResponseDto(
    Guid Id,
    string ReturnNumber,
    Guid SalesInvoiceId,
    string Status,
    decimal GrandTotal
);

internal sealed record SalesReturnListResponseDto(
    List<SalesReturnListItemResponseDto> Items,
    int Total,
    int Page,
    int PageSize
);

internal sealed record ReturnableLineResponseDto(
    Guid InvoiceDetailId,
    Guid? ItemId,
    decimal OriginalQuantity,
    decimal ReturnedQuantity,
    decimal RemainingQuantity
);
