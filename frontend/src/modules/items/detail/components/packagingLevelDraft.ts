import type { ItemPackagingLevelDto } from "../../../../types/items";

export type PackagingLevelInput = {
  id?: string | null;
  name: string;
  level: number;
  baseQuantity: number;
  uomCode: string;
  barcode?: string | null;
  weight?: number | null;
  isBaseUnit?: boolean;
  isPurchaseDefault?: boolean;
  isSaleDefault?: boolean;
};

export type PackagingLevelDraft = {
  name: string;
  baseQuantity: string;
  uomCode: string;
  barcode: string;
  weight: string;
  isBaseUnit: boolean;
  isPurchaseDefault: boolean;
  isSaleDefault: boolean;
};

export const emptyPackagingDraft: PackagingLevelDraft = {
  name: "",
  baseQuantity: "",
  uomCode: "",
  barcode: "",
  weight: "",
  isBaseUnit: false,
  isPurchaseDefault: false,
  isSaleDefault: false,
};

export function toPackagingDraft(level: ItemPackagingLevelDto): PackagingLevelDraft {
  return {
    name: level.name,
    baseQuantity: String(level.baseQuantity),
    uomCode: level.uomCode,
    barcode: level.barcode ?? "",
    weight: level.weight != null ? String(level.weight) : "",
    isBaseUnit: level.isBaseUnit,
    isPurchaseDefault: level.isPurchaseDefault,
    isSaleDefault: level.isSaleDefault,
  };
}

export function packagingNameSuggestsMultiplier(name: string, baseQuantity: string) {
  const qty = Number(baseQuantity);
  return qty === 1 && /\b[xX]\s*(?:[2-9]|\d{2,})\b/.test(name);
}

/** Fila de presentación a enviar: `level` es el nivel persistido (null en una presentación nueva). */
export type PackagingLevelRow = {
  id: string | null;
  level: number | null;
  draft: PackagingLevelDraft;
};

/**
 * OV-OBS-03 — el nivel de una presentación existente es su identidad persistida (único por ítem en
 * `uq_item_packaging_level`) y nunca se renumera por posición: hacerlo intercambiaba niveles y el
 * backend no podía guardarlo. Una presentación nueva recibe el siguiente nivel libre, mayor que todos
 * los niveles persistidos del ítem (`persistedLevels`, incluidas las inactivas).
 */
export function buildPackagingPayload(
  rows: PackagingLevelRow[],
  persistedLevels: readonly number[],
): PackagingLevelInput[] {
  let nextLevel = Math.max(0, ...persistedLevels, ...rows.map((r) => r.level ?? 0));
  return rows.map((r) => ({
    id: r.id && !r.id.startsWith("__") ? r.id : null,
    name: r.draft.name.trim(),
    level: r.level ?? ++nextLevel,
    baseQuantity: Number(r.draft.baseQuantity),
    uomCode: r.draft.uomCode,
    barcode: r.draft.barcode.trim() ? r.draft.barcode.trim() : null,
    weight: r.draft.weight.trim() ? Number(r.draft.weight) : null,
    isBaseUnit: r.draft.isBaseUnit,
    isPurchaseDefault: r.draft.isPurchaseDefault,
    isSaleDefault: r.draft.isSaleDefault,
  }));
}

export function getErrorMessage(error: unknown, fallback: string): string {
  return error instanceof Error && error.message.trim()
    ? error.message.trim()
    : fallback;
}

/** Fuerza que a lo sumo una fila quede marcada como unidad base, igual que exige el backend. */
export function withBaseUnitExclusivity<R extends { id: string | null; draft: PackagingLevelDraft }>(
  rows: R[],
  keepId: string | null,
): R[] {
  const keep = rows.find((r) => r.id === keepId);
  if (!keep?.draft.isBaseUnit) return rows;
  return rows.map((r) =>
    r.id === keepId ? r : { ...r, draft: { ...r.draft, isBaseUnit: false } },
  );
}
