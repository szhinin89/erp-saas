import { useLayoutEffect, useRef } from "react";
import { releaseDiscardApproval, useDiscardConfirmation } from "../../../hooks/useUnsavedChangesGuard";

/** Internal navigation uses the same pending-form registry as the shell. */
export function useLabelsTransition(disabled = false, onPendingChange?: (pending: boolean) => void) {
  const confirmDiscard = useDiscardConfirmation();
  const blocked = useRef(disabled);
  useLayoutEffect(() => { blocked.current = disabled; }, [disabled]);
  const alive = useRef(true);
  const pending = useRef(false);
  const release = useRef<(() => void) | null>(null);
  // Each lock is released exactly once: on answer (before running the change) or on unmount, never afterwards.
  const releaseLock = () => { const notify = release.current; release.current = null; notify?.(); };
  useLayoutEffect(() => { alive.current = true; return () => { alive.current = false; releaseLock(); }; }, []);
  return (change: () => void) => {
    if (blocked.current || pending.current) return;
    pending.current = true;
    release.current = () => onPendingChange?.(false);
    onPendingChange?.(true);
    void confirmDiscard().then(ok => { releaseLock(); if (ok && alive.current && !blocked.current) change(); }).finally(() => {
      pending.current = false;
      releaseLock();
      releaseDiscardApproval();
    });
  };
}
