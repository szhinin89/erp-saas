import { compareDecimal, type DecimalText } from "../../../lib/sanitizers";

/**
 * INVENTORY-AVAILABILITY-SSOT-01 — estado visual de una disponibilidad ya entregada por el backend
 * (IInventoryAvailabilityReader). `unknown` = el dato no llegó o no es determinable: nunca se
 * presenta como cero.
 */
export type StockAvailabilityState =
  | "available"
  | "low"
  | "zero"
  | "negative"
  | "notApplicable"
  | "unknown";

/** Clasificación pura del dato recibido; no consulta, no recalcula ni autoriza. */
export function resolveStockAvailabilityState(
  participatesInInventory: boolean,
  available: number | DecimalText | null | undefined,
  lowStockThreshold?: number | DecimalText,
): StockAvailabilityState {
  if (!participatesInInventory) return "notApplicable";
  if (available == null || available === "") return "unknown";
  const sign = compareDecimal(available, 0);
  if (sign < 0) return "negative";
  if (sign === 0) return "zero";
  if (lowStockThreshold != null && compareDecimal(available, lowStockThreshold) <= 0) return "low";
  return "available";
}
