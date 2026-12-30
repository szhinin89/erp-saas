import { useEffect, useMemo, useState } from "react";
import { useFormContext } from "react-hook-form";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { ZHBtn, ZHFormAlert, ZHFormSection } from "../../../../components/zh/ZHForm";
import type { ItemDetailDto, ItemPackagingLevelDto } from "../../../../types/items";
import { readApiErrorCode } from "../../../lib/apiError";
import { presentationPricingFacade } from "../../../pricing/facades/presentationPricingFacade";
import { itemService } from "../../api/itemService";
import { PackagingLevelsSection } from "../../detail/components/CollectionSection";
import type { PackagingLevelInput } from "../../detail/components/packagingLevelDraft";
import { useItemPricingSetup } from "../../hooks/useItemPricingSetup";
import { emptyCommercialDraft, type CommercialDraft, type CreateItemFormValues } from "../../schemas/createItemSchema";
import { applyDraftLevels, setDraftPrice, setDraftPriceLists, toDraftLevels } from "./commercialDraft";
import { PresentationPricingPanel, type PriceTarget } from "./PresentationPricingPanel";
import { PriceListAssignment } from "./PriceListAssignment";
import type { PresentationOption, PriceEntry } from "./presentationSimulation";

type Props = {
  t: (key: string, fallback?: string) => string;
  disabled: boolean;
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
export function CommercialSetupSection({ t, disabled, item, uomOptions, onSavePackaging, onEditingChange }: Props) {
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
  const isEditing = (participates && packagingEditing) || priceEditing || listsEditing;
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

  const activeLevels = levels.filter((l) => l.isActive);
  const presentations: PresentationOption[] =
    activeLevels.length > 0
      ? activeLevels.map((l) => ({ id: l.id, name: l.name, factor: l.baseQuantity, isBase: l.isBaseUnit }))
      : [{ id: null, name: t("items.commercial.baseUnit", "Unidad base"), factor: 1, isBase: true }];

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
    return saveAndReload(() =>
      entry?.id
        ? presentationPricingFacade.update(item.id, entry.id, { price, rowVersion: entry.rowVersion })
        : presentationPricingFacade.create(item.id, { packagingLevelId: presentationId, priceListId, price }),
    );
  };

  const setPriceActive = (entry: PriceEntry, isActive: boolean) => {
    if (!item) return updateDraft((d) => setDraftPrice(d, entry.presentationId, entry.priceListId, null));
    return saveAndReload(() =>
      presentationPricingFacade.setActive(item.id, entry.id!, { isActive, rowVersion: entry.rowVersion }),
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
      {participates ? (
        <PackagingLevelsSection
          t={t}
          levels={levels}
          uomOptions={uomOptions}
          baseUomCode={item?.defaultUomCode ?? formUomCode}
          participatesInInventory
          usedPackagingLevelIds={usedByCodes}
          disabled={disabled}
          draft={!item}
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
      <ZHFormSection
        title={t("items.commercial.title", "Precios por presentación y listas")}
        description={
          item
            ? t("items.commercial.descSaved", "Las presentaciones, las listas y cada precio se guardan por separado, sin esperar a «Actualizar ítem».")
            : t("items.commercial.descDraft", "Se guarda todo junto al crear el ítem; si algo falla, no se crea nada.")
        }
      >
        {serverErrors.map((text) => <ZHFormAlert key={text} type="error" message={text} />)}
        {loadError && (
          <>
            <ZHFormAlert type="error" message={loadError} />
            <ZHBtn type="button" variant="secondary" size="sm" onClick={() => void reload()}>
              {t("common.retry", "Reintentar")}
            </ZHBtn>
          </>
        )}
        {setup && (
          <>
            {canViewLists && (
              <PriceListAssignment
                t={t}
                lists={allLists}
                assignedIds={assignedIds}
                disabled={disabled || priceEditing}
                draft={!item}
                removalWarning={removalWarning}
                onSave={savePriceLists}
                onEditingChange={setListsEditing}
              />
            )}
            <PresentationPricingPanel
              t={t}
              itemId={item?.id}
              presentations={presentations}
              lists={allLists.filter((l) => assignedIds.includes(l.id))}
              entries={entries}
              disabled={disabled}
              listPermissions={{
                create: canShow("pricing.create"),
                // En el borrador todavía no existe nada que modificar: todo es creación.
                update: canShow(item ? "pricing.update" : "pricing.create"),
                remove: canShow(item ? "pricing.delete" : "pricing.create"),
              }}
              onSave={savePrice}
              onSetActive={setPriceActive}
              onEditingChange={setPriceEditing}
            />
          </>
        )}
      </ZHFormSection>
    </>
  );
}
