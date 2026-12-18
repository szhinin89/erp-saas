import { Badge } from "../../../components/PageShell";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { LabelFieldGroup as DesignerGroup } from "../components/LabelFieldGroup";
import type { LabelTextFit as Fit } from "../api/labelsService";
import { formatMm } from "./labelDefinition";
import type { BarcodeCheckState } from "./useBarcodeCheck";

type Status = Fit["status"] | "checking" | "error" | "unverified";
const badge: Record<Status, "green" | "orange" | "red" | "gray"> = {
  Fits: "green", Truncated: "orange", Overflow: "orange", Unsupported: "orange", Empty: "orange", checking: "gray", error: "orange", unverified: "orange",
};
/** Verdict of one text for the current inputs; never a stale answer (see useBarcodeCheck). */
function textStatus(check: BarcodeCheckState, fit: Fit | undefined): Status {
  if (check.status === "idle") return "unverified";
  if (check.status === "error") return "error";
  if (check.status === "checking" || !fit) return "checking";
  return fit.status;
}

/** Correction advice: one line taller than the box only admits more height or a smaller font, whatever the policy. */
function guidance(fit: Fit | undefined, price: boolean): string {
  if (price) return "price";
  if (fit && fit.lineHeightMm > fit.available.heightMm) return "line";
  return fit?.overflow === "Wrap" ? "wrap" : "single";
}

/**
 * Text layout as decided by the server (LabelTextLayout and its official font metrics) with the sample data:
 * compatible, permitted truncation or overflow, and how to correct it. Nothing is measured here.
 */
export function LabelTextFit({ name, fit, check, price }: Readonly<{ name: string; fit: Fit | undefined; check: BarcodeCheckState; price: boolean }>) {
  const { t } = useI18n();
  const status = textStatus(check, fit);
  const ready = check.status === "ready" && fit !== undefined;
  const vars = (text: string) => !fit ? text : text.replaceAll("{name}", name)
    .replaceAll("{w}", formatMm(fit.required.widthMm)).replaceAll("{h}", formatMm(fit.required.heightMm))
    .replaceAll("{aw}", formatMm(fit.available.widthMm)).replaceAll("{ah}", formatMm(fit.available.heightMm))
    .replaceAll("{lines}", String(fit.lines)).replaceAll("{lh}", formatMm(fit.lineHeightMm));
  const overflowKey = guidance(fit, price);
  return <DesignerGroup title={t("labels.design.text.title")} help={HELP_KEYS.LABELS_DESIGN_OVERFLOW}>
    <dl className="lbl-fit">
      <dt>{t("labels.design.barcode.current")}</dt><dd>{fit && ready ? `${formatMm(fit.available.widthMm)} × ${formatMm(fit.available.heightMm)} mm` : "—"}</dd>
      <dt>{t("labels.design.text.required")}</dt>
      <dd>{fit && ready && fit.lines > 0 ? vars(t("labels.design.text.requiredValue")) : t("labels.design.barcode.pending")}</dd>
      <dt>{t("labels.design.barcode.status")}</dt><dd><Badge variant={badge[status]} label={t(`labels.design.text.state.${status}`)} /></dd>
    </dl>
    <p className="zh-field-hint">{t("labels.design.text.scope")}</p>
    <div role="status" aria-live="polite">
      {status === "Overflow" && <p className="zh-field-hint zh-field-hint--warning">{vars(t(`labels.design.text.overflow.${overflowKey}`))}</p>}
      {status === "Truncated" && <p className="zh-field-hint zh-field-hint--warning">{vars(t("labels.design.text.truncated"))}</p>}
      {status === "Unsupported" && <p className="zh-field-hint zh-field-hint--warning">{t("labels.design.text.unsupported")}</p>}
      {status === "error" && check.status === "error" && <p className="zh-field-hint zh-field-hint--warning">{check.error}</p>}
      {status === "unverified" && <p className="zh-field-hint zh-field-hint--warning">{t("labels.design.text.unverified")}</p>}
    </div>
  </DesignerGroup>;
}
