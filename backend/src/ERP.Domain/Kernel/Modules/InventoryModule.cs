using ERP.Domain.Kernel.Attributes;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;

namespace ERP.Domain.Kernel.Modules;

// MENU-MODULE-REORG-01: reorganizado en Operación/Configuración/Reportes — el catálogo de
// productos se movió a ProductsModule (módulo propio "Productos y servicios").
// MAPA-MENU-ERP-SSOT-01: orden de items ajustado a Bodegas/Kardex/Ajustes/Transferencias (antes
// Transferencias iba antes que Ajustes) para coincidir con el árbol objetivo; SortOrder del
// módulo actualizado para su posición en el árbol de 12 módulos de nivel superior.
[Module("inventory", Icon = "🏭", SortOrder = 60)]
public static class InventoryModule
{
    // ── Inventario (MENU-FINAL-STRUCTURE-01: subgrupo renombrado de "Operación" al mismo
    // nombre del módulo) ─────────────────────────────────────────────
    [NavItem(
        "Inventario",
        LabelKey = "app.nav.item.inventory.operation",
        SortOrder = 10,
        Id = "e2000000-0000-4000-9000-000000000010",
        PermissionsAnyCsv = InventoryPermissions.WarehousesView
            + ","
            + InventoryPermissions.StockView
            + ","
            + InventoryPermissions.StockManage
            + ","
            + InventoryPermissions.AdjustmentsView
            + ","
            + InventoryPermissions.PendingCostsView
    )]
    public const string OperationGroup = "/inventory/operation-group";

    [NavItem(
        "Bodegas",
        Permission = InventoryPermissions.WarehousesView,
        FeatureKey = ErpCapabilities.InventoryStock,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.warehouses",
        SortOrder = 10,
        Id = "a1000000-0000-4000-9000-000000000002",
        ParentId = "e2000000-0000-4000-9000-000000000010",
        RelatedActionPermissionsCsv = InventoryPermissions.WarehousesCreate
            + ","
            + InventoryPermissions.WarehousesUpdate
            + ","
            + InventoryPermissions.WarehousesDelete
    )]
    public const string Warehouses = "/inventory/warehouses";

    // Nombre visible: "Kardex" — existencias y movimientos de inventario (mismo Id/ruta/permiso).
    [NavItem(
        "Kardex",
        Permission = InventoryPermissions.StockView,
        FeatureKey = ErpCapabilities.InventoryStock,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.kardex",
        SortOrder = 20,
        Id = "a1000000-0000-4000-9000-000000000040",
        ParentId = "e2000000-0000-4000-9000-000000000010"
    )]
    public const string Kardex = "/inventory/kardex";

    // INVENTORY-ADJUSTMENTS-02: ajustes de inventario (Ingreso/Egreso) con líneas por ítem y
    // motivo administrable — mismo grupo "Inventario" que Bodegas/Historial/Transferencias.
    [NavItem(
        "Ajustes de inventario",
        Permission = InventoryPermissions.AdjustmentsView,
        FeatureKey = ErpCapabilities.InventoryAdjustments,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.adjustments",
        SortOrder = 30,
        ParentId = "e2000000-0000-4000-9000-000000000010",
        RelatedActionPermissionsCsv = InventoryPermissions.AdjustmentsCreate
            + ","
            + InventoryPermissions.AdjustmentsUpdate
            + ","
            + InventoryPermissions.AdjustmentsConfirm
            + ","
            + InventoryPermissions.AdjustmentsCancel
    )]
    public const string Adjustments = "/inventory/adjustments";

    [NavItem(
        "Transferencias entre bodegas",
        Permission = InventoryPermissions.StockManage,
        FeatureKey = ErpCapabilities.InventoryTransfers,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.transfers",
        SortOrder = 40,
        ParentId = "e2000000-0000-4000-9000-000000000010"
    )]
    public const string Transfers = "/inventory/transfers";

    // ACCOUNTING-12B: ventas con costo pendiente (SaleCostObligation). Solo lectura: la
    // regularización es automática; las acciones enlazan a Compras/Ajustes con sus propios permisos.
    [NavItem(
        "Costos pendientes",
        Permission = InventoryPermissions.PendingCostsView,
        FeatureKey = ErpCapabilities.InventoryStock,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.pending-costs",
        SortOrder = 50,
        ParentId = "e2000000-0000-4000-9000-000000000010"
    )]
    public const string PendingCosts = "/inventory/pending-costs";

    // ── Configuración ────────────────────────────────────────────────
    [NavItem(
        "Configuración",
        LabelKey = "app.nav.item.inventory.configuration",
        SortOrder = 20,
        Id = "e2000000-0000-4000-9000-000000000020",
        PermissionsAnyCsv = InventoryPermissions.AdjustmentReasonsView
    )]
    public const string ConfigurationGroup = "/inventory/configuration-group";

    // INVENTORY-ADJUSTMENTS-02: catálogo administrable de motivos de ajuste de inventario.
    [NavItem(
        "Motivos de ajuste",
        Permission = InventoryPermissions.AdjustmentReasonsView,
        FeatureKey = ErpCapabilities.InventoryAdjustments,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.inventory.adjustment-reasons",
        SortOrder = 20,
        ParentId = "e2000000-0000-4000-9000-000000000020",
        RelatedActionPermissionsCsv = InventoryPermissions.AdjustmentReasonsManage
    )]
    public const string AdjustmentReasons = "/inventory/adjustment-reasons";

    // ── Reportes ─────────────────────────────────────────────────────
    [NavItem(
        "Reportes",
        LabelKey = "app.nav.item.inventory.reports",
        SortOrder = 30,
        Id = "e2000000-0000-4000-9000-000000000030",
        PermissionsAnyCsv = InventoryPermissions.StockView
    )]
    public const string ReportsGroup = "/inventory/reports-group";

    // Movido desde ReportsModule (antes /reportes/stock en el grupo "reports" separado) —
    // mismo Id/ruta/permiso, ahora dentro de Inventario → Reportes.
    [NavItem(
        "Reporte de Inventario",
        Permission = InventoryPermissions.StockView,
        FeatureKey = ErpCapabilities.InventoryReports,
        RequiresExternalEntitlement = true,
        LabelKey = "app.nav.item.reportes.stock",
        SortOrder = 10,
        Id = "f7000000-0000-4000-9000-000000000002",
        ParentId = "e2000000-0000-4000-9000-000000000030"
    )]
    public const string StockReport = "/reportes/stock";
}
