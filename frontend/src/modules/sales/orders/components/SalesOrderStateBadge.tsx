import { Badge } from "../../../../components/PageShell";
import { useI18n } from "../../../../i18n/i18n";
import type { SalesOrderOperationalState } from "../schemas/salesOrderSchema";
import { SALES_ORDER_STATE_VARIANTS } from "../schemas/salesOrderSchema";

/** Presenta el estado operativo que devuelve el servidor; no lo calcula. */
export function SalesOrderStateBadge({ state }: { state: SalesOrderOperationalState }) {
  const { t } = useI18n();
  return <Badge variant={SALES_ORDER_STATE_VARIANTS[state]} label={t(`sales.orders.state.${state}`)} />;
}
