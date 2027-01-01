using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Common.Interfaces.SRI;
using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Application.Modules.ElectronicDocuments.Services;
using ERP.Application.Modules.ElectronicInvoicing.Services;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Caja.Enums;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Integration;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Seeding.Steps;
using ERP.Infrastructure.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ERP.API.Tests.Integration;

/// <summary>
/// SRI simulado SOLO en los puertos externos (certificado, firma XAdES, SOAP de recepción y autorización):
/// la generación XML, la validación XSD, los estados del comprobante y su recuperación son los reales. Nunca
/// se transmite nada al SRI.
/// </summary>
public sealed class ScriptedSri :
    ISriReceptionClient, ISriAuthorizationClient, IElectronicDocumentSigningService, ISriCertificateStatusResolver
{
    public const string Authorized = "AUTORIZADO";
    public const string NotAuthorized = "NO AUTORIZADO";
    public const string Pending = "EN PROCESO";

    private volatile string _mode = Authorized;
    public string Mode { get => _mode; set => _mode = value; }

    public Task<SriReceptionResult> SendAsync(byte[] signedXmlBytes, string wsdlUrl, CancellationToken ct = default) =>
        Task.FromResult(new SriReceptionResult { Status = "RECIBIDA" });

    public Task<SriAuthorizationResult> CheckAsync(string accessKey, string wsdlUrl, CancellationToken ct = default) =>
        Task.FromResult(Mode switch
        {
            Authorized => new SriAuthorizationResult
            {
                Status = Authorized,
                AuthorizationNumber = accessKey,
                AuthorizationDate = DateTime.UtcNow,
                DocumentXml = "<factura/>",
                Decisions = [new SriAuthorizationDecision(Authorized, DateTime.UtcNow, [])],
            },
            NotAuthorized => new SriAuthorizationResult
            {
                Status = NotAuthorized,
                Messages = ["[65] FECHA EMISIÓN EXTEMPORANEA (simulado)"],
                Decisions = [new SriAuthorizationDecision(NotAuthorized, DateTime.UtcNow, [])],
            },
            _ => new SriAuthorizationResult { Status = Pending },
        });

    public async Task<SriAuthorizationHistoryResult> QueryDecisionsAsync(string accessKey, string wsdlUrl, CancellationToken ct = default)
    {
        var result = await CheckAsync(accessKey, wsdlUrl, ct);
        return new SriAuthorizationHistoryResult(true, result.Decisions, null);
    }

    public Task<Result<SignedElectronicDocumentXml>> SignAsync(Guid tenantId, Guid companyId, ElectronicDocumentXml xml, CancellationToken ct = default) =>
        Task.FromResult(Result<SignedElectronicDocumentXml>.Success(
            new SignedElectronicDocumentXml(xml.Xml, xml.Encoding, xml.Version, xml.DocumentType, xml.AccessKey, DateTime.UtcNow)));

    public Task<SriCertificateStatus> ResolveAsync(SriSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SriCertificateStatus(true, true, true, DateTime.UtcNow.AddYears(1), "CN=Prueba", "CN=Prueba", null));
}

/// <summary>
/// ZH-PLATFORM-F5-B2 — PostgreSQL real: tenant protegido de ZH con la empresa facturadora (bootstrap contable
/// oficial, precisión, SRI de pruebas), matriz con punto ELECTRÓNICO 001-001 y cajas dedicadas, un punto físico
/// (caja 4), servicios facturables, un producto, cliente, condición de pago crédito/contado y forma de cobro
/// Crédito; segunda empresa de ZH con su propio servicio. Identidades de servicio aprovisionadas con el
/// aprovisionador protegido: A (facturación), B (aperturas concurrentes), C (revocación), V (sin permiso de
/// creación). Host con los servicios de contexto de producción y el SRI simulado.
/// </summary>
public sealed class FinancialInvoiceIntegrationFixture : IAsyncLifetime
{
    public static readonly (string ClientId, Guid ActorId) FinA = ("zh-inv-a", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c501"));
    public static readonly (string ClientId, Guid ActorId) FinB = ("zh-inv-b", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c502"));
    public static readonly (string ClientId, Guid ActorId) FinC = ("zh-inv-c", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c503"));
    public static readonly (string ClientId, Guid ActorId) FinView = ("zh-inv-view", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c504"));
    public static readonly (string ClientId, Guid ActorId) FinPhysical = ("zh-inv-physical", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c505"));
    public static readonly (string ClientId, Guid ActorId) FinRead = ("zh-inv-read", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c506"));

    /// <summary>ZH-PLATFORM-F5-C — solo contexto y consulta de cobros (sin registrar).</summary>
    public static readonly (string ClientId, Guid ActorId) FinCollectRead = ("zh-col-read", Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c507"));

    private readonly PostgreSqlTestWebAppFactory _factory = new();
    private readonly Guid _seedActor = Guid.NewGuid();

    public WebApplicationFactory<Program> App { get; private set; } = null!;
    public ScriptedSri Sri { get; } = new();
    public CapturingLoggerFactory Logs { get; } = new();

    public Guid ZhTenant { get; private set; }
    public Guid Issuer { get; private set; }
    public Guid SecondCompany { get; private set; }
    public Guid MainBranch { get; private set; }
    public Guid ElectronicPoint { get; private set; }
    public Guid PhysicalPoint { get; private set; }
    public Guid[] Registers { get; private set; } = [];
    public Guid Customer { get; private set; }
    public Guid ServiceItem { get; private set; }
    public Guid ProductItem { get; private set; }
    public Guid SecondCompanyService { get; private set; }
    public Guid CreditTerm { get; private set; }
    public Guid CashTerm { get; private set; }
    public Guid GlobalAdmin { get; private set; }
    public Guid OperatorA { get; private set; }
    public Guid OperatorB { get; private set; }
    public Guid OperatorC { get; private set; }
    public Guid OperatorV { get; private set; }
    public Guid OperatorP { get; private set; }

    // ZH-PLATFORM-F5-C — cobros bancarios.
    public Guid TransferMethod { get; private set; }
    public Guid CashMethod { get; private set; }
    public Guid CreditMethod { get; private set; }
    public Guid IssuerBankAccount { get; private set; }
    public Guid InactiveBankAccount { get; private set; }
    public Guid SecondCompanyBankAccount { get; private set; }
    public Guid IssuerBankLedgerAccount { get; private set; }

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
            db.Database.HasPendingModelChanges().Should().BeFalse("la baseline única refleja el modelo");

            var zh = Tenant.Create("ZH Technologies", $"f5b2-zh-{Guid.NewGuid():N}", _seedActor);
            db.Tenants.Add(zh);
            await db.SaveChangesAsync();
            ZhTenant = zh.Id;

            var issuer = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH Technologies S.A.", createdBy: _seedActor);
            var second = Company.CreateManaged(zh.Id, CompanyIdentityUpdateFixture.ValidRuc(), "ZH Segunda S.A.", createdBy: _seedActor);
            db.Companies.AddRange(issuer, second);
            db.AccountingOperationalPolicies.Add(ERP.Domain.Modules.Accounting.Entities.AccountingOperationalPolicy.Create(
                zh.Id, issuer.Id, ERP.Domain.Modules.Accounting.Enums.AccountingOperationalMode.Enabled,
                new DateOnly(1900, 1, 1), "Test", _seedActor));
            await db.SaveChangesAsync();
            (Issuer, SecondCompany) = (issuer.Id, second.Id);
            db.CompanyPrecisionPolicies.Add(CompanyPrecisionPolicy.CreateStandardCommercial(zh.Id, issuer.Id, _seedActor));
            db.CompanyPrecisionPolicies.Add(CompanyPrecisionPolicy.CreateStandardCommercial(zh.Id, second.Id, _seedActor));
            await db.SaveChangesAsync();

            _factory.MutableTenant.TenantId = zh.Id;
            _factory.MutableCompany.CompanyId = issuer.Id;

            var main = Branch.Create(zh.Id, "Matriz", "Av. Amazonas N24-100", "ZH-M",
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                isMainBranch: true, _seedActor, companyId: issuer.Id);
            db.Branches.Add(main);
            await db.SaveChangesAsync();
            MainBranch = main.Id;

            var establishment = Establishment.Create(zh.Id, main.Id, issuer.Id, "001", "Matriz", "Av. Amazonas N24-100", null, true, _seedActor);
            db.Establishments.Add(establishment);
            await db.SaveChangesAsync();
            var electronic = EmissionPoint.Create(zh.Id, issuer.Id, establishment.Id, "001", null, EmissionType.Electronic, true, _seedActor);
            var physical = EmissionPoint.Create(zh.Id, issuer.Id, establishment.Id, "002", null, EmissionType.Physical, false, _seedActor);
            db.EmissionPoints.AddRange(electronic, physical);
            await db.SaveChangesAsync();
            (ElectronicPoint, PhysicalPoint) = (electronic.Id, physical.Id);

            var registers = new[]
            {
                CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-FAC-A", "Caja facturación A", _seedActor, electronic.Id),
                CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-FAC-B", "Caja facturación B", _seedActor, electronic.Id),
                CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-FAC-C", "Caja facturación C", _seedActor, electronic.Id),
                CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-FAC-F", "Caja física", _seedActor, physical.Id),
                CashRegister.Create(zh.Id, issuer.Id, main.Id, "ZH-FAC-V", "Caja sin permiso", _seedActor, electronic.Id),
            };
            db.CashRegisters.AddRange(registers);
            await db.SaveChangesAsync();
            Registers = [.. registers.Select(r => r.Id)];

            var settings = SriSettings.Create(zh.Id, issuer.Id, 1, 1, "https://sri-simulado.invalid/ws", _seedActor);
            settings.AttachCertificate("tests/f5b2.p12", "f5b2.p12", 1024, DateTime.UtcNow, _seedActor);
            db.SriSettings.Add(settings);
            // Interruptor real de emisión electrónica habilitado desde ayer (como lo deja el guardado real).
            db.OrgSettings.Add(OrgSetting.Create(zh.Id, issuer.Id, ERP.Domain.Configuration.Enums.OrgScope.Company, issuer.Id,
                ERP.Domain.Configuration.Constants.OrgSettingKeys.ElectronicDocuments.EmissionEnabled, "true",
                ERP.Domain.Configuration.Enums.SettingDataType.Bool, _seedActor));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE org_settings SET created_at = {DateTime.UtcNow.AddDays(-1)} WHERE tenant_id = {zh.Id} AND company_id = {issuer.Id} AND key = {ERP.Domain.Configuration.Constants.OrgSettingKeys.ElectronicDocuments.EmissionEnabled}");

            var credit = PaymentTerm.Create(zh.Id, "30D", "30 días", installments: 1, daysBetweenInstallments: 30, createdBy: _seedActor);
            var cash = PaymentTerm.Create(zh.Id, ERP.Domain.MasterData.Constants.PaymentTermCodes.Cash, "Contado",
                installments: 1, daysBetweenInstallments: 0, createdBy: _seedActor);
            db.PaymentTerms.AddRange(credit, cash);
            db.PaymentMethods.AddRange(
                PaymentMethod.Create(zh.Id, "01", "Efectivo", requiresReference: false, isCreditAllowed: false, sortOrder: 1,
                    createdBy: _seedActor, affectsPhysicalCash: true),
                PaymentMethod.Create(zh.Id, "CRED", "Crédito", requiresReference: false, isCreditAllowed: true, sortOrder: 2, sriPaymentMethodCode: "20",
                    createdBy: _seedActor));
            await db.SaveChangesAsync();
            (CreditTerm, CashTerm) = (credit.Id, cash.Id);

            var customer = BusinessPartner.Create(zh.Id, "05", "1710034065", 1, "Cliente Suscriptor S.A.", _seedActor);
            db.BusinessPartners.Add(customer);
            await db.SaveChangesAsync();
            db.BusinessPartnerRoles.Add(BusinessPartnerRole.Create(zh.Id, customer.Id, RoleType.Customer, _seedActor));
            Customer = customer.Id;

            var vatCode = await db.SriVatRates.AsNoTracking()
                .Where(v => v.IsActive && v.Percentage == 15m).OrderBy(v => v.Code).Select(v => v.Code).FirstAsync();
            var serviceTypes = new[] { issuer.Id, second.Id }.ToDictionary(
                company => company,
                company => ItemTypeDefinition.Create(zh.Id, company, "SERV", "Servicio", 1, _seedActor));
            db.Set<ItemTypeDefinition>().AddRange(serviceTypes.Values);
            await db.SaveChangesAsync();
            Item NewItem(Guid company, string name, ItemNature nature) => Item.Create(
                zh.Id, sku: $"SKU-{Guid.NewGuid():N}"[..12], shortName: name, description: name, itemTypeId: serviceTypes[company].Id,
                defaultUomCode: "UNIT", taxConfig: ItemTaxConfig.Create(saleVatCode: vatCode, purchaseVatCode: null),
                saleConfig: ItemSaleConfig.Create(isForSale: true), stockConfig: ItemStockConfig.Create(stockControlEnabled: false),
                createdBy: _seedActor, companyId: company, nature: nature);
            var service = NewItem(issuer.Id, "Suscripción ERP ZH", ItemNature.Service);
            var product = NewItem(issuer.Id, "Equipo físico", ItemNature.Product);
            var otherService = NewItem(second.Id, "Servicio ajeno", ItemNature.Service);
            db.Set<Item>().AddRange(service, product, otherService);
            await db.SaveChangesAsync();
            (ServiceItem, ProductItem, SecondCompanyService) = (service.Id, product.Id, otherService.Id);

            var global = IdentityUser.Create($"f5b2g-{Guid.NewGuid():N}"[..14], "Global", "Admin", null, "TEST_PASSWORD_HASH", _seedActor);
            db.IdentityUsers.Add(global);
            await db.SaveChangesAsync();
            db.GlobalUserRoles.Add(GlobalUserRole.Create(global.Id, "Admin", _seedActor));
            GlobalAdmin = global.Id;

            await FiscalPeriodTestData.BootstrapAccountingAsync(
                db,
                scope.ServiceProvider.GetRequiredService<ERP.Application.Common.Services.ICompanyClock>(),
                new ERP.Application.Common.Interfaces.CompanyBootstrapContext(zh.Id, issuer.Id, _seedActor));
            await db.SaveChangesAsync();

            // ZH-PLATFORM-F5-C — transferencia (no física), cuentas bancarias de la empresa facturadora (activa e
            // inactiva, sobre "Bancos cuenta corriente" del plan oficial) y de la segunda empresa (ajena).
            var transfer = PaymentMethod.Create(zh.Id, "TRF", "Transferencia", requiresReference: true, isCreditAllowed: false,
                sortOrder: 3, createdBy: _seedActor, detailType: ERP.Domain.Modules.Sales.Enums.PaymentMethodDetailType.Transfer,
                sriPaymentMethodCode: "20");
            db.PaymentMethods.Add(transfer);
            var bank = Bank.Create(zh.Id, "ZHB", "Banco ZH", "Banco ZH", _seedActor);
            db.Banks.Add(bank);
            var ledger = await db.Accounts.IgnoreQueryFilters()
                .SingleAsync(a => a.TenantId == zh.Id && a.CompanyId == issuer.Id
                    && a.Code == ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.02.001"));
            var secondLedger = ERP.Domain.Modules.Accounting.Entities.Account.Create(zh.Id, second.Id,
                ERP.Domain.Modules.Accounting.ValueObjects.AccountCode.Create("1.1.02.001"), "Bancos segunda empresa", null,
                ERP.Domain.Modules.Accounting.Enums.AccountType.Asset, ERP.Domain.Modules.Accounting.Enums.AccountNature.Debit,
                allowsPosting: true, createdBy: _seedActor);
            db.Accounts.Add(secondLedger);
            ERP.Domain.Modules.Finance.Entities.CompanyBankAccount NewBankAccount(Guid company, string number, Guid ledgerId) =>
                ERP.Domain.Modules.Finance.Entities.CompanyBankAccount.Create(zh.Id, company, bank.Id,
                    ERP.Domain.Modules.Finance.Enums.BankAccountType.Checking, number, $"Cuenta {number}", ledgerId, _seedActor);
            var issuerAccount = NewBankAccount(issuer.Id, "2200112233", ledger.Id);
            var inactiveAccount = NewBankAccount(issuer.Id, "2200445566", ledger.Id);
            var secondAccount = NewBankAccount(second.Id, "3300112233", secondLedger.Id);
            db.CompanyBankAccounts.AddRange(issuerAccount, inactiveAccount, secondAccount);
            await db.SaveChangesAsync();
            inactiveAccount.Disable(_seedActor);
            await db.SaveChangesAsync();
            (TransferMethod, IssuerBankAccount, InactiveBankAccount, SecondCompanyBankAccount, IssuerBankLedgerAccount) =
                (transfer.Id, issuerAccount.Id, inactiveAccount.Id, secondAccount.Id, ledger.Id);
            CashMethod = await db.PaymentMethods.IgnoreQueryFilters().Where(m => m.TenantId == zh.Id && m.Code == "01")
                .Select(m => m.Id).SingleAsync();
            CreditMethod = await db.PaymentMethods.IgnoreQueryFilters().Where(m => m.TenantId == zh.Id && m.Code == "CRED")
                .Select(m => m.Id).SingleAsync();
        }

        Guid full, view;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var fullProfile = AccessProfile.Create(ZhTenant, Issuer, "Facturación integrada", null, _seedActor);
            var viewProfile = AccessProfile.Create(ZhTenant, Issuer, "Facturación sin crear", null, _seedActor);
            db.AccessProfiles.AddRange(fullProfile, viewProfile);
            // ZH-PLATFORM-F5-C: + finance.view/finance.create (cobros); el perfil sin crear solo lee Finanzas.
            foreach (var key in new[] { CajaPermissions.View, CajaPermissions.Open, SalesPermissions.View, SalesPermissions.Create, SalesPermissions.Update,
                         FinancePermissions.View, FinancePermissions.Create })
                db.AccessProfilePermissions.Add(AccessProfilePermission.Create(ZhTenant, fullProfile.Id, key, true, _seedActor));
            foreach (var key in new[] { CajaPermissions.View, CajaPermissions.Open, SalesPermissions.View, FinancePermissions.View })
                db.AccessProfilePermissions.Add(AccessProfilePermission.Create(ZhTenant, viewProfile.Id, key, true, _seedActor));
            await db.SaveChangesAsync();
            (full, view) = (fullProfile.Id, viewProfile.Id);
        }

        await using (var host = AppWith(IntegrationTestSecurity.BaseSettings(ZhTenant)))
        {
            OperatorA = await ProvisionAsync(host, "svc-f5b2-a", full);
            OperatorB = await ProvisionAsync(host, "svc-f5b2-b", full);
            OperatorC = await ProvisionAsync(host, "svc-f5b2-c", full);
            OperatorV = await ProvisionAsync(host, "svc-f5b2-v", view);
            OperatorP = await ProvisionAsync(host, "svc-f5b2-p", full);
        }

        App = AppWith(MainSettings(), captureLogs: true);
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private async Task<Guid> ProvisionAsync(WebApplicationFactory<Program> host, string username, Guid profileId)
    {
        using var scope = host.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
            .ProvisionAsync(new(ZhTenant, Issuer, MainBranch, username, "Servicio", username, profileId), GlobalAdmin);
        result.Rejection.Should().BeNull();
        return result.UserId!.Value;
    }

    public Dictionary<string, string?> MainSettings()
    {
        var s = IntegrationTestSecurity.BaseSettings(ZhTenant);
        IntegrationTestSecurity.AddClient(s, 0, IntegrationTestSecurity.AdminClientId, IntegrationTestSecurity.AdminActorId,
            IntegrationTestSecurity.AdminSecret, IntegrationScopes.Administrative, ["*"], ["*"]);
        var i = 1;
        Financial(s, i++, FinA, OperatorA, Registers[0], ElectronicPoint);
        Financial(s, i++, FinB, OperatorB, Registers[1], ElectronicPoint);
        Financial(s, i++, FinC, OperatorC, Registers[2], ElectronicPoint);
        Financial(s, i++, FinView, OperatorV, Registers[4], ElectronicPoint);
        Financial(s, i++, FinPhysical, OperatorP, Registers[3], PhysicalPoint);
        Financial(s, i++, FinRead, OperatorA, Registers[0], ElectronicPoint,
            [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceInvoicesRead]);
        Financial(s, i++, FinCollectRead, OperatorA, Registers[0], ElectronicPoint,
            [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceCollectionsRead]);
        return s;
    }

    private void Financial(Dictionary<string, string?> s, int index, (string ClientId, Guid ActorId) client,
        Guid operatorUserId, Guid register, Guid point, IEnumerable<string>? scopes = null)
    {
        IntegrationTestSecurity.AddClient(s, index, client.ClientId, client.ActorId,
            $"zhis_test-{client.ClientId}-0123456789abcdefghijklmnopqrstuvwxyz",
            scopes ?? IntegrationScopes.Financial, [ZhTenant.ToString()], [Issuer.ToString()], kind: "Financial");
        var p = $"Integration:Clients:{index}:Finance";
        s[$"{p}:BranchId"] = MainBranch.ToString();
        s[$"{p}:CashRegisterId"] = register.ToString();
        s[$"{p}:EmissionPointId"] = point.ToString();
        s[$"{p}:OperatorUserId"] = operatorUserId.ToString();
    }

    public WebApplicationFactory<Program> AppWith(Dictionary<string, string?>? settings, bool captureLogs = false) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (settings is not null)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<ERP.Application.Common.ICurrentTenant, CurrentTenantService>();
                services.AddScoped<ERP.Application.Common.ICurrentCompany, CurrentCompanyService>();
                services.AddScoped<ERP.Application.Common.ICurrentBranch, CurrentBranchService>();
                services.AddScoped<ERP.Application.Common.ICurrentUser, CurrentUserService>();
                services.AddSingleton(Sri);
                services.AddScoped<ISriReceptionClient>(sp => sp.GetRequiredService<ScriptedSri>());
                services.AddScoped<ISriAuthorizationClient>(sp => sp.GetRequiredService<ScriptedSri>());
                services.AddScoped<IElectronicDocumentSigningService>(sp => sp.GetRequiredService<ScriptedSri>());
                services.AddScoped<ISriCertificateStatusResolver>(sp => sp.GetRequiredService<ScriptedSri>());
                if (captureLogs)
                    services.AddSingleton<ILoggerFactory>(Logs);
            });
        });

    public HttpClient Http((string ClientId, Guid ActorId) client, IEnumerable<string>? scopes = null) =>
        IntegrationTestSecurity.HttpsClient(App,
            IntegrationTestSecurity.CreateToken(client.ClientId, client.ActorId, scopes ?? IntegrationScopes.Financial));

    public object Request(string externalId, decimal unitPrice = 49.90m, Guid? item = null, Guid? customer = null,
        Guid? term = null, decimal quantity = 1m) => new
        {
            externalOperationId = externalId,
            customerId = customer ?? Customer,
            issueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)).ToString("yyyy-MM-dd"),
            commercialReference = "Plan Profesional",
            periodStart = "2026-12-01",
            periodEnd = "2026-12-31",
            paymentTermId = term ?? CreditTerm,
            lines = new[] { new { itemId = item ?? ServiceItem, quantity, unitPrice, discountPct = 0m } },
        };

    public IntegrationFinancialInvoiceRequest TypedRequest(string externalId, decimal unitPrice = 49.90m) => new(
        externalId, Customer, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)), "Plan Profesional",
        new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), CreditTerm,
        [new IntegrationFinancialInvoiceLine(ServiceItem, 1m, unitPrice, 0m)]);

    public async Task<T> ReadAsync<T>(Func<ErpDbContext, Task<T>> read)
    {
        using var scope = _factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }

    /// <summary>Ámbito de petición con el principal técnico ya validado de <paramref name="client"/>.</summary>
    public async Task<T> AsTechnicalAsync<T>((string ClientId, Guid ActorId) client, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = App.Services.CreateScope();
        var claims = new List<Claim> { new("client_id", client.ClientId), new("cver", "1"), new("sub", client.ActorId.ToString()) };
        claims.AddRange(IntegrationScopes.Financial.Select(s => new Claim("scp", s)));
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, ERP.Infrastructure.Integration.IntegrationTokenConstants.AuthenticationScheme)),
        };
        try
        {
            return await action(scope.ServiceProvider);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    public async Task DeactivateAsync(Guid operatorUserId)
    {
        await using var host = AppWith(IntegrationTestSecurity.BaseSettings(ZhTenant));
        using var scope = host.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<FinancialServiceIdentityProvisioner>()
            .DeactivateAsync(operatorUserId, GlobalAdmin)).Rejection.Should().BeNull();
    }
}

/// <summary>
/// ZH-PLATFORM-F5-B2 — emisión y consulta idempotentes de facturas SaaS de la empresa facturadora de ZH por la
/// API de integración, con los motores existentes (Caja, Ventas, contabilidad, comprobante electrónico).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class FinancialInvoiceIntegrationHttpTests : IClassFixture<FinancialInvoiceIntegrationFixture>
{
    private const string Route = "/api/integration/v1/finance/invoices";
    private readonly FinancialInvoiceIntegrationFixture _f;

    public FinancialInvoiceIntegrationHttpTests(FinancialInvoiceIntegrationFixture f) => _f = f;

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> PostAsync(HttpClient http, object body)
    {
        using var response = await http.PostAsJsonAsync(Route, body);
        return await ReadAsync(response);
    }

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> GetAsync(HttpClient http, string id)
    {
        using var response = await http.GetAsync($"{Route}/{id}");
        return await ReadAsync(response);
    }

    private static async Task<(HttpStatusCode, string?, JsonElement)> ReadAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        var root = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) ? c.GetString() : null;
        return (response.StatusCode, code, root);
    }

    private static JsonElement Data(JsonElement root) => root.GetProperty("data");

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private Task<int> SequenceAsync() => _f.ReadAsync(db => db.DocumentSequences.IgnoreQueryFilters()
        .Where(s => s.EmissionPointId == _f.ElectronicPoint && s.DocTypeCode == "01").Select(s => s.CurrentSeq).FirstOrDefaultAsync());

    /// <summary>Borradores vinculados (columna técnica) a la correlación de la obligación.</summary>
    private Task<int> DraftsForAsync(string externalId) => _f.ReadAsync(async db =>
    {
        var correlationId = await db.FinancialInvoiceCorrelations.AsNoTracking().Where(c => c.ExternalOperationId == externalId)
            .Select(c => (Guid?)c.Id).SingleOrDefaultAsync();
        return correlationId is null ? 0 : await db.SalesInvoices.IgnoreQueryFilters().CountAsync(i => i.FinancialCorrelationId == correlationId);
    });

    // ── Emisión válida ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Emision_valida_crea_factura_electronica_a_credito_con_cartera_y_contabilidad()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("ok");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        var (status, _, root) = await PostAsync(http, _f.Request(id, 100m));

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = Data(root);
        data.GetProperty("processingStatus").GetString().Should().Be("Authorized");
        data.GetProperty("invoiceStatus").GetString().Should().Be("Authorized");
        data.GetProperty("companyId").GetGuid().Should().Be(_f.Issuer);
        data.GetProperty("invoiceNumber").GetString().Should().StartWith("001-001-");
        data.GetProperty("subtotal").GetDecimal().Should().Be(100m);
        data.GetProperty("totalTax").GetDecimal().Should().Be(15m);
        data.GetProperty("grandTotal").GetDecimal().Should().Be(115m);
        var invoiceId = data.GetProperty("salesInvoiceId").GetGuid();
        var lastError = await _f.ReadAsync(db => db.ElectronicDocuments.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.SourceEntityId == invoiceId).Select(d => d.LastError).FirstOrDefaultAsync());
        data.GetProperty("electronicStatus").GetString().Should().Be("Authorized", lastError + " || " + string.Join(" ## ", _f.Logs.AllText().Split((char)10).Where(l => l.Contains("issuance failed", StringComparison.Ordinal) || l.Contains("Unexpected error issuing", StringComparison.Ordinal) || l.Contains("Pipeline", StringComparison.OrdinalIgnoreCase) || l.Contains("emission", StringComparison.OrdinalIgnoreCase) || l.Contains("Exception", StringComparison.Ordinal)).TakeLast(8)));
        data.GetProperty("sriAuthorized").GetBoolean().Should().BeTrue();
        data.GetProperty("receivableBalance").GetDecimal().Should().Be(115m);

        // Sin cobros, sin efectivo, sin inventario; sesión dedicada del operador abierta en cero.
        var (sessions, stock, journal) = await _f.ReadAsync(async db => (
            await db.CashSessions.IgnoreQueryFilters().Where(s => s.UserId == _f.OperatorA && s.Status == CashSessionStatus.Open).ToListAsync(),
            await db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.SourceDocId == invoiceId),
            await db.JournalEntries.IgnoreQueryFilters().Where(e => e.CompanyId == _f.Issuer && e.SourceModule == "Sales"
                && e.SourceEventType == "InvoiceIssued" && e.SourceEventId == invoiceId)
                .Select(e => e.Id).ToListAsync()));
        sessions.Should().ContainSingle().Which.Should().Match<CashSession>(s =>
            s.CashRegisterId == _f.Registers[0] && s.OpeningAmount == 0m && s.EmissionPointId == _f.ElectronicPoint);
        stock.Should().Be(0);
        var posting = await _f.ReadAsync(db => db.AccountingPostings.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.SourceModule == "Sales" && p.SourceEventId == invoiceId).Select(p => p.Status + ":" + p.ErrorCode + ":" + p.ErrorMessage).FirstOrDefaultAsync());
        journal.Should().ContainSingle("el motor contable existente registra la emisión ({0})", posting);
        var (debit, credit) = await _f.ReadAsync(async db =>
        {
            var lines = await db.JournalEntryLines.IgnoreQueryFilters().Where(l => l.JournalEntryId == journal[0]).ToListAsync();
            return (lines.Sum(l => l.Debit), lines.Sum(l => l.Credit));
        });
        debit.Should().Be(115m);
        credit.Should().Be(115m);

        var correlation = await _f.ReadAsync(db => db.FinancialInvoiceCorrelations.AsNoTracking().SingleAsync(c => c.ExternalOperationId == id));
        correlation.Should().Match<FinancialInvoiceCorrelation>(c => c.SalesInvoiceId == invoiceId
            && c.Status == FinancialInvoiceCorrelationStatus.Authorized && c.OperatorUserId == _f.OperatorA
            && c.TechnicalClientId == FinancialInvoiceIntegrationFixture.FinA.ClientId && c.LeaseId == null
            && c.RequestFingerprint.StartsWith("sha256:"));

        // Consulta histórica autorizada (solo lectura).
        var (getStatus, _, getRoot) = await GetAsync(http, id);
        getStatus.Should().Be(HttpStatusCode.OK);
        Data(getRoot).GetProperty("salesInvoiceId").GetGuid().Should().Be(invoiceId);
    }

    // ── Idempotencia ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Misma_obligacion_y_contenido_recupera_sin_otro_secuencial_y_contenido_distinto_es_conflicto()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("idem");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (_, _, first) = await PostAsync(http, _f.Request(id, 20m));
        var sequence = await SequenceAsync();

        var (status, _, again) = await PostAsync(http, _f.Request(id, 20m));
        status.Should().Be(HttpStatusCode.OK);
        Data(again).GetProperty("salesInvoiceId").GetGuid().Should().Be(Data(first).GetProperty("salesInvoiceId").GetGuid());
        Data(again).GetProperty("invoiceNumber").GetString().Should().Be(Data(first).GetProperty("invoiceNumber").GetString());
        (await SequenceAsync()).Should().Be(sequence);
        (await DraftsForAsync(id)).Should().Be(1);

        var (conflict, code, _) = await PostAsync(http, _f.Request(id, 21m));
        conflict.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceConflict);
        (await DraftsForAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Solicitudes_concurrentes_de_la_misma_obligacion_emiten_una_sola_factura()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("conc");
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
            return await PostAsync(http, _f.Request(id, 30m));
        }));

        responses.Should().OnlyContain(r => r.Status == HttpStatusCode.OK
            || r.Code == ApiResponseCodes.Integration.FinanceInvoiceInProgress);
        responses.Should().Contain(r => r.Status == HttpStatusCode.OK);
        using var final = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        (await PostAsync(final, _f.Request(id, 30m))).Status.Should().Be(HttpStatusCode.OK);
        (await DraftsForAsync(id)).Should().Be(1);
        (await _f.ReadAsync(db => db.FinancialInvoiceCorrelations.CountAsync(c => c.ExternalOperationId == id))).Should().Be(1);
    }

    [Fact]
    public async Task Obligaciones_concurrentes_sin_sesion_abren_una_sola_caja_dedicada()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var ids = Enumerable.Range(0, 3).Select(_ => NewId("cash")).ToList();
        var responses = await Task.WhenAll(ids.Select(async id =>
        {
            using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinB);
            return await PostAsync(http, _f.Request(id, 10m));
        }));

        responses.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, string.Join(" | ", responses.Select(r => r.Root.ToString())));
        var sessions = await _f.ReadAsync(db => db.CashSessions.IgnoreQueryFilters()
            .Where(s => s.UserId == _f.OperatorB && s.Status == CashSessionStatus.Open).ToListAsync());
        sessions.Should().ContainSingle().Which.CashRegisterId.Should().Be(_f.Registers[1]);
    }

    // ── Validación y aislamiento ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Solicitud_invalida_no_tiene_efectos_y_se_puede_corregir_con_la_misma_obligacion()
    {
        var id = NewId("inv");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var cases = new[]
        {
            _f.Request(id, item: _f.ProductItem),
            _f.Request(id, item: _f.SecondCompanyService),
            _f.Request(id, item: Guid.NewGuid()),
            _f.Request(id, customer: Guid.NewGuid()),
            _f.Request(id, term: _f.CashTerm),
        };
        foreach (var body in cases)
        {
            var (status, code, root) = await PostAsync(http, body);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, root.ToString());
            code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceInvalid);
        }
        (await DraftsForAsync(id)).Should().Be(0);

        _f.Sri.Mode = ScriptedSri.Authorized;
        var (fixedStatus, _, fixedRoot) = await PostAsync(http, _f.Request(id, 12m));
        fixedStatus.Should().Be(HttpStatusCode.OK, fixedRoot.ToString());
        (await DraftsForAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Punto_de_emision_fisico_no_admite_factura_electronica()
    {
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinPhysical);
        var (status, code, root) = await PostAsync(http, _f.Request(NewId("phy")));
        status.Should().Be(HttpStatusCode.UnprocessableEntity, root.ToString());
        code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceInvalid);
        root.GetRawText().Should().Contain(FinancialInvoiceRejections.EmissionPointNotElectronic);
    }

    // ── Autorización técnica y operativa ─────────────────────────────────────────────────────

    [Fact]
    public async Task Scope_o_permiso_insuficiente_se_rechaza_sin_borrador()
    {
        var id = NewId("perm");
        using (var noScope = _f.Http(FinancialInvoiceIntegrationFixture.FinA,
                   IntegrationScopes.Financial.Except([IntegrationScopes.FinanceInvoicesCreate])))
            (await PostAsync(noScope, _f.Request(id))).Status.Should().Be(HttpStatusCode.Forbidden);

        using (var readOnly = _f.Http(FinancialInvoiceIntegrationFixture.FinRead))
            (await PostAsync(readOnly, _f.Request(id))).Status.Should().Be(HttpStatusCode.Forbidden);

        using (var admin = IntegrationTestSecurity.HttpsClient(_f.App, IntegrationTestSecurity.AdminToken(
                   [.. IntegrationScopes.Administrative, .. IntegrationScopes.Financial])))
            (await PostAsync(admin, _f.Request(id))).Status.Should().Be(HttpStatusCode.Forbidden);

        // Identidad operativa sin sales.create: el ejecutor rechaza la creación del borrador.
        using (var noPermission = _f.Http(FinancialInvoiceIntegrationFixture.FinView))
        {
            var (status, code, root) = await PostAsync(noPermission, _f.Request(id));
            status.Should().Be(HttpStatusCode.Conflict, root.ToString());
            code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        }
        (await DraftsForAsync(id)).Should().Be(0);

        // El token de solo lectura consulta pero no emite.
        using var reader = _f.Http(FinancialInvoiceIntegrationFixture.FinRead,
            [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceInvoicesRead]);
        var (readStatus, _, readRoot) = await GetAsync(reader, id);
        readStatus.Should().Be(HttpStatusCode.OK, readRoot.ToString());
        Data(readRoot).GetProperty("processingStatus").GetString().Should().Be("Rejected");
        Data(readRoot).GetProperty("salesInvoiceId").ValueKind.Should().Be(JsonValueKind.Null);
        Data(readRoot).GetProperty("lastFailureCode").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Identidad_operativa_revocada_bloquea_la_emision()
    {
        await _f.DeactivateAsync(_f.OperatorC);
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinC);
        var id = NewId("rev");
        var (status, code, _) = await PostAsync(http, _f.Request(id));
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await DraftsForAsync(id)).Should().Be(0);
    }

    [Fact]
    public async Task Obligacion_de_otra_empresa_emisora_nunca_se_redirige()
    {
        var id = NewId("issuer");
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var now = DateTime.UtcNow;
            return await sp.GetRequiredService<IFinancialInvoiceCorrelationStore>().TryRegisterAsync(
                FinancialInvoiceCorrelation.Register(id, _f.ZhTenant, _f.SecondCompany, _f.MainBranch, _f.Registers[0],
                    _f.ElectronicPoint, "zh-inv-old", Guid.NewGuid(), _f.OperatorA,
                    FinancialInvoiceFingerprint.Compute(_f.TypedRequest(id)), Guid.NewGuid(), now.AddMinutes(-10), now),
                CancellationToken.None);
        });

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, code, _) = await PostAsync(http, _f.Request(id));
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceIssuerMismatch);
        (await GetAsync(http, id)).Status.Should().Be(HttpStatusCode.NotFound);
        (await DraftsForAsync(id)).Should().Be(0);
    }

    // ── Recuperación transaccional ───────────────────────────────────────────────────────────

    /// <summary>Registra la correlación como lo haría una solicitud interrumpida (arrendamiento dado, ya vencido o no).</summary>
    private async Task<FinancialInvoiceCorrelation> RegisterAsync(IServiceProvider sp, IntegrationFinancialInvoiceRequest request,
        Guid lease, DateTime leaseUntil)
    {
        var now = DateTime.UtcNow;
        var correlation = FinancialInvoiceCorrelation.Register(request.ExternalOperationId, _f.ZhTenant, _f.Issuer, _f.MainBranch,
            _f.Registers[0], _f.ElectronicPoint, FinancialInvoiceIntegrationFixture.FinA.ClientId,
            FinancialInvoiceIntegrationFixture.FinA.ActorId, _f.OperatorA, FinancialInvoiceFingerprint.Compute(request),
            lease, leaseUntil, now);
        (await sp.GetRequiredService<IFinancialInvoiceCorrelationStore>().TryRegisterAsync(correlation, CancellationToken.None))
            .Should().BeTrue();
        return correlation;
    }

    [Fact]
    public async Task Recupera_el_borrador_persistido_antes_de_vincular_la_correlacion()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("rdraft");
        var request = _f.TypedRequest(id, 40m);
        var draftId = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            // Interrupción simulada tras persistir el borrador (vinculado en su INSERT): el ejecutor se detiene
            // antes de autorizar y su arrendamiento queda libre.
            var lease = Guid.NewGuid();
            var correlation = await RegisterAsync(sp, request, lease, DateTime.UtcNow.AddMinutes(5));
            var draft = await CreateLinkedDraftAsync(sp, request, correlation.Id, lease);
            await sp.GetRequiredService<IFinancialInvoiceCorrelationStore>()
                .ReleaseLeaseAsync(correlation.Id, lease, DateTime.UtcNow, CancellationToken.None);
            return draft;
        });

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, _f.Request(id, 40m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("salesInvoiceId").GetGuid().Should().Be(draftId, "se adopta el borrador vinculado");
        (await DraftsForAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Lease_vencido_con_el_ejecutor_original_activo_nunca_produce_un_segundo_borrador()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("lease");
        var request = _f.TypedRequest(id, 45m);
        var oldLease = Guid.NewGuid();
        var newLease = Guid.NewGuid();
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var store = sp.GetRequiredService<IFinancialInvoiceCorrelationStore>();
            var fingerprint = FinancialInvoiceFingerprint.Compute(request);
            var correlation = await RegisterAsync(sp, request, oldLease, DateTime.UtcNow.AddMinutes(-1));
            // Otro ejecutor adquiere la obligación al vencer el arrendamiento del original…
            (await store.TryAcquireLeaseAsync(correlation.Id, newLease, fingerprint, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), CancellationToken.None))
                .Should().BeTrue();
            // …el original sigue activo y llega a crear el borrador: sin el arrendamiento vigente no escribe nada.
            var stale = await TryCreateLinkedDraftAsync(sp, request, correlation.Id, oldLease);
            stale.IsSuccess.Should().BeFalse();
            stale.Code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceInProgress);
            (await DraftsForAsync(id)).Should().Be(0);
            var first = await CreateLinkedDraftAsync(sp, request, correlation.Id, newLease);
            // Un segundo intento, incluso del titular vigente, no crea otro borrador.
            (await TryCreateLinkedDraftAsync(sp, request, correlation.Id, newLease)).IsSuccess.Should().BeFalse();
            (await store.FindByIdAsync(correlation.Id, CancellationToken.None))!.SalesInvoiceId.Should().Be(first,
                "el borrador se marca en la correlación en la misma transacción que lo inserta");
            // El ejecutor rezagado ya no puede vincular ni continuar; el titular vigente sí.
            (await store.MarkDraftAsync(correlation.Id, oldLease, first, DateTime.UtcNow, CancellationToken.None)).Should().BeFalse();
            await store.ReleaseLeaseAsync(correlation.Id, newLease, DateTime.UtcNow, CancellationToken.None);
            return first;
        });
        (await DraftsForAsync(id)).Should().Be(1);

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, _f.Request(id, 45m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        (await DraftsForAsync(id)).Should().Be(1);
        (await _f.ReadAsync(db => db.SalesInvoices.IgnoreQueryFilters().CountAsync(i =>
            i.FinancialCorrelationId != null && i.Status == ERP.Domain.Modules.Sales.Enums.SalesInvoiceStatus.Authorized
            && i.Id == Data(root).GetProperty("salesInvoiceId").GetGuid()))).Should().Be(1, "una única factura");
    }

    [Fact]
    public async Task Referencia_comercial_con_la_marca_de_otra_obligacion_no_vincula_su_borrador()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var victim = NewId("vict");
        var (_, _, victimRoot) = await PostAsync(http, _f.Request(victim, 33m));
        var victimInvoice = Data(victimRoot).GetProperty("salesInvoiceId").GetGuid();

        var other = NewId("trick");
        var body = new
        {
            externalOperationId = other,
            customerId = _f.Customer,
            issueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)).ToString("yyyy-MM-dd"),
            commercialReference = $"[ZHF:{victim}] {victimInvoice}",
            periodStart = "2026-12-01",
            periodEnd = "2026-12-31",
            paymentTermId = _f.CreditTerm,
            lines = new[] { new { itemId = _f.ServiceItem, quantity = 1m, unitPrice = 33m, discountPct = 0m } },
        };
        var (status, _, root) = await PostAsync(http, body);

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("salesInvoiceId").GetGuid().Should().NotBe(victimInvoice);
        (await DraftsForAsync(victim)).Should().Be(1);
        (await DraftsForAsync(other)).Should().Be(1);
    }

    [Fact]
    public async Task Contenido_distinto_tras_persistir_el_borrador_es_conflicto_y_el_original_se_recupera_sin_otro_secuencial()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("diff");
        var request = _f.TypedRequest(id, 55m);
        var lease = Guid.NewGuid();
        var draftId = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var store = sp.GetRequiredService<IFinancialInvoiceCorrelationStore>();
            var correlation = await RegisterAsync(sp, request, lease, DateTime.UtcNow.AddMinutes(5));
            var draft = await CreateLinkedDraftAsync(sp, request, correlation.Id, lease);
            // El ejecutor registra un fallo tras persistir el borrador: nunca pasa a Rejected.
            await store.RecordFailureAsync(correlation.Id, lease, "simulated_failure", DateTime.UtcNow, CancellationToken.None);
            (await store.FindByIdAsync(correlation.Id, CancellationToken.None))!.Status
                .Should().Be(FinancialInvoiceCorrelationStatus.DraftCreated);
            await store.ReleaseLeaseAsync(correlation.Id, lease, DateTime.UtcNow, CancellationToken.None);
            // Estado incoherente forzado (Rejected sin vínculo en la correlación): la garantía persistente sigue
            // impidiendo cambiar la huella porque existe el borrador vinculado.
            await _f.ReadAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE financial_invoice_correlations SET status = 'Rejected', sales_invoice_id = NULL WHERE id = {correlation.Id}"));
            (await store.TryRestartRejectedAsync(correlation.Id, Guid.NewGuid(), "sha256:otro", DateTime.UtcNow,
                DateTime.UtcNow.AddMinutes(5), CancellationToken.None)).Should().BeFalse();
            return draft;
        });
        var original = await _f.ReadAsync(db => db.FinancialInvoiceCorrelations.AsNoTracking()
            .Where(c => c.ExternalOperationId == id).Select(c => c.RequestFingerprint).SingleAsync());

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (conflict, code, _) = await PostAsync(http, _f.Request(id, 56m));
        conflict.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceConflict);
        (await _f.ReadAsync(db => db.FinancialInvoiceCorrelations.AsNoTracking()
            .Where(c => c.ExternalOperationId == id).Select(c => c.RequestFingerprint).SingleAsync())).Should().Be(original);

        var before = await SequenceAsync();
        var (status, _, root) = await PostAsync(http, _f.Request(id, 55m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("salesInvoiceId").GetGuid().Should().Be(draftId, "solo se recupera la operación original");
        (await SequenceAsync()).Should().Be(before + 1, "un único secuencial: el de la autorización del borrador original");
        (await PostAsync(http, _f.Request(id, 55m))).Status.Should().Be(HttpStatusCode.OK);
        (await SequenceAsync()).Should().Be(before + 1);
        (await DraftsForAsync(id)).Should().Be(1);
    }

    [Fact]
    public async Task Recupera_una_factura_autorizada_cuya_respuesta_se_perdio_sin_otro_secuencial()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("rauth");
        var request = _f.TypedRequest(id, 50m);
        var lease = Guid.NewGuid();
        var (draftId, number) = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var store = sp.GetRequiredService<IFinancialInvoiceCorrelationStore>();
            var correlation = await RegisterAsync(sp, request, lease, DateTime.UtcNow.AddMinutes(5));
            var draft = await CreateLinkedDraftAsync(sp, request, correlation.Id, lease);
            (await store.MarkDraftAsync(correlation.Id, lease, draft, DateTime.UtcNow, CancellationToken.None)).Should().BeTrue();
            // Autorizada por el motor, pero la respuesta (y la confirmación de la correlación) se pierde.
            var authorized = await sp.GetRequiredService<IFinancialOperationExecutor>()
                .SendAsync(new AuthorizeSalesInvoiceCommand(draft), CancellationToken.None);
            authorized.IsSuccess.Should().BeTrue(authorized.Error);
            await store.ReleaseLeaseAsync(correlation.Id, lease, DateTime.UtcNow, CancellationToken.None);
            return (draft, authorized.Value!.InvoiceNumber);
        });
        var sequence = await SequenceAsync();

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, _f.Request(id, 50m));

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("salesInvoiceId").GetGuid().Should().Be(draftId);
        Data(root).GetProperty("invoiceNumber").GetString().Should().Be(number);
        Data(root).GetProperty("processingStatus").GetString().Should().Be("Authorized");
        (await SequenceAsync()).Should().Be(sequence, "recuperar nunca consume otro secuencial");
    }

    private async Task<Guid> CreateLinkedDraftAsync(IServiceProvider sp, IntegrationFinancialInvoiceRequest request,
        Guid correlationId, Guid lease)
    {
        var draft = await TryCreateLinkedDraftAsync(sp, request, correlationId, lease);
        draft.IsSuccess.Should().BeTrue(draft.Error);
        return draft.Value!.Id;
    }

    /// <summary>Crea el borrador por el ejecutor con la huella de <paramref name="request"/> y el arrendamiento dado.</summary>
    private async Task<Result<ERP.Application.Modules.Sales.DTOs.SalesInvoiceDto>> TryCreateLinkedDraftAsync(IServiceProvider sp,
        IntegrationFinancialInvoiceRequest request, Guid correlationId, Guid lease)
    {
        var executor = sp.GetRequiredService<IFinancialOperationExecutor>();
        var inspection = await executor.InspectDedicatedCashSessionAsync(CancellationToken.None);
        if (inspection.Value!.PreparedOpening is { } opening)
            (await executor.SendAsync(opening, CancellationToken.None)).IsSuccess.Should().BeTrue();
        var (vatCode, name, creditMethod) = await _f.ReadAsync(async db => (
            (await db.Set<Item>().IgnoreQueryFilters().SingleAsync(i => i.Id == _f.ServiceItem)).TaxConfig.SaleVatCode!,
            "Suscripción ERP ZH",
            await db.PaymentMethods.IgnoreQueryFilters().Where(m => m.TenantId == _f.ZhTenant && m.IsCreditAllowed).Select(m => m.Id).SingleAsync()));
        var lines = request.Lines.Select(l => new SalesLineInput(l.ItemId, name, l.Quantity, l.UnitPrice, vatCode)).ToList();
        var total = (await executor.SendAsync(new CalculateSalesInvoiceQuery(request.CustomerId, lines), CancellationToken.None))
            .Value!.Totals.TotalAmount;
        return await executor.SendAsync(new CreateSalesDraftCommand(request.CustomerId, request.IssueDate, lines,
            Notes: request.CommercialReference,
            PaymentTermId: request.PaymentTermId, Payments: [new SalesPaymentInput(creditMethod, total)], DocTypeCode: "01",
            SriPaymentMethodCode: "20"),
            CancellationToken.None,
            new FinancialCorrelationGuard(correlationId, lease, FinancialInvoiceFingerprint.Compute(request)));
    }

    [Fact]
    public async Task Ejecutor_rezagado_no_persiste_contenido_antiguo_tras_reabrir_la_obligacion_con_otra_huella()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var id = NewId("stale");
        var oldRequest = _f.TypedRequest(id, 61m);
        var newRequest = _f.TypedRequest(id, 62m);
        var oldLease = Guid.NewGuid();
        var newLease = Guid.NewGuid();
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var store = sp.GetRequiredService<IFinancialInvoiceCorrelationStore>();
            var correlation = await RegisterAsync(sp, oldRequest, oldLease, DateTime.UtcNow.AddMinutes(5));
            // El ejecutor original queda detenido antes del borrador; su obligación se rechaza sin borrador y su
            // arrendamiento vence mientras sigue activo.
            await store.RecordFailureAsync(correlation.Id, oldLease, "simulated_failure", DateTime.UtcNow, CancellationToken.None);
            await _f.ReadAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE financial_invoice_correlations SET lease_expires_at_utc = {DateTime.UtcNow.AddMinutes(-1)} WHERE id = {correlation.Id}"));
            // Se reabre con contenido corregido (otra huella) bajo un arrendamiento nuevo.
            (await store.TryRestartRejectedAsync(correlation.Id, newLease, FinancialInvoiceFingerprint.Compute(newRequest),
                DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), CancellationToken.None)).Should().BeTrue();

            // El rezagado reanuda con el contenido antiguo: no persiste nada, ni con su arrendamiento ni con el vigente.
            (await TryCreateLinkedDraftAsync(sp, oldRequest, correlation.Id, oldLease)).Code
                .Should().Be(ApiResponseCodes.Integration.FinanceInvoiceInProgress);
            (await TryCreateLinkedDraftAsync(sp, oldRequest, correlation.Id, newLease)).Code
                .Should().Be(ApiResponseCodes.Integration.FinanceInvoiceInProgress, "la huella vigente es la corregida");
            (await DraftsForAsync(id)).Should().Be(0);
            // Tampoco recupera la obligación con la huella antigua.
            await store.ReleaseLeaseAsync(correlation.Id, newLease, DateTime.UtcNow, CancellationToken.None);
            (await store.TryAcquireLeaseAsync(correlation.Id, Guid.NewGuid(), FinancialInvoiceFingerprint.Compute(oldRequest),
                DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), CancellationToken.None)).Should().BeFalse();
            return 0;
        });

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (stale, staleCode, _) = await PostAsync(http, _f.Request(id, 61m));
        stale.Should().Be(HttpStatusCode.Conflict);
        staleCode.Should().Be(ApiResponseCodes.Integration.FinanceInvoiceConflict);
        var (status, _, root) = await PostAsync(http, _f.Request(id, 62m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("subtotal").GetDecimal().Should().Be(62m, "solo se emite el contenido vigente");
        (await DraftsForAsync(id)).Should().Be(1);
    }

    // ── Estados SRI ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Estado_SRI_pendiente_no_se_declara_autorizado_y_se_resuelve_con_la_recuperacion_existente()
    {
        _f.Sri.Mode = ScriptedSri.Pending;
        var id = NewId("pend");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, _f.Request(id, 60m));

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = Data(root);
        data.GetProperty("processingStatus").GetString().Should().Be("Authorized", "autorización interna confirmada");
        data.GetProperty("sriAuthorized").GetBoolean().Should().BeFalse();
        data.GetProperty("electronicStatus").GetString().Should().NotBe("Authorized");

        _f.Sri.Mode = ScriptedSri.Authorized;
        var invoiceId = data.GetProperty("salesInvoiceId").GetGuid();
        var document = await _f.ReadAsync(db => db.ElectronicDocuments.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(d => d.SourceEntityId == invoiceId && d.SourceModule == "Sales"));
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            using var _ = JobExecutionContext.Begin(_f.ZhTenant, _f.Issuer);
            return await sp.GetRequiredService<IElectronicDocumentIssuer>()
                .RetryAsync(_f.ZhTenant, document.Id, _f.OperatorA, CancellationToken.None);
        });

        var (_, _, after) = await GetAsync(http, id);
        Data(after).GetProperty("electronicStatus").GetString().Should().Be("Authorized");
        Data(after).GetProperty("sriAuthorized").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Estado_SRI_rechazado_se_informa_sin_declarar_autorizacion()
    {
        _f.Sri.Mode = ScriptedSri.NotAuthorized;
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, _f.Request(NewId("rej"), 70m));
        _f.Sri.Mode = ScriptedSri.Authorized;

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("electronicStatus").GetString().Should().Be("Rejected");
        Data(root).GetProperty("sriAuthorized").GetBoolean().Should().BeFalse();
        Data(root).GetProperty("sriAuthorizationNumber").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ── Frontera ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Los_endpoints_ordinarios_de_Ventas_no_aceptan_tokens_tecnicos()
    {
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        using var response = await http.PostAsJsonAsync("/api/v1/sales", new { });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
