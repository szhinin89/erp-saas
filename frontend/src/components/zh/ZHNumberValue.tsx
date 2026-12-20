import type { PrecisionKind } from "../../lib/config/precisionPolicy.config";
import {
  NumericDisplay,
  type ZHNumericAlign,
  type ZHNumericEmphasis,
} from "./ZHNumericDisplay";
import { SemanticDecimals } from "./SemanticDecimals";
import type { DecimalText } from "../../lib/sanitizers";

type ZHNumberValueBaseProps = {
  /** Número, o texto decimal exacto de un contrato `ExactDecimal` (ADR-053 §20/§21). */
  value: number | DecimalText | null | undefined;
  /** Texto antes del valor (p. ej. `"×"`). */
  prefix?: string;
  /** Texto después del valor (p. ej. `"%"`, una unidad). */
  suffix?: string;
  emphasis?: ZHNumericEmphasis;
  /** Default `end`: los números se alinean a la derecha desde el Design System. */
  align?: ZHNumericAlign;
  /** Locale regional solo de representación (separadores/agrupación); nunca decide el redondeo. */
  locale?: string;
  className?: string;
};

/**
 * `precision` (semántica de la PrecisionPolicy) es la ÚNICA forma de decidir la escala
 * (ZH-DESIGN-SYSTEM-PRECISION-06): no existe `decimals` ni default.
 */
export type ZHNumberValueProps = ZHNumberValueBaseProps & { precision: PrecisionKind };

/**
 * ZH-DESIGN-SYSTEM-PRECISION-02A — valor numérico NO monetario de solo lectura (cantidades,
 * porcentajes, factores, costos sin símbolo). Mismo renderer, mismo resolver semántico y mismo
 * motor de formato (`formatDecimalDisplay`) que `ZHMoneyValue`. Solo muestra: no calcula ni
 * modifica el valor.
 */
export function ZHNumberValue({
  value,
  precision,
  prefix,
  suffix,
  emphasis = "default",
  align = "end",
  locale,
  className,
}: ZHNumberValueProps) {
  const render = (resolvedDecimals: number, minimumDecimals: number) => (
    <NumericDisplay
      block="zh-number-value"
      value={value}
      decimals={resolvedDecimals}
      minimumDecimals={minimumDecimals}
      locale={locale}
      emphasis={emphasis}
      align={align}
      className={className}
      before={prefix != null ? <span className="zh-number-value__prefix">{prefix}</span> : undefined}
      after={suffix != null ? <span className="zh-number-value__suffix">{suffix}</span> : undefined}
    />
  );

  return <SemanticDecimals kind={precision}>{render}</SemanticDecimals>;
}
