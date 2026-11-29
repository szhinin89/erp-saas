import { useCallback, useEffect, useState } from "react";
import { LoadingState, TableCard } from "../../../../components/PageShell";
import { ZHBtn } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../../i18n/i18n";
import { formatDateTime } from "../../../../lib/formatters/dateFormatters";
import { formatApiRequestError } from "../../../lib/apiError";
import { salesOrderService, type SalesOrderHistoryEntryDto } from "../api/salesOrderService";
import { describeSalesOrderChanges } from "../schemas/salesOrderSchema";

/** Historial auditado del pedido: quién, cuándo, qué cambió y por qué. */
export function SalesOrderHistory({ orderId, version }: { orderId: string; version: number }) {
  const { t } = useI18n();
  const [entries, setEntries] = useState<SalesOrderHistoryEntryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      setEntries(await salesOrderService.history(orderId));
    } catch (err: unknown) {
      setError(formatApiRequestError(err, { generic: t("sales.orders.history.error") }));
    } finally {
      setLoading(false);
    }
  }, [orderId, t]);

  useEffect(() => {
    void load();
  }, [load, version]);

  if (loading) return <LoadingState />;
  if (error)
    return (
      <>
        <ZHPageNotice variant="error" message={error} />
        <ZHBtn type="button" variant="ghost" onClick={() => void load()}>
          {t("common.retry")}
        </ZHBtn>
      </>
    );

  const columns: ZHDataTableColumn<SalesOrderHistoryEntryDto>[] = [
    {
      key: "event",
      header: t("sales.orders.history.event"),
      render: (e) => (
        <div className="zh-stack">
          <strong>{t(`sales.orders.history.action.${e.action.toLowerCase()}`)}</strong>
          <span className="zh-text-muted">
            {formatDateTime(e.occurredAtUtc)} · {e.userName}
          </span>
        </div>
      ),
    },
    {
      key: "changes",
      header: t("sales.orders.history.detail"),
      render: (e) => {
        const changes = describeSalesOrderChanges(e, t);
        return (
          <div className="zh-stack">
            {e.reason ? (
              <span>
                {e.action === "InvoiceLinked" ? e.reason : `${t("sales.orders.cancel.reason")}: ${e.reason}`}
              </span>
            ) : null}
            {changes.map((change) => (
              <span key={change}>{change}</span>
            ))}
          </div>
        );
      },
    },
    {
      key: "total",
      header: t("sales.orders.field.total"),
      align: "right",
      render: (e) => <ZHMoneyValue precision="money" value={e.totalAmount} />,
    },
  ];

  return (
    <TableCard>
      <ZHDataTable
        columns={columns}
        rows={entries}
        rowKey={(e) => e.id}
        emptyMessage={t("sales.orders.history.empty")}
        tableClassName="table--align-top"
      />
    </TableCard>
  );
}
