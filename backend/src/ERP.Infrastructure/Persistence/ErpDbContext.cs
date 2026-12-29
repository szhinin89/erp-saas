using ERP.Application.Common;
using ERP.Domain.Access.Entities;
using ERP.Domain.Audit.Entities;
using ERP.Domain.Auth.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Geography.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Communications.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.DocTypes.Entities;
using ERP.Domain.Modules.ElectronicDocuments.Entities;
using ERP.Domain.Modules.Expenses.Entities;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Media.Entities;
using ERP.Domain.Modules.Menu.Entities;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.PurchaseReception.Entities;
using ERP.Domain.Modules.Ride.Entities;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.SriCatalogs.Entities;
using ERP.Domain.Navigation.Entities;
using ERP.Domain.Setup;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence.Outbox;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence;

public class ErpDbContext : DbContext
{
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _currentCompany;
    private readonly IPublisher _publisher;

    // Identidad por referencia de toda entidad que ChangeTracker haya empezado a
    // rastrear a partir de un resultado de query en ESTE DbContext. Alimenta a
    // NewChildEntityTrackingInterceptor: una entidad que nunca pasó por aquí no
    // tiene snapshot real de BD en este contexto, lo cual es condición necesaria
    // (no suficiente por sí sola) para tratarla como recién creada. Ver
    // AI-RULES — invariante "no Attach/Update de entidades detached con ID real"
    // (gate: NewChildEntityTrackingArchitectureTests).
    private readonly HashSet<object> _queryTrackedEntities = new(
        ReferenceEqualityComparer.Instance
    );

    public ErpDbContext(
        DbContextOptions<ErpDbContext> options,
        ICurrentTenant currentTenant,
        IPublisher publisher,
        ICurrentCompany currentCompany
    )
        : base(options)
    {
        _currentTenant = currentTenant;
        _currentCompany = currentCompany;
        _publisher = publisher;

        ChangeTracker.Tracked += (_, e) =>
        {
            if (e.FromQuery)
                _queryTrackedEntities.Add(e.Entry.Entity);
        };
    }

    internal bool WasTrackedFromQuery(object entity) => _queryTrackedEntities.Contains(entity);

    /// <summary>
    /// COMPRAS-METODO-ZH-01A2 — true when the last failed <see cref="SaveChangesAsync(bool, CancellationToken)"/>
    /// failed before publishing its domain events: the change tracker is then exactly as before the
    /// call (events still on their aggregates, no outbox rows of that attempt), so the same unit of
    /// work can be saved again. After publishing, handler effects and accepted changes of a
    /// rolled-back transaction make the tracker unsafe to retry.
    /// </summary>
    internal bool LastSaveFailureIsRetryable { get; private set; } = true;

    internal Guid FilterTenantId => _currentTenant.TenantId;
    internal Guid FilterCompanyId => _currentCompany.CompanyId;
    internal bool FilterHasCompanyContext => _currentCompany.HasCompanyContext;

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess, CancellationToken.None)
            .GetAwaiter()
            .GetResult();

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(true, cancellationToken);

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        LastSaveFailureIsRetryable = true;
        EnsureCustomerAdvanceHistoryIsPreserved();
        var entitiesWithEvents = ChangeTracker
            .Entries<IHasDomainEvents>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var domainEvents = entitiesWithEvents.SelectMany(e => e.DomainEvents).ToList();

        var outboxMessages = new List<OutboxMessage>(domainEvents.Count);
        foreach (var @event in domainEvents)
        {
            var metadataJson = OutboxMetadataFactory.Build(@event);
            outboxMessages.Add(OutboxMessage.From(@event, metadataJson));
        }
        var published = false;

        // Ambas escrituras (estado inicial + side-effects de domain event handlers
        // publicados in-process) deben ser atómicas: si la segunda falla, la
        // primera no puede quedar comprometida. Si ya existe una transacción
        // ambiente (p. ej. IUnitOfWork del caller), la reutilizamos y dejamos
        // el commit/rollback en manos del dueño de esa transacción.
        var ownsTransaction = Database.CurrentTransaction is null;
        var tx = ownsTransaction ? await Database.BeginTransactionAsync(cancellationToken) : null;

        // La corrección de entidades hijas mal clasificadas (Modified en lugar de
        // Added tras ser descubiertas por fixup de navegación) vive en
        // NewChildEntityTrackingInterceptor — se dispara automáticamente en cada
        // base.SaveChangesAsync() vía SavingChanges/SavingChangesAsync, sin
        // necesidad de invocación manual aquí. Ver ADR correspondiente.
        try
        {
            OutboxMessages.AddRange(outboxMessages);
            int result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

            // Events leave their aggregates only once the state and its outbox rows are written:
            // a failure before this point keeps them for a retry (never lost, never re-queued).
            foreach (var entity in entitiesWithEvents)
                entity.ClearDomainEvents();
            published = true;

            foreach (var @event in domainEvents)
                await _publisher.Publish((INotification)@event, cancellationToken);

            EnsureCustomerAdvanceHistoryIsPreserved();
            if (ChangeTracker.HasChanges())
                result += await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

            if (ownsTransaction)
                await tx!.CommitAsync(cancellationToken);

            return result;
        }
        catch
        {
            if (ownsTransaction)
                await tx!.RollbackAsync(cancellationToken);
            if (!published)
            {
                // Nothing was accepted by EF: dropping this attempt's outbox rows restores the unit
                // of work, so a retry re-queues and publishes each event exactly once.
                foreach (var message in outboxMessages)
                    Entry(message).State = EntityState.Detached;
            }
            LastSaveFailureIsRetryable = !published;
            throw;
        }
        finally
        {
            if (ownsTransaction)
                await tx!.DisposeAsync();
        }
    }

    /// <summary>
    /// CUSTOMER-ADVANCES-V1 (ADR-052, CA-INV-02) — el historial financiero de un anticipo no se
    /// borra ni se reescribe a través del contexto: rechaza antes de escribir cualquier baja (directa
    /// o por sacar un movimiento de la colección), cambiar un vínculo de caja ya fijado y modificar
    /// su auditoría. No cubre SQL directo ni <c>ExecuteDelete</c>/<c>ExecuteUpdate</c>.
    /// </summary>
    private void EnsureCustomerAdvanceHistoryIsPreserved()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (
                entry.Entity
                is not (
                    CustomerAdvance
                    or CustomerAdvanceMovement
                    or CustomerAdvanceRefundTransaction
                    or CustomerAdvanceAudit
                )
            )
                continue;

            var rewritten =
                entry.State == EntityState.Modified
                && entry.Entity is not CustomerAdvance
                && entry.Properties.Any(p =>
                    p.IsModified
                    && !Equals(p.OriginalValue, p.CurrentValue)
                    // Único cambio legítimo posterior al alta: fijar el vínculo de caja (era null).
                    && (entry.Entity is CustomerAdvanceAudit || p.OriginalValue is not null)
                );
            if (entry.State == EntityState.Deleted || rewritten)
                throw new InvalidOperationException(
                    $"Invariante violada: el historial de anticipos de clientes es inmutable ({entry.Entity.GetType().Name})."
                );
        }
    }

    // ── Items catalogs ────────────────────────────────────────────────────
    public DbSet<Brand> Brands => Set<Brand>();

    // ── Auth ──────────────────────────────────────────────────────────────
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<IdentityUser> IdentityUsers => Set<IdentityUser>();
    public DbSet<GlobalUserRole> GlobalUserRoles => Set<GlobalUserRole>();
    public DbSet<CompanyUserMembership> CompanyUserMemberships => Set<CompanyUserMembership>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<CompanyUserBranch> CompanyUserBranches => Set<CompanyUserBranch>();
    public DbSet<CompanyUserPreferences> CompanyUserPreferences => Set<CompanyUserPreferences>();

    // ── Access / RBAC ─────────────────────────────────────────────────────
    public DbSet<AccessProfile> AccessProfiles => Set<AccessProfile>();
    public DbSet<AccessProfilePermission> AccessProfilePermissions =>
        Set<AccessProfilePermission>();

    // ── Tenants ───────────────────────────────────────────────────────────
    public DbSet<Tenant> Tenants => Set<Tenant>();

    // ── Geography ─────────────────────────────────────────────────────────
    public DbSet<GeoProvince> GeoProvinces => Set<GeoProvince>();
    public DbSet<GeoCanton> GeoCantons => Set<GeoCanton>();
    public DbSet<GeoParish> GeoParishes => Set<GeoParish>();

    // ── Branches / Warehouses ─────────────────────────────────────────────
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    // ── Audit ─────────────────────────────────────────────────────────────
    public DbSet<UserActivity> UserActivities => Set<UserActivity>();

    // ── MasterData BC ─────────────────────────────────────────────────────
    public DbSet<BusinessPartner> BusinessPartners => Set<BusinessPartner>();
    public DbSet<BusinessPartnerRole> BusinessPartnerRoles => Set<BusinessPartnerRole>();
    public DbSet<CompanyBpSalesSettings> CompanyBpSalesSettings => Set<CompanyBpSalesSettings>();
    public DbSet<CompanyBpPurchaseSettings> CompanyBpPurchaseSettings =>
        Set<CompanyBpPurchaseSettings>();
    public DbSet<SupplierRetentionDefault> SupplierRetentionDefaults =>
        Set<SupplierRetentionDefault>();
    public DbSet<SupplierExpenseSubcategory> SupplierExpenseSubcategories =>
        Set<SupplierExpenseSubcategory>();
    public DbSet<SupplierExpenseSubcategoryAudit> SupplierExpenseSubcategoryAudits =>
        Set<SupplierExpenseSubcategoryAudit>();
    public DbSet<BusinessPartnerLocation> BusinessPartnerLocations =>
        Set<BusinessPartnerLocation>();
    public DbSet<BusinessPartnerContact> BusinessPartnerContacts => Set<BusinessPartnerContact>();
    public DbSet<PaymentTerm> PaymentTerms => Set<PaymentTerm>();
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<LegalEntityTypeCatalog> LegalEntityTypeCatalog => Set<LegalEntityTypeCatalog>();

    // ── MasterData BC — catálogos de clasificación BusinessPartner (CLASS-BP-CATALOGS-01) ──
    public DbSet<CustomerCategory> CustomerCategories => Set<CustomerCategory>();
    public DbSet<CustomerSegment> CustomerSegments => Set<CustomerSegment>();
    public DbSet<CustomerCreditRating> CustomerCreditRatings => Set<CustomerCreditRating>();
    public DbSet<LoyaltyTier> LoyaltyTiers => Set<LoyaltyTier>();
    public DbSet<CustomerInvoiceFormat> CustomerInvoiceFormats => Set<CustomerInvoiceFormat>();
    public DbSet<CustomerClassification> CustomerClassifications => Set<CustomerClassification>();

    // ── Navigation / UI ───────────────────────────────────────────────────
    public DbSet<UiNavGroup> UiNavGroups => Set<UiNavGroup>();
    public DbSet<UiNavItem> UiNavItems => Set<UiNavItem>();
    public DbSet<TenantCustomMenu> TenantCustomMenus => Set<TenantCustomMenu>();
    public DbSet<AppFeature> AppFeatures => Set<AppFeature>();

    // ── Configuration ─────────────────────────────────────────────────────
    public DbSet<ConfigGlobal> ConfigGlobals => Set<ConfigGlobal>();
    public DbSet<ConfigModule> ConfigModules => Set<ConfigModule>();
    public DbSet<ConfigFeature> ConfigFeatures => Set<ConfigFeature>();
    public DbSet<OrgSetting> OrgSettings => Set<OrgSetting>();
    public DbSet<ConfigurationChangeLog> ConfigurationChangeLogs => Set<ConfigurationChangeLog>();
    public DbSet<CompanyPrecisionPolicy> CompanyPrecisionPolicies => Set<CompanyPrecisionPolicy>();

    // ── Communications BC ───────────────────────────────────────────────
    public DbSet<CommunicationOutbox> CommunicationOutbox => Set<CommunicationOutbox>();
    public DbSet<CommunicationOutboxAttachment> CommunicationOutboxAttachments =>
        Set<CommunicationOutboxAttachment>();
    public DbSet<CommunicationTemplate> CommunicationTemplates => Set<CommunicationTemplate>();
    public DbSet<CommunicationDeliveryAttempt> CommunicationDeliveryAttempts =>
        Set<CommunicationDeliveryAttempt>();

    // ── DocTypes (internal document/process SSOT + workflow policy) ──────
    public DbSet<DocType> DocTypes => Set<DocType>();
    public DbSet<DocTypeSriMap> DocTypeSriMaps => Set<DocTypeSriMap>();
    public DbSet<DocumentFlowPolicy> DocumentFlowPolicies => Set<DocumentFlowPolicy>();

    // ── SRI Catalogs (global reference data) ─────────────────────────────
    public DbSet<SriEmissionType> SriEmissionTypes => Set<SriEmissionType>();
    public DbSet<SriDocType> SriDocTypes => Set<SriDocType>();
    public DbSet<SriIdType> SriIdTypes => Set<SriIdType>();
    public DbSet<SriIdTypeUsage> SriIdTypeUsages => Set<SriIdTypeUsage>();
    public DbSet<SriVatRate> SriVatRates => Set<SriVatRate>();
    public DbSet<SriIceRate> SriIceRates => Set<SriIceRate>();
    public DbSet<SriIrbpnrRate> SriIrbpnrRates => Set<SriIrbpnrRate>();
    public DbSet<SriRetentionCode> SriRetentionCodes => Set<SriRetentionCode>();
    public DbSet<SriRetentionCodeVersion> SriRetentionCodeVersions =>
        Set<SriRetentionCodeVersion>();
    public DbSet<SriNormativeSource> SriNormativeSources => Set<SriNormativeSource>();
    public DbSet<SriPaymentMethod> SriPaymentMethods => Set<SriPaymentMethod>();
    public DbSet<SriTaxRegime> SriTaxRegimes => Set<SriTaxRegime>();
    public DbSet<SriTaxRegimePhysicalDocType> SriTaxRegimePhysicalDocTypes =>
        Set<SriTaxRegimePhysicalDocType>();
    public DbSet<SriTaxSupport> SriTaxSupports => Set<SriTaxSupport>();
    public DbSet<SriUom> SriUoms => Set<SriUom>();
    public DbSet<SriErrorCode> SriErrorCodes => Set<SriErrorCode>();
    public DbSet<SriCountry> SriCountries => Set<SriCountry>();
    public DbSet<SriSupplierType> SriSupplierTypes => Set<SriSupplierType>();

    // ── Company setup ─────────────────────────────────────────────────────
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Establishment> Establishments => Set<Establishment>();
    public DbSet<EmissionPoint> EmissionPoints => Set<EmissionPoint>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<PhysicalDocumentAuthorization> PhysicalDocumentAuthorizations =>
        Set<PhysicalDocumentAuthorization>();
    public DbSet<ERP.Domain.Modules.Company.Entities.CompanySpecialTaxResponsibility> CompanySpecialTaxResponsibilities =>
        Set<ERP.Domain.Modules.Company.Entities.CompanySpecialTaxResponsibility>();

    // ── Carga Inicial (INITIAL-LOAD-ARCH-01) ────────────────────────────────
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.ImportBatch> ImportBatches =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.ImportBatch>();
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchFile> ImportBatchFiles =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchFile>();
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchRow> ImportBatchRows =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchRow>();
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchIssue> ImportBatchIssues =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.ImportBatchIssue>();
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.OpeningBalancePosting> OpeningBalancePostings =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.OpeningBalancePosting>();
    public DbSet<ERP.Domain.Modules.InitialLoad.Entities.OpeningJournalEntryPosting> OpeningJournalEntryPostings =>
        Set<ERP.Domain.Modules.InitialLoad.Entities.OpeningJournalEntryPosting>();

    // ── Items BC (canonical catalog) ──────────────────────────────────────
    public DbSet<ItemCategoryNode> ItemCategoryNodes => Set<ItemCategoryNode>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemVariant> ItemVariants => Set<ItemVariant>();
    public DbSet<ItemVariantAttribute> ItemVariantAttributes => Set<ItemVariantAttribute>();
    public DbSet<ItemVariantBarcode> ItemVariantBarcodes => Set<ItemVariantBarcode>();
    public DbSet<ItemImage> ItemImages => Set<ItemImage>();
    public DbSet<ItemUnitConversion> ItemUnitConversions => Set<ItemUnitConversion>();
    public DbSet<ItemSubstitute> ItemSubstitutes => Set<ItemSubstitute>();
    public DbSet<ItemPackagingLevel> ItemPackagingLevels => Set<ItemPackagingLevel>();
    public DbSet<AttributeGroup> AttributeGroups => Set<AttributeGroup>();
    public DbSet<AttributeDefinition> AttributeDefinitions => Set<AttributeDefinition>();
    public DbSet<ItemTypeDefinition> ItemTypes => Set<ItemTypeDefinition>();
    public DbSet<BarcodeTypeDefinition> BarcodeTypes => Set<BarcodeTypeDefinition>();
    public DbSet<ItemMarginStatusDefinition> ItemMarginStatuses =>
        Set<ItemMarginStatusDefinition>();
    public DbSet<ItemAudit> ItemAudits => Set<ItemAudit>();
    public DbSet<ERP.Domain.Modules.Items.Entities.ItemSpecialTaxConfiguration> ItemSpecialTaxConfigurations =>
        Set<ERP.Domain.Modules.Items.Entities.ItemSpecialTaxConfiguration>();

    // ── Employees BC (EMP-E2: base técnica no operativa) ──────────────────
    public DbSet<ERP.Domain.Modules.Employees.Entities.Employee> Employees =>
        Set<ERP.Domain.Modules.Employees.Entities.Employee>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.EmployeeEmploymentPeriod> EmployeeEmploymentPeriods =>
        Set<ERP.Domain.Modules.Employees.Entities.EmployeeEmploymentPeriod>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.EmployeeBranchAssignment> EmployeeBranchAssignments =>
        Set<ERP.Domain.Modules.Employees.Entities.EmployeeBranchAssignment>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.JobPosition> EmployeeJobPositions =>
        Set<ERP.Domain.Modules.Employees.Entities.JobPosition>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.Profession> EmployeeProfessions =>
        Set<ERP.Domain.Modules.Employees.Entities.Profession>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.Specialty> EmployeeSpecialties =>
        Set<ERP.Domain.Modules.Employees.Entities.Specialty>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.EmployeeSpecialty> EmployeeSpecialtyLinks =>
        Set<ERP.Domain.Modules.Employees.Entities.EmployeeSpecialty>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.EmployeeAudit> EmployeeAudits =>
        Set<ERP.Domain.Modules.Employees.Entities.EmployeeAudit>();
    public DbSet<ERP.Domain.Modules.Employees.Entities.EmployeeCatalogAudit> EmployeeCatalogAudits =>
        Set<ERP.Domain.Modules.Employees.Entities.EmployeeCatalogAudit>();

    // ── Pricing BC ────────────────────────────────────────────────────────
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<PriceListCustomer> PriceListCustomers => Set<PriceListCustomer>();
    public DbSet<PresentationPrice> PresentationPrices => Set<PresentationPrice>();
    public DbSet<PricingRuleAudit> PricingRuleAudits => Set<PricingRuleAudit>();
    public DbSet<PriceListItemAudit> PriceListItemAudits => Set<PriceListItemAudit>();
    public DbSet<PriceListAudit> PriceListAudits => Set<PriceListAudit>();
    public DbSet<PresentationPriceAudit> PresentationPriceAudits => Set<PresentationPriceAudit>();

    // ── Accounting BC (ADR-026 — fundamentos + Posting Engine, partida doble sin JournalFactory/JournalValidator reales) ─
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<AccountingPeriodAudit> AccountingPeriodAudits => Set<AccountingPeriodAudit>();
    public DbSet<ManualJournalAttempt> ManualJournalAttempts => Set<ManualJournalAttempt>();
    public DbSet<JournalEntryAudit> JournalEntryAudits => Set<JournalEntryAudit>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalEntryLine> JournalEntryLines => Set<JournalEntryLine>();
    public DbSet<JournalEntrySequence> JournalEntrySequences => Set<JournalEntrySequence>();
    public DbSet<PostingRule> PostingRules => Set<PostingRule>();
    public DbSet<PostingRuleLine> PostingRuleLines => Set<PostingRuleLine>();

    // ACCOUNTING-CONTINUITY-01 — política operativa por Company y obligación contable durable.
    public DbSet<AccountingOperationalPolicy> AccountingOperationalPolicies =>
        Set<AccountingOperationalPolicy>();
    public DbSet<AccountingPosting> AccountingPostings => Set<AccountingPosting>();
    public DbSet<AccountingPostingAttempt> AccountingPostingAttempts =>
        Set<AccountingPostingAttempt>();

    // ── ElectronicDocuments BC (núcleo — sin SOAP/SRI, ver Fases 1-7) ──────
    public DbSet<ElectronicDocument> ElectronicDocuments => Set<ElectronicDocument>();
    public DbSet<ElectronicDocumentAudit> ElectronicDocumentAudits =>
        Set<ElectronicDocumentAudit>();
    public DbSet<ElectronicDocumentSriMessage> ElectronicDocumentSriMessages =>
        Set<ElectronicDocumentSriMessage>();
    public DbSet<ElectronicDocumentTransmissionAttempt> ElectronicDocumentTransmissionAttempts =>
        Set<ElectronicDocumentTransmissionAttempt>();

    // ── Ride BC (walking skeleton — ver Fase 4 del plan de implementación, ADR-025) ────────
    public DbSet<RidePdfDocument> RidePdfDocuments => Set<RidePdfDocument>();

    // ── Purchases BC ───────────────────────────────────────────────────────
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceDetail> PurchaseInvoiceDetails => Set<PurchaseInvoiceDetail>();
    public DbSet<PurchasePaymentSchedule> PurchasePaymentSchedules =>
        Set<PurchasePaymentSchedule>();
    public DbSet<PurchaseInvoiceTaxSummary> PurchaseInvoiceTaxSummaries =>
        Set<PurchaseInvoiceTaxSummary>();
    public DbSet<PurchaseCommunication> PurchaseCommunications => Set<PurchaseCommunication>();
    public DbSet<PurchaseInvoiceAudit> PurchaseInvoiceAudits => Set<PurchaseInvoiceAudit>();
    public DbSet<PurchaseLinePvpAudit> PurchaseLinePvpAudits => Set<PurchaseLinePvpAudit>();
    public DbSet<PurchaseReceptionDocument> PurchaseReceptionDocuments =>
        Set<PurchaseReceptionDocument>();
    public DbSet<PurchaseReceptionLine> PurchaseReceptionLines => Set<PurchaseReceptionLine>();

    // ── P0-02: PurchaseReturn + SupplierCredit ──────────────────────────────
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnDetail> PurchaseReturnDetails => Set<PurchaseReturnDetail>();
    public DbSet<PurchaseReturnAudit> PurchaseReturnAudits => Set<PurchaseReturnAudit>();
    public DbSet<PurchaseReturnSequence> PurchaseReturnSequences => Set<PurchaseReturnSequence>();
    public DbSet<SupplierCredit> SupplierCredits => Set<SupplierCredit>();
    public DbSet<SupplierCreditMovement> SupplierCreditMovements => Set<SupplierCreditMovement>();
    public DbSet<SupplierCreditAudit> SupplierCreditAudits => Set<SupplierCreditAudit>();
    public DbSet<SupplierCreditRefundTransaction> SupplierCreditRefundTransactions =>
        Set<SupplierCreditRefundTransaction>();

    // CUSTOMER-ADVANCES-V1 (ADR-052)
    public DbSet<CustomerAdvance> CustomerAdvances => Set<CustomerAdvance>();
    public DbSet<CustomerAdvanceMovement> CustomerAdvanceMovements =>
        Set<CustomerAdvanceMovement>();
    public DbSet<CustomerAdvanceRefundTransaction> CustomerAdvanceRefundTransactions =>
        Set<CustomerAdvanceRefundTransaction>();
    public DbSet<CustomerAdvanceAudit> CustomerAdvanceAudits => Set<CustomerAdvanceAudit>();

    // TREASURY-BANK-ACCOUNTS-01
    public DbSet<CompanyBankAccount> CompanyBankAccounts => Set<CompanyBankAccount>();

    // ── FLOW-READY-02C: PurchaseCreditNote (descuento/promoción) ────────────
    public DbSet<PurchaseCreditNote> PurchaseCreditNotes => Set<PurchaseCreditNote>();
    public DbSet<PurchaseCreditNoteDetail> PurchaseCreditNoteDetails =>
        Set<PurchaseCreditNoteDetail>();
    public DbSet<PurchaseCreditNoteTaxSummary> PurchaseCreditNoteTaxSummaries =>
        Set<PurchaseCreditNoteTaxSummary>();

    // ── Expenses BC ────────────────────────────────────────────────────────
    public DbSet<ExpenseCategoryNode> ExpenseCategoryNodes => Set<ExpenseCategoryNode>();
    public DbSet<ExpenseDocument> ExpenseDocuments => Set<ExpenseDocument>();
    public DbSet<ExpenseLine> ExpenseLines => Set<ExpenseLine>();
    public DbSet<ExpensePaymentSchedule> ExpensePaymentSchedules => Set<ExpensePaymentSchedule>();

    // ── Retentions BC (RETENTIONS-PERSISTENCE-01B — transversal, ver
    //    docs/specifications/retentions-module-design.md) ─────────────────────
    public DbSet<ERP.Domain.Modules.Retentions.Entities.RetentionDocument> RetentionDocuments =>
        Set<ERP.Domain.Modules.Retentions.Entities.RetentionDocument>();
    public DbSet<ERP.Domain.Modules.Retentions.Entities.RetentionDocumentLine> RetentionDocumentLines =>
        Set<ERP.Domain.Modules.Retentions.Entities.RetentionDocumentLine>();
    public DbSet<ERP.Domain.Modules.Retentions.Entities.RetentionAnnulmentRequest> RetentionAnnulmentRequests =>
        Set<ERP.Domain.Modules.Retentions.Entities.RetentionAnnulmentRequest>();
    public DbSet<ERP.Domain.Modules.Retentions.Entities.RetentionAnnulmentRequestAudit> RetentionAnnulmentRequestAudits =>
        Set<ERP.Domain.Modules.Retentions.Entities.RetentionAnnulmentRequestAudit>();

    // ── Payables BC (PAYABLES-GENERIC-FOUNDATION-09) ────────────────────────
    public DbSet<AccountsPayable> AccountsPayables => Set<AccountsPayable>();
    public DbSet<AccountsPayableInstallment> AccountsPayableInstallments =>
        Set<AccountsPayableInstallment>();

    // ── SupplierPayment (SUPPLIER-PAYMENTS-FOUNDATION-15B) ──────────────────
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<SupplierPaymentMethodLine> SupplierPaymentMethodLines =>
        Set<SupplierPaymentMethodLine>();
    public DbSet<SupplierPaymentApplicationLine> SupplierPaymentApplicationLines =>
        Set<SupplierPaymentApplicationLine>();
    public DbSet<SupplierPaymentAllocationLine> SupplierPaymentAllocationLines =>
        Set<SupplierPaymentAllocationLine>();
    public DbSet<SupplierPaymentSequence> SupplierPaymentSequences =>
        Set<SupplierPaymentSequence>();

    // ── Sales BC ──────────────────────────────────────────────────────────
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceDetail> SalesInvoiceDetails => Set<SalesInvoiceDetail>();
    public DbSet<ERP.Domain.Modules.Sales.Entities.SalesInvoiceDetailTax> SalesInvoiceDetailTaxes =>
        Set<ERP.Domain.Modules.Sales.Entities.SalesInvoiceDetailTax>();
    public DbSet<SalesInvoicePayment> SalesInvoicePayments => Set<SalesInvoicePayment>();
    public DbSet<SalesInvoiceAdvanceApplication> SalesInvoiceAdvanceApplications =>
        Set<SalesInvoiceAdvanceApplication>();
    public DbSet<ERP.Domain.Modules.Sales.Entities.SalesPaymentSchedule> SalesPaymentSchedules =>
        Set<ERP.Domain.Modules.Sales.Entities.SalesPaymentSchedule>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    // SALES-TRANSFER-ACCOUNTING-CASH-VS-BANK-01
    public DbSet<ERP.Domain.Modules.Sales.Entities.PaymentMethodAccount> PaymentMethodAccounts =>
        Set<ERP.Domain.Modules.Sales.Entities.PaymentMethodAccount>();
    public DbSet<SalesReceivable> SalesReceivables => Set<SalesReceivable>();
    public DbSet<SalesReceivableInstallment> SalesReceivableInstallments =>
        Set<SalesReceivableInstallment>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnDetail> SalesReturnDetails => Set<SalesReturnDetail>();
    public DbSet<SalesReturnRefundAllocation> SalesReturnRefundAllocations =>
        Set<SalesReturnRefundAllocation>();
    public DbSet<SalesReturnAudit> SalesReturnAudits => Set<SalesReturnAudit>();

    // PEDIDOS-VENTA-V1 F1 — Orden de Pedido
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<SalesOrderLineTax> SalesOrderLineTaxes => Set<SalesOrderLineTax>();
    public DbSet<SalesOrderAudit> SalesOrderAudits => Set<SalesOrderAudit>();
    public DbSet<SalesOrderSequence> SalesOrderSequences => Set<SalesOrderSequence>();
    public DbSet<SalesOrderInvoiceLink> SalesOrderInvoiceLinks => Set<SalesOrderInvoiceLink>();

    // ── Finance BC ─────────────────────────────────────────────────────────
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentApplicationLine> PaymentApplicationLines => Set<PaymentApplicationLine>();

    // ── Inventory (lots / serials / stock) ───────────────────────────────
    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<SerialNumber> SerialNumbers => Set<SerialNumber>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<CurrentStock> CurrentStocks => Set<CurrentStock>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentLine> StockAdjustmentLines => Set<StockAdjustmentLine>();
    public DbSet<InventoryAdjustmentReason> InventoryAdjustmentReasons =>
        Set<InventoryAdjustmentReason>();
    public DbSet<InventoryAdjustmentReasonAccount> InventoryAdjustmentReasonAccounts =>
        Set<InventoryAdjustmentReasonAccount>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();

    // ── Media ──────────────────────────────────────────────────────────────
    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    // ── Configuration ─────────────────────────────────────────────────────
    public DbSet<SriSettings> SriSettings => Set<SriSettings>();
    public DbSet<SystemProviderSettings> SystemProviderSettings => Set<SystemProviderSettings>();

    // ── Setup (first-run gate) ────────────────────────────────────────────
    public DbSet<SystemSetupState> SystemSetupStates => Set<SystemSetupState>();

    // ZH-PLATFORM-F3 — proyección local de derechos comerciales y marca de modalidad.
    public DbSet<ERP.Domain.CommercialEntitlements.TenantEntitlementProjection> TenantEntitlementProjections =>
        Set<ERP.Domain.CommercialEntitlements.TenantEntitlementProjection>();
    public DbSet<ERP.Domain.CommercialEntitlements.TenantEntitlementProjectionChange> TenantEntitlementProjectionChanges =>
        Set<ERP.Domain.CommercialEntitlements.TenantEntitlementProjectionChange>();
    public DbSet<ERP.Domain.CommercialEntitlements.DeploymentModeState> DeploymentModeStates =>
        Set<ERP.Domain.CommercialEntitlements.DeploymentModeState>();
    public DbSet<ERP.Domain.Provisioning.TenantProvisioning> TenantProvisionings =>
        Set<ERP.Domain.Provisioning.TenantProvisioning>();
    // ZH-PLATFORM-F5-B2 — correlación obligación externa ↔ factura (empresa facturadora de ZH).
    public DbSet<ERP.Domain.FinancialIntegration.FinancialInvoiceCorrelation> FinancialInvoiceCorrelations =>
        Set<ERP.Domain.FinancialIntegration.FinancialInvoiceCorrelation>();
    // ZH-PLATFORM-F5-C — correlación operación externa de cobro ↔ intención del motor de Finanzas.
    public DbSet<ERP.Domain.FinancialIntegration.FinancialCollectionCorrelation> FinancialCollectionCorrelations =>
        Set<ERP.Domain.FinancialIntegration.FinancialCollectionCorrelation>();
    public DbSet<ERP.Domain.Provisioning.TenantProvisioningInvitation> TenantProvisioningInvitations =>
        Set<ERP.Domain.Provisioning.TenantProvisioningInvitation>();
    public DbSet<ERP.Domain.Provisioning.TenantProvisioningEvent> TenantProvisioningEvents =>
        Set<ERP.Domain.Provisioning.TenantProvisioningEvent>();

    // ── Outbox (event-driven foundation) ─────────────────────────────────
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    // ── Caja (Cash Management) ──────────────────────────────────────────
    public DbSet<CashRegister> CashRegisters => Set<CashRegister>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<CashFundingRequest> CashFundingRequests => Set<CashFundingRequest>();
    public DbSet<CashClosingCount> CashClosingCounts => Set<CashClosingCount>();
    public DbSet<CashMovementReason> CashMovementReasons => Set<CashMovementReason>();

    private Guid CurrentTenantId => FilterTenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ACCOUNTING-07: exclusión "sin períodos solapados por Company" (uuid = + daterange &&).
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ErpDbContext).Assembly);
        EnterpriseQueryFilterConfigurator.Apply(modelBuilder, this);
        modelBuilder.Entity<ERP.Domain.Modules.Purchases.Entities.PurchaseCostDistribution>()
            .HasQueryFilter(d => d.TenantId == FilterTenantId && FilterTenantId != Guid.Empty
                && PurchaseInvoices.Any(i => i.Id == d.InvoiceId));
        modelBuilder.Entity<ERP.Domain.Modules.Purchases.Entities.PurchaseCostDistributionAllocation>()
            .HasQueryFilter(a => a.TenantId == FilterTenantId && FilterTenantId != Guid.Empty
                && PurchaseInvoices.Any(i => i.Id == a.InvoiceId));
        modelBuilder.Entity<ItemVariant>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemVariantBarcode>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemImage>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemUnitConversion>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemPackagingLevel>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemSupplierCode>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemSpecialTaxConfiguration>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId));
        modelBuilder.Entity<ItemSubstitute>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.ItemId) && Items.Any(i => i.Id == x.SubstituteItemId));
        modelBuilder.Entity<ItemVariantAttribute>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && ItemVariants.Any(v => v.Id == x.VariantId));

        modelBuilder.Entity<ItemAudit>().HasQueryFilter(x => x.TenantId == FilterTenantId && FilterTenantId != Guid.Empty && Items.Any(i => i.Id == x.EntityId));
        // Navigation seeding moved to NavigationSyncService (startup upsert).
        // Historic migrations with seed data remain valid — they won't be regenerated.
        base.OnModelCreating(modelBuilder);
    }
}
