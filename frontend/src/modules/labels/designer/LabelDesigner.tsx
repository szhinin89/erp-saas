import { useEffect, useState } from "react";
import { FormProvider, useFieldArray, useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import axios from "axios";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { applyServerErrors } from "../../lib/validationErrors";
import { labelsService, type LabelTemplate, type LabelVersion } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { labelDefinitionSchema, newLabelElement, physicalInput, type LabelDefinition, type LabelElement } from "./labelDefinition";
import { LabelElementFields } from "./LabelElementFields";
import { useDesignerPreview } from "./useDesignerPreview";

type Props = { template: LabelTemplate; version: LabelVersion; onBusyChange?: (busy: boolean) => void; onClose: () => void; onSaved: (template: LabelTemplate, versions: LabelVersion[]) => void };
export function LabelDesigner({ template, version, onBusyChange, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const [target, setTarget] = useState({ template, version });
  const [fonts, setFonts] = useState<string[]>([]);
  const [fontError, setFontError] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const [type, setType] = useState<LabelElement["type"]>("Text");
  const [dpi, setDpi] = useState(203);
  const [reloadRequired, setReloadRequired] = useState(false);
  const request = useLabelsRequest(onBusyChange);
  const [closing, setClosing] = useState(false);
  const transition = useLabelsTransition(request.busy, value => { setClosing(value); onBusyChange?.(value); });
  const busy = request.busy || closing;
  const form = useForm<LabelDefinition>({ resolver: zodResolver(labelDefinitionSchema), defaultValues: JSON.parse(version.definitionJson) as LabelDefinition });
  const { register, control, handleSubmit, reset, watch, formState: { errors, isDirty } } = form;
  const { append, remove, move } = useFieldArray({ control, name: "elements", keyName: "formKey" });
  const doc = watch();
  const preview = useDesignerPreview(JSON.stringify(doc), dpi);
  useUnsavedChangesGuard(isDirty);
  useEffect(() => {
    const abort = new AbortController();
    labelsService.fonts(abort.signal).then(v => { if (!abort.signal.aborted) setFonts(v); }).catch(() => { if (!abort.signal.aborted) setFontError(true); });
    return () => abort.abort();
  }, []);
  const save = handleSubmit(async definition => {
    if (reloadRequired) return;
    let persisted = false;
    await request.run(async () => {
      const updated = await labelsService.changeTemplate(target.template.id, { action: "UpdateDraft", rowVersion: target.template.rowVersion, versionId: target.version.id, versionRowVersion: target.version.rowVersion, definitionJson: JSON.stringify(definition) });
      persisted = true;
      return { updated, versions: await labelsService.versions(updated.id) };
    }, ({ updated, versions }) => {
      const current = versions.find(v => v.id === target.version.id && !v.isPublished);
      if (!current) { setReloadRequired(true); request.setError(t("labels.conflict")); return; }
      setTarget({ template: updated, version: current });
      reset(JSON.parse(current.definitionJson) as LabelDefinition);
      onSaved(updated, versions);
    }, e => {
      if (persisted || (axios.isAxiosError(e) && (!e.response || e.response.status === 409))) setReloadRequired(true);
      applyServerErrors(e, form.setError);
    });
  });
  const reload = () => transition(() => { onClose(); });
  const index = doc.elements.findIndex(v => v.id === selected);
  return <FormProvider {...form}><section aria-label={t("labels.design.title")}>
    <h2>{t("labels.design.title")} · {template.name}</h2>
    <ZHPageNotice variant="info" message={t("labels.design.fictitious")} />
    {(request.error || preview.error || fontError) && <ZHPageNotice variant="error" message={request.error || preview.error || t("labels.requestError")} />}
    {Object.keys(errors).length > 0 && <ZHPageNotice variant="error" message={t("labels.design.invalid")} />}
    <form onSubmit={save}>
      <ZHGrid cols={2}>{(["widthMm", "heightMm"] as const).map(key => <ZHField key={key} label={`${t(`labels.design.${key}`)} (mm)`} error={errors[key]?.message}><ZhTextInput inputMode="decimal" {...register(key, physicalInput)} disabled={busy} /></ZHField>)}</ZHGrid>
      <div className="zh-form-actions">
        <ZHBtn type="submit" disabled={busy || reloadRequired}>{t("labels.design.save")}</ZHBtn>
        <ZHBtn type="button" disabled={busy} onClick={reload}>{t(request.error ? "labels.reload" : "labels.cancel")}</ZHBtn>
      </div>
      <ZHField label={t("labels.design.type")}><ZhSelect value={type} disabled={busy} onChange={e => setType(e.target.value as LabelElement["type"])}>{["Text", "Barcode", "Logo", "Line", "Rectangle"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>
      <ZHBtn type="button" disabled={busy || doc.elements.length >= 50 || (type === "Text" && !fonts.length)} onClick={() => { const element = newLabelElement(type, fonts[0] ?? ""); append(element); setSelected(element.id); }}>{t("labels.design.add")}</ZHBtn>
      <ZHDataTable rows={doc.elements} rowKey={v => v.id} emptyMessage={t("labels.design.empty")} columns={[
        { key: "type", header: t("labels.design.type"), render: v => t(`labels.design.${v.type}`) },
        { key: "actions", header: t("labels.actions"), render: (v) => {
          const i = doc.elements.findIndex(element => element.id === v.id);
          return <div className="zh-form-actions">
            <ZHBtn type="button" disabled={busy} onClick={() => setSelected(v.id)}>{t("labels.design.select")}</ZHBtn>
            <ZHBtn type="button" disabled={busy || i === 0} onClick={() => move(i, i - 1)}>{t("labels.design.up")}</ZHBtn>
            <ZHBtn type="button" disabled={busy || i === doc.elements.length - 1} onClick={() => move(i, i + 1)}>{t("labels.design.down")}</ZHBtn>
            <ZHBtn type="button" disabled={busy} onClick={() => { remove(i); if (selected === v.id) setSelected(null); }}>{t("labels.design.remove")}</ZHBtn>
          </div>;
        } },
      ]} />
      {index >= 0 && <LabelElementFields key={selected} element={doc.elements[index]} index={index} fonts={fonts} disabled={busy} />}
    </form>
    <ZHField label="DPI"><ZhSelect value={dpi} disabled={busy} onChange={e => setDpi(Number(e.target.value))}><option>203</option><option>300</option></ZhSelect></ZHField>
    <ZHBtn disabled={preview.busy || busy} onClick={() => void handleSubmit(() => preview.generate())()}>{t("labels.design.preview")}</ZHBtn>
    {preview.preview && <>
      {preview.preview.notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.design.notice.${notice.code}`)} (${doc.elements.findIndex(v => v.id === notice.elementId) + 1})`} />)}
      <iframe title={t("labels.design.preview")} src={`${preview.preview.url}#toolbar=0&navpanes=0`} width="100%" height="480" />
    </>}
  </section></FormProvider>;
}
