import { Badge } from "../../../components/PageShell";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHModal } from "../../../components/zh/ZHModal";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import type { LabelTemplate, LabelVersion } from "../api/labelsService";
import { formatLabelSize as sizeText } from "../designer/labelDefinition";
import { LabelRequestNotice, type LabelRequestState } from "./LabelNotices";

/** State of one version: current or previous publication, or a previous draft pending in the designer. */
function VersionState({ template, version: v }: { template: LabelTemplate; version: LabelVersion }) {
  const { t } = useI18n();
  if (!v.isPublished) return <Badge variant="blue" label={t("labels.status.pendingDraft")} />;
  const current = v.id === template.currentPublishedVersionId;
  return <Badge variant={current ? "green" : "gray"} label={t(current ? "labels.status.current" : "labels.status.previous")} />;
}

/**
 * Version history: consultation only. «Consultar» opens the single designer read-only; «Usar como base» opens it as a
 * new template with that definition (nothing is persisted until Save). Versions are never modified here.
 */
export function TemplateVersions({ template, versions, busy, view, onUseAsBase, close, request }: {
  template: LabelTemplate; versions: LabelVersion[]; busy: boolean; view: (version: LabelVersion) => void;
  onUseAsBase: (version: LabelVersion) => void; close: () => void; request: LabelRequestState;
}) {
  const { t } = useI18n();
  return <ZHModal open size="lg" title={t("labels.versions")} subtitle={template.name} helpKey={HELP_KEYS.LABELS_TEMPLATES_HISTORY} closeLabel={t("labels.close")} onClose={() => { if (!busy) close(); }}
    footer={<ZHBtn type="button" disabled={busy} onClick={close}>{t("labels.close")}</ZHBtn>}>
    <LabelRequestNotice {...request} busy={busy} />
    <ZHDataTable rows={versions} rowKey={v => v.id} tableClassName="table--compact lbl-versions" emptyMessage={t("labels.noVersions")} columns={[
      { key: "version", header: t("labels.version"), render: v => <div className="lbl-summary">
        <ZHDataValue variant="strong">{`v${v.versionNumber}`}</ZHDataValue>
        <ZHDataValue variant="numeric">{sizeText(v)}</ZHDataValue>
      </div> },
      { key: "state", header: t("labels.state"), render: v => <VersionState template={template} version={v} /> },
      { key: "actions", header: t("labels.actions"), render: v => <div className="lbl-actions lbl-row-actions">
        <ZHBtn size="sm" variant="ghost" icon="visibility" disabled={busy} onClick={() => view(v)}>{t("labels.versionView.open")}</ZHBtn>
        <ZHBtn size="sm" variant="ghost" icon="content_copy" disabled={busy} onClick={() => onUseAsBase(v)}>{t("labels.design.useAsBase")}</ZHBtn>
      </div> },
    ]} />
  </ZHModal>;
}
