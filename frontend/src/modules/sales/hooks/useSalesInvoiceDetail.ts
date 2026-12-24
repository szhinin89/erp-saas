import { useEffect, useState } from "react";
import { salesService, type SalesInvoiceDto } from "../api/salesService";
import { extractErrorText } from "../utils/salesErrorText";

/**
 * SALES-POS-WORKSPACE-01 — detalle de solo lectura de una factura (`salesService.getById`) para la
 * consulta rápida del POS. Muestra el documento persistido tal como lo devuelve el servidor: no
 * recalcula importes ni toca el formulario del POS. Cambiar de factura o desmontar descarta la
 * respuesta pendiente; solo se aplica la de la factura vigente.
 */
export function useSalesInvoiceDetail(invoiceId: string | null) {
  const [invoice, setInvoice] = useState<SalesInvoiceDto | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setInvoice(null);
    setError(null);
    if (!invoiceId) {
      setLoading(false);
      return;
    }
    let current = true;
    setLoading(true);
    salesService
      .getById(invoiceId)
      .then((inv) => {
        if (current) setInvoice(inv);
      })
      .catch((err: unknown) => {
        if (current) setError(extractErrorText(err, "No se pudo cargar la factura."));
      })
      .finally(() => {
        if (current) setLoading(false);
      });
    return () => {
      current = false;
    };
  }, [invoiceId]);

  return { invoice, loading, error };
}
