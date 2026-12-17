import { useCallback, useEffect, useRef, useState } from "react";
import axios from "axios";
import { useI18n } from "../../../i18n/i18n";
import { formatApiRequestError } from "../../lib/apiError";
import { useAuthStore } from "../../../store/authStore";

export function useLabelsRequest(onBusyChange?: (busy: boolean) => void) {
  const { t } = useI18n();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const locked = useRef(false);
  const alive = useRef(true);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const run = useCallback(async <T,>(work: () => Promise<T>, success: (value: T) => void, failure?: (error: unknown) => void, options?: { confirm?: () => Promise<boolean>; blockNavigation?: boolean }) => {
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
        failure?.(err);
        setError(axios.isAxiosError(err) && err.response?.status === 409
          ? t("labels.conflict")
          : formatApiRequestError(err, { generic: t("labels.requestError") }));
      }
    } finally {
      locked.current = false;
      if (alive.current) {
        setBusy(false);
        if (options?.blockNavigation !== false) onBusyChange?.(false);
      }
    }
  }, [t, onBusyChange]);
  return { busy, error, setError, run };
}
