import { useCallback, useEffect, useRef, useState } from "react";
import axios from "axios";
import { useI18n } from "../../../i18n/i18n";
import { formatApiRequestError, readApiErrorCode } from "../../lib/apiError";
import { useAuthStore } from "../../../store/authStore";

function failureMessage(t: (key: string) => string, err: unknown, conflict: boolean, fields: boolean) {
  if (conflict) return t("labels.conflict");
  if (fields) return t("labels.fieldErrors");
  return formatApiRequestError(err, { generic: t("labels.requestError") });
}

/**
 * `failure` receives the error first (e.g. applyServerErrors); when it reports field errors (true), the general
 * message only points to the marked fields. `conflict` marks HTTP 409: recovery is an explicit reload, never a retry.
 */
export function useLabelsRequest(onBusyChange?: (busy: boolean) => void) {
  const { t } = useI18n();
  const [busy, setBusy] = useState(false);
  const [error, setErrorState] = useState("");
  const [conflict, setConflict] = useState(false);
  const locked = useRef(false);
  const alive = useRef(true);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const setError = useCallback((value: string) => { setErrorState(value); setConflict(false); }, []);
  const run = useCallback(async <T,>(work: () => Promise<T>, success: (value: T) => void, failure?: (error: unknown) => boolean | void, options?: { confirm?: () => Promise<boolean>; blockNavigation?: boolean }) => {
    if (locked.current || !alive.current) return;
    locked.current = true;
    const epoch = useAuthStore.getState().companySessionVersion;
    const current = () => alive.current && useAuthStore.getState().companySessionVersion === epoch;
    setBusy(true);
    if (options?.blockNavigation !== false) onBusyChange?.(true);
    setError("");
    try {
      if (options?.confirm && !await options.confirm()) return;
      if (!current()) return;
      const result = await work();
      if (current()) success(result);
    } catch (err) {
      if (current()) {
        // A duplicate name (409 UNIQUE_VIOLATION) is corrected in the form, not by reloading.
        const isConflict = axios.isAxiosError(err) && err.response?.status === 409 && readApiErrorCode(err) !== "UNIQUE_VIOLATION";
        setErrorState(failureMessage(t, err, isConflict, failure?.(err) === true));
        setConflict(isConflict);
      }
    } finally {
      locked.current = false;
      if (alive.current) {
        setBusy(false);
        if (options?.blockNavigation !== false) onBusyChange?.(false);
      }
    }
  }, [t, onBusyChange, setError]);
  return { busy, error, conflict, setError, run };
}
