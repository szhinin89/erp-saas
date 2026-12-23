import Decimal from "decimal.js";
import { compareDecimal, normalizeOptionalCode, sumDecimals, type DecimalText } from "../../../lib/sanitizers";

// Local precision for products of decimal inputs; never mutate Decimal globally.
const SalesDecimal = Decimal.clone({ precision: 64 });

/** Commercial unit price after discount, independent of fiscal base rounding. */
export function calcInvoicedUnitPrice(
  unitPrice: number,
  discountPct: number,
  decimals: number,
): number {
  const net = new SalesDecimal(unitPrice)
    .times(new SalesDecimal(1).minus(new SalesDecimal(discountPct).div(100)));
  // Preserve the existing display's midpoint-noise handling for Number inputs
  // computed upstream (e.g. 0.495 * 3 = 1.4849999999999999).
  const scale = new SalesDecimal(10).pow(decimals);
  const shifted = net.abs().times(scale);
  const midpoint = shifted.floor().plus(0.5);
  const normalized = shifted.minus(midpoint).abs().lte(shifted.times(Number.EPSILON))
    ? midpoint.div(scale).times(net.isNegative() ? -1 : 1)
    : net;
  return normalized.toDecimalPlaces(decimals, Decimal.ROUND_HALF_UP).toNumber();
}

/** Invert the line discount against the persisted, resolved unit price.
 * A higher net remains an allowed manual price, never a negative discount. */
export function resolveInvoicedUnitPriceEdit(
  referencePrice: number,
  netPrice: number,
  percentageDecimals: number,
): { unitPrice: number; discountPct: number } {
  const reference = new SalesDecimal(referencePrice);
  const net = SalesDecimal.max(netPrice, 0);
  if (reference.lte(0) || net.gt(reference)) {
    return { unitPrice: net.toNumber(), discountPct: 0 };
  }
  return {
    unitPrice: referencePrice,
    discountPct: reference.minus(net).div(reference).times(100)
      .toDecimalPlaces(percentageDecimals, Decimal.ROUND_HALF_UP).toNumber(),
  };
}

/**
 * ADR-053 §21 — cantidad en unidad base de la línea: sin presentación (factor 1) es la propia cantidad
 * capturada (identidad, no hay conversión); con presentación, la que calculó el servidor
 * (`BaseUnitQuantity`), o null mientras no exista ese cálculo. El cliente nunca multiplica por el factor.
 */
export function lineBaseQuantity(
  line: { quantity: number; conversionFactor?: number },
  calculatedQuantityInBaseUom: DecimalText | null | undefined,
): DecimalText | null {
  if ((line.conversionFactor ?? 1) === 1) return String(line.quantity);
  return calculatedQuantityInBaseUom ?? null;
}

/** Faltante de existencias de un grupo (producto, bodega), compartido por todas sus líneas. */
export interface SalesStockShortage {
  /** Disponibilidad del grupo (snapshot de la bodega), en unidad base. */
  available: DecimalText;
  /** Demanda acumulada de las líneas del grupo, en unidad base (suma exacta). */
  demand: DecimalText;
  lineCount: number;
  baseUomCode?: string;
}

type StockCheckedLine = {
  _key: number;
  itemId?: string | null;
  warehouseId?: string | null;
  quantity: number;
  conversionFactor?: number;
  baseUomCode?: string;
  _participatesInInventory?: boolean;
  _stockControlEnabled?: boolean;
  _stockQty?: DecimalText;
};

/** Texto decimal exacto válido (finito), o null: un dato ilegible nunca se estima. */
const exactTextOrNull = (text: DecimalText | null | undefined): DecimalText | null => {
  if (text == null || text === "") return null;
  try {
    return new SalesDecimal(text).isFinite() ? text : null;
  } catch {
    return null;
  }
};

/** SALES-STOCK-ACCUMULATED-PRECHECK-01 — advertencia preventiva de stock (UX; la autoridad es
 * `AuthorizeSalesUseCases`, que aplica el mismo criterio). La disponibilidad es del producto en la
 * bodega: se agrupan las líneas con control por (ítem, bodega) y su demanda en UNIDAD BASE
 * (`lineBaseQuantity`: cantidad del servidor, ADR-053 §21) se suma con aritmética exacta contra la
 * disponibilidad del grupo — nunca la suma de snapshots. Un grupo con disponibilidad o cantidad base
 * ausente, o con snapshots distintos entre sus líneas, no se evalúa: no se estima ni se bloquea.
 * `calculated`: líneas calculadas por el servidor en el orden de `lines`.
 * Devuelve el faltante por `_key` de cada línea de un grupo que excede. */
export function accumulatedStockShortages(
  lines: readonly StockCheckedLine[],
  calculated: readonly ({ quantityInBaseUom?: DecimalText | null } | null | undefined)[],
): ReadonlyMap<number, SalesStockShortage> {
  const groups = new Map<string, { index: number; line: StockCheckedLine }[]>();
  lines.forEach((line, index) => {
    if (!line._participatesInInventory || line._stockControlEnabled === false || !line.itemId || !line.warehouseId)
      return;
    const key = JSON.stringify([line.itemId, line.warehouseId]);
    groups.set(key, [...(groups.get(key) ?? []), { index, line }]);
  });
  const shortages = new Map<number, SalesStockShortage>();
  for (const members of groups.values()) {
    const snapshots = members.map(({ line }) => exactTextOrNull(line._stockQty));
    const snapshot = snapshots[0];
    if (snapshot == null || snapshots.some((s) => s == null || compareDecimal(s, snapshot) !== 0)) continue;
    const bases = members.map(({ line, index }) =>
      exactTextOrNull(lineBaseQuantity(line, calculated[index]?.quantityInBaseUom)));
    if (bases.some((b) => b == null)) continue;
    const demand = sumDecimals(bases as DecimalText[]);
    if (compareDecimal(demand, snapshot) <= 0) continue;
    const shortage: SalesStockShortage = {
      available: snapshot,
      demand,
      lineCount: members.length,
      baseUomCode: members[0].line.baseUomCode,
    };
    for (const { line } of members) shortages.set(line._key, shortage);
  }
  return shortages;
}

/** SALES-PRESENTATIONS-03: "Equivale a X unidades" bajo el campo Cantidad — solo con una
 * presentación que convierte (conversionFactor != 1) y con la cantidad base ya calculada por el
 * servidor (ADR-053 §21); el texto lo presenta `baseQuantity` con su semántica exacta. */
export function presentationEquivalence(
  line: { conversionFactor?: number; baseUomCode?: string },
  quantityInBaseUom: DecimalText | null | undefined,
): { quantityInBaseUom: DecimalText; baseUomCode: string } | null {
  const factor = line.conversionFactor ?? 1;
  if (factor === 1 || !line.baseUomCode || quantityInBaseUom == null) return null;
  return { quantityInBaseUom, baseUomCode: line.baseUomCode };
}

export type PresentationCandidate = {
  id: string;
  uomCode: string;
  baseQuantity: number;
};

/**
 * SALES-PRESENTATIONS-03 — resuelve la presentación por defecto al agregar un producto desde el
 * buscador: por defecto se vende en unidad base (comportamiento actual preservado, regla 5 de la
 * tarea), salvo que el texto buscado haya coincidido con el barcode de una presentación específica
 * (`matchedPackagingLevelId`, resuelto por el backend en InvoiceItemSearchRepository) — en ese caso
 * esa presentación se autoselecciona. IsSaleDefault deliberadamente no se usa (el backend tampoco
 * lo consume todavía — ver SalesLinePackagingResolver, SALES-PRESENTATIONS-02).
 */
export function resolveDefaultLinePresentation(item: {
  baseUomCode: string;
  packagingLevels: PresentationCandidate[];
  matchedPackagingLevelId?: string | null;
}): { packagingLevelId: string | null; uomCode: string; conversionFactor: number } {
  const matched = item.matchedPackagingLevelId
    ? item.packagingLevels.find((p) => p.id === item.matchedPackagingLevelId)
    : undefined;
  if (!matched) {
    return { packagingLevelId: null, uomCode: item.baseUomCode, conversionFactor: 1 };
  }
  return {
    packagingLevelId: matched.id,
    uomCode: matched.uomCode,
    conversionFactor: matched.baseQuantity,
  };
}

/**
 * SALES-PRESENTATIONS-03 — presentación elegida en una línea ya agregada (selector ZhSelect en
 * SalesProductCard): unidad y factor del catálogo. El precio de la presentación NO se calcula aquí:
 * lo entrega el servidor (`GET …/items/{id}/pricing?packagingLevelId=`, ADR-053 §21).
 */
export function resolveLinePresentationChange(
  packagingLevelId: string,
  packagingLevels: PresentationCandidate[],
  baseUomCode: string,
): { packagingLevelId: string | null; uomCode: string; conversionFactor: number } {
  const selected = packagingLevels.find((p) => p.id === packagingLevelId);
  return {
    packagingLevelId: packagingLevelId || null,
    uomCode: selected?.uomCode ?? baseUomCode,
    conversionFactor: selected?.baseQuantity ?? 1,
  };
}

export type StockBadgeVariant = "green" | "orange" | "red";
export type StockBadgeInfo = { label: string; variant: StockBadgeVariant };

/** Único punto de la clasificación visual de stock disponible (Disponible/Stock bajo/Sin
 * stock) — mismos umbrales que ya usaba la tarjeta de línea de factura (≤0 sin stock, ≤5 stock
 * bajo), reutilizados también por el buscador de productos para no duplicar el criterio. Es
 * solo presentación: no decide si se puede vender, eso lo sigue validando el backend. */
export function stockBadgeInfo(stockQty: number | DecimalText): StockBadgeInfo {
  if (compareDecimal(stockQty, 0) <= 0) return { label: "Sin stock", variant: "red" };
  if (compareDecimal(stockQty, 5) <= 0) return { label: "Stock bajo", variant: "orange" };
  return { label: "Disponible", variant: "green" };
}

// SALES-INVOICE-LINES-GRID-UX-01: compartido entre el buscador de productos
// (SalesItemSearchResultsGrid) y las líneas ya agregadas a la factura (SalesInvoiceDetailsSection)
// — discountDescription viene del backend (PricingCalculation.Summarize) con el formato
// "Descuento 5% (regla general)" / "Recargo 3% (excepción)" / "Precio fijo 10 (…)" / etc. — el
// sufijo entre paréntesis identifica el origen de la regla para diagnóstico interno, no aporta
// nada al cajero como dato principal (pidió explícitamente no verlo ahí, solo en title/tooltip).
// Esta función es solo presentación: reduce el texto completo a la insignia corta que se lee
// como una operación — "-5%" para descuentos, "+3%" para recargos, "Ajuste aplicado" para el
// resto (precio fijo/ajuste no porcentual, donde no hay un delta simple que mostrar sin inventar
// un signo) — nunca recalcula ni reinterpreta el valor.
export function discountBadgeText(description: string): string {
  const withoutSource = description
    .replace(/\s*\((?:regla general|excepción)\)\s*$/i, "")
    .trim();
  if (/^descuento/i.test(withoutSource)) {
    const match = /([\d.,]+%?)\s*$/.exec(withoutSource);
    return match ? `-${match[1]}` : withoutSource;
  }
  if (/^recargo/i.test(withoutSource)) {
    const match = /([\d.,]+%?)\s*$/.exec(withoutSource);
    return match ? `+${match[1]}` : withoutSource;
  }
  return "Ajuste aplicado";
}

/** "IVA 15%" (tal como lo entrega el backend en InvoiceItemSearchResultDto.vatDisplay) →
 * "IVA (15%)" para el desglose de precio del buscador — transformación de texto pura, no
 * reinterpreta ni recalcula la tasa. Si el texto no tiene el formato esperado (p. ej. "Sin
 * IVA"), lo devuelve sin cambios. */
export function parenthesizeRateLabel(display: string): string {
  const match = /^(.*?)\s*([\d.,]+%)$/.exec(display);
  if (!match) return display;
  return `${match[1].trim()} (${match[2]})`;
}

export type MergeCandidateLine = {
  itemId?: string | null;
  unitPrice: number;
  vatCode: string;
  iceCode?: string | null;
  warehouseId?: string | null;
  packagingLevelId?: string | null;
};

/** SALES-INDEPENDENT-LINES-01 — modo de incorporación del buscador de productos. "normal" aplica
 * la consolidación de `findMergeableLineIndex`; "newLine" la omite solo en la siguiente
 * incorporación exitosa (estado de UI, nunca persistido). */
export type SalesLineAddMode = "normal" | "newLine";

/**
 * Único punto de la condición conservadora de fusión "reescanear el mismo producto suma
 * cantidad en vez de crear otra línea": el ítem, precio, impuestos, bodega y presentación deben
 * coincidir exactamente, y la línea existente no debe tener ya un descuento manual aplicado.
 * Cualquier diferencia (p. ej. el cajero ya negoció precio/descuento distinto, o reescaneó el
 * barcode de una presentación distinta — SALES-PRESENTATIONS-03) no fusiona — crea una línea
 * separada para no perder esa intención. Devuelve -1 si no hay ninguna línea fusionable.
 */
export function findMergeableLineIndex<T extends MergeCandidateLine & { discountPct?: number | null }>(
  lines: T[],
  candidate: MergeCandidateLine,
): number {
  return lines.findIndex(
    (l) =>
      l.itemId === candidate.itemId &&
      l.unitPrice === candidate.unitPrice &&
      (l.discountPct ?? 0) === 0 &&
      l.vatCode === candidate.vatCode &&
      normalizeOptionalCode(l.iceCode ?? null) ===
        normalizeOptionalCode(candidate.iceCode ?? null) &&
      (l.warehouseId ?? null) === (candidate.warehouseId ?? null) &&
      (l.packagingLevelId ?? null) === (candidate.packagingLevelId ?? null),
  );
}

export type TaxBreakdownEntry = {
  label: string;
  rate: number;
  base: number;
  tax: number;
};

/** Único punto de formato de la etiqueta de IVA por tasa ("IVA 0%" / "IVA 15%") — usado por el
 * resumen de impuestos, el detalle de factura en modo solo-lectura y el badge por línea, para
 * no repetir la misma regla de formato en tres lugares. */
export function formatVatLabel(rate: number): string {
  return rate === 0 ? "IVA 0%" : `IVA ${rate}%`;
}
