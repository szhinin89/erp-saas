import type { CreateItemCommercialConfiguration } from "../../api/itemService";
import type { PackagingLevelInput } from "../../detail/components/packagingLevelDraft";
import type { CommercialDraft } from "../../schemas/createItemSchema";
import type { ItemPackagingLevelDto } from "../../../../types/items";

type UomOption = { code: string; name: string; abbrev: string | null };
type DraftPresentation = CommercialDraft["presentations"][number];

/** Id en pantalla de la presentación base que el backend crea con todo producto. */
export const AUTOMATIC_BASE_KEY = "base";

/**
 * Presentaciones del alta tal como quedarán: las del borrador más la base automática («Unidad») mientras el
 * usuario no la modifique; como en el backend, esta cede los predeterminados que marque otra presentación.
 * En el borrador, `uomCode` vacío de la base = la unidad base del ítem, aunque cambie después.
 */
export function toDraftLevels(
  draft: CommercialDraft,
  defaultUomCode: string,
  uomOptions: UomOption[] = [],
): ItemPackagingLevelDto[] {
  const others = draft.presentations;
  const rows: DraftPresentation[] = others.some((p) => p.isBaseUnit)
    ? others
    : [
        {
          key: AUTOMATIC_BASE_KEY,
          name: "Unidad",
          level: 1,
          baseQuantity: 1,
          uomCode: "",
          barcode: null,
          weight: null,
          isBaseUnit: true,
          isPurchaseDefault: !others.some((p) => p.isPurchaseDefault),
          isSaleDefault: !others.some((p) => p.isSaleDefault),
        },
        ...others,
      ];
  return rows.map(({ key, ...p }) => {
    const uomCode = p.uomCode || defaultUomCode;
    const uom = uomOptions.find((u) => u.code === uomCode);
    return { ...p, id: key, uomCode, uomAbbrev: uom?.abbrev ?? (uomCode || "—"), isActive: true };
  });
}

function newKey(): string {
  return typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `p-${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

/**
 * Aplica al borrador las presentaciones del editor. Las claves existentes se conservan, así que sus precios
 * las siguen; se descartan los de presentaciones quitadas o convertidas en base.
 */
export function applyDraftLevels(
  draft: CommercialDraft,
  inputs: PackagingLevelInput[],
  defaultUomCode: string,
): CommercialDraft {
  const automatic = toDraftLevels(draft, defaultUomCode).find((l) => l.id === AUTOMATIC_BASE_KEY);
  const isUntouchedBase = (p: PackagingLevelInput) =>
    automatic !== undefined &&
    p.id === AUTOMATIC_BASE_KEY &&
    !!p.isBaseUnit &&
    p.name === automatic.name &&
    p.uomCode === automatic.uomCode &&
    !p.barcode &&
    p.weight == null &&
    !!p.isPurchaseDefault === automatic.isPurchaseDefault &&
    !!p.isSaleDefault === automatic.isSaleDefault;

  // La base ocupa siempre el nivel 1, el de la presentación automática que configura.
  let nextLevel = 1;
  const presentations = inputs
    .filter((p) => !isUntouchedBase(p))
    .map((p): DraftPresentation => ({
      key: p.id ?? newKey(),
      name: p.name,
      level: p.isBaseUnit ? 1 : ++nextLevel,
      baseQuantity: p.baseQuantity,
      uomCode: p.isBaseUnit && p.uomCode === defaultUomCode ? "" : p.uomCode,
      barcode: p.barcode ?? null,
      weight: p.weight ?? null,
      isBaseUnit: !!p.isBaseUnit,
      isPurchaseDefault: !!p.isPurchaseDefault,
      isSaleDefault: !!p.isSaleDefault,
    }))
    .sort((a, b) => a.level - b.level);
  const priceable = new Set(presentations.filter((p) => !p.isBaseUnit).map((p) => p.key));
  return {
    ...draft,
    presentations,
    presentationPrices: draft.presentationPrices.filter((p) => priceable.has(p.presentationKey)),
  };
}

/** Reemplaza (o quita, con `price` null) el precio de una presentación en un destino. */
export function setDraftPrice(
  draft: CommercialDraft,
  presentationKey: string,
  priceListId: string | null,
  price: number | null,
): CommercialDraft {
  const others = draft.presentationPrices.filter(
    (p) => p.presentationKey !== presentationKey || p.priceListId !== priceListId,
  );
  return {
    ...draft,
    presentationPrices: price === null ? others : [...others, { presentationKey, priceListId, price }],
  };
}

/** Cambia las listas del borrador y descarta los precios de las retiradas. */
export function setDraftPriceLists(draft: CommercialDraft, priceListIds: string[]): CommercialDraft {
  return {
    ...draft,
    priceListIds,
    presentationPrices: draft.presentationPrices.filter(
      (p) => p.priceListId === null || priceListIds.includes(p.priceListId),
    ),
  };
}

/** `commercialConfiguration` del alta, o undefined si no hay nada que configurar. Un servicio no lleva presentaciones. */
export function toCommercialConfiguration(
  draft: CommercialDraft,
  nature: "Product" | "Service",
  defaultUomCode: string,
): CreateItemCommercialConfiguration | undefined {
  const isProduct = nature === "Product";
  const presentations = isProduct
    ? draft.presentations.map((p) => ({ ...p, uomCode: p.uomCode || defaultUomCode }))
    : [];
  const presentationPrices = isProduct ? draft.presentationPrices : [];
  const configuration: CreateItemCommercialConfiguration = {
    ...(presentations.length > 0 && { presentations }),
    ...(draft.priceListIds.length > 0 && { priceListIds: draft.priceListIds }),
    ...(presentationPrices.length > 0 && { presentationPrices }),
  };
  return Object.keys(configuration).length > 0 ? configuration : undefined;
}
