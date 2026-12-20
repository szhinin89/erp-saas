import { useCallback, useLayoutEffect, useRef, useState } from "react";
import axios from "axios";
import { useI18n } from "../../../i18n/i18n";
import { formatApiRequestError, readApiErrorCode } from "../../lib/apiError";
import { useAuthStore } from "../../../store/authStore";
import { LABEL_PREPARATION_STALE, labelPrintingService, type LabelPreparation, type LabelPrintPdf, type LabelPrintRequest } from "../api/labelsService";

export type PreparedPrint = { request: LabelPrintRequest; result: LabelPreparation };
export type PrintDocument = LabelPrintPdf & { url: string };

/**
 * Operational prepare → generate flow. Any change of the request (selection or configuration)
 * invalidates the preparation and the PDF; pending calls are aborted and late answers ignored.
 * A single Blob and object URL serve preview, download and print; the URL is revoked when replaced.
 */
export function useLabelPrint(request: LabelPrintRequest | null) {
  const { t } = useI18n();
  const key = request ? JSON.stringify(request) : "";
  const [prepared, setPrepared] = useState<PreparedPrint | null>(null);
  const [document, setDocument] = useState<PrintDocument | null>(null);
  const [busy, setBusy] = useState<"prepare" | "generate" | null>(null);
  const [error, setError] = useState("");
  const [stale, setStale] = useState(false);
  const pending = useRef<AbortController | null>(null);
  const url = useRef<string | null>(null);

  /** Revokes the current PDF URL and withdraws the PDF; the only Blob reference is released. */
  const dropDocument = useCallback(() => {
    if (url.current) URL.revokeObjectURL(url.current);
    url.current = null;
    setDocument(null);
  }, []);
  const reset = useCallback(() => {
    pending.current?.abort(); pending.current = null;
    dropDocument();
    setPrepared(null); setBusy(null); setError("");
  }, [dropDocument]);
  useLayoutEffect(() => { reset(); setStale(false); }, [key, reset]);
  useLayoutEffect(() => () => {
    pending.current?.abort(); pending.current = null;
    if (url.current) { URL.revokeObjectURL(url.current); url.current = null; }
  }, []);

  const start = (kind: "prepare" | "generate") => {
    if (pending.current) return null;
    const controller = new AbortController();
    pending.current = controller;
    const epoch = useAuthStore.getState().companySessionVersion;
    setBusy(kind); setError("");
    return { controller, current: () => !controller.signal.aborted && pending.current === controller && useAuthStore.getState().companySessionVersion === epoch };
  };
  const finish = (controller: AbortController) => { if (pending.current === controller) { pending.current = null; setBusy(null); } };
  const fail = (err: unknown) => setError(formatApiRequestError(err, { generic: t("labels.requestError") }));

  const prepare = async () => {
    if (!request) return;
    const call = start("prepare");
    if (!call) return;
    const snapshot = request;
    // A new preparation withdraws the previous one and its PDF before the call starts.
    dropDocument(); setPrepared(null); setStale(false);
    try {
      const result = await labelPrintingService.prepare(snapshot, call.controller.signal);
      if (!call.current()) return;
      setPrepared({ request: snapshot, result });
    } catch (err) {
      if (call.current()) fail(err);
    } finally { finish(call.controller); }
  };

  const generate = async () => {
    if (!prepared) return;
    const call = start("generate");
    if (!call) return;
    // A new generation withdraws the previous PDF; the preparation it needs is kept.
    dropDocument();
    try {
      const pdf = await labelPrintingService.generate(prepared.request, prepared.result.fingerprint, call.controller.signal);
      if (!call.current()) return;
      url.current = URL.createObjectURL(pdf.blob);
      setDocument({ ...pdf, url: url.current });
    } catch (err) {
      if (!call.current()) return;
      const staleFailure = readApiErrorCode(err) === LABEL_PREPARATION_STALE;
      if (staleFailure || (axios.isAxiosError(err) && err.response?.status === 403)) {
        // The preparation can no longer be used (changed data or lost authorization).
        finish(call.controller);
        reset();
        if (staleFailure) setStale(true); else fail(err);
        return;
      }
      fail(err);
    } finally { finish(call.controller); }
  };

  return { prepared, document, busy, error, stale, prepare, generate };
}
