/** Triggers cuyo foco se está restaurando tras cerrar la ayuda (Escape): su onFocus no debe
 * reabrirla. El foco se despacha de forma síncrona dentro de focus(), por eso basta el set. */
const restoring = new WeakSet<HTMLElement>();

export function restoreHelpTriggerFocus(trigger: HTMLElement | null): void {
  if (!trigger) return;
  restoring.add(trigger);
  try {
    trigger.focus({ preventScroll: true });
  } finally {
    restoring.delete(trigger);
  }
}

export function isRestoringHelpTriggerFocus(trigger: HTMLElement): boolean {
  return restoring.has(trigger);
}
