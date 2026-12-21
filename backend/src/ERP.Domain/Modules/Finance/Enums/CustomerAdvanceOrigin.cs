namespace ERP.Domain.Modules.Finance.Enums;

/// <summary>
/// ADR-052 — origen del saldo de un anticipo de cliente. Determina su movimiento inicial y qué
/// datos lo respaldan. Los valores se persisten y los referencian restricciones físicas: no
/// renumerar.
/// </summary>
public enum CustomerAdvanceOrigin
{
    /// <summary>Dinero recibido del cliente: medio de pago y caja o banco destino.</summary>
    Direct = 1,

    /// <summary>
    /// Saldo a favor por una devolución de venta: sin medio de pago ni ingreso monetario, ligado a
    /// la factura, la devolución y, cuando existe, su nota de crédito.
    /// </summary>
    SalesReturn = 2,
}
