namespace ERP.Domain.Kernel.Permissions;

/// <summary>
/// PEDIDOS-VENTA-V1 F1 (ADR-049, TP-12) — permisos de la Orden de Pedido. Independientes de
/// <see cref="SalesPermissions"/>: ninguno concede Facturación ni se concede desde ella. Las claves
/// de fases posteriores se agregan solo cuando exista su operación.
/// </summary>
public static class SalesOrderPermissions
{
    /// <summary>Consultar lista, detalle e historial.</summary>
    public const string View = "sales.orders.view";

    /// <summary>Crear pedidos en borrador y buscar ítems con su precio para prepararlos.</summary>
    public const string Create = "sales.orders.create";

    /// <summary>Editar y cancelar pedidos en borrador.</summary>
    public const string Update = "sales.orders.update";

    /// <summary>Crear la factura de un pedido; exige además crear facturas en Facturación.</summary>
    public const string Invoice = "sales.orders.invoice";

    /// <summary>Liberar el borrador de factura de un pedido, que queda sin poder autorizarse.</summary>
    public const string ReleaseSelection = "sales.orders.selection.release";
}
