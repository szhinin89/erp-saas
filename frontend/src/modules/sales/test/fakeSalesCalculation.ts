import type { SalesOrderCalculatedLineDto } from "../orders/api/salesOrderService";

/**
 * Doble de pruebas del cálculo oficial del servidor (ADR-053) para componentes que solo muestran
 * importes: IVA 15 % para el código "10" y 0 % para el resto, una sola línea por documento. No es
 * una regla de producción — el frontend nunca calcula importes fiscales.
 */
export function fakeServerLine<
  T extends {
    quantity: number;
    unitPrice: number;
    discountPct?: number | null;
    vatCode: string;
    conversionFactor?: number;
  },
>(line: T): SalesOrderCalculatedLineDto {
  const cents = (v: number) => Math.round(v * 100) / 100;
  const rate = line.vatCode === "10" ? 15 : 0;
  const gross = cents(line.quantity * line.unitPrice);
  const base = cents(line.quantity * line.unitPrice * (1 - (line.discountPct ?? 0) / 100));
  const vat = cents((base * rate) / 100);
  return {
    discountAmount: String(cents(gross - base)),
    taxableBase: String(base),
    taxInclusiveTotal: String(cents(base + vat)),
    taxes: [
      { taxCode: "2", taxRateCode: line.vatCode, taxName: "IVA", rate, taxableBase: String(base), taxAmount: String(vat) },
    ],
    // Doble del servidor: unidades base = cantidad × factor (BaseUnitQuantity en producción).
    quantityInBaseUom: String(line.quantity * (line.conversionFactor ?? 1)),
  };
}
