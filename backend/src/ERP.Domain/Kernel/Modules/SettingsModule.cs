using ERP.Domain.Kernel.Attributes;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;

namespace ERP.Domain.Kernel.Modules;

// Configuración de empresa, documentos, catálogos transversales, comunicaciones y sistema.
[Module("settings", Icon = "⚙", SortOrder = 110, GroupId = "f2d0ca10-0000-4000-8000-000000000008")]
public static class SettingsModule
{
    [NavItem(
        "Etiquetas",
        Permission = LabelsPermissions.Manage,
        FeatureKey = ErpCapabilities.SettingsSystem,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.labels",
        SortOrder = 105,
        Id = "a54b1836-976a-40ef-a69f-997cc92792d4",
        ParentId = "5ece43ac-3228-445b-9bd8-cf86baef2fa8"
    )]
    public const string Labels = "/settings/labels";

    // LABELS-L3-C.2-B: pantalla operativa central (preparar, revisar y generar PDF). Mismo
    // contenedor Sistema y capacidad settings.system ya clasificada; permiso labels.generate,
    // que no concede la administración de /settings/labels.
    [NavItem(
        "Impresión de etiquetas",
        Permission = LabelsPermissions.Generate,
        FeatureKey = ErpCapabilities.SettingsSystem,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.labelsPrint",
        SortOrder = 106,
        Id = "6f1d2c8e-4b7a-4e39-9a51-0c3b7d2e8f41",
        ParentId = "5ece43ac-3228-445b-9bd8-cf86baef2fa8"
    )]
    public const string LabelsPrint = "/labels/print";

    /// <summary>
    /// Configuración de la empresa activa (datos de empresa, fiscales, branding, documentos,
    /// operación), no usuarios/perfiles/delegación/sesiones/actividad.
    /// </summary>
    // NAV-HIERARCHY-UNIFY-01: contenedor "Empresa" — agrupa todos los catálogos de identidad/
    // ubicación de empresa (datos de empresa, Sucursales, Establecimientos, Puntos
    // de emisión, Ubicaciones geográficas) para que ninguno quede suelto bajo el módulo Configuración.
    // (MAPA-MENU-ERP-SSOT-01: Destinos financieros se movió a Caja y Bancos, ver más abajo.)
    [NavItem(
        "Empresa",
        LabelKey = "app.nav.item.settings.enterpriseGroup",
        SortOrder = 5,
        Id = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d",
        PermissionsAnyCsv = SettingsPermissions.CompaniesView
            + ","
            + SettingsPermissions.CompanyView
            + ","
            + SettingsPermissions.BranchesView
            + ","
            + SettingsPermissions.EstablishmentsView
            + ","
            + SettingsPermissions.EmissionPointsView
            + ","
            + SettingsPermissions.GeographyView
    )]
    public const string EnterpriseGroup = "/settings/enterprise-group";

    // MENU-UX-RENAME-01: label de negocio "Datos de la empresa" (antes "Company"/"Datos de
    // Empresa") — pantalla de la empresa activa (perfil/fiscal/marca), no el multiempresa.
    // NAV-COVERAGE-H2: sus pestañas leen APIs de dos capacidades independientes (Ventas →
    // CompanyView vía OrgConfig; el resto → CompaniesView vía perfil). La entrada se muestra con
    // cualquiera de las dos; cada pestaña aplica su propio permiso. Permission y
    // RelatedActionPermissionsCsv se conservan para que CompanyView, CompaniesView y CompaniesUpdate
    // sigan siendo asignables (AssignablePermissionKeys).
    [NavItem(
        "Datos de la empresa",
        Permission = SettingsPermissions.CompanyView,
        FeatureKey = ErpCapabilities.SettingsOrganization,
        RequiresExternalEntitlement = false,
        PermissionsAnyCsv = SettingsPermissions.CompanyView + "," + SettingsPermissions.CompaniesView,
        LabelKey = "app.nav.item.settings.company",
        SortOrder = 10,
        Id = "00000000-0000-4000-8000-000000000101",
        ParentId = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d",
        RelatedActionPermissionsCsv = SettingsPermissions.CompaniesView
            + ","
            + SettingsPermissions.CompaniesUpdate
    )]
    public const string Company = "/settings/company";

    [NavItem(
        "Sucursales",
        Permission = SettingsPermissions.BranchesView,
        FeatureKey = ErpCapabilities.SettingsOrganization,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.branches",
        SortOrder = 20,
        Id = "a1000000-0000-4000-9000-000000000005",
        ParentId = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d",
        RelatedActionPermissionsCsv = SettingsPermissions.BranchesCreate
            + ","
            + SettingsPermissions.BranchesUpdate
            + ","
            + SettingsPermissions.BranchesDelete
    )]
    public const string Branches = "/settings/branches";

    [NavItem(
        "Establecimientos",
        Permission = SettingsPermissions.EstablishmentsView,
        FeatureKey = ErpCapabilities.SettingsOrganization,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.establishments",
        SortOrder = 30,
        Id = "a1000000-0000-4000-9000-000000000010",
        ParentId = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d",
        RelatedActionPermissionsCsv = SettingsPermissions.EstablishmentsCreate
            + ","
            + SettingsPermissions.EstablishmentsUpdate
            + ","
            + SettingsPermissions.EstablishmentsDisable
    )]
    public const string Establishments = "/settings/establishments";

    [NavItem(
        "Puntos de emisión",
        Permission = SettingsPermissions.EmissionPointsView,
        FeatureKey = ErpCapabilities.SettingsOrganization,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.emissionPoints",
        SortOrder = 40,
        Id = "a1000000-0000-4000-9000-00000000000f",
        ParentId = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d",
        RelatedActionPermissionsCsv = SettingsPermissions.EmissionPointsCreate
            + ","
            + SettingsPermissions.EmissionPointsUpdate
            + ","
            + SettingsPermissions.EmissionPointsDelete
    )]
    public const string EmissionPoints = "/settings/emission-points";

    // MAPA-MENU-ERP-SSOT-01: "Destinos financieros" se movió a TreasuryModule.FinancialDestinations
    // (Caja y Bancos > Bancos) — mismo Id (a1000000-0000-4000-9000-000000000011), nueva ruta
    // /treasury/banks/financial-destinations (antes /settings/financial-destinations, que queda
    // como redirect en el frontend).

    // NAV-HIERARCHY-UNIFY-01: contenedor "Documentos" — categoría propia, ninguna
    // pantalla real puede quedar suelta directamente bajo el módulo settings.
    [NavItem(
        "Documentos",
        LabelKey = "app.nav.item.settings.documentFlowsGroup",
        SortOrder = 60,
        Id = "8f0f7a10-0000-4000-8000-000000000001",
        PermissionsAnyCsv = SettingsPermissions.DocumentFlowsView
            + ","
            + SettingsPermissions.DocumentSequencesManage
    )]
    public const string DocumentFlowsGroup = "/settings/document-flows/group";

    /// <summary>
    /// DOCUMENT-FLOW-POLICY-01: CÓMO se comporta cada tipo de documento por empresa. No confundir
    /// con Roles y Permisos (QUIÉN puede ejecutar cada acción).
    /// </summary>
    [NavItem(
        "Políticas de documentos",
        Permission = SettingsPermissions.DocumentFlowsView,
        FeatureKey = ErpCapabilities.SettingsDocuments,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.documentFlows",
        SortOrder = 10,
        Id = "a1000000-0000-4000-9000-000000000015",
        ParentId = "8f0f7a10-0000-4000-8000-000000000001",
        RelatedActionPermissionsCsv = SettingsPermissions.DocumentFlowsUpdate
    )]
    public const string DocumentFlows = "/settings/document-flows";

    // DOCUMENT-SEQUENCES-NAV-01: la pantalla existía (ruta + [AppFeature] del controller) pero sin
    // [NavItem], así que nunca llegaba a ui_nav_items ni al menú (ver nota INITIAL-LOAD-ARCH-01).
    // Mismo permiso que protege el controller — sin permiso nuevo.
    [NavItem(
        "Numeración de documentos",
        Permission = SettingsPermissions.DocumentSequencesManage,
        FeatureKey = ErpCapabilities.SettingsDocuments,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.documentSequences",
        SortOrder = 20,
        Id = "8f0f7a10-0000-4000-8000-000000000002",
        ParentId = "8f0f7a10-0000-4000-8000-000000000001"
    )]
    public const string DocumentSequences = "/settings/document-sequences";

    // MAPA-MENU-ERP-SSOT-01: "Facturación electrónica" (grupo + pantalla) se movió a
    // SriModule (tile "SRI/Comprobantes electrónicos" > Configuración) — mismos Ids
    // (60530be0-ce1c-4a1c-b1e8-fa5b4256bde7 / a1000000-0000-4000-9000-000000000014), nueva ruta
    // /sri/configuration/electronic-invoicing (antes /settings/electronic-invoicing, que queda
    // como redirect en el frontend).

    // Catálogos maestros transversales: bancos y condiciones de pago.
    [NavItem(
        "Catálogos",
        LabelKey = "app.nav.item.settings.catalogsGroup",
        SortOrder = 65,
        Id = "9c7a1e20-0000-4000-8000-000000000001",
        PermissionsAnyCsv = SettingsPermissions.BanksView + "," + MasterDataPermissions.PaymentTermsView
    )]
    public const string CatalogsGroup = "/settings/catalogs/group";

    [NavItem(
        "Instituciones bancarias",
        Permission = SettingsPermissions.BanksView,
        FeatureKey = ErpCapabilities.SettingsCatalogs,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.banks",
        SortOrder = 10,
        Id = "9c7a1e20-0000-4000-8000-000000000002",
        ParentId = "9c7a1e20-0000-4000-8000-000000000001",
        RelatedActionPermissionsCsv = SettingsPermissions.BanksCreate
            + ","
            + SettingsPermissions.BanksUpdate
            + ","
            + SettingsPermissions.BanksManage
    )]
    public const string Banks = "/settings/catalogs/banks";

    [NavItem(
        "Condiciones de pago",
        Permission = MasterDataPermissions.PaymentTermsView,
        FeatureKey = ErpCapabilities.SettingsCatalogs,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.masterdata.paymentTerms",
        SortOrder = 20,
        Id = "a1000000-0000-4000-9000-000000000103",
        ParentId = "9c7a1e20-0000-4000-8000-000000000001",
        RelatedActionPermissionsCsv = MasterDataPermissions.PaymentTermsManage
    )]
    public const string PaymentTerms = "/settings/catalogs/payment-terms";

    // NAV-HIERARCHY-UNIFY-01: contenedor "Comunicaciones" — categoría propia.
    [NavItem(
        "Comunicaciones",
        LabelKey = "app.nav.item.settings.communicationsGroup",
        SortOrder = 70,
        Id = "70727bc1-1744-4ec8-94bf-616fc87600ec",
        PermissionsAnyCsv = CommunicationsPermissions.View
    )]
    public const string CommunicationsGroup = "/settings/communications/group";

    [NavItem(
        "Correo electrónico",
        Permission = CommunicationsPermissions.View,
        FeatureKey = ErpCapabilities.SettingsCommunications,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.communicationsEmail",
        SortOrder = 70,
        Id = "a1000000-0000-4000-9000-000000000012",
        ParentId = "70727bc1-1744-4ec8-94bf-616fc87600ec",
        RelatedActionPermissionsCsv = CommunicationsPermissions.Configure
    )]
    public const string CommunicationsEmail = "/settings/communications/email";

    // NAV-HIERARCHY-UNIFY-01: contenedor "Sistema" — Parámetros generales, Carga inicial y Etiquetas.
    [NavItem(
        "Sistema",
        LabelKey = "app.nav.item.settings.systemGroup",
        SortOrder = 80,
        Id = "5ece43ac-3228-445b-9bd8-cf86baef2fa8",
        PermissionsAnyCsv = OperationalPreferencesPermissions.View
            + ","
            + InitialLoadPermissions.View
            + ","
            + LabelsPermissions.Manage
            + ","
            + LabelsPermissions.Generate
    )]
    public const string SystemGroup = "/settings/system-group";

    // Nombre visible: "Parámetros generales" — mismo Id/ruta/permiso.
    [NavItem(
        "Parámetros generales",
        Permission = OperationalPreferencesPermissions.View,
        FeatureKey = ErpCapabilities.SettingsSystem,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.operationalPreferences",
        SortOrder = 80,
        Id = "a1000000-0000-4000-9000-000000000013",
        ParentId = "5ece43ac-3228-445b-9bd8-cf86baef2fa8",
        RelatedActionPermissionsCsv = OperationalPreferencesPermissions.Configure
    )]
    public const string OperationalPreferences = "/settings/operations";

    [NavItem(
        "Ubicaciones geográficas",
        Permission = SettingsPermissions.GeographyView,
        FeatureKey = ErpCapabilities.SettingsSystem,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.geography",
        SortOrder = 90,
        Id = "a1000000-0000-4000-9000-000000000006",
        ParentId = "7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d"
    )]
    public const string Geography = "/settings/geography";

    // MAPA-MENU-ERP-SSOT-01: "Condiciones comerciales" (grupo + Condiciones de Pago + Condiciones
    // de Crédito) se movió a SuppliersModule (tile "Proveedores") — el árbol objetivo pide
    // "Condiciones pago/crédito" bajo Proveedores. Mismos Ids
    // (3ac9c729-c29b-4e88-a1eb-b0d8073828c2 / a1000000-0000-4000-9000-000000000103 /
    // b2000000-0000-4000-9000-000000000001), mismas rutas/permisos.

    // DESTINOS-CONTABLES-COBROS-VENTAS-01: NavItem "Formas de cobro" (antes aquí, movido desde
    // SalesModule por PAYMENT-METHOD-ACCOUNT-UI-NAV-01) reubicado a
    // AccountingModule.SalesCollectionDestinations (Contabilidad > Configuración > Destinos
    // contables > Cobros de ventas) — mismo Id (d1000000-0000-4000-9000-000000000002), misma
    // ruta/página/permisos, solo cambia su ubicación en el menú por pedido explícito del ticket.
    // Una sola entrada de menú, no dos.

    // INITIAL-LOAD-ARCH-01: registro de navegación separado del [AppFeature] del controller —
    // el AppFeatureDiscoveryService sincroniza app_features (catálogo de permisos), pero la
    // barra lateral (GET /api/v1/me/menu) se arma desde este KernelRegistry ([Module]/[NavItem]),
    // un mecanismo distinto. Un item nuevo necesita ambos para aparecer en el menú real.
    [NavItem(
        "Carga inicial",
        Permission = InitialLoadPermissions.View,
        FeatureKey = ErpCapabilities.SettingsInitialLoad,
        RequiresExternalEntitlement = false,
        LabelKey = "app.nav.item.settings.initialLoad",
        SortOrder = 100,
        Id = "3679c0d4-3482-42cb-91dc-c3a270aa0e26",
        ParentId = "5ece43ac-3228-445b-9bd8-cf86baef2fa8",
        RelatedActionPermissionsCsv = InitialLoadPermissions.Create
            + ","
            + InitialLoadPermissions.Confirm
    )]
    public const string InitialLoad = "/initial-load";
}
