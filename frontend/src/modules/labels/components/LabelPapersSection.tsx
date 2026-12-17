import { useEffect, useState } from "react";
import { ConfigTabsLayout } from "../../../components/shared/ConfigTabsLayout";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { labelsService, type LabelPaper, type PaperDefinition } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelPaperForm } from "./LabelPaperForm";

const LABEL_PAGE_SIZE = 20;

export function LabelPapersSection({ onBusyChange }: { onBusyChange?: (busy: boolean) => void }) {
  const { t } = useI18n();
  const { run, busy, error, setError } = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(busy);
  const [rows, setRows] = useState<LabelPaper[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [loading, setLoading] = useState(true);
  const [tab, setTab] = useState<"list" | "editor">("list");
  const [editing, setEditing] = useState<LabelPaper | undefined>();
  useEffect(() => {
    const abort = new AbortController();
    labelsService.papers(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  const reload = () => { setTab("list"); setEditing(undefined); setError(""); setLoading(true); setRefresh(v => v + 1); };
  const save = async (definition: PaperDefinition, failure: (e: unknown) => void) => {
    await run(() => editing ? labelsService.updatePaper(editing.id, editing.rowVersion, definition) : labelsService.createPaper(definition), () => { setTab("list"); reload(); }, failure);
  };
  const toggle = async (row: LabelPaper) => {
    await run(() => labelsService.setPaperActive(row.id, row.rowVersion, !row.isActive), reload, undefined,
      { confirm: row.isActive ? () => message.confirm({ title: t("labels.Deactivate"), message: t("labels.deactivateConfirm"), variant: "warning" }) : undefined });
  };
  return <>
    {error && <ZHPageNotice variant="error" message={error} />}
    <div className="zh-form-actions"><ZHBtn disabled={busy} onClick={() => transition(reload)}>{t("labels.reload")}</ZHBtn><ZHBtn disabled={busy} onClick={() => transition(() => { setEditing(undefined); setTab("editor"); })}>{t("labels.newPaper")}</ZHBtn></div>
    <ConfigTabsLayout activeTab={tab} onTabChange={v => { if (v !== tab) transition(() => setTab(v)); }} editorLabel={t(editing ? "labels.editPaper" : "labels.newPaper")}
      editorContent={<LabelPaperForm key={editing?.id ?? "new"} paper={editing?.definition} busy={busy} save={save} cancel={() => transition(() => setTab("list"))} />}
      listContent={<>
        <ZHDataTable rows={rows} rowKey={r => r.id} loading={loading} emptyMessage={t("labels.emptyPapers")}
          emptyAction={skip > 0 ? <ZHBtn disabled={busy} onClick={() => { setLoading(true); setSkip(Math.max(0, skip - LABEL_PAGE_SIZE)); }}>{t("labels.previous")}</ZHBtn> : undefined}
          page={skip / LABEL_PAGE_SIZE + 1} pageSize={LABEL_PAGE_SIZE} onPageChange={page => { if (!busy) { setLoading(true); setSkip((page - 1) * LABEL_PAGE_SIZE); } }} columns={[
          { key: "name", header: t("labels.name"), render: r => r.name },
          { key: "kind", header: t("labels.paperKind"), render: r => t(r.definition.isRoll ? "labels.roll" : "labels.sheet") },
          { key: "state", header: t("labels.state"), render: r => t(r.isActive ? "labels.active" : "labels.inactive") },
          { key: "actions", header: t("labels.actions"), render: r => <div className="zh-form-actions"><ZHBtn disabled={busy} onClick={() => { setEditing(r); setTab("editor"); }}>{t("labels.editPaper")}</ZHBtn><ZHBtn disabled={busy} onClick={() => void toggle(r)}>{t(r.isActive ? "labels.Deactivate" : "labels.Activate")}</ZHBtn></div> },
        ]} />
      </>} />
  </>;
}
