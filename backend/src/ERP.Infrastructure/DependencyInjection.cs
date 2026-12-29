using ERP.Application.Access;
using ERP.Application.Access.Caching;
using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Common.Persistence;
using ERP.Application.Common.Security;
using ERP.Application.Modules.Communications.Services;
using ERP.Application.Modules.Dashboard;
using ERP.Application.Modules.InitialLoad.Interfaces;
using ERP.Application.Navigation;
using ERP.Application.Setup;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Audit.Interfaces;
using ERP.Domain.Auth.Interfaces;
using ERP.Domain.Branches.Interfaces;
using ERP.Domain.Common;
using ERP.Domain.Geography.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Communications.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.InitialLoad.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Menu.Interfaces;
using ERP.Domain.Tenants.Interfaces;
using ERP.Infrastructure.Access.Caching;
using ERP.Infrastructure.Communications;
using ERP.Infrastructure.Ids;
using ERP.Infrastructure.InitialLoad;
using ERP.Infrastructure.MasterData.Repositories;
using ERP.Infrastructure.Observability;
using ERP.Infrastructure.Options;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Interceptors;
using ERP.Infrastructure.Persistence.Outbox;
using ERP.Infrastructure.Persistence.Repositories;
using ERP.Infrastructure.Persistence.Repositories.Communications;
using ERP.Infrastructure.Persistence.Repositories.InitialLoad;
using ERP.Infrastructure.Persistence.Repositories.MasterData;
using ERP.Infrastructure.Security;
using ERP.Infrastructure.Seeding;
using ERP.Infrastructure.Seeding.InstallData;
using ERP.Infrastructure.Seeding.Steps;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.Configure<InstallDataOptions>(
            configuration.GetSection(InstallDataOptions.SectionName)
        );
        services.Configure<SnowflakeOptions>(
            configuration.GetSection(SnowflakeOptions.SectionName)
        );
        services.AddSingleton<ISnowflakeIdGenerator, SnowflakeIdGenerator>();
        services.AddScoped<IInstallDataBootstrapService, InstallDataBootstrapService>();

        services.AddScoped<PostgreSqlSessionContextInterceptor>();
        services.AddScoped<CompanyTenantInterceptor>();
        services.AddScoped<DbCommandTenantInterceptor>();
        services.AddScoped<NewChildEntityTrackingInterceptor>();
        services.AddScoped<UtcDateTimeGuardInterceptor>();
        services.AddSingleton<ERP.Infrastructure.Setup.FirstRunOwnershipCoordinator>();
        services.AddHostedService(sp => sp.GetRequiredService<ERP.Infrastructure.Setup.FirstRunOwnershipCoordinator>());
        services.AddSingleton<ERP.Infrastructure.Setup.FirstRunConnectionGuard>();
        services.AddSingleton<ERP.Infrastructure.Setup.FirstRunCommandGuard>();
        services.AddScoped<ERP.Application.Setup.IFirstRunSession, ERP.Infrastructure.Setup.FirstRunSession>();
        services.AddDbContext<ErpDbContext>(
            (sp, options) =>
                options
                    .UseNpgsql(
                        configuration.GetConnectionString("DefaultConnection"),
                        b => b.MigrationsAssembly(typeof(ErpDbContext).Assembly.FullName)
                    )
                    .ConfigureWarnings(w =>
                        w.Ignore(
                            Microsoft
                                .EntityFrameworkCore
                                .Diagnostics
                                .RelationalEventId
                                .PendingModelChangesWarning
                        )
                    )
                    .AddInterceptors(
                        sp.GetRequiredService<ERP.Infrastructure.Setup.FirstRunConnectionGuard>(),
                        sp.GetRequiredService<ERP.Infrastructure.Setup.FirstRunCommandGuard>(),
                        sp.GetRequiredService<PostgreSqlSessionContextInterceptor>(),
                        sp.GetRequiredService<CompanyTenantInterceptor>(),
                        sp.GetRequiredService<DbCommandTenantInterceptor>(),
                        sp.GetRequiredService<NewChildEntityTrackingInterceptor>(),
                        sp.GetRequiredService<UtcDateTimeGuardInterceptor>()
                    )
        );

        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<ISecretProtector, DataProtectionSecretProtector>();
        // Motor de firma XAdES-BES (ERP.Infrastructure/Services/Sri) — ya existía sin registrar
        // en DI; único motor de firma del ERP, ElectronicDocuments lo consume sin duplicarlo.
        services.AddSingleton<
            ERP.Application.Common.Interfaces.SRI.IElectronicDocumentSigner,
            ERP.Infrastructure.Services.Sri.ElectronicDocumentSignerAdapter
        >();
        services.AddSingleton<
            ERP.Application.Common.Interfaces.SRI.ISriCertificateInspector,
            ERP.Infrastructure.Services.Sri.SriCertificateInspector
        >();
        // Cliente SOAP del SRI (recepción/autorización/ping) — existía sin registrar en DI
        // ni tener el HttpClient nombrado "sri" configurado; gap real cerrado aquí, no una
        // reimplementación (ver auditoría del refactor de Settings → Electronic Invoicing).
        services.AddHttpClient("sri", client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<ERP.Infrastructure.Services.Sri.SriSoapClient>();

        // Monitor central de salud SRI (en memoria, por host+servicio): lo alimentan solo los
        // decoradores Observed* sobre los adaptadores existentes — nunca origina llamadas al SRI.
        services.AddSingleton<ERP.Application.Modules.ElectronicInvoicing.Health.SriServiceHealthMonitor>();
        services.AddSingleton<ERP.Application.Common.Interfaces.SRI.ISriServiceHealthRecorder>(sp =>
            sp.GetRequiredService<ERP.Application.Modules.ElectronicInvoicing.Health.SriServiceHealthMonitor>()
        );
        services.AddSingleton<ERP.Application.Modules.ElectronicInvoicing.Health.ISriServiceHealthReader>(sp =>
            sp.GetRequiredService<ERP.Application.Modules.ElectronicInvoicing.Health.SriServiceHealthMonitor>()
        );

        services.AddScoped<ERP.Infrastructure.Services.Sri.SriConnectivityChecker>();
        services.AddScoped<ERP.Application.Common.Interfaces.SRI.ISriConnectivityChecker>(sp =>
            new ERP.Infrastructure.Services.Sri.Health.ObservedSriConnectivityChecker(
                sp.GetRequiredService<ERP.Infrastructure.Services.Sri.SriConnectivityChecker>(),
                sp.GetRequiredService<ERP.Application.Common.Interfaces.SRI.ISriServiceHealthRecorder>()
            )
        );
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<RefreshTokenRateLimiter>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        // ZH-PLATFORM-F2 — identidades técnicas de integración: registro validado desde la
        // configuración del despliegue (sin tablas; enlaza la sección «Integration» en cada recarga) y
        // emisión de tokens IntegrationBearer.
        services.AddSingleton<ERP.Infrastructure.Integration.IntegrationClientRegistry>();
        services.AddScoped<
            ERP.Application.Modules.Integration.Security.IIntegrationTokenService,
            ERP.Infrastructure.Integration.IntegrationTokenService
        >();
        // ZH-PLATFORM-F5-A — contexto facturador de la identidad Financial (solo lectura).
        services.AddScoped<ERP.Infrastructure.Integration.FinancialContextValidator>();
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialIntegrationContextResolver,
            ERP.Infrastructure.Integration.FinancialIntegrationContextResolver
        >();
        // ZH-PLATFORM-F5-B1 — ejecución financiera automatizada en contexto validado y lista cerrada de
        // operaciones (F5-B1: solo la apertura en cero de la caja dedicada; F5-B2/F5-C añadirán las suyas).
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialOperationExecutor,
            ERP.Infrastructure.Integration.FinancialOperationExecutor
        >();
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.OpenDedicatedCashSession
        );
        // ZH-PLATFORM-F5-B2 — emisión integrada: solo cálculo, borrador a crédito de servicios, autorización y
        // lectura del resultado, cada una con su scope técnico y su permiso operativo.
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.CalculateServiceInvoice
        );
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.CreateServiceInvoiceDraft
        );
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.AuthorizeInvoice
        );
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.ReadInvoiceResult
        );
        services.AddSingleton<
            ERP.Application.Modules.Sales.Services.ISalesDraftIntegrationLink,
            ERP.Infrastructure.Services.FinancialExecutionSalesDraftLink
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialInvoiceCorrelationStore,
            ERP.Infrastructure.Integration.FinancialInvoiceCorrelationStore
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialInvoiceReader,
            ERP.Infrastructure.Integration.FinancialInvoiceReader
        >();
        // ZH-PLATFORM-F5-C — cobros integrados: solo el cobro bancario del motor de Finanzas y la lectura del
        // resultado, cada uno con su scope técnico y su permiso operativo.
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.RegisterBankCollection
        );
        services.AddSingleton(
            ERP.Application.Modules.Integration.Finance.FinancialAutomationOperations.ReadCollectionResult
        );
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialCollectionCorrelationStore,
            ERP.Infrastructure.Integration.FinancialCollectionCorrelationStore
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.Finance.IFinancialCollectionReader,
            ERP.Infrastructure.Integration.FinancialCollectionReader
        >();
        services.AddScoped<ERP.Infrastructure.Integration.FinancialServiceIdentityProvisioner>();
        services.AddScoped<
            ERP.Application.Common.Interfaces.IUserAccessRevocationService,
            ERP.Infrastructure.Services.UserAccessRevocationService
        >();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IPasswordResetLinkSender, LoggingPasswordResetLinkSender>();
        services.AddScoped<IPasswordResetRequestThrottle, PasswordResetRequestThrottle>();
        // SEC-A01: singleton — el ConcurrencyLimiter de login es único por instancia.
        services.AddSingleton<ILoginAttemptThrottle, LoginAttemptThrottle>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ICurrentTenant, CurrentTenantService>();
        services.AddScoped<ICurrentCompany, CurrentCompanyService>();
        services.AddScoped<ICurrentBranch, CurrentBranchService>();
        services.AddScoped<ICurrentOperatorContext, CurrentOperatorContextService>();
        services.AddScoped<
            ICurrentCashSession,
            ERP.Infrastructure.Services.CurrentCashSessionService
        >();
        services.AddScoped<ISessionContext, HttpSessionContext>();
        services.AddScoped<IDbSessionContextApplicator, DbSessionContextApplicator>();
        services.AddScoped<IOperationalContext, OperationalContextService>();
        services.AddScoped<IMembershipAuthority, MembershipAuthority>();

        // ── Dashboard KPIs ────────────────────────────────────────────────────
        services.AddScoped<IDashboardKpiReader, DashboardKpiReader>();

        // ── MasterData BC ─────────────────────────────────────────────────────
        services.AddScoped<IImportBatchRepository, ImportBatchRepository>();
        services.AddScoped<IImportBatchRowRepository, ImportBatchRowRepository>();
        services.AddScoped<IImportBatchIssueRepository, ImportBatchIssueRepository>();
        services.AddScoped<ICustomerImportSheetReader, ClosedXmlCustomerImportSheetReader>();
        services.AddScoped<IBusinessPartnerImportLookup, BusinessPartnerImportLookup>();
        services.AddScoped<IInitialStockLookup, InitialStockLookup>();
        services.AddScoped<IInitialReceivableLookup, InitialReceivableLookup>();
        services.AddScoped<IInitialPayableLookup, InitialPayableLookup>();
        services.AddScoped<IOpeningBalanceConstraintsReader, OpeningBalanceConstraintsReader>();
        services.AddScoped<IOpeningBalanceSourceReader, OpeningBalanceSourceReader>();
        services.AddScoped<
            ERP.Domain.Modules.InitialLoad.Interfaces.IOpeningBalancePostingRepository,
            ERP.Infrastructure.Persistence.Repositories.InitialLoad.OpeningBalancePostingRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.InitialLoad.Interfaces.IOpeningJournalEntryPostingRepository,
            ERP.Infrastructure.Persistence.Repositories.InitialLoad.OpeningJournalEntryPostingRepository
        >();
        services.AddScoped<ERP.Application.Modules.InitialLoad.OpeningPosting.OpeningBalancePostingPreflight>();
        services.AddScoped<ERP.Application.Modules.InitialLoad.OpeningPosting.OpeningAccountingGate>();
        services.AddScoped<ERP.Application.Modules.Accounting.Continuity.IAccountingRelevantFactsReader,
            ERP.Infrastructure.Accounting.Repositories.AccountingRelevantFactsReader>();
        services.AddScoped<ERP.Application.Modules.Accounting.UseCases.Accounts.IAccountUsageReader,
            ERP.Infrastructure.Accounting.Repositories.AccountUsageReader>();
        services.AddScoped<
            IInitialReceivableImportSheetReader,
            ClosedXmlInitialReceivableImportSheetReader
        >();
        services.AddScoped<IInitialPayableImportSheetReader, ClosedXmlInitialPayableImportSheetReader>();
        services.AddScoped<ISupplierImportSheetReader, ClosedXmlSupplierImportSheetReader>();
        services.AddScoped<IItemImportSheetReader, ClosedXmlItemImportSheetReader>();
        services.AddScoped<
            IInitialStockImportSheetReader,
            ClosedXmlInitialStockImportSheetReader
        >();

        services.AddScoped<IBusinessPartnerRepository, BusinessPartnerRepository>();
        services.AddScoped<ILegalEntityTypeRepository, LegalEntityTypeRepository>();
        services.AddScoped<IBusinessPartnerRoleRepository, BusinessPartnerRoleRepository>();
        services.AddScoped<IBusinessPartnerEmploymentGuard, ERP.Infrastructure.Persistence.Repositories.Employees.BusinessPartnerEmploymentGuard>();
        services.AddScoped<ERP.Domain.Modules.Employees.Interfaces.IEmployeeRepository, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeRepository>();
        services.AddScoped<ERP.Application.Modules.Labels.LabelSupport>();
        services.AddScoped<ERP.Domain.Modules.Labels.Interfaces.ILabelRepository, ERP.Infrastructure.Persistence.Repositories.Labels.LabelRepository>();
        services.AddSingleton<ERP.Application.Modules.Labels.ILabelFontCatalog, ERP.Infrastructure.Labels.LabelFontCatalog>();
        services.AddSingleton<ERP.Application.Modules.Labels.ILabelTextMeasurer, ERP.Infrastructure.Labels.SkiaLabelTextMeasurer>();
        services.AddSingleton<ERP.Application.Modules.Labels.ILabelBarcodeEncoder, ERP.Infrastructure.Labels.ZXingLabelBarcodeEncoder>();
        services.AddSingleton<ERP.Application.Modules.Labels.LabelComposer>();
        services.AddSingleton<ERP.Application.Modules.Labels.LabelJobSlots>();
        services.AddSingleton<ERP.Application.Modules.Labels.ILabelPdfRenderer, ERP.Infrastructure.Labels.QuestPdfLabelRenderer>();
        services.AddScoped<ERP.Application.Modules.Labels.ILabelLogoSource, ERP.Infrastructure.Labels.LabelCompanyLogoSource>();
        services.AddScoped<ERP.Application.Modules.Labels.ILabelCommercialDataProvider, ERP.Application.Modules.Labels.LabelCommercialDataProvider>();
        services.AddScoped<ERP.Application.Modules.Labels.LabelPrintConfiguration>();
        services.AddScoped<ERP.Application.Modules.Labels.LabelPrintPreparer>();
        services.AddScoped<ERP.Domain.Modules.Employees.Interfaces.IEmployeeCatalogRepository, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeCatalogRepository>();
        services.AddScoped<ERP.Domain.Modules.Employees.Interfaces.IEmployeeBusinessPartnerReader, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeBusinessPartnerReader>();
        services.AddScoped<ERP.Domain.Modules.Employees.Interfaces.IEmployeeBranchReader, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeBranchReader>();
        services.AddScoped<ERP.Domain.Modules.Employees.Interfaces.IEmployeeUserReader, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeUserReader>();
        services.AddScoped<ERP.Application.Modules.Employees.Interfaces.IEmployeeIdentityProjector, ERP.Application.Modules.Employees.UseCases.EmployeeIdentityProjector>();
        services.AddScoped<ERP.Application.Modules.Employees.Interfaces.IEmployeeDirectory, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeDirectory>();
        services.AddScoped<ERP.Application.Modules.Employees.Interfaces.IEmployeeQueries, ERP.Infrastructure.Persistence.Repositories.Employees.EmployeeQueries>();
        services.AddScoped<IBusinessPartnerLocationRepository, BusinessPartnerLocationRepository>();
        services.AddScoped<IBusinessPartnerContactRepository, BusinessPartnerContactRepository>();
        services.AddScoped<IPaymentTermRepository, PaymentTermRepository>();
        services.AddScoped<IBankRepository, BankRepository>();

        // ── MasterData BC — catálogos de clasificación BusinessPartner (CLASS-BP-CATALOGS-01) ──
        services.AddScoped<ICustomerCategoryRepository, CustomerCategoryRepository>();
        services.AddScoped<ICustomerSegmentRepository, CustomerSegmentRepository>();
        services.AddScoped<ICustomerCreditRatingRepository, CustomerCreditRatingRepository>();
        services.AddScoped<ILoyaltyTierRepository, LoyaltyTierRepository>();
        services.AddScoped<ICustomerInvoiceFormatRepository, CustomerInvoiceFormatRepository>();
        services.AddScoped<ICustomerClassificationRepository, CustomerClassificationRepository>();
        services.AddScoped<ICompanyBpSalesSettingsRepository, CompanyBpSalesSettingsRepository>();
        services.AddScoped<
            ICompanyBpPurchaseSettingsRepository,
            CompanyBpPurchaseSettingsRepository
        >();
        services.AddScoped<
            ISupplierRetentionDefaultRepository,
            SupplierRetentionDefaultRepository
        >();
        services.AddScoped<
            ISupplierExpenseSubcategoryRepository,
            SupplierExpenseSubcategoryRepository
        >();
        services.AddScoped<
            ERP.Application.MasterData.Services.ISupplierExpenseSubcategoryPolicy,
            ERP.Application.MasterData.Services.SupplierExpenseSubcategoryPolicy
        >();
        services.AddScoped<
            ERP.Application.MasterData.Services.IPaymentTermDefaultResolver,
            ERP.Application.MasterData.Services.PaymentTermDefaultResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy,
            ERP.Application.Modules.Sales.Services.SalesCreditRequirementPolicy
        >();
        // SEC-06: singleton — sin Redis, sus contadores de proceso deben vivir lo mismo que la caché
        // en memoria; con Redis, reutiliza el IConnectionMultiplexer único del host.
        services.AddSingleton(sp => new PermissionsCacheVersionStore(
            sp.GetService<StackExchange.Redis.IConnectionMultiplexer>()
        ));

        // ZH-PLATFORM-F3 — modalidad de despliegue y proyección local de derechos comerciales. El
        // adaptador resuelve la modalidad efectiva (Standalone: sin restricciones ni lectura de datos).
        services.AddSingleton<ERP.Infrastructure.CommercialEntitlements.DeploymentModeProvider>();
        services.AddSingleton<ERP.Application.Modules.Integration.Entitlements.IDeploymentModeProvider>(sp =>
            sp.GetRequiredService<ERP.Infrastructure.CommercialEntitlements.DeploymentModeProvider>()
        );
        services.AddScoped<ERP.Infrastructure.CommercialEntitlements.DeploymentModeGuard>();
        services.AddScoped<
            ERP.Application.Modules.Integration.Entitlements.ITenantEntitlementProjectionStore,
            ERP.Infrastructure.CommercialEntitlements.TenantEntitlementProjectionStore
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.Entitlements.ICommercialUsageStore,
            ERP.Infrastructure.CommercialEntitlements.CommercialUsageStore
        >();
        // ZH-PLATFORM-F4-B — aprovisionamiento automatizado (solicitudes, invitaciones y auditoría).
        services.AddScoped<
            ERP.Application.Modules.Integration.Provisioning.ITenantProvisioningStore,
            ERP.Infrastructure.Provisioning.TenantProvisioningStore
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.IExternalEntitlementService,
            ERP.Infrastructure.CommercialEntitlements.LocalProjectionEntitlementService
        >();
        services.AddScoped<DistributedPermissionsCacheService>();
        services.AddScoped<ResilientPermissionsCacheService>();
        services.AddScoped<IPermissionsCacheBackend>(sp =>
            sp.GetRequiredService<ResilientPermissionsCacheService>()
        );
        services.AddScoped<IPermissionsCacheService>(sp =>
            sp.GetRequiredService<ResilientPermissionsCacheService>()
        );
        services.AddScoped<IPermissionsCacheInvalidator, PermissionsCacheInvalidator>();
        services.AddScoped<ICompanyProvisioningService, CompanyProvisioningService>();
        services.AddSingleton<ISecurityMetrics, SecurityMetrics>();
        services.AddSingleton<IDatabaseExceptionTranslator, PostgresDatabaseExceptionTranslator>();
        services.AddScoped<ERP.Application.Modules.Sales.Services.ISalesAuthorizationRetryReader,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesAuthorizationRetryReader>();
        services.AddScoped<ERP.Application.Modules.Sales.Services.ISalesElectronicDocumentRecovery,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesElectronicDocumentRecovery>();
        services.AddScoped<
            ERP.Application.Common.Security.IOperatorCompanyAccessPolicy,
            OperatorCompanyAccessPolicy
        >();
        services.AddScoped<
            ERP.Application.Modules.Companies.ICompanyAccessGuard,
            CompanyAccessGuard
        >();
        services.AddScoped<
            ERP.Application.Modules.Branches.IBranchAccessGuard,
            BranchAccessGuard
        >();
        services.AddScoped<
            ERP.Application.Modules.Branches.IInterBranchAccessGuard,
            InterBranchAccessGuard
        >();
        services.AddScoped<
            ERP.Application.Modules.Caja.ICashRegisterUsageGuard,
            CashRegisterUsageGuard
        >();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<ICurrentUser, CurrentUserService>();

        // ── Media ─────────────────────────────────────────────────────────────
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddScoped<
            ERP.Domain.Modules.Media.Interfaces.IMediaFileRepository,
            ERP.Infrastructure.Persistence.Repositories.MediaFileRepository
        >();
        services.AddScoped<
            ERP.Application.Modules.Media.IImageValidationService,
            ERP.Application.Modules.Media.ImageValidationService
        >();
        services.AddScoped<
            ERP.Application.Modules.Media.IMediaService,
            ERP.Application.Modules.Media.MediaService
        >();
        // ── SRI Catalog Resolver (cross-module) ───────────────────────────────
        services.AddScoped<
            ERP.Application.Common.ISriCatalogResolver,
            ERP.Infrastructure.Persistence.Catalogs.SriCatalogResolver
        >();
        services.AddScoped<
            ERP.Application.Common.Services.ISriDocTypeCatalogResolver,
            ERP.Infrastructure.Persistence.Services.SriDocTypeCatalogResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.DocTypes.Services.IDocumentFlowPolicyService,
            ERP.Infrastructure.Persistence.Services.DocumentFlowPolicyService
        >();
        services.AddScoped<
            ERP.Domain.Modules.DocTypes.Interfaces.IDocumentFlowPolicyRepository,
            ERP.Infrastructure.Persistence.Repositories.DocTypes.DocumentFlowPolicyRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.SriCatalogs.Interfaces.ISriCatalogLookupRepository,
            ERP.Infrastructure.Persistence.Repositories.SriCatalogs.SriCatalogLookupRepository
        >();

        // ── Items BC ──────────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Items.Interfaces.IItemRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.ItemRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Items.Interfaces.IItemCatalogRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.ItemCatalogRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Items.Interfaces.ICategoryNodeRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.CategoryNodeRepository
        >();
        services.AddScoped<
            ERP.Application.Items.UseCases.AttributeGroups.IAttributeGroupRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.AttributeGroupRepository
        >();
        services.AddScoped<
            ERP.Application.Items.UseCases.AttributeDefinitions.IAttributeDefinitionRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.AttributeDefinitionRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Items.Interfaces.IItemTypeRepository,
            ERP.Infrastructure.Persistence.Repositories.Items.ItemTypeRepository
        >();

        services.AddScoped<IAccessRepository, AccessRepository>();
        services.AddScoped<
            ERP.Domain.Access.Interfaces.IUserSessionRepository,
            ERP.Infrastructure.Persistence.Repositories.UserSessionRepository
        >();
        services.AddScoped<
            ERP.Domain.Access.Interfaces.ICompanyUserBranchRepository,
            ERP.Infrastructure.Persistence.Repositories.CompanyUserBranchRepository
        >();
        services.AddScoped<
            ERP.Domain.Access.Interfaces.ICompanyUserPreferencesRepository,
            ERP.Infrastructure.Persistence.Repositories.CompanyUserPreferencesRepository
        >();
        services.AddScoped<IAccessTokenService, AccessTokenService>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IBranchRepository, BranchRepository>();
        services.AddScoped<IGeographyReadRepository, GeographyReadRepository>();
        services.AddScoped<IUserActivityRepository, UserActivityRepository>();
        services.AddScoped(
            typeof(ERP.Application.Audit.IAuditWriter<>),
            typeof(ERP.Infrastructure.Audit.EfAuditWriter<>)
        );
        services.AddScoped(
            typeof(ERP.Application.Audit.IAuditReader<>),
            typeof(ERP.Infrastructure.Audit.EfAuditReader<>)
        );
        services.AddScoped<
            ERP.Application.Audit.IAuditContext,
            ERP.Infrastructure.Audit.HttpAuditContext
        >();
        services.AddScoped<
            ERP.Application.Audit.IAuditService,
            ERP.Infrastructure.Audit.AuditService
        >();

        // ── Codes BC (Building Block transversal de generación de códigos) ─────
        services.AddSingleton<
            ERP.Application.Codes.IQrCodeGenerator,
            ERP.Infrastructure.Codes.QrCodeGenerator
        >();
        services.AddSingleton<
            ERP.Application.Codes.Barcodes.IBarcodeGenerator,
            ERP.Infrastructure.Codes.Barcodes.Code128BarcodeGenerator
        >();

        services.AddScoped<IWarehouseRepository, WarehouseRepository>();

        // ── Pricing BC ───────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPriceListRepository,
            ERP.Infrastructure.Persistence.Repositories.Pricing.PriceListRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPricingRuleRepository,
            ERP.Infrastructure.Persistence.Repositories.Pricing.PricingRuleRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPriceListItemRepository,
            ERP.Infrastructure.Persistence.Repositories.Pricing.PriceListItemRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPriceListCustomerRepository,
            ERP.Infrastructure.Persistence.Repositories.Pricing.PriceListCustomerRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPresentationPriceRepository,
            ERP.Infrastructure.Persistence.Repositories.Pricing.PresentationPriceRepository
        >();

        // ── Accounting BC (ADR-026 — fundamentos) ───────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IAccountRepository,
            ERP.Infrastructure.Accounting.Repositories.AccountRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IAccountingPeriodRepository,
            ERP.Infrastructure.Accounting.Repositories.AccountingPeriodRepository
        >();
        services.AddScoped<ERP.Domain.Modules.Accounting.Interfaces.IManualJournalRepository,
            ERP.Infrastructure.Accounting.Repositories.ManualJournalRepository>();
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IJournalEntryRepository,
            ERP.Infrastructure.Accounting.Repositories.JournalEntryRepository
        >();
        // ACCOUNTING-CONTINUITY-01
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IAccountingPostingRepository,
            ERP.Infrastructure.Accounting.Repositories.AccountingPostingRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IAccountingOperationalPolicyRepository,
            ERP.Infrastructure.Accounting.Repositories.AccountingOperationalPolicyRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IPostingRuleRepository,
            ERP.Infrastructure.Accounting.Repositories.PostingRuleRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Accounting.Interfaces.IJournalEntrySequenceRepository,
            ERP.Infrastructure.Accounting.Repositories.JournalEntrySequenceRepository
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Posting.IPostingEngine,
            ERP.Application.Modules.Accounting.Posting.PostingEngine
        >();
        services.AddScoped<ERP.Application.Modules.Accounting.Posting.PostingPreflight>();

        // ACCOUNTING-SOURCE-TRACEABILITY-04: cada IJournalEntrySourceModuleResolver se registra
        // por separado (Strategy) — JournalEntrySourceResolver los resuelve como IEnumerable<T> y
        // despacha por SourceModule. Agregar un módulo nuevo (p.ej. Finance) es solo una línea
        // más aquí, sin tocar el composite ni los query handlers de JournalEntry.
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceModuleResolver,
            ERP.Application.Modules.Accounting.Queries.SalesJournalSourceResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceModuleResolver,
            ERP.Application.Modules.Accounting.Queries.PurchaseJournalSourceResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceModuleResolver,
            ERP.Application.Modules.Accounting.Queries.FinanceJournalSourceResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceModuleResolver,
            ERP.Application.Modules.Accounting.Queries.ExpensesJournalSourceResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceModuleResolver,
            ERP.Application.Modules.Accounting.Queries.PayablesJournalSourceResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Accounting.Queries.IJournalEntrySourceResolver,
            ERP.Application.Modules.Accounting.Queries.JournalEntrySourceResolver
        >();

        services.AddScoped<
            ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository,
            ERP.Infrastructure.Persistence.Repositories.ElectronicDocuments.ElectronicDocumentRepository
        >();
        // SRI-TOGGLE-02 — interruptor de emisión por empresa (default OFF), consultado por el issuer.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicEmissionSwitch,
            ERP.Infrastructure.Services.ElectronicEmissionSwitch
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentIssuer,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentIssuer
        >();
        services.AddScoped<ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentRegistration,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentIssuer>();
        // R12 Fase B — retransmisión corregida desde Rejected: mismo emisor (pipeline, reclamo y SOAP únicos).
        services.AddScoped<ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentCorrectedRetransmission,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentIssuer>();
        // ADR-036 — gate SSOT de ciclo de vida del origen (resuelto por SourceModule; cada módulo
        // dueño registra su guard) y la única decisión de anulación del origen según el estado
        // electrónico. Sin guard registrado, un origen conserva el comportamiento v1.0.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSourceLifecycleGuardResolver,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentSourceLifecycleGuardResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSourceCancellation,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentSourceCancellation
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentDataProviderResolver,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentDataProviderResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentDataProvider,
            ERP.Application.Modules.Sales.Services.SalesInvoiceElectronicDocumentDataProvider
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentDataProvider,
            ERP.Application.Modules.Sales.Services.SalesReturnCreditNoteDataProvider
        >();
        // Los demás módulos (Purchases, Inventory, ...) añadirán su propio
        // IElectronicDocumentDataProvider aquí cuando implementen su proveedor.

        // ── Estrategia de emisión de Ventas (Electronic vs Physical) ────────────
        services.AddScoped<
            ERP.Application.Modules.Sales.Services.ISalesInvoiceEmissionStrategy,
            ERP.Application.Modules.Sales.Services.ElectronicSalesInvoiceEmissionStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.Sales.Services.ISalesInvoiceEmissionStrategy,
            ERP.Application.Modules.Sales.Services.PhysicalSalesInvoiceEmissionStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.Sales.Services.ISalesInvoiceEmissionStrategyResolver,
            ERP.Application.Modules.Sales.Services.SalesInvoiceEmissionStrategyResolver
        >();

        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.ISourceDocumentSummaryProviderResolver,
            ERP.Application.Modules.ElectronicDocuments.Services.SourceDocumentSummaryProviderResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.ISourceDocumentSummaryProvider,
            ERP.Application.Modules.Sales.Services.SalesSourceDocumentSummaryProvider
        >();
        // Los demás módulos añadirán su propio ISourceDocumentSummaryProvider aquí — el Monitor
        // de Documentos Electrónicos nunca debe volver a hardcodear "Sales".

        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.IElectronicDocumentXmlBuilderResolver,
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.ElectronicDocumentXmlBuilderResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.IElectronicDocumentXmlBuilder,
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.InvoiceXmlBuilder
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.IElectronicDocumentXmlBuilder,
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.CreditNoteXmlBuilder
        >();
        // Los demás tipos de comprobante (DebitNote, ShippingGuide, ...) añadirán su propio
        // IElectronicDocumentXmlBuilder aquí — nunca tocar el resolver.
        // RETENTIONS-SRI-AUTHORIZATION-WIRING-04D: Retención NO se registra como
        // IElectronicDocumentDataProvider/IElectronicDocumentXmlBuilder — su modelo
        // (RetentionElectronicDocumentData) no encaja en ElectronicDocumentData (forma comercial
        // de Factura/NC). Tiene su propio supplier explícito, resuelto con prioridad por
        // ElectronicDocumentXmlSupplierResolver (ver más abajo) — nunca tocar estos dos
        // resolutores ni sus registros para incorporarla.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentXmlSupplierResolver,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentXmlSupplierResolver
        >();
        // ZH-SRI-ANEXO26-PROVIDER-RUC-01 (ADR-038 D6/D7) — composer único de infoAdicional, usado por
        // los dos orquestadores de ensamblado fiscal (CommercialElectronicDocumentXmlSupplier y
        // RetentionElectronicDocumentXmlService). Requisitos normativos/sectoriales nuevos se agregan
        // como IElectronicDocumentAdditionalInfoContributor aquí — nunca en providers ni builders.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.IElectronicDocumentAdditionalInfoComposer,
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.ElectronicDocumentAdditionalInfoComposer
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.IElectronicDocumentAdditionalInfoContributor,
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.SystemProviderRucAdditionalInfoContributor
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.IElectronicDocumentAdditionalInfoContributor,
            ERP.Application.Modules.ElectronicDocuments.AdditionalInfo.LargeTaxpayerAdditionalInfoContributor
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentXmlSupplier,
            ERP.Application.Modules.ElectronicDocuments.Services.RetentionElectronicDocumentXmlSupplier
        >();
        // Los demás tipos que necesiten su propia forma de datos añadirán su propio
        // IElectronicDocumentXmlSupplier aquí — Factura/Nota de Crédito NUNCA se registran como
        // IElectronicDocumentXmlSupplier: el resolver los resuelve automáticamente mediante el
        // fallback comercial (CommercialElectronicDocumentXmlSupplier), reutilizando los dos
        // resolutores de arriba sin duplicar registro.

        // Fase 9: mapeo real VAT→"2"/ICE→"3" (constante regulatoria SRI, no catálogo de BD —
        // ver justificación en SriTaxCategoryCodeResolver). Reemplaza al placeholder que
        // siempre devolvía null (PendingCatalogSriTaxCategoryCodeResolver, eliminado).
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.XmlBuilders.ISriTaxCategoryCodeResolver,
            ERP.Infrastructure.Services.ElectronicDocuments.SriTaxCategoryCodeResolver
        >();

        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSigningService,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentSigningService
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicInvoicing.Services.ISriCertificateStatusResolver,
            ERP.Application.Modules.ElectronicInvoicing.Services.SriCertificateStatusResolver
        >();

        // Fase 8: adapta SriSoapClient (ya registrado arriba) a la interfaz que consume
        // Application — Application nunca conoce SriSoapClient/HttpClient directamente.
        // Decorador Observed*: mismo adaptador FROZEN, resultado intacto; solo registra evidencia de salud SRI.
        services.AddScoped<ERP.Infrastructure.Services.Sri.SriReceptionClient>();
        services.AddScoped<ERP.Application.Common.Interfaces.SRI.ISriReceptionClient>(sp =>
            new ERP.Infrastructure.Services.Sri.Health.ObservedSriReceptionClient(
                sp.GetRequiredService<ERP.Infrastructure.Services.Sri.SriReceptionClient>(),
                sp.GetRequiredService<ERP.Application.Common.Interfaces.SRI.ISriServiceHealthRecorder>(),
                sp.GetRequiredService<TimeProvider>()
            )
        );
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentReceptionService,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentReceptionService
        >();

        // Fase 9: mismo patrón adaptador para la consulta de autorización — reutiliza el mismo
        // SriSoapClient (ya registrado arriba), nunca un segundo cliente SOAP.
        services.AddScoped<ERP.Infrastructure.Services.Sri.SriAuthorizationClient>();
        services.AddScoped<ERP.Application.Common.Interfaces.SRI.ISriAuthorizationClient>(sp =>
            new ERP.Infrastructure.Services.Sri.Health.ObservedSriAuthorizationClient(
                sp.GetRequiredService<ERP.Infrastructure.Services.Sri.SriAuthorizationClient>(),
                sp.GetRequiredService<ERP.Application.Common.Interfaces.SRI.ISriServiceHealthRecorder>(),
                sp.GetRequiredService<TimeProvider>()
            )
        );
        // ZH-RETENTION-SRI-ANNULMENT-01B: ConsultaComprobante (estado fiscal oficial) — mismo SriSoapClient.
        services.AddScoped<
            ERP.Application.Common.Interfaces.SRI.ISriDocumentStatusQuery,
            ERP.Infrastructure.Services.Sri.SriDocumentStatusQuery
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentAuthorizationService,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentAuthorizationService
        >();

        // Estrategia de nombres (pura, sin I/O) + servicio de almacenamiento (único consumidor
        // de IFileStorage para XML de ElectronicDocuments — ver auditoría de la Fase 7).
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentStorageNamingStrategy,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentStorageNamingStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentXmlStorageService,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentXmlStorageService
        >();

        // Singleton: el XmlSchemaSet compilado es seguro para lecturas concurrentes y cachearlo
        // una sola vez por proceso evita recompilar el XSD en cada validación.
        services.AddSingleton<
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.IXmlSchemaProvider,
            ERP.Infrastructure.Services.ElectronicDocuments.EmbeddedXmlSchemaProvider
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.IElectronicDocumentSchemaValidatorResolver,
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.ElectronicDocumentSchemaValidatorResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.IElectronicDocumentSchemaValidator,
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.InvoiceXmlSchemaValidator
        >();
        // ADR-031 (Fase 11, P0-01): CreditNote V1.1.0 activada — mismo patrón, ningún cambio al
        // resolver ni a IXmlSchemaProvider.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.IElectronicDocumentSchemaValidator,
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.CreditNoteXmlSchemaValidator
        >();
        // RETENTIONS-SRI-SCHEMA-VALIDATOR-04C: Comprobante de Retención V1.0.0 — mismo patrón,
        // ningún cambio al resolver ni a IXmlSchemaProvider. manifest.json.Retention.activeVersion
        // permanece null hasta que exista también el wiring completo (04B/04D) y una autorización
        // real verificada — ver RETENTIONS-SRI-AUTHORIZATION-WIRING-DESIGN-04B, sección J.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.IElectronicDocumentSchemaValidator,
            ERP.Application.Modules.ElectronicDocuments.SchemaValidation.RetentionXmlSchemaValidator
        >();
        // Los demás tipos de comprobante añadirán su propio IElectronicDocumentSchemaValidator
        // aquí — nunca tocar el resolver ni IXmlSchemaProvider.

        services.AddScoped<
            ERP.Domain.Modules.Pricing.Services.IPricingAdjustmentStrategy,
            ERP.Domain.Modules.Pricing.Services.FixedPriceStrategy
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Services.IPricingAdjustmentStrategy,
            ERP.Domain.Modules.Pricing.Services.PercentDiscountStrategy
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Services.IPricingAdjustmentStrategy,
            ERP.Domain.Modules.Pricing.Services.PercentMarkupStrategy
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Services.IPricingAdjustmentStrategy,
            ERP.Domain.Modules.Pricing.Services.FixedAdjustmentStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.Pricing.Services.IPricingAdjustmentStrategyResolver,
            ERP.Application.Modules.Pricing.Services.PricingAdjustmentStrategyResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Pricing.Services.IPricingResolver,
            ERP.Application.Modules.Pricing.Services.PricingResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Pricing.Services.IPriceListSelectionResolver,
            ERP.Application.Modules.Pricing.Services.PriceListSelectionResolver
        >();

        // ── Ride BC (walking skeleton — Fase 4 del plan de implementación, ADR-025) ──────────
        services.AddScoped<
            ERP.Domain.Modules.Ride.Interfaces.IRidePdfDocumentRepository,
            ERP.Infrastructure.Persistence.Repositories.Ride.RidePdfDocumentRepository
        >();

        services.AddScoped<
            ERP.Application.Modules.Ride.Parsers.IRideXmlParserResolver,
            ERP.Application.Modules.Ride.Parsers.RideXmlParserResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Ride.Parsers.IRideXmlParser,
            ERP.Application.Modules.Ride.Parsers.InvoiceRideXmlParser
        >();
        // ADR-031 addendum (Fase 12, P0-01): Nota de Crédito — mismo patrón, ningún cambio al
        // resolver.
        services.AddScoped<
            ERP.Application.Modules.Ride.Parsers.IRideXmlParser,
            ERP.Application.Modules.Ride.Parsers.CreditNoteRideXmlParser
        >();
        // Los demás tipos de comprobante (DebitNote, ShippingGuide, ...) añadirán su propio
        // IRideXmlParser aquí — nunca tocar el resolver.
        // RETENTIONS-RIDE-TEMPLATE-03C: Retención NO se registra como IRideXmlParser — su modelo
        // (RetentionRideModel) no encaja en RideModel (forma comercial de Factura/NC). Tiene su
        // propio contrato (IRetentionRideXmlParser), deliberadamente fuera de RideXmlParserResolver.
        services.AddScoped<
            ERP.Application.Modules.Ride.Parsers.IRetentionRideXmlParser,
            ERP.Application.Modules.Ride.Parsers.RetentionRideXmlParser
        >();

        services.AddScoped<
            ERP.Application.Modules.Ride.Templates.IRideTemplateResolver,
            ERP.Application.Modules.Ride.Templates.RideTemplateResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Ride.Templates.IRideTemplate,
            ERP.Application.Modules.Ride.Templates.DefaultInvoiceRideTemplate
        >();
        // ADR-031 addendum (Fase 12, P0-01): Nota de Crédito — mismo patrón, ningún cambio al
        // resolver.
        services.AddScoped<
            ERP.Application.Modules.Ride.Templates.IRideTemplate,
            ERP.Application.Modules.Ride.Templates.CreditNoteRideTemplate
        >();
        // Las demás plantillas añadirán su propia IRideTemplate aquí — nunca tocar el resolver.
        // RETENTIONS-RIDE-TEMPLATE-03C: mismo criterio que el parser — RetentionRideTemplate tiene
        // su propio contrato (IRetentionRideTemplate), fuera de IRideTemplateResolver.
        services.AddScoped<
            ERP.Application.Modules.Ride.Templates.IRetentionRideTemplate,
            ERP.Application.Modules.Ride.Templates.RetentionRideTemplate
        >();

        services.AddScoped<
            ERP.Application.Modules.Ride.Services.IRideSourceXmlProvider,
            ERP.Infrastructure.Ride.ElectronicDocumentsAdapter.ElectronicDocumentRideSourceXmlProvider
        >();

        // Fase 7: renderer real — reemplaza a NullRideRenderer (Fase 4), eliminado.
        services.AddScoped<
            ERP.Application.Modules.Ride.Rendering.IRideRenderer,
            ERP.Infrastructure.Ride.Rendering.QuestPdfRideRenderer
        >();

        // Fase 8: branding y storage definitivos — reemplazan a NullRideBrandingProvider y
        // NullRidePdfStorageService (Fase 4), eliminados.
        // CONFIG-FOUNDATION-P1-02: CompanyBrandingRideProvider (antes OrgSettingsRideBrandingProvider)
        // ya no lee org_settings directamente — delega en ICompanyBrandingResolver, la fuente
        // única de marca de empresa (Company Branding es owner; RIDE es consumidor).
        services.AddScoped<
            ERP.Application.Modules.Ride.Branding.IRideBrandingProvider,
            ERP.Infrastructure.Ride.Branding.CompanyBrandingRideProvider
        >();
        services.AddScoped<
            ERP.Application.Modules.Ride.Storage.IRidePdfStorageNamingStrategy,
            ERP.Infrastructure.Ride.Storage.RidePdfStorageNamingStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.Ride.Storage.IRidePdfStorageService,
            ERP.Infrastructure.Ride.Storage.RidePdfStorageService
        >();

        // Generador real de QR: adaptador delgado sobre el Building Block transversal
        // ERP.Application.Codes.IQrCodeGenerator (ver registro más abajo) — Ride no implementa
        // ninguna lógica de codificación QR propia.
        services.AddScoped<
            ERP.Application.Modules.Ride.Qr.IRideQrCodeGenerator,
            ERP.Infrastructure.Ride.Qr.RideQrCodeGenerator
        >();

        // Generador real de código de barras Code128: mismo patrón de adaptador delgado sobre
        // ERP.Application.Codes.Barcodes.IBarcodeGenerator (ver registro arriba, bloque Codes BC).
        services.AddScoped<
            ERP.Application.Modules.Ride.Barcodes.IRideBarcodeGenerator,
            ERP.Infrastructure.Ride.Barcodes.RideBarcodeGenerator
        >();

        // Fase 5: implementaciones reales de orquestación y cache — reemplazan a los stubs de
        // Fase 4 (NullRideCacheStrategy, NullRideContentHasher, NullRideDocumentService, eliminados).
        services.AddScoped<
            ERP.Application.Modules.Ride.Services.IRideCacheStrategy,
            ERP.Application.Modules.Ride.Services.RideCacheStrategy
        >();
        services.AddScoped<
            ERP.Application.Modules.Ride.Services.IRideContentHasher,
            ERP.Application.Modules.Ride.Services.RideContentHasher
        >();
        services.AddScoped<ERP.Application.Modules.Ride.Services.RidePipeline>();
        services.AddScoped<
            ERP.Application.Modules.Ride.Services.IRideDocumentService,
            ERP.Application.Modules.Ride.Services.RideDocumentService
        >();
        // RETENTIONS-ELECTRONIC-WIRING-03E — orquesta IRetentionRideXmlParser + IRetentionRideTemplate
        // + IRideRenderer/IRideBrandingProvider (todos ya registrados arriba) en un único punto de
        // entrada. Pipeline paralelo pequeño y explícito para Retención, sin pasar por RidePipeline
        // (cache/storage claves por ElectronicDocumentId de un documento ya autorizado — Retención
        // todavía no tiene ese estado). Deliberadamente NO se registra como IRideDocumentService.
        services.AddScoped<
            ERP.Application.Modules.Ride.Services.IRetentionRidePdfService,
            ERP.Application.Modules.Ride.Services.RetentionRidePdfService
        >();

        // ── Company BC (sequences) ───────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Company.Interfaces.IDocumentSequenceRepository,
            ERP.Infrastructure.Persistence.Repositories.DocumentSequenceRepository
        >();

        // ── Inventory BC (stock) ─────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.IStockRepository,
            ERP.Infrastructure.Persistence.Repositories.Inventory.StockRepository
        >();
        services.AddScoped<ERP.Domain.Modules.Inventory.Interfaces.IInventoryCostLedger,
            ERP.Infrastructure.Persistence.Repositories.Inventory.InventoryCostLedger>();
        // INVENTORY-AVAILABILITY-SSOT-01 — lectura única de disponibilidad (CurrentStock, solo lectura).
        services.AddScoped<
            ERP.Application.Modules.Inventory.Stock.Availability.IInventoryAvailabilityReader,
            ERP.Infrastructure.Persistence.Repositories.Inventory.InventoryAvailabilityReader
        >();
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.IStockAdjustmentRepository,
            ERP.Infrastructure.Persistence.Repositories.Inventory.StockAdjustmentRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.IInventoryAdjustmentReasonRepository,
            ERP.Infrastructure.Persistence.Repositories.Inventory.InventoryAdjustmentReasonRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.IInventoryAdjustmentReasonAccountRepository,
            ERP.Infrastructure.Persistence.Repositories.Inventory.InventoryAdjustmentReasonAccountRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.IStockTransferRepository,
            ERP.Infrastructure.Persistence.Repositories.Inventory.StockTransferRepository
        >();
        services.AddScoped<
            ERP.Application.Common.Interfaces.IAverageCostService,
            ERP.Infrastructure.Services.AverageCostService
        >();

        // ── Purchases BC ─────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Purchases.Interfaces.IPurchaseInvoiceRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.PurchaseInvoiceRepository
        >();
        services.AddScoped<ERP.Infrastructure.Persistence.Services.SriTaxResolver>();
        services.AddScoped<ERP.Application.Common.Services.ISriTaxResolver>(sp =>
            sp.GetRequiredService<ERP.Infrastructure.Persistence.Services.SriTaxResolver>()
        );
        services.AddScoped<ERP.Application.Modules.Purchases.Services.ISriTaxResolver>(sp =>
            sp.GetRequiredService<ERP.Infrastructure.Persistence.Services.SriTaxResolver>()
        );
        services.AddScoped<
            ERP.Application.Modules.Purchases.Services.IRetentionCodeResolver,
            ERP.Infrastructure.Persistence.Services.RetentionCodeResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces.IPurchaseReceptionParser,
            ERP.Infrastructure.Modules.Purchases.PurchaseReception.PurchaseInvoiceTxtParser
        >();
        services.AddScoped<
            ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces.IPurchaseReceptionVerifier,
            ERP.Infrastructure.Modules.Purchases.PurchaseReception.PurchaseReceptionVerifier
        >();
        services.AddScoped<
            ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces.IPurchaseReceptionDocumentRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.PurchaseReceptionDocumentRepository
        >();
        // P0-02: PurchaseReturn + SupplierCredit (Fase 2 — persistencia, sin casos de uso todavía).
        services.AddScoped<
            ERP.Domain.Modules.Purchases.Interfaces.IPurchaseReturnRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.PurchaseReturnRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Purchases.Interfaces.ISupplierCreditRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.SupplierCreditRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Purchases.Interfaces.IPurchaseReturnSequenceRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.PurchaseReturnSequenceRepository
        >();
        // FLOW-READY-02C.2: PurchaseCreditNote (descuento/promoción) — Application/API.
        services.AddScoped<
            ERP.Domain.Modules.Purchases.Interfaces.IPurchaseCreditNoteRepository,
            ERP.Infrastructure.Persistence.Repositories.Purchases.PurchaseCreditNoteRepository
        >();

        // ── Expenses BC ───────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Expenses.Interfaces.IExpenseCategoryRepository,
            ERP.Infrastructure.Persistence.Repositories.Expenses.ExpenseCategoryRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Expenses.Interfaces.IExpenseDocumentRepository,
            ERP.Infrastructure.Persistence.Repositories.Expenses.ExpenseDocumentRepository
        >();

        // ── Retentions BC (RETENTIONS-PERSISTENCE-01B) ───────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Retentions.Interfaces.IRetentionDocumentRepository,
            ERP.Infrastructure.Persistence.Repositories.Retentions.RetentionDocumentRepository
        >();
        // ZH-RETENTION-SRI-ANNULMENT-01 — solicitudes de anulación ante el SRI de retenciones autorizadas.
        services.AddScoped<
            ERP.Domain.Modules.Retentions.Interfaces.IRetentionAnnulmentRequestRepository,
            ERP.Infrastructure.Persistence.Repositories.Retentions.RetentionAnnulmentRequestRepository
        >();

        // ── Payables BC (PAYABLES-GENERIC-FOUNDATION-09) ─────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Payables.Interfaces.IAccountsPayableRepository,
            ERP.Infrastructure.Persistence.Repositories.Payables.AccountsPayableRepository
        >();
        services.AddScoped<
            ERP.Application.Modules.Payables.UseCases.IAccountsPayableService,
            ERP.Application.Modules.Payables.UseCases.AccountsPayableService
        >();

        // SUPPLIER-PAYMENTS-FOUNDATION-15B — fundación de Pagos a Proveedores (sin caso de uso ni
        // controller todavía).
        services.AddScoped<
            ERP.Domain.Modules.Payables.Interfaces.ISupplierPaymentRepository,
            ERP.Infrastructure.Persistence.Repositories.Payables.SupplierPaymentRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Payables.Interfaces.ISupplierPaymentSequenceRepository,
            ERP.Infrastructure.Persistence.Repositories.Payables.SupplierPaymentSequenceRepository
        >();

        services.AddScoped<
            ERP.Domain.Modules.Finance.Interfaces.ISupplierCreditRefundTransactionRepository,
            ERP.Infrastructure.Persistence.Repositories.Finance.SupplierCreditRefundTransactionRepository
        >();
        // CUSTOMER-ADVANCES-V1 (ADR-052)
        services.AddScoped<
            ERP.Domain.Modules.Finance.Interfaces.ICustomerAdvanceRepository,
            ERP.Infrastructure.Persistence.Repositories.Finance.CustomerAdvanceRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Finance.Interfaces.ICustomerAdvanceRefundTransactionRepository,
            ERP.Infrastructure.Persistence.Repositories.Finance.CustomerAdvanceRefundTransactionRepository
        >();
        // TREASURY-BANK-ACCOUNTS-01
        services.AddScoped<
            ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository,
            ERP.Infrastructure.Persistence.Repositories.Finance.CompanyBankAccountRepository
        >();
        // Fase 3: reutiliza ISriAuthorizationClient (ya registrado para ElectronicDocuments) — nunca un segundo cliente SOAP.
        services.AddScoped<
            ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces.ISriReceptionXmlProvider,
            ERP.Infrastructure.Modules.Purchases.PurchaseReception.SriReceptionXmlProvider
        >();
        services.AddScoped<
            ERP.Application.Modules.Purchases.PurchaseReception.XmlParsing.IPurchaseXmlDraftParser,
            ERP.Application.Modules.Purchases.PurchaseReception.XmlParsing.PurchaseXmlDraftParser
        >();
        services.AddScoped<
            ERP.Application.Modules.Purchases.Services.IPurchaseXmlConfirmationGuard,
            ERP.Application.Modules.Purchases.Services.PurchaseXmlConfirmationGuard
        >();
        // Única implementación de "XML -> líneas + Item Matching" — compartida por la descarga
        // inicial y la reconstrucción transparente del snapshot dentro de CreatePurchaseReceptionDraft.
        services.AddScoped<
            ERP.Application.Modules.Purchases.PurchaseReception.Services.IPurchaseReceptionDetailProcessor,
            ERP.Application.Modules.Purchases.PurchaseReception.Services.PurchaseReceptionDetailProcessor
        >();

        // Item Matching (Inventory) — motor de conciliación de líneas de PurchaseReception contra el
        // catálogo de Items; consume IItemRepository, no crea un repositorio propio.
        services.AddScoped<
            ERP.Application.Modules.Inventory.ItemMatching.Services.IItemMatchFinder,
            ERP.Application.Modules.Inventory.ItemMatching.Services.ItemMatchFinder
        >();
        services.AddScoped<
            ERP.Application.Modules.Inventory.ItemMatching.Services.IItemMatchConfirmationService,
            ERP.Application.Modules.Inventory.ItemMatching.Services.ItemMatchConfirmationService
        >();
        services.AddScoped<
            ERP.Application.Modules.Inventory.ItemMatching.Services.IPurchaseReceptionAutoMatcher,
            ERP.Application.Modules.Inventory.ItemMatching.Services.PurchaseReceptionAutoMatcher
        >();

        // ── Sales BC ─────────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesInvoiceRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesInvoiceRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.IPaymentMethodRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.PaymentMethodRepository
        >();
        // SALES-TRANSFER-ACCOUNTING-CASH-VS-BANK-01
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.IPaymentMethodAccountRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.PaymentMethodAccountRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesReceivableRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesReceivableRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesReturnRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesReturnRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesOrderRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesOrderRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesOrderSequenceRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesOrderSequenceRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesOrderInvoiceLinkRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.SalesOrderInvoiceLinkRepository
        >();
        services.AddScoped<
            ERP.Application.Modules.Sales.IInvoiceItemSearchRepository,
            ERP.Infrastructure.Persistence.Repositories.Sales.InvoiceItemSearchRepository
        >();
        // Fuente del instante "ahora" de CompanyClock (BCL); los tests de frontera de fecha la fijan.
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(
            services,
            TimeProvider.System
        );
        services.AddScoped<
            ERP.Application.Common.Services.ICompanyClock,
            ERP.Infrastructure.Persistence.Services.CompanyClock
        >();

        // ── Caja BC ──────────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Caja.Interfaces.ICashRegisterRepository,
            ERP.Infrastructure.Persistence.Repositories.Caja.CashRegisterRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Caja.Interfaces.ICashSessionRepository,
            ERP.Infrastructure.Persistence.Repositories.Caja.CashSessionRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Caja.Interfaces.ICashFundingRequestRepository,
            ERP.Infrastructure.Persistence.Repositories.Caja.CashFundingRequestRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Caja.Interfaces.ICashMovementReasonRepository,
            ERP.Infrastructure.Persistence.Repositories.Caja.CashMovementReasonRepository
        >();

        // ── Company Config ───────────────────────────────────────────────────
        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4)
        services.AddScoped<
            ICompanySpecialTaxResponsibilityRepository,
            ERP.Infrastructure.Persistence.Repositories.CompanyConfig.CompanySpecialTaxResponsibilityRepository
        >();
        // COMPANY-PRECISION-POLICY-SSOT-01
        services.AddScoped<
            ERP.Application.Modules.Companies.ICompanyPrecisionPolicyRepository,
            ERP.Infrastructure.Persistence.Repositories.CompanyConfig.CompanyPrecisionPolicyRepository
        >();
        services.AddScoped<
            ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider,
            ERP.Infrastructure.Persistence.Repositories.CompanyConfig.CompanyPrecisionPolicyProvider
        >();

        // ── Finance BC ───────────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Modules.Finance.Interfaces.IPaymentRepository,
            ERP.Infrastructure.Persistence.Repositories.Finance.PaymentRepository
        >();
        services.AddScoped<IAppFeatureRepository, AppFeatureRepository>();
        services.AddSingleton<IPermissionsCacheDiagnostics, PermissionsCacheDiagnostics>();
        services.AddScoped<INavigationMenuReader, NavigationMenuReader>();
        services.AddScoped<INavigationMenuAdminService, NavigationMenuAdminService>();
        services.AddScoped<
            ERP.Application.Navigation.INavigationBuilder,
            ERP.Infrastructure.Persistence.Navigation.NavigationBuilder
        >();
        services.AddScoped<ICompanyBootstrapService, CompanyBootstrapOrchestrator>();
        services.AddScoped<ICompanyBootstrapStep, PrecisionPolicyBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep, OrganizationBootstrapStep>();
        services.AddScoped<BankCatalogSeeder>();
        services.AddScoped<ICompanyBootstrapStep, BankCatalogBootstrapStep>();
        services.AddScoped<BankCatalogBackfillService>();
        services.AddScoped<ICompanyBootstrapStep, ElectronicDocumentsBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep, InventoryBootstrapStep>();
        services.AddScoped<MasterDataClassificationSeeder>();
        services.AddScoped<ICompanyBootstrapStep, MasterDataClassificationBootstrapStep>();
        services.AddScoped<MasterDataClassificationBackfillService>();
        services.AddScoped<ICompanyBootstrapStep, SalesBootstrapStep>();
        services.AddScoped<PaymentMethodSriMappingBackfillService>();
        services.AddScoped<CashRegisterAccountingAccountBackfillService>();
        services.AddScoped<ICompanyBootstrapStep, CajaBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep, CashMovementReasonsBootstrapStep>();
        services.AddScoped<AccountingBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep>(sp =>
            sp.GetRequiredService<AccountingBootstrapStep>()
        );
        services.AddScoped<ExpensesCatalogBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep>(sp =>
            sp.GetRequiredService<ExpensesCatalogBootstrapStep>()
        );
        services.AddScoped<DocumentFlowPolicyBootstrapStep>();
        services.AddScoped<ICompanyBootstrapStep>(sp =>
            sp.GetRequiredService<DocumentFlowPolicyBootstrapStep>()
        );
        services.AddScoped<ICompanyBootstrapStep, AccessBootstrapStep>();

        // ── Global bootstrap (una sola vez por instalación, cada arranque) ─────
        services.AddScoped<ERP.Infrastructure.Persistence.Navigation.NavigationSyncService>();
        services.AddScoped<
            ERP.Infrastructure.Seeding.Global.IGlobalBootstrapOrchestrator,
            ERP.Infrastructure.Seeding.Global.GlobalBootstrapOrchestrator
        >();
        services.AddScoped<ERP.Infrastructure.Seeding.E2E.E2ESeedService>();
        services.AddScoped<ERP.Infrastructure.Seeding.ExpensesCatalogBackfillService>();
        services.AddScoped<ERP.Infrastructure.Seeding.DocumentFlowPolicyBackfillService>();
        services.AddScoped<
            ERP.Infrastructure.Seeding.Global.IGlobalBootstrapStep,
            ERP.Infrastructure.Seeding.Global.Steps.NavigationBootstrapStep
        >();
        services.AddScoped<
            ERP.Infrastructure.Seeding.Global.IGlobalBootstrapStep,
            ERP.Infrastructure.Seeding.Global.Steps.InstallDataBootstrapStep
        >();
        services.AddScoped<IEstablishmentRepository, EstablishmentRepository>();
        services.AddScoped<IEmissionPointRepository, EmissionPointRepository>();
        services.AddScoped<
            IPhysicalDocumentAuthorizationRepository,
            PhysicalDocumentAuthorizationRepository
        >();

        // ── Inventory BC ──────────────────────────────────────────────────────
        services.AddScoped<ERP.Domain.Modules.Inventory.Interfaces.ILotRepository, LotRepository>();
        services.AddScoped<
            ERP.Domain.Modules.Inventory.Interfaces.ISerialRepository,
            SerialRepository
        >();

        // ── SRI validation ───────────────────────────────────────────────────
        services.AddScoped<
            ERP.Application.Common.IIdentificationUsageValidator,
            ERP.Infrastructure.Services.IdentificationUsageValidator
        >();

        // ── Communications BC ───────────────────────────────────────────────
        services.AddScoped<ICommunicationOutboxRepository, CommunicationOutboxRepository>();
        services.AddScoped<ICommunicationTemplateRepository, CommunicationTemplateRepository>();
        services.AddScoped<ICommunicationSettingsResolver, CommunicationSettingsResolver>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<CommunicationOutboxDeliveryStore>();
        services.AddScoped<ICommunicationOutboxProcessor, CommunicationOutboxProcessor>();
        services.AddScoped<
            ERP.Application.Modules.Communications.ElectronicDocuments.IElectronicDocumentCommunicationReconciliationQuery,
            ElectronicDocumentCommunicationReconciliationQuery
        >();
        services.AddScoped<
            IElectronicDocumentCommunicationReconciler,
            ElectronicDocumentCommunicationReconciler
        >();
        // ── Configuration BC ──────────────────────────────────────────────────
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.ISriSettingsRepository,
            SriSettingsRepository
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.ISystemProviderSettingsRepository,
            ERP.Infrastructure.Persistence.Repositories.SystemProviderSettingsRepository
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.IOrgSettingsRepository,
            ERP.Infrastructure.Persistence.Repositories.Configuration.OrgSettingsRepository
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.IOrgConfigResolver,
            OrgConfigResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.ISalesFiscalPolicyResolver,
            ERP.Infrastructure.Services.SalesFiscalPolicyResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Company.Interfaces.ICompanyBrandingResolver,
            ERP.Infrastructure.Services.CompanyBrandingResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.IInvoiceDefaultsResolver,
            ERP.Infrastructure.Services.InvoiceDefaultsResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Sales.Interfaces.IInvoiceDefaultsCatalogValidator,
            ERP.Infrastructure.Services.InvoiceDefaultsCatalogValidator
        >();
        services.AddScoped<
            ERP.Domain.Modules.Pricing.Interfaces.IPriceListDefaultAssigner,
            ERP.Infrastructure.Services.PriceListDefaultAssigner
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver,
            ERP.Infrastructure.Services.OperationalPreferencesResolver
        >();
        services.AddScoped<
            ERP.Domain.Modules.Items.Interfaces.ICatalogConfigurationResolver,
            ERP.Infrastructure.Services.CatalogConfigurationResolver
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.IConfigurationChangeLogger,
            ERP.Infrastructure.Services.ConfigurationChangeLogger
        >();
        services.AddScoped<
            ERP.Domain.Configuration.Interfaces.IConfigurationChangeLogQueryRepository,
            ERP.Infrastructure.Persistence.Repositories.Configuration.ConfigurationChangeLogQueryRepository
        >();
        services.AddScoped<
            ERP.Domain.Modules.Company.Interfaces.ICompanyOperationalReadinessResolver,
            ERP.Infrastructure.Services.CompanyOperationalReadinessResolver
        >();

        // ── Setup BC ──────────────────────────────────────────────────────────
        services.AddScoped<ISystemSetupRepository, SystemSetupRepository>();
        services.AddScoped<
            ERP.Application.Setup.IFirstRunSetupService,
            ERP.Infrastructure.Setup.FirstRunSetupService
        >();

        // Event-driven foundation — outbox processor
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();

        return services;
    }
}
