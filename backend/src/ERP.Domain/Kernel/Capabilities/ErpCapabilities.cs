using ERP.Domain.Kernel.Attributes;
using ERP.Domain.Kernel.Permissions;

namespace ERP.Domain.Kernel.Capabilities;

/// <summary>
/// ZH-PLATFORM-F1 — capacidades del catálogo funcional oficial del ERP (parte de
/// <see cref="KernelRegistry"/>, sin catálogo paralelo). Claves estables <c>modulo.area</c>, donde
/// <c>modulo</c> es un <see cref="Attributes.ModuleAttribute.Code"/> existente. Una clave publicada
/// no se renombra ni se reutiliza con otro significado.
/// <para>
/// Decisiones F1: D01 — capacidades por significado funcional, independientes de los permisos
/// operativos (no se genera una por pantalla ni por permiso). D02 — una capacidad no concede
/// permisos RBAC y un permiso compartido no concede todas sus capacidades. D03 — se distinguen
/// capacidades comerciales, dependencias operativas (incluida la configuración contable mínima) y
/// procesos internos obligatorios.
/// </para>
/// Cada dependencia declarada aquí corresponde a un repositorio, servicio o traductor contable que
/// el caso de uso real invoca (ver «Catálogo funcional y capacidades» en
/// <c>docs/architecture/architecture.md</c>). Nada en este archivo autoriza ni restringe acceso:
/// el cumplimiento comercial pertenece a F3.
/// </summary>
public static class ErpCapabilities
{
    // ── Evidencia de acciones HTTP compartidas (OBS F1) ────────────────────────────────────

    /// <summary>
    /// Maestro único de socios comerciales: alta, perfil, identificación, contactos, ubicaciones y
    /// roles; el rol (cliente, proveedor, transportista) lo determinan los datos de la solicitud. Las
    /// configuraciones específicas de rol se declaran aparte en cada capacidad.
    /// </summary>
    private const string BusinessPartnerMasterHandlers =
        "BusinessPartners,BusinessPartnerContacts,BusinessPartnerLocations,BusinessPartnerRoles";

    /// <summary>
    /// Consulta de cuentas contables: la usan el plan de cuentas, los asientos manuales, las reglas y
    /// destinos contables y los reportes (y, con el mismo permiso, la configuración contable de Caja,
    /// Gastos, Bancos, Inventario y Carga inicial).
    /// </summary>
    private const string AccountLookupHandlers =
        "Accounting.GetAccounts,Accounting.GetAccountById,Accounting.GetAccountByCode";

    // ── ZH-PLATFORM-F3: acciones compartidas de las excepciones comerciales ───────────────

    /// <summary>Consulta del maestro único de socios (histórico de clientes y de proveedores).</summary>
    private const string BusinessPartnerMasterReadHandlers =
        "BusinessPartners.Search,BusinessPartners.GetById,BusinessPartnerContacts.GetContacts,"
        + "BusinessPartnerContacts.GetContact,BusinessPartnerLocations.GetLocations,"
        + "BusinessPartnerLocations.GetLocation,BusinessPartnerRoles.GetRoles";

    /// <summary>
    /// Retenciones emitidas (compras y gastos): el controlador no declara <c>perm:</c>; resuelve el
    /// permiso del documento origen en el servidor (<c>IRetentionSourceAccess</c>).
    /// </summary>
    private const string RetentionSessionHandlers =
        "Retentions.GetElectronicXml,Retentions.GetRidePdf," + RetentionAnnulmentHandlers;

    private const string RetentionHistoryHandlers = "Retentions.GetElectronicXml,Retentions.GetRidePdf";

    /// <summary>Anulación SRI de una retención ya solicitada: concluye un proceso iniciado.</summary>
    private const string RetentionAnnulmentHandlers =
        "Retentions.SubmitAnnulment,Retentions.VerifyAnnulmentWithSri,Retentions.RetryAnnulmentFinalization,"
        + "Retentions.AbandonAnnulment";

    // ── Procesos internos obligatorios (sin pantalla; nunca desactivables) ─────────────────

    [Capability(
        "Contabilización automática",
        CapabilityKind.InternalProcess,
        Description = "Genera los asientos de los hechos contables de las operaciones habilitadas según el modo y las reglas vigentes.",
        SortOrder = 10,
        EvidenceTypesCsv = "AccountingPostingRecorder,PostingFactCatalog"
    )]
    public const string AccountingAutomaticPosting = "accounting.automatic-posting";

    [Capability(
        "Movimientos y costo de inventario",
        CapabilityKind.InternalProcess,
        Description = "Registra los movimientos de existencias (kardex) y el costo promedio que producen compras, ventas, ajustes y transferencias.",
        SortOrder = 20,
        EvidenceTypesCsv = "StockMovement,IInventoryPostingService,IInventoryCostLedger,IAverageCostService"
    )]
    public const string InventoryStockMovements = "inventory.stock-movements";

    [Capability(
        "Emisión electrónica SRI",
        CapabilityKind.InternalProcess,
        Description = "Firma, envía, autoriza y recupera comprobantes electrónicos (facturas, notas, retenciones).",
        SortOrder = 30,
        EvidenceTypesCsv = "IElectronicDocumentIssuer,IElectronicDocumentAuthorizationService,IRetentionIssuer"
    )]
    public const string SriElectronicIssuance = "sri.electronic-issuance";

    [Capability(
        "Cartera por pagar",
        CapabilityKind.InternalProcess,
        Description = "Crea y actualiza las cuentas por pagar originadas por compras y gastos.",
        SortOrder = 40,
        EvidenceTypesCsv = "IAccountsPayableService"
    )]
    public const string SuppliersPayablesLedger = "suppliers.payables-ledger";

    [Capability(
        "Cartera por cobrar",
        CapabilityKind.InternalProcess,
        Description = "Crea y actualiza las cuentas por cobrar originadas por ventas a crédito.",
        SortOrder = 50,
        EvidenceTypesCsv = "SalesReceivable,ReceivableApplicationPolicy"
    )]
    public const string CustomersReceivablesLedger = "customers.receivables-ledger";

    [Capability(
        "Movimientos de caja",
        CapabilityKind.InternalProcess,
        Description = "Registra en la sesión de caja los ingresos y egresos en efectivo de cobros, pagos, anticipos y reembolsos.",
        SortOrder = 60,
        EvidenceTypesCsv = "CashSession,CashMovement"
    )]
    public const string TreasuryCashMovements = "treasury.cash-movements";

    [Capability(
        "Numeración de documentos",
        CapabilityKind.InternalProcess,
        Description = "Asigna la numeración secuencial de los documentos.",
        SortOrder = 70,
        EvidenceTypesCsv = "DocumentSequence,IDocumentSequenceRepository"
    )]
    public const string SettingsDocumentSequences = "settings.document-sequences";

    [Capability(
        "Auditoría",
        CapabilityKind.InternalProcess,
        Description = "Registra la trazabilidad de las operaciones y cambios administrativos.",
        SortOrder = 80,
        EvidenceTypesCsv = "IAuditService,IAuditWriter"
    )]
    public const string AdminAuditTrail = "admin.audit-trail";

    // ── Dependencias operativas (siempre disponibles; permisos RBAC existentes) ────────────

    [Capability(
        "Configuración contable mínima",
        CapabilityKind.OperationalDependency,
        Description = "Modo contable, reglas, períodos y destinos de cobro: sin modo elegido toda operación que genera asientos se rechaza. No habilita el resto del módulo contable.",
        SortOrder = 100,
        // Lecturas de períodos, modo y reglas: solo las consumen las pantallas de esta capacidad.
        HandlersCsv = "Accounting.GetAccountingPeriods,Accounting.GetAccountingPeriodById,"
            + "Accounting.GetAccountingPeriodClosureReadiness,Accounting.GetFiscalYearClosings,"
            + "Accounting.GetOperationalPolicy,"
            + "Accounting.GetPostingRules,Accounting.GetPostingRuleById,Accounting.GetPostingFactCatalog",
        SharedHandlersCsv = AccountLookupHandlers
    )]
    public const string AccountingBaseConfiguration = "accounting.base-configuration";

    [Capability(
        "Seguimiento de contabilizaciones",
        CapabilityKind.OperationalDependency,
        Description = "Consulta y reproceso de asientos automáticos pendientes o fallidos.",
        SortOrder = 110,
        RequiresCsv = AccountingAutomaticPosting
    )]
    public const string AccountingPostingMonitor = "accounting.posting-monitor";

    [Capability(
        "Usuarios y perfiles",
        CapabilityKind.OperationalDependency,
        Description = "Usuarios, perfiles y asignación de permisos de la empresa.",
        SortOrder = 120
    )]
    public const string AdminUsersAndProfiles = "admin.users-and-profiles";

    [Capability(
        "Seguridad y actividad",
        CapabilityKind.OperationalDependency,
        Description = "Sesiones activas y registro de actividad.",
        SortOrder = 130,
        RequiresCsv = AdminAuditTrail
    )]
    public const string AdminSecurity = "admin.security";

    [Capability(
        "Organización de la empresa",
        CapabilityKind.OperationalDependency,
        Description = "Datos de la empresa, sucursales, establecimientos y puntos de emisión.",
        SortOrder = 140
    )]
    public const string SettingsOrganization = "settings.organization";

    [Capability(
        "Políticas y numeración de documentos",
        CapabilityKind.OperationalDependency,
        Description = "Políticas de documentos y configuración de su numeración.",
        SortOrder = 150,
        RequiresCsv = SettingsDocumentSequences
    )]
    public const string SettingsDocuments = "settings.documents";

    [Capability(
        "Catálogos generales",
        CapabilityKind.OperationalDependency,
        Description = "Instituciones bancarias y condiciones de pago.",
        SortOrder = 160
    )]
    public const string SettingsCatalogs = "settings.catalogs";

    [Capability(
        "Comunicaciones",
        CapabilityKind.OperationalDependency,
        Description = "Configuración del correo electrónico de la empresa.",
        SortOrder = 170
    )]
    public const string SettingsCommunications = "settings.communications";

    [Capability(
        "Parámetros del sistema",
        CapabilityKind.OperationalDependency,
        Description = "Parámetros generales y ubicaciones geográficas.",
        OperationPermissionsCsv = LabelsPermissions.Manage + "," + LabelsPermissions.Generate,
        SortOrder = 180
    )]
    public const string SettingsSystem = "settings.system";

    [Capability(
        "Carga inicial",
        CapabilityKind.OperationalDependency,
        Description = "Importación de saldos y datos iniciales de la empresa.",
        SortOrder = 190,
        HandlersCsv = "InitialLoad"
    )]
    public const string SettingsInitialLoad = "settings.initial-load";

    [Capability(
        "Configuración de facturación electrónica",
        CapabilityKind.OperationalDependency,
        Description = "Certificado, ambiente y parámetros de emisión electrónica.",
        SortOrder = 200,
        RequiresCsv = SriElectronicIssuance
    )]
    public const string SriConfiguration = "sri.configuration";

    [Capability(
        "Monitor de comprobantes electrónicos",
        CapabilityKind.OperationalDependency,
        Description = "Seguimiento, reintento y conciliación de comprobantes ya emitidos.",
        SortOrder = 210,
        RequiresCsv = SriElectronicIssuance
    )]
    public const string SriMonitoring = "sri.monitoring";

    // ── Capacidades comerciales ────────────────────────────────────────────────────────────

    [Capability(
        "Catálogo de productos",
        CapabilityKind.Commercial,
        Description = "Productos, tipos, categorías, marcas y atributos.",
        SortOrder = 300,
        HistoryHandlersCsv = "Items.GetAll,Items.GetById,Items.GetReport,Items.GetFullReport,ItemTypes.GetAll,"
            + "ItemTypes.GetById,CatalogBrands.GetBrands,CatalogBrands.GetBrandById,"
            + "CatalogCategoryNodes.GetCategoryTree,CatalogCategoryNodes.GetCategoryNodeById,"
            + "CatalogAttributeGroups.GetAttributeGroups,CatalogAttributeGroups.GetAttributeGroupById,"
            + "CatalogAttributeDefinitions.GetAttributeDefinitions,CatalogAttributeDefinitions.GetAttributeDefinitionById,"
            + "ItemPricing.GetPriceLists"
    )]
    public const string ProductsCatalog = "products.catalog";

    [Capability(
        "Listas de precios",
        CapabilityKind.Commercial,
        Description = "Listas y reglas de precios de venta.",
        SortOrder = 310,
        RequiresCsv = ProductsCatalog,
        OperationPermissionsCsv = PricingPermissions.Create
            + ","
            + PricingPermissions.Update
            + ","
            + PricingPermissions.Delete,
        HistoryHandlersCsv = "Pricing.GetPriceLists,Pricing.GetPriceListById,Pricing.GetAssignedItems,"
            + "Pricing.GetPriceListCustomers,Pricing.GetPricingRules,Pricing.GetPricingRuleById"
    )]
    public const string ProductsPricing = "products.pricing";

    [Capability(
        "Existencias y bodegas",
        CapabilityKind.Commercial,
        Description = "Bodegas, kardex y costos pendientes.",
        SortOrder = 320,
        RequiresCsv = ProductsCatalog + "," + InventoryStockMovements,
        HandlersCsv = "Kardex,Stock",
        HistoryHandlersCsv = "Kardex,Stock.GetStock,Stock.GetAggregated,Stock.GetMovements,Stock.GetPendingCosts,"
            + "Warehouses.GetAll,Warehouses.GetById"
    )]
    public const string InventoryStock = "inventory.stock";

    [Capability(
        "Ajustes de inventario",
        CapabilityKind.Commercial,
        Description = "Ajustes de existencias y sus motivos.",
        SortOrder = 330,
        RequiresCsv = InventoryStock
            + ","
            + InventoryStockMovements
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        HistoryHandlersCsv = "StockAdjustments.ListAdjustments,StockAdjustments.GetAdjustment,"
            + "InventoryAdjustmentReasons.List",
        ContinuityHandlersCsv = "StockAdjustments.CancelAdjustment"
    )]
    public const string InventoryAdjustments = "inventory.adjustments";

    [Capability(
        "Transferencias entre bodegas",
        CapabilityKind.Commercial,
        Description = "Traslado de existencias entre bodegas.",
        SortOrder = 340,
        RequiresCsv = InventoryStock + "," + InventoryStockMovements
    )]
    public const string InventoryTransfers = "inventory.transfers";

    [Capability(
        "Reportes de inventario",
        CapabilityKind.Commercial,
        Description = "Reporte de existencias.",
        SortOrder = 350,
        RequiresCsv = InventoryStock,
        HandlersCsv = "Stock.GetReport",
        HistoryHandlersCsv = "Stock.GetReport"
    )]
    public const string InventoryReports = "inventory.reports";

    [Capability(
        "Clientes",
        CapabilityKind.Commercial,
        Description = "Gestión de clientes.",
        SortOrder = 400,
        HandlersCsv = "CompanyBpSalesSettings,BusinessPartnerRoles.UpdateCustomerConfig",
        SharedHandlersCsv = BusinessPartnerMasterHandlers,
        HistoryHandlersCsv = BusinessPartnerMasterReadHandlers + ",CompanyBpSalesSettings.GetSettings"
    )]
    public const string CustomersManagement = "customers.management";

    [Capability(
        "Facturación y punto de venta",
        CapabilityKind.Commercial,
        Description = "Facturas de venta, punto de venta y devoluciones. El cobro en efectivo usa Caja.",
        SortOrder = 410,
        RequiresCsv = CustomersManagement
            + ","
            + ProductsCatalog
            + ","
            + InventoryStockMovements
            + ","
            + CustomersReceivablesLedger
            + ","
            + SriElectronicIssuance
            + ","
            + SettingsDocumentSequences
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryCash,
        HandlersCsv = "Sales,SalesReturn,Pricing.GetCustomerPriceListContext,SalesOrders.GetByInvoice",
        SessionHandlersCsv = "Sales.GetInvoiceDefaults,Sales.GetRuntimeContext",
        HistoryHandlersCsv = "Sales.GetList,Sales.GetById,Sales.GetReceiptPrintPayload,SalesReturn.GetList,"
            + "SalesReturn.GetById,SalesOrders.GetByInvoice,Ride.GetOrGenerate,Ride.GetContent",
        ContinuityHandlersCsv = "SalesReturn.CancelDraft,Ride.Regenerate",
        CorrectionHandlersCsv = "Sales.CancelInvoice,SalesReturn.GetReturnableLines,SalesReturn.CreateDraft,"
            + "SalesReturn.UpdateDraft,SalesReturn.Authorize"
    )]
    public const string SalesInvoicing = "sales.invoicing";

    [Capability(
        "Pedidos de venta",
        CapabilityKind.Commercial,
        Description = "Gestión de pedidos y su facturación.",
        SortOrder = 420,
        RequiresCsv = SalesInvoicing,
        HandlersCsv = "SalesOrders",
        SessionHandlersCsv = "SalesOrders.Calculate,SalesOrders.GetItemPricing,SalesOrders.GetStock,SalesOrders.SearchItems",
        HistoryHandlersCsv = "SalesOrders.GetList,SalesOrders.GetById,SalesOrders.GetHistory,SalesOrders.GetInvoices",
        ContinuityHandlersCsv = "SalesOrders.Cancel,SalesOrders.ReleaseInvoice"
    )]
    public const string SalesOrders = "sales.orders";

    [Capability(
        "Reportes de ventas",
        CapabilityKind.Commercial,
        Description = "Reporte de ventas.",
        SortOrder = 430,
        RequiresCsv = SalesInvoicing,
        HandlersCsv = "Sales.GetDailyReport",
        HistoryHandlersCsv = "Sales.GetDailyReport"
    )]
    public const string SalesReports = "sales.reports";

    [Capability(
        "Cuentas por cobrar y cobros",
        CapabilityKind.Commercial,
        Description = "Consulta de cartera, registro y reverso de cobros.",
        SortOrder = 440,
        RequiresCsv = SalesInvoicing
            + ","
            + CustomersReceivablesLedger
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryCash + "," + TreasuryBanks,
        HandlersCsv = "SalesReceivables",
        HistoryHandlersCsv = "SalesReceivables.GetList,SalesReceivables.GetByInvoice,FinancePayments.GetCollections",
        CorrectionHandlersCsv = "FinancePayments.ReverseCollection"
    )]
    public const string CustomersReceivables = "customers.receivables";

    [Capability(
        "Anticipos de clientes",
        CapabilityKind.Commercial,
        Description = "Registro, aplicación, reembolso y reverso de anticipos de clientes. Aplicar exige una cuenta por cobrar de Ventas.",
        SortOrder = 450,
        RequiresCsv = CustomersManagement
            + ","
            + CustomersReceivablesLedger
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryCash + "," + TreasuryBanks + "," + SalesInvoicing,
        HandlersCsv = "CustomerAdvance",
        HistoryHandlersCsv = "CustomerAdvance.GetList,CustomerAdvance.GetBalance,CustomerAdvance.GetByReceivable,"
            + "CustomerAdvance.GetById",
        CorrectionHandlersCsv = "CustomerAdvance.Cancel,CustomerAdvance.ReverseApplication,CustomerAdvance.ReverseRefund,"
            + "CustomerAdvance.ReverseIncome"
    )]
    public const string CustomersAdvances = "customers.advances";

    [Capability(
        "Proveedores",
        CapabilityKind.Commercial,
        Description = "Gestión de proveedores.",
        SortOrder = 500,
        HandlersCsv = "CompanyBpPurchaseSettings,SupplierExpenseSubcategories,SupplierRetentionDefaults,"
            + "BusinessPartnerRoles.UpdateSupplierConfig",
        SharedHandlersCsv = BusinessPartnerMasterHandlers,
        SessionHandlersCsv = "SupplierExpenseSubcategories.GetExpenseSubcategories",
        HistoryHandlersCsv = BusinessPartnerMasterReadHandlers
            + ",CompanyBpPurchaseSettings.GetSettings,SupplierRetentionDefaults.GetRetentionDefaults,"
            + "SupplierExpenseSubcategories.GetExpenseSubcategories"
    )]
    public const string SuppliersManagement = "suppliers.management";

    [Capability(
        "Facturas de compra",
        CapabilityKind.Commercial,
        Description = "Facturas de compra, recepción electrónica y notas de crédito del proveedor.",
        SortOrder = 510,
        RequiresCsv = SuppliersManagement
            + ","
            + ProductsCatalog
            + ","
            + InventoryStockMovements
            + ","
            + SuppliersPayablesLedger
            + ","
            + SriElectronicIssuance
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        HandlersCsv = "Purchases,PurchaseCreditNote,PurchaseReception,PurchaseReturn",
        SessionHandlersCsv = RetentionSessionHandlers,
        HistoryHandlersCsv = "Purchases.GetList,Purchases.GetById,Purchases.GetByAccessKey,Purchases.GetTaxSummaries,"
            + "Purchases.GetRetention,PurchaseCreditNote.GetList,PurchaseCreditNote.GetById,PurchaseReturn.GetList,"
            + "PurchaseReturn.GetById,PurchaseReception.GetXmlView,PurchaseReception.GetLines,"
            + RetentionHistoryHandlers,
        ContinuityHandlersCsv = "Purchases.DiscardDraft,PurchaseCreditNote.Cancel," + RetentionAnnulmentHandlers,
        CorrectionHandlersCsv = "Purchases.CancelPurchase,PurchaseReturn.GetReturnableLines,"
            + "PurchaseCreditNote.GetHistoricalReturns,PurchaseCreditNote.CreateDraft,PurchaseCreditNote.UpdateDraft,"
            + "PurchaseCreditNote.Authorize"
    )]
    public const string PurchasesInvoices = "purchases.invoices";

    [Capability(
        "Reportes de compras",
        CapabilityKind.Commercial,
        Description = "Reporte de compras.",
        SortOrder = 520,
        RequiresCsv = PurchasesInvoices,
        HandlersCsv = "Purchases.GetSupplierReport",
        HistoryHandlersCsv = "Purchases.GetSupplierReport"
    )]
    public const string PurchasesReports = "purchases.reports";

    [Capability(
        "Gastos",
        CapabilityKind.Commercial,
        Description = "Documentos de gasto con su retención y su catálogo de categorías.",
        SortOrder = 530,
        RequiresCsv = SuppliersManagement
            + ","
            + SuppliersPayablesLedger
            + ","
            + SriElectronicIssuance
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        SessionHandlersCsv = RetentionSessionHandlers,
        HistoryHandlersCsv = "Expenses.GetList,Expenses.GetById,Expenses.GetRetention," + RetentionHistoryHandlers,
        ContinuityHandlersCsv = RetentionAnnulmentHandlers,
        CorrectionHandlersCsv = "Expenses.Cancel"
    )]
    public const string ExpensesDocuments = "expenses.documents";

    [Capability(
        "Cuentas por pagar",
        CapabilityKind.Commercial,
        Description = "Consulta de la cartera por pagar.",
        SortOrder = 540,
        RequiresCsv = SuppliersManagement + "," + SuppliersPayablesLedger,
        HistoryHandlersCsv = "Payables.GetList,Payables.GetById"
    )]
    public const string SuppliersPayables = "suppliers.payables";

    [Capability(
        "Pagos a proveedores",
        CapabilityKind.Commercial,
        Description = "Registro y reverso de pagos; el excedente origina un saldo a favor. El pago en efectivo usa Caja (directa o solicitud de efectivo).",
        SortOrder = 550,
        RequiresCsv = SuppliersManagement
            + ","
            + SuppliersPayablesLedger
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryCash + "," + TreasuryBanks,
        SessionHandlersCsv = "CashFundingRequests.GetById",
        HistoryHandlersCsv = "SupplierPayments.GetList,SupplierPayments.GetById,CashFundingRequests.GetMine,"
            + "CashFundingRequests.GetById",
        ContinuityHandlersCsv = "CashFundingRequests.Cancel",
        CorrectionHandlersCsv = "SupplierPayments.Reverse"
    )]
    public const string SuppliersPayments = "suppliers.payments";

    [Capability(
        "Saldos a favor de proveedores",
        CapabilityKind.Commercial,
        Description = "Aplicación, reembolso y reverso de saldos a favor y anticipos de proveedores (originados por pagos y devoluciones).",
        SortOrder = 560,
        RequiresCsv = SuppliersManagement
            + ","
            + SuppliersPayablesLedger
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryCash + "," + TreasuryBanks,
        HandlersCsv = "SupplierCredit",
        HistoryHandlersCsv = "SupplierCredit.GetList,SupplierCredit.GetById",
        CorrectionHandlersCsv = "SupplierCredit.ReverseApplication,SupplierCredit.ReverseRefund"
    )]
    public const string SuppliersCredits = "suppliers.credits";

    [Capability(
        "Caja",
        CapabilityKind.Commercial,
        Description = "Turnos, cajas registradoras, motivos de movimiento y solicitudes de efectivo.",
        SortOrder = 600,
        RequiresCsv = TreasuryCashMovements
            + ","
            + AccountingAutomaticPosting
            + ","
            + AccountingBaseConfiguration,
        ConditionalCsv = TreasuryBanks,
        SessionHandlersCsv = "CashFundingRequests.GetById",
        HistoryHandlersCsv = "CashSession.GetList,CashSession.GetById,CashSession.GetCollectionSummary,"
            + "CashFundingRequests.GetList,CashFundingRequests.GetById,CashRegister.GetAll,CashRegister.GetById",
        ContinuityHandlersCsv = "CashSession.GetMy,CashSession.Close,CashFundingRequests.Reject"
    )]
    public const string TreasuryCash = "treasury.cash";

    [Capability(
        "Cuentas bancarias",
        CapabilityKind.Commercial,
        Description = "Cuentas bancarias de la empresa.",
        SortOrder = 610,
        HistoryHandlersCsv = "CompanyBankAccount.GetList,CompanyBankAccount.GetById"
    )]
    public const string TreasuryBanks = "treasury.banks";

    [Capability(
        "Asientos manuales",
        CapabilityKind.Commercial,
        Description = "Registro, contabilización y reverso de asientos manuales.",
        SortOrder = 700,
        RequiresCsv = AccountingBaseConfiguration,
        HandlersCsv = "Accounting.GetJournalEntries,Accounting.GetJournalEntryById,"
            + "Accounting.GetJournalEntriesBySource",
        SharedHandlersCsv = AccountLookupHandlers,
        HistoryHandlersCsv = "Accounting.GetJournalEntries,Accounting.GetJournalEntryById,"
            + "Accounting.GetJournalEntriesBySource",
        ContinuityHandlersCsv = "ManualJournal.Discard",
        CorrectionHandlersCsv = "ManualJournal.Reverse"
    )]
    public const string AccountingJournal = "accounting.journal";

    [Capability(
        "Plan de cuentas",
        CapabilityKind.Commercial,
        Description = "Mantenimiento del plan de cuentas (la empresa nueva recibe uno inicial).",
        SortOrder = 710,
        RequiresCsv = AccountingBaseConfiguration,
        SharedHandlersCsv = AccountLookupHandlers
    )]
    public const string AccountingChartOfAccounts = "accounting.chart-of-accounts";

    [Capability(
        "Reportes contables",
        CapabilityKind.Commercial,
        Description = "Reportes contables.",
        SortOrder = 720,
        RequiresCsv = AccountingBaseConfiguration,
        HandlersCsv = "AccountingReports",
        SharedHandlersCsv = AccountLookupHandlers,
        HistoryHandlersCsv = "AccountingReports"
    )]
    public const string AccountingReports = "accounting.reports";

    [Capability(
        "Empleados",
        CapabilityKind.Commercial,
        Description = "Empleados y catálogos laborales.",
        SortOrder = 800,
        HandlersCsv = "Employees",
        HistoryHandlersCsv = "Employees.List,Employees.GetById,EmployeeBranchAssignments.List,EmployeeCatalogs.List,"
            + "EmployeeCatalogs.GetById"
    )]
    public const string EmployeesManagement = "employees.management";
}
