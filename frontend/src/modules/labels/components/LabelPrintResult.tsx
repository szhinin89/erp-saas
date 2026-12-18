import { useRef } from "react";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHInfoRow } from "../../../components/zh/ZHInfoRow";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { formatDateTime } from "../../../lib/formatters/dateFormatters";
import type { LabelPreparedRow } from "../api/labelsService";
import type { PreparedPrint, PrintDocument } from "../hooks/useLabelPrint";

/** Review of the prepared data (read-only, server-resolved) and the single PDF used for preview, download and print. */
export function LabelPrintResult({ prepared, document, busy, onGenerate }: { prepared: PreparedPrint; document: PrintDocument | null; busy: boolean; onGenerate: () => void }) {
  const { t } = useI18n();
  const frame = useRef<HTMLIFrameElement>(null);
  const { configuration: c, rows, notices } = prepared.result;
  const source = (value: string) => t(`labels.print.source.${value}`);
  const position = (selectionId: string | null) => rows.findIndex(r => r.selectionId === selectionId) + 1;
  const download = () => {
    if (!document) return;
    const link = window.document.createElement("a");
    link.href = document.url; link.download = "etiquetas.pdf";
    link.click();
  };
  const print = () => frame.current?.contentWindow?.print();

  return <>
    <ZHInfoRow label={t("labels.template")} value={`${c.templateName} v${c.versionNumber} · ${source(c.templateSource)}`} />
    <ZHInfoRow label={t("labels.paper")} value={`${c.paperName} · ${source(c.paperSource)}`} />
    <ZHInfoRow label={t("labels.profile")} value={`${c.profileName} · ${c.dpi} DPI · ${source(c.profileSource)}`} />
    <ZHInfoRow label={t("labels.print.totals")} value={t("labels.print.totalsValue").replace("{labels}", String(prepared.result.labelCount)).replace("{pages}", String(prepared.result.pageCount))} />
    <ZHInfoRow label={t("labels.print.resolvedAt")} value={formatDateTime(prepared.result.resolvedAtUtc)} />
    <ZHDataTable<LabelPreparedRow> rows={rows} rowKey={v => v.selectionId} showRowNumber columns={[
      { key: "product", header: t("labels.print.item"), render: v => [v.data.sku, v.data.productName].filter(Boolean).join(" · ") || "—" },
      { key: "brand", header: t("labels.print.brand"), render: v => v.data.brand ?? "—" },
      { key: "presentation", header: t("labels.print.presentation"), render: v => v.data.presentationName ? `${v.data.presentationName}${v.data.baseQuantity ? ` × ${v.data.baseQuantity}` : ""}` : "—" },
      { key: "barcode", header: t("labels.print.barcode"), render: v => v.data.barcodeValue ? `${v.data.barcodeValue} (${v.data.barcodeType ?? ""})` : "—" },
      { key: "price", header: t("labels.print.price"), render: v => v.data.finalPrice === null ? "—" : <ZHMoneyValue value={v.data.finalPrice} precision="salesUnitPrice" currencySymbol={v.data.currencyCode ? `${v.data.currencyCode} ` : ""} /> },
      { key: "copies", header: t("labels.print.copies"), render: v => v.copies },
    ]} />
    {notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.print.notice.${notice.code}`)}${notice.selectionId ? ` (${t("labels.print.row")} ${position(notice.selectionId)})` : ""}`} />)}
    <div className="zh-form-actions">
      <ZHBtn type="button" disabled={busy} onClick={onGenerate}>{t("labels.print.generate")}</ZHBtn>
      <ZHBtn type="button" variant="secondary" disabled={busy || !document} onClick={download}>{t("labels.print.download")}</ZHBtn>
      <ZHBtn type="button" variant="secondary" disabled={busy || !document} onClick={print}>{t("labels.print.print")}</ZHBtn>
    </div>
    {document && <>
      <ZHPageNotice variant="info" message={t("labels.print.printInstructions")} />
      <iframe ref={frame} title={t("labels.design.preview")} src={`${document.url}#toolbar=0&navpanes=0`} width="100%" height="480" />
    </>}
  </>;
}
