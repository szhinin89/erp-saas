import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";

/** Request state an open modal displays: error, conflict flag and the explicit reload. */
export type LabelRequestState = { error: string; conflict: boolean; onReload?: () => void };
/**
 * Request error where the user is working (inside the open modal or on the list). A conflict (HTTP 409) offers the
 * explicit reload; nothing is retried automatically and the typed values stay in the form.
 */
export function LabelRequestNotice({ error, conflict, busy, onReload }: { error: string; conflict: boolean; busy: boolean; onReload?: () => void }) {
  const { t } = useI18n();
  if (!error) return null;
  return <div className="lbl-notice">
    <ZHPageNotice variant="error" message={error} />
    {conflict && onReload && <div className="lbl-actions"><ZHBtn type="button" size="sm" icon="refresh" disabled={busy} onClick={onReload}>{t("labels.reloadNow")}</ZHBtn></div>}
  </div>;
}

export type LabelNextAction = { id: string; label: string; icon: string; onClick: () => void };
/** Optional next step after a completed operation: never navigates nor saves by itself. */
export function LabelNextSteps({ message, actions, busy, onDismiss }: { message: string; actions: LabelNextAction[]; busy: boolean; onDismiss: () => void }) {
  const { t } = useI18n();
  return <div className="lbl-notice">
    <ZHPageNotice variant="success" message={message} />
    <div className="lbl-actions">
      {actions.map(a => <ZHBtn key={a.id} type="button" size="sm" icon={a.icon} disabled={busy} onClick={a.onClick}>{a.label}</ZHBtn>)}
      <ZHBtn type="button" size="sm" variant="ghost" disabled={busy} onClick={onDismiss}>{t("labels.dismiss")}</ZHBtn>
    </div>
  </div>;
}
