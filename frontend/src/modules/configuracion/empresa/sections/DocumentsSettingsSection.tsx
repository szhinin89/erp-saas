import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { LoadingState, NoAccessPage } from "../../../../components/PageShell";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHBtn, ZHField, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZhTextarea } from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import { useAsync } from "../../../../hooks/useAsync";
import { companyProfileService } from "../api/companyProfileService";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError } from "../../../lib/apiError";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import {
  companyDocumentsSchema,
  defaultCompanyDocumentsValues,
  type CompanyDocumentsValues,
} from "../schemas/companyDocumentsSchema";

export function DocumentsSettingsSection() {
  const { canShow } = usePermissionsUi();
  const { t } = useI18n();
  const canView = canShow("erp.companies.view");
  const canEdit = canShow("erp.companies.update");

  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const profileState = useAsync(() => companyProfileService.getProfile());

  const {
    register,
    handleSubmit,
    reset,
    setError: setFieldError,
    formState: { errors, isDirty },
  } = useForm<CompanyDocumentsValues>({
    resolver: zodResolver(companyDocumentsSchema),
    defaultValues: defaultCompanyDocumentsValues,
  });
  useUnsavedChangesGuard(isDirty);

  useEffect(() => {
    const profile = profileState.data;
    if (!profile) return;
    reset({ extraLegend: profile.extraLegend ?? "" });
  }, [profileState.data, reset]);

  const onSubmit = handleSubmit(async (values) => {
    if (!canEdit) return;
    setSaveError(null);
    setSaved(false);
    setSaving(true);
    try {
      await companyProfileService.updateDocuments({
        extraLegend: values.extraLegend || null,
      });
      setSaved(true);
      profileState.refetch();
    } catch (err) {
      const applied = applyServerErrors(err, setFieldError, (msg) =>
        setSaveError(msg),
      );
      if (!applied)
        setSaveError(
          formatApiRequestError(err, {
            offline: t("common.apiUnreachable"),
            generic: t("common.errorGeneric"),
          }),
        );
    } finally {
      setSaving(false);
    }
  });

  const handleDiscard = () => {
    setSaveError(null);
    setSaved(false);
    const profile = profileState.data;
    if (profile) {
      reset({ extraLegend: profile.extraLegend ?? "" });
    }
  };

  if (!canView) return <NoAccessPage title={t("settings.company.title")} />;
  if (profileState.loading) return <LoadingState />;

  return (
    <>
      {profileState.error && (
        <ZHPageNotice
          variant="error"
          message={t("common.errorPrefix")}
          detail={profileState.error}
        />
      )}
      {saveError && (
        <ZHPageNotice
          variant="error"
          message={t("common.errorPrefix")}
          detail={saveError}
        />
      )}
      {saved && (
        <ZHPageNotice variant="success" message={t("settings.company.saved")} />
      )}

      <form onSubmit={onSubmit}>
        <div className="pg-section">
          <div className="pg-section-header">
            <div className="pg-section-header-left">
              <span className="material-symbols-outlined pg-section-icon">
                description
              </span>
              <p className="pg-section-label">
                {t("settings.company.documents.title")}
              </p>
            </div>
          </div>
          <div className="pg-section-body">
            <ZHGrid cols={1}>
              <ZHField
                label={t("settings.company.documents.extraLegend")}
                hint={t("settings.company.documents.extraLegendHint")}
                error={errors.extraLegend?.message ? t(errors.extraLegend?.message) : undefined}
              >
                <ZhTextarea
                  className="zh-input"
                  rows={4}
                  maxLength={500}
                  disabled={saving || !canEdit}
                  {...register("extraLegend")}
                />
              </ZHField>
            </ZHGrid>
          </div>
        </div>

        <div className="pg-actions-bar">
          <div className="pg-actions-buttons">
            <ZHBtn
              variant="ghost"
              size="md"
              type="button"
              disabled={saving || !isDirty}
              onClick={handleDiscard}
            >
              {t("settings.company.actions.discard")}
            </ZHBtn>
            <ZHBtn
              variant="primary"
              size="md"
              type="submit"
              disabled={saving || !canEdit || !isDirty}
            >
              <span className="material-symbols-outlined">save</span>
              {saving ? t("common.saving") : t("settings.company.actions.save")}
            </ZHBtn>
          </div>
        </div>
      </form>
    </>
  );
}
