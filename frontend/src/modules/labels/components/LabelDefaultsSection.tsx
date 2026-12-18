import { useEffect, useState } from "react";
import axios from "axios";
import { Badge } from "../../../components/PageShell";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { collectPages as collect, labelsService, labelContexts, type DefaultAssignment, type LabelContext, type LabelDefault, type LabelPaper, type LabelTemplate } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelDefaultForm, type LabelSection } from "./LabelDefaultForm";

type Loaded = { defaults: Record<LabelContext, LabelDefault | null>; templates: LabelTemplate[]; papers: LabelPaper[]; allTemplates: LabelTemplate[]; allPapers: LabelPaper[] };

/** Overview of the four registered contexts; each default is edited in the official modal. */
export function LabelDefaultsSection({ onBusyChange, openSection }: { onBusyChange?: (busy: boolean) => void; openSection?: (section: LabelSection) => void }) {
  const { t } = useI18n();
  const { busy, error, run, setError } = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(busy);
  const [data, setData] = useState<Loaded | null>(null);
  const [loading, setLoading] = useState(true);
  const [refresh, setRefresh] = useState(0);
  const [editing, setEditing] = useState<LabelContext | null>(null);
  useEffect(() => {
    const abort = new AbortController();
    // Only HTTP 404 means "no default"; any other failure is an error, never an absence.
    const read = (context: LabelContext) => labelsService.getDefault(context, abort.signal).catch(e => {
      if (axios.isAxiosError(e) && e.response?.status === 404) return null;
      throw e;
    });
    Promise.all([Promise.all(labelContexts.map(read)), collect(labelsService.templates, abort.signal), collect(labelsService.papers, abort.signal)]).then(([values, templates, papers]) => {
      if (abort.signal.aborted) return;
      setData({
        defaults: Object.fromEntries(labelContexts.map((c, i) => [c, values[i]])) as Loaded["defaults"],
        templates: templates.filter(v => v.isActive && v.currentPublishedVersionId), papers: papers.filter(v => v.isActive), allTemplates: templates, allPapers: papers,
      });
      setLoading(false);
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setData(null); setLoading(false); } });
    return () => abort.abort();
  }, [refresh, setError, t]);
  const reload = () => { setEditing(null); setLoading(true); setData(null); setError(""); setRefresh(v => v + 1); };
  const save = async (assignment: DefaultAssignment, failure: (e: unknown) => void) => {
    if (!editing) return;
    await run(() => labelsService.setDefault(editing, assignment), reload, failure);
  };
  // Names of every reference (also unusable ones), so an invalid default says what to replace.
  const named = (value: { name: string; isActive: boolean } | undefined, usable: boolean) => !value ? t("labels.unavailable")
    : usable ? value.name : t("labels.unusableReference").replace("{name}", value.name);
  const templateName = (id: string) => named(data?.allTemplates.find(v => v.id === id), Boolean(data?.templates.some(v => v.id === id)));
  const paperName = (id: string) => named(data?.allPapers.find(v => v.id === id), Boolean(data?.papers.some(v => v.id === id)));
  const status = (value: LabelDefault | null) => !value ? <Badge variant="orange" label={t("labels.defaultStatus.missing")} />
    : value.isValid ? <Badge variant="green" label={t("labels.defaultStatus.valid")} /> : <Badge variant="red" label={t("labels.defaultStatus.invalid")} />;

  return <>
    {error && <ZHPageNotice variant="error" message={error} />}
    <div className="lbl-toolbar">
      <div className="zh-help-section"><span className="zh-help-section__title">{t("labels.defaultsIntro")}</span><ZHFieldHelp helpKey={HELP_KEYS.LABELS_DEFAULT_CONTEXTS} /></div>
      <ZHIconButton icon="refresh" variant="ghost" title={t("labels.reload")} disabled={busy || loading} onClick={() => transition(reload)} />
    </div>
    {loading && <ZHPageNotice variant="info" message={t("labels.loading")} />}
    {data && <>
      {(!data.templates.length || !data.papers.length) && <ZHPageNotice variant="warning" message={t(!data.templates.length ? "labels.noPublishedTemplates" : "labels.noActivePapers")} />}
      <ZHDataTable rows={[...labelContexts]} rowKey={c => c} tableClassName="table--compact table--align-top" columns={[
        // Grouped by meaning (ZH-DS-TABLE-DENSITY-01): two columns keep context, state, configuration and action visible on mobile.
        { key: "context", header: `${t("labels.context")} · ${t("labels.state")}`, render: c => <div className="lbl-summary">
          <div className="lbl-badges"><ZHDataValue variant="strong">{t(`labels.context.${c}`)}</ZHDataValue>{status(data.defaults[c])}</div>
          <ZHDataValue variant="muted">{t(`labels.contextHint.${c}`)}</ZHDataValue>
        </div> },
        { key: "configuration", header: t("labels.defaultConfiguration"), render: c => {
          const v = data.defaults[c];
          return <div className="lbl-summary">
            {v ? <>
              <ZHDataValue>{templateName(v.templateId)}</ZHDataValue>
              <ZHDataValue variant="muted">{paperName(v.paperFormatId)}</ZHDataValue>
              <ZHDataValue variant="muted">{t("labels.profileSummary").replace("{name}", v.profileName).replace("{dpi}", String(v.dpi))}</ZHDataValue>
            </> : <ZHDataValue variant="muted">{t("labels.defaultNone")}</ZHDataValue>}
            <div><ZHBtn size="sm" icon="tune" disabled={busy} aria-label={t("labels.configureContext").replace("{context}", t(`labels.context.${c}`))} onClick={() => setEditing(c)}>{t("labels.configure")}</ZHBtn></div>
          </div>;
        } },
      ]} />
      {editing && <LabelDefaultForm key={editing} context={editing} current={data.defaults[editing]} templates={data.templates} papers={data.papers} busy={busy} save={save}
        cancel={() => transition(() => setEditing(null))} openSection={openSection ? section => transition(() => { setEditing(null); openSection(section); }) : undefined} />}
    </>}
  </>;
}
