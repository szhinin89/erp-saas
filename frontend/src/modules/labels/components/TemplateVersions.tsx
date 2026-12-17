import { ZHDataTable } from "../../../components/zh/ZHDataTable";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { useI18n } from "../../../i18n/i18n";
import type { LabelTemplate, LabelVersion, TemplateAction } from "../api/labelsService";

export function TemplateVersions({ template, versions, busy, act, editDesign }: { template: LabelTemplate; versions: LabelVersion[]; busy: boolean; act: (action: TemplateAction, version: LabelVersion) => void; editDesign?: (version: LabelVersion) => void }) {
  const { t } = useI18n();
  return <ZHDataTable rows={versions} rowKey={v => v.id} emptyMessage={t("labels.noVersions")} columns={[
    { key: "version", header: t("labels.version"), render: v => v.versionNumber },
    { key: "state", header: t("labels.state"), render: v => t(v.isPublished ? "labels.published" : "labels.draft") },
    { key: "actions", header: t("labels.actions"), render: v => <div className="zh-form-actions">
      <ZHBtn disabled={busy} onClick={() => act("Duplicate", v)}>{t("labels.duplicate")}</ZHBtn>
      {template.isActive && v.id === template.currentPublishedVersionId && template.draftVersionNumber === null &&
        <ZHBtn disabled={busy} onClick={() => act("CreateDraft", v)}>{t("labels.createDraft")}</ZHBtn>}
      {template.isActive && !v.isPublished && v.versionNumber === template.draftVersionNumber &&
        <ZHBtn disabled={busy} onClick={() => editDesign?.(v)}>{t("labels.design.edit")}</ZHBtn>}
      {template.isActive && !v.isPublished && v.versionNumber === template.draftVersionNumber &&
        <ZHBtn disabled={busy} onClick={() => act("Publish", v)}>{t("labels.publish")}</ZHBtn>}
    </div> },
  ]} />;
}
