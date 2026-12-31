import { calcPriceForMargin } from "../../../lib/margin";
import { ITEM_DESCRIPTION_MAX_LENGTH, ITEM_NAME_MAX_LENGTH } from "../../../lib/itemLimits";
import { salePriceFromQuote, type SalePriceBreakdown } from "../../../lib/salePrice";
import type { SaleUnitPriceQuoteDto, SaleUnitPriceQuoteLine } from "../../items/facades/itemLookupFacade";
import { roundToDecimals } from "../../../lib/sanitizers";
import type {
  ItemMatchStatus,
  ResolveReceptionLinesRequest,
  ResolveReceptionRowError,
  ResolvedReceptionLine,
} from "../api/purchaseReceptionService";
import { buildPurchaseItemLabel } from "./purchaseItemProfile";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import {
  pendingProductsFormSchema,
  normalizePendingBarcode,
  type PendingProductMode,
  type PendingProductRow,
} from "../schemas/pendingProductsSchema";
import type { PurchaseLineReadiness } from "./purchaseLineReadiness";

/**
 * COMPRAS-METODO-ZH-01B — lógica pura (sin React) de la resolución masiva de productos pendientes.
 * La fuente de cada fila es el snapshot XML ya cargado en la línea de compra: nunca se reescribe la
 * descripción del proveedor; el nombre ERP es un campo aparte, editable.
 */
export interface PendingProductSource {
  rowId: string;
  lineKey: number;
  supplierCode: string;
  supplierAuxCode: string;
  xmlDescription: string;
  quantity: number;
  unitPrice: number;
  discountPct: number;
  vatCode: string;
  iceCode: string;
  matchStatus: ItemMatchStatus | undefined;
}

/** Líneas XML (con origen de recepción) todavía sin producto vinculado. */
export function selectPendingProductSources(
  lines: PurchaseLineFormValues[],
): PendingProductSource[] {
  return lines
    .filter((l) => !!l.purchaseReceptionLineId && !l.itemId)
    .map((l) => ({
      rowId: l.purchaseReceptionLineId as string,
      lineKey: l._key,
      supplierCode: l.xmlSupplierCode ?? "",
      supplierAuxCode: l.xmlSupplierAuxCode ?? "",
      xmlDescription: l.xmlDescription ?? l.description,
      quantity: l.xmlQuantity ?? l.quantity,
      unitPrice: l.xmlUnitPrice ?? l.unitPrice,
      discountPct: l.xmlDiscount != null && (l.xmlQuantity ?? l.quantity) * (l.xmlUnitPrice ?? l.unitPrice) > 0
        ? l.xmlDiscount / ((l.xmlQuantity ?? l.quantity) * (l.xmlUnitPrice ?? l.unitPrice)) * 100
        : l.discountPct ?? 0,
      vatCode: l.vatCode ?? "",
      iceCode: l.iceCode ?? "",
      matchStatus: l.itemMatchStatus,
    }));
}

const SKU_INVALID = /[^A-Za-z0-9\-_.]+/g;

/**
 * SKU sugerido para el producto nuevo — misma regla que ya aplica la creación de Items desde una
 * compra (ItemEditorModal: código del proveedor, en mayúsculas), solo con caracteres válidos para SKU,
 * máx. 50. FASE 5: nunca desde el código auxiliar del XML (no es un código interno del ERP); sin
 * código del proveedor queda vacío y el usuario lo ingresa.
 */
export function suggestSku(supplierCode: string): string {
  return supplierCode
    .trim()
    .replace(SKU_INVALID, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 50)
    .toUpperCase();
}

/**
 * Código de barras real (GTIN-8/12/13/14 con dígito verificador válido). Un código del proveedor
 * que no lo es sirve solo para el matching: nunca se precarga como código de barras.
 */
export function isRealBarcode(code: string): boolean {
  const value = normalizePendingBarcode(code);
  if (!/^(\d{8}|\d{12,14})$/.test(value)) return false;
  const digits = [...value].map(Number);
  const check = digits.pop() as number;
  // Pesos 3,1,3… desde el dígito más cercano al verificador.
  const sum = digits.reduceRight(
    (acc, digit, i) => acc + digit * ((digits.length - 1 - i) % 2 === 0 ? 3 : 1),
    0,
  );
  return (10 - (sum % 10)) % 10 === check;
}

/** Tipo sugerido por forma (EAN-13/EAN-8) — solo si existe en el catálogo; nunca "Interno" implícito. */
export function suggestBarcodeType(code: string, availableTypes: string[]): string {
  const available = new Set(availableTypes);
  const candidate = /^\d{13}$/.test(code) ? "EAN13" : /^\d{8}$/.test(code) ? "EAN8" : "";
  return available.has(candidate) ? candidate : "";
}

/** Presentación de la unidad base (factor 1): su código de barras va al Item y requiere tipo. */
export function isBasePresentation(row: Pick<PendingProductRow, "presentationFactor">): boolean {
  return row.presentationFactor == null || row.presentationFactor === 1;
}

/** The server generates an Internal code when the unit has no barcode. */
export function needsProvisionalUnitBarcode(
  rows: PendingProductRow[],
  rowId: string,
): boolean {
  const itemRows = rows.filter((r) => r.selected &&
    ((r.mode === "create" && r.rowId === rowId) ||
      (r.mode === "presentation" && r.parentRowId === rowId)));
  return itemRows.length > 0 && !itemRows.some((r) =>
    isBasePresentation(r) && normalizePendingBarcode(r.barcode));
}

/**
 * Código de barras propuesto para la unidad base (FASE 5):
 * - código auxiliar del XML si es un GTIN válido;
 * - si no, el código principal del proveedor SOLO si es un código de barras real (GTIN) — el
 *   código del proveedor se conserva como código del proveedor (ItemSupplierCode), no como barcode;
 * - si no, vacío (el backend aplica su regla de código Interno provisional).
 */
export function proposedUnitBarcode(source: PendingProductSource): string {
  const auxCode = normalizePendingBarcode(source.supplierAuxCode);
  if (isRealBarcode(auxCode)) return auxCode;
  const supplierCode = source.supplierCode.trim();
  return isRealBarcode(supplierCode) ? supplierCode : "";
}

/** Precarga de una fila: todo lo que el XML ya sabe, nada inventado. */
export function buildInitialRow(
  source: PendingProductSource,
  barcodeTypes: string[],
): PendingProductRow {
  const barcode = proposedUnitBarcode(source);
  return {
    rowId: source.rowId,
    selected: true,
    mode: "create",
    sku: suggestSku(source.supplierCode),
    shortName: source.xmlDescription.trim().slice(0, ITEM_NAME_MAX_LENGTH),
    description: source.xmlDescription.trim().slice(0, ITEM_DESCRIPTION_MAX_LENGTH),
    itemTypeId: "",
    brandId: "",
    categoryNodeId: "",
    defaultUomCode: "",
    barcode,
    // Tipo sugerido solo para un GTIN real; cualquier otro código lo tipifica el usuario.
    barcodeType: isRealBarcode(barcode) ? suggestBarcodeType(barcode, barcodeTypes) : "",
    saleVatCode: source.vatCode,
    // IVA compra/ICE: datos del XML (solo lectura), no decisión del Item.
    purchaseVatCode: source.vatCode,
    exciseTaxCode: source.iceCode,
    salePriceGross: null,
    presentationFactor: 1,
    presentationName: "",
    presentationUomCode: "",
    linkItemId: "",
    linkItemLabel: "",
    linkPackagingLevelId: "",
    parentRowId: "",
  };
}

/**
 * Campos que se pueden asignar en bloque — mismo SSOT de catálogos que la creación de Items. Solo
 * decisiones válidas para cualquier fila: el tipo de código de barras depende de cada presentación
 * y el IVA compra viene del XML.
 */
export type BulkAssignableField =
  | "mode"
  | "itemTypeId"
  | "brandId"
  | "categoryNodeId"
  | "defaultUomCode"
  | "saleVatCode";

export type BulkAssignment = Partial<Pick<PendingProductRow, BulkAssignableField>>;

/** Aplica solo los valores elegidos a las filas seleccionadas; cada fila sigue siendo editable. */
export function applyBulkAssignment(
  rows: PendingProductRow[],
  assignment: BulkAssignment,
): PendingProductRow[] {
  const chosen = Object.fromEntries(
    Object.entries(assignment).filter(([, value]) => value != null && value !== ""),
  ) as BulkAssignment;
  return rows.map((row) => (row.selected ? { ...row, ...chosen } : row));
}

/** Costo unitario neto (después de descuento) por unidad base de la presentación. */
export function netUnitCost(source: PendingProductSource, factor: number | null): number {
  const perPresentation = source.unitPrice * (1 - (source.discountPct ?? 0) / 100);
  return factor && factor > 0 ? perPresentation / factor : perPresentation;
}

/**
 * Contexto de precio de venta: tarifa de IVA por código (solo para la etiqueta del campo), precisión
 * de precios de la empresa y cotizaciones oficiales vigentes por fila (ADR-053). Los importes con
 * impuestos los calcula el servidor; `quotes` es null mientras no hay un resultado vigente.
 */
export interface SalePricing {
  vatPercentByCode: ReadonlyMap<string, number>;
  priceDecimals: number;
  quotes: ReadonlyMap<string, SaleUnitPriceQuoteDto> | null;
  /**
   * Códigos ICE operables en la venta de un producto, según el indicador oficial del catálogo
   * (`saleOperationalError` nulo); null mientras el catálogo no está disponible. El ICE del XML que no
   * lo es (p. ej. específico por cigarrillo) sigue en la compra con su importe, pero no se configura
   * como impuesto de venta del producto nuevo.
   */
  saleIceCodes: ReadonlySet<string> | null;
}

/** Fila que necesita precio de venta: seleccionada, crea producto y tiene IVA de venta. */
function needsSalePrice(row: PendingProductRow): boolean {
  return row.selected && row.mode === "create" && !!row.saleVatCode;
}

/** Configuración tributaria de venta con la que se creará el producto (IVA e ICE operable de la fila, ADR-032). */
function saleTaxes(row: PendingProductRow, saleIceCodes: ReadonlySet<string> | null) {
  const ice = optional(row.exciseTaxCode);
  return { vatCode: row.saleVatCode, iceCode: ice && saleIceCodes?.has(ice) ? ice : null, irbpnrCode: null };
}

/**
 * Líneas de cotización del PVP final ingresado en cada fila que crea producto: el servidor deriva el
 * precio sin impuestos persistible y el PVP oficial con la misma configuración tributaria con la que
 * se creará el producto (IVA de venta e ICE de la fila; ADR-053 §18).
 */
export function salePriceQuoteLines(
  rows: PendingProductRow[],
  saleIceCodes: ReadonlySet<string> | null,
): { rowId: string; line: SaleUnitPriceQuoteLine }[] {
  return rows
    .filter((row) => needsSalePrice(row) && row.salePriceGross != null && row.salePriceGross > 0)
    .map((row) => ({
      rowId: row.rowId,
      line: { ...saleTaxes(row, saleIceCodes), unitPrice: null, targetTotal: row.salePriceGross },
    }));
}

/**
 * Desglose del PVP final de la fila desde su cotización oficial: sin impuestos persistible, PVP
 * efectivo y utilidad/margen/recargo contra el costo neto por unidad base del XML.
 */
export function rowSalePrice(
  row: PendingProductRow,
  source: PendingProductSource | undefined,
  pricing: SalePricing,
): SalePriceBreakdown | null {
  const quote = pricing.quotes?.get(row.rowId);
  if (!quote || row.salePriceGross == null) return null;
  return salePriceFromQuote(quote, source ? netUnitCost(source, row.presentationFactor) : null);
}

/**
 * PVP final sugerido por margen sobre PRECIO (fórmula comercial única de `lib/margin`): el margen da
 * el precio sin impuestos (en la precisión de precios) y el PVP final lo calcula el servidor. Solo
 * filas seleccionadas que crean producto y tienen IVA de venta; las demás no cambian.
 */
export async function applyMarginToSelected(
  rows: PendingProductRow[],
  sources: ReadonlyMap<string, PendingProductSource>,
  marginPct: number,
  pricing: SalePricing,
  quote: (lines: SaleUnitPriceQuoteLine[]) => Promise<SaleUnitPriceQuoteDto[]>,
): Promise<PendingProductRow[]> {
  const priced = rows.flatMap((row) => {
    const source = sources.get(row.rowId);
    if (!needsSalePrice(row) || !source) return [];
    const net = calcPriceForMargin(netUnitCost(source, row.presentationFactor), marginPct);
    return net == null ? [] : [{ rowId: row.rowId, taxes: saleTaxes(row, pricing.saleIceCodes), net: roundToDecimals(net, pricing.priceDecimals) }];
  });
  if (priced.length === 0) return rows;
  const quotes = await quote(
    priced.map((p) => ({ ...p.taxes, unitPrice: p.net, targetTotal: null })),
  );
  const totalByRow = new Map(priced.map((p, i) => [p.rowId, quotes[i].total]));
  return rows.map((row) =>
    totalByRow.has(row.rowId) ? { ...row, salePriceGross: totalByRow.get(row.rowId)! } : row,
  );
}

/** Fila seleccionada que crea producto sin precio sin IVA persistible (> 0 con la precisión de la empresa). */
export function lacksNetSalePrice(row: PendingProductRow, pricing: SalePricing): boolean {
  if (!row.selected || row.mode !== "create") return false;
  return !((rowSalePrice(row, undefined, pricing)?.net ?? 0) > 0);
}

export interface PendingRowIssue {
  field: string;
  message: string;
}

/**
 * Datos por completar de cada fila seleccionada, derivados de las mismas validaciones del envío
 * (schema del formulario + precio sin IVA); no es una regla alternativa. Clave = rowId.
 */
export function pendingRowIssues(
  rows: PendingProductRow[],
  pricing: SalePricing,
  noNetPriceMessage: string,
): Map<string, PendingRowIssue[]> {
  const issues = new Map<string, PendingRowIssue[]>();
  const add = (rowId: string, issue: PendingRowIssue) => {
    const current = issues.get(rowId) ?? [];
    if (!current.some((i) => i.field === issue.field && i.message === issue.message))
      issues.set(rowId, [...current, issue]);
  };
  const parsed = pendingProductsFormSchema.safeParse({ rows });
  if (!parsed.success)
    for (const issue of parsed.error.issues) {
      const [root, index, field] = issue.path;
      const row = root === "rows" && typeof index === "number" ? rows[index] : undefined;
      if (row) add(row.rowId, { field: String(field ?? ""), message: issue.message });
    }
  // Sin cotización vigente (calculando) el precio aún no se conoce: no es un dato faltante.
  rows.forEach((row) => {
    if (pricing.quotes && lacksNetSalePrice(row, pricing) &&!issues.get(row.rowId)?.some((i) => i.field === "salePriceGross"))
      add(row.rowId, { field: "salePriceGross", message: noNetPriceMessage });
  });
  return issues;
}

const optional = (value: string) => (value.trim() ? value.trim() : null);

/** Contrato del backend: productos nuevos (clave = fila que lo crea) + resolución de cada línea. */
export function buildResolveRequest(
  rows: PendingProductRow[],
  pricing: SalePricing,
): ResolveReceptionLinesRequest {
  const selected = rows.filter((r) => r.selected);
  const presentation = (r: PendingProductRow) => {
    const barcode = normalizePendingBarcode(r.barcode) || null;
    return {
      presentationFactor: r.presentationFactor ?? 1,
      presentationName: r.presentationFactor === 1 ? null : optional(r.presentationName),
      presentationUomCode: r.presentationFactor === 1 ? null : optional(r.presentationUomCode),
      barcode,
      barcodeType: barcode && isBasePresentation(r) ? optional(r.barcodeType) : null,
    };
  };
  return {
    newItems: selected
      .filter((r) => r.mode === "create")
      .map((r) => ({
        key: r.rowId,
        sku: r.sku.trim(),
        shortName: r.shortName.trim(),
        description: r.description.trim(),
        itemTypeId: r.itemTypeId,
        categoryNodeId: r.categoryNodeId,
        brandId: r.brandId,
        defaultUomCode: r.defaultUomCode,
        saleVatCode: optional(r.saleVatCode),
        purchaseVatCode: optional(r.purchaseVatCode),
        exciseTaxCode: saleTaxes(r, pricing.saleIceCodes).iceCode,
        // BaseSalePrice SIEMPRE sin IVA, por unidad base, desde el PVP final ingresado.
        baseSalePrice: rowSalePrice(r, undefined, pricing)?.net ?? 0,
      })),
    lines: selected.map((r) => {
      switch (r.mode as PendingProductMode) {
        case "link":
          return {
            purchaseReceptionLineId: r.rowId,
            itemId: r.linkItemId,
            packagingLevelId: optional(r.linkPackagingLevelId),
          };
        case "presentation":
          return { purchaseReceptionLineId: r.rowId, newItemKey: r.parentRowId, ...presentation(r) };
        default:
          return { purchaseReceptionLineId: r.rowId, newItemKey: r.rowId, ...presentation(r) };
      }
    }),
  };
}

/** Errores del lote agrupados por fila (una fila = una línea XML = clave del producto que crea). */
export function groupRowErrors(errors: ResolveReceptionRowError[]): {
  byRow: Map<string, string[]>;
  general: string[];
} {
  const byRow = new Map<string, string[]>();
  const general: string[] = [];
  for (const e of errors) {
    const rowId = e.purchaseReceptionLineId ?? e.newItemKey;
    if (!rowId) {
      general.push(e.message);
      continue;
    }
    byRow.set(rowId, [...(byRow.get(rowId) ?? []), e.message]);
  }
  return { byRow, general };
}

export interface XmlLinesSummary {
  total: number;
  resolved: number;
  pending: number;
  warnings: number;
}

/**
 * Resumen orientado a excepciones de las líneas XML, derivado del readiness ya calculado por línea
 * (sin reglas nuevas): pendiente = sin producto; advertencia = con producto pero no lista.
 */
export function summarizeXmlLines(
  lines: PurchaseLineFormValues[],
  readinessByKey: Readonly<Record<number, PurchaseLineReadiness | undefined>>,
): XmlLinesSummary {
  const xml = lines.filter((l) => !!l.purchaseReceptionLineId);
  let pending = 0;
  let warnings = 0;
  for (const line of xml) {
    const status = readinessByKey[line._key]?.status;
    if (!line.itemId || status === "MISSING_ITEM") pending++;
    else if ((status && status !== "READY") || readinessByKey[line._key]?.warning) warnings++;
  }
  return { total: xml.length, resolved: xml.length - pending - warnings, pending, warnings };
}

/**
 * Aplica al formulario de compra el estado final de líneas XML resueltas o corregidas por el
 * backend (producto, presentación, conversión a unidad base). Si el producto cambió, descarta el
 * contexto del producto anterior para que se vuelva a cargar. Las demás líneas no cambian.
 */
export function applyResolvedReceptionLines(
  lines: PurchaseLineFormValues[],
  resolvedLines: ResolvedReceptionLine[],
): PurchaseLineFormValues[] {
  const resolved = new Map(resolvedLines.map((r) => [r.purchaseReceptionLineId, r]));
  return lines.map((l) => {
    const r = l.purchaseReceptionLineId ? resolved.get(l.purchaseReceptionLineId) : undefined;
    if (!r) return l;
    return {
      ...l,
      itemId: r.itemId,
      itemMatchStatus: r.matchStatus,
      description: buildPurchaseItemLabel({ sku: r.itemSku, name: r.itemName }),
      packagingLevelId: r.packagingLevelId,
      uomCode: r.uomCode,
      baseUomCode: r.baseUomCode,
      conversionFactor: r.conversionFactor,
      // ADR-053 §21 — la cantidad base la deriva el servidor (cantidad × factor exacto).
      quantityInBaseUom: undefined,
      // FASE 5 PURCHASE-UX — la línea sigue en la unidad del documento del proveedor (quantity sin
      // cambiar): la presentación resuelta ES la que interpreta ese documento. Sin esto el origen
      // quedaba con el de la carga (p. ej. factor 1) y "50 SIXPACK × $6 = 300 u × $1" se veía como
      // diferencia con el proveedor.
      xmlOriginPackagingLevelId: r.packagingLevelId ?? undefined,
      xmlOriginFactor: r.conversionFactor,
      baseUnitPrice: undefined,
      context: l.itemId === r.itemId ? l.context : undefined,
      _readinessIssue: undefined,
    };
  });
}
