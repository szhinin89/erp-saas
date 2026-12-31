import { useCallback, useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { LoadingState, PageShell, TableCard } from "../../../../components/PageShell";
import { ZHBtn, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZHCard } from "../../../../components/zh/ZHCard";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHNumberValue } from "../../../../components/zh/ZHNumberValue";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHTabBar } from "../../../../components/zh/ZHTabBar";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { useI18n } from "../../../../i18n/i18n";
import { formatDate } from "../../../../lib/formatters/dateFormatters";
import { formatApiRequestError } from "../../../lib/apiError";
import {
  SALES_ORDERS_LIST_ROUTE,
  SALES_ORDERS_ROUTE,
  SALES_ORDER_PERMISSIONS,
  salesOrderService,
  type SalesOrderDto,
  type SalesOrderLineDto,
} from "../api/salesOrderService";
import { SalesOrderCancelModal } from "../components/SalesOrderCancelModal";
import { SalesOrderHistory } from "../components/SalesOrderHistory";
import { SalesOrderInvoicePanel } from "../components/SalesOrderInvoicePanel";
import { SalesOrderTotals } from "../components/SalesOrderTotals";
import { SalesOrderStockValue } from "../components/SalesOrderStockValue";
import { useSalesOrderStock } from "../hooks/useSalesOrderStock";
import { SalesOrderStateBadge } from "../components/SalesOrderStateBadge";
import { salesOrderPresentationName, salesOrderTaxLabel } from "../schemas/salesOrderSchema";
import { HELP_KEYS } from "../../../../help";
import "../styles/sales-orders.css";

type TabId = "summary" | "history";

/** Detalle de una Orden de Pedido: valores registrados, historial y acciones del borrador. */
export function SalesOrderDetailPage() {
  const { id = "" } = useParams<{ id: string }>();
  const { t } = useI18n();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  const [order, setOrder] = useState<SalesOrderDto | null>(null);
  const [error, setError] = useState("");
  const [tab, setTab] = useState<TabId>("summary");
  const [cancelling, setCancelling] = useState(false);

  const load = useCallback(async () => {
    setError("");
    try {
      setOrder(await salesOrderService.getById(id));
    } catch (err: unknown) {
      setOrder(null);
      setError(formatApiRequestError(err, { generic: t("sales.orders.detail.error") }));
    }
  }, [id, t]);

  useEffect(() => {
    void load();
  }, [load]);

  const canUpdate = order?.status === "Draft" && canShow(SALES_ORDER_PERMISSIONS.update);
  // Con una factura asociada el pedido queda protegido (el servidor lo exige igualmente).
  const canEdit = canUpdate && order.billing.canEdit;
  const canCancel = canUpdate && order.billing.canCancel;

  return (
    <PageShell
      helpKey={HELP_KEYS.SALES_ORDER_DETAIL}
      kicker={t("sales.orders.title")}
      title={order ? order.orderNumber : t("sales.orders.detail.title")}
      subtitle={order?.customerName}
      action={
        <div className="so-actions">
          <ZHBtn type="button" variant="ghost" onClick={() => navigate(SALES_ORDERS_LIST_ROUTE)}>
            {t("common.back")}
          </ZHBtn>
          {canCancel ? (
            <ZHBtn type="button" variant="destructive" onClick={() => setCancelling(true)}>
              {t("sales.orders.cancel.action")}
            </ZHBtn>
          ) : null}
          {canEdit ? (
            <ZHBtn type="button" onClick={() => navigate(`${SALES_ORDERS_ROUTE}/${order.id}/edit`)}>
              {t("common.edit")}
            </ZHBtn>
          ) : null}
        </div>
      }
    >
      {error ? (
        <>
          <ZHPageNotice variant="error" message={error} />
          <ZHBtn type="button" variant="ghost" onClick={() => void load()}>
            {t("common.retry")}
          </ZHBtn>
        </>
      ) : !order ? (
        <LoadingState />
      ) : (
        <>
          {order.status === "Cancelled" ? (
            <ZHPageNotice
              variant="warning"
              message={t("sales.orders.detail.cancelled")}
              detail={order.cancelledReason ?? undefined}
            />
          ) : null}
          <ZHTabBar<TabId>
            ariaLabel={t("sales.orders.detail.title")}
            tabs={[
              { id: "summary", label: t("sales.orders.detail.summary") },
              { id: "history", label: t("sales.orders.history.title") },
            ]}
            activeTab={tab}
            onChange={setTab}
          />
          {tab === "summary" ? (
            <>
              <SalesOrderInvoicePanel order={order} onChanged={load} />
              <OrderSummary order={order} />
            </>
          ) : (
            <SalesOrderHistory orderId={order.id} version={order.rowVersion} />
          )}
          <SalesOrderCancelModal
            order={order}
            open={cancelling}
            onClose={() => setCancelling(false)}
            onCancelled={setOrder}
          />
        </>
      )}
    </PageShell>
  );
}

function OrderSummary({ order }: { order: SalesOrderDto }) {
  const { t } = useI18n();
  // La existencia es informativa y solo interesa mientras el pedido sigue en borrador.
  const stock = useSalesOrderStock(order.status === "Draft" ? order.lines : []);
  const columns: ZHDataTableColumn<SalesOrderLineDto>[] = [
    {
      key: "item",
      header: t("sales.orders.lines.item"),
      render: (l) => (
        <div className="zh-stack">
          <strong>{l.description}</strong>
          <span className="zh-text-muted">
            {l.warehouseName ?? t("sales.orders.lines.service")} ·{" "}
            {salesOrderPresentationName(l, l.availablePresentations ?? [])}
          </span>
          {l.notes ? <span className="zh-text-muted">{l.notes}</span> : null}
          {order.status === "Draft" ? (
            <SalesOrderStockValue
              stock={stock(order.lines.indexOf(l))}
              presentationName={salesOrderPresentationName(l, l.availablePresentations ?? [])}
              baseName={salesOrderPresentationName(
                { packagingLevelId: null, uomCode: l.baseUomCode },
                l.availablePresentations ?? [],
              )}
            />
          ) : null}
        </div>
      ),
    },
    {
      key: "quantity",
      header: t("sales.orders.lines.quantity"),
      align: "right",
      render: (l) => <ZHNumberValue precision="quantity" value={l.quantity} />,
    },
    {
      key: "price",
      header: t("sales.orders.lines.unitPrice"),
      align: "right",
      render: (l) => <ZHMoneyValue precision="salesUnitPrice" value={l.unitPrice} />,
    },
    {
      key: "discount",
      header: t("sales.orders.lines.discount"),
      align: "right",
      render: (l) => <ZHNumberValue precision="percentage" value={l.discountPct} />,
    },
    {
      key: "total",
      header: t("sales.orders.lines.total"),
      align: "right",
      render: (l) => (
        <div className="so-amount">
          <ZHMoneyValue precision="exactAmount" value={l.taxInclusiveTotal} />
          {l.taxes.map((tax) => (
            <span className="so-line__tax zh-text-muted" key={tax.taxCode}>
              {salesOrderTaxLabel(tax, t)}{" "}
              <ZHMoneyValue precision="exactAmount" value={tax.taxAmount} emphasis="muted" />
            </span>
          ))}
        </div>
      ),
    },
  ];

  // Lo que identifica el estado del pedido primero; el resto en la grilla de resumen.
  const highlights: [string, React.ReactNode][] = [
    [
      "sales.orders.form.referenceTotal",
      <ZHMoneyValue
        key="t"
        precision="money"
        value={order.totals.totalAmount}
        emphasis="grand"
        align="start"
      />,
    ],
    [
      "common.status",
      <div key="s">
        <SalesOrderStateBadge state={order.billing.operationalState} />
      </div>,
    ],
    [
      "sales.orders.field.orderDate",
      <span key="d" className="zh-summary-grid__value">
        {formatDate(order.orderDate)}
      </span>,
    ],
  ];
  const rows: [string, string][] = [
    ["sales.orders.field.customer", `${order.customerName} · ${order.customerTaxId}`],
    ["sales.orders.field.paymentTerm", order.paymentTermName],
    ["sales.orders.field.notes", order.notes ?? "—"],
  ];

  return (
    <div className="zh-stack">
      <ZHCard>
        <ZHGrid cols={1}>
          <ZHGrid cols={3}>
            {highlights.map(([label, value]) => (
              <div className="zh-stack" key={label}>
                <span className="zh-summary-grid__label">{t(label)}</span>
                {value}
              </div>
            ))}
          </ZHGrid>
          <div className="zh-summary-grid">
            {rows.map(([label, value]) => (
              <div key={label}>
                <span className="zh-summary-grid__label">{t(label)}</span>
                <span className="zh-summary-grid__value">{value}</span>
              </div>
            ))}
          </div>
        </ZHGrid>
      </ZHCard>
      <TableCard>
        <ZHDataTable
          columns={columns}
          rows={order.lines}
          rowKey={(l) => l.id}
          showRowNumber
          tableClassName="table--compact table--align-top so-lines-table"
        />
      </TableCard>
      <SalesOrderTotals totals={order.totals} />
    </div>
  );
}
