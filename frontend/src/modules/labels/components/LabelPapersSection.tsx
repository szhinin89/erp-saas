import { useEffect, useState } from "react";
import { Badge } from "../../../components/PageShell";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { labelsService, type LabelPaper, type PaperDefinition } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelPaperForm } from "./LabelPaperForm";
import { formatMm } from "../designer/labelDefinition";
import { paperMaxLabel } from "../schemas/labelSchemas";
import { countText } from "../labelCounts";

const LABEL_PAGE_SIZE = 20;
const mm = formatMm;
const h = (v: number) => Math.round(v * 100);

export function LabelPapersSection({ onBusyChange }: { onBusyChange?: (busy: boolean) => void }) {
  const { t } = useI18n();
  const { run, busy, error, setError } = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(busy);
  const [rows, setRows] = useState<LabelPaper[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [loading, setLoading] = useState(true);
  /** null = closed; undefined paper = new format. */
  const [editor, setEditor] = useState<{ paper?: LabelPaper } | null>(null);
  useEffect(() => {
    const abort = new AbortController();
    labelsService.papers(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  const reload = () => { setEditor(null); setError(""); setLoading(true); setRefresh(v => v + 1); };
  const save = async (definition: PaperDefinition, failure: (e: unknown) => void) => {
    const editing = editor?.paper;
    await run(() => editing ? labelsService.updatePaper(editing.id, editing.rowVersion, definition) : labelsService.createPaper(definition), reload, failure);
  };
  const toggle = async (row: LabelPaper) => {
    await run(() => labelsService.setPaperActive(row.id, row.rowVersion, !row.isActive), reload, undefined,
      { confirm: row.isActive ? () => message.confirm({ title: t("labels.Deactivate"), message: t("labels.deactivateConfirm"), variant: "warning" }) : undefined });
  };
  /** Labels per page and the largest label each one admits (margins and separations considered, truncated). */
  const layout = (d: PaperDefinition) => {
    const count = d.isRoll ? t("labels.paperLayout.roll") : t("labels.paperLayout.sheet").replace("{labels}", countText(t, "label", d.columns * d.rows)).replace("{c}", String(d.columns)).replace("{r}", String(d.rows));
    const w = paperMaxLabel(h(d.widthMm), h(d.leftMm), h(d.rightMm), d.isRoll ? 0 : h(d.gapXMm), d.isRoll ? 1 : d.columns);
    const ht = paperMaxLabel(h(d.heightMm), h(d.topMm), h(d.bottomMm), d.isRoll ? 0 : h(d.gapYMm), d.isRoll ? 1 : d.rows);
    return w !== null && ht !== null ? `${count} · ${t("labels.paperLayout.max").replace("{w}", mm(w)).replace("{h}", mm(ht))}` : count;
  };
  return <>
    {error && <ZHPageNotice variant="error" message={error} />}
    <div className="lbl-toolbar">
      <p className="zh-text-muted">{t("labels.papersIntro")}</p>
      <div className="lbl-actions">
        <ZHIconButton icon="refresh" variant="ghost" title={t("labels.reload")} disabled={busy} onClick={() => transition(reload)} />
        <ZHBtn variant="primary" icon="add" disabled={busy} onClick={() => transition(() => setEditor({}))}>{t("labels.newPaper")}</ZHBtn>
      </div>
    </div>
    <ZHDataTable rows={rows} rowKey={r => r.id} loading={loading} tableClassName="table--compact table--align-top" emptyMessage={t("labels.emptyPapers")}
      emptyAction={skip > 0 ? <ZHBtn disabled={busy} onClick={() => { setLoading(true); setSkip(Math.max(0, skip - LABEL_PAGE_SIZE)); }}>{t("labels.previous")}</ZHBtn> : undefined}
      page={skip / LABEL_PAGE_SIZE + 1} pageSize={LABEL_PAGE_SIZE} onPageChange={page => { if (!busy) { setLoading(true); setSkip((page - 1) * LABEL_PAGE_SIZE); } }} columns={[
        { key: "name", header: `${t("labels.name")} · ${t("labels.paperKind")}`, render: r => <div className="lbl-summary">
          <ZHDataValue variant="strong">{r.name}</ZHDataValue>
          <ZHDataValue variant="muted">{t(r.definition.isRoll ? "labels.roll" : "labels.sheet")} · {layout(r.definition)}</ZHDataValue>
        </div> },
        { key: "size", header: t("labels.paperSize"), render: r => <ZHDataValue variant="numeric">{`${mm(r.definition.widthMm)} × ${mm(r.definition.heightMm)} mm`}</ZHDataValue> },
        { key: "state", header: t("labels.state"), render: r => <Badge variant={r.isActive ? "green" : "gray"} label={t(r.isActive ? "labels.active" : "labels.inactive")} /> },
        { key: "actions", header: t("labels.actions"), render: r => <div className="lbl-actions">
          <ZHIconButton icon="edit" variant="ghost" title={t("labels.editPaper")} ariaLabel={t("labels.editPaper")} disabled={busy} onClick={() => setEditor({ paper: r })} />
          <ZHIconButton icon={r.isActive ? "block" : "check_circle"} variant={r.isActive ? "ghost" : "success"} title={t(r.isActive ? "labels.Deactivate" : "labels.Activate")} disabled={busy} onClick={() => void toggle(r)} />
        </div> },
      ]} />
    {editor && <LabelPaperForm key={editor.paper?.id ?? "new"} title={t(editor.paper ? "labels.editPaper" : "labels.newPaper")} paper={editor.paper?.definition} busy={busy} save={save} cancel={() => transition(() => setEditor(null))} />}
  </>;
}
