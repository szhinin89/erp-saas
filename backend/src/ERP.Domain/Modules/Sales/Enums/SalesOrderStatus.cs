namespace ERP.Domain.Modules.Sales.Enums;

/// <summary>
/// Estado comercial de la Orden de Pedido (ADR-049, PV-EST-01). Solo existen los estados que alguna
/// operación implementada puede producir; los valores 2 y 3 quedan reservados para Confirmado y
/// Cerrado, que no existen todavía.
/// </summary>
public enum SalesOrderStatus
{
    Draft = 1,
    Cancelled = 4,
}
