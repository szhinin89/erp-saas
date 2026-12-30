import { useCallback, useState } from "react";
import { useServerCalculation } from "../../../hooks/useServerCalculation";

/** `useServerCalculation` (pausa de edición y descarte de respuestas obsoletas) con reintento de la misma solicitud. */
export function useRetryableCalculation<TRequest, TResult>(
  request: TRequest | null,
  fetcher: (request: TRequest) => Promise<TResult>,
  formatError: (error: unknown) => string,
) {
  const [attempt, setAttempt] = useState(0);
  const calculation = useServerCalculation(
    request === null ? null : { request, attempt },
    (call: { request: TRequest }) => fetcher(call.request),
    formatError,
  );
  const retry = useCallback(() => setAttempt((n) => n + 1), []);
  return { ...calculation, retry };
}
