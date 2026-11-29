import { useEffect, useState } from "react";
import { salesOrderService, type SalesInvoiceOrderOriginDto } from "../api/salesOrderService";

/**
 * Pedido que originó la factura abierta en Facturación. Una venta directa no tiene origen y su
 * pantalla no cambia. La protección de los datos comerciales la exige además el servidor.
 */
export function useSalesInvoiceOrderOrigin(invoiceId: string | undefined) {
  const [answer, setAnswer] = useState<{ id: string; origin: SalesInvoiceOrderOriginDto | null }>();

  useEffect(() => {
    if (!invoiceId) return;
    let current = true;
    Promise.resolve(salesOrderService.originByInvoice(invoiceId))
      .then((origin) => {
        if (current) setAnswer({ id: invoiceId, origin: origin?.orderId ? origin : null });
      })
      .catch(() => {
        if (current) setAnswer({ id: invoiceId, origin: null });
      });
    return () => {
      current = false;
    };
  }, [invoiceId]);

  const origin = invoiceId && answer?.id === invoiceId ? answer.origin : null;
  return { origin, locked: !!origin, released: !!origin?.released };
}
