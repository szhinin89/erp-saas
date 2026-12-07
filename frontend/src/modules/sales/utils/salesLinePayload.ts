import type { SalesLineInput } from "../api/salesService";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";

/**
 * Única conversión de una línea del formulario de factura a la línea que recibe el backend — la
 * usan el guardado del borrador y el cálculo de la factura en edición (ADR-053), para que ambos
 * reciban exactamente los mismos datos.
 */
export function toSalesLineInput(l: SalesLineFormValues): SalesLineInput {
  return {
    itemId: l.itemId,
    warehouseId: l.warehouseId,
    description: l.description,
    quantity: l.quantity,
    unitPrice: l.unitPrice,
    vatCode: l.vatCode,
    discountPct: l.discountPct ?? 0,
    iceCode: l.iceCode,
    notes: l.notes,
    // SALES-PRESENTATIONS-03: Quantity/UnitPrice siguen siendo la cantidad/precio en la
    // presentación vendida — el backend (SalesLinePackagingResolver) es la única autoridad que
    // resuelve UomCode/ConversionFactor/QuantityInBaseUom a partir de este Id; el frontend nunca
    // envía esos valores calculados como si fueran la fuente de verdad.
    packagingLevelId: l.packagingLevelId ?? null,
  };
}
