import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import type { DefaultAssignment, LabelDefault, LabelPaper, LabelTemplate } from "../api/labelsService";
import { defaultFormSchema } from "../schemas/labelSchemas";

export function LabelDefaultForm({ current, templates, papers, busy, save }: { current: LabelDefault | null; templates: LabelTemplate[]; papers: LabelPaper[]; busy: boolean; save: (assignment: DefaultAssignment, failure: (e: unknown) => void) => Promise<void> }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, reset, formState: { errors, isDirty } } = useForm({ resolver: zodResolver(defaultFormSchema), defaultValues: {
    templateId: current?.templateId ?? "", paperFormatId: current?.paperFormatId ?? "", profileName: current?.profileName ?? "", dpi: current?.dpi ?? 203,
  } });
  useUnsavedChangesGuard(isDirty);
  return <form onSubmit={handleSubmit(async v => {
    await save({ ...v, rowVersion: current?.rowVersion ?? null }, e => applyServerErrors(e, setError));
  })}>
    <ZHGrid cols={2}>
      <ZHField label={t("labels.template")} error={errors.templateId?.message}><ZhSelect {...register("templateId")} disabled={busy}>
        <option value="">{t("labels.select")}</option>
        {current && !templates.some(v => v.id === current.templateId) && <option value={current.templateId} disabled>{t("labels.unavailable")}</option>}
        {templates.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
      </ZhSelect></ZHField>
      <ZHField label={t("labels.paper")} error={errors.paperFormatId?.message}><ZhSelect {...register("paperFormatId")} disabled={busy}>
        <option value="">{t("labels.select")}</option>
        {current && !papers.some(v => v.id === current.paperFormatId) && <option value={current.paperFormatId} disabled>{t("labels.unavailable")}</option>}
        {papers.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
      </ZhSelect></ZHField>
      <ZHField label={t("labels.profile")} error={errors.profileName?.message}><ZhTextInput {...register("profileName")} disabled={busy} /></ZHField>
      <ZHField label="DPI" error={errors.dpi?.message}><ZhSelect {...register("dpi")} disabled={busy}><option value={203}>203</option><option value={300}>300</option></ZhSelect></ZHField>
    </ZHGrid>
    <div className="zh-form-actions"><ZHBtn type="submit" disabled={busy}>{t("labels.save")}</ZHBtn><ZHBtn type="button" disabled={busy} onClick={() => reset()}>{t("labels.cancel")}</ZHBtn></div>
  </form>;
}
