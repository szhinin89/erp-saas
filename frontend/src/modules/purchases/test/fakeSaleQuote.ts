import type { ServerCalculationState } from "../../../hooks/useServerCalculation";
import type { SaleUnitPriceQuoteDto, SaleUnitPriceQuoteLine } from "../../items/facades/itemLookupFacade";

/**
 * Doble de pruebas de la cotización oficial del precio de venta (ADR-053) para pantallas que solo
 * muestran y envían su resultado: IVA 15 % para el código "4" y 0 % para el resto, precio a 2
 * decimales. No es una regla de producción — el frontend nunca calcula importes fiscales.
 */
export function fakeSaleQuotes(lines: SaleUnitPriceQuoteLine[]): SaleUnitPriceQuoteDto[] {
  const cents = (v: number) => Math.round(v * 100) / 100;
  return lines.map((line) => {
    const rate = line.vatCode === "4" ? 0.15 : 0;
    const unitPrice = line.unitPrice ?? cents(line.targetTotal! / (1 + rate));
    const vat = cents(unitPrice * rate);
    const total = cents(unitPrice + vat);
    return {
      unitPrice, taxableBase: unitPrice, vatAmount: vat, iceAmount: 0, irbpnrAmount: 0, totalTax: vat, total,
      representable: line.targetTotal == null || total === line.targetTotal, appliedIceCode: null, appliedIrbpnrCode: null,
    };
  });
}

export const fakeQuoteSalePrices = async (lines: SaleUnitPriceQuoteLine[]) => fakeSaleQuotes(lines);

const answers = new Map<string, SaleUnitPriceQuoteDto[]>();

/** Estado del servidor simulado: `ready` (por defecto), `calculating` o `error` con su mensaje. */
export const fakeQuoteServer: { status: "ready" | "calculating" | "error"; error: string } = { status: "ready", error: "" };

/** Estado inmediato y estable por solicitud (sin red ni temporizadores). */
export function fakeUseSaleUnitPriceQuotes(
  lines: SaleUnitPriceQuoteLine[] | null,
): ServerCalculationState<SaleUnitPriceQuoteDto[]> {
  if (!lines || lines.length === 0) return { status: "idle", result: null, error: null };
  if (fakeQuoteServer.status === "calculating") return { status: "calculating", result: null, error: null };
  if (fakeQuoteServer.status === "error") return { status: "error", result: null, error: fakeQuoteServer.error };
  const key = JSON.stringify(lines);
  if (!answers.has(key)) answers.set(key, fakeSaleQuotes(lines));
  return { status: "ready", result: answers.get(key)!, error: null };
}
