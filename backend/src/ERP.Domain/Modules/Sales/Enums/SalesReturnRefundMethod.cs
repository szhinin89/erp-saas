namespace ERP.Domain.Modules.Sales.Enums;

/// <summary>
/// Destino del importe de una devolución autorizada. La autorización vigente lo liquida el backend
/// (<see cref="Entities.SalesReturn.SettleRefund"/>): crédito a la CxC de la factura hasta su saldo
/// pendiente y el excedente como anticipo del cliente. <see cref="Cash"/> solo existe en
/// devoluciones históricas: se conserva para leerlas y contabilizarlas, nunca se genera.
/// </summary>
public enum SalesReturnRefundMethod
{
    Cash = 1,
    ReceivableCredit = 2,
    CustomerAdvance = 3,
}
