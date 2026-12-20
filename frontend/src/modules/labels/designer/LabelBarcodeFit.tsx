import type { Ref } from "react";
import { Badge } from "../../../components/PageShell";
import { ZHBtn, ZHField } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { LabelFieldGroup as DesignerGroup } from "../components/LabelFieldGroup";
import { sampleBarcodeTypes, type LabelBarcodeFit as Fit, type LabelBoxSize, type SampleBarcodeType } from "../api/labelsService";
import { formatMm } from "./labelDefinition";
import type { BarcodeCheckState } from "./useBarcodeCheck";

type Props = {
  name: string; widthMm: unknown; heightMm: unknown; dpi: number; check: BarcodeCheckState; fit: Fit | undefined;
  sampleType: SampleBarcodeType; sampleValue: string; onAdjust: (box: LabelBoxSize) => void; disabled: boolean;
  labelWidthMm: unknown; labelHeightMm: unknown; onGoToSample: () => void;
};
type FitStatus = "compatible" | "incompatible" | "checking" | "error" | "unverified";
/** Compatibility of one element for the current inputs; never a stale answer (see useBarcodeCheck). */
function fitStatus(check: BarcodeCheckState, fit: Fit | undefined): FitStatus {
  if (check.status === "idle") return "unverified";
  if (check.status === "error") return "error";
  if (check.status === "checking" || !fit) return "checking";
  return fit.compatible ? "compatible" : "incompatible";
}
const size = (w: unknown, h: unknown) => `${typeof w === "number" ? formatMm(w) : "—"} × ${typeof h === "number" ? formatMm(h) : "—"} mm`;

/**
 * Barcode compatibility as decided by the server engine (designer/barcode-check) for the current sample: sample,
 * current and minimum box, status and «fit to minimum». No geometry is computed here: values and the proposed box
 * come from the server.
 */
export function LabelBarcodeFit({ name, widthMm, heightMm, dpi, check, fit, sampleType, sampleValue, onAdjust, disabled, labelWidthMm, labelHeightMm, onGoToSample }: Readonly<Props>) {
  const { t } = useI18n();
  const status = fitStatus(check, fit);
  const badge = { compatible: "green", incompatible: "orange", checking: "gray", error: "orange", unverified: "orange" } as const;
  const adjustment = status === "compatible" || status === "incompatible" ? fit!.adjustment : null;
  // Already at the minimum size: the server keeps an in-bounds position, so nothing would change.
  const atMinimum = adjustment !== null && adjustment.widthMm === widthMm && adjustment.heightMm === heightMm;
  const vars = (text: string) => text.replaceAll("{name}", name).replaceAll("{dpi}", String(dpi))
    .replaceAll("{w}", fit ? formatMm(fit.required.widthMm) : "").replaceAll("{h}", fit ? formatMm(fit.required.heightMm) : "")
    .replaceAll("{aw}", size(widthMm, heightMm)).replaceAll("{label}", size(labelWidthMm, labelHeightMm));
  // Three different problems: the label itself is smaller than the sample symbol, the element is smaller than its
  // minimum (fixable with the fit), or the minimum would overlap other elements (fixable by moving them).
  const problem = status === "incompatible" ? (fit!.adjustmentBlocker ?? "Element") : null;
  return <DesignerGroup title={t("labels.design.barcode.title")} help={HELP_KEYS.LABELS_DESIGN_BARCODE}>
    <dl className="lbl-fit">
      <dt>{t("labels.design.barcode.sample")}</dt><dd className="lbl-fit__sample">{t(`labels.design.barcode.type.${sampleType}`)} · {sampleValue}</dd>
      <dt>{t("labels.design.barcode.current")}</dt><dd>{size(widthMm, heightMm)}</dd>
      <dt>{t("labels.design.barcode.minimum").replaceAll("{dpi}", String(dpi))}</dt>
      <dd>{fit && check.status === "ready" ? size(fit.required.widthMm, fit.required.heightMm) : t("labels.design.barcode.pending")}</dd>
      <dt>{t("labels.design.barcode.status")}</dt><dd><Badge variant={badge[status]} label={t(`labels.design.barcode.state.${status}`)} /></dd>
    </dl>
    <p className="zh-field-hint">{t("labels.design.barcode.sampleScope")}</p>
    <div role="status" aria-live="polite">
      {problem && <p className="zh-field-hint zh-field-hint--warning">{vars(t(`labels.design.barcode.problem.${problem}`))}</p>}
      {problem === "LabelTooSmall" && <SampleAdvice onGoToSample={onGoToSample} />}
      {status === "error" && check.status === "error" && <p className="zh-field-hint zh-field-hint--warning">{check.error}</p>}
      {status === "unverified" && <p className="zh-field-hint zh-field-hint--warning">{t("labels.design.barcode.unverified")}</p>}
    </div>
    <ZHBtn type="button" size="sm" icon="fit_screen" disabled={disabled || !adjustment || atMinimum} onClick={() => adjustment && onAdjust(adjustment)}>
      {t("labels.design.barcode.adjust")}
    </ZHBtn>
  </DesignerGroup>;
}

type SampleProps = {
  /** Target of «Ir a Configuración de prueba». */
  typeRef?: Ref<HTMLSelectElement>;
  type: SampleBarcodeType; value: string; editable: boolean; error: string | undefined; disabled: boolean;
  onType: (type: SampleBarcodeType) => void; onValue: (value: string) => void;
};
/**
 * Designer-level sample barcode (type and code) used by verification, approximate view and PDF preview. Code 128
 * accepts any value; the official server encoder validates it. EAN-13/EAN-8 show their fixed valid example.
 */
export function LabelBarcodeSampleFields({ typeRef, type, value, editable, error, disabled, onType, onValue }: Readonly<SampleProps>) {
  const { t } = useI18n();
  const label = (text: string) => <span className="zh-help-section">{text}<ZHFieldHelp helpKey={HELP_KEYS.LABELS_DESIGN_BARCODE} /></span>;
  return <>
    <ZHField density="compact" label={label(t("labels.design.barcode.sampleType"))} hint={t("labels.design.barcode.sampleHint")}>
      <ZhSelect ref={typeRef} value={type} disabled={disabled} aria-label={t("labels.design.barcode.sampleType")} onChange={e => onType(e.target.value as SampleBarcodeType)}>
        {sampleBarcodeTypes.map(v => <option key={v} value={v}>{t(`labels.design.barcode.type.${v}`)}</option>)}
      </ZhSelect>
    </ZHField>
    <ZHField density="compact" label={t("labels.design.barcode.sampleValue")} error={error}
      hint={t(editable ? "labels.design.barcode.sampleValueHint" : "labels.design.barcode.sampleFixedHint")}>
      <ZhTextInput value={value} disabled={disabled || !editable} maxLength={100} spellCheck={false} autoComplete="off"
        aria-label={t("labels.design.barcode.sampleValue")} onChange={e => onValue(e.target.value)} />
    </ZHField>
  </>;
}

/** The sample code may be what does not fit: point to «Configuración de prueba»; the product's real code is unaffected. */
export function SampleAdvice({ onGoToSample }: Readonly<{ onGoToSample: () => void }>) {
  const { t } = useI18n();
  return <div className="lbl-designer__advice">
    <p className="zh-field-hint">{t("labels.design.barcode.sampleAdvice")}</p>
    <ZHBtn type="button" size="sm" variant="ghost" icon="tune" onClick={onGoToSample}>{t("labels.design.barcode.goToSample")}</ZHBtn>
  </div>;
}
