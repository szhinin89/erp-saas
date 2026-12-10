import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { LoadingState } from "../../../../components/PageShell";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHBtn } from "../../../../components/zh/ZHForm";
import { ZhCheckbox } from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import { useAsync } from "../../../../hooks/useAsync";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { formatApiRequestError } from "../../../lib/apiError";
import { companyProfileService } from "../api/companyProfileService";
import {
  specialTaxResponsibilitySchema,
  type SpecialTaxResponsibilityValues,
} from "../schemas/specialTaxResponsibilitySchema";

/**
 * ADR-032 / ADR-053 §18 — responsabilidad de la empresa activa de aplicar ICE e IRBPNR en sus
 * ventas (fuente única `CompanySpecialTaxResponsibility`). Sin marcar, la venta no aplica ese
 * impuesto aunque el producto lo tenga configurado. Editar exige `erp.companies.update`; cada cambio
 * queda en el registro oficial de cambios de configuración.
 */
export function SpecialTaxResponsibilitySection() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const canEdit = canShow("erp.companies.update");
  const state = useAsync(() => companyProfileService.getSpecialTaxResponsibilities());
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const {
    register,
    handleSubmit,
    reset,
    watch,
    formState: { isDirty },
  } = useForm<SpecialTaxResponsibilityValues>({
    resolver: zodResolver(specialTaxResponsibilitySchema),
    defaultValues: { responsibilities: [] },
  });
  useUnsavedChangesGuard(isDirty);

  useEffect(() => {
    if (state.data) reset({ responsibilities: state.data });
  }, [state.data, reset]);

  const onSubmit = handleSubmit(async (values) => {
    if (!canEdit) return;
    setSaveError(null);
    setSaved(false);
    setSaving(true);
    try {
      const updated = await companyProfileService.updateSpecialTaxResponsibilities(
        values.responsibilities.map(({ sriTaxCategoryCode, isResponsibleOnSales }) => ({
          sriTaxCategoryCode,
          isResponsibleOnSales,
        })),
      );
      reset({ responsibilities: updated });
      setSaved(true);
    } catch (err) {
      setSaveError(
        formatApiRequestError(err, { offline: t("common.apiUnreachable"), generic: t("common.errorGeneric") }),
      );
    } finally {
      setSaving(false);
    }
  });

  const rows = watch("responsibilities");
  return (
    <form onSubmit={onSubmit} aria-label={t("settings.company.fiscal.specialTaxes")}>
      {saveError && <ZHPageNotice variant="error" message={t("common.errorPrefix")} detail={saveError} />}
      {state.error && <ZHPageNotice variant="error" message={t("common.errorPrefix")} detail={state.error} />}
      {saved && <p role="status" className="zh-text-muted">{t("settings.company.saved")}</p>}
      <div className="pg-section">
        <div className="pg-section-header">
          <div className="pg-section-header-left">
            <span className="material-symbols-outlined pg-section-icon">local_drink</span>
            <p className="pg-section-label">{t("settings.company.fiscal.specialTaxes")}</p>
          </div>
        </div>
        <div className="pg-section-body">
          <p className="zh-text-muted zh-text-xs">{t("settings.company.fiscal.specialTaxesHint")}</p>
          {state.loading ? (
            <LoadingState />
          ) : (
            rows.map((row, index) => (
              <ZhCheckbox
                key={row.sriTaxCategoryCode}
                {...register(`responsibilities.${index}.isResponsibleOnSales`)}
                disabled={saving || !canEdit}
                label={t("settings.company.fiscal.specialTaxResponsible").replace("{{tax}}", row.name)}
              />
            ))
          )}
        </div>
      </div>
      <div className="pg-actions-bar">
        <div className="pg-actions-buttons">
          <ZHBtn
            variant="ghost"
            size="md"
            type="button"
            disabled={saving || !isDirty}
            onClick={() => state.data && reset({ responsibilities: state.data })}
          >
            {t("settings.company.actions.discard")}
          </ZHBtn>
          <ZHBtn variant="primary" size="md" type="submit" disabled={saving || !canEdit || !isDirty}>
            <span className="material-symbols-outlined">save</span>
            {saving ? t("common.saving") : t("settings.company.actions.save")}
          </ZHBtn>
        </div>
      </div>
    </form>
  );
}
