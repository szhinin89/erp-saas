import { useEffect, useMemo, useRef, useState } from "react";

const DEFAULT_DELAY_MS = 300;

/**
 * Estado de un cálculo realizado por el servidor (autoridad única, ADR-053). `ready` solo se ofrece
 * mientras el resultado corresponde exactamente a la solicitud vigente: al cambiar la solicitud, o
 * si una respuesta anterior llega tarde, el estado es `calculating` y nunca se muestra un resultado
 * obsoleto.
 */
export type ServerCalculationState<T> =
  | { status: "idle" | "calculating"; result: null; error: null }
  | { status: "ready"; result: T; error: null }
  | { status: "error"; result: null; error: string };

/**
 * Pide al servidor el cálculo de `request` (null = no hay nada que calcular) tras una pausa de
 * edición, sin solicitudes redundantes para la misma solicitud y descartando respuestas fuera de
 * orden. No calcula nada en el cliente.
 */
export function useServerCalculation<TRequest, TResult>(
  request: TRequest | null,
  fetcher: (request: TRequest) => Promise<TResult>,
  formatError: (error: unknown) => string,
  delayMs: number = DEFAULT_DELAY_MS,
): ServerCalculationState<TResult> {
  const key = request === null ? "" : JSON.stringify(request);
  const fetcherRef = useRef(fetcher);
  const formatErrorRef = useRef(formatError);
  fetcherRef.current = fetcher;
  formatErrorRef.current = formatError;
  const [answer, setAnswer] = useState<
    { key: string; result?: TResult; error?: string } | undefined
  >();

  useEffect(() => {
    if (!key) return;
    let current = true;
    const timer = setTimeout(() => {
      fetcherRef
        .current(JSON.parse(key) as TRequest)
        .then((result) => {
          if (current) setAnswer({ key, result });
        })
        .catch((err: unknown) => {
          if (current) setAnswer({ key, error: formatErrorRef.current(err) });
        });
    }, delayMs);
    return () => {
      current = false;
      clearTimeout(timer);
    };
  }, [key, delayMs]);

  return useMemo<ServerCalculationState<TResult>>(() => {
    if (!key) return { status: "idle", result: null, error: null };
    if (answer?.key !== key) return { status: "calculating", result: null, error: null };
    return answer.result !== undefined
      ? { status: "ready", result: answer.result, error: null }
      : { status: "error", result: null, error: answer.error ?? "" };
  }, [key, answer]);
}
