import { useCallback, useEffect, useState } from "react";
import { salesService, type SalesListItemDto } from "../api/salesService";
import { extractErrorText } from "../utils/salesErrorText";

export const SALES_INVOICE_LIST_PAGE_SIZE = 25;

/** Estados comerciales filtrables (`GET /api/v1/sales?status=`); "" = todos. */
export const SALES_INVOICE_STATUS_FILTERS = ["Draft", "Authorized", "Cancelled"] as const;

/**
 * SALES-POS-WORKSPACE-01 — consulta paginada de facturas de venta, compartida por el listado
 * administrativo (`/sales/invoices`) y la consulta rápida del POS. Reutiliza
 * `salesService.list(search, status, page, pageSize)`; no tiene estado del POS.
 *
 * - Cambiar búsqueda o estado reinicia la página a 1.
 * - Solo la respuesta de la consulta más reciente se aplica: una respuesta anterior (filtro,
 *   página o desmontaje posterior) se descarta.
 * - Un fallo se informa en `error` y nunca se presenta como listado vacío.
 */
export function useSalesInvoiceList(pageSize = SALES_INVOICE_LIST_PAGE_SIZE) {
  const [search, setSearchValue] = useState("");
  const [status, setStatusValue] = useState("");
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<SalesListItemDto[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState(0);

  useEffect(() => {
    // Cada consulta es vigente hasta que la siguiente (o el desmontaje) la invalida.
    let current = true;
    const isCurrent = () => current;
    setLoading(true);
    setError(null);
    salesService
      .list(search || undefined, status || undefined, page, pageSize)
      .then((r) => {
        if (!isCurrent()) return;
        setItems(r.items);
        setTotal(r.total);
      })
      .catch((err: unknown) => {
        if (!isCurrent()) return;
        setItems([]);
        setTotal(0);
        setError(extractErrorText(err, "No se pudo cargar el listado de facturas."));
      })
      .finally(() => {
        if (isCurrent()) setLoading(false);
      });
    return () => {
      // Desmontaje o nueva consulta: ninguna respuesta pendiente alcanza el estado vigente.
      current = false;
    };
  }, [search, status, page, pageSize, reloadKey]);

  const setSearch = useCallback((value: string) => {
    setPage(1);
    setSearchValue(value);
  }, []);

  const setStatus = useCallback((value: string) => {
    setPage(1);
    setStatusValue(value);
  }, []);

  const refresh = useCallback(() => setReloadKey((k) => k + 1), []);

  return { items, total, page, pageSize, search, status, loading, error, setSearch, setStatus, setPage, refresh };
}

export type SalesInvoiceListState = ReturnType<typeof useSalesInvoiceList>;
