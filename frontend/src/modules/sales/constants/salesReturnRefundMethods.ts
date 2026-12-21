import type { SalesReturnRefundMethod } from "../api/salesReturnService";

/** Etiqueta del destino de una devolución ("Cash" solo en devoluciones históricas). */
export const REFUND_METHOD_LABELS: Record<SalesReturnRefundMethod, string> = {
  Cash: "Efectivo (Caja)",
  ReceivableCredit: "Crédito a Cuenta por Cobrar",
  CustomerAdvance: "Anticipo del cliente",
};
