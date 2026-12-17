import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField } from "../../../components/zh/ZHForm";
import { ZhTextInput } from "../../../components/zh/inputs";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import { labelNameSchema } from "../schemas/labelSchemas";

export function TemplateNameForm({ name, initialDraft, busy, save, cancel }: { name: string; initialDraft?: boolean; busy: boolean; save: (name: string, failure: (e: unknown) => void) => Promise<void>; cancel: () => void }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, formState: { errors, isDirty } } = useForm({ resolver: zodResolver(labelNameSchema), defaultValues: { name } });
  useUnsavedChangesGuard(isDirty);
  return <form onSubmit={handleSubmit(v => save(v.name, e => applyServerErrors(e, setError)))}>
    {initialDraft && <ZHPageNotice variant="info" message={t("labels.initialDraft")} />}
    <ZHField label={t("labels.name")} error={errors.name?.message}><ZhTextInput {...register("name")} disabled={busy} /></ZHField>
    <div className="zh-form-actions">
      <ZHBtn type="submit" disabled={busy}>{t("labels.save")}</ZHBtn>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
    </div>
  </form>;
}
