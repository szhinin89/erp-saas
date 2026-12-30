import { useState, useEffect, useRef, type ReactNode } from "react";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { ItemCodeConflicts } from "../../../../components/items/ItemCodeConflicts";
import { zodResolver } from "@hookform/resolvers/zod";
import {
  useForm,
  FormProvider,
  type FieldErrors,
  type Resolver,
} from "react-hook-form";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError } from "../../../lib/apiError";
import { message } from "../../../../lib/messages";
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
import { toFormValues } from "./itemFormValues";
import { ITEM_FORM_TABS, type ItemFormTabId } from "./itemFormTabConfig";

type TabId = ItemFormTabId;

/** Aviso uniforme para pestañas de sub-colecciones que requieren un ítem ya guardado. */
function AfterCreateNotice({ message }: { message: string }) {
  return <p className="zh-inline-empty">{message}</p>;
}

/** Panel de una pestaña: se monta en la primera visita y después solo se oculta (conserva borradores). */
function TabPanel({
  id,
  activeTab,
  visitedTabs,
  children,
}: {
  id: TabId;
  activeTab: TabId;
  visitedTabs: ReadonlySet<TabId>;
  children: ReactNode;
}) {
  return (
    <div
      id={`item-form-panel-${id}`}
      role="tabpanel"
      aria-labelledby={`item-form-tab-${id}`}
      hidden={activeTab !== id}
    >
      {visitedTabs.has(id) && children}
    </div>
  );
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
  const [visitedTabs, setVisitedTabs] = useState<ReadonlySet<TabId>>(
    () => new Set<TabId>(["principal"]),
  );
  const openTab = (tab: TabId) => {
    setActiveTab(tab);
    setVisitedTabs((prev) => (prev.has(tab) ? prev : new Set(prev).add(tab)));
  };
  // Editores de subcolecciones con una fila abierta: tienen guardado propio, así que
  // guardar el ítem (que cierra el formulario) descartaría ese borrador en silencio.
  const [barcodeEditing, setBarcodeEditing] = useState(false);
  const [packagingEditing, setPackagingEditing] = useState(false);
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
  // Suscripción explícita: `reset` con `keepDirtyValues` decide qué conservar según `dirtyFields`,
  // que React Hook Form solo garantiza actualizado si se lee durante el render.
  void form.formState.dirtyFields;
  useUnsavedChangesGuard(!disabled && form.formState.isDirty);

  // El detalle del ítem llega de forma asíncrona (única fuente: `detail`, ver arriba).
  // En cuanto está disponible, se vuelca al formulario — reemplaza el antiguo patrón de
  // `defaultValues` síncronos, que asumía que el detalle ya venía cargado por el padre.
  // Las subcolecciones (códigos, presentaciones, variantes, imágenes) refrescan ese mismo
  // detalle al guardar: para el ítem ya cargado se conservan los campos pendientes del usuario.
  const loadedItemId = useRef<string | null>(null);
  useEffect(() => {
    if (!detail.item) return;
    const isRefresh = loadedItemId.current === detail.item.id;
    loadedItemId.current = detail.item.id;
    form.reset(
      toFormValues(detail.item),
      isRefresh
        ? { keepDirtyValues: true, keepDirty: true, keepErrors: true }
        : undefined,
    );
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
    if (barcodeEditing || packagingEditing) {
      openTab("principal");
      message.warning(
        t(
          "items.form.pendingCollectionDraft",
          "Guarde o cancele el código de barras o la presentación en edición antes de guardar el ítem.",
        ),
      );
      return;
    }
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

  const handleSubmitError = (errors: FieldErrors<CreateItemFormValues>) => {
    // Abre la primera pestaña con errores. Principal concentra identidad, tributación,
    // precio y descuento máximo; los canales de venta y las observaciones están en Avanzado.
    const { stockConfig, saleConfig, observations, ...principalErrors } = errors;
    if (Object.keys(principalErrors).length > 0 || saleConfig?.maxDiscountPercent) {
      openTab("principal");
    } else if (stockConfig) {
      openTab("inventory");
    } else if (saleConfig || observations) {
      openTab("advanced");
    }
  };

  // Modo edición/vista esperando el único fetch del ítem — ninguna pestaña se monta
  // todavía porque todas dependen de `detail.item` (fuente única).
  if (isEditMode && detail.loading && !detail.item) {
    return <LoadingState />;
  }

  return (
    <FormProvider {...form}>
      <div className="items-form">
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
          onChange={openTab}
          idPrefix="item-form-tab"
          panelIdPrefix="item-form-panel"
          fill
        />

        <form
          onSubmit={
            disabled
              ? (e) => e.preventDefault()
              : form.handleSubmit(handleSubmit, handleSubmitError)
          }
        >
          <TabPanel id="principal" activeTab={activeTab} visitedTabs={visitedTabs}>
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
                onEditingChange={setBarcodeEditing}
              />
            )}
            <PricingTab
              t={t}
              disabled={fieldsDisabled}
              itemId={itemId}
              vatRateOptions={vatRateOptions}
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
                onEditingChange={setPackagingEditing}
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
                  message={
                    form.watch("nature") === "Service"
                      ? t(
                          "items.nature.serviceInventory",
                          "Los servicios no participan en inventario.",
                        )
                      : t(
                          "items.packaging.availableAfterCreate",
                          "Disponible después de guardar el ítem.",
                        )
                  }
                />
              </ZHFormSection>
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
          </TabPanel>
          <TabPanel id="inventory" activeTab={activeTab} visitedTabs={visitedTabs}>
            <InventoryTab
              t={t}
              disabled={fieldsDisabled}
              isEditMode={isEditMode}
              itemId={itemId}
              unitConversions={detail.item?.unitConversions}
            />
          </TabPanel>
          <TabPanel id="images" activeTab={activeTab} visitedTabs={visitedTabs}>
            {isEditMode && detail.item ? (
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
            )}
          </TabPanel>
          <TabPanel id="advanced" activeTab={activeTab} visitedTabs={visitedTabs}>
            <SettingsTab t={t} disabled={fieldsDisabled} />
            <div className="items-form-columns">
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
            </div>
          </TabPanel>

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
