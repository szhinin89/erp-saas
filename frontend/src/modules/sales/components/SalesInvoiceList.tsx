import type { ReactNode } from "react";
import { ZHField } from "../../../components/zh/ZHForm";
import { ZHFilterBar } from "../../../components/zh/ZHFilterBar";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { useI18n } from "../../../i18n/i18n";
import type { SalesListItemDto } from "../api/salesService";
import {
  SALES_INVOICE_STATUS_FILTERS,
  type SalesInvoiceListState,
} from "../hooks/useSalesInvoiceList";
import { SalesCommercialStatusBadge, SalesElectronicStatusBadge } from "./SalesStatusBadges";
import "../styles/sales-invoice-list.css";

interface SalesInvoiceListProps {
  list: SalesInvoiceListState;
  /** Acciones de cada fila: el listado administrativo y la consulta rápida del POS deciden las suyas. */
  renderActions: (invoice: SalesListItemDto) => ReactNode;
}

/**
 * SALES-POS-WORKSPACE-01 — filtros + grilla de facturas de venta (solo presentación). Estados
 * comercial y SRI en columnas separadas (SALES-ELECTRONIC-STATUS-CLARITY-01); «N°» es solo el
 * índice visual de fila, «Nro. Factura» sigue siendo el identificador funcional
 * (ZH-LISTING-MAIN-ROW-NUMBER-FIX-07). Una consulta fallida nunca se presenta como vacía.
 */
export function SalesInvoiceList({ list, renderActions }: SalesInvoiceListProps) {
  const { t } = useI18n();
  const filtered = Boolean(list.search.trim() || list.status);

  const columns: ZHDataTableColumn<SalesListItemDto>[] = [
    {
      key: "invoiceNumber",
      header: "Nro. Factura",
      render: (inv) => <span className="sales-invoice-list__number zh-font-mono">{inv.invoiceNumber}</span>,
    },
    { key: "date", header: "Fecha", render: (inv) => inv.issueDate },
    { key: "customer", header: "Cliente", render: (inv) => inv.customerName },
    {
      key: "total",
      header: "Total",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (inv) => <ZHMoneyValue value={inv.grandTotal} precision="money" />,
    },
    { key: "lines", header: "Líneas", align: "center", render: (inv) => inv.lineCount },
    {
      key: "status",
      header: t("sales.status.column.commercial"),
      render: (inv) => <SalesCommercialStatusBadge status={inv.status} />,
    },
    {
      key: "electronicStatus",
      header: t("sales.status.column.electronic"),
      render: (inv) => (
        <SalesElectronicStatusBadge emissionType={inv.emissionType} electronicStatus={inv.electronicStatus} />
      ),
    },
    { key: "actions", header: "Acciones", align: "center", render: renderActions },
  ];

  return (
    <div className="sales-invoice-list">
      <ZHFilterBar plain>
        <ZHField label="Buscar" density="compact">
          <ZhTextInput
            value={list.search}
            onChange={(e) => list.setSearch(e.target.value)}
            placeholder="Buscar por número o cliente..."
          />
        </ZHField>
        <ZHField label="Estado" density="compact">
          <ZhSelect className="zh-input" value={list.status} onChange={(e) => list.setStatus(e.target.value)}>
            <option value="">Todos</option>
            {SALES_INVOICE_STATUS_FILTERS.map((s) => (
              <option key={s} value={s}>{t(`sales.status.commercial.${s}`)}</option>
            ))}
          </ZhSelect>
        </ZHField>
      </ZHFilterBar>

      {list.error ? (
        <ZHPageNotice variant="error" message="No se pudo cargar el historial de facturas." detail={list.error} />
      ) : (
        <ZHDataTable
          columns={columns}
          rows={list.items}
          rowKey={(inv) => inv.id}
          loading={list.loading}
          showRowNumber
          rowNumberOffset={(list.page - 1) * list.pageSize}
          tableClassName="table--compact table--neutral"
          emptyMessage={filtered ? "Ninguna factura coincide con los filtros." : "Sin facturas registradas."}
          page={list.page}
          pageSize={list.pageSize}
          onPageChange={list.setPage}
          total={list.total}
        />
      )}
    </div>
  );
}
