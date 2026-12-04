import { useMemo, type ReactNode } from "react";
import { useZHLocale } from "./ZHLocaleProvider";
import Decimal from "decimal.js";
import { formatDecimalDisplay, formatDecimalRangeDisplay, type DecimalText } from "../../lib/sanitizers";

/**
 * ZH-DESIGN-SYSTEM-PRECISION-02A — piezas INTERNAS compartidas por `ZHMoneyValue` y
 * `ZHNumberValue` (no usar directamente desde módulos): un solo renderer de markup/estado vacío.
 * El camino semántica → decimales vive en `SemanticDecimals`; el formato es `formatDecimalDisplay`.
 */

export type ZHNumericEmphasis = "default" | "muted" | "strong" | "total" | "grand";
export type ZHNumericAlign = "start" | "end";

type NumericDisplayProps = {
  /** Bloque BEM del componente público (`zh-money-value` / `zh-number-value`). */
  block: string;
  /** Número, o texto decimal exacto (ADR-053 §20) que se formatea sin pasar por binario. */
  value: number | DecimalText | null | undefined;
  decimals: number;
  /** ADR-053 §20 — semántica exacta: `decimals` es un máximo y este, el mínimo presentado. */
  minimumDecimals?: number;
  locale?: string;
  emphasis: ZHNumericEmphasis;
  align: ZHNumericAlign;
  className?: string;
  /** Nodos antes/después del importe (símbolo, prefijo, sufijo), ya con su clase BEM. */
  before?: ReactNode;
  after?: ReactNode;
};

/** Renderer único: clases, "—" para null/undefined (cero NO es vacío) y el importe formateado. */
export function NumericDisplay({
  block,
  value,
  decimals,
  minimumDecimals,
  locale,
  emphasis,
  align,
  className,
  before,
  after,
}: NumericDisplayProps) {
  const contextLocale = useZHLocale();
  const effectiveLocale = locale ?? contextLocale;
  const isEmpty = value === null || value === undefined;

  const formatted = useMemo(
    () =>
      isEmpty
        ? null
        : minimumDecimals !== undefined && minimumDecimals < decimals
          ? formatDecimalRangeDisplay(value, minimumDecimals, decimals, effectiveLocale)
          : formatDecimalDisplay(value, decimals, effectiveLocale),
    [isEmpty, value, decimals, minimumDecimals, effectiveLocale],
  );

  // Modificadores de signo solo de presentación (ZH-DS-ERP-PATTERNS-01): se derivan del valor
  // crudo, no del texto formateado; no alteran valor, formato ni decimales.
  const sign = isEmpty ? 0 : new Decimal(value).comparedTo(0);
  const signClass = isEmpty ? "" : sign < 0 ? `${block}--negative` : sign === 0 ? `${block}--zero` : "";

  const cls = [
    block,
    `${block}--${emphasis}`,
    `${block}--${align}`,
    isEmpty ? `${block}--empty` : "",
    signClass,
    className,
  ]
    .filter(Boolean)
    .join(" ");

  if (isEmpty) return <span className={cls}>—</span>;

  return (
    <span className={cls}>
      {before}
      <span className={`${block}__amount`}>{formatted}</span>
      {after}
    </span>
  );
}
