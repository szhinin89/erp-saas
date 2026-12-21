import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { LoadingState, NoAccessPage } from "../../../../components/PageShell";
import { ZHModal } from "../../../../components/zh/ZHModal";
import { ZHBtn, ZHField, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZhSelect } from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import { useAsync } from "../../../../hooks/useAsync";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError } from "../../../lib/apiError";
import { message } from "../../../../lib/messages";
import { orgConfigService } from "../api/orgConfigService";
import { COMPANY_SETTINGS_TAB_VIEW_PERMISSION } from "../companySettingsTabAccess";
import { sriLookupFacade } from "../../../items/facades/sriLookupFacade";
import { paymentTermLookupFacade } from "../../../masterData/facades/paymentTermLookupFacade";
import { priceListLookupFacade } from "../../../pricing/facades/priceListLookupFacade";

// ── Schema ─────────────────────────────────────────────────────────────────
// Propietario Empresa: DocTypeCode, PaymentMethodCode, PaymentTermId, PriceList.IsDefault.
// DefaultWarehouseId → Sucursal. DefaultEmissionPointId → EmissionPoint.IsDefault.
// Lista de precios predeterminada: fuente de verdad única = PriceList.IsDefault (backend); nunca
// un OrgSetting paralelo. SALES-PREFERENCES-INTEGRITY-01: todo se guarda en un único PUT
// transaccional; la lista solo viaja cuando cambió (y exige pricing.update).
// "No configurado" (option value="") se registra como null vía setValueAs.
const schema = z.object({
  defaultDocTypeCode: z.string().nullable(),
  defaultSriPaymentMethodCode: z.string().nullable(),
  defaultPaymentTermId: z.string().uuid().nullable(),
  defaultPriceListId: z.string().uuid().nullable(),
  customerAdvanceSriPaymentMethodCode: z.string().nullable(),
});

type FormValues = z.infer<typeof schema>;

const emptyToNull = (value: unknown) => (value === "" ? null : value);

const defaultValues: FormValues = {
  defaultDocTypeCode: null,
  defaultSriPaymentMethodCode: null,
  defaultPaymentTermId: null,
  defaultPriceListId: null,
  customerAdvanceSriPaymentMethodCode: null,
};

export function CompanySalesSettingsSection() {
  const { canShow } = usePermissionsUi();
  const { t } = useI18n();

  // NAV-COVERAGE-H2: la lectura usa GET /org-config/company/invoice-defaults (settings.company.view);
  // el guardado sigue exigiendo erp.companies.update, igual que su PUT.
  const canView = canShow(COMPANY_SETTINGS_TAB_VIEW_PERMISSION.sales);
  const canEdit = canShow("erp.companies.update");
  const canEditPriceList = canEdit && canShow("pricing.update");

  const [modalOpen, setModalOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);

  // ── Catálogos ────────────────────────────────────────────────────────────
  const docTypesState = useAsync(() => sriLookupFacade.docTypes());
  const paymentMethodsState = useAsync(() => sriLookupFacade.paymentMethods());
  const paymentTermsState = useAsync(() => paymentTermLookupFacade.list());
  const priceListsState = useAsync(() => priceListLookupFacade.list(true));

  // ── Valores actuales ─────────────────────────────────────────────────────
  const settingsState = useAsync(() =>
    orgConfigService.getCompanyInvoiceDefaults(),
  );

  const currentDefaultPriceListId =
    settingsState.data?.defaultPriceListId ?? null;
  const configurationWarnings = settingsState.data?.configurationWarnings ?? [];

  const {
    register,
    handleSubmit,
    reset,
    setError: setFieldError,
    formState: { isDirty: navigationDirty, errors },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues,
  });
  useUnsavedChangesGuard((modalOpen) && navigationDirty);

  const currentFormValues = (): FormValues => ({
    defaultDocTypeCode: settingsState.data?.defaultDocTypeCode ?? null,
    defaultSriPaymentMethodCode:
      settingsState.data?.defaultSriPaymentMethodCode ?? null,
    defaultPaymentTermId: settingsState.data?.defaultPaymentTermId ?? null,
    defaultPriceListId: currentDefaultPriceListId,
    customerAdvanceSriPaymentMethodCode:
      settingsState.data?.customerAdvanceSriPaymentMethodCode ?? null,
  });

  const openModal = () => {
    setSaveError(null);
    reset(currentFormValues());
    setModalOpen(true);
  };
  const closeModal = () => {
    setSaveError(null);
    reset(currentFormValues());
    setModalOpen(false);
  };

  const onSubmit = handleSubmit(async (values) => {
    if (!canEdit) return;
    setSaveError(null);
    setSaving(true);
    try {
      const priceListChanged =
        canEditPriceList &&
        (values.defaultPriceListId ?? null) !== currentDefaultPriceListId;
      await orgConfigService.upsertCompanyInvoiceDefaults({
        defaultDocTypeCode: values.defaultDocTypeCode ?? null,
        defaultSriPaymentMethodCode: values.defaultSriPaymentMethodCode ?? null,
        defaultPaymentTermId: values.defaultPaymentTermId ?? null,
        customerAdvanceSriPaymentMethodCode:
          values.customerAdvanceSriPaymentMethodCode ?? null,
        ...(priceListChanged
          ? { defaultPriceList: { priceListId: values.defaultPriceListId ?? null } }
          : {}),
      });
      message.success(t("settings.company.sales.saved"));
      settingsState.refetch();
      priceListsState.refetch();
      setModalOpen(false);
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

  const catalogsLoading =
    docTypesState.loading ||
    paymentMethodsState.loading ||
    paymentTermsState.loading ||
    priceListsState.loading;

  if (!canView)
    return <NoAccessPage title={t("settings.company.tabs.sales")} />;
  if (settingsState.loading) return <LoadingState />;

  const docTypes = docTypesState.data ?? [];
  // El backend publica qué tipos acepta como default (IInvoiceDefaultsCatalogValidator); la UI
  // solo filtra con esa lista — no replica la política fiscal.
  const allowedDocTypeCodes = new Set(
    settingsState.data?.allowedDocTypeCodes ?? [],
  );
  const selectableDocTypes = docTypes.filter((dt) =>
    allowedDocTypeCodes.has(dt.code),
  );
  const paymentMethods = paymentMethodsState.data ?? [];
  const paymentTerms = (paymentTermsState.data ?? []).filter(
    (pt) => pt.isActive,
  );
  const priceLists = priceListsState.data ?? [];

  const s = settingsState.data;
  const docTypeLabel = docTypes.find((d) => d.code === s?.defaultDocTypeCode);
  const paymentMethodLabel = paymentMethods.find(
    (p) => p.code === s?.defaultSriPaymentMethodCode,
  );
  const advancePaymentMethodLabel = paymentMethods.find(
    (p) => p.code === s?.customerAdvanceSriPaymentMethodCode,
  );
  const paymentTermLabel = paymentTerms.find(
    (pt) => pt.id === s?.defaultPaymentTermId,
  );
  const priceListLabel = priceLists.find(
    (pl) => pl.id === currentDefaultPriceListId,
  );

  return (
    <>
      <div className="pg-section">
        <div className="pg-section-header">
          <div className="pg-section-header-left">
            <span className="material-symbols-outlined pg-section-icon">
              sell
            </span>
            <div>
              <p className="pg-section-label">
                {t("settings.company.sales.title")}
              </p>
              <p className="pg-section-desc">
                {t("settings.company.sales.description")}
              </p>
            </div>
          </div>
          {canEdit && (
            <div className="pg-section-header-right">
              <ZHBtn
                variant="secondary"
                size="md"
                type="button"
                onClick={openModal}
              >
                <span className="material-symbols-outlined">edit</span>
                {t("common.edit")}
              </ZHBtn>
            </div>
          )}
        </div>

        <div className="pg-section-body">
          {configurationWarnings.length > 0 && (
            <ZHPageNotice
              variant="warning"
              message={t("settings.company.sales.configurationWarnings")}
              detail={configurationWarnings.join(" ")}
            />
          )}
          <div className="pg-detail-grid">
            <div className="pg-detail-item">
              <span className="pg-detail-label">
                {t("settings.company.sales.defaultPriceList")}
              </span>
              <span className="pg-detail-value">
                {priceListLabel ? (
                  `${priceListLabel.code} — ${priceListLabel.name}`
                ) : (
                  <span className="pg-detail-empty">
                    {t("settings.company.sales.notConfigured")}
                  </span>
                )}
              </span>
            </div>

            <div className="pg-detail-item">
              <span className="pg-detail-label">
                {t("settings.company.sales.defaultDocType")}
              </span>
              <span className="pg-detail-value">
                {docTypeLabel ? (
                  `${docTypeLabel.code} — ${docTypeLabel.name}`
                ) : (
                  <span className="pg-detail-empty">
                    {t("settings.company.sales.notConfigured")}
                  </span>
                )}
              </span>
            </div>

            <div className="pg-detail-item">
              <span className="pg-detail-label">
                {t("settings.company.sales.defaultSriPaymentMethod")}
              </span>
              <span className="pg-detail-value">
                {paymentMethodLabel ? (
                  `${paymentMethodLabel.code} — ${paymentMethodLabel.name}`
                ) : (
                  <span className="pg-detail-empty">
                    {t("settings.company.sales.notConfigured")}
                  </span>
                )}
              </span>
            </div>

            <div className="pg-detail-item">
              <span className="pg-detail-label">
                {t("settings.company.sales.customerAdvanceSriPaymentMethod")}
              </span>
              <span className="pg-detail-value">
                {advancePaymentMethodLabel ? (
                  `${advancePaymentMethodLabel.code} — ${advancePaymentMethodLabel.name}`
                ) : (
                  <span className="pg-detail-empty">
                    {t("settings.company.sales.notConfigured")}
                  </span>
                )}
              </span>
            </div>

            <div className="pg-detail-item">
              <span className="pg-detail-label">
                {t("settings.company.sales.defaultPaymentTerm")}
              </span>
              <span className="pg-detail-value">
                {paymentTermLabel ? (
                  paymentTermLabel.name
                ) : (
                  <span className="pg-detail-empty">
                    {t("settings.company.sales.notConfigured")}
                  </span>
                )}
              </span>
            </div>
          </div>
        </div>
      </div>

      <ZHModal
        open={modalOpen}
        onClose={closeModal}
        size="md"
        title={t("settings.company.sales.title")}
        subtitle={t("settings.company.sales.modalSubtitle")}
        footer={
          <div className="zh-modal-footer-actions">
            <ZHBtn
              variant="ghost"
              size="md"
              type="button"
              disabled={saving}
              onClick={closeModal}
            >
              {t("common.cancel")}
            </ZHBtn>
            <ZHBtn
              variant="primary"
              size="md"
              type="submit"
              form="company-sales-settings-form"
              disabled={saving || !canEdit}
            >
              <span className="material-symbols-outlined">save</span>
              {saving ? t("common.saving") : t("common.save")}
            </ZHBtn>
          </div>
        }
      >
        {saveError && (
          <ZHPageNotice
            variant="error"
            message={t("common.errorPrefix")}
            detail={saveError}
          />
        )}

        {catalogsLoading ? (
          <LoadingState />
        ) : (
          <form id="company-sales-settings-form" onSubmit={onSubmit}>
            <ZHGrid cols={1}>
              <ZHField
                label={t("settings.company.sales.defaultPriceList")}
                error={errors.defaultPriceListId?.message ? t(errors.defaultPriceListId?.message) : undefined}
              >
                <ZhSelect
                  disabled={
                    saving || !canEditPriceList || priceLists.length === 0
                  }
                  {...register("defaultPriceListId", { setValueAs: emptyToNull })}
                >
                  <option value="">
                    — {t("settings.company.sales.notConfigured")} —
                  </option>
                  {priceLists.map((pl) => (
                    <option key={pl.id} value={pl.id}>
                      {pl.code} — {pl.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>
              {priceLists.length === 0 && (
                <p className="zh-text-muted zh-text-xs">
                  {t("settings.company.sales.noPriceLists")}
                </p>
              )}
              {canEdit && !canEditPriceList && (
                <p className="zh-text-muted zh-text-xs">
                  {t("settings.company.sales.priceListRequiresPricingPermission")}
                </p>
              )}

              <ZHField
                label={t("settings.company.sales.defaultDocType")}
                error={errors.defaultDocTypeCode?.message ? t(errors.defaultDocTypeCode?.message) : undefined}
              >
                <ZhSelect
                  disabled={saving || !canEdit}
                  {...register("defaultDocTypeCode", { setValueAs: emptyToNull })}
                >
                  <option value="">
                    — {t("settings.company.sales.notConfigured")} —
                  </option>
                  {selectableDocTypes.map((dt) => (
                    <option key={dt.code} value={dt.code}>
                      {dt.code} — {dt.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>

              <ZHField
                label={t("settings.company.sales.defaultSriPaymentMethod")}
                error={errors.defaultSriPaymentMethodCode?.message ? t(errors.defaultSriPaymentMethodCode?.message) : undefined}
              >
                <ZhSelect
                  disabled={saving || !canEdit}
                  {...register("defaultSriPaymentMethodCode", {
                    setValueAs: emptyToNull,
                  })}
                >
                  <option value="">
                    — {t("settings.company.sales.notConfigured")} —
                  </option>
                  {paymentMethods.map((pm) => (
                    <option key={pm.code} value={pm.code}>
                      {pm.code} — {pm.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>

              <ZHField
                label={t("settings.company.sales.customerAdvanceSriPaymentMethod")}
                error={errors.customerAdvanceSriPaymentMethodCode?.message ? t(errors.customerAdvanceSriPaymentMethodCode?.message) : undefined}
              >
                <ZhSelect
                  disabled={saving || !canEdit}
                  {...register("customerAdvanceSriPaymentMethodCode", {
                    setValueAs: emptyToNull,
                  })}
                >
                  <option value="">
                    — {t("settings.company.sales.notConfigured")} —
                  </option>
                  {paymentMethods.map((pm) => (
                    <option key={pm.code} value={pm.code}>
                      {pm.code} — {pm.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>
              <p className="zh-text-muted zh-text-xs">
                {t("settings.company.sales.customerAdvanceSriPaymentMethodHelp")}
              </p>

              <ZHField
                label={t("settings.company.sales.defaultPaymentTerm")}
                error={errors.defaultPaymentTermId?.message ? t(errors.defaultPaymentTermId?.message) : undefined}
              >
                <ZhSelect
                  disabled={saving || !canEdit}
                  {...register("defaultPaymentTermId", { setValueAs: emptyToNull })}
                >
                  <option value="">
                    — {t("settings.company.sales.notConfigured")} —
                  </option>
                  {paymentTerms.map((pt) => (
                    <option key={pt.id} value={pt.id}>
                      {pt.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>
            </ZHGrid>
          </form>
        )}
      </ZHModal>
    </>
  );
}
