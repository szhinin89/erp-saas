import { useI18n } from "../../../i18n/i18n";
import { ItemCodeConflicts } from "../ItemCodeConflicts";
import { useEffect, useRef } from "react";
import { useFormContext } from "react-hook-form";
import {
  ZHField,
  ZHFormActions,
  ZHFormAlert,
  ZHFormSection,
  ZHGrid,
} from "../../zh/ZHForm";
import { ZhSelect } from "../../zh/inputs";
import { Badge } from "../../PageShell";
import { applyServerErrors } from "../../../modules/lib/validationErrors";
import { formatApiRequestError } from "../../../modules/lib/apiError";
import { normalizeOptionalCode } from "../../../lib/sanitizers";
import { itemService } from "../../../modules/items/api/itemService";
import { useItemCreationCatalogs } from "./useItemCreationCatalogs";
import type { ItemEditorFormValues } from "./itemEditorSchema";
import type {
  CreateItemInitialData,
  ItemEditorMode,
  ItemCreatedResult,
} from "./types";
import type { ItemDetailDto } from "../../../types/items";
import { PurchaseInfoReadOnly } from "./ItemEditorPurchaseInfo";
import { PriceAndProfitability } from "./ItemEditorPriceAndProfitability";

type Props = {
  mode: ItemEditorMode;
  existingItem: ItemDetailDto | null;
  initialData?: CreateItemInitialData;
  onClose: () => void;
  onSaved: (item: ItemCreatedResult) => void;
};

export function ItemEditorForm({
  mode,
  existingItem,
  initialData,
  onClose,
  onSaved,
}: Props) {
  const {
    register,
    handleSubmit,
    setError,
    watch,
    setValue,
    getFieldState,
    formState: { errors, isSubmitting },
  } = useFormContext<ItemEditorFormValues>();
  const isUpdate = mode === "update";
  const { t } = useI18n();

  const {
    itemTypesState,
    itemTypeOptions,
    brandsState,
    brandOptions,
    categoriesState,
    categoryOptions,
    uomState,
    uomOptions,
    barcodeTypeOptions,
    vatRatesState,
    vatRateOptions,
    vatRateByCode,
    iceRatesState,
    iceRateOptions,
    irbpnrRatesState,
    irbpnrRateOptions,
  } = useItemCreationCatalogs();

  // En modo Actualizar, el
  // reset() con los valores del Item existente corre en ItemEditorModal (buildDefaults) antes de
  // que categoría/marca/UOM/IVA (catálogos cargados por separado acá, en ItemEditorForm) terminen
  // de resolver — el <select> uncontrolled no puede reflejar (ni retener al enviar el formulario,
  // por ser uncontrolled) un valor cuya opción todavía no existe en el DOM. Sin este efecto, "Actualizar
  // Item" podía mostrarse con categoría/marca/UOM/IVA en blanco y, peor, guardar `null` sobre un
  // Item que sí tenía esos datos. Se reaplica una sola vez por Item (ref por id) apenas los
  // catálogos de los que depende (incluidos ICE e IRBPNR) están listos, sin pisar una edición ya hecha por el usuario.
  const appliedExistingItemIdRef = useRef<string | null>(null);
  const updateCatalogsReady =
    itemTypesState.data != null &&
    brandsState.data != null &&
    categoriesState.data != null &&
    uomState.data != null &&
    vatRatesState.data != null &&
    iceRatesState.data != null &&
    irbpnrRatesState.data != null;
  useEffect(() => {
    if (!isUpdate || !existingItem || !updateCatalogsReady) return;
    if (appliedExistingItemIdRef.current === existingItem.id) return;
    appliedExistingItemIdRef.current = existingItem.id;
    for (const [field, value] of [
      ["itemTypeId", existingItem.itemTypeId],
      ["categoryNodeId", existingItem.categoryNodeId ?? ""],
      ["brandId", existingItem.brandId ?? ""],
      ["defaultUomCode", existingItem.defaultUomCode],
      ["saleVatCode", existingItem.taxConfig.saleVatCode ?? ""],
      ["purchaseVatCode", existingItem.taxConfig.purchaseVatCode ?? ""],
      ["exciseTaxCode", existingItem.taxConfig.exciseTaxCode ?? ""],
      ["irbpnrCode", existingItem.taxConfig.irbpnrCode ?? ""],
    ] as const) {
      if (!getFieldState(field).isDirty) setValue(field, value, { shouldValidate: false });
    }
  }, [isUpdate, existingItem, updateCatalogsReady, setValue, getFieldState]);

  const onSubmit = handleSubmit(async (values) => {
    try {
      if (isUpdate && existingItem) {
        const item = await itemService.update({
          id: existingItem.id,
          sku: values.sku,
          shortName: values.shortName,
          description: values.description,
          defaultUomCode: values.defaultUomCode,
          categoryNodeId: values.categoryNodeId || null,
          brandId: values.brandId || null,
          saleVatCode: normalizeOptionalCode(values.saleVatCode),
          purchaseVatCode: normalizeOptionalCode(values.purchaseVatCode),
          exciseTaxCode: normalizeOptionalCode(values.exciseTaxCode),
          irbpnrCode: normalizeOptionalCode(values.irbpnrCode),
          observations: values.observations || null,
          // BaseSalePrice es obligatorio en Update (SSOT, ADR-021) — si el usuario no activó
          // "Actualizar precio", se reenvía el valor actual del Item para no pisarlo con null.
          baseSalePrice: values.updatePrice
            ? (values.salePrice ?? existingItem.baseSalePrice ?? 0)
            : (existingItem.baseSalePrice ?? 0),
          isForSale: existingItem.saleConfig.isForSale,
          maxDiscountPercent: existingItem.saleConfig.maxDiscountPercent,
          isAvailableOnWeb: existingItem.saleConfig.isAvailableOnWeb,
          isAvailableOnPOS: existingItem.saleConfig.isAvailableOnPOS,
          isAvailableOnMobile: existingItem.saleConfig.isAvailableOnMobile,
          isEcommerceActive: existingItem.saleConfig.isEcommerceActive,
          stockControlEnabled: existingItem.stockConfig.stockControlEnabled,
          tracksLot: existingItem.stockConfig.tracksLot,
          tracksSeries: existingItem.stockConfig.tracksSeries,
          allowDecimalQty: existingItem.stockConfig.allowDecimalQty,
          allowDecimalSale: existingItem.stockConfig.allowDecimalSale,
          minStockQty: existingItem.stockConfig.minStockQty,
          maxStockQty: existingItem.stockConfig.maxStockQty,
        });
        onSaved({
          id: item.id,
          sku: item.sku,
          shortName: item.shortName,
          baseSalePrice: item.baseSalePrice,
          purchaseVatCode: normalizeOptionalCode(values.purchaseVatCode),
        });
        return;
      }

      // Create: el precio y ambos IVA (venta/compra) son obligatorios en este flujo (el Item
      // debe quedar listo para comprar y vender sin volver al módulo de Items) — el schema ya
      // garantiza que salePrice/saleVatCode/purchaseVatCode no lleguen vacíos acá.
      const item = await itemService.create({
        sku: values.sku,
        shortName: values.shortName,
        description: values.description,
        itemTypeId: values.itemTypeId,
        nature: values.nature,
        categoryNodeId: values.categoryNodeId,
        brandId: values.brandId,
        defaultUomCode: values.defaultUomCode,
        barcodes: [
          {
            code: values.barcode ?? "",
            barcodeType: values.barcodeType ?? "",
            isPrimary: true,
          },
        ],
        saleVatCode: normalizeOptionalCode(values.saleVatCode),
        purchaseVatCode: normalizeOptionalCode(values.purchaseVatCode),
        exciseTaxCode: normalizeOptionalCode(values.exciseTaxCode),
        irbpnrCode: normalizeOptionalCode(values.irbpnrCode),
        baseSalePrice: values.salePrice ?? null,
        observations: values.observations || null,
        supplierCodes:
          initialData?.supplierId && initialData?.supplierCode
            ? [
                {
                  supplierId: initialData.supplierId,
                  code: initialData.supplierCode,
                  isPrimary: true,
                },
              ]
            : undefined,
      });
      onSaved({
        id: item.id,
        sku: item.sku,
        shortName: item.shortName,
        baseSalePrice: item.baseSalePrice,
        purchaseVatCode: normalizeOptionalCode(values.purchaseVatCode),
      });
    } catch (err) {
      // applyServerErrors solo mapea 422 con mapa de campos. Cualquier otro caso (400/409 con
      // data.errors plano, p.ej. SKU_DUPLICATE/BARCODE_DUPLICATE, o error inesperado) no dispara
      // su fallback interno — hay que revisar el resultado y formatear el mensaje aquí siempre.
      const handledAsFieldErrors = applyServerErrors(err, setError);
      if (!handledAsFieldErrors) {
        setError("root", {
          type: "server",
          message: formatApiRequestError(err, {
            generic: isUpdate
              ? "No se pudo actualizar el ítem."
              : "No se pudo crear el ítem.",
          }),
        });
      }
    }
  });

  const rootError = (errors.root as { message?: string } | undefined)?.message;
  const purchaseContext = initialData?.purchaseContext;
  const salePrice = watch("salePrice");
  const updatePrice = watch("updatePrice");
  const saleVatCode = watch("saleVatCode");

  return (
    <form onSubmit={onSubmit}>
      <ItemCodeConflicts codes={[
        { kind: "Sku", code: watch("sku"), row: "1", targetKey: "item", excludeId: existingItem?.id },
        ...(!isUpdate ? [{ kind: "Barcode" as const, code: watch("barcode") ?? "", row: "1", targetKey: "unit" }] : []),
        ...(!isUpdate && initialData?.supplierId && initialData.supplierCode ? [{
          kind: "SupplierCode" as const, code: initialData.supplierCode, supplierId: initialData.supplierId,
          row: "1", targetKey: "supplier",
        }] : []),
      ]} />
      {rootError && <ZHFormAlert type="error" message={rootError} />}

      {isUpdate && existingItem && (
        <ZHFormSection title="Actualizar ítem existente">
          <ZHGrid cols={3}>
            <ZHField label={t("items.form.sku")} readOnly density="compact">
              <input value={existingItem.sku} disabled />
            </ZHField>
            <ZHField label={t("items.form.shortName")} readOnly density="compact">
              <input value={existingItem.shortName} disabled />
            </ZHField>
            <ZHField label="Estado" readOnly density="compact">
              <div>
                <Badge
                  variant={existingItem.isActive ? "green" : "gray"}
                  label={existingItem.isActive ? "Activo" : "Inactivo"}
                />
              </div>
            </ZHField>
          </ZHGrid>
        </ZHFormSection>
      )}

      <ZHFormSection
        title="Información del ítem"
        description="Datos del producto en el catálogo."
      >
        {(initialData?.supplierName || initialData?.supplierCode) && (
          <ZHGrid cols={2}>
            {initialData.supplierName && (
              <ZHField label="Proveedor" readOnly density="compact">
                <input value={initialData.supplierName} disabled />
              </ZHField>
            )}
            {initialData.supplierCode && (
              <ZHField label={t("items.supplierCodes.col.code")} readOnly density="compact">
                <input value={initialData.supplierCode} disabled />
              </ZHField>
            )}
          </ZHGrid>
        )}

        <ZHGrid cols={2}>
          <ZHField label={t("items.form.sku")} required fieldError={errors.sku?.message}>
            <input {...register("sku")} />
          </ZHField>
          <ZHField
            label={t("items.form.shortName")}
            required
            fieldError={errors.shortName?.message}
          >
            <input {...register("shortName")} />
          </ZHField>
        </ZHGrid>

        <ZHField
          label={t("items.form.description")}
          required
          fieldError={errors.description?.message}
        >
          <textarea {...register("description")} rows={2} />
        </ZHField>

        <ZHGrid cols={2}>
          <ZHField label={t("items.nature.label")} required fieldError={errors.nature?.message} hint={isUpdate ? t("items.nature.immutableHint") : undefined}>
            <ZhSelect {...register("nature")} disabled={isUpdate}>
              <option value="Product">Producto</option>
              <option value="Service">Servicio</option>
            </ZhSelect>
          </ZHField>
          <ZHField
            label={t("items.form.itemType")}
            required
            fieldError={errors.itemTypeId?.message}
            hint={
              isUpdate
                ? t("items.form.itemTypeImmutableHint")
                : undefined
            }
            hintType="muted"
          >
            <ZhSelect {...register("itemTypeId")} disabled={isUpdate}>
              <option value="">Seleccione...</option>
              {itemTypeOptions.map((it) => (
                <option key={it.id} value={it.id}>
                  {it.name}
                </option>
              ))}
            </ZhSelect>
          </ZHField>
          <ZHField
            label={t("items.form.uom")}
            required
            fieldError={errors.defaultUomCode?.message}
            hint={t("items.form.uomHint")}
          >
            <ZhSelect {...register("defaultUomCode")}>
              <option value="">Seleccione...</option>
              {uomOptions.map((u) => (
                <option key={u.code} value={u.code}>
                  {u.name}
                </option>
              ))}
            </ZhSelect>
          </ZHField>
        </ZHGrid>

        <ZHGrid cols={2}>
          <ZHField
            label={t("items.form.category")}
            required={!isUpdate}
            fieldError={errors.categoryNodeId?.message}
          >
            <ZhSelect {...register("categoryNodeId")}>
              <option value="">Seleccione...</option>
              {categoryOptions.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </ZhSelect>
          </ZHField>
          <ZHField label={t("items.form.brand")} required={!isUpdate} fieldError={errors.brandId?.message}>
            <ZhSelect {...register("brandId")}>
              <option value="">Seleccione...</option>
              {brandOptions.map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </ZhSelect>
          </ZHField>
        </ZHGrid>

        {!isUpdate && (
          <ZHGrid cols={2}>
            <ZHField
              label={t("items.barcodes.code")}
              required
              fieldError={errors.barcode?.message}
            >
              <input {...register("barcode")} />
            </ZHField>
            <ZHField
              label={t("items.barcodes.type")}
              required
              fieldError={errors.barcodeType?.message}
            >
              <ZhSelect {...register("barcodeType")}>
                <option value="">Seleccione...</option>
                {barcodeTypeOptions.map((t) => (
                  <option key={t.code} value={t.code}>
                    {t.name}
                  </option>
                ))}
              </ZhSelect>
            </ZHField>
          </ZHGrid>
        )}

        <ZHField
          label={t("items.form.observations")}
          fieldError={errors.observations?.message}
        >
          <textarea {...register("observations")} rows={2} />
        </ZHField>
      </ZHFormSection>

      {purchaseContext && (
        <PurchaseInfoReadOnly purchaseContext={purchaseContext} />
      )}

      <PriceAndProfitability
        purchaseContext={purchaseContext}
        salePrice={salePrice ?? null}
        updatePrice={!!updatePrice}
        saleVatCode={saleVatCode ?? ""}
        vatRateOptions={vatRateOptions}
        iceRateOptions={iceRateOptions}
        irbpnrRateOptions={irbpnrRateOptions}
        savedSpecialTaxes={existingItem
          ? { iceCode: existingItem.taxConfig.exciseTaxCode, irbpnrCode: existingItem.taxConfig.irbpnrCode } : undefined}
        xmlVatPercent={
          purchaseContext?.vatCode
            ? vatRateByCode.get(purchaseContext.vatCode)?.percentage
            : undefined
        }
        register={register}
        salePriceFieldError={errors.salePrice?.message}
        saleVatCodeFieldError={errors.saleVatCode?.message}
        purchaseVatCodeFieldError={errors.purchaseVatCode?.message}
        isUpdate={isUpdate}
      />

      <ZHFormActions
        onCancel={onClose}
        hideDraft
        saveButtonType="submit"
        disableSave={isSubmitting}
        labels={{
          save: isSubmitting
            ? isUpdate
              ? "Actualizando..."
              : "Creando..."
            : isUpdate
              ? t("items.form.update")
              : t("items.form.create"),
        }}
      />
    </form>
  );
}
