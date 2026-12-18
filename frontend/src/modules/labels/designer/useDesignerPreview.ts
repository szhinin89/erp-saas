import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { labelsService, type DesignerBarcodeSample, type LabelPreviewNotice } from "../api/labelsService";
import { formatApiRequestError } from "../../lib/apiError";
import { useI18n } from "../../../i18n/i18n";

/** Server PDF of the draft; any change of definition, DPI or sample barcode (type or value) invalidates it. */
export function useDesignerPreview(definition: string, dpi: number, sample: DesignerBarcodeSample) {
  const { type, value } = sample;
  const { t } = useI18n();
  const [preview, setPreview] = useState<{ url: string; notices: LabelPreviewNotice[] } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const pending = useRef<AbortController | null>(null);
  const url = useRef<string | null>(null);
  useLayoutEffect(() => {
    pending.current?.abort(); pending.current = null;
    if (url.current) URL.revokeObjectURL(url.current);
    url.current = null;
    setPreview(null); setBusy(false); setError("");
    return () => { pending.current?.abort(); pending.current = null; if (url.current) URL.revokeObjectURL(url.current); url.current = null; };
  }, [definition, dpi, type, value]);
  useEffect(() => () => { pending.current?.abort(); }, []);
  const generate = async () => {
    if (pending.current) return;
    const controller = new AbortController(); pending.current = controller;
    setBusy(true); setError("");
    try {
      const result = await labelsService.preview(definition, dpi, { type, value }, controller.signal);
      if (controller.signal.aborted) return;
      if (url.current) URL.revokeObjectURL(url.current);
      url.current = URL.createObjectURL(result.blob);
      setPreview({ url: url.current, notices: result.notices });
    } catch (err) {
      if (!controller.signal.aborted) setError(formatApiRequestError(err, { generic: t("labels.requestError") }));
    } finally {
      if (pending.current === controller) { pending.current = null; setBusy(false); }
    }
  };
  return { preview, busy, error, generate };
}
