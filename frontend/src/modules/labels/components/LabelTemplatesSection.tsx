import { useEffect, useState } from "react";
import { Badge } from "../../../components/PageShell";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { useAuthStore } from "../../../store/authStore";
import { labelsService, type LabelTemplate, type LabelVersion } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { TemplateNameForm } from "./TemplateNameForm";
import { TemplateVersions, type VersionAction } from "./TemplateVersions";
import { LabelDesigner } from "../designer/LabelDesigner";
import { draftPublishProblem } from "../designer/labelDefinition";

type NameEditor = { action: "Create" | "Rename" | "Duplicate"; template?: LabelTemplate; version?: LabelVersion };
type Design = { template: LabelTemplate; version: LabelVersion };
const LABEL_PAGE_SIZE = 20;
const draftOf = (template: LabelTemplate, versions: LabelVersion[]) => versions.find(v => !v.isPublished && v.versionNumber === template.draftVersionNumber);

/** Template states shown to the user: Inactive, Published / Unpublished and the current draft. */
function TemplateStatus({ template }: { template: LabelTemplate }) {
  const { t } = useI18n();
  return <div className="lbl-badges">
    {!template.isActive && <Badge variant="gray" label={t("labels.status.inactive")} />}
    <Badge variant={template.currentPublishedVersionId ? "green" : "orange"} label={t(template.currentPublishedVersionId ? "labels.status.published" : "labels.status.unpublished")} />
    {template.draftVersionNumber !== null && <Badge variant="blue" label={t("labels.status.draft").replace("{n}", String(template.draftVersionNumber))} />}
  </div>;
}

export function LabelTemplatesSection({ onBusyChange }: { onBusyChange?: (busy: boolean) => void }) {
  const { t } = useI18n();
  const request = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(request.busy);
  const [rows, setRows] = useState<LabelTemplate[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [nameEditor, setNameEditor] = useState<NameEditor | null>(null);
  const [history, setHistory] = useState<{ template: LabelTemplate; versions: LabelVersion[] } | null>(null);
  const [design, setDesign] = useState<Design | null>(null);
  const [loading, setLoading] = useState(true);
  const { run, setError, busy } = request;
  useEffect(() => {
    const abort = new AbortController();
    labelsService.templates(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  const reload = () => { setNameEditor(null); setHistory(null); setError(""); setLoading(true); setRefresh(v => v + 1); };
  /** Opens the designer on the current draft of the template returned by the server (new tokens). */
  const openDraft = async (template: LabelTemplate): Promise<Design | null> => {
    const version = draftOf(template, await labelsService.versions(template.id));
    return version ? { template, version } : null;
  };
  const designOrReload = (value: Design | null) => { setNameEditor(null); setHistory(null); if (value) setDesign(value); else reload(); };

  const save = async (name: string, failure: (e: unknown) => void) => {
    if (!nameEditor) return;
    const { action, template, version } = nameEditor;
    if (action === "Rename") {
      await run(() => labelsService.changeTemplate(template!.id, { action, rowVersion: template!.rowVersion, name }), reload, failure);
      return;
    }
    // Create and Duplicate lead directly to the designer of the new draft.
    await run(async () => openDraft(action === "Create" ? await labelsService.createTemplate(name)
      : await labelsService.changeTemplate(template!.id, { action, rowVersion: template!.rowVersion, name, versionId: version!.id, versionRowVersion: version!.rowVersion })), designOrReload, failure);
  };
  const toggle = async (template: LabelTemplate) => {
    const action = template.isActive ? "Deactivate" : "Activate";
    await run(() => labelsService.changeTemplate(template.id, { action, rowVersion: template.rowVersion }), reload, undefined,
      { confirm: template.isActive ? () => message.confirm({ title: t("labels.Deactivate"), message: t("labels.deactivateConfirm"), variant: "warning" }) : undefined });
  };
  /** Draft from the current publication (immutable versions), then its designer. */
  const createDraft = async (template: LabelTemplate, published?: LabelVersion) => {
    await run(async () => {
      const source = published ?? (await labelsService.versions(template.id)).find(v => v.id === template.currentPublishedVersionId);
      if (!source) throw new Error(t("labels.conflict"));
      return openDraft(await labelsService.changeTemplate(template.id, { action: "CreateDraft", rowVersion: template.rowVersion, versionId: source.id, versionRowVersion: source.rowVersion }));
    }, designOrReload);
  };
  const designDraft = async (template: LabelTemplate) => { await run(() => openDraft(template), designOrReload, undefined, { blockNavigation: false }); };
  /** Publishing is checked locally (empty or invalid drafts) before the confirmation; the server validates again. */
  const publish = async (template: LabelTemplate, known?: LabelVersion) => {
    const epoch = useAuthStore.getState().companySessionVersion;
    await run(async () => {
      const draft = known ?? draftOf(template, await labelsService.versions(template.id));
      if (!draft) throw new Error(t("labels.conflict"));
      const problem = draftPublishProblem(draft.definitionJson);
      if (problem) throw new Error(t(`labels.publishProblem.${problem}`));
      if (!await message.confirm({ title: t("labels.Publish"), message: t("labels.publishConfirm"), variant: "warning" })) return false;
      if (useAuthStore.getState().companySessionVersion !== epoch) return false;
      await labelsService.changeTemplate(template.id, { action: "Publish", rowVersion: template.rowVersion, versionId: draft.id, versionRowVersion: draft.rowVersion });
      return true;
    }, done => { if (done) reload(); });
  };
  const showHistory = (template: LabelTemplate) => {
    setHistory(null);
    void run(() => labelsService.versions(template.id), versions => setHistory({ template, versions }), undefined, { blockNavigation: false });
  };
  const versionAction = (action: VersionAction, version: LabelVersion) => {
    if (!history) return;
    const { template } = history;
    if (action === "Duplicate") setNameEditor({ action, template, version });
    else if (action === "Design") designOrReload({ template, version });
    else if (action === "CreateDraft") void createDraft(template, version);
    else void publish(template, version);
  };

  if (design) return <LabelDesigner {...design} onBusyChange={onBusyChange} onClose={() => { setDesign(null); reload(); }} onSaved={updated => {
    setRows(items => items.map(item => item.id === updated.id ? updated : item));
  }} />;
  const editorTitle = nameEditor ? t(`labels.${nameEditor.action}`) : "";
  return <>
    {request.error && <ZHPageNotice variant="error" message={request.error} />}
    <div className="lbl-toolbar lbl-toolbar--compact">
      <div className="zh-help-section"><h3 className="zh-help-section__title lbl-toolbar__title">{t("labels.templatesTitle")}</h3><ZHFieldHelp helpKey={HELP_KEYS.LABELS_TEMPLATE_STATES} /></div>
      <div className="lbl-actions">
        <ZHIconButton icon="refresh" variant="ghost" title={t("labels.reload")} disabled={busy} onClick={() => transition(reload)} />
        <ZHBtn variant="primary" icon="add" disabled={busy} onClick={() => transition(() => setNameEditor({ action: "Create" }))}>{t("labels.newTemplate")}</ZHBtn>
      </div>
    </div>
    <ZHDataTable rows={rows} rowKey={r => r.id} loading={loading} tableClassName="table--compact table--align-top" emptyMessage={t("labels.emptyTemplates")}
      emptyAction={skip > 0 ? <ZHBtn disabled={busy} onClick={() => { setLoading(true); setSkip(Math.max(0, skip - LABEL_PAGE_SIZE)); }}>{t("labels.previous")}</ZHBtn> : undefined}
      page={skip / LABEL_PAGE_SIZE + 1} pageSize={LABEL_PAGE_SIZE} onPageChange={page => { if (!busy) { setLoading(true); setSkip((page - 1) * LABEL_PAGE_SIZE); } }} columns={[
        { key: "name", header: t("labels.name"), render: r => <ZHDataValue variant="strong">{r.name}</ZHDataValue> },
        { key: "state", header: t("labels.state"), render: r => <TemplateStatus template={r} /> },
        { key: "actions", header: t("labels.actions"), render: r => <div className="lbl-actions">
          {r.isActive && r.draftVersionNumber !== null && <>
            <ZHBtn size="sm" variant="primary" icon="edit" disabled={busy} onClick={() => void designDraft(r)}>{t("labels.design.edit")}</ZHBtn>
            <ZHBtn size="sm" icon="publish" disabled={busy} onClick={() => void publish(r)}>{t("labels.publish")}</ZHBtn>
          </>}
          {r.isActive && r.draftVersionNumber === null && r.currentPublishedVersionId &&
            <ZHBtn size="sm" icon="edit_note" disabled={busy} onClick={() => void createDraft(r)}>{t("labels.createDraft")}</ZHBtn>}
          <ZHIconButton icon="history" variant="ghost" title={t("labels.versions")} disabled={busy} onClick={() => showHistory(r)} />
          <ZHIconButton icon="drive_file_rename_outline" variant="ghost" title={t("labels.Rename")} disabled={busy} onClick={() => setNameEditor({ action: "Rename", template: r })} />
          <ZHIconButton icon={r.isActive ? "block" : "check_circle"} variant={r.isActive ? "ghost" : "success"} title={t(r.isActive ? "labels.Deactivate" : "labels.Activate")} disabled={busy} onClick={() => void toggle(r)} />
        </div> },
      ]} />
    {history && <TemplateVersions template={history.template} versions={history.versions} busy={busy} act={versionAction} close={() => setHistory(null)} />}
    {nameEditor && <TemplateNameForm key={`${nameEditor.action}-${nameEditor.template?.id}-${nameEditor.version?.id}`}
      title={editorTitle} subtitle={nameEditor.action === "Create" ? t("labels.initialDraft") : nameEditor.template?.name}
      name={nameEditor.action === "Rename" ? nameEditor.template!.name : ""}
      submitLabel={t(nameEditor.action === "Rename" ? "labels.save" : "labels.createAndDesign")}
      busy={busy} save={save} cancel={() => transition(() => setNameEditor(null))} />}
  </>;
}
