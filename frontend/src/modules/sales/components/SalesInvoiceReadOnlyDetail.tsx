import type { ReactNode } from "react";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHInfoRow } from "../../../components/zh/ZHInfoRow";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHNumberValue } from "../../../components/zh/ZHNumberValue";
import { useI18n } from "../../../i18n/i18n";
import { formatDate, formatDateTime } from "../../../lib/formatters/dateFormatters";
import type {
  SalesInvoiceDetailDto,
  SalesInvoiceDto,
  SalesInvoicePaymentDto,
  SalesInvoiceTaxSummaryDto,
} from "../api/salesService";
import { SalesCommercialStatusBadge, SalesElectronicStatusBadge } from "./SalesStatusBadges";

const Row = ({ label, value }: { label: string; value: ReactNode }) => (
  <ZHInfoRow label={label} value={value || value === 0 ? value : "—"} />
);

/**
 * SALES-POS-WORKSPACE-01 — vista de solo lectura de una factura persistida (consulta rápida del
 * POS). Todo valor proviene de `SalesInvoiceDto` tal como lo devolvió el servidor (snapshots e
 * importes declarados, ADR-053): nada se recalcula ni se reinterpreta con la caja actual.
 */
export function SalesInvoiceReadOnlyDetail({ invoice }: { invoice: SalesInvoiceDto }) {
  const { t } = useI18n();
  const isElectronic = invoice.emissionType === "Electronic";
  const hasIce = invoice.totalIce > 0;

  const lineColumns: ZHDataTableColumn<SalesInvoiceDetailDto>[] = [
    { key: "sku", header: "Código", render: (l) => <span className="zh-font-mono">{l.snapshotSku ?? "—"}</span> },
    { key: "description", header: "Descripción", render: (l) => l.description },
    { key: "warehouse", header: "Bodega", render: (l) => l.warehouseName ?? "—" },
    {
      key: "quantity",
      header: "Cantidad",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <><ZHNumberValue value={l.quantity} precision="quantity" /> {l.uomCode}</>,
    },
    {
      key: "unitPrice",
      header: "P. unitario",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <ZHMoneyValue value={l.unitPrice} precision="salesUnitPrice" />,
    },
    {
      key: "discount",
      header: "Descuento",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <ZHMoneyValue value={l.discountAmount} precision="money" />,
    },
    {
      key: "base",
      header: "Base",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <ZHMoneyValue value={l.taxableBase} precision="money" />,
    },
    ...(hasIce
      ? [{
          key: "ice",
          header: "ICE",
          align: "right" as const,
          cellClassName: "zh-table-cell--num",
          render: (l: SalesInvoiceDetailDto) => <ZHMoneyValue value={l.iceAmount} precision="tax" />,
        }]
      : []),
    {
      key: "vat",
      header: "IVA",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <ZHMoneyValue value={l.vatAmount} precision="tax" />,
    },
    {
      key: "total",
      header: "Total",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (l) => <ZHMoneyValue value={l.taxInclusiveTotal} precision="money" />,
    },
  ];

  const paymentColumns: ZHDataTableColumn<SalesInvoicePaymentDto>[] = [
    { key: "method", header: "Forma de cobro", render: (p) => p.paymentMethodName },
    { key: "reference", header: "Referencia", render: (p) => p.reference ?? "—" },
    {
      key: "amount",
      header: "Importe",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (p) => <ZHMoneyValue value={p.amount} precision="money" />,
    },
    {
      key: "tendered",
      header: "Efectivo recibido",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (p) => (p.tenderedAmount != null ? <ZHMoneyValue value={p.tenderedAmount} precision="money" /> : "—"),
    },
    {
      key: "change",
      header: "Vuelto",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (p) => (p.changeAmount != null ? <ZHMoneyValue value={p.changeAmount} precision="money" /> : "—"),
    },
  ];

  const taxColumns: ZHDataTableColumn<SalesInvoiceTaxSummaryDto>[] = [
    { key: "rate", header: "Tarifa", render: (s) => <><ZHNumberValue value={s.rate} precision="fiscalPercentage" />%</> },
    {
      key: "base",
      header: "Base imponible",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (s) => <ZHMoneyValue value={s.taxableBase} precision="money" />,
    },
    {
      key: "amount",
      header: "Impuesto",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (s) => <ZHMoneyValue value={s.taxAmount} precision="tax" />,
    },
  ];

  const advances = invoice.advanceApplications ?? [];

  return (
    <div className="zh-stack" aria-label={`Detalle de factura ${invoice.invoiceNumber}`}>
      <div className="zh-grid zh-grid--2">
        <ZHCard title="Documento">
          <Row label="Nro. Factura" value={<span className="zh-font-mono">{invoice.invoiceNumber}</span>} />
          <Row label="Fecha de emisión" value={formatDate(invoice.issueDate)} />
          <Row label="Tipo de emisión" value={isElectronic ? "Electrónica" : "Física"} />
          <Row label={t("sales.status.column.commercial")} value={<SalesCommercialStatusBadge status={invoice.status} />} />
          {isElectronic && (
            <>
              <Row
                label={t("sales.status.column.electronic")}
                value={<SalesElectronicStatusBadge emissionType={invoice.emissionType} electronicStatus={invoice.electronicStatus} />}
              />
              <Row label="Clave de acceso" value={invoice.accessKey && <span className="zh-code-value">{invoice.accessKey}</span>} />
              <Row label="Autorización" value={invoice.authorizationNumber} />
              <Row label="Fecha de autorización" value={invoice.authorizationDate && formatDateTime(invoice.authorizationDate)} />
            </>
          )}
          <Row label="Condición de pago" value={invoice.paymentTermName} />
          {invoice.dueDate && <Row label="Vencimiento" value={formatDate(invoice.dueDate)} />}
        </ZHCard>
        <ZHCard title="Cliente">
          <Row label="Nombre" value={invoice.customerName} />
          <Row label="Identificación" value={<span className="zh-font-mono">{invoice.customerTaxId}</span>} />
          <Row label="Correo" value={invoice.customerEmail} />
          <Row label="Dirección" value={invoice.customerAddress} />
          {invoice.notes && <Row label="Observaciones" value={invoice.notes} />}
        </ZHCard>
      </div>

      <ZHCard title="Productos">
        <ZHDataTable
          columns={lineColumns}
          rows={[...invoice.lines].sort((a, b) => a.sortOrder - b.sortOrder)}
          rowKey={(l) => l.id}
          showRowNumber
          tableClassName="table--compact table--neutral"
          emptyMessage="La factura no tiene productos."
        />
      </ZHCard>

      <div className="zh-grid zh-grid--2">
        <ZHCard title="Impuestos e importes">
          {invoice.taxSummary.length > 0 && (
            <ZHDataTable
              columns={taxColumns}
              rows={invoice.taxSummary}
              rowKey={(s) => `${s.taxCode}-${s.taxRateCode}`}
              tableClassName="table--compact table--neutral"
            />
          )}
          <Row label="Subtotal sin impuestos" value={<ZHMoneyValue value={invoice.totalWithoutTaxes} precision="money" />} />
          <Row label="Descuento" value={<ZHMoneyValue value={invoice.totalDiscount} precision="money" />} />
          {hasIce && <Row label="ICE" value={<ZHMoneyValue value={invoice.totalIce} precision="tax" />} />}
          <Row label="IVA" value={<ZHMoneyValue value={invoice.totalVat} precision="tax" />} />
          <Row label="Total" value={<ZHMoneyValue value={invoice.grandTotal} precision="money" emphasis="total" />} />
        </ZHCard>
        <ZHCard title="Cobros">
          <ZHDataTable
            columns={paymentColumns}
            rows={invoice.payments ?? []}
            rowKey={(p) => p.id}
            tableClassName="table--compact table--neutral"
            emptyMessage="Sin cobros registrados."
          />
          {advances.map((a) => (
            <Row key={a.id} label="Anticipo aplicado" value={<ZHMoneyValue value={a.amount} precision="money" />} />
          ))}
          {(invoice.paymentSchedule ?? []).map((s) => (
            <Row
              key={s.id}
              label={`Cuota ${s.installmentNumber} — ${formatDate(s.dueDate)}`}
              value={<ZHMoneyValue value={s.amount} precision="money" />}
            />
          ))}
        </ZHCard>
      </div>
    </div>
  );
}
