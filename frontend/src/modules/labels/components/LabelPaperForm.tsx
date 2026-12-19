import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { Badge } from "../../../components/PageShell";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhNumberInput, ZhTextInput } from "../../../components/zh/inputs";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHToggleTile } from "../../../components/zh/ZHToggleTile";
import { HELP_KEYS } from "../../../help";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import type { LabelTemplate, PaperDefinition } from "../api/labelsService";
import { LabelFieldGroup as DesignerGroup } from "./LabelFieldGroup";
import { LabelRequestNotice, type LabelRequestState } from "./LabelNotices";
import { useDynamicGeometry } from "../hooks/useDynamicGeometry";
import { formatLabelSize } from "../designer/labelDefinition";
import { excessText } from "../labelFitText";
import { countText } from "../labelCounts";
import { labelFit, paperFormSchema, paperFromForm, paperLabelSpace, type LabelSpace, type PaperFormValues } from "../schemas/labelSchemas";

const FORM_ID = "label-paper-form";
const measures = ["widthMm", "heightMm", "leftMm", "topMm", "rightMm", "bottomMm", "gapXMm", "gapYMm"] as const;
type Measure = typeof measures[number];
function values(paper?: PaperDefinition): PaperFormValues {
  return { name: paper?.name ?? "", isRoll: paper?.isRoll ?? false, columns: paper?.columns ?? 1, rows: paper?.rows ?? 1,
    widthMm: String(paper?.widthMm ?? ""), heightMm: String(paper?.heightMm ?? ""),
    leftMm: String(paper?.leftMm ?? 0), topMm: String(paper?.topMm ?? 0), rightMm: String(paper?.rightMm ?? 0), bottomMm: String(paper?.bottomMm ?? 0), gapXMm: String(paper?.gapXMm ?? 0), gapYMm: String(paper?.gapYMm ?? 0) };
}
const hundredths = (mm: number) => Math.round(mm * 100);

/** Physical paper and the largest label it admits, kept visibly apart, with the schematic page (orientative). */
function PaperResult({ paper, space }: { paper: PaperDefinition | null; space: LabelSpace | null }) {
  const { t } = useI18n();
  if (!paper || !space || paper.widthMm <= 0 || paper.heightMm <= 0) return <p className="zh-text-muted">{t("labels.paperResult.pending")}</p>;
  const { leftMm: l, rightMm: r, topMm: top, bottomMm: b } = paper;
  const marginsFit = l + r < paper.widthMm && top + b < paper.heightMm;
  return <figure className="lbl-summary">
    {marginsFit && <div className="lbl-paper"><PaperPage paper={paper} /></div>}
    <figcaption className="zh-text-muted">{t(paper.isRoll ? "labels.paperFigure.roll" : "labels.paperFigure.sheet")
      .replace("{labels}", countText(t, "label", paper.columns * paper.rows)).replace("{columns}", countText(t, "column", paper.columns)).replace("{rows}", countText(t, "row", paper.rows))}</figcaption>
    <div className="lbl-facts">
      <p className="zh-row-title">{t("labels.paperSpace.physical").replace("{size}", formatLabelSize(paper))}</p>
      {space.widthMm !== null && space.heightMm !== null
        ? <p className="zh-row-title">{t("labels.paperSpace.available").replace("{size}", formatLabelSize({ widthMm: space.widthMm, heightMm: space.heightMm }))}</p>
        : <p className="zh-field-hint zh-field-hint--error">{t("labels.paperFigure.noSpace")}</p>}
    </div>
  </figure>;
}

function PaperPage({ paper: p }: { paper: PaperDefinition }) {
  const [w, h, l, top, r, b] = [p.widthMm, p.heightMm, p.leftMm, p.topMm, p.rightMm, p.bottomMm].map(hundredths);
  const [gx, gy] = p.isRoll ? [0, 0] : [hundredths(p.gapXMm), hundredths(p.gapYMm)];
  const areaW = w - l - r, areaH = h - top - b;
  const shown = { columns: Math.min(p.isRoll ? 1 : p.columns, 20), rows: Math.min(p.isRoll ? 1 : p.rows, 30) };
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

/** Published templates that fit or not in the format being edited (dimensional compatibility only). */
function PaperCompatibility({ space, templates }: { space: LabelSpace | null; templates: LabelTemplate[] | null | undefined }) {
  const { t } = useI18n();
  if (templates === undefined) return <p className="zh-text-muted">{t("labels.loading")}</p>;
  if (templates === null) return <p className="zh-text-muted">{t("labels.fit.noTemplates")}</p>;
  const published = templates.filter(v => v.isActive && v.publishedSize);
  if (!published.length) return <p className="zh-text-muted">{t("labels.fit.noTemplates")}</p>;
  if (!space) return <p className="zh-text-muted">{t("labels.paperResult.pending")}</p>;
  const rows = published.map(v => ({ template: v, fit: labelFit(v.publishedSize!, space) }));
  const compatible = rows.filter(r => r.fit.compatible).length;
  return <div className="lbl-summary">
    <p className="zh-row-title">{t("labels.fit.summary").replace("{ok}", String(compatible)).replace("{total}", String(rows.length))}</p>
    <ul className="lbl-fit-list" aria-label={t("labels.fit.title")}>
      {rows.map(({ template, fit }) => <li key={template.id}>
        <div className="lbl-badges">
          <span className="zh-row-title">{template.name}</span>
          <Badge variant={fit.compatible ? "green" : "red"} label={t(fit.compatible ? "labels.fit.compatible" : "labels.fit.incompatible")} />
        </div>
        <span className="zh-text-muted">{formatLabelSize(template.publishedSize!)}{fit.compatible ? "" : ` · ${excessText(t, fit)}`}</span>
      </li>)}
    </ul>
    <p className="zh-text-muted">{t("labels.fit.scope")}</p>
  </div>;
}

export function LabelPaperForm({ title, paper, templates, busy, save, cancel, request }: { title: string; paper?: PaperDefinition; templates: LabelTemplate[] | null | undefined; busy: boolean; save: (paper: PaperDefinition, failure: (e: unknown) => boolean) => Promise<void>; cancel: () => void; request: LabelRequestState }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, setValue, control, formState: { errors, isDirty } } = useForm<PaperFormValues>({ resolver: zodResolver(paperFormSchema), defaultValues: values(paper) });
  useUnsavedChangesGuard(isDirty);
  const current = useWatch({ control }) as PaperFormValues;
  const roll = current.isRoll;
  // Recomputed on every change of dimensions, margins, rows, columns or separations.
  const draft = paperFromForm(current);
  const space = draft && draft.widthMm > 0 && draft.heightMm > 0 ? paperLabelSpace(draft) : null;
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
  return <ZHModal open size="xl" title={title} subtitle={t("labels.paperSubtitle")} helpKey={HELP_KEYS.LABELS_PAPER_FORM} closeLabel={t("labels.cancel")} onClose={() => { if (!busy) cancel(); }}
    footer={<>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
      <ZHBtn type="submit" form={FORM_ID} variant="primary" disabled={busy}>{t("labels.save")}</ZHBtn>
    </>}>
    <LabelRequestNotice {...request} busy={busy} />
    <form id={FORM_ID} className="lbl-paper-form" noValidate onSubmit={handleSubmit(async data => {
      const definition = { ...data } as unknown as PaperDefinition;
      for (const key of measures) definition[key] = Number(data[key].replace(",", "."));
      await save(definition, e => applyServerErrors(e, setError));
    })}>
      <div className="lbl-paper-form__fields">
        <DesignerGroup title={t("labels.paperGroup.identity")}>
          <ZHField label={t("labels.name")} required error={errors.name?.message}><ZhTextInput {...register("name")} maxLength={150} disabled={busy} /></ZHField>
        </DesignerGroup>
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
          <p className="zh-text-muted">{t("labels.paperHint.margins")}</p>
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
      <div className="lbl-paper-form__result">
        <DesignerGroup title={t("labels.paperGroup.result")}>
          <PaperResult paper={draft} space={space} />
        </DesignerGroup>
        <DesignerGroup title={t("labels.fit.title")}>
          <PaperCompatibility space={space} templates={templates} />
        </DesignerGroup>
      </div>
    </form>
  </ZHModal>;
}
