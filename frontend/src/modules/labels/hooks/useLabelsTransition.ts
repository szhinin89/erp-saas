import { useEffect, useLayoutEffect, useRef } from "react";
import { releaseDiscardApproval, useDiscardConfirmation } from "../../../hooks/useUnsavedChangesGuard";

/** Internal navigation uses the same pending-form registry as the shell. */
export function useLabelsTransition(disabled = false) {
  const confirmDiscard = useDiscardConfirmation();
  const blocked = useRef(disabled);
  useLayoutEffect(() => { blocked.current = disabled; }, [disabled]);
  const alive = useRef(true);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  return (change: () => void) => {
    if (blocked.current) return;
    void confirmDiscard().then(ok => { if (ok && alive.current && !blocked.current) change(); }).finally(releaseDiscardApproval);
  };
}
