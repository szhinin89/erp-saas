using ERP.Domain.Kernel.Attributes;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;

namespace ERP.Domain.Kernel.Modules;

// NAVIGATION-OPERATING-CYCLES-03: nuevo módulo — concentra el ciclo cliente (antes disperso
// entre "masterdata" y "sales"). Mismos Ids/rutas/permisos que tenían en sus módulos de origen.
// URLS-MENU-ALIGNMENT-01: "Clientes" realineado de /masterdata/customers a /customers (mismo
// Id/página/permiso) — la URL visible debe coincidir con el módulo, no con el catálogo interno
// (BusinessPartner) que la respalda. Redirect legacy en catalogRoutes.tsx. Cuentas por cobrar no
// cambia — fuera del alcance explícito de este ticket.
[Module("customers", Icon = "👥", SortOrder = 10)]
public static class CustomersModule
{
    // NAV-HIERARCHY-UNIFY-01: contenedor "Gestión de clientes" — todo ítem de primer nivel del
    // módulo debe ser una categoría (Nivel 2); Clientes pasa a ser su único hijo.
    [NavItem(
        "Gestión de clientes",
        LabelKey = "app.nav.item.customers.managementGroup",
        SortOrder = 5,
        Id = "8f31a57d-ed70-4e09-8031-393375bf40a5",
        PermissionsAnyCsv = MasterDataPermissions.BusinessPartnersView
    )]
    public const string ManagementGroup = "/customers/management-group";

    // Movido desde MasterDataModule — mismo Id/ruta/permiso.
    // ADMIN-PERMISSIONS-ACTION-SCOPE-AUDIT-03: Create/Update/Disable/ConfigureCompany
    // (useMasterDataCustomersPage.ts canCreate/canUpdate/canDisable/canConfigure,
    // MasterDataBusinessPartnerDetailPage.tsx canUpdate/canDisable) son acciones reales de esta
    // pantalla y no estaban en el catálogo asignable — ningún perfil no-Admin podía recibirlas.
    [NavItem(
        "Clientes",
        Permission = MasterDataPermissions.BusinessPartnersView,
        FeatureKey = ErpCapabilities.CustomersManagement,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.masterdata.customers",
        SortOrder = 5,
        Id = "a1000000-0000-4000-9000-000000000101",
        ParentId = "8f31a57d-ed70-4e09-8031-393375bf40a5",
        RelatedActionPermissionsCsv = MasterDataPermissions.BusinessPartnersCreate
            + ","
            + MasterDataPermissions.BusinessPartnersUpdate
            + ","
            + MasterDataPermissions.BusinessPartnersDisable
            + ","
            + MasterDataPermissions.BusinessPartnersConfigureCompany
    )]
    public const string Customers = "/customers";

    // Movido desde SalesModule (antes hijo del contenedor "Ventas → Operación") — mismo Id/ruta/
    // permiso; ahora ítem plano de Clientes, no contenedor.
    // ADMIN-PERMISSIONS-ACTION-SCOPE-AUDIT-03: se documentó como "solo lectura" en
    // NAVIGATION-OPERATING-CYCLES-03, pero AccountsReceivablePage.tsx sí tiene una acción de
    // escritura real — "Registrar cobro" (RegisterCollectionModal.tsx →
    // FinancePaymentsController.RegisterCollection, perm:finance.create) — que no estaba en el
    // catálogo asignable. Se corrige, la pantalla no es de solo lectura.
    // NAV-HIERARCHY-UNIFY-01: contenedor "Cuentas por cobrar" — mismo criterio que Gestión de
    // clientes, ningún ítem plano bajo el módulo.
    [NavItem(
        "Cuentas por cobrar",
        LabelKey = "app.nav.item.customers.receivablesGroup",
        SortOrder = 10,
        Id = "aea32545-8fbc-4c99-9495-6d2873282dd9",
        PermissionsAnyCsv = SalesPermissions.View + "," + FinancePermissions.View
    )]
    public const string ReceivablesGroup = "/finance/receivables/group";

    [NavItem(
        "Cuentas por cobrar",
        Permission = SalesPermissions.View,
        FeatureKey = ErpCapabilities.CustomersReceivables,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.finance.receivables",
        SortOrder = 10,
        Id = "f6000000-0000-4000-9000-000000000001",
        ParentId = "aea32545-8fbc-4c99-9495-6d2873282dd9",
        RelatedActionPermissionsCsv = FinancePermissions.Create
            + ","
            + FinancePermissions.ReverseCollection
    )]
    public const string Receivables = "/finance/receivables";

    // CUSTOMER-ADVANCES-V1 CA-F6 (ADR-052 §13): la pantalla se ve con finance.view; sus cuatro
    // acciones son asignables desde perfiles y la API sigue siendo la autoridad.
    [NavItem(
        "Anticipos de clientes",
        Permission = FinancePermissions.View,
        FeatureKey = ErpCapabilities.CustomersAdvances,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.finance.customerAdvances",
        SortOrder = 20,
        Id = "c5a0f6e1-7b2d-4d94-9a83-1f6c2b8e4a10",
        ParentId = "aea32545-8fbc-4c99-9495-6d2873282dd9",
        RelatedActionPermissionsCsv = FinancePermissions.CustomerAdvancesCreate
            + ","
            + FinancePermissions.CustomerAdvancesApply
            + ","
            + FinancePermissions.CustomerAdvancesReverse
            + ","
            + FinancePermissions.CustomerAdvancesRefund
    )]
    public const string CustomerAdvances = "/finance/customer-advances";

    // NOTA (MAPA-MENU-ERP-SSOT-01): no se agrega grupo "Reportes" — no existe una pantalla de
    // reporte de clientes todavía. Regla del ticket: no crear pantallas nuevas.
}
