import { useEffect, useMemo, useState } from "react";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { formatApiRequestError } from "../../lib/apiError";
import {
  customerAdvanceLookupFacade,
  type CustomerAdvanceListItemDto,
} from "../../finance/facades/customerAdvanceLookupFacade";

/** Permiso de la API de consulta de anticipos (Finance); Ventas no lo concede ni lo sustituye. */
export const CUSTOMER_ADVANCES_VIEW_PERMISSION = "finance.view";

/** Detalle de un anticipo (Finance); exige `finance.view` en su API. */
export const CUSTOMER_ADVANCE_DETAIL_ROUTE = "/finance/customer-advances";

export interface CustomerUsableAdvancesState {
  advances: CustomerAdvanceListItemDto[];
  /** Saldo utilizable por anticipo; null si no se pudo consultar (sin permiso, error o cargando). */
  usableById: Record<string, number> | null;
  loading: boolean;
  error: string | null;
  forbidden: boolean;
}

/**
 * SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipos utilizables del cliente seleccionado para la
 * liquidación de una venta. Solo lee (no reserva saldo); se vuelve a consultar al cambiar de
 * cliente. Sin `finance.view` no consulta e informa la causa.
 */
export function useCustomerUsableAdvances(
  customerId: string | null,
  enabled: boolean,
): CustomerUsableAdvancesState {
  const { canShow } = usePermissionsUi();
  const allowed = canShow(CUSTOMER_ADVANCES_VIEW_PERMISSION);
  const [advances, setAdvances] = useState<CustomerAdvanceListItemDto[]>([]);
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!enabled || !allowed || !customerId) {
      setAdvances([]);
      setLoadedFor(null);
      setError(null);
      return;
    }
    let alive = true;
    setLoading(true);
    setError(null);
    customerAdvanceLookupFacade
      .listUsable(customerId)
      .then((items) => {
        if (!alive) return;
        setAdvances(items);
        setLoadedFor(customerId);
      })
      .catch((err) => {
        if (!alive) return;
        setAdvances([]);
        setLoadedFor(null);
        setError(
          formatApiRequestError(err, {
            offline: "No se pudo consultar los anticipos del cliente.",
            generic: "No se pudo consultar los anticipos del cliente.",
          }),
        );
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [enabled, allowed, customerId]);

  const usableById = useMemo(
    () =>
      loadedFor && loadedFor === customerId
        ? Object.fromEntries(advances.map((a) => [a.id, a.usableAmount]))
        : null,
    [advances, loadedFor, customerId],
  );

  return { advances, usableById, loading, error, forbidden: enabled && !allowed };
}
