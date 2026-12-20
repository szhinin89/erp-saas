import { z } from "zod";
import type {
  PrecisionPolicyMetadata,
  PrecisionProfileType,
} from "../../../../lib/config/precisionPolicy.config";

/**
 * Valores del formulario de precisión. Los RANGOS y DEFAULTS no viven aquí: los entrega el
 * backend (`GET /precision-policy/metadata`, fuente única PrecisionPolicyDefinitions) y el schema
 * se construye en runtime con `buildPrecisionPolicySchema(metadata)`.
 */
export type PrecisionPolicyFormValues = {
  profileType: PrecisionProfileType;
  salesUnitPriceDecimals: number;
  purchaseUnitPriceDecimals: number;
  quantityDecimals: number;
  percentageDecimals: number;
  unitCostDecimals: number;
  averageCostDecimals: number;
  conversionFactorDecimals: number;
  settlementToleranceAmount: number;
};

export const PRECISION_VALUE_KEYS = [
  "salesUnitPriceDecimals",
  "purchaseUnitPriceDecimals",
  "quantityDecimals",
  "percentageDecimals",
  "unitCostDecimals",
  "averageCostDecimals",
  "conversionFactorDecimals",
  "settlementToleranceAmount",
] as const satisfies readonly (keyof PrecisionPolicyFormValues)[];

export type PrecisionValueKey = (typeof PRECISION_VALUE_KEYS)[number];

/** Falla si la metadata no describe alguna key esperada — nunca se completa con valores propios. */
export function assertPrecisionMetadata(metadata: PrecisionPolicyMetadata): void {
  for (const key of PRECISION_VALUE_KEYS) {
    if (!metadata.fields.some((f) => f.key === key)) {
      throw new Error(`Metadata de precisión incompleta: falta '${key}'.`);
    }
  }
  if (!Array.isArray(metadata.combinedLimits)) {
    throw new Error("Metadata de precisión incompleta: faltan los límites conjuntos.");
  }
  for (const limit of metadata.combinedLimits) {
    for (const key of limit.keys) {
      if (!isPrecisionValueKey(key)) {
        throw new Error(`Metadata de precisión inválida: el límite '${limit.key}' usa la key desconocida '${key}'.`);
      }
    }
  }
}

function isPrecisionValueKey(key: string): key is PrecisionValueKey {
  return (PRECISION_VALUE_KEYS as readonly string[]).includes(key);
}

/** Suma vigente de los campos de un límite conjunto (ADR-053 §20). */
export function combinedLimitSum(
  limit: PrecisionPolicyMetadata["combinedLimits"][number],
  values: Partial<Record<PrecisionValueKey, unknown>>,
): number {
  return limit.keys.filter(isPrecisionValueKey).reduce((sum, key) => sum + Number(values[key] ?? 0), 0);
}

export function buildPrecisionPolicySchema(
  metadata: PrecisionPolicyMetadata,
  t: (key: string, params?: Record<string, number>) => string,
) {
  const range = (key: PrecisionValueKey) => {
    const f = metadata.fields.find((x) => x.key === key);
    if (!f) throw new Error(`Metadata de precisión incompleta: falta '${key}'.`);
    return f;
  };
  const decimals = (key: PrecisionValueKey) => {
    const { min, max } = range(key);
    return z.coerce.number().int(t("settings.company.validation.integer"))
      .min(min, t("settings.company.validation.min", { value: min }))
      .max(max, t("settings.company.validation.max", { value: max }));
  };
  const amount = (key: PrecisionValueKey) => {
    const { min, max } = range(key);
    return z.coerce.number()
      .min(min, t("settings.company.validation.min", { value: min }))
      .max(max, t("settings.company.validation.max", { value: max }));
  };

  const object = z.object({
    profileType: z.enum(["StandardCommercial", "HighPrecision", "Custom"]),
    salesUnitPriceDecimals: decimals("salesUnitPriceDecimals"),
    purchaseUnitPriceDecimals: decimals("purchaseUnitPriceDecimals"),
    quantityDecimals: decimals("quantityDecimals"),
    percentageDecimals: decimals("percentageDecimals"),
    unitCostDecimals: decimals("unitCostDecimals"),
    averageCostDecimals: decimals("averageCostDecimals"),
    conversionFactorDecimals: decimals("conversionFactorDecimals"),
    settlementToleranceAmount: amount("settlementToleranceAmount"),
  });

  // ADR-053 §20 — límites conjuntos publicados por el backend: la suma no puede superar su máximo.
  return object.superRefine((values, ctx) => {
    for (const limit of metadata.combinedLimits) {
      const sum = combinedLimitSum(limit, values);
      if (sum <= limit.max) continue;
      const message = t("settings.company.precision.combinedLimit.error", { value: limit.max, sum });
      for (const key of limit.keys) ctx.addIssue({ code: z.ZodIssueCode.custom, path: [key], message });
    }
  });
}
