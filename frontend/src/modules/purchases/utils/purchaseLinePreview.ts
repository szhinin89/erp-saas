import type {
  PurchaseLinePreviewDto,
  PurchaseLinePreviewInput,
  PurchaseLinePreviewOperation,
} from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { resolveLineTaxes } from "./purchaseCalc";

/**
 * ADR-053 §21 — proyección única de una línea del formulario de compra al contrato de vista previa
 * del servidor (`POST /purchases/lines/preview`). El servidor convierte con `BaseUnitQuantity`, calcula
 * el costo a registrar con las fórmulas de la línea y decide cómo se guarda; el cliente no convierte.
 */
export function toPurchaseLinePreviewInput(
  line: PurchaseLineFormValues,
  operation?: PurchaseLinePreviewOperation,
): PurchaseLinePreviewInput {
  // ADR-054 — origen fiscal de la línea para su costo inventariable (lo resuelve y valida el servidor
  // como el guardado): código ICE manual, línea del XML de Recepción o importes asignados del desglose.
  const allocatedTaxes = line.xmlAllocation ? resolveLineTaxes(line) : null;
  return {
    key: String(line._key),
    itemId: line.itemId ?? null,
    packagingLevelId: line.packagingLevelId ?? null,
    quantity: line.quantity ?? 0,
    unitPrice: line.unitPrice ?? 0,
    quantityInBaseUom: line.quantityInBaseUom ?? null,
    baseUnitPrice: line.baseUnitPrice ?? null,
    baseUnitPriceDivisor: line.baseUnitPriceDivisor ?? null,
    discountPct: line.discountPct ?? 0,
    allocatedSubtotal: line.xmlAllocation?.subtotal ?? null,
    allocatedDiscount: line.xmlAllocation?.discount ?? null,
    freightAllocated: line.freightAllocated ?? 0,
    otherCostsAllocated: line.otherCostsAllocated ?? 0,
    hasSupplierOrigin: !!line.purchaseReceptionLineId || !!line.xmlSupplierCode,
    xmlQuantity: line.xmlQuantity ?? null,
    xmlUnitPrice: line.xmlUnitPrice ?? null,
    xmlOriginPackagingLevelId: line.xmlOriginPackagingLevelId ?? null,
    xmlOriginFactor: line.xmlOriginFactor ?? null,
    iceCode: line.iceCode ?? null,
    purchaseReceptionLineId: line.xmlAllocation ? null : (line.purchaseReceptionLineId ?? null),
    allocatedIceAmount: allocatedTaxes?.ice ?? null,
    allocatedIrbpnrAmount: allocatedTaxes?.irbpnr ?? null,
    ...(operation ? { operation } : {}),
  };
}

/** La línea se calcula en el servidor cuando tiene producto. */
export function isPurchaseLinePreviewable(line: PurchaseLineFormValues): boolean {
  return !!line.itemId && !line._historical;
}

/** Huella de la entrada de la línea: identifica para qué estado vale una vista previa. */
export function purchaseLinePreviewFingerprint(line: PurchaseLineFormValues): string {
  return JSON.stringify(toPurchaseLinePreviewInput(line));
}

/** Vista previa vigente de la línea (null mientras no exista o si la línea cambió desde entonces). */
export function currentLinePreview(line: PurchaseLineFormValues): PurchaseLinePreviewDto | null {
  return !line._historical && line._preview && line._previewFor === purchaseLinePreviewFingerprint(line)
    ? line._preview
    : null;
}

/**
 * Estado de la línea que resulta de una acción calculada por el servidor, con su vista previa ya
 * vigente. La unidad de la presentación sale del contexto del ítem (dato del catálogo, no un cálculo).
 */
export function applyPurchaseLinePreview(
  line: PurchaseLineFormValues,
  preview: PurchaseLinePreviewDto,
): PurchaseLineFormValues {
  const level = line.context?.packagingLevels?.find((p) => p.id === preview.packagingLevelId);
  const next: PurchaseLineFormValues = {
    ...line,
    packagingLevelId: preview.packagingLevelId ?? undefined,
    uomCode: level?.uomCode ?? line.context?.baseUomCode ?? line.baseUomCode ?? line.uomCode,
    conversionFactor: preview.conversionFactor,
    quantity: Number(preview.quantity),
    unitPrice: Number(preview.unitPrice),
    quantityInBaseUom: preview.quantityInBaseUom,
    baseUnitPrice: preview.baseUnitPrice ?? undefined,
    baseUnitPriceDivisor: preview.baseUnitPriceDivisor ?? undefined,
    xmlOriginFactor: preview.xmlOriginFactor ?? undefined,
    xmlOriginPackagingLevelId: preview.xmlOriginPackagingLevelId ?? undefined,
  };
  return { ...next, _preview: preview, _previewFor: purchaseLinePreviewFingerprint(next) };
}
