import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { HELP_KEYS } from "../../../help";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import type { DefaultAssignment, LabelContext, LabelDefault, LabelPaper, LabelTemplate } from "../api/labelsService";
import { defaultFormSchema } from "../schemas/labelSchemas";
import { LabelFieldGroup } from "./LabelFieldGroup";

const FORM_ID = "label-default-form";
export type LabelSection = "templates" | "papers";
type Props = { context: LabelContext; current: LabelDefault | null; templates: LabelTemplate[]; papers: LabelPaper[]; busy: boolean;
  save: (assignment: DefaultAssignment, failure: (e: unknown) => void) => Promise<void>; cancel: () => void; openSection?: (section: LabelSection) => void };

/** Default of one context: published template, active format and PDF profile, all required (incomplete configurations are never sent). */
export function LabelDefaultForm({ context, current, templates, papers, busy, save, cancel, openSection }: Props) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, formState: { errors, isDirty } } = useForm({ resolver: zodResolver(defaultFormSchema), defaultValues: {
    templateId: current?.templateId ?? "", paperFormatId: current?.paperFormatId ?? "", profileName: current?.profileName ?? "", dpi: current?.dpi ?? 203,
  } });
  useUnsavedChangesGuard(isDirty);
  const missing = !templates.length || !papers.length;
  return <ZHModal open size="md" title={t("labels.defaultEditor").replace("{context}", t(`labels.context.${context}`))} subtitle={t(`labels.contextHint.${context}`)}
    closeLabel={t("labels.cancel")} onClose={() => { if (!busy) cancel(); }}
    footer={<>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
      <ZHBtn type="submit" form={FORM_ID} variant="primary" disabled={busy || missing}>{t("labels.save")}</ZHBtn>
    </>}>
    {current && !current.isValid && <ZHPageNotice variant="warning" message={t("labels.invalidDefault")} />}
    {!templates.length && <ZHPageNotice variant="warning" message={t("labels.noPublishedTemplates")} />}
    {!papers.length && <ZHPageNotice variant="warning" message={t("labels.noActivePapers")} />}
    {missing && openSection && <div className="lbl-actions">
      {!templates.length && <ZHBtn type="button" size="sm" icon="arrow_forward" disabled={busy} onClick={() => openSection("templates")}>{t("labels.goTemplates")}</ZHBtn>}
      {!papers.length && <ZHBtn type="button" size="sm" icon="arrow_forward" disabled={busy} onClick={() => openSection("papers")}>{t("labels.goPapers")}</ZHBtn>}
    </div>}
    <form id={FORM_ID} className="lbl-steps" noValidate onSubmit={handleSubmit(async v => {
      await save({ ...v, rowVersion: current?.rowVersion ?? null }, e => applyServerErrors(e, setError));
    })}>
      <LabelFieldGroup title={t("labels.defaultGroup.design")}>
        <ZHGrid cols={2}>
          <ZHField label={t("labels.template")} required error={errors.templateId?.message}><ZhSelect {...register("templateId")} disabled={busy || !templates.length}>
            <option value="">{t("labels.select")}</option>
            {current && !templates.some(v => v.id === current.templateId) && <option value={current.templateId} disabled>{t("labels.unavailable")}</option>}
            {templates.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
          </ZhSelect></ZHField>
          <ZHField label={t("labels.paper")} required error={errors.paperFormatId?.message}><ZhSelect {...register("paperFormatId")} disabled={busy || !papers.length}>
            <option value="">{t("labels.select")}</option>
            {current && !papers.some(v => v.id === current.paperFormatId) && <option value={current.paperFormatId} disabled>{t("labels.unavailable")}</option>}
            {papers.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
          </ZhSelect></ZHField>
        </ZHGrid>
      </LabelFieldGroup>
      <LabelFieldGroup title={t("labels.defaultGroup.profile")} help={HELP_KEYS.LABELS_PRINT_PROFILE}>
        <ZHGrid cols={2}>
          <ZHField label={t("labels.profile")} required error={errors.profileName?.message}><ZhTextInput {...register("profileName")} maxLength={100} placeholder={t("labels.profilePlaceholder")} disabled={busy} /></ZHField>
          <ZHField label={t("labels.dpi")} required error={errors.dpi?.message}><ZhSelect {...register("dpi")} disabled={busy}><option value={203}>203</option><option value={300}>300</option></ZhSelect></ZHField>
        </ZHGrid>
      </LabelFieldGroup>
    </form>
  </ZHModal>;
}
