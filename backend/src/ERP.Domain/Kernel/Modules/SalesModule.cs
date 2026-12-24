using ERP.Domain.Kernel.Attributes;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;

namespace ERP.Domain.Kernel.Modules;

// MENU-MODULE-REORG-01: reorganizado en Operación/Configuración/Reportes. Reporte de Ventas
// (antes ReportsModule) se movió aquí — mismos Ids/rutas/permisos.
// NAVIGATION-OPERATING-CYCLES-03: Cuentas por cobrar se movió a CustomersModule (ciclo cliente,
// no ciclo venta). Caja se fusionó aquí desde CajaModule.
//
// MAPA-MENU-ERP-SSOT-01: Caja se separa de vuelta a su propio módulo de nivel superior
// (TreasuryModule.cs, junto con Destinos financieros — el árbol objetivo agrupa todo lo
// financiero/de tesorería en un solo tile, no dentro de Ventas). El Monitor de comprobantes
// se mueve a SriModule.cs (el árbol objetivo lo agrupa con Facturación electrónica
// bajo un tile "SRI/Comprobantes electrónicos" propio, ya que ambos son sobre el ciclo de vida del
// comprobante electrónico ante el SRI, no una operación de venta en sí). Ventas queda con:
// Punto de venta, Facturas de venta (SALES-POS-WORKSPACE-01), Devoluciones, Reporte de Ventas — igual al
// árbol objetivo. Mismos Ids/rutas/permisos en los módulos nuevos, solo cambia a qué [Module]
// pertenecen.
[Module("sales", Icon = "💰", SortOrder = 70)]
public static class SalesModule
{
    // ── Ventas (MENU-FINAL-STRUCTURE-01: subgrupo renombrado de "Operación" al mismo
    // nombre del módulo) ─────────────────────────────────────────────
    [NavItem(
        "Ventas",
        LabelKey = "app.nav.item.sales.operation",
        SortOrder = 10,
        Id = "e4000000-0000-4000-9000-000000000010",
        // El grupo también debe verse para un perfil que solo gestiona pedidos.
        PermissionsAnyCsv = SalesPermissions.View + "," + SalesOrderPermissions.View
    )]
    public const string OperationGroup = "/sales/operation-group";

    // PEDIDOS-VENTA-V1 F1 (ADR-049, PV-NAV-01) — opción permanente "Gestión de Ventas"; el único
    // documento disponible es la Orden de Pedido. Permisos propios: no usa ni concede sales.*.
    [NavItem(
        "Gestión de Ventas",
        Permission = SalesOrderPermissions.View,
        FeatureKey = ErpCapabilities.SalesOrders,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.sales.orders",
        SortOrder = 5,
        Id = "d1000000-0000-4000-9000-000000000005",
        ParentId = "e4000000-0000-4000-9000-000000000010",
        RelatedActionPermissionsCsv = SalesOrderPermissions.Create
            + ","
            + SalesOrderPermissions.Update
            + ","
            + SalesOrderPermissions.Invoice
            + ","
            + SalesOrderPermissions.ReleaseSelection
    )]
    public const string Orders = "/sales/orders";

    // ADMIN-PERMISSIONS-SSOT-KERNEL-02: Create/Update como acciones relacionadas — a diferencia de
    // CustomersModule.Receivables (mismo permiso base, pero solo lectura), esta pantalla sí crea/
    // edita ventas.
    // ADMIN-PERMISSIONS-ACTION-SCOPE-AUDIT-03: Ride.View/Regenerate (ver/regenerar el RIDE de la
    // factura — useRideActions.ts, consumido desde SalesPage.tsx) tampoco estaban en el catálogo
    // asignable; se agregan aquí (pantalla donde realmente se usan) en vez de crear un NavItem
    // propio para un permiso transversal de borde HTTP sin pantalla propia.
    // SALES-POS-WORKSPACE-01: esta opción (mismo Id, ruta y permisos) queda como «Punto de venta»;
    // el historial de facturas se separó en InvoiceList (/sales/invoices).
    [NavItem(
        "Punto de venta",
        Permission = SalesPermissions.View,
        FeatureKey = ErpCapabilities.SalesInvoicing,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.sales.pos",
        SortOrder = 10,
        Id = "d1000000-0000-4000-9000-000000000001",
        ParentId = "e4000000-0000-4000-9000-000000000010",
        RelatedActionPermissionsCsv = SalesPermissions.Create
            + ","
            + SalesPermissions.Update
            + ","
            + RidePermissions.View
            + ","
            + RidePermissions.Regenerate
    )]
    public const string Invoices = "/sales";

    // SALES-POS-WORKSPACE-01: historial administrativo de facturas de venta, separado del POS.
    // Mismo permiso, capability y entitlement que el Punto de venta; sin permisos nuevos (abrir o
    // reintentar una factura vuelve al POS por /sales?invoiceId=, que conserva sus permisos).
    [NavItem(
        "Facturas de venta",
        Permission = SalesPermissions.View,
        FeatureKey = ErpCapabilities.SalesInvoicing,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.sales.invoices",
        SortOrder = 15,
        Id = "d1000000-0000-4000-9000-000000000006",
        ParentId = "e4000000-0000-4000-9000-000000000010"
    )]
    public const string InvoiceList = "/sales/invoices";

    [NavItem(
        "Devoluciones de venta",
        Permission = SalesPermissions.View,
        FeatureKey = ErpCapabilities.SalesInvoicing,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.sales.returns",
        SortOrder = 20,
        Id = "d1000000-0000-4000-9000-000000000003",
        ParentId = "e4000000-0000-4000-9000-000000000010"
    )]
    public const string Returns = "/sales/returns";

    // MAPA-MENU-ERP-SSOT-01: "Electronic Documents Monitor" se movió a
    // SriModule.ElectronicDocumentsMonitor (mismo Id explícito nuevo, ver comentario allí — antes
    // derivaba su Id automáticamente de module.Code="sales", así que no había un Id previo que
    // preservar). Nueva ruta /sri/electronic-documents/monitor (antes
    // /electronic-documents/monitor, que queda como redirect en el frontend).

    // ── Configuración ────────────────────────────────────────────────
    // PAYMENT-METHOD-ACCOUNT-UI-NAV-01 / DESTINOS-CONTABLES-COBROS-VENTAS-01: "Métodos de Pago"
    // se retiró de aquí — quedaba como una segunda entrada al mismo destino que confundía más de
    // lo que ayudaba (ver decisión del usuario). Única entrada de menú ahora:
    // AccountingModule.SalesCollectionDestinations, bajo Contabilidad > Configuración >
    // Destinos contables > "Cobros de ventas" (mismo Id d1000000-0000-4000-9000-000000000002
    // reutilizado allí, sin generar un ui_nav_items huérfano).

    // MAPA-MENU-ERP-SSOT-01: "Cajas registradoras" y "Preferencias de Caja" se movieron a
    // TreasuryModule (Caja y Bancos > Caja > Configuración) — mismos Ids, ver comentario allí.

    // ── Reportes ─────────────────────────────────────────────────────
    [NavItem(
        "Reportes",
        LabelKey = "app.nav.item.sales.reports",
        SortOrder = 30,
        Id = "e4000000-0000-4000-9000-000000000030",
        PermissionsAnyCsv = SalesPermissions.View
    )]
    public const string ReportsGroup = "/sales/reports-group";

    // Movido desde ReportsModule (antes /reportes/ventas en el grupo "reports" separado) —
    // mismo Id/ruta/permiso, ahora dentro de Ventas → Reportes.
    [NavItem(
        "Reporte de Ventas",
        Permission = SalesPermissions.View,
        FeatureKey = ErpCapabilities.SalesReports,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.reportes.ventas",
        SortOrder = 10,
        Id = "f7000000-0000-4000-9000-000000000001",
        ParentId = "e4000000-0000-4000-9000-000000000030"
    )]
    public const string SalesReport = "/reportes/ventas";
}
