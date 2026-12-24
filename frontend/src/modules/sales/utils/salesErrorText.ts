import {
  readApiErrorMessage,
  readApiErrorMessages,
  logApiDevError,
} from "../../lib/apiError";

/** Todos los `data.errors` del backend unidos en un solo texto legible cuando existen (nunca
 * solo el primero); si no hay ninguno, cae a `message.user` y luego al fallback local.
 * `message.dev` nunca llega al usuario: solo se registra en consola vía `logApiDevError`. */
export function extractErrorText(err: unknown, fallback: string): string {
  logApiDevError(err);
  const details = readApiErrorMessages(err);
  if (details.length > 0) return details.join(" • ");
  return readApiErrorMessage(err) ?? fallback;
}
