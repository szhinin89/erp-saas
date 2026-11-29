import { useNavigate } from "react-router-dom";
import { ZHBtn } from "../../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { useI18n } from "../../../../i18n/i18n";
import {
  SALES_ORDERS_ROUTE,
  SALES_ORDER_PERMISSIONS,
  type SalesInvoiceOrderOriginDto,
} from "../api/salesOrderService";
import "../styles/sales-orders.css";

/** Origen compacto en Facturación («Origen: PED-… · Ver pedido»), con acceso al pedido si se puede consultar. */
export function SalesInvoiceOrderOrigin({ origin }: { origin: SalesInvoiceOrderOriginDto | null }) {
  return origin ? <OriginNotice origin={origin} /> : null;
}

function OriginNotice({ origin }: { origin: SalesInvoiceOrderOriginDto }) {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  return (
    <div className="sf-sidebar__section">
      <p
        className="so-origin"
        title={origin.released ? undefined : t("sales.orders.origin.locked")}
      >
        <span className="zh-text-muted">{t("sales.orders.origin.title")}</span>
        <strong>{origin.orderNumber}</strong>
        {canShow(SALES_ORDER_PERMISSIONS.view) ? (
          <>
            <span className="zh-text-muted" aria-hidden="true">
              ·
            </span>
            <ZHBtn
              type="button"
              variant="ghost"
              size="xs"
              onClick={() => navigate(`${SALES_ORDERS_ROUTE}/${origin.orderId}`)}
            >
              {t("sales.orders.origin.open")}
            </ZHBtn>
          </>
        ) : null}
      </p>
      {origin.released ? (
        <ZHPageNotice variant="warning" message={t("sales.orders.origin.released")} />
      ) : null}
    </div>
  );
}
