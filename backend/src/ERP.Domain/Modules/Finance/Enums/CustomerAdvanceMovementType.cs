namespace ERP.Domain.Modules.Finance.Enums;

/// <summary>
/// ADR-052 §4 — tipos del único libro de movimientos de un anticipo de cliente. Los valores se
/// persisten y los referencian restricciones físicas: no renumerar.
/// </summary>
public enum CustomerAdvanceMovementType
{
    /// <summary>Ingreso original de un anticipo directo (<see cref="CustomerAdvanceOrigin.Direct"/>).</summary>
    Received = 1,

    /// <summary>Aplicación a una cuenta por cobrar (una línea por movimiento).</summary>
    Application = 2,

    ReversalOfApplication = 3,

    /// <summary>Devolución efectiva de dinero al cliente.</summary>
    Refund = 4,

    ReversalOfRefund = 5,

    /// <summary>Anulación administrativa: el dinero nunca fue recibido.</summary>
    SourceCancelled = 6,

    /// <summary>Reversa de un ingreso que realmente se deshizo.</summary>
    IncomeReversed = 7,

    /// <summary>
    /// Saldo inicial de un anticipo originado por una devolución de venta
    /// (<see cref="CustomerAdvanceOrigin.SalesReturn"/>): no es un ingreso de dinero.
    /// </summary>
    SalesReturnCredit = 8,

    /// <summary>
    /// Aplicación directa a una factura de venta al confirmarla (una por factura y anticipo): no
    /// reduce una CxC; su efecto contable forma parte del hecho <c>Sales/InvoiceIssued</c>.
    /// </summary>
    InvoiceApplication = 9,

    /// <summary>Reverso de una aplicación directa a factura, al anular la factura.</summary>
    ReversalOfInvoiceApplication = 10,
}
