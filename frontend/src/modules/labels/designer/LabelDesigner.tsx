import { useEffect, useMemo, useRef, useState } from "react";
import { FormProvider, useFieldArray, useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import axios from "axios";
import { Badge } from "../../../components/PageShell";
import { ZHBtn, ZHField, ZHFormSection } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { applyServerErrors } from "../../lib/validationErrors";
import { initialLabelDefinition, labelsService, type LabelBoxSize, type DesignerBarcodeSample, type LabelTemplate, type LabelVersion, type SampleBarcodeType } from "../api/labelsService";
import { labelNameSchema } from "../schemas/labelSchemas";
import { LabelRequestNotice } from "../components/LabelNotices";
import { message } from "../../../lib/messages";
import { useLabelsRequest } from "../hooks/useLabelsRequest";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { designerBarcodeSample, formatMm, isValidLabelSize, labelDefinitionSchema, labelElementTypes, physicalInput, placeLabelElement, type LabelDefinition, type LabelElement, type LabelElementType, type PlacementFailure } from "./labelDefinition";
import { LabelBarcodeFit, LabelBarcodeSampleFields, SampleAdvice } from "./LabelBarcodeFit";
import { LabelTextFit } from "./LabelTextFit";
import { useBarcodeCheck } from "./useBarcodeCheck";
import { formatApiRequestError, readApiErrorCode } from "../../lib/apiError";
import { LabelElementFields } from "./LabelElementFields";
import { LabelFieldGroup as DesignerGroup } from "../components/LabelFieldGroup";
import { LabelSchematic } from "./LabelSchematic";
import { useDesignerPreview } from "./useDesignerPreview";
import "../labels.css";

const typeIcon: Record<LabelElementType, string> = { Text: "title", Barcode: "barcode", Logo: "image", Line: "horizontal_rule", Rectangle: "crop_square" };
const MAX_ELEMENTS = 50;
/**
 * What the single designer opens: a new template (definition only, nothing persisted until Save), an existing
 * template (its current publication and, if any, a previous draft) or one stored version (read-only consultation).
 */
export type DesignerSource =
  | { kind: "new"; definitionJson: string }
  | { kind: "template"; template: LabelTemplate; versions: LabelVersion[] }
  | { kind: "version"; template: LabelTemplate; version: LabelVersion };
type Props = { source: DesignerSource; onBusyChange?: (busy: boolean) => void; onClose: () => void; onSaved: (template: LabelTemplate) => void; onUseAsBase?: (definitionJson: string) => void };
type SaveBlock = "noChanges" | "name" | "errors" | "empty" | "reload";

/** Current publication, previous draft and the content the designer starts from. */
function templateState(source: DesignerSource) {
  if (source.kind === "new") return { published: undefined, draft: undefined, base: source.definitionJson };
  if (source.kind === "version") return { published: undefined, draft: undefined, base: source.version.definitionJson };
  const { template, versions } = source;
  const published = versions.find(v => v.isPublished && v.id === template.currentPublishedVersionId);
  const draft = versions.find(v => !v.isPublished && v.versionNumber === template.draftVersionNumber);
  return { published, draft, base: (published ?? draft)?.definitionJson ?? initialLabelDefinition };
}

/**
 * Single designer for creating, consulting and modifying a template. Opening and editing never write; Save validates
 * and publishes atomically on the server (versioning is internal). Workspace: compact header, tools and layers (left),
 * proportional label (centre), properties (right).
 */
export function LabelDesigner({ source, onBusyChange, onClose, onSaved, onUseAsBase }: Props) {
  const { t } = useI18n();
  const [current, setCurrent] = useState(source);
  const { published, draft, base } = templateState(current);
  const template = current.kind === "new" ? null : current.template;
  // A previous draft (from the former workflow) whose content differs from the current publication.
  const pendingDraft = published && draft && draft.definitionJson !== published.definitionJson ? draft : undefined;
  const [recovered, setRecovered] = useState(false);
  const [savedVersion, setSavedVersion] = useState<number | null>(null);
  const readOnly = current.kind === "version" || (template !== null && !template.isActive);
  const [fonts, setFonts] = useState<string[]>([]);
  const [fontError, setFontError] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const [placement, setPlacement] = useState<PlacementFailure | null>(null);
  const [placementError, setPlacementError] = useState("");
  const [adding, setAdding] = useState(false);
  const addRequest = useRef<AbortController | null>(null);
  useEffect(() => () => addRequest.current?.abort(), []);
  const [dpi, setDpi] = useState(203);
  // Designer-only preference: never stored in the template nor in Items.
  const [sampleType, setSampleType] = useState<SampleBarcodeType>("EAN13");
  // Editable Code 128 example (EAN-13/EAN-8 keep their valid server example). Transient: never saved anywhere.
  const [code128Value, setCode128Value] = useState(designerBarcodeSample.Code128);
  const sample = useMemo<DesignerBarcodeSample>(() => ({ type: sampleType, value: sampleType === "Code128" ? code128Value : null }), [sampleType, code128Value]);
  const sampleText = sample.value ?? designerBarcodeSample[sampleType];
  const sampleMissing = sample.value === "";
  const [reloadRequired, setReloadRequired] = useState(false);
  const request = useLabelsRequest(onBusyChange);
  const [closing, setClosing] = useState(false);
  const transition = useLabelsTransition(request.busy, value => { setClosing(value); onBusyChange?.(value); });
  const busy = request.busy || closing;
  // Consultation (a stored version or an inactive template) keeps the test configuration and preview, never edits.
  const locked = busy || readOnly;
  const form = useForm<LabelDefinition>({ resolver: zodResolver(labelDefinitionSchema), defaultValues: JSON.parse(base) as LabelDefinition });
  const { register, control, handleSubmit, reset, watch, trigger, setValue, formState: { errors, isDirty: definitionDirty } } = form;
  // The name is edited in the designer; it is not part of the label definition sent to preview or verification.
  const nameForm = useForm({ resolver: zodResolver(labelNameSchema), mode: "onChange", defaultValues: { name: template?.name ?? "" } });
  const nameValue = nameForm.watch("name");
  const isDirty = definitionDirty || nameForm.formState.isDirty;
  const { append, remove, move } = useFieldArray({ control, name: "elements", keyName: "formKey" });
  const doc = watch();
  const json = JSON.stringify(doc);
  const preview = useDesignerPreview(json, dpi, sample);
  // The server verifies barcodes only for a document it would accept; an invalid one stays "unverified".
  const checkableDefinition = useMemo(() => labelDefinitionSchema.safeParse(JSON.parse(json)), [json]);
  // One request verifies every barcode and text of the definition (designer/barcode-check).
  const checkable = checkableDefinition.success && checkableDefinition.data.elements.some(e => e.type === "Barcode" || e.type === "Text")
    ? JSON.stringify(checkableDefinition.data) : null;
  const check = useBarcodeCheck(sampleMissing ? null : checkable, dpi, sample);
  const fits = useMemo(() => new Map(check.status === "ready" ? check.result.elements.map(f => [f.elementId, f]) : []), [check]);
  const textFits = useMemo(() => new Map(check.status === "ready" ? check.result.texts.map(f => [f.elementId, f]) : []), [check]);
  // Elements the engine rejects (barcode without room, text that overflows or has no glyph) and permitted truncation.
  const incompatible = useMemo(() => new Set([...[...fits.values()].filter(f => !f.compatible).map(f => f.elementId),
    ...[...textFits.values()].filter(f => f.status === "Overflow" || f.status === "Unsupported").map(f => f.elementId)]), [fits, textFits]);
  const truncated = useMemo(() => new Set([...textFits.values()].filter(f => f.status === "Truncated").map(f => f.elementId)), [textFits]);
  const sampleTypeRef = useRef<HTMLSelectElement>(null);
  const goToSample = () => { const select = sampleTypeRef.current; select?.focus(); select?.scrollIntoView?.({ block: "center" }); };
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
  /** Recovers the previous draft into the designer (unsaved until Save, which publishes it as a new version). */
  const persistedRef = useRef(false);
  const recover = () => {
    if (!pendingDraft) return;
    reset(JSON.parse(pendingDraft.definitionJson) as LabelDefinition, { keepDefaultValues: true });
    setRecovered(true); setSelected(null); void trigger();
  };
  /** One server operation creates or updates the template and publishes the version; the values typed are kept on failure. */
  const persist = (definition: LabelDefinition) => request.run(async () => {
    const name = nameForm.getValues("name");
    const definitionJson = JSON.stringify(definition);
    const updated = current.kind === "template"
      ? await labelsService.saveTemplate(current.template.id, { rowVersion: current.template.rowVersion, name, definitionJson, ...(draft ? { draftId: draft.id, draftRowVersion: draft.rowVersion } : {}) })
      : await labelsService.createTemplate(name, definitionJson);
    persistedRef.current = true;
    return { updated, versions: await labelsService.versions(updated.id) };
  }, ({ updated, versions }) => {
    const next: DesignerSource = { kind: "template", template: updated, versions };
    const state = templateState(next);
    if (!state.published || state.draft) { setReloadRequired(true); request.setError(t("labels.conflict")); return; }
    setCurrent(next); setRecovered(false); setSavedVersion(state.published.versionNumber);
    reset(JSON.parse(state.published.definitionJson) as LabelDefinition);
    nameForm.reset({ name: updated.name });
    onSaved(updated);
  }, e => {
    if (readApiErrorCode(e) === "UNIQUE_VIOLATION") { nameForm.setError("name", { type: "server", message: t("labels.design.nameTaken") }); return true; }
    if (persistedRef.current || (axios.isAxiosError(e) && (!e.response || e.response.status === 409))) setReloadRequired(true);
    // Field errors stay next to their control: the name in the header, the definition in its panels.
    return applyServerErrors<LabelDefinition>(e, (field, error, options) => field === ("name" as typeof field)
      ? nameForm.setError("name", error, options) : form.setError(field, error, options));
  }, { confirm: pendingDraft && !recovered
    ? () => message.confirm({ title: t("labels.design.replaceDraft.title"), message: t("labels.design.replaceDraft.message").replace("{n}", String(pendingDraft.versionNumber)), variant: "warning" })
    : undefined });
  const save = async () => {
    if (readOnly || reloadRequired) return;
    persistedRef.current = false;
    const nameValid = await nameForm.trigger();
    await handleSubmit(async definition => { if (nameValid) await persist(definition); })();
  };
  // Close leaves directly; with pending changes it is Cancel and the official discard confirmation applies.
  const close = () => transition(() => { onClose(); });
  const place = (type: LabelElementType, minimum?: { widthMm: number; heightMm: number }) => {
    const result = placeLabelElement(doc, type, fonts[0] ?? "", minimum);
    if ("reason" in result) { setPlacement(type === "Barcode" && result.reason !== "invalidLabel" ? { ...result, reason: "barcode" } : result); return; }
    setPlacement(null);
    append(result.element);
    setSelected(result.element.id);
  };
  /** A new barcode starts at the minimum box the server computes for the sample, DPI and readable text. */
  const addBarcode = async () => {
    if (!isValidLabelSize(doc)) { setPlacement({ reason: "invalidLabel" }); return; }
    if (sampleMissing) { setPlacement(null); setPlacementError(t("labels.design.barcode.sampleRequired")); return; }
    const controller = new AbortController();
    addRequest.current?.abort(); addRequest.current = controller;
    setAdding(true); setPlacementError("");
    try {
      // The minimum depends only on sample, DPI and readable text: an empty label of the same size suffices.
      const size = JSON.stringify({ schemaVersion: 1, widthMm: doc.widthMm, heightMm: doc.heightMm, elements: [] });
      const result = await labelsService.barcodeCheck(size, dpi, sample, controller.signal);
      if (!controller.signal.aborted) place("Barcode", result.minimumWithText);
    } catch (error) {
      if (!controller.signal.aborted) { setPlacement(null); setPlacementError(formatApiRequestError(error, { generic: t("labels.requestError") })); }
    } finally {
      if (addRequest.current === controller) { addRequest.current = null; setAdding(false); }
    }
  };
  const add = (type: LabelElementType) => {
    setPlacementError("");
    if (type === "Barcode") { void addBarcode(); return; }
    place(type);
  };
  const adjust = (i: number, box: LabelBoxSize) => {
    for (const key of ["xMm", "yMm", "widthMm", "heightMm"] as const)
      setValue(`elements.${i}.${key}`, box[key], { shouldDirty: true });
    void trigger();
  };
  const elementErrors = errors.elements as unknown as (Record<string, unknown> | undefined)[] | undefined;
  const invalid = useMemo(() => new Set(doc.elements.filter((_, i) => elementErrors?.[i]).map(v => v.id)), [doc.elements, elementErrors]);
  const index = doc.elements.findIndex(v => v.id === selected);
  const name = (e: Partial<LabelElement>, i: number) => `${t(`labels.design.${e.type}`)} ${i + 1}`;
  const summary = (e: Partial<LabelElement>) => e.type === "Text" ? (e.field !== undefined ? t(`labels.design.field.${e.field}`) : e.text || t("labels.design.fixed")) : "";
  const placementMessage = placement && (placement.reason === "invalidLabel" ? t("labels.design.placement.invalidLabel")
    : t(`labels.design.placement.${placement.reason}`).replace("{w}", formatMm(placement.minWidth)).replace("{h}", formatMm(placement.minHeight)).replace("{dpi}", String(dpi)));
  const blocking = doc.elements.flatMap((e, i) => incompatible.has(e.id) ? [{ id: e.id, name: name(e, i) }] : []);
  const incompatibleNames = blocking.map(v => v.name);
  const selectedFit = index >= 0 && doc.elements[index].type === "Barcode" ? fits.get(doc.elements[index].id) : undefined;
  const selectedTextFit = index >= 0 && doc.elements[index].type === "Text" ? textFits.get(doc.elements[index].id) : undefined;
  const hasErrors = Object.keys(errors).length > 0;
  const definitionValid = checkableDefinition.success;
  // Real definition errors (blocking Save) differ from incompatibilities of the test sample (they never block Save).
  const invalidList = doc.elements.flatMap((e, i) => invalid.has(e.id) ? [{ id: e.id, name: name(e, i) }] : []);
  const nameError = nameForm.formState.errors.name?.message;
  const saveBlock: SaveBlock | null = readOnly ? null : reloadRequired ? "reload" : !isDirty ? "noChanges"
    : !nameValue.trim() || nameError ? "name" : hasErrors || !definitionValid ? "errors" : doc.elements.length === 0 ? "empty" : null;
  const stateBadge = current.kind === "new" ? <Badge variant="blue" label={t("labels.design.state.new")} />
    : current.kind === "version" ? <Badge variant="gray" label={t("labels.design.state.version").replace("{n}", String(current.version.versionNumber))} />
    : published ? <Badge variant="green" label={t("labels.design.state.current").replace("{n}", String(published.versionNumber))} />
    : <Badge variant="orange" label={t("labels.status.unpublished")} />;

  const selectedElement = index >= 0 ? doc.elements[index] : undefined;
  return <FormProvider {...form}><form className="lbl-designer" aria-label={t("labels.design.title")} onSubmit={e => { e.preventDefault(); void save(); }} noValidate>
    {/* 1 · Diseño de etiqueta: nombre, versión vigente, estado y acciones. */}
    <header className="lbl-designer__header">
      <div className="lbl-designer__identity">
        <p className="lbl-designer__eyebrow">{t("labels.design.section.design")}</p>
        <div className="lbl-designer__title">
          <ZHField density="compact" label={t("labels.name")} required error={nameError}>
            <ZhTextInput {...nameForm.register("name")} maxLength={150} disabled={locked} aria-label={t("labels.name")} />
          </ZHField>
          <div className="lbl-badges">
            {stateBadge}
            {template && !template.isActive && <Badge variant="gray" label={t("labels.status.inactive")} />}
            {isDirty && <Badge variant="orange" label={t("labels.design.unsaved")} />}
          </div>
        </div>
      </div>
      <div className="lbl-designer__commands">
        <div className="lbl-actions">
          {current.kind === "version" && onUseAsBase && <ZHBtn type="button" icon="content_copy" disabled={busy} onClick={() => onUseAsBase(current.version.definitionJson)}>{t("labels.design.useAsBase")}</ZHBtn>}
          <ZHBtn type="button" disabled={busy} onClick={close}>{t(isDirty ? "labels.cancel" : "labels.close")}</ZHBtn>
          {!readOnly && <ZHBtn type="submit" variant="primary" icon="save" disabled={busy || saveBlock !== null}>{t("labels.design.save")}</ZHBtn>}
        </div>
        {saveBlock && saveBlock !== "reload" && <p className="zh-field-hint" role="status">{t(`labels.design.saveBlock.${saveBlock}`)}</p>}
      </div>
    </header>
    {(request.error || fontError) && <LabelRequestNotice error={request.error || t("labels.design.fontError")} conflict={request.conflict || reloadRequired} busy={busy} onReload={close} />}
    {savedVersion !== null && !isDirty && <ZHPageNotice variant="success" message={t("labels.design.saved").replace("{n}", String(savedVersion))} />}
    {current.kind === "version" && <ZHPageNotice variant="info" message={t("labels.design.readOnly.version")} />}
    {current.kind === "template" && readOnly && <ZHPageNotice variant="info" message={t("labels.design.readOnly.inactive")} />}
    {pendingDraft && !readOnly && <div className="lbl-notice">
      <ZHPageNotice variant={recovered ? "info" : "warning"} message={t(recovered ? "labels.design.draft.recovered" : "labels.design.draft.pending")
        .replaceAll("{n}", String(pendingDraft.versionNumber)).replaceAll("{current}", String(published?.versionNumber ?? ""))} />
      {!recovered && <div className="lbl-actions"><ZHBtn type="button" size="sm" icon="restore" disabled={busy} onClick={recover}>
        {t("labels.design.draft.recover").replace("{n}", String(pendingDraft.versionNumber))}</ZHBtn></div>}
    </div>}
    {(hasErrors || invalidList.length > 0) && <div className="lbl-notice">
      <ZHPageNotice variant="error" message={t("labels.design.invalid")} />
      {invalidList.length > 0 && <div className="lbl-actions" aria-label={t("labels.design.invalidSelect")}>
        {invalidList.map(v => <ZHBtn key={v.id} type="button" size="sm" icon="ads_click" aria-pressed={v.id === selected} onClick={() => setSelected(v.id)}>
          {t("labels.design.selectBlocking").replace("{name}", v.name)}</ZHBtn>)}
      </div>}
    </div>}
    <p className="zh-text-muted lbl-designer__guide">{t(readOnly ? "labels.design.guideReadOnly" : doc.elements.length ? "labels.design.guide" : "labels.design.guideEmpty")}</p>
    <p className="zh-field-hint lbl-designer__guide">{t("labels.design.validationScope")}</p>
    <div className="lbl-designer__workspace">
      {/* 2 · Tamaño y 3 · Contenido: se guardan en la plantilla. */}
      <aside className="lbl-designer__panel lbl-designer__tools" aria-label={t("labels.design.tools")}>
        <ZHFormSection title={t("labels.design.section.size")} description={t("labels.design.section.sizeHint")}>
          <div className="lbl-designer__size">
            {(["widthMm", "heightMm"] as const).map(key => <ZHField key={key} density="compact" label={`${t(`labels.design.${key}`)} (mm)`} error={errors[key]?.message}>
              <ZhTextInput inputMode="decimal" {...register(key, physicalInput)} disabled={locked} />
            </ZHField>)}
          </div>
        </ZHFormSection>
        <ZHFormSection title={t("labels.design.section.content")}>
          <DesignerGroup title={t("labels.design.add")}>
            <div className="lbl-tools">
              {labelElementTypes.map(type => <ZHBtn key={type} type="button" size="sm" icon={typeIcon[type]} aria-label={t("labels.design.addType").replace("{type}", t(`labels.design.${type}`))}
                disabled={locked || adding || doc.elements.length >= MAX_ELEMENTS || (type === "Text" && !fonts.length)} onClick={() => add(type)}>{t(`labels.design.${type}`)}</ZHBtn>)}
            </div>
            {placementMessage && <p className="zh-field-hint zh-field-hint--warning" role="status">{placementMessage}</p>}
            {placement?.reason === "barcode" && <SampleAdvice onGoToSample={goToSample} />}
            {placementError && <p className="zh-field-hint zh-field-hint--error" role="status">{placementError}</p>}
            {doc.elements.length >= MAX_ELEMENTS && <p className="zh-field-hint zh-field-hint--warning">{t("labels.design.maxElements")}</p>}
          </DesignerGroup>
          <DesignerGroup title={t("labels.design.layers")} help={HELP_KEYS.LABELS_DESIGN_LAYERS}>
            {doc.elements.length === 0 ? <p className="zh-text-muted">{t("labels.design.empty")}</p> : <ol className="lbl-layers">
              {doc.elements.map((e, i) => <li key={e.id} className={["lbl-layer", e.id === selected ? "lbl-layer--selected" : ""].filter(Boolean).join(" ")}>
                <button type="button" className="lbl-layer__select" aria-pressed={e.id === selected} onClick={() => setSelected(e.id)}>
                  <span className="material-symbols-outlined zh-icon-md" aria-hidden="true">{typeIcon[e.type]}</span>
                  <span className="lbl-layer__text"><span className="zh-row-title">{name(e, i)}</span>{summary(e) && <span className="zh-text-muted">{summary(e)}</span>}</span>
                  {invalid.has(e.id) && <Badge variant="red" label={t("labels.design.review")} />}
                  {incompatible.has(e.id) && !invalid.has(e.id) && <Badge variant="orange" label={t("labels.design.sampleIssue")} />}
                  {truncated.has(e.id) && !invalid.has(e.id) && <Badge variant="orange" label={t("labels.design.text.state.Truncated")} />}
                </button>
                <span className="lbl-layer__actions">
                  <ZHIconButton icon="arrow_upward" variant="ghost" title={t("labels.design.up")} disabled={locked || i === 0} onClick={() => move(i, i - 1)} />
                  <ZHIconButton icon="arrow_downward" variant="ghost" title={t("labels.design.down")} disabled={locked || i === doc.elements.length - 1} onClick={() => move(i, i + 1)} />
                  <ZHIconButton icon="delete" variant="danger" title={t("labels.design.remove")} ariaLabel={`${t("labels.design.remove")} ${name(e, i)}`} disabled={locked} onClick={() => { remove(i); if (selected === e.id) setSelected(null); }} />
                </span>
              </li>)}
            </ol>}
          </DesignerGroup>
        </ZHFormSection>
      </aside>
      {/* 4 · Vista del diseño: representación aproximada. */}
      <section className="lbl-designer__stage" aria-label={t("labels.design.stage")}>
        <ZHFormSection title={t("labels.design.section.view")}>
          <LabelSchematic widthMm={doc.widthMm} heightMm={doc.heightMm} elements={doc.elements} selected={selected} invalid={invalid}
            incompatible={incompatible} truncated={truncated} barcodeSample={sampleText} onSelect={setSelected} />
          <div className="lbl-designer__note"><p className="zh-text-muted">{t("labels.design.fictitious")}</p><ZHFieldHelp helpKey={HELP_KEYS.LABELS_DESIGN_SCHEMATIC} /></div>
          {blocking.length > 0 && <>
            <ZHPageNotice variant="warning" message={t("labels.design.blockingNotice").replace("{names}", incompatibleNames.join(", "))} />
            <div className="lbl-actions" aria-label={t("labels.design.blockingSelect")}>
              {blocking.map(v => <ZHBtn key={v.id} type="button" size="sm" icon="ads_click" aria-pressed={v.id === selected} onClick={() => setSelected(v.id)}>
                {t("labels.design.selectBlocking").replace("{name}", v.name)}</ZHBtn>)}
            </div>
          </>}
        </ZHFormSection>
      </section>
      {/* 5 · Propiedades del elemento seleccionado: se guardan en la plantilla. */}
      <aside className="lbl-designer__panel lbl-designer__props" aria-label={t("labels.design.properties")}>
        <ZHFormSection title={t("labels.design.section.properties")}>
          {selectedElement ? <>
            <h4 className="lbl-designer__element"><span className="material-symbols-outlined zh-icon-md" aria-hidden="true">{typeIcon[selectedElement.type]}</span>{name(selectedElement, index)}</h4>
            {typeof elementErrors?.[index]?.message === "string" && <p className="zh-field-hint zh-field-hint--error">{elementErrors[index]!.message as string}</p>}
            <LabelElementFields key={selected} element={selectedElement} index={index} fonts={fonts} disabled={locked} />
            {selectedElement.type === "Text" && <LabelTextFit name={name(selectedElement, index)} fit={selectedTextFit} check={check}
              price={selectedElement.field === "price.final"} />}
            {selectedElement.type === "Barcode" && <LabelBarcodeFit name={name(selectedElement, index)} widthMm={selectedElement.widthMm}
              heightMm={selectedElement.heightMm} dpi={dpi} check={check} fit={selectedFit} sampleType={sampleType} sampleValue={sampleText}
              onAdjust={box => adjust(index, box)} disabled={locked} labelWidthMm={doc.widthMm} labelHeightMm={doc.heightMm} onGoToSample={goToSample} />}
          </> : <p className="zh-text-muted">{t("labels.design.noSelection")}</p>}
        </ZHFormSection>
      </aside>
      {/* 6 · Configuración de prueba y 7 · Vista previa PDF: parámetros transitorios, nunca se guardan. */}
      <section className="lbl-designer__test" aria-label={t("labels.design.section.test")}>
        <ZHFormSection title={t("labels.design.section.test")}>
          <div className="lbl-designer__transient"><Badge variant="gray" label={t("labels.design.notSaved")} /><p className="zh-text-muted">{t("labels.design.section.testHint")}</p></div>
          <div className="lbl-preview-bar__settings">
            <ZHField density="compact" label={<span className="zh-help-section">{t("labels.design.resolution")}<ZHFieldHelp helpKey={HELP_KEYS.LABELS_DESIGN_RESOLUTION} /></span>}>
              <ZhSelect value={dpi} disabled={busy} aria-label={t("labels.design.resolution")} onChange={e => setDpi(Number(e.target.value))}>
                <option value={203}>{t("labels.design.resolution.203")}</option>
                <option value={300}>{t("labels.design.resolution.300")}</option>
              </ZhSelect>
            </ZHField>
            <LabelBarcodeSampleFields typeRef={sampleTypeRef} type={sampleType} value={sampleText} editable={sampleType === "Code128"} disabled={busy}
              error={sampleMissing ? t("labels.design.barcode.sampleRequired") : check.status === "error" ? check.error : undefined}
              onType={setSampleType} onValue={setCode128Value} />
          </div>
        </ZHFormSection>
        <ZHFormSection title={t("labels.design.section.pdf")} description={t("labels.design.previewHint")}>
          <div className="lbl-preview-bar">
            <ZHBtn type="button" icon="picture_as_pdf" disabled={preview.busy || busy || sampleMissing || incompatibleNames.length > 0} onClick={() => void handleSubmit(() => preview.generate())()}>{t("labels.design.preview")}</ZHBtn>
          </div>
          {preview.error && <ZHPageNotice variant="error" message={preview.error} />}
          {preview.preview && <>
            {preview.preview.notices.map((notice, i) => <ZHPageNotice key={i} variant="warning" message={`${t(`labels.design.notice.${notice.code}`)}: ${name(doc.elements.find(v => v.id === notice.elementId) ?? {}, doc.elements.findIndex(v => v.id === notice.elementId))}`} />)}
            <iframe className="lbl-pdf" title={t("labels.design.preview")} src={`${preview.preview.url}#toolbar=0&navpanes=0`} />
          </>}
        </ZHFormSection>
      </section>
    </div>
  </form></FormProvider>;
}
