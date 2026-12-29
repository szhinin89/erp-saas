import type { PurchaseItemContextDto } from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";

/**
 * INVENTORY-AVAILABILITY-SSOT-05 — vigencia del contexto comercial de una línea de compra
 * (`GET /purchases/items/context`). El contexto mezcla datos del ítem (presentaciones, IVA,
 * participación en inventario, PVP) con lecturas de la bodega consultada (existencias, reserva,
 * disponible, costo promedio y último costo). Estas reglas puras deciden qué se conserva cuando la
 * consulta empieza, termina, falla o deja de corresponder a la línea; el hook solo descarta las
 * respuestas que ya no son la solicitud vigente (token por línea).
 *
 * `_contextStale` (runtime, nunca en el payload) marca que las lecturas de bodega del contexto no
 * corresponden a la identidad vigente de la línea: la presentación no las muestra. Los datos del
 * ítem se conservan mientras el producto no cambie (presentaciones, IVA, PURCHASES-HARDENING-P0 B8).
 */

/** Bodega efectiva de la línea: la propia o, si no tiene, la general del documento. */
export function effectiveLineWarehouse(
  line: Pick<PurchaseLineFormValues, "warehouseId">,
  globalWarehouseId: string | null | undefined,
): string | null {
  return line.warehouseId || globalWarehouseId || null;
}

/** Contexto del mismo producto (los datos del ítem siguen valiendo); de otro producto, nunca. */
function sameItemContext(line: PurchaseLineFormValues, itemId: string | null | undefined) {
  return itemId && line.context?.itemId === itemId ? line.context : undefined;
}

/** Línea al iniciar la consulta: lecturas anteriores ocultas hasta que llegue la respuesta vigente. */
export function startLineContextRequest(
  line: PurchaseLineFormValues,
  itemId: string,
): PurchaseLineFormValues {
  const context = sameItemContext(line, itemId);
  return { ...line, context, _contextLoading: true, _contextStale: context ? true : undefined };
}

/**
 * Línea al terminar la consulta vigente. `ctx` null = error o respuesta que ya no corresponde
 * (producto, bodega efectiva o proveedor cambiaron sin otra consulta): nunca se conservan lecturas
 * de una bodega anterior. B8: sin bodega solo se guarda el contexto de un ítem no inventariable.
 */
export function settleLineContextRequest(
  line: PurchaseLineFormValues,
  ctx: PurchaseItemContextDto | null,
  hasWarehouse: boolean,
): PurchaseLineFormValues {
  if (ctx && (hasWarehouse || !ctx.participatesInInventory))
    return { ...line, context: ctx, _contextLoading: false, _contextStale: undefined };
  return invalidateLineContext(line);
}

/** Lecturas de bodega obsoletas (bodega quitada, error o dependencia cambiada). */
export function invalidateLineContext(line: PurchaseLineFormValues): PurchaseLineFormValues {
  const context = sameItemContext(line, line.itemId);
  return { ...line, context, _contextLoading: false, _contextStale: context ? true : undefined };
}
