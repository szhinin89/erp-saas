import { Route } from "react-router-dom";
import { lazyNamedPage } from "./lazyPage";

const SalesOrderListPage = lazyNamedPage(
  () => import("../modules/sales/orders/pages/SalesOrderListPage"),
  "SalesOrderListPage", ["sales"],
);
const SalesOrderFormPage = lazyNamedPage(
  () => import("../modules/sales/orders/pages/SalesOrderFormPage"),
  "SalesOrderFormPage", ["sales"],
);
const SalesOrderDetailPage = lazyNamedPage(
  () => import("../modules/sales/orders/pages/SalesOrderDetailPage"),
  "SalesOrderDetailPage", ["sales"],
);

/** Gestión de Ventas → Órdenes de Pedido: se incluyen en `catalogRoutes`. */
export const salesOrderRoutes = [
  <Route key="sales-orders" path="/sales/orders" element={<SalesOrderListPage />} />,
  <Route key="sales-orders-new" path="/sales/orders/new" element={<SalesOrderFormPage />} />,
  <Route key="sales-orders-detail" path="/sales/orders/:id" element={<SalesOrderDetailPage />} />,
  <Route key="sales-orders-edit" path="/sales/orders/:id/edit" element={<SalesOrderFormPage />} />,
];
