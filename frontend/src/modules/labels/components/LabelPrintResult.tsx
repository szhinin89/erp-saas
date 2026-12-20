import { useRef } from "react";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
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
  const source = (value: string) => t(`labels.print.source.${value}`);
  const position = (selectionId: string | null) => rows.findIndex(r => r.selectionId === selectionId) + 1;
  return <div className="lbl-summary lbl-review" aria-label={t("labels.print.review")}>
    <h4 className="zh-section-title">{t("labels.print.review")}</h4>
    <ZHInfoRow label={t("labels.template")} value={`${c.templateName} v${c.versionNumber} · ${source(c.templateSource)}`} />
    <ZHInfoRow label={t("labels.paper")} value={`${c.paperName} · ${source(c.paperSource)}`} />
    <ZHInfoRow label={t("labels.profile")} value={`${c.profileName} · ${c.dpi} DPI · ${source(c.profileSource)}`} />
    <ZHInfoRow label={t("labels.print.totals")} value={t("labels.print.totalsValue").replace("{labels}", countText(t, "label", prepared.result.labelCount)).replace("{pages}", countText(t, "page", prepared.result.pageCount))} />
    <ZHInfoRow label={t("labels.print.resolvedAt")} value={formatDateTime(prepared.result.resolvedAtUtc)} />
    {notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.print.notice.${notice.code}`)}${notice.selectionId ? ` (${t("labels.print.row")} ${position(notice.selectionId)})` : ""}`} />)}
    <ZHDataTable<LabelPreparedRow> rows={rows} rowKey={v => v.selectionId} showRowNumber tableClassName="table--compact table--align-top" columns={[
      // Grouped by meaning (ZH-DS-TABLE-DENSITY-01): every resolved value stays visible at 390 px without horizontal scrolling.
      { key: "product", header: t("labels.print.reviewProduct"), render: v => <div className="lbl-summary">
        <ZHDataValue variant="strong">{[v.data.sku, v.data.productName].filter(Boolean).join(" · ") || "—"}</ZHDataValue>
        <ZHDataValue variant="muted">{[v.data.presentationName ? `${v.data.presentationName}${v.data.baseQuantity ? ` × ${v.data.baseQuantity}` : ""}` : null, v.data.brand].filter(Boolean).join(" · ") || "—"}</ZHDataValue>
        <ZHDataValue variant="code">{v.data.barcodeValue ? `${v.data.barcodeValue} (${v.data.barcodeType ?? ""})` : t("labels.print.noBarcode")}</ZHDataValue>
      </div> },
      { key: "price", header: t("labels.print.priceCopies"), align: "right", render: v => <div className="lbl-summary">
        {v.data.finalPrice === null ? <ZHDataValue variant="muted">—</ZHDataValue> : <ZHMoneyValue value={v.data.finalPrice} precision="salesUnitPrice" currencySymbol={v.data.currencyCode ? `${v.data.currencyCode} ` : ""} />}
        <ZHDataValue variant="muted">{v.copies === 1 ? t("labels.print.copyCount") : t("labels.print.copiesCount").replace("{n}", String(v.copies))}</ZHDataValue>
      </div> },
    ]} />
  </div>;
}

/** Step 4: the single PDF (one Blob/URL) used for preview, download and print. */
export function LabelPrintDocument({ document, busy, generating, onGenerate }: { document: PrintDocument | null; busy: boolean; generating: boolean; onGenerate: () => void }) {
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
    <div className="lbl-actions">
      <ZHBtn type="button" variant={document ? "secondary" : "primary"} icon="picture_as_pdf" disabled={busy} onClick={onGenerate}>{t("labels.print.generate")}</ZHBtn>
      <ZHBtn type="button" variant="secondary" icon="download" disabled={busy || !document} onClick={download}>{t("labels.print.download")}</ZHBtn>
      <ZHBtn type="button" variant={document ? "primary" : "secondary"} icon="print" disabled={busy || !document} onClick={print}>{t("labels.print.print")}</ZHBtn>
    </div>
    {generating && <p className="zh-text-muted" role="status">{t("labels.print.generating")}</p>}
    {document && <>
      <ZHPageNotice variant="info" message={t("labels.print.printInstructions")} />
      <iframe ref={frame} className="lbl-pdf" title={t("labels.design.preview")} src={`${document.url}#toolbar=0&navpanes=0`} />
    </>}
  </>;
}
