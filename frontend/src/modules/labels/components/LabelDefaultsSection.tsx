import { useEffect, useState } from "react";
import axios from "axios";
import { ZHBtn, ZHField } from "../../../components/zh/ZHForm";
import { ZhSelect } from "../../../components/zh/inputs";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { labelsService, labelContexts, type DefaultAssignment, type LabelContext, type LabelDefault, type LabelPaper, type LabelTemplate } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelDefaultForm } from "./LabelDefaultForm";

async function collect<T>(page: (skip: number, take: number, signal: AbortSignal) => Promise<T[]>, signal: AbortSignal): Promise<T[]> {
  const result: T[] = [];
  for (let skip = 0; !signal.aborted; skip += 200) {
    const rows = await page(skip, 200, signal);
    result.push(...rows);
    if (rows.length < 200) return result;
  }
  throw new DOMException("Aborted", "AbortError");
}
export function LabelDefaultsSection({ onBusyChange }: { onBusyChange?: (busy: boolean) => void }) {
  const { t } = useI18n();
  const { busy, error, run, setError } = useLabelsRequest(onBusyChange);
  const transition = useLabelsTransition(busy);
  const [context, setContext] = useState<LabelContext>("Central");
  const [current, setCurrent] = useState<LabelDefault | null>(null);
  const [templates, setTemplates] = useState<LabelTemplate[]>([]);
  const [papers, setPapers] = useState<LabelPaper[]>([]);
  const [loading, setLoading] = useState(true);
  const [loaded, setLoaded] = useState(false);
  const [refresh, setRefresh] = useState(0);
  useEffect(() => {
    const abort = new AbortController();
    const readDefault = labelsService.getDefault(context, abort.signal).catch(e => {
      if (axios.isAxiosError(e) && e.response?.status === 404) return null;
      throw e;
    });
    Promise.all([readDefault, collect(labelsService.templates, abort.signal), collect(labelsService.papers, abort.signal)]).then(([value, availableTemplates, availablePapers]) => {
      if (abort.signal.aborted) return;
      setCurrent(value);
      setTemplates(availableTemplates.filter(v => v.isActive && v.currentPublishedVersionId));
      setPapers(availablePapers.filter(v => v.isActive));
      setLoading(false); setLoaded(true);
    }).catch(() => { if (!abort.signal.aborted) { setError(t("labels.requestError")); setLoading(false); setLoaded(false); } });
    return () => abort.abort();
  }, [context, refresh, setError, t]);
  const reload = () => { setLoading(true); setLoaded(false); setError(""); setRefresh(v => v + 1); };
  const save = async (assignment: DefaultAssignment, failure: (e: unknown) => void) => {
    await run(() => labelsService.setDefault(context, assignment), value => { setCurrent(value); setRefresh(v => v + 1); }, failure);
  };
  return <>
    <ZHField label={t("labels.context")}><ZhSelect value={context} disabled={busy || loading} onChange={e => { const value = e.target.value as LabelContext; transition(() => { setLoading(true); setLoaded(false); setError(""); setContext(value); }); }}>
      {labelContexts.map(v => <option key={v} value={v}>{t(`labels.context.${v}`)}</option>)}
    </ZhSelect></ZHField>
    <ZHBtn disabled={busy || loading} onClick={() => transition(reload)}>{t("labels.reload")}</ZHBtn>
    {error && <ZHPageNotice variant="error" message={error} />}
    {loading && <ZHPageNotice variant="info" message={t("labels.loading")} />}
    {!loading && loaded && <>
      {(!current || !current.isValid) && <ZHPageNotice variant="warning" message={t(current ? "labels.invalidDefault" : "labels.missingDefault")} />}
      <LabelDefaultForm key={`${context}-${refresh}-${current?.rowVersion}`} current={current} templates={templates} papers={papers} busy={busy} save={save} />
    </>}
  </>;
}
