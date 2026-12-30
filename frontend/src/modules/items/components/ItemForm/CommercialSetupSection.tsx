import { useEffect, useMemo, useState } from "react";
import { useFormContext } from "react-hook-form";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { ZHFormAlert, ZHFormSection } from "../../../../components/zh/ZHForm";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import type { ItemDetailDto, ItemPackagingLevelDto } from "../../../../types/items";
import { formatApiRequestError, readApiErrorCode } from "../../../lib/apiError";
import { presentationPricingFacade } from "../../../pricing/facades/presentationPricingFacade";
import { itemService } from "../../api/itemService";
import { PackagingLevelsSection } from "../../detail/components/CollectionSection";
import type { PackagingCommercialLayout } from "../../detail/components/PackagingLevelRow";
import type { PackagingLevelDraft, PackagingLevelInput } from "../../detail/components/packagingLevelDraft";
import { useItemPricingSetup } from "../../hooks/useItemPricingSetup";
import { emptyCommercialDraft, type CommercialDraft, type CreateItemFormValues } from "../../schemas/createItemSchema";
import { applyDraftLevels, setDraftPrice, setDraftPriceLists, toDraftLevels } from "./commercialDraft";
import { PresentationPricingPanel, type PriceTarget } from "./PresentationPricingPanel";
import { PriceListAssignment } from "./PriceListAssignment";
import { buildGeneralPrices, useGeneralPrices, type PriceEntry } from "./presentationSimulation";
import { RetryAlert } from "./RetryAlert";
import { ServiceListPrices } from "./ServiceListPrices";

type Props = {
  t: (key: string, fallback?: string) => string;
  disabled: boolean;
  /** Consulta del ítem, sin edición. */
  readOnly: boolean;
  /** null = ítem en creación: todo vive en `commercialConfiguration` del formulario hasta crear el ítem. */
  item: ItemDetailDto | null;
  uomOptions: { code: string; name: string; abbrev: string | null }[];
  onSavePackaging: (levels: PackagingLevelInput[]) => Promise<void>;
  /** Informa si hay una presentación, un precio o listas a medio editar. */
  onEditingChange: (editing: boolean) => void;
};

/** Mensajes de validación del servidor dentro de `commercialConfiguration`, a cualquier profundidad. */
function errorMessages(node: unknown): string[] {
  if (!node || typeof node !== "object") return [];
  const { message: own, ref: _ref, ...children } = node as Record<string, unknown>;
  return [
    ...(typeof own === "string" && own ? [own] : []),
    ...Object.values(children).flatMap(errorMessages),
  ];
}

const isConflict = (err: unknown) =>
  ["CONCURRENCY_CONFLICT", "UNIQUE_VIOLATION"].includes(readApiErrorCode(err) ?? "");

/**
 * Presentaciones, listas y precios de un ítem. Los mismos editores sirven a la creación (borrador del
 * formulario, se envía en el alta) y a la edición (cada uno guarda por su propio endpoint).
 */
export function CommercialSetupSection({ t, disabled, readOnly, item, uomOptions, onSavePackaging, onEditingChange }: Props) {
  const { watch, setValue, getValues, formState: { errors } } = useFormContext<CreateItemFormValues>();
  const { canShow } = usePermissionsUi();
  const canViewLists = canShow("pricing.view");
  // Además de crear, el alta con esta configuración exige el permiso de sus operaciones individuales.
  const canConfigure = item !== null || canShow("items.edit");
  const { setup, error: loadError, reload } = useItemPricingSetup(item?.id, canViewLists);
  const [packagingEditing, setPackagingEditing] = useState(false);
  const [priceEditing, setPriceEditing] = useState(false);
  const [listsEditing, setListsEditing] = useState(false);

  const draft = watch("commercialConfiguration") ?? emptyCommercialDraft;
  const nature = watch("nature");
  const formUomCode = watch("defaultUomCode") ?? "";
  const participates = item ? item.participatesInInventory : nature !== "Service";
  const isEditing = (participates && (packagingEditing || priceEditing)) || listsEditing;
  useEffect(() => onEditingChange(isEditing), [isEditing, onEditingChange]);

  const levels: ItemPackagingLevelDto[] = useMemo(
    () => (item ? item.packagingLevels : participates ? toDraftLevels(draft, formUomCode, uomOptions) : []),
    [item, participates, draft, formUomCode, uomOptions],
  );
  const updateDraft = (change: (current: CommercialDraft) => CommercialDraft) =>
    setValue(
      "commercialConfiguration",
      change(getValues("commercialConfiguration") ?? emptyCommercialDraft),
      { shouldDirty: true },
    );

  const usedByCodes = useMemo(
    () => new Set((item?.supplierCodes ?? []).flatMap((s) => (s.packagingLevelId ? [s.packagingLevelId] : []))),
    [item],
  );

  const assignedIds = item ? (setup?.assignedIds ?? []) : draft.priceListIds;
  const allLists = setup?.lists ?? [];
  const entries: PriceEntry[] = item
    ? (setup?.prices ?? []).map((p) => ({
        id: p.id, presentationId: p.packagingLevelId, priceListId: p.priceListId,
        price: p.price, isActive: p.isActive, rowVersion: p.rowVersion,
      }))
    : draft.presentationPrices.map((p) => ({
        id: null, presentationId: p.presentationKey, priceListId: p.priceListId,
        price: p.price, isActive: true, rowVersion: 0,
      }));

  /** Un conflicto trae el estado actual y conserva lo escrito; el usuario decide si vuelve a guardar. */
  const saveAndReload = async (action: () => Promise<unknown>) => {
    try {
      await action();
    } catch (err) {
      if (isConflict(err)) await reload();
      throw err;
    }
    await reload();
  };

  const savePrice = ({ presentationId, priceListId }: PriceTarget, price: number, entry?: PriceEntry) => {
    if (!item) return updateDraft((d) => setDraftPrice(d, presentationId, priceListId, price));
    return saveAndReload(() => {
      if (!entry?.id)
        return presentationPricingFacade.create(item.id, { packagingLevelId: presentationId, priceListId, price });
      return entry.isActive
        ? presentationPricingFacade.update(item.id, entry.id, { price, rowVersion: entry.rowVersion })
        : reactivatePrice(item.id, entry.id, entry, price);
    });
  };

  /**
   * Un precio desactivado se reactiva, no se crea otro. Con un valor nuevo son dos operaciones: primero el
   * valor, sin efecto mientras siga inactivo; si la segunda falla se informa lo que quedó guardado.
   */
  const reactivatePrice = async (itemId: string, id: string, entry: PriceEntry, price: number) => {
    if (price === entry.price)
      return presentationPricingFacade.setActive(itemId, id, { isActive: true, rowVersion: entry.rowVersion });
    const updated = await presentationPricingFacade.update(itemId, id, { price, rowVersion: entry.rowVersion });
    try {
      return await presentationPricingFacade.setActive(itemId, id, { isActive: true, rowVersion: updated.rowVersion });
    } catch (err) {
      await reload();
      const reason = formatApiRequestError(err, {
        generic: t("items.commercial.saveError", "No se pudo guardar el precio de la presentación."),
      });
      throw new Error(
        `${t("items.commercial.savedInactive", "El valor se guardó, pero el precio propio sigue desactivado.")} ${reason}`,
        { cause: err },
      );
    }
  };

  const deactivatePrice = (entry: PriceEntry) => {
    if (!item) return updateDraft((d) => setDraftPrice(d, entry.presentationId, entry.priceListId, null));
    return saveAndReload(() =>
      presentationPricingFacade.setActive(item.id, entry.id!, { isActive: false, rowVersion: entry.rowVersion }),
    );
  };

  const savePriceLists = (ids: string[]) =>
    item
      ? saveAndReload(() => itemService.setPriceLists(item.id, ids))
      : updateDraft((d) => setDraftPriceLists(d, ids));

  const removalWarning = (removed: string[]) => {
    if (item)
      return t(
        "items.commercial.lists.removeMessage",
        "Se desactivarán la regla del ítem y los precios de sus presentaciones en las listas retiradas. Volver a asignarlo no los reactiva.",
      );
    return draft.presentationPrices.some((p) => p.priceListId && removed.includes(p.priceListId))
      ? t("items.commercial.lists.removeDraftMessage", "Se quitarán los precios configurados para esa lista.")
      : null;
  };

  const formBasePrice = watch("baseSalePrice") as unknown;
  const basePrice = formBasePrice === "" || formBasePrice == null ? null : Number(formBasePrice);
  const currencyCode = setup?.currencyCode ?? "";
  // Una consulta para todas las filas. Espera la lectura de precios (o su fallo) para no pedirla dos veces.
  const loadingSetup = !setup && !loadError;
  const generalPrices = useGeneralPrices(
    canConfigure && participates && !loadingSetup
      ? buildGeneralPrices(item?.id, basePrice, levels, entries)
      : null,
  );

  /** Precio general vigente de una fila y su origen. Mientras se consulta, solo lo ya conocido: base y propios. */
  const renderPrice = (level: ItemPackagingLevelDto) => {
    const calculating = t("items.commercial.calculating", "Calculando…");
    if (loadingSetup) return { mode: "—", price: calculating };
    const resolved = generalPrices.result?.find((p) => p.key === level.id);
    const own = entries.find((e) => e.presentationId === level.id && e.priceListId === null && e.isActive);
    const known = level.isBaseUnit ? basePrice : own?.price;
    const price = resolved?.netPrice ?? known;
    const isOwn = resolved ? resolved.origin === "GeneralPresentationPrice" : own !== undefined;
    const origin = level.isBaseUnit
      ? t("items.commercial.origin.base", "Base")
      : isOwn
        ? t("items.commercial.origin.own", "Propio")
        : resolved || setup ? t("items.commercial.state.automatic", "Automático") : null;
    return {
      mode: origin ?? "—",
      price: price === undefined && generalPrices.status === "calculating"
        ? calculating
        : <ZHMoneyValue value={price} precision="salesUnitPrice" currencySymbol={`${currencyCode} `} align="start" emphasis="strong" />,
    };
  };

  const baseUomCode = item?.defaultUomCode ?? formUomCode;
  const baseUom = uomOptions.find((u) => u.code === baseUomCode);
  const renderCommercial = (
    level: ItemPackagingLevelDto | null, values: PackagingLevelDraft, layout: PackagingCommercialLayout,
  ) => {
    if (!setup)
      return layout(level ? renderPrice(level) : { mode: "—", price: "—" }, loadError ? null : t("common.loading", "Cargando…"));
    const factor = Number(values.baseQuantity);
    // Cambiar la condición de base crea otra situación comercial: la presentación guardada ya no la describe.
    const id = level && level.isBaseUnit === values.isBaseUnit ? level.id : null;
    const name = values.name.trim() || t("items.commercial.newPresentation", "Nueva presentación");
    return (
      <PresentationPricingPanel
        key={level?.id ?? "new"}
        t={t}
        itemId={item?.id}
        title={factor > 0 ? `${name} — ${factor} ${baseUom?.abbrev ?? baseUomCode}` : name}
        presentation={{ id, factor, savedFactor: level?.baseQuantity ?? null, isBase: values.isBaseUnit }}
        lists={allLists.filter((l) => assignedIds.includes(l.id))}
        entries={entries}
        currencyCode={currencyCode}
        disabled={disabled}
        listPermissions={{
          create: canShow("pricing.create"),
          // En el borrador todavía no existe nada que modificar: todo es creación.
          update: canShow(item ? "pricing.update" : "pricing.create"),
          remove: canShow(item ? "pricing.delete" : "pricing.create"),
        }}
        onSave={savePrice}
        onDeactivate={deactivatePrice}
        onPendingChange={setPriceEditing}
        layout={layout}
      />
    );
  };

  const serverErrors = [...new Set(errorMessages(errors.commercialConfiguration))];

  if (!canConfigure)
    return (
      <ZHFormSection title={t("items.packaging.sectionTitle", "Presentaciones y empaques")}>
        <p className="zh-inline-empty">
          {t("items.commercial.needsEdit", "Configurar presentaciones, listas y precios requiere el permiso para editar ítems. El producto se crea con su unidad base.")}
        </p>
      </ZHFormSection>
    );

  return (
    <>
      {serverErrors.map((text) => <ZHFormAlert key={text} type="error" message={text} />)}
      {loadError && <RetryAlert t={t} message={loadError} onRetry={() => void reload()} />}
      {generalPrices.status === "error" && (
        <RetryAlert t={t} message={generalPrices.error} onRetry={generalPrices.retry} />
      )}
      {participates ? (
        <PackagingLevelsSection
          t={t}
          levels={levels}
          uomOptions={uomOptions}
          baseUomCode={baseUomCode}
          participatesInInventory
          usedPackagingLevelIds={usedByCodes}
          disabled={disabled}
          draft={!item}
          readOnly={readOnly}
          detailPending={priceEditing}
          renderPrice={renderPrice}
          renderCommercial={renderCommercial}
          onSave={item ? onSavePackaging : async (inputs) => updateDraft((d) => applyDraftLevels(d, inputs, formUomCode))}
          onEditingChange={setPackagingEditing}
        />
      ) : (
        <ZHFormSection title={t("items.packaging.sectionTitle", "Presentaciones y empaques")}>
          <p className="zh-inline-empty">
            {t("items.nature.serviceInventory", "Los servicios no participan en inventario.")}
          </p>
        </ZHFormSection>
      )}
      {setup && canViewLists && (
        <PriceListAssignment
          t={t}
          lists={allLists}
          assignedIds={assignedIds}
          disabled={disabled || priceEditing}
          readOnly={readOnly}
          draft={!item}
          removalWarning={removalWarning}
          onSave={savePriceLists}
          onEditingChange={setListsEditing}
        >
          {!participates && (
            <ServiceListPrices t={t} itemId={item?.id} basePrice={basePrice}
              lists={allLists.filter((l) => assignedIds.includes(l.id))} />
          )}
        </PriceListAssignment>
      )}
    </>
  );
}
