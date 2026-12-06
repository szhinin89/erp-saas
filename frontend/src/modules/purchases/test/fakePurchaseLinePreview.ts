import type {
  PurchaseLinePreviewDto,
  PurchaseLinePreviewInput,
  PurchaseLinePreviewResultDto,
} from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { purchaseLinePreviewFingerprint } from "../utils/purchaseLinePreview";

/**
 * Doble de pruebas de la vista previa del servidor (ADR-053 §21, `POST /purchases/lines/preview`) para
 * componentes y utilidades que solo muestran o evalúan su resultado. No es una regla de producción: en
 * producción convierte y calcula exclusivamente el servidor.
 */
export function fakePurchaseLinePreview(
  line: PurchaseLineFormValues,
  overrides: Partial<PurchaseLinePreviewDto> = {},
): PurchaseLinePreviewDto {
  const level = line.context?.packagingLevels?.find((p) => p.id === line.packagingLevelId);
  const factor = level?.baseQuantity ?? line.conversionFactor ?? 1;
  const quantity = line.quantity ?? 0;
  const baseQuantity = line.quantityInBaseUom !== undefined ? Number(line.quantityInBaseUom) : quantity * factor;
  const gross = line.xmlAllocation?.subtotal ?? quantity * (line.unitPrice ?? 0);
  const discount = line.xmlAllocation?.discount ?? gross * ((line.discountPct ?? 0) / 100);
  // Como el dominio (OperationalCostBaseOf): base de costo a centavos antes de dividir.
  const costBase = Math.round((gross - discount) * 100) / 100;
  const cost =
    baseQuantity > 0
      ? (costBase + (line.freightAllocated ?? 0) + (line.otherCostsAllocated ?? 0)) / baseQuantity
      : 0;
  const originFactor = line.xmlOriginFactor ?? factor;
  const hasOrigin = !!line.purchaseReceptionLineId || !!line.xmlSupplierCode;
  const presentationQuantity = baseQuantity / factor;
  return {
    key: String(line._key),
    packagingLevelId: line.packagingLevelId ?? null,
    conversionFactor: factor,
    quantity: String(quantity),
    unitPrice: String(line.unitPrice ?? 0),
    quantityInBaseUom: String(baseQuantity),
    baseUnitPrice: line.baseUnitPrice ?? null,
    baseUnitPriceDivisor: line.baseUnitPriceDivisor ?? null,
    xmlOriginPackagingLevelId: line.xmlOriginPackagingLevelId ?? null,
    xmlOriginFactor: line.xmlOriginFactor ?? null,
    baseUnitCost: String(Math.round(cost * 1e6) / 1e6),
    // ADR-054 — sin impuestos no recuperables en el doble: inventariable = costo de compra.
    inventoriableUnitCost: String(Math.round(cost * 1e6) / 1e6),
    presentationQuantity: String(presentationQuantity),
    presentationQuantityIsExact: Math.abs(Math.round(presentationQuantity * 1e4) / 1e4 - presentationQuantity) < 1e-9,
    presentationUnitCost: String(Math.round(cost * factor * 1e6) / 1e6),
    originBaseQuantity:
      hasOrigin && typeof line.xmlQuantity === "number" ? String(line.xmlQuantity * originFactor) : null,
    editedFromOrigin: false,
    persistence: {
      mode: hasOrigin ? "document" : "presentation",
      quantity: String(quantity),
      unitPrice: String(line.unitPrice ?? 0),
      packagingLevelId: line.packagingLevelId ?? null,
    },
    ...overrides,
  };
}

/** La línea con su vista previa del servidor ya vigente. */
export function withFakePreview(
  line: PurchaseLineFormValues,
  overrides: Partial<PurchaseLinePreviewDto> = {},
): PurchaseLineFormValues {
  return {
    ...line,
    _preview: fakePurchaseLinePreview(line, overrides),
    _previewFor: purchaseLinePreviewFingerprint(line),
  };
}

/**
 * Doble de `purchaseService.previewLines` (ADR-053 §21): calcula cada entrada como lo haría el servidor
 * para los casos simples de las pruebas (sin acción; cantidad base = cantidad × factor del contexto si no
 * viene informada). Las acciones devuelven el estado sin cambios salvo la presentación elegida.
 */
export async function fakePreviewLines(
  inputs: PurchaseLinePreviewInput[],
  factorOf: (packagingLevelId: string | null) => number = () => 1,
): Promise<PurchaseLinePreviewResultDto[]> {
  return inputs.map((input) => {
    const packagingLevelId =
      input.operation?.kind === "ChangePackaging" ? input.operation.packagingLevelId : input.packagingLevelId;
    const factor = factorOf(packagingLevelId);
    const baseQuantity =
      input.operation?.kind === "RegisteredQuantity"
        ? input.operation.value
        : input.quantityInBaseUom !== null
          ? Number(input.quantityInBaseUom)
          : input.quantity * factor;
    const gross = input.allocatedSubtotal ?? input.quantity * input.unitPrice;
    const discount = input.allocatedDiscount ?? (gross * input.discountPct) / 100;
    const costBase = Math.round((gross - discount) * 100) / 100;
    const cost = baseQuantity > 0 ? (costBase + input.freightAllocated + input.otherCostsAllocated) / baseQuantity : 0;
    return {
      key: input.key,
      error: null,
      line: {
        key: input.key,
        packagingLevelId,
        conversionFactor: factor,
        quantity: String(input.quantity),
        unitPrice: String(input.unitPrice),
        quantityInBaseUom: String(baseQuantity),
        baseUnitPrice: input.baseUnitPrice,
        baseUnitPriceDivisor: input.baseUnitPriceDivisor,
        xmlOriginPackagingLevelId: input.xmlOriginPackagingLevelId,
        xmlOriginFactor: input.xmlOriginFactor,
        baseUnitCost: String(Math.round(cost * 1e6) / 1e6),
        inventoriableUnitCost: String(Math.round(cost * 1e6) / 1e6),
        presentationQuantity: String(baseQuantity / factor),
        presentationQuantityIsExact: true,
        presentationUnitCost: String(Math.round(cost * factor * 1e6) / 1e6),
        originBaseQuantity:
          input.hasSupplierOrigin && input.xmlQuantity !== null
            ? String(input.xmlQuantity * (input.xmlOriginFactor ?? factor))
            : null,
        editedFromOrigin: false,
        persistence: {
          mode: input.hasSupplierOrigin ? "document" : "presentation",
          quantity: String(input.quantity),
          unitPrice: String(input.unitPrice),
          packagingLevelId,
        },
      },
    };
  });
}
