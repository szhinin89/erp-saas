import { Badge, type BadgeVariant } from "../../../components/PageShell";
import { ZHNumberValue } from "../../../components/zh/ZHNumberValue";
import type { DecimalText } from "../../../lib/sanitizers";
import { resolveStockAvailabilityState, type StockAvailabilityState } from "./stockAvailabilityState";

const STATE_BADGE: Partial<Record<StockAvailabilityState, { label: string; variant: BadgeVariant }>> = {
  available: { label: "Disponible", variant: "green" },
  low: { label: "Stock bajo", variant: "orange" },
  zero: { label: "Sin stock", variant: "red" },
  negative: { label: "Disponibilidad negativa", variant: "red" },
};

const STATE_TEXT: Partial<Record<StockAvailabilityState, string>> = {
  notApplicable: "No aplica inventario",
  unknown: "Stock no determinado",
};

interface ZHStockAvailabilityProps {
  participatesInInventory: boolean;
  /** Disponible exacto en unidad base (texto `ExactDecimal` o número), tal como lo entregó el backend. */
  available: number | DecimalText | null | undefined;
  /** Unidad mostrada junto a la cantidad (p. ej. "UDS"). */
  uomLabel?: string;
  /** Umbral visual opcional de "Stock bajo" (≤ umbral y > 0); presentación del consumidor. */
  lowStockThreshold?: number | DecimalText;
  /** Aviso operativo ya decidido por el consumidor (p. ej. faltante acumulado); reemplaza la insignia
   * del estado. Este componente no lo calcula. */
  alert?: { label: string; variant: BadgeVariant };
  /** Clases del consumidor para integrarse en su layout (el componente no trae CSS propio). */
  classNames?: { quantity?: string; empty?: string; uom?: string };
  /** Insignia en mayúsculas (`Badge upper`), para layouts compactos como el buscador POS. */
  upperBadge?: boolean;
  /** Textos del consumidor por estado (p. ej. i18n), aditivo: sin valor se usa el texto por defecto;
   * `null` en un estado con insignia la oculta. No cambia la clasificación de estados. */
  labels?: Partial<Record<StockAvailabilityState, string | null>>;
}

function stateBadge(
  state: StockAvailabilityState,
  labels: ZHStockAvailabilityProps["labels"],
): { label: string; variant: BadgeVariant } | undefined {
  const badge = STATE_BADGE[state];
  if (!badge) return undefined;
  const label = labels?.[state];
  if (label === null) return undefined;
  return label === undefined ? badge : { ...badge, label };
}

/**
 * ZHStockAvailability — representación reutilizable de disponibilidad de inventario, propiedad de
 * Inventario (consumir vía `inventory/facades/stockAvailabilityDisplayFacade`). Solo presentación:
 * sin HTTP, sin recalcular y sin autorizar operaciones. Precisión: `ZHNumberValue` (`baseQuantity`).
 */
export function ZHStockAvailability({
  participatesInInventory,
  available,
  uomLabel,
  lowStockThreshold,
  alert,
  classNames,
  upperBadge,
  labels,
}: ZHStockAvailabilityProps) {
  const state = resolveStockAvailabilityState(participatesInInventory, available, lowStockThreshold);
  const text = STATE_TEXT[state] == null ? undefined : (labels?.[state] ?? STATE_TEXT[state]);
  if (text != null) {
    return (
      <span
        className={[classNames?.quantity, classNames?.empty].filter(Boolean).join(" ") || undefined}
        data-stock-state={state}
      >
        {text}
      </span>
    );
  }
  const badge = alert ?? stateBadge(state, labels);
  return (
    <>
      <span className={classNames?.quantity} data-stock-state={state}>
        <ZHNumberValue precision="baseQuantity" value={available} align="start" />
        {uomLabel && <span className={classNames?.uom}> {uomLabel}</span>}
      </span>
      {badge && <Badge label={badge.label} variant={badge.variant} upper={upperBadge} size="md" />}
    </>
  );
}
