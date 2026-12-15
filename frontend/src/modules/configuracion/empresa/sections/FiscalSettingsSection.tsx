import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { LoadingState, NoAccessPage } from "../../../../components/PageShell";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHBtn, ZHField, ZHFormSection, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZHFieldHelp } from "../../../../components/zh/help";
import { HELP_KEYS } from "../../../../help";
import { ZHInfoRow } from "../../../../components/zh/ZHInfoRow";
import { ZHDataValue } from "../../../../components/zh/ZHDataValue";
import {
  ZhTextInput,
  ZhSelect,
  ZhDecimalInput,
  ZhDateInput,
  ZhCheckbox,
} from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import { useAsync } from "../../../../hooks/useAsync";
import { companyProfileService } from "../api/companyProfileService";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError } from "../../../lib/apiError";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { sriLookupFacade } from "../../../items/facades/sriLookupFacade";
import type { SriTaxRegimeLookup } from "../../../items/facades/sriLookupFacade";
import {
  companyFiscalSchema,
  defaultCompanyFiscalValues,
  normalizeRetentionAgentNo,
  type CompanyFiscalValues,
} from "../schemas/companyFiscalSchema";
import {
  consumerFinalMaxAmountSchema,
  type ConsumerFinalMaxAmountValues,
} from "../schemas/consumerFinalPolicySchema";
import type { ConsumerFinalMaxAmountSource } from "../../../../types/companyProfile";
import { SpecialTaxResponsibilitySection } from "./SpecialTaxResponsibilitySection";

const CONSUMER_FINAL_SOURCE_LABELS: Record<ConsumerFinalMaxAmountSource, string> =
  {
    Manual: "settings.company.fiscal.source.Manual",
    TaxRegimeDefault: "settings.company.fiscal.source.TaxRegimeDefault",
    Fallback: "settings.company.fiscal.source.Fallback",
  };

export function FiscalSettingsSection() {
  const { canShow } = usePermissionsUi();
  const { t } = useI18n();
  const canView = canShow("erp.companies.view");
  const canEdit = canShow("erp.companies.update");

  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [taxRegimes, setTaxRegimes] = useState<SriTaxRegimeLookup[]>([]);

  const profileState = useAsync(() => companyProfileService.getProfile());
  const savedTaxRegimeCode = profileState.data?.taxRegimeCode ?? "";
  const policyState = useAsync(() => companyProfileService.getFiscalPolicy());

  const [policySaving, setPolicySaving] = useState(false);
  const [policySaveError, setPolicySaveError] = useState<string | null>(null);
  const [policySaved, setPolicySaved] = useState(false);

  useEffect(() => {
    sriLookupFacade
      .taxRegimes()
      .then(setTaxRegimes)
      .catch(() => {});
  }, []);

  const {
    register,
    handleSubmit,
    reset,
    setError: setFieldError,
    formState: { errors, isDirty },
  } = useForm<CompanyFiscalValues>({
    resolver: zodResolver(companyFiscalSchema),
    defaultValues: defaultCompanyFiscalValues,
  });
  useUnsavedChangesGuard(isDirty);

  const toFormValues = (
    profile: NonNullable<typeof profileState.data>,
  ): CompanyFiscalValues => ({
    taxRegimeCode: profile.taxRegimeCode ?? "",
    isAccountingReq: profile.isAccountingReq,
    specialTaxpayerNo: profile.specialTaxpayerNo ?? "",
    isForeignTrade: profile.isForeignTrade,
    withholdsRenta: profile.withholdsRenta,
    withholdsVat: profile.withholdsVat,
    retentionAgentResolutionNo: profile.retentionAgentResolutionNo ?? "",
    retentionAgentEffectiveFrom: profile.retentionAgentEffectiveFrom ?? "",
    largeTaxpayerResolutionNo: profile.largeTaxpayerResolutionNo ?? "",
    largeTaxpayerEffectiveFrom: profile.largeTaxpayerEffectiveFrom ?? "",
  });

  useEffect(() => {
    const profile = profileState.data;
    if (!profile) return;
    reset(toFormValues(profile));
  }, [profileState.data, reset]);

  const onSubmit = handleSubmit(async (values) => {
    if (!canEdit) return;
    setSaveError(null);
    setSaved(false);
    setSaving(true);
    try {
      await companyProfileService.updateFiscal({
        taxRegimeCode: values.taxRegimeCode || null,
        isAccountingReq: values.isAccountingReq,
        specialTaxpayerNo: values.specialTaxpayerNo || null,
        isForeignTrade: values.isForeignTrade,
        withholdsRenta: values.withholdsRenta,
        withholdsVat: values.withholdsVat,
        retentionAgentResolutionNo: values.retentionAgentResolutionNo?.trim()
          ? normalizeRetentionAgentNo(values.retentionAgentResolutionNo)
          : null,
        retentionAgentEffectiveFrom: values.retentionAgentEffectiveFrom || null,
        largeTaxpayerResolutionNo:
          values.largeTaxpayerResolutionNo?.trim() || null,
        largeTaxpayerEffectiveFrom: values.largeTaxpayerEffectiveFrom || null,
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
      reset(toFormValues(profile));
    }
  };

  const {
    register: registerPolicy,
    handleSubmit: handlePolicySubmit,
    reset: resetPolicy,
    setError: setPolicyFieldError,
    formState: { errors: policyErrors, isDirty: policyDirty },
  } = useForm<ConsumerFinalMaxAmountValues>({
    resolver: zodResolver(consumerFinalMaxAmountSchema),
    defaultValues: { consumerFinalMaxAmount: 0 },
  });
  useUnsavedChangesGuard(policyDirty);

  useEffect(() => {
    const policy = policyState.data;
    if (!policy) return;
    resetPolicy({ consumerFinalMaxAmount: policy.consumerFinalMaxAmount });
  }, [policyState.data, resetPolicy]);

  const onPolicySubmit = handlePolicySubmit(async (values) => {
    if (!canEdit) return;
    setPolicySaveError(null);
    setPolicySaved(false);
    setPolicySaving(true);
    try {
      await companyProfileService.updateConsumerFinalMaxAmount({
        consumerFinalMaxAmount: values.consumerFinalMaxAmount,
      });
      setPolicySaved(true);
      policyState.refetch();
    } catch (err) {
      const applied = applyServerErrors(err, setPolicyFieldError, (msg) =>
        setPolicySaveError(msg),
      );
      if (!applied)
        setPolicySaveError(
          formatApiRequestError(err, {
            offline: t("common.apiUnreachable"),
            generic: t("common.errorGeneric"),
          }),
        );
    } finally {
      setPolicySaving(false);
    }
  });

  const handlePolicyDiscard = () => {
    setPolicySaveError(null);
    setPolicySaved(false);
    const policy = policyState.data;
    if (policy) {
      resetPolicy({ consumerFinalMaxAmount: policy.consumerFinalMaxAmount });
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
        <p role="status" className="zh-text-muted">{t("settings.company.saved")}</p>
      )}

      <form onSubmit={onSubmit}>
        <div className="pg-section">
          <div className="pg-section-header">
            <div className="pg-section-header-left">
              <span className="material-symbols-outlined pg-section-icon">
                account_balance
              </span>
              <p className="pg-section-label">
                {t("settings.company.fiscal.title")}
              </p>
            </div>
          </div>
          <div className="pg-section-body">
            <ZHGrid cols={2}>
              <ZHField label={<>{t("settings.company.fiscal.taxRegime")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_TAX_REGIME} /></>}>
                <ZhSelect
                  disabled={saving || !canEdit}
                  {...register("taxRegimeCode")}
                >
                  <option value="">{t("settings.company.fiscal.unspecified")}</option>
                  {/* A saved regime that is no longer selectable stays visible so saving never clears it. */}
                  {savedTaxRegimeCode &&
                    !taxRegimes.some((r) => r.code === savedTaxRegimeCode) && (
                      <option value={savedTaxRegimeCode}>
                        {savedTaxRegimeCode} —{" "}
                        {t("settings.company.fiscal.taxRegimeNotSelectable")}
                      </option>
                    )}
                  {taxRegimes.map((regime) => (
                    <option key={regime.code} value={regime.code}>
                      {regime.code} — {regime.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>

              <ZHField
                label={<>{t("settings.company.fiscal.specialTaxpayerNo")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_SPECIAL_TAXPAYER} /></>}
                fieldError={errors.specialTaxpayerNo?.message ? t(errors.specialTaxpayerNo?.message) : undefined}
              >
                <ZhTextInput
                  className="zh-input"
                  placeholder={t("settings.company.fiscal.resolutionPlaceholder")}
                  disabled={saving || !canEdit}
                  {...register("specialTaxpayerNo")}
                />
              </ZHField>
            </ZHGrid>

            <p className="zh-text-muted zh-text-xs zh-mt-4">
              {t("settings.company.fiscal.designationsHint")}
            </p>
            <ZHGrid cols={2}>
              <ZHField
                label={<>{t("settings.company.fiscal.retentionAgentResolutionNo")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_RETENTION_AGENT_RESOLUTION} /></>}
                fieldError={errors.retentionAgentResolutionNo?.message ? t(errors.retentionAgentResolutionNo?.message) : undefined}
              >
                <ZhTextInput
                  className="zh-input"
                  inputMode="numeric"
                  placeholder={t("settings.company.fiscal.resolutionPlaceholder")}
                  disabled={saving || !canEdit}
                  {...register("retentionAgentResolutionNo")}
                />
              </ZHField>
              <ZHField
                label={<>{t("settings.company.fiscal.effectiveFrom")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_RETENTION_AGENT_EFFECTIVE_FROM} /></>}
                fieldError={errors.retentionAgentEffectiveFrom?.message ? t(errors.retentionAgentEffectiveFrom?.message) : undefined}
              >
                <ZhDateInput
                  disabled={saving || !canEdit}
                  {...register("retentionAgentEffectiveFrom")}
                />
              </ZHField>
              <ZHField
                label={<>{t("settings.company.fiscal.largeTaxpayerResolutionNo")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_LARGE_TAXPAYER_RESOLUTION} /></>}
                fieldError={errors.largeTaxpayerResolutionNo?.message ? t(errors.largeTaxpayerResolutionNo?.message) : undefined}
              >
                <ZhTextInput
                  className="zh-input"
                  placeholder={t("settings.company.fiscal.resolutionPlaceholder")}
                  disabled={saving || !canEdit}
                  {...register("largeTaxpayerResolutionNo")}
                />
              </ZHField>
              <ZHField
                label={<>{t("settings.company.fiscal.effectiveFrom")} <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_LARGE_TAXPAYER_EFFECTIVE_FROM} /></>}
                fieldError={errors.largeTaxpayerEffectiveFrom?.message ? t(errors.largeTaxpayerEffectiveFrom?.message) : undefined}
              >
                <ZhDateInput
                  disabled={saving || !canEdit}
                  {...register("largeTaxpayerEffectiveFrom")}
                />
              </ZHField>
            </ZHGrid>

            <div className="zh-checkbox-grid">
              <div className="zh-checkbox-label">
                <label className="zh-checkbox-label">
                  <ZhCheckbox
                    disabled={saving || !canEdit}
                    {...register("isAccountingReq")}
                  />
                  {t("settings.company.fiscal.isAccountingReq")}
                </label>
                <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_ACCOUNTING_REQUIRED} />
              </div>
              <div className="zh-checkbox-label">
                <label className="zh-checkbox-label">
                  <ZhCheckbox
                    disabled={saving || !canEdit}
                    {...register("isForeignTrade")}
                  />
                  {t("settings.company.fiscal.isForeignTrade")}
                </label>
                <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_FOREIGN_TRADE} />
              </div>
            </div>

            <ZHFormSection
              title={t("settings.company.fiscal.supplierWithholdings")}
              description={t("settings.company.fiscal.supplierWithholdingsHint")}
            >
              <div className="zh-checkbox-grid">
                <div className="zh-checkbox-label">
                  <label className="zh-checkbox-label">
                    <ZhCheckbox
                      disabled={saving || !canEdit}
                      {...register("withholdsRenta")}
                    />
                    {t("settings.company.fiscal.withholdsRenta")}
                  </label>
                  <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_WITHHOLDS_RENTA} />
                </div>
                <div className="zh-checkbox-label">
                  <label className="zh-checkbox-label">
                    <ZhCheckbox
                      disabled={saving || !canEdit}
                      {...register("withholdsVat")}
                    />
                    {t("settings.company.fiscal.withholdsVat")}
                  </label>
                  <ZHFieldHelp helpKey={HELP_KEYS.COMPANY_FISCAL_WITHHOLDS_VAT} />
                </div>
              </div>
            </ZHFormSection>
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

      {policyState.error && (
        <ZHPageNotice
          variant="error"
          message={t("common.errorPrefix")}
          detail={policyState.error}
        />
      )}
      {policySaveError && (
        <ZHPageNotice
          variant="error"
          message={t("common.errorPrefix")}
          detail={policySaveError}
        />
      )}
      {policySaved && (
        <p role="status" className="zh-text-muted">{t("settings.company.saved")}</p>
      )}

      <form onSubmit={onPolicySubmit}>
        <div className="pg-section">
          <div className="pg-section-header">
            <div className="pg-section-header-left">
              <span className="material-symbols-outlined pg-section-icon">
                block
              </span>
              <p className="pg-section-label">{t("settings.company.fiscal.consumerRules")}</p>
            </div>
          </div>
          <div className="pg-section-body">
            {policyState.loading ? (
              <LoadingState />
            ) : (
              <>
                <ZHInfoRow
                  label={t("settings.company.fiscal.consumerCredit")}
                  value={
                    <ZHDataValue variant="strong" tone="danger">
                      {t("settings.company.fiscal.blocked")}
                    </ZHDataValue>
                  }
                  wide
                />
                <p className="zh-text-muted zh-text-xs zh-mt-4">
                  {t("settings.company.fiscal.consumerCreditHint")}
                </p>

                <ZHGrid cols={2}>
                  <ZHField
                    label={t("settings.company.fiscal.consumerMax")}
                    fieldError={
                      policyErrors.consumerFinalMaxAmount?.message ? t(policyErrors.consumerFinalMaxAmount.message) : undefined
                    }
                    hint={t("settings.company.fiscal.consumerMaxHint")}
                  >
                    <ZhDecimalInput
                      precision="money"
                      positiveOnly
                      disabled={policySaving || !canEdit}
                      {...registerPolicy("consumerFinalMaxAmount")}
                    />
                  </ZHField>

                  <ZHField label={t("settings.company.fiscal.sourceLabel")}>
                    <ZHDataValue variant="muted">
                      {policyState.data
                        ? t(CONSUMER_FINAL_SOURCE_LABELS[policyState.data.consumerFinalMaxAmountSource])
                        : "—"}
                    </ZHDataValue>
                  </ZHField>
                </ZHGrid>
              </>
            )}
          </div>
        </div>

        <div className="pg-actions-bar">
          <div className="pg-actions-buttons">
            <ZHBtn
              variant="ghost"
              size="md"
              type="button"
              disabled={policySaving || !policyDirty}
              onClick={handlePolicyDiscard}
            >
              {t("settings.company.actions.discard")}
            </ZHBtn>
            <ZHBtn
              variant="primary"
              size="md"
              type="submit"
              disabled={policySaving || !canEdit || !policyDirty}
            >
              <span className="material-symbols-outlined">save</span>
              {policySaving ? t("common.saving") : t("settings.company.actions.save")}
            </ZHBtn>
          </div>
        </div>
      </form>
      <SpecialTaxResponsibilitySection />
    </>
  );
}
