import { useEffect, useState } from "react";
import { labelsService, type DesignerBarcodeSample, type LabelBarcodeCheck } from "../api/labelsService";
import { formatApiRequestError } from "../../lib/apiError";
import { useI18n } from "../../../i18n/i18n";

/** Pause after the last edit before asking the server again (avoids one request per keystroke). */
export const BARCODE_CHECK_DELAY_MS = 300;

export type BarcodeCheckState =
  | { status: "idle" }
  | { status: "checking" }
  | { status: "ready"; result: LabelBarcodeCheck }
  | { status: "error"; error: string };

/**
 * Server verdict for every Barcode of the draft (POST designer/barcode-check). `definition` is null when there is
 * nothing to verify (invalid document, empty sample or no barcodes). Any change of definition, DPI or sample aborts the
 * pending request and discards its answer: only the result of the current inputs is ever exposed.
 */
export function useBarcodeCheck(definition: string | null, dpi: number, sample: DesignerBarcodeSample): BarcodeCheckState {
  const { t } = useI18n();
  const [state, setState] = useState<{ key: string; value: BarcodeCheckState } | null>(null);
  const { type, value } = sample;
  const key = definition === null ? null : JSON.stringify([dpi, type, value, definition]);
  useEffect(() => {
    if (definition === null || key === null) return;
    const controller = new AbortController();
    const timer = setTimeout(() => {
      labelsService.barcodeCheck(definition, dpi, { type, value }, controller.signal)
        .then(result => { if (!controller.signal.aborted) setState({ key, value: { status: "ready", result } }); })
        .catch(error => { if (!controller.signal.aborted) setState({ key, value: { status: "error", error: formatApiRequestError(error, { generic: t("labels.requestError") }) } }); });
    }, BARCODE_CHECK_DELAY_MS);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [definition, dpi, type, value, key, t]);
  if (key === null) return { status: "idle" };
  return state?.key === key ? state.value : { status: "checking" };
}
