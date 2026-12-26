import type { ItemPackagingLevelDto } from "../../../../types/items";
import { compareDecimal, type DecimalText } from "../../../../lib/sanitizers";

/**
 * INVENTORY-ADJUSTMENTS-03 — presentación de una línea de ajuste (presentación elegida y su unidad).
 * ADR-053 §21: la cantidad en unidad base NO se calcula aquí: la entrega el servidor
 * (`POST /inventory/stock/adjustments/lines/preview`, autoridad única `BaseUnitQuantity`).
 */

/** Factor de conversión de la presentación seleccionada; 1 cuando no hay presentación. */
export function resolveConversionFactor(
  packagingLevels: ItemPackagingLevelDto[],
  packagingLevelId: string | null,
): number {
  if (!packagingLevelId) return 1;
  const level = packagingLevels.find((p) => p.id === packagingLevelId);
  const factor = level?.baseQuantity ?? 1;
  return factor > 0 ? factor : 1;
}

/** Código de UOM en el que se teclea la cantidad (presentación o unidad base). */
export function resolveLineUomCode(
  packagingLevels: ItemPackagingLevelDto[],
  packagingLevelId: string | null,
  baseUomCode: string,
): string {
  if (!packagingLevelId) return baseUomCode;
  return (
    packagingLevels.find((p) => p.id === packagingLevelId)?.uomCode ?? baseUomCode
  );
}

/**
 * Solo aviso visual (no bloqueante): el backend valida stock real al Ejecutar. Compara la cantidad
 * base exacta calculada por el servidor con un saldo exacto ya entregado por el backend (existencia
 * física o disponible); false si alguno aún no se conoce. No recalcula el saldo.
 */
export function exceedsKnownBalance(
  quantityInBaseUom: DecimalText | null,
  balance: DecimalText | null,
): boolean {
  if (quantityInBaseUom === null || balance === null) return false;
  return compareDecimal(quantityInBaseUom, balance) > 0;
}
