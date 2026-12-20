import { useI18n } from "../../../i18n/i18n";
import { useDynamicGeometry } from "../hooks/useDynamicGeometry";
import { designerSample, formatMm, type LabelElement } from "./labelDefinition";

const PT_TO_MM = 25.4 / 72;
const finite = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
/** Percentage of an axis (computed position and size). */
const pct = (value: number, total: number) => `${(value / total) * 100}%`;
/** Physical millimetres in container units of the label (cqw/cqh), so strokes and text scale with it. */
const cq = (mm: number, total: number, axis: "cqw" | "cqh") => `max(1px, ${(mm / total) * 100}${axis})`;

/** `incompatible`: barcodes the server engine rejects at the current resolution and sample (drawn distinctly, never as valid). */
/** Without `onSelect` the representation is read-only (published version consultation): elements are not interactive. */
type Props = { widthMm: unknown; heightMm: unknown; elements: Partial<LabelElement>[]; selected: string | null; invalid: Set<string>; incompatible: Set<string>; truncated: Set<string>; barcodeSample: string; onSelect?: (id: string) => void };
/**
 * Orientative, proportional representation of the label (no canvas, graphic engine or drag-and-drop).
 * Positions, sizes and painting order are faithful; measured text, barcode symbols and logos are drawn by
 * the server in the PDF preview, which is the definitive output.
 */
export function LabelSchematic({ widthMm, heightMm, ...rest }: Props) {
  const { t } = useI18n();
  if (!finite(widthMm) || !finite(heightMm) || widthMm <= 0 || heightMm <= 0)
    return <div className="lbl-schematic lbl-schematic--empty"><p className="zh-text-muted">{t("labels.design.schematicInvalid")}</p></div>;
  return <div className="lbl-schematic"><LabelFrame W={widthMm} H={heightMm} {...rest} /></div>;
}

function LabelFrame({ W, H, elements, selected, invalid, incompatible, truncated, barcodeSample, onSelect }: Omit<Props, "widthMm" | "heightMm"> & { W: number; H: number }) {
  const { t } = useI18n();
  // Fits the label inside the stage keeping its aspect ratio.
  const ref = useDynamicGeometry<HTMLDivElement>({ "aspect-ratio": `${W} / ${H}`, width: `min(100%, calc(var(--lbl-stage-height) * ${W / H}))` });
  return <div ref={ref} className="lbl-schematic__label" role="group" aria-label={t("labels.design.schematic").replace("{w}", formatMm(W)).replace("{h}", formatMm(H))}>
    {elements.map((e, i) => e.id && finite(e.xMm) && finite(e.yMm) && finite(e.widthMm) && finite(e.heightMm)
      ? <ElementBox key={e.id} element={e} index={i} W={W} H={H} selected={e.id === selected} invalid={invalid.has(e.id)} incompatible={incompatible.has(e.id)} truncated={truncated.has(e.id)} barcodeSample={barcodeSample} onSelect={onSelect} />
      : null)}
  </div>;
}

function ElementBox({ element: e, index, W, H, selected, invalid, incompatible, truncated, barcodeSample, onSelect }: { element: Partial<LabelElement>; index: number; W: number; H: number; selected: boolean; invalid: boolean; incompatible: boolean; truncated: boolean; barcodeSample: string; onSelect?: (id: string) => void }) {
  const { t } = useI18n();
  const ref = useDynamicGeometry<HTMLButtonElement>({ left: pct(e.xMm!, W), top: pct(e.yMm!, H), width: pct(e.widthMm!, W), height: pct(e.heightMm!, H) });
  const name = `${t(`labels.design.${e.type}`)} ${index + 1}`;
  const state = [selected ? "lbl-el--selected" : "", invalid ? "lbl-el--invalid" : "", incompatible ? "lbl-el--incompatible" : "", truncated ? "lbl-el--truncated" : ""].filter(Boolean).join(" ");
  const verdict = incompatible ? t(e.type === "Text" ? "labels.design.text.state.Overflow" : "labels.design.barcode.state.incompatible")
    : truncated ? t("labels.design.text.state.Truncated") : null;
  const label = verdict ? `${name} — ${verdict}` : name;
  if (!onSelect) return <span ref={ref} className={`lbl-el lbl-el--${e.type?.toLowerCase()} ${state}`} role="img" aria-label={label} title={label}>
    <ElementContent element={e} W={W} H={H} incompatible={incompatible} truncated={truncated} barcodeSample={barcodeSample} />
  </span>;
  return <button ref={ref} type="button" className={`lbl-el lbl-el--${e.type?.toLowerCase()} ${state}`}
    aria-pressed={selected} aria-label={t("labels.design.selectElement").replace("{name}", label)} title={label} onClick={() => onSelect(e.id!)}>
    <ElementContent element={e} W={W} H={H} incompatible={incompatible} truncated={truncated} barcodeSample={barcodeSample} />
  </button>;
}

function ElementContent({ element: e, W, H, incompatible, truncated, barcodeSample }: { element: Partial<LabelElement>; W: number; H: number; incompatible: boolean; truncated: boolean; barcodeSample: string }) {
  return <>
    {e.type === "Text" && <TextBody element={e} H={H} />}
    {e.type === "Text" && (incompatible || truncated) && <span className="material-symbols-outlined lbl-el__alert" aria-hidden="true">{incompatible ? "warning" : "content_cut"}</span>}
    {e.type === "Barcode" && <span className="lbl-el__barcode" aria-hidden="true"><span className="lbl-el__bars" />{e.showText && <span className="lbl-el__digits">{barcodeSample}</span>}{incompatible && <span className="material-symbols-outlined lbl-el__alert">warning</span>}</span>}
    {e.type === "Logo" && <span className="material-symbols-outlined lbl-el__logo" aria-hidden="true">image</span>}
    {e.type === "Line" && <LineBody element={e} W={W} H={H} />}
    {e.type === "Rectangle" && <RectangleBody strokeMm={finite(e.strokeMm) ? e.strokeMm : 0} H={H} />}
  </>;
}

/** Text drawn with the label typeface and its physical size: data values of the design, not module typography. */
function TextBody({ element: e, H }: { element: Partial<LabelElement>; H: number }) {
  const text = e.type === "Text" ? e : undefined;
  const ref = useDynamicGeometry<HTMLSpanElement>({
    "font-family": text?.fontFamily ? `"${text.fontFamily}", sans-serif` : undefined,
    "font-size": finite(text?.fontSizePt) ? cq(text.fontSizePt * PT_TO_MM, H, "cqh") : undefined,
    "font-weight": text?.bold ? "700" : "400",
    "text-align": text?.alignment === "Center" ? "center" : text?.alignment === "Right" ? "right" : "left",
  });
  // Representative fictitious data (the same as the PDF preview), never field names.
  const sample = text?.field !== undefined ? designerSample[text.field] : text?.text || "";
  return <span ref={ref} className={`lbl-el__text${text?.overflow === "Wrap" ? "" : " lbl-el__text--single"}`}>{sample}</span>;
}

function LineBody({ element: e, W, H }: { element: Partial<LabelElement>; W: number; H: number }) {
  const line = e.type === "Line" ? e : undefined;
  const stroke = finite(line?.strokeMm) ? line.strokeMm : 0;
  const vertical = line?.orientation === "Vertical";
  const ref = useDynamicGeometry<HTMLSpanElement>(vertical ? { width: cq(stroke, W, "cqw") } : { height: cq(stroke, H, "cqh") });
  return <span ref={ref} className={`lbl-el__line lbl-el__line--${vertical ? "v" : "h"}`} />;
}

function RectangleBody({ strokeMm, H }: { strokeMm: number; H: number }) {
  const ref = useDynamicGeometry<HTMLSpanElement>({ "border-width": cq(strokeMm, H, "cqh") });
  return <span ref={ref} className="lbl-el__rect" />;
}
