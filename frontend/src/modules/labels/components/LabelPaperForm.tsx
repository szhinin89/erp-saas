import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhNumberInput, ZhTextInput } from "../../../components/zh/inputs";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHToggleTile } from "../../../components/zh/ZHToggleTile";
import { HELP_KEYS } from "../../../help";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import type { PaperDefinition } from "../api/labelsService";
import { LabelFieldGroup as DesignerGroup } from "./LabelFieldGroup";
import { useDynamicGeometry } from "../hooks/useDynamicGeometry";
import { formatMm } from "../designer/labelDefinition";
import { countText } from "../labelCounts";
import { paperFormSchema, paperHundredths, paperMaxLabel, type PaperFormValues } from "../schemas/labelSchemas";

const FORM_ID = "label-paper-form";
const measures = ["widthMm", "heightMm", "leftMm", "topMm", "rightMm", "bottomMm", "gapXMm", "gapYMm"] as const;
type Measure = typeof measures[number];
function values(paper?: PaperDefinition): PaperFormValues {
  return { name: paper?.name ?? "", isRoll: paper?.isRoll ?? false, columns: paper?.columns ?? 1, rows: paper?.rows ?? 1,
    widthMm: String(paper?.widthMm ?? ""), heightMm: String(paper?.heightMm ?? ""),
    leftMm: String(paper?.leftMm ?? 0), topMm: String(paper?.topMm ?? 0), rightMm: String(paper?.rightMm ?? 0), bottomMm: String(paper?.bottomMm ?? 0), gapXMm: String(paper?.gapXMm ?? 0), gapYMm: String(paper?.gapYMm ?? 0) };
}
const measureOk = (v: string) => /^\d+(?:[.,]\d{1,2})?$/.test(v ?? "");

/** Schematic page: margins, printable area and the grid of label slots (orientative). */
function PaperSchematic({ v }: { v: PaperFormValues }) {
  const { t } = useI18n();
  if (!measures.every(k => measureOk(v[k]))) return null;
  const [w, h, l, top, r, b, gx, gy] = measures.map(k => paperHundredths(v[k]));
  const columns = Number(v.columns), rows = Number(v.rows);
  if (w <= 0 || h <= 0 || l + r >= w || top + b >= h || !(columns >= 1) || !(rows >= 1)) return null;
  // A roll has one cell and no separations; a sheet divides the printable area between its cells.
  const maxW = v.isRoll ? paperMaxLabel(w, l, r, 0, 1) : paperMaxLabel(w, l, r, gx, columns);
  const maxH = v.isRoll ? paperMaxLabel(h, top, b, 0, 1) : paperMaxLabel(h, top, b, gy, rows);
  return <figure className="lbl-summary">
    <div className="lbl-paper"><PaperPage geometry={{ w, h, l, top, r, b, gx, gy, columns, rows }} /></div>
    <figcaption className="zh-text-muted">{t(v.isRoll ? "labels.paperFigure.roll" : "labels.paperFigure.sheet")
      .replace("{labels}", countText(t, "label", columns * rows)).replace("{columns}", countText(t, "column", columns)).replace("{rows}", countText(t, "row", rows))}</figcaption>
    {maxW !== null && maxH !== null
      ? <p className="zh-row-title">{t("labels.paperFigure.maxLabel").replace("{w}", formatMm(maxW)).replace("{h}", formatMm(maxH))}</p>
      : <p className="zh-field-hint zh-field-hint--error">{t("labels.paperFigure.noSpace")}</p>}
  </figure>;
}

type PaperGeometry = { w: number; h: number; l: number; top: number; r: number; b: number; gx: number; gy: number; columns: number; rows: number };
function PaperPage({ geometry: { w, h, l, top, r, b, gx, gy, columns, rows } }: { geometry: PaperGeometry }) {
  const areaW = w - l - r, areaH = h - top - b;
  const shown = { columns: Math.min(columns, 20), rows: Math.min(rows, 30) };
  // Computed geometry (dynamic values); appearance stays in labels.css.
  const page = useDynamicGeometry<HTMLDivElement>({ "aspect-ratio": `${w} / ${h}`, width: `min(100%, calc(14rem * ${w / h}))` });
  const area = useDynamicGeometry<HTMLDivElement>({
    left: `${(l / w) * 100}%`, top: `${(top / h) * 100}%`, width: `${(areaW / w) * 100}%`, height: `${(areaH / h) * 100}%`,
    "grid-template-columns": `repeat(${shown.columns}, minmax(0, 1fr))`, "grid-template-rows": `repeat(${shown.rows}, minmax(0, 1fr))`,
    "column-gap": `${Math.min(gx / areaW, 0.5) * 100}%`, "row-gap": `${Math.min(gy / areaH, 0.5) * 100}%`,
  });
  return <div ref={page} className="lbl-paper__page" aria-hidden="true">
    <div ref={area} className="lbl-paper__area">{Array.from({ length: shown.columns * shown.rows }, (_, i) => <span key={i} className="lbl-paper__cell" />)}</div>
  </div>;
}

export function LabelPaperForm({ title, paper, busy, save, cancel }: { title: string; paper?: PaperDefinition; busy: boolean; save: (paper: PaperDefinition, failure: (e: unknown) => void) => Promise<void>; cancel: () => void }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, setValue, control, formState: { errors, isDirty } } = useForm<PaperFormValues>({ resolver: zodResolver(paperFormSchema), defaultValues: values(paper) });
  useUnsavedChangesGuard(isDirty);
  const current = useWatch({ control }) as PaperFormValues;
  const roll = current.isRoll;
  const setKind = (isRoll: boolean) => {
    if (isRoll === roll) return;
    setValue("isRoll", isRoll, { shouldDirty: true });
    // A roll prints one label per page: one column, one row and no separations.
    if (isRoll) for (const [key, value] of [["columns", 1], ["rows", 1], ["gapXMm", "0"], ["gapYMm", "0"]] as const) setValue(key, value as never, { shouldDirty: true, shouldValidate: true });
  };
  const measure = (key: Measure, disabled = false) => <ZHField key={key} density="compact" label={`${t(`labels.${key}`)} (mm)`} error={errors[key]?.message}>
    {/* Physical geometry has no commercial PrecisionKind. Keep exact text; schema rejects excess scale without rounding. */}
    <ZhTextInput inputMode="decimal" {...register(key)} disabled={busy || disabled} />
  </ZHField>;
  return <ZHModal open size="xl" title={title} subtitle={t("labels.paperSubtitle")} closeLabel={t("labels.cancel")} onClose={() => { if (!busy) cancel(); }}
    footer={<>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
      <ZHBtn type="submit" form={FORM_ID} variant="primary" disabled={busy}>{t("labels.save")}</ZHBtn>
    </>}>
    <form id={FORM_ID} className="lbl-paper-form" noValidate onSubmit={handleSubmit(async data => {
      const definition = { ...data } as unknown as PaperDefinition;
      for (const key of measures) definition[key] = Number(data[key].replace(",", "."));
      await save(definition, e => applyServerErrors(e, setError));
    })}>
      <div className="lbl-paper-form__fields">
        <ZHField label={t("labels.name")} required error={errors.name?.message}><ZhTextInput {...register("name")} maxLength={150} disabled={busy} /></ZHField>
        <DesignerGroup title={t("labels.paperKind")} help={HELP_KEYS.LABELS_PAPER_KIND}>
          <div className="lbl-kind" role="group" aria-label={t("labels.paperKind")}>
            <ZHToggleTile icon="description" active={!roll} disabled={busy} title={t("labels.sheet")} subtitle={t("labels.sheetHint")} onClick={() => setKind(false)} />
            <ZHToggleTile icon="receipt_long" active={roll} disabled={busy} title={t("labels.roll")} subtitle={t("labels.rollHint")} onClick={() => setKind(true)} />
          </div>
        </DesignerGroup>
        <DesignerGroup title={t(roll ? "labels.paperGroup.rollPage" : "labels.paperGroup.page")} help={HELP_KEYS.LABELS_PAPER_PAGE}>
          <ZHGrid cols={2}>{measure("widthMm")}{measure("heightMm")}</ZHGrid>
        </DesignerGroup>
        <DesignerGroup title={t("labels.paperGroup.margins")} help={HELP_KEYS.LABELS_PAPER_MARGINS}>
          <ZHGrid cols={4}>{measure("topMm")}{measure("rightMm")}{measure("bottomMm")}{measure("leftMm")}</ZHGrid>
        </DesignerGroup>
        <DesignerGroup title={t("labels.paperGroup.grid")} help={HELP_KEYS.LABELS_PAPER_GRID}>
          {/* A roll does not use the four layout controls: their contract values (one cell) stay in the form state. */}
          {roll ? <>
            <p className="zh-text-muted">{t("labels.rollGrid")}</p>
            {(["columns", "rows", "gapXMm", "gapYMm"] as const).map(key => errors[key]?.message && <p key={key} className="zh-field-hint zh-field-hint--error">{errors[key]?.message}</p>)}
          </> : <ZHGrid cols={4}>
            {(["columns", "rows"] as const).map(key => <ZHField key={key} density="compact" label={t(`labels.${key}`)} error={errors[key]?.message}><ZhNumberInput {...register(key)} positiveOnly disabled={busy} /></ZHField>)}
            {measure("gapXMm")}{measure("gapYMm")}
          </ZHGrid>}
        </DesignerGroup>
      </div>
      <PaperSchematic v={current} />
    </form>
  </ZHModal>;
}
