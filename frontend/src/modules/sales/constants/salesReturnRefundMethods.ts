import type { SalesReturnRefundMethod } from "../api/salesReturnService";

/** Etiqueta del destino de una devolución ("Cash" solo en devoluciones históricas). */
export const REFUND_METHOD_LABELS: Record<SalesReturnRefundMethod, string> = {
  Cash: "Efectivo (Caja)",
  ReceivableCredit: "Crédito a Cuenta por Cobrar",
  CustomerAdvance: "Anticipo del cliente",
};

/**
 * Efecto persistido de cada destino en una devolución autorizada (`refundAllocations`): distingue la
 * reducción de la CxC de la factura del anticipo generado a favor del cliente.
 */
export const REFUND_SETTLEMENT_EFFECT_LABELS: Record<SalesReturnRefundMethod, string> = {
  Cash: "Reembolso en efectivo registrado en caja",
  ReceivableCredit: "Reduce el saldo de la cuenta por cobrar de la factura",
  CustomerAdvance: "Genera un anticipo a favor del cliente",
};
