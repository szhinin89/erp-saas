import { useEffect, useState } from "react";
import { Badge } from "../../../components/PageShell";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { message } from "../../../lib/messages";
import { initialLabelDefinition, labelsService, type LabelTemplate, type LabelVersion } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { TemplateVersions } from "./TemplateVersions";
import { LabelDesigner, type DesignerSource } from "../designer/LabelDesigner";
import { formatLabelSize } from "../designer/labelDefinition";
import { LabelNextSteps, LabelRequestNotice } from "./LabelNotices";

const LABEL_PAGE_SIZE = 20;

/** Printing availability: only an active template with a current publication is offered for printing. */
function Availability({ template }: { template: LabelTemplate }) {
  const { t } = useI18n();
  if (!template.isActive) return <Badge variant="gray" label={t("labels.availability.inactive")} />;
  return template.currentPublishedVersionId
    ? <Badge variant="green" label={t("labels.availability.printable")} />
    : <Badge variant="orange" label={t("labels.availability.unpublished")} />;
}

/**
 * Template list: New, View (the same designer, editable), History and Activate/Deactivate. Opening or consulting
 * never writes; Save inside the designer publishes a new version atomically.
 */
export function LabelTemplatesSection({ onBusyChange, openSection }: { onBusyChange?: (busy: boolean) => void; openSection?: (section: "papers" | "defaults") => void }) {
  const { t } = useI18n();
  const request = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(request.busy);
  const [next, setNext] = useState<string | null>(null);
  const [rows, setRows] = useState<LabelTemplate[]>([]);
  const [skip, setSkip] = useState(0);
  const [refresh, setRefresh] = useState(0);
  const [history, setHistory] = useState<{ template: LabelTemplate; versions: LabelVersion[] } | null>(null);
  // The key remounts the designer when its source changes (e.g. «Use as base» from a consulted version).
  const [designer, setDesigner] = useState<{ source: DesignerSource; key: number } | null>(null);
  const [loading, setLoading] = useState(true);
  const { run, setError, busy } = request;
  useEffect(() => {
    const abort = new AbortController();
    labelsService.templates(skip, LABEL_PAGE_SIZE, abort.signal).then(result => {
      if (!abort.signal.aborted) { setRows(result); setLoading(false); }
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); } });
    return () => abort.abort();
  }, [skip, refresh, setError, t]);
  const reload = () => { setHistory(null); setError(""); setLoading(true); setRefresh(v => v + 1); };
  const design = (source: DesignerSource) => setDesigner(value => ({ source, key: (value?.key ?? 0) + 1 }));
  /** View: reads the versions (no write) and opens the editable designer on the current publication. */
  const view = (template: LabelTemplate) => {
    void run(() => labelsService.versions(template.id), versions => design({ kind: "template", template, versions }), undefined, { blockNavigation: false });
  };
  const toggle = async (template: LabelTemplate) => {
    const action = template.isActive ? "Deactivate" : "Activate";
    await run(() => labelsService.changeTemplate(template.id, { action, rowVersion: template.rowVersion }), reload, undefined,
      { confirm: template.isActive ? () => message.confirm({ title: t("labels.Deactivate"), message: t("labels.deactivateConfirm"), variant: "warning" }) : undefined });
  };
  const showHistory = (template: LabelTemplate) => {
    setHistory(null);
    void run(() => labelsService.versions(template.id), versions => setHistory({ template, versions }), undefined, { blockNavigation: false });
  };
  const startFrom = (definitionJson: string) => { setHistory(null); design({ kind: "new", definitionJson }); };

  if (designer) {
    const consulting = designer.source.kind === "version";
    return <LabelDesigner key={designer.key} source={designer.source} onBusyChange={onBusyChange} onUseAsBase={startFrom}
      // Closing a consulted version returns to its history; otherwise the list is read again.
      onClose={() => { setDesigner(null); if (!consulting) reload(); }}
      onSaved={updated => {
        setRows(items => items.map(item => item.id === updated.id ? updated : item));
        if (updated.isActive) setNext(updated.name);
      }} />;
  }
  const modalRequest = { error: request.error, conflict: request.conflict, onReload: () => transition(reload) };
  return <>
    {!history && <LabelRequestNotice {...modalRequest} onReload={undefined} busy={busy} />}
    {next && <LabelNextSteps message={t("labels.nextStep.published").replace("{name}", next)} busy={busy} onDismiss={() => setNext(null)} actions={openSection ? [
      { id: "papers", icon: "straighten", label: t("labels.nextStep.checkPapers"), onClick: () => transition(() => openSection("papers")) },
      { id: "defaults", icon: "tune", label: t("labels.nextStep.configureDefaults"), onClick: () => transition(() => openSection("defaults")) },
    ] : []} />}
    <div className="lbl-toolbar lbl-toolbar--compact">
      <div className="zh-help-section"><h3 className="zh-help-section__title lbl-toolbar__title">{t("labels.templatesTitle")}</h3><ZHFieldHelp helpKey={HELP_KEYS.LABELS_TEMPLATE_STATES} /></div>
      <div className="lbl-actions">
        <ZHIconButton icon="refresh" variant="ghost" title={t("labels.reload")} disabled={busy} onClick={() => transition(reload)} />
        <ZHBtn variant="primary" icon="add" disabled={busy} onClick={() => transition(() => design({ kind: "new", definitionJson: initialLabelDefinition }))}>{t("labels.newTemplate")}</ZHBtn>
      </div>
    </div>
    <p className="zh-text-muted lbl-intro">{t("labels.templatesIntro")}</p>
    <ZHDataTable rows={rows} rowKey={r => r.id} loading={loading} tableClassName="table--compact lbl-templates" emptyMessage={t("labels.emptyTemplates")}
      emptyAction={skip > 0 ? <ZHBtn disabled={busy} onClick={() => { setLoading(true); setSkip(Math.max(0, skip - LABEL_PAGE_SIZE)); }}>{t("labels.previous")}</ZHBtn> : undefined}
      page={skip / LABEL_PAGE_SIZE + 1} pageSize={LABEL_PAGE_SIZE} onPageChange={page => { if (!busy) { setLoading(true); setSkip((page - 1) * LABEL_PAGE_SIZE); } }} columns={[
        { key: "name", header: t("labels.name"), render: r => <div className="lbl-summary">
          <ZHDataValue variant="strong">{r.name}</ZHDataValue>
          {r.draftVersionNumber !== null && r.currentPublishedVersionId && <ZHDataValue variant="muted">{t("labels.size.pendingDraft").replace("{n}", String(r.draftVersionNumber))}</ZHDataValue>}
        </div> },
        { key: "size", header: t("labels.labelSize"), render: r => {
          const size = r.publishedSize ?? r.draftSize;
          return size ? <ZHDataValue variant="numeric">{formatLabelSize(size)}</ZHDataValue> : <ZHDataValue variant="muted">—</ZHDataValue>;
        } },
        { key: "state", header: t("labels.state"), render: r => <Availability template={r} /> },
        { key: "actions", header: t("labels.actions"), render: r => <div className="lbl-actions lbl-row-actions">
          <ZHBtn size="sm" icon="visibility" disabled={busy} onClick={() => view(r)}>{t("labels.view")}</ZHBtn>
          <ZHIconButton icon="history" variant="ghost" title={t("labels.versions")} disabled={busy} onClick={() => showHistory(r)} />
          <ZHIconButton icon={r.isActive ? "block" : "check_circle"} variant={r.isActive ? "ghost" : "success"} title={t(r.isActive ? "labels.Deactivate" : "labels.Activate")} disabled={busy} onClick={() => void toggle(r)} />
        </div> },
      ]} />
    {history && <TemplateVersions template={history.template} versions={history.versions} busy={busy}
      view={version => design({ kind: "version", template: history.template, version })} onUseAsBase={v => startFrom(v.definitionJson)}
      close={() => setHistory(null)} request={modalRequest} />}
  </>;
}
