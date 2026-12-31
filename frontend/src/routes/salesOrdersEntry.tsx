import { Navigate, useSearchParams } from "react-router-dom";
import { usePermissionsUi } from "../access/usePermissionsUi";
import { SALES_ORDERS_ROUTE, SALES_ORDER_PERMISSIONS } from "../modules/sales/orders/api/salesOrderService";
import { lazyNamedPage } from "./lazyPage";

const SalesOrderListPage = lazyNamedPage(
  () => import("../modules/sales/orders/pages/SalesOrderListPage"),
  "SalesOrderListPage", ["sales"],
);

/** Acceso inicial: quien puede crear registra un pedido de inmediato; `?view=list` pide el listado. */
export function SalesOrdersEntry() {
  const [params] = useSearchParams();
  const { canShow } = usePermissionsUi();
  if (params.get("view") !== "list" && canShow(SALES_ORDER_PERMISSIONS.create))
    return <Navigate to={`${SALES_ORDERS_ROUTE}/new`} replace />;
  return <SalesOrderListPage />;
}
