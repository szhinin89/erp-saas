import { useEffect, useState } from "react";
import { Badge } from "../../../components/PageShell";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { collectPages, labelsService, type LabelPaper, type LabelTemplate, type PaperDefinition } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelPaperForm } from "./LabelPaperForm";
import { LabelNextSteps, LabelRequestNotice } from "./LabelNotices";
import { formatLabelSize } from "../designer/labelDefinition";
import { paperLabelSpace } from "../schemas/labelSchemas";
import { countText } from "../labelCounts";

const LABEL_PAGE_SIZE = 20;

export function LabelPapersSection({ onBusyChange, openSection }: { onBusyChange?: (busy: boolean) => void; openSection?: (section: "templates" | "defaults") => void }) {
  const { t } = useI18n();
  const { run, busy, error, conflict, setError } = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(busy);
  const [rows, setRows] = useState<LabelPaper[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [loading, setLoading] = useState(true);
  /** Administrative templates (labels.manage) with their published size, for the compatibility of the editor; null = unavailable, undefined = loading. */
  const [templates, setTemplates] = useState<LabelTemplate[] | null | undefined>(undefined);
  /** null = closed; undefined paper = new format. */
  const [editor, setEditor] = useState<{ paper?: LabelPaper } | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  useEffect(() => {
    const abort = new AbortController();
    labelsService.papers(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  useEffect(() => {
    const abort = new AbortController();
    collectPages(labelsService.templates, abort.signal).then(result => { if (!abort.signal.aborted) setTemplates(result); })
      .catch(() => { if (!abort.signal.aborted) setTemplates(null); });
    return () => abort.abort();
  }, [refresh]);
  const reload = () => { setEditor(null); setError(""); setLoading(true); setRefresh(v => v + 1); };
  const save = async (definition: PaperDefinition, failure: (e: unknown) => boolean) => {
    const editing = editor?.paper;
    await run(() => editing ? labelsService.updatePaper(editing.id, editing.rowVersion, definition) : labelsService.createPaper(definition),
      paper => { reload(); setSaved(paper.name); }, failure);
  };
  const toggle = async (row: LabelPaper) => {
    await run(() => labelsService.setPaperActive(row.id, row.rowVersion, !row.isActive), reload, undefined,
      { confirm: row.isActive ? () => message.confirm({ title: t("labels.Deactivate"), message: t("labels.deactivateConfirm"), variant: "warning" }) : undefined });
  };
  /** Labels per page and the largest label each one admits (margins and separations considered, truncated). */
  const layout = (d: PaperDefinition) => d.isRoll ? t("labels.paperLayout.roll") : t("labels.paperLayout.sheet").replace("{labels}", countText(t, "label", d.columns * d.rows)).replace("{c}", String(d.columns)).replace("{r}", String(d.rows));
  const space = (d: PaperDefinition) => {
    const s = paperLabelSpace(d);
    return s.widthMm !== null && s.heightMm !== null ? formatLabelSize({ widthMm: s.widthMm, heightMm: s.heightMm }) : t("labels.paperSpace.none");
  };
  const request = { error, conflict, onReload: () => transition(reload) };
  return <>
    {!editor && <LabelRequestNotice {...request} onReload={undefined} busy={busy} />}
    {saved && <LabelNextSteps message={t("labels.nextStep.paperSaved").replace("{name}", saved)} busy={busy} onDismiss={() => setSaved(null)} actions={openSection ? [
      { id: "defaults", icon: "tune", label: t("labels.nextStep.configureDefaults"), onClick: () => transition(() => openSection("defaults")) },
      { id: "templates", icon: "label", label: t("labels.nextStep.reviewTemplates"), onClick: () => transition(() => openSection("templates")) },
    ] : []} />}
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
        { key: "size", header: t("labels.paperSizes"), render: r => <div className="lbl-summary">
          <ZHDataValue variant="numeric">{t("labels.paperSpace.physical").replace("{size}", formatLabelSize(r.definition))}</ZHDataValue>
          <ZHDataValue variant="muted">{t("labels.paperSpace.available").replace("{size}", space(r.definition))}</ZHDataValue>
        </div> },
        { key: "state", header: t("labels.state"), render: r => <Badge variant={r.isActive ? "green" : "gray"} label={t(r.isActive ? "labels.active" : "labels.inactive")} /> },
        { key: "actions", header: t("labels.actions"), render: r => <div className="lbl-actions">
          <ZHIconButton icon="edit" variant="ghost" title={t("labels.editPaper")} ariaLabel={t("labels.editPaper")} disabled={busy} onClick={() => setEditor({ paper: r })} />
          <ZHIconButton icon={r.isActive ? "block" : "check_circle"} variant={r.isActive ? "ghost" : "success"} title={t(r.isActive ? "labels.Deactivate" : "labels.Activate")} disabled={busy} onClick={() => void toggle(r)} />
        </div> },
      ]} />
    {editor && <LabelPaperForm key={editor.paper?.id ?? "new"} title={t(editor.paper ? "labels.editPaper" : "labels.newPaper")} paper={editor.paper?.definition} templates={templates}
      busy={busy} save={save} cancel={() => transition(() => setEditor(null))} request={request} />}
  </>;
}
