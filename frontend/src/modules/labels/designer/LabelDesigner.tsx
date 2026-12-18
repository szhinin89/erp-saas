import { useEffect, useMemo, useState } from "react";
import { FormProvider, useFieldArray, useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import axios from "axios";
import { Badge } from "../../../components/PageShell";
import { ZHBtn, ZHField } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { applyServerErrors } from "../../lib/validationErrors";
import { labelsService, type LabelTemplate, type LabelVersion } from "../api/labelsService";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { formatMm, labelDefinitionSchema, labelElementTypes, physicalInput, placeLabelElement, type LabelDefinition, type LabelElement, type LabelElementType, type PlacementFailure } from "./labelDefinition";
import { LabelElementFields } from "./LabelElementFields";
import { LabelFieldGroup as DesignerGroup } from "../components/LabelFieldGroup";
import { LabelSchematic } from "./LabelSchematic";
import { useDesignerPreview } from "./useDesignerPreview";
import "../labels.css";

const typeIcon: Record<LabelElementType, string> = { Text: "title", Barcode: "barcode", Logo: "image", Line: "horizontal_rule", Rectangle: "crop_square" };
const MAX_ELEMENTS = 50;
type Props = { template: LabelTemplate; version: LabelVersion; onBusyChange?: (busy: boolean) => void; onClose: () => void; onSaved: (template: LabelTemplate, versions: LabelVersion[]) => void };

/** Workspace: compact header, tools and layers (left), proportional label (centre), properties (right). */
export function LabelDesigner({ template, version, onBusyChange, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const [target, setTarget] = useState({ template, version });
  const [fonts, setFonts] = useState<string[]>([]);
  const [fontError, setFontError] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const [placement, setPlacement] = useState<PlacementFailure | null>(null);
  const [dpi, setDpi] = useState(203);
  const [reloadRequired, setReloadRequired] = useState(false);
  const request = useLabelsRequest(onBusyChange);
  const [closing, setClosing] = useState(false);
  const transition = useLabelsTransition(request.busy, value => { setClosing(value); onBusyChange?.(value); });
  const busy = request.busy || closing;
  const form = useForm<LabelDefinition>({ resolver: zodResolver(labelDefinitionSchema), defaultValues: JSON.parse(version.definitionJson) as LabelDefinition });
  const { register, control, handleSubmit, reset, watch, trigger, formState: { errors, isDirty } } = form;
  const { append, remove, move } = useFieldArray({ control, name: "elements", keyName: "formKey" });
  const doc = watch();
  const preview = useDesignerPreview(JSON.stringify(doc), dpi);
  useUnsavedChangesGuard(isDirty);
  useEffect(() => {
    const abort = new AbortController();
    labelsService.fonts(abort.signal).then(v => { if (!abort.signal.aborted) setFonts(v); }).catch(() => { if (!abort.signal.aborted) setFontError(true); });
    return () => abort.abort();
  }, []);
  // Live, concrete errors: a change can invalidate other fields (e.g. narrowing the label pushes an element out).
  useEffect(() => {
    const subscription = watch((_, { type }) => { if (type === "change") void trigger(); });
    return () => subscription.unsubscribe();
  }, [watch, trigger]);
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
  const close = () => transition(() => { onClose(); });
  const add = (type: LabelElementType) => {
    const result = placeLabelElement(doc, type, fonts[0] ?? "");
    if ("reason" in result) { setPlacement(result); return; }
    setPlacement(null);
    append(result.element);
    setSelected(result.element.id);
  };
  const elementErrors = errors.elements as unknown as (Record<string, unknown> | undefined)[] | undefined;
  const invalid = useMemo(() => new Set(doc.elements.filter((_, i) => elementErrors?.[i]).map(v => v.id)), [doc.elements, elementErrors]);
  const index = doc.elements.findIndex(v => v.id === selected);
  const name = (e: Partial<LabelElement>, i: number) => `${t(`labels.design.${e.type}`)} ${i + 1}`;
  const summary = (e: Partial<LabelElement>) => e.type === "Text" ? (e.field !== undefined ? t(`labels.design.field.${e.field}`) : e.text || t("labels.design.fixed")) : "";
  const placementMessage = placement && (placement.reason === "invalidLabel" ? t("labels.design.placement.invalidLabel")
    : t(`labels.design.placement.${placement.reason}`).replace("{w}", formatMm(placement.minWidth)).replace("{h}", formatMm(placement.minHeight)));
  const hasErrors = Object.keys(errors).length > 0;

  return <FormProvider {...form}><form className="lbl-designer" aria-label={t("labels.design.title")} onSubmit={save} noValidate>
    <header className="lbl-designer__header">
      <div className="lbl-designer__identity">
        <h2 className="lbl-designer__name">{target.template.name}</h2>
        <Badge variant="blue" label={t("labels.status.draft").replace("{n}", String(target.version.versionNumber))} />
        {isDirty && <Badge variant="orange" label={t("labels.design.unsaved")} />}
      </div>
      <div className="lbl-designer__size">
        {(["widthMm", "heightMm"] as const).map(key => <ZHField key={key} density="compact" label={`${t(`labels.design.${key}`)} (mm)`} error={errors[key]?.message}>
          <ZhTextInput inputMode="decimal" {...register(key, physicalInput)} disabled={busy} />
        </ZHField>)}
      </div>
      <div className="lbl-actions">
        <ZHBtn type="button" disabled={busy} onClick={close}>{t(request.error ? "labels.reload" : "labels.cancel")}</ZHBtn>
        <ZHBtn type="submit" variant="primary" icon="save" disabled={busy || reloadRequired}>{t("labels.design.save")}</ZHBtn>
      </div>
    </header>
    {(request.error || fontError) && <ZHPageNotice variant="error" message={request.error || t("labels.design.fontError")} />}
    {hasErrors && <ZHPageNotice variant="error" message={t("labels.design.invalid")} />}
    <p className="zh-text-muted lbl-designer__guide">{t(doc.elements.length ? "labels.design.guide" : "labels.design.guideEmpty")}</p>
    <div className="lbl-designer__workspace">
      <aside className="lbl-designer__panel" aria-label={t("labels.design.tools")}>
        <DesignerGroup title={t("labels.design.add")}>
          <div className="lbl-tools">
            {labelElementTypes.map(type => <ZHBtn key={type} type="button" size="sm" icon={typeIcon[type]} aria-label={t("labels.design.addType").replace("{type}", t(`labels.design.${type}`))}
              disabled={busy || doc.elements.length >= MAX_ELEMENTS || (type === "Text" && !fonts.length)} onClick={() => add(type)}>{t(`labels.design.${type}`)}</ZHBtn>)}
          </div>
          {placementMessage && <p className="zh-field-hint zh-field-hint--warning" role="status">{placementMessage}</p>}
          {doc.elements.length >= MAX_ELEMENTS && <p className="zh-field-hint zh-field-hint--warning">{t("labels.design.maxElements")}</p>}
        </DesignerGroup>
        <DesignerGroup title={t("labels.design.layers")} help={HELP_KEYS.LABELS_DESIGN_LAYERS}>
          {doc.elements.length === 0 ? <p className="zh-text-muted">{t("labels.design.empty")}</p> : <ol className="lbl-layers">
            {doc.elements.map((e, i) => <li key={e.id} className={["lbl-layer", e.id === selected ? "lbl-layer--selected" : ""].filter(Boolean).join(" ")}>
              <button type="button" className="lbl-layer__select" aria-pressed={e.id === selected} onClick={() => setSelected(e.id)}>
                <span className="material-symbols-outlined zh-icon-md" aria-hidden="true">{typeIcon[e.type]}</span>
                <span className="lbl-layer__text"><span className="zh-row-title">{name(e, i)}</span>{summary(e) && <span className="zh-text-muted">{summary(e)}</span>}</span>
                {invalid.has(e.id) && <Badge variant="red" label={t("labels.design.review")} />}
              </button>
              <span className="lbl-layer__actions">
                <ZHIconButton icon="arrow_upward" variant="ghost" title={t("labels.design.up")} disabled={busy || i === 0} onClick={() => move(i, i - 1)} />
                <ZHIconButton icon="arrow_downward" variant="ghost" title={t("labels.design.down")} disabled={busy || i === doc.elements.length - 1} onClick={() => move(i, i + 1)} />
                <ZHIconButton icon="delete" variant="danger" title={t("labels.design.remove")} ariaLabel={`${t("labels.design.remove")} ${name(e, i)}`} disabled={busy} onClick={() => { remove(i); if (selected === e.id) setSelected(null); }} />
              </span>
            </li>)}
          </ol>}
        </DesignerGroup>
      </aside>
      <section className="lbl-designer__stage" aria-label={t("labels.design.stage")}>
        <div className="zh-help-section"><span className="zh-help-section__title">{t("labels.design.schematicTitle")}</span><ZHFieldHelp helpKey={HELP_KEYS.LABELS_DESIGN_SCHEMATIC} /></div>
        <LabelSchematic widthMm={doc.widthMm} heightMm={doc.heightMm} elements={doc.elements} selected={selected} invalid={invalid} onSelect={setSelected} />
        <p className="zh-text-muted">{t("labels.design.fictitious")}</p>
        <div className="lbl-preview-bar">
          <ZHField density="compact" label="DPI"><ZhSelect value={dpi} disabled={busy} onChange={e => setDpi(Number(e.target.value))}><option>203</option><option>300</option></ZhSelect></ZHField>
          <ZHBtn type="button" icon="picture_as_pdf" disabled={preview.busy || busy} onClick={() => void handleSubmit(() => preview.generate())()}>{t("labels.design.preview")}</ZHBtn>
        </div>
        {preview.error && <ZHPageNotice variant="error" message={preview.error} />}
        {preview.preview && <>
          {preview.preview.notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.design.notice.${notice.code}`)}: ${name(doc.elements.find(v => v.id === notice.elementId) ?? {}, doc.elements.findIndex(v => v.id === notice.elementId))}`} />)}
          <iframe className="lbl-pdf" title={t("labels.design.preview")} src={`${preview.preview.url}#toolbar=0&navpanes=0`} />
        </>}
      </section>
      <aside className="lbl-designer__panel" aria-label={t("labels.design.properties")}>
        {index >= 0 ? <>
          <h3 className="zh-row-title">{name(doc.elements[index], index)}</h3>
          {typeof elementErrors?.[index]?.message === "string" && <p className="zh-field-hint zh-field-hint--error">{elementErrors[index]!.message as string}</p>}
          <LabelElementFields key={selected} element={doc.elements[index]} index={index} fonts={fonts} disabled={busy} />
        </> : <p className="zh-text-muted">{t("labels.design.noSelection")}</p>}
      </aside>
    </div>
  </form></FormProvider>;
}
