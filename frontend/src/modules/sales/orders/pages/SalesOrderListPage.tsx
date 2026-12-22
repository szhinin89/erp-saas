import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { PageShell, PageToolbar, TableCard } from "../../../../components/PageShell";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHFilterBar } from "../../../../components/zh/ZHFilterBar";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZhDateInput, ZhSelect, ZhTextInput } from "../../../../components/zh/inputs";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { useI18n } from "../../../../i18n/i18n";
import { formatDate } from "../../../../lib/formatters/dateFormatters";
import { formatApiRequestError } from "../../../lib/apiError";
import {
  SALES_ORDERS_ROUTE,
  SALES_ORDER_PERMISSIONS,
  salesOrderService,
  type SalesOrderListFilters,
  type SalesOrderListItemDto,
} from "../api/salesOrderService";
import { SalesOrderStateBadge } from "../components/SalesOrderStateBadge";
import { SALES_ORDER_STATES } from "../schemas/salesOrderSchema";
import { HELP_KEYS } from "../../../../help";
import "../styles/sales-orders.css";

const PAGE_SIZE = 25;
const SEARCH_DELAY_MS = 300;

/** Gestión de Ventas: listado de Órdenes de Pedido de la sucursal activa. */
export function SalesOrderListPage() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  const [items, setItems] = useState<SalesOrderListItemDto[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [filters, setFilters] = useState<SalesOrderListFilters>({});
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const version = useRef(0);

  const applyFilters = (patch: SalesOrderListFilters) => {
    setFilters((current) => ({ ...current, ...patch }));
    setPage(1);
  };

  useEffect(() => {
    const term = search.trim();
    if ((filters.search ?? "") === term) return;
    const timer = setTimeout(() => applyFilters({ search: term }), SEARCH_DELAY_MS);
    return () => clearTimeout(timer);
  }, [search, filters.search]);

  const fetchList = useCallback(async () => {
    const request = ++version.current;
    setLoading(true);
    setError("");
    try {
      const result = await salesOrderService.list(page, PAGE_SIZE, filters);
      if (request !== version.current) return;
      setItems(result.items);
      setTotal(result.total);
    } catch (err: unknown) {
      if (request !== version.current) return;
      setItems([]);
      setTotal(0);
      setError(formatApiRequestError(err, { generic: t("sales.orders.list.error") }));
    } finally {
      if (request === version.current) setLoading(false);
    }
  }, [page, filters, t]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  // Pedido y cliente agrupados, luego total y estado: legibles en móvil sin desplazar.
  const columns: ZHDataTableColumn<SalesOrderListItemDto>[] = [
    {
      key: "order",
      header: t("sales.orders.field.order"),
      render: (o) => (
        <div className="zh-stack">
          <strong>{o.orderNumber}</strong>
          <span>{o.customerName}</span>
          <span className="zh-text-muted">{o.customerTaxId}</span>
          <div>
            <ZHBtn
              type="button"
              variant="ghost"
              size="sm"
              aria-label={`${t("common.view")} ${o.orderNumber}`}
              onClick={() => navigate(`${SALES_ORDERS_ROUTE}/${o.id}`)}
            >
              {t("common.view")}
            </ZHBtn>
          </div>
        </div>
      ),
    },
    {
      key: "total",
      header: t("sales.orders.field.total"),
      align: "right",
      render: (o) => <ZHMoneyValue precision="money" value={o.totalAmount} emphasis="strong" />,
    },
    {
      // Un único estado operativo; facturado muestra además el número oficial de la factura.
      key: "status",
      header: t("common.status"),
      render: (o) => (
        <div className="zh-stack">
          <div>
            <SalesOrderStateBadge state={o.billing.operationalState} />
          </div>
          {o.billing.operationalState === "Invoiced" && o.billing.invoiceNumber ? (
            <span className="zh-text-muted">{o.billing.invoiceNumber}</span>
          ) : null}
        </div>
      ),
    },
    {
      key: "date",
      header: t("sales.orders.field.orderDate"),
      render: (o) => formatDate(o.orderDate),
    },
    {
      key: "lines",
      header: t("sales.orders.field.lines"),
      align: "right",
      render: (o) => o.lineCount,
    },
  ];

  return (
    <PageShell
      helpKey={HELP_KEYS.SALES_ORDERS_OVERVIEW}
      kicker={t("sales.orders.kicker")}
      title={t("sales.orders.title")}
      subtitle={t("sales.orders.list.subtitle")}
      action={
        canShow(SALES_ORDER_PERMISSIONS.create) ? (
          <ZHBtn type="button" onClick={() => navigate(`${SALES_ORDERS_ROUTE}/new`)}>
            {t("sales.orders.new")}
          </ZHBtn>
        ) : undefined
      }
    >
      {error ? (
        <>
          <ZHPageNotice variant="error" message={error} />
          <ZHBtn type="button" variant="ghost" onClick={() => void fetchList()}>
            {t("common.retry")}
          </ZHBtn>
        </>
      ) : null}
      <TableCard>
        <PageToolbar>
          <ZHFilterBar
            plain
            clearLabel={t("sales.orders.filters.reset")}
            onClear={() => {
              setSearch("");
              setFilters({});
              setPage(1);
            }}
          >
            <ZHField
              className="zh-filterbar__field--grow"
              label={t("sales.orders.filters.search")}
            >
              <ZhTextInput
                className="zh-input"
                maxLength={100}
                placeholder={t("sales.orders.filters.searchPlaceholder")}
                value={search}
                onChange={(event) => setSearch(event.target.value)}
              />
            </ZHField>
            <ZHField className="zh-filterbar__field" label={t("common.status")}>
              <ZhSelect
                value={filters.state ?? ""}
                onChange={(event) => applyFilters({ state: event.target.value })}
              >
                <option value="">{t("sales.orders.filters.all")}</option>
                {SALES_ORDER_STATES.map((state) => (
                  <option key={state} value={state}>
                    {t(`sales.orders.state.${state}`)}
                  </option>
                ))}
              </ZhSelect>
            </ZHField>
            <ZHField className="zh-filterbar__field" label={t("sales.orders.filters.fromDate")}>
              <ZhDateInput
                value={filters.fromDate ?? ""}
                max={filters.toDate || undefined}
                onChange={(event) => applyFilters({ fromDate: event.target.value })}
              />
            </ZHField>
            <ZHField className="zh-filterbar__field" label={t("sales.orders.filters.toDate")}>
              <ZhDateInput
                value={filters.toDate ?? ""}
                min={filters.fromDate || undefined}
                onChange={(event) => applyFilters({ toDate: event.target.value })}
              />
            </ZHField>
          </ZHFilterBar>
        </PageToolbar>
        <ZHDataTable
          columns={columns}
          rows={items}
          rowKey={(o) => o.id}
          loading={loading}
          showRowNumber
          rowNumberOffset={(page - 1) * PAGE_SIZE}
          emptyMessage={t("sales.orders.list.empty")}
          tableClassName="table--align-top so-list-table"
          page={page}
          pageSize={PAGE_SIZE}
          onPageChange={setPage}
          total={total}
        />
      </TableCard>
    </PageShell>
  );
}
