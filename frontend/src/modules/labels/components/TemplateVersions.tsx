import { Badge } from "../../../components/PageShell";
import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHModal } from "../../../components/zh/ZHModal";
import { useI18n } from "../../../i18n/i18n";
import type { LabelTemplate, LabelVersion } from "../api/labelsService";

export type VersionAction = "Duplicate" | "CreateDraft" | "Design" | "Publish";
/** Version history: consult and administer versions. Published versions are immutable; only the current draft is designed or published. */
export function TemplateVersions({ template, versions, busy, act, close }: { template: LabelTemplate; versions: LabelVersion[]; busy: boolean; act: (action: VersionAction, version: LabelVersion) => void; close: () => void }) {
  const { t } = useI18n();
  const draft = (v: LabelVersion) => template.isActive && !v.isPublished && v.versionNumber === template.draftVersionNumber;
  return <ZHModal open size="lg" title={t("labels.versions")} subtitle={template.name} closeLabel={t("labels.close")} onClose={() => { if (!busy) close(); }}
    footer={<ZHBtn type="button" disabled={busy} onClick={close}>{t("labels.close")}</ZHBtn>}>
    <p className="zh-text-muted">{t("labels.versionsHint")}</p>
    <ZHDataTable rows={versions} rowKey={v => v.id} tableClassName="table--compact" emptyMessage={t("labels.noVersions")} columns={[
      { key: "version", header: t("labels.version"), render: v => `v${v.versionNumber}` },
      { key: "state", header: t("labels.state"), render: v => v.isPublished
        ? <Badge variant={v.id === template.currentPublishedVersionId ? "green" : "gray"} label={t(v.id === template.currentPublishedVersionId ? "labels.status.current" : "labels.status.previous")} />
        : <Badge variant="blue" label={t("labels.draft")} /> },
      { key: "actions", header: t("labels.actions"), render: v => <div className="lbl-actions">
        {draft(v) && <ZHBtn size="sm" variant="primary" icon="edit" disabled={busy} onClick={() => act("Design", v)}>{t("labels.design.edit")}</ZHBtn>}
        {draft(v) && <ZHBtn size="sm" icon="publish" disabled={busy} onClick={() => act("Publish", v)}>{t("labels.publish")}</ZHBtn>}
        {template.isActive && v.id === template.currentPublishedVersionId && template.draftVersionNumber === null &&
          <ZHBtn size="sm" icon="edit_note" disabled={busy} onClick={() => act("CreateDraft", v)}>{t("labels.createDraft")}</ZHBtn>}
        <ZHBtn size="sm" variant="ghost" icon="content_copy" disabled={busy} onClick={() => act("Duplicate", v)}>{t("labels.duplicate")}</ZHBtn>
      </div> },
    ]} />
  </ZHModal>;
}
