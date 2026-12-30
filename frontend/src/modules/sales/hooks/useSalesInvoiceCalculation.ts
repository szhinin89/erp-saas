import { useMemo } from "react";
import { useServerCalculation } from "../../../hooks/useServerCalculation";
import { formatApiRequestError, readApiErrorMessage } from "../../lib/apiError";
import { salesService, type SalesInvoiceCalculationRequest } from "../api/salesService";
import type {
  SalesOrderCalculatedLineDto,
  SalesOrderCalculationDto,
  SalesOrderTaxDto,
} from "../orders/api/salesOrderService";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import type { DecimalText } from "../../../lib/sanitizers";
import { formatVatLabel, type TaxBreakdownEntry } from "../utils/salesCalc";
import { toSalesLineInput } from "../utils/salesLinePayload";

/** Códigos SRI de impuesto (ficha técnica): constantes estructurales del formato, no tarifas. */
/** Código SRI del IVA («2»): única constante del módulo de Ventas. */
export const VAT_TAX_CODE = "2";
const ICE_TAX_CODE = "3";
export const IRBPNR_TAX_CODE = "5";

/**
 * Resumen de importes de la factura en pantalla (ADR-053). En edición lo calcula el servidor con el
 * motor fiscal del documento completo; en consulta son los importes persistidos. Mientras no haya un
 * resultado vigente, los importes son `null` (nunca un valor provisional calculado en el cliente).
 */
export interface SalesInvoiceSummary {
  status: "empty" | "incomplete" | "calculating" | "ready" | "error" | "persisted";
  error: string | null;
  subtotal: number | null;
  discount: number | null;
  netSubtotal: number | null;
  vat: number | null;
  ice: number | null;
  /** IRBPNR declarado (código SRI «5»), parte del total; 0 cuando el documento no lo tiene. */
  irbpnr: number | null;
  total: number | null;
  taxBreakdown: TaxBreakdownEntry[];
  /** Importes oficiales por línea, en el orden del formulario (solo en edición con resultado vigente). */
  lines: (SalesOrderCalculatedLineDto | null)[];
}

const pending = (
  status: SalesInvoiceSummary["status"],
  error: string | null = null,
): SalesInvoiceSummary => ({
  status,
  error,
  subtotal: null,
  discount: null,
  netSubtotal: null,
  vat: null,
  ice: null,
  irbpnr: null,
  total: null,
  taxBreakdown: [],
  lines: [],
});

/** Suma de los importes de un código SRI de impuesto tal como los entrega el servidor. */
export const amountOf = (taxes: readonly { taxCode: string; taxAmount: number }[], taxCode: string) =>
  taxes.filter((t) => t.taxCode === taxCode).reduce((sum, t) => sum + t.taxAmount, 0);

/** Desglose de IVA por tarifa tal como lo consolidó el servidor (sin recalcular). */
function vatBreakdown(taxes: SalesOrderTaxDto[]): TaxBreakdownEntry[] {
  const byRate = new Map<number, { base: number; tax: number }>();
  for (const tax of taxes.filter((t) => t.taxCode === VAT_TAX_CODE)) {
    const rate = tax.rate ?? 0;
    const entry = byRate.get(rate) ?? { base: 0, tax: 0 };
    entry.base += tax.taxableBase;
    entry.tax += tax.taxAmount;
    byRate.set(rate, entry);
  }
  return Array.from(byRate.entries())
    .sort((a, b) => a[0] - b[0])
    .map(([rate, v]) => ({ label: formatVatLabel(rate), rate, base: v.base, tax: v.tax }));
}

export function summaryFromCalculation(result: SalesOrderCalculationDto): SalesInvoiceSummary {
  const { totals } = result;
  return {
    status: "ready",
    error: null,
    subtotal: totals.subtotal,
    discount: totals.totalDiscount,
    netSubtotal: totals.taxableBase,
    vat: amountOf(totals.taxes, VAT_TAX_CODE),
    ice: amountOf(totals.taxes, ICE_TAX_CODE),
    irbpnr: amountOf(totals.taxes, IRBPNR_TAX_CODE),
    total: totals.totalAmount,
    taxBreakdown: vatBreakdown(totals.taxes),
    lines: result.lines,
  };
}

/**
 * Importes que muestra una línea de factura: en consulta, los persistidos; en edición, los que calcula
 * el servidor para el documento completo (el reparto de un impuesto consolidado depende de todas las
 * líneas). Sin cálculo vigente no hay importe (null): nunca un valor provisional.
 */
export function lineDisplayAmounts(
  readOnly: boolean,
  persisted: { taxInclusiveTotal: DecimalText; taxableBase: DecimalText; vatAmount: DecimalText } | undefined,
  calculated: SalesOrderCalculatedLineDto | null | undefined,
): { total: DecimalText | null; baseAmount: DecimalText | null; vatAmount: DecimalText | null } {
  if (readOnly)
    return {
      total: persisted?.taxInclusiveTotal ?? null,
      baseAmount: persisted?.taxableBase ?? null,
      vatAmount: persisted?.vatAmount ?? null,
    };
  return calculated
    ? {
        total: calculated.taxInclusiveTotal,
        baseAmount: calculated.taxableBase,
        // ADR-053 §20 — el IVA exacto de la línea tal como lo calculó el servidor (una sola fila de
        // IVA por línea): se elige, nunca se suma ni se recalcula en el cliente.
        vatAmount: calculated.taxes.find((t) => t.taxCode === VAT_TAX_CODE)?.taxAmount ?? null,
      }
    : { total: null, baseAmount: null, vatAmount: null };
}

/** La línea tiene los datos mínimos para que el servidor la calcule. */
function isCalculable(line: SalesLineFormValues): boolean {
  const discount = line.discountPct ?? 0;
  return (
    line.quantity > 0 &&
    line.unitPrice >= 0 &&
    !!line.vatCode &&
    !!line.description?.trim() &&
    discount >= 0 &&
    discount <= 100
  );
}

/**
 * Importes e impuestos de la factura en edición calculados por el servidor (`POST /sales/calculate`),
 * con pausa de edición y sin mostrar resultados obsoletos ni respuestas fuera de orden.
 */
export function useSalesInvoiceCalculation(
  customerId: string | null | undefined,
  lines: SalesLineFormValues[],
  enabled: boolean,
  genericError: string,
  invoiceId?: string,
): SalesInvoiceSummary {
  const complete = lines.length > 0 && lines.every(isCalculable);
  const request: SalesInvoiceCalculationRequest | null =
    enabled && complete
      ? {
          customerId: customerId || null,
          lines: lines.map(toSalesLineInput),
          ...(invoiceId ? { invoiceId } : {}),
        }
      : null;
  const calculation = useServerCalculation(request, salesService.calculate, (err) =>
    readApiErrorMessage(err) ?? formatApiRequestError(err, { generic: genericError }),
  );
  const hasLines = lines.length > 0;
  return useMemo(() => {
    if (!enabled || !hasLines) return pending("empty");
    if (!complete) return pending("incomplete");
    switch (calculation.status) {
      case "ready":
        return summaryFromCalculation(calculation.result);
      case "error":
        return pending("error", calculation.error);
      default:
        return pending("calculating");
    }
  }, [enabled, hasLines, complete, calculation]);
}
