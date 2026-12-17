import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhCheckbox, ZhNumberInput, ZhTextInput } from "../../../components/zh/inputs";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import type { PaperDefinition } from "../api/labelsService";
import { paperFormSchema, type PaperFormValues } from "../schemas/labelSchemas";

const measures = ["widthMm", "heightMm", "leftMm", "topMm", "rightMm", "bottomMm", "gapXMm", "gapYMm"] as const;
function values(paper?: PaperDefinition): PaperFormValues {
  return { name: paper?.name ?? "", isRoll: paper?.isRoll ?? false, columns: paper?.columns ?? 1, rows: paper?.rows ?? 1,
    widthMm: String(paper?.widthMm ?? ""), heightMm: String(paper?.heightMm ?? ""),
    leftMm: String(paper?.leftMm ?? 0), topMm: String(paper?.topMm ?? 0), rightMm: String(paper?.rightMm ?? 0), bottomMm: String(paper?.bottomMm ?? 0), gapXMm: String(paper?.gapXMm ?? 0), gapYMm: String(paper?.gapYMm ?? 0) };
}
export function LabelPaperForm({ paper, busy, save, cancel }: { paper?: PaperDefinition; busy: boolean; save: (paper: PaperDefinition, failure: (e: unknown) => void) => Promise<void>; cancel: () => void }) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, formState: { errors, isDirty } } = useForm<PaperFormValues>({ resolver: zodResolver(paperFormSchema), defaultValues: values(paper) });
  useUnsavedChangesGuard(isDirty);
  return <form onSubmit={handleSubmit(async data => {
    const definition = { ...data } as unknown as PaperDefinition;
    for (const key of measures) definition[key] = Number(data[key].replace(",", "."));
    await save(definition, e => applyServerErrors(e, setError));
  })}>
    <ZHField label={t("labels.name")} error={errors.name?.message}><ZhTextInput {...register("name")} disabled={busy} /></ZHField>
    <ZHField label={t("labels.roll")}><ZhCheckbox {...register("isRoll")} disabled={busy} /></ZHField>
    <ZHGrid cols={2}>
      {measures.map(key => <ZHField key={key} label={`${t(`labels.${key}`)} (mm)`} error={errors[key]?.message}>
        {/* Physical geometry has no commercial PrecisionKind. Keep exact text; schema rejects excess scale without rounding. */}
        <ZhTextInput inputMode="decimal" {...register(key)} disabled={busy} />
      </ZHField>)}
      {(["columns", "rows"] as const).map(key => <ZHField key={key} label={t(`labels.${key}`)} error={errors[key]?.message}><ZhNumberInput {...register(key)} positiveOnly disabled={busy} /></ZHField>)}
    </ZHGrid>
    <div className="zh-form-actions"><ZHBtn type="submit" disabled={busy}>{t("labels.save")}</ZHBtn><ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn></div>
  </form>;
}
