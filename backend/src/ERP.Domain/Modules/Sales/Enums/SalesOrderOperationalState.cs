namespace ERP.Domain.Modules.Sales.Enums;

/// <summary>
/// Estado operativo de la Orden de Pedido para consulta y filtros: combina el estado persistido
/// (<see cref="SalesOrderStatus"/>) con el estado real de su factura vigente. No se persiste.
/// Una factura anulada deja el pedido «sin facturar»; un borrador nunca cuenta como facturado.
/// </summary>
public enum SalesOrderOperationalState
{
    NotInvoiced = 1,
    InvoicingInProgress = 2,
    Invoiced = 3,
    Cancelled = 4,
}

/// <summary>
/// Única definición de la semántica del estado operativo. El filtro del listado la aplica en SQL
/// con estas mismas reglas (SalesOrderRepository.WhereState); una prueba de integración verifica
/// que ambos coinciden sobre todo el conjunto.
/// </summary>
public static class SalesOrderOperationalStates
{
    /// <param name="status">Estado persistido del pedido.</param>
    /// <param name="currentInvoiceStatus">Estado real de la factura vigente (vínculo no liberado); null sin factura.</param>
    public static SalesOrderOperationalState Of(
        SalesOrderStatus status,
        SalesInvoiceStatus? currentInvoiceStatus
    ) =>
        status == SalesOrderStatus.Cancelled ? SalesOrderOperationalState.Cancelled
        : currentInvoiceStatus switch
        {
            SalesInvoiceStatus.Draft => SalesOrderOperationalState.InvoicingInProgress,
            SalesInvoiceStatus.Authorized => SalesOrderOperationalState.Invoiced,
            _ => SalesOrderOperationalState.NotInvoiced,
        };
}
