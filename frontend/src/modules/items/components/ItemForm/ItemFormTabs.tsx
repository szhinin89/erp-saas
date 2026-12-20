import { useState, useEffect } from "react";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { ItemCodeConflicts } from "../../../../components/items/ItemCodeConflicts";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm, FormProvider, type Resolver } from "react-hook-form";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError } from "../../../lib/apiError";
import { ZHBtn, ZHFormSection } from "../../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHTabBar } from "../../../../components/zh/ZHTabBar";
import { LoadingState } from "../../../../components/PageShell";
import { useI18n } from "../../../../i18n/i18n";
import { useItemCreationCatalogs } from "../../../../components/items/ItemEditorModal/useItemCreationCatalogs";
import { useItemDetailPage } from "../../detail/hooks/useItemDetail";
import { VariantsSection } from "../../detail/components/VariantsSection";
import {
  ImagesSection,
  SubstitutesSection,
  PackagingLevelsSection,
} from "../../detail/components/CollectionSection";
import {
  createItemSchema,
  updateItemSchema,
  defaultCreateItemValues,
  type CreateItemFormValues,
} from "../../schemas/createItemSchema";
import { GeneralTab } from "./GeneralTab";
import { PricingTab } from "./PricingTab";
import { TaxConfigTab } from "./TaxConfigTab";
import { SettingsTab } from "./SettingsTab";
import { InventoryTab } from "./InventoryTab";
import { BarcodeListEditor } from "./BarcodeListEditor";
import { SupplierCodesSection } from "./SupplierCodesSection";
import {
  BarcodePrincipalManager,
  SupplierCodesPrincipalManager,
} from "./PrincipalCodesSummary";
import { ITEM_FORM_TABS, type ItemFormTabId } from "./itemFormTabConfig";
import type { ItemDetailDto } from "../../../../types/items";

type TabId = ItemFormTabId;

/** Mapea el DTO ya cargado (fuente única) a los valores del formulario RHF. */
function toFormValues(item: ItemDetailDto): CreateItemFormValues {
  return {
    ...defaultCreateItemValues,
    sku: item.sku,
    shortName: item.shortName,
    description: item.description,
    observations: item.observations,
    itemTypeId: item.itemTypeId,
    nature: item.nature,
    defaultUomCode: item.defaultUomCode,
    categoryNodeId: item.categoryNodeId,
    brandId: item.brandId,
    barcodes: [],
    supplierCodes: [],
    taxConfig: {
      saleVatCode: item.taxConfig.saleVatCode ?? "",
      purchaseVatCode: item.taxConfig.purchaseVatCode ?? "",
      exciseTaxCode: item.taxConfig.exciseTaxCode,
      irbpnrCode: item.taxConfig.irbpnrCode,
    },
    saleConfig: {
      isForSale: item.saleConfig.isForSale,
      maxDiscountPercent: item.saleConfig.maxDiscountPercent,
      isAvailableOnWeb: item.saleConfig.isAvailableOnWeb,
      isAvailableOnPOS: item.saleConfig.isAvailableOnPOS,
      isAvailableOnMobile: item.saleConfig.isAvailableOnMobile,
      isEcommerceActive: item.saleConfig.isEcommerceActive,
    },
    stockConfig: {
      stockControlEnabled: item.stockConfig.stockControlEnabled,
      tracksLot: item.stockConfig.tracksLot,
      tracksSeries: item.stockConfig.tracksSeries,
      allowDecimalQty: item.stockConfig.allowDecimalQty,
      allowDecimalSale: item.stockConfig.allowDecimalSale,
      minStockQty: item.stockConfig.minStockQty,
      maxStockQty: item.stockConfig.maxStockQty,
    },
    // SSOT (ADR-021): el precio base viene siempre de Item.BaseSalePrice, nunca de
    // un fetch aparte a pricing — ver también ItemsPage.handleSubmit.
    baseSalePrice: item.baseSalePrice,
  } as CreateItemFormValues;
}

/** Aviso uniforme para pestañas de sub-colecciones que requieren un ítem ya guardado. */
function AfterCreateNotice({ message }: { message: string }) {
  return <div className="empty-state">{message}</div>;
}

type Props = {
  submitting: boolean;
  /** undefined = modo creación. */
  itemId?: string;
  /** true = solo lectura (acción "Ver detalle" del listado) — mismos componentes, sin edición ni guardado. */
  disabled?: boolean;
  onSubmit: (values: CreateItemFormValues) => Promise<void>;
  onCancel?: () => void;
};

export function ItemFormTabs({
  submitting,
  itemId,
  disabled = false,
  onSubmit,
  onCancel,
}: Props) {
  const { t } = useI18n();
  const [activeTab, setActiveTab] = useState<TabId>("principal");
  const [formError, setFormError] = useState<string | null>(null);
  const isEditMode = !!itemId;

  // Fuente única del Item: la única llamada a itemService.getById() de todo el módulo.
  // Ningún otro componente (ItemsPage, pestañas) vuelve a pedir este recurso.
  const detail = useItemDetailPage(itemId);

  // Único contrato de modo para todo el árbol de pestañas: `disabled`. `submitting`
  // (guardado en curso) y el modo solo-lectura del listado se combinan aquí una sola vez.
  const fieldsDisabled = submitting || disabled;

  // Catálogos del formulario: única carga compartida con el editor individual y la creación
  // masiva (useItemCreationCatalogs → services canónicos de items/catalog).
  const catalogs = useItemCreationCatalogs();
  const brandOptions = catalogs.brandOptions;
  const categoryOptions = catalogs.categoryOptions.map((c) => ({ ...c, depth: 0 }));
  const sriUomOptions = catalogs.uomOptions;
  const vatRateOptions = catalogs.vatRateOptions;
  const iceRateOptions = catalogs.iceRateOptions;
  const irbpnrRateOptions = catalogs.irbpnrRateOptions;
  const itemTypeOptions = catalogs.itemTypeOptions.map((it) => ({
    id: it.id,
    name: it.name,
  }));
  const barcodeTypeOptions = catalogs.barcodeTypeOptions;

  const schema = isEditMode ? updateItemSchema : createItemSchema;
  const form = useForm<CreateItemFormValues>({
    resolver: zodResolver(schema) as unknown as Resolver<CreateItemFormValues>,
    defaultValues: defaultCreateItemValues as CreateItemFormValues,
  });
  useUnsavedChangesGuard(!disabled && form.formState.isDirty);

  // El detalle del ítem llega de forma asíncrona (única fuente: `detail`, ver arriba).
  // En cuanto está disponible, se vuelca al formulario — reemplaza el antiguo patrón de
  // `defaultValues` síncronos, que asumía que el detalle ya venía cargado por el padre.
  useEffect(() => {
    if (detail.item) form.reset(toFormValues(detail.item));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [detail.item]);

  // Los <select> de marca/categoría/UOM/tipo/IVA/ICE dependen de catálogos que se cargan
  // de forma asíncrona (useAsync). El reset anterior se aplica en cuanto llega `detail.item`,
  // pero si un catálogo aún no había llegado en ese momento, el <select> queda sin la opción
  // correspondiente aunque el valor interno del formulario sea correcto. Este efecto re-aplica
  // el valor guardado cada vez que un catálogo termina de cargar.
  useEffect(() => {
    if (!detail.item) return;
    const item = detail.item;
    if (brandOptions.length > 0 && !form.getFieldState("brandId").isDirty) form.setValue("brandId", item.brandId ?? "");
    if (categoryOptions.length > 0 && !form.getFieldState("categoryNodeId").isDirty)
      form.setValue("categoryNodeId", item.categoryNodeId ?? "");
    if (sriUomOptions.length > 0 && !form.getFieldState("defaultUomCode").isDirty)
      form.setValue("defaultUomCode", item.defaultUomCode);
    if (itemTypeOptions.length > 0 && !form.getFieldState("itemTypeId").isDirty)
      form.setValue("itemTypeId", item.itemTypeId);
    if (vatRateOptions.length > 0) {
      if (!form.getFieldState("taxConfig.saleVatCode").isDirty)
        form.setValue("taxConfig.saleVatCode", item.taxConfig.saleVatCode ?? "");
      if (!form.getFieldState("taxConfig.purchaseVatCode").isDirty) form.setValue(
        "taxConfig.purchaseVatCode",
        item.taxConfig.purchaseVatCode ?? "",
      );
    }
    if (iceRateOptions.length > 0 && !form.getFieldState("taxConfig.exciseTaxCode").isDirty)
      form.setValue("taxConfig.exciseTaxCode", item.taxConfig.exciseTaxCode);
    if (irbpnrRateOptions.length > 0 && !form.getFieldState("taxConfig.irbpnrCode").isDirty)
      form.setValue("taxConfig.irbpnrCode", item.taxConfig.irbpnrCode);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [
    detail.item,
    brandOptions.length,
    categoryOptions.length,
    sriUomOptions.length,
    itemTypeOptions.length,
    vatRateOptions.length,
    iceRateOptions.length,
    irbpnrRateOptions.length,
  ]);

  const handleSubmit = async (values: CreateItemFormValues) => {
    setFormError(null);
    try {
      await onSubmit(values);
    } catch (err) {
      const applied = applyServerErrors(err, form.setError, (msg) =>
        setFormError(msg),
      );
      if (!applied)
        setFormError(
          formatApiRequestError(err, {
            generic: t(
              "common.saveError",
              "Error al guardar. Revisa los datos.",
            ),
          }),
        );
    }
  };

  const handleSubmitError = () => {
    // Move to first tab that has errors. Principal concentra identidad,
    // tributación y precio; Avanzado conserva configuración comercial secundaria.
    const errors = form.formState.errors;
    const errorKeys = Object.keys(errors) as (keyof CreateItemFormValues)[];
    const stockConfigKey: keyof CreateItemFormValues = "stockConfig";
    const saleConfigKey: keyof CreateItemFormValues = "saleConfig";

    if (errorKeys.includes(stockConfigKey)) {
      setActiveTab("inventory-presentations");
    } else if (errorKeys.includes(saleConfigKey)) {
      setActiveTab("advanced");
    } else {
      setActiveTab("principal");
    }
  };

  // Modo edición/vista esperando el único fetch del ítem — ninguna pestaña se monta
  // todavía porque todas dependen de `detail.item` (fuente única).
  if (isEditMode && detail.loading && !detail.item) {
    return <LoadingState />;
  }

  return (
    <FormProvider {...form}>
      <div>
        {formError && <ZHPageNotice variant="error" message={formError} />}
        {!disabled && <ItemCodeConflicts codes={[
          { kind: "Sku", code: form.watch("sku") ?? "", row: "1", targetKey: "item", excludeId: itemId },
          ...(!isEditMode ? (form.watch("barcodes") ?? []).map((b, i) => ({
            kind: "Barcode" as const, code: b.code, row: String(i + 1), targetKey: `barcode:${i}`,
          })) : []),
          ...(!isEditMode ? (form.watch("supplierCodes") ?? []).map((c, i) => ({
            kind: "SupplierCode" as const, code: c.code, supplierId: c.supplierId,
            row: String(i + 1), targetKey: `supplier:${i}`,
          })) : []),
        ]} />}

        <ZHTabBar
          tabs={ITEM_FORM_TABS.map((tab) => ({
            id: tab.id,
            label: t(tab.labelKey, tab.labelFb),
          }))}
          activeTab={activeTab}
          onChange={setActiveTab}
          fill
        />

        <form
          onSubmit={
            disabled
              ? (e) => e.preventDefault()
              : form.handleSubmit(handleSubmit, handleSubmitError)
          }
        >
          {activeTab === "principal" && (
            <>
              <GeneralTab
                t={t}
                disabled={fieldsDisabled}
                isEditMode={isEditMode}
                categoryOptions={categoryOptions}
                brandOptions={brandOptions}
                sriUomOptions={sriUomOptions}
                itemTypeOptions={itemTypeOptions}
              />
              <TaxConfigTab
                t={t}
                disabled={fieldsDisabled}
                vatRateOptions={vatRateOptions}
                iceRateOptions={iceRateOptions}
                irbpnrRateOptions={irbpnrRateOptions}
                saved={detail.item ? { iceCode: detail.item.taxConfig.exciseTaxCode, irbpnrCode: detail.item.taxConfig.irbpnrCode } : undefined}
              />
              {!isEditMode ? (
                <BarcodeListEditor
                  t={t}
                  disabled={fieldsDisabled}
                  barcodeTypeOptions={barcodeTypeOptions}
                />
              ) : (
                <BarcodePrincipalManager
                  t={t}
                  item={detail.item}
                  disabled={fieldsDisabled}
                  barcodeTypeOptions={barcodeTypeOptions}
                  onRefresh={detail.refetch}
                />
              )}
              {!isEditMode ? (
                <SupplierCodesSection t={t} disabled={fieldsDisabled} />
              ) : (
                <SupplierCodesPrincipalManager
                  t={t}
                  item={detail.item}
                  disabled={fieldsDisabled}
                  onUpdatePresentation={detail.updateSupplierCodePresentation}
                />
              )}
              <PricingTab
                t={t}
                disabled={fieldsDisabled}
                itemId={itemId}
                vatRateOptions={vatRateOptions}
              />
            </>
          )}
          {activeTab === "inventory-presentations" && (
            <>
              <InventoryTab
                t={t}
                disabled={fieldsDisabled}
                isEditMode={isEditMode}
                itemId={itemId}
                unitConversions={detail.item?.unitConversions}
              />
              {isEditMode && detail.item?.participatesInInventory ? (
                <PackagingLevelsSection
                  t={t}
                  levels={detail.item.packagingLevels}
                  uomOptions={sriUomOptions}
                  baseUomCode={detail.item.defaultUomCode}
                  participatesInInventory={detail.item.participatesInInventory}
                  usedPackagingLevelIds={
                    new Set(
                      detail.item.supplierCodes
                        .filter((s) => s.packagingLevelId)
                        .map((s) => s.packagingLevelId as string),
                    )
                  }
                  disabled={fieldsDisabled}
                  onSave={detail.replacePackagingLevels}
                />
              ) : (
                <ZHFormSection
                  title={t(
                    "items.packaging.sectionTitle",
                    "Presentaciones y empaques",
                  )}
                  description={t(
                    "items.packaging.sectionDesc",
                    "Defina la unidad base X1 y las presentaciones de compra o venta, como PACA X12.",
                  )}
                >
                  <AfterCreateNotice
                    message={t(
                      "items.packaging.availableAfterCreate",
                      "Disponible después de guardar el ítem.",
                    )}
                  />
                </ZHFormSection>
              )}
            </>
          )}
          {activeTab === "images" &&
            (isEditMode && detail.item ? (
              <ImagesSection
                t={t}
                images={detail.item.images}
                disabled={fieldsDisabled}
                pending={detail.statusChangePending}
                error={detail.imageActivationError}
                onDisable={detail.disableImage}
                onEnable={detail.enableImage}
              />
            ) : (
              <AfterCreateNotice
                message={t(
                  "items.images.availableAfterCreate",
                  "Guarda el ítem primero para agregar imágenes.",
                )}
              />
            ))}
          {activeTab === "advanced" && (
            <>
              <SettingsTab t={t} disabled={fieldsDisabled} />
              {isEditMode && itemId && detail.item ? (
                <VariantsSection
                  itemId={itemId}
                  variants={detail.item.variants}
                  disabled={fieldsDisabled || detail.statusChangePending}
                  showBarcodes={false}
                  onToggle={detail.toggleVariant}
                  onRefresh={detail.refetch}
                />
              ) : (
                <ZHFormSection
                  title={t("items.tabs.variants", "Variantes")}
                  description={t(
                    "items.variants.sectionDesc",
                    "Opciones internas del ítem cuando aplica.",
                  )}
                >
                  <AfterCreateNotice
                    message={t(
                      "items.variants.availableAfterCreate",
                      "Disponible después de guardar el ítem.",
                    )}
                  />
                </ZHFormSection>
              )}
              {isEditMode && detail.item ? (
                <SubstitutesSection
                  t={t}
                  substitutes={detail.item.substitutes}
                />
              ) : (
                <ZHFormSection
                  title={t("items.substitutes.sectionTitle", "Sustitutos")}
                  description={t(
                    "items.substitutes.sectionDesc",
                    "Ítems alternativos para consulta operativa.",
                  )}
                >
                  <AfterCreateNotice
                    message={t(
                      "items.substitutes.availableAfterCreate",
                      "Disponible después de guardar el ítem.",
                    )}
                  />
                </ZHFormSection>
              )}
            </>
          )}

          {/* Actions */}
          <div className="zh-form-actions-row zh-form-actions-row--end zh-form-actions-row--lg">
            {onCancel && (
              <ZHBtn
                type="button"
                variant="ghost"
                size="md"
                onClick={onCancel}
                disabled={submitting}
              >
                {disabled
                  ? t("common.back", "Volver")
                  : t("common.cancel", "Cancelar")}
              </ZHBtn>
            )}
            {!disabled && (
              <ZHBtn
                type="submit"
                variant="primary"
                size="md"
                disabled={submitting}
              >
                {submitting
                  ? t("common.saving", "Guardando...")
                  : isEditMode
                    ? t("items.form.update", "Actualizar ítem")
                    : t("items.form.create", "Crear ítem")}
              </ZHBtn>
            )}
          </div>
        </form>
      </div>
    </FormProvider>
  );
}
