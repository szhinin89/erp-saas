import { useEffect, useState } from "react";
import { ConfigTabsLayout } from "../../../components/shared/ConfigTabsLayout";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { labelsService, type LabelTemplate, type LabelVersion, type TemplateAction } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { TemplateNameForm } from "./TemplateNameForm";
import { TemplateVersions } from "./TemplateVersions";
import { LabelDesigner } from "../designer/LabelDesigner";

type Editor = { action: "Create" | "Rename" | "Duplicate"; template?: LabelTemplate; version?: LabelVersion };
const LABEL_PAGE_SIZE = 20;
export function LabelTemplatesSection({ onBusyChange }: { onBusyChange?: (busy: boolean) => void }) {
  const { t } = useI18n();
  const request = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(request.busy);
  const [rows, setRows] = useState<LabelTemplate[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [tab, setTab] = useState<"list" | "editor">("list");
  const [editor, setEditor] = useState<Editor>({ action: "Create" });
  const [selected, setSelected] = useState<LabelTemplate | null>(null);
  const [versions, setVersions] = useState<LabelVersion[]>([]);
  const [design, setDesign] = useState<{ template: LabelTemplate; version: LabelVersion } | null>(null);
  const [loading, setLoading] = useState(true);
  const { run, setError } = request;
  useEffect(() => {
    const abort = new AbortController();
    labelsService.templates(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  const reload = () => { setTab("list"); setEditor({ action: "Create" }); setError(""); setLoading(true); setSelected(null); setVersions([]); setRefresh(v => v + 1); };
  const open = (value: Editor) => { setEditor(value); setTab("editor"); };
  const save = async (name: string, failure: (e: unknown) => void) => {
    await run(() => editor.action === "Create" ? labelsService.createTemplate(name) : labelsService.changeTemplate(editor.template!.id, {
      action: editor.action, rowVersion: editor.template!.rowVersion, name,
      ...(editor.version ? { versionId: editor.version.id, versionRowVersion: editor.version.rowVersion } : {}),
    }), () => { setTab("list"); reload(); }, failure);
  };
  const act = async (action: TemplateAction, template: LabelTemplate, version?: LabelVersion) => {
    if (action === "Duplicate") { open({ action, template, version }); return; }
    await run(() => labelsService.changeTemplate(template.id, { action, rowVersion: template.rowVersion,
      ...(version ? { versionId: version.id, versionRowVersion: version.rowVersion } : {}),
    }), reload, undefined, { confirm: action === "Publish" || action === "Deactivate"
      ? () => message.confirm({ title: t(`labels.${action}`), message: t(action === "Publish" ? "labels.publishConfirm" : "labels.deactivateConfirm"), variant: "warning" })
      : undefined });
  };
  if (design) return <LabelDesigner {...design} onBusyChange={onBusyChange} onClose={() => { setDesign(null); reload(); }} onSaved={(updated, history) => {
    setRows(items => items.map(item => item.id === updated.id ? updated : item)); setSelected(updated); setVersions(history);
  }} />;
  return <>
    {request.error && <ZHPageNotice variant="error" message={request.error} />}
    <div className="zh-form-actions">
      <ZHBtn disabled={request.busy} onClick={() => transition(reload)}>{t("labels.reload")}</ZHBtn>
      <ZHBtn disabled={request.busy} onClick={() => transition(() => open({ action: "Create" }))}>{t("labels.newTemplate")}</ZHBtn>
    </div>
    <ConfigTabsLayout activeTab={tab} onTabChange={v => { if (v !== tab) transition(() => setTab(v)); }} editorLabel={t(`labels.${editor.action}`)}
      editorContent={<TemplateNameForm key={`${editor.action}-${editor.template?.id}-${editor.version?.id}`} name={editor.action === "Rename" ? editor.template!.name : ""} initialDraft={editor.action === "Create"} busy={request.busy} save={save} cancel={() => transition(() => setTab("list"))} />}
      listContent={<>
        <ZHDataTable rows={rows} rowKey={r => r.id} loading={loading} emptyMessage={t("labels.emptyTemplates")}
          emptyAction={skip > 0 ? <ZHBtn disabled={request.busy} onClick={() => { setLoading(true); setSkip(Math.max(0, skip - LABEL_PAGE_SIZE)); }}>{t("labels.previous")}</ZHBtn> : undefined}
          page={skip / LABEL_PAGE_SIZE + 1} pageSize={LABEL_PAGE_SIZE} onPageChange={page => { if (!request.busy) { setLoading(true); setSelected(null); setSkip((page - 1) * LABEL_PAGE_SIZE); } }} columns={[
          { key: "name", header: t("labels.name"), render: r => r.name },
          { key: "state", header: t("labels.state"), render: r => t(r.isActive ? "labels.active" : "labels.inactive") },
          { key: "published", header: t("labels.published"), render: r => t(r.currentPublishedVersionId ? "labels.available" : "labels.none") },
          { key: "draft", header: t("labels.draft"), render: r => r.draftVersionNumber ?? t("labels.none") },
          { key: "actions", header: t("labels.actions"), render: r => <div className="zh-form-actions">
            <ZHBtn disabled={request.busy} onClick={() => { setSelected(null); setVersions([]); void run(() => labelsService.versions(r.id), v => { setSelected(r); setVersions(v); }, undefined, { blockNavigation: false }); }}>{t("labels.versions")}</ZHBtn>
            <ZHBtn disabled={request.busy} onClick={() => open({ action: "Rename", template: r })}>{t("labels.Rename")}</ZHBtn>
            <ZHBtn disabled={request.busy} onClick={() => void act(r.isActive ? "Deactivate" : "Activate", r)}>{t(r.isActive ? "labels.Deactivate" : "labels.Activate")}</ZHBtn>
          </div> },
        ]} />
        {selected && <section aria-label={t("labels.versions")}><h2>{selected.name}</h2><TemplateVersions template={selected} versions={versions} busy={request.busy} act={(action, version) => void act(action, selected, version)} editDesign={version => setDesign({ template: selected, version })} /></section>}
      </>} />
  </>;
}
