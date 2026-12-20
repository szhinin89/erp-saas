import { formatMm } from "./designer/labelDefinition";

/** Excess of a label over the available space, per axis (e.g. "excede 2 mm de ancho y 2 mm de alto"). */
export function excessText(t: (key: string) => string, fit: { excessWidthMm: number; excessHeightMm: number }) {
  const parts = [fit.excessWidthMm > 0 && t("labels.fit.excessWidth").replace("{mm}", formatMm(fit.excessWidthMm)),
    fit.excessHeightMm > 0 && t("labels.fit.excessHeight").replace("{mm}", formatMm(fit.excessHeightMm))].filter(Boolean);
  return t("labels.fit.exceeds").replace("{excess}", parts.join(t("labels.fit.and")));
}
