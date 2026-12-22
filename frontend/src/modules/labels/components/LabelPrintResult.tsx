import { useRef, type ReactNode } from "react";
import { ZHBtn, ZHFormSection } from "../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHInfoRow } from "../../../components/zh/ZHInfoRow";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { formatDateTime } from "../../../lib/formatters/dateFormatters";
import type { LabelPreparedRow } from "../api/labelsService";
import type { PreparedPrint, PrintDocument } from "../hooks/useLabelPrint";
import { countText } from "../labelCounts";

/** Step 3: review of the prepared data (read-only, server-resolved). */
export function LabelPrintReview({ prepared }: { prepared: PreparedPrint }) {
  const { t } = useI18n();
  const { configuration: c, rows, notices } = prepared.result;
  const requested = prepared.request;
  const source = (value: string) => t(`labels.print.source.${value}`);
  const position = (selectionId: string | null) => rows.findIndex(r => r.selectionId === selectionId) + 1;
  return <div className="lbl-summary lbl-review" aria-label={t("labels.print.review")}>
    <h4 className="zh-section-title">{t("labels.print.review")}</h4>
    <div className="lbl-print-review-summary">
    {(c.templateSource !== "Explicit" || requested.templateId !== c.templateId || requested.templateVersionId !== c.templateVersionId) && <ZHInfoRow label={t("labels.template")} value={`${c.templateName} v${c.versionNumber} · ${source(c.templateSource)}`} />}
    {(c.paperSource !== "Explicit" || requested.paperFormatId !== c.paperFormatId) && <ZHInfoRow label={t("labels.paper")} value={`${c.paperName} · ${source(c.paperSource)}`} />}
    {(c.profileSource !== "Explicit" || requested.profileName !== c.profileName || requested.dpi !== c.dpi) && <ZHInfoRow label={t("labels.profile")} value={`${c.profileName} · ${c.dpi} DPI · ${source(c.profileSource)}`} />}
    <ZHInfoRow label={t("labels.print.totals")} value={t("labels.print.totalsValue").replace("{labels}", countText(t, "label", prepared.result.labelCount)).replace("{pages}", countText(t, "page", prepared.result.pageCount))} />
    <span className="zh-text-muted zh-text-xs">{t("labels.print.resolvedAt")}: {formatDateTime(prepared.result.resolvedAtUtc)}</span>
    </div>
    {notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.print.notice.${notice.code}`)}${notice.selectionId ? ` (${t("labels.print.row")} ${position(notice.selectionId)})` : ""}`} />)}
    <ZHDataTable<LabelPreparedRow> rows={rows} rowKey={v => v.selectionId} showRowNumber tableClassName="table--compact table--align-top lbl-review-table" columns={([
      // Server-resolved values only; narrow layouts retain a label for each field.
      { key: "product", header: t("labels.print.item"), render: v => <div className="lbl-summary">
        <ZHDataValue variant="strong">{[v.data.sku, v.data.productName].filter(Boolean).join(" · ") || "—"}</ZHDataValue>
        {v.data.brand && <ZHDataValue variant="muted">{v.data.brand}</ZHDataValue>}
      </div> },
      { key: "presentation", header: t("labels.print.presentation"), render: v => <ZHDataValue>{v.data.presentationName ? `${v.data.presentationName}${v.data.baseQuantity ? ` × ${v.data.baseQuantity}` : ""}` : "—"}</ZHDataValue> },
      { key: "barcode", header: t("labels.print.barcode"), render: v => <ZHDataValue variant="code">{v.data.barcodeValue ? `${v.data.barcodeValue}${v.data.barcodeType ? ` (${v.data.barcodeType})` : ""}` : t("labels.print.noBarcode")}</ZHDataValue> },
      { key: "price", header: `${t("labels.print.price")} USD`, align: "right", render: v => <div className="lbl-summary">
        {v.data.finalPrice === null ? <ZHDataValue variant="muted">—</ZHDataValue> : <ZHMoneyValue value={v.data.finalPrice} precision="salesUnitPrice" currencySymbol={v.data.currencyCode ? `${v.data.currencyCode} ` : ""} />}
      </div> },
      { key: "copies", header: t("labels.print.copies"), align: "right", render: v => <ZHDataValue>{v.copies === 1 ? t("labels.print.copyCount") : t("labels.print.copiesCount").replace("{n}", String(v.copies))}</ZHDataValue> },
    ] satisfies ZHDataTableColumn<LabelPreparedRow>[]).map(column => ({ ...column, render: (v: LabelPreparedRow) => <><span className="lbl-review-mobile-column zh-text-muted zh-text-xs">{column.header}</span>{column.render(v)}</> }))} />
  </div>;
}

/** Step 4: the single PDF (one Blob/URL) used for preview, download and print. */
export function LabelPrintDocument({ document, busy, generating, onGenerate, canGenerate, prepareAction, title, description }: { document: PrintDocument | null; busy: boolean; generating: boolean; onGenerate: () => void; canGenerate: boolean; prepareAction: ReactNode; title: string; description: string }) {
  const { t } = useI18n();
  const frame = useRef<HTMLIFrameElement>(null);
  const download = () => {
    if (!document) return;
    const link = window.document.createElement("a");
    link.href = document.url; link.download = "etiquetas.pdf";
    link.click();
  };
  const print = () => frame.current?.contentWindow?.print();
  return <>
    <ZHFormSection title={title} description={description}>
      {generating && <p className="zh-text-muted" role="status">{t("labels.print.generating")}</p>}
      {document && <>
        <ZHPageNotice variant="info" message={t("labels.print.printInstructions")} />
        <iframe ref={frame} className="lbl-pdf" title={t("labels.design.preview")} src={`${document.url}#toolbar=0&navpanes=0`} />
      </>}
    </ZHFormSection>
    <div className="pg-actions-bar lbl-print-actions"><div className="pg-actions-buttons">
      {prepareAction}
      <ZHBtn type="button" variant={document ? "secondary" : "primary"} icon="picture_as_pdf" disabled={busy || !canGenerate} onClick={onGenerate}>{t("labels.print.generate")}</ZHBtn>
      <ZHBtn type="button" variant="secondary" icon="download" disabled={busy || !document} onClick={download}>{t("labels.print.download")}</ZHBtn>
      <ZHBtn type="button" variant={document ? "primary" : "secondary"} icon="print" disabled={busy || !document} onClick={print}>{t("labels.print.print")}</ZHBtn>
    </div></div>
  </>;
}
