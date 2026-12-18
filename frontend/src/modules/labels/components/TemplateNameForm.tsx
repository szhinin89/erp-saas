import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhTextInput } from "../../../components/zh/inputs";
import { ZHModal } from "../../../components/zh/ZHModal";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import { labelNameSchema } from "../schemas/labelSchemas";

const FORM_ID = "label-template-name-form";
/** Name of a new, renamed or duplicated template, in the official modal (Cancel before the main action). */
export function TemplateNameForm({ title, subtitle, name, submitLabel, busy, save, cancel }: { title: string; subtitle?: string; name: string; submitLabel: string; busy: boolean; save: (name: string, failure: (e: unknown) => void) => Promise<void>; cancel: () => void }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, formState: { errors, isDirty } } = useForm({ resolver: zodResolver(labelNameSchema), defaultValues: { name } });
  useUnsavedChangesGuard(isDirty);
  return <ZHModal open size="sm" title={title} subtitle={subtitle} closeLabel={t("labels.cancel")} onClose={() => { if (!busy) cancel(); }}
    footer={<>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
      <ZHBtn type="submit" form={FORM_ID} variant="primary" disabled={busy}>{submitLabel}</ZHBtn>
    </>}>
    <form id={FORM_ID} onSubmit={handleSubmit(v => save(v.name, e => applyServerErrors(e, setError)))}>
      <ZHGrid cols={1}>
        <ZHField label={t("labels.name")} required error={errors.name?.message}><ZhTextInput {...register("name")} maxLength={150} disabled={busy} /></ZHField>
      </ZHGrid>
    </form>
  </ZHModal>;
}
