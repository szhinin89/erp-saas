import { describe, it, expect } from "vitest";
import {
  amountOf,
  IRBPNR_TAX_CODE,
  summaryFromCalculation,
} from "./useSalesInvoiceCalculation";
import type { SalesOrderCalculationDto, SalesOrderTaxDto } from "../orders/api/salesOrderService";
import type { SalesInvoiceTaxSummaryDto } from "../api/salesService";

// ADR-053 — presentación fiscal: el IRBPNR (código SRI «5») forma parte del total y el resumen lo
// toma tal como lo entrega el servidor, sin recomponerlo por diferencia de totales.

const tax = (taxCode: string, rate: number | null, taxableBase: number, taxAmount: number): SalesOrderTaxDto => ({
  taxCode, taxRateCode: "x", taxName: "x", rate, taxableBase, taxAmount,
});

const calculation = (
  totals: Omit<SalesOrderCalculationDto["totals"], "totalTax">,
): SalesOrderCalculationDto => ({
  lines: [],
  totals: { ...totals, totalTax: totals.taxes.reduce((s, t) => s + t.taxAmount, 0) },
});

describe("summaryFromCalculation — IRBPNR en el resumen de factura", () => {
  it("factura 010: base 6.00, ICE 0.60, IRBPNR 0.06, IVA 0.99, total 7.65", () => {
    const s = summaryFromCalculation(calculation({
      subtotal: 6, totalDiscount: 0, taxableBase: 6, totalAmount: 7.65,
      taxes: [tax("3", 10, 6, 0.6), tax("2", 15, 6.6, 0.99), tax("5", 0.02, 3, 0.06)],
    }));
    expect(s.netSubtotal).toBe(6);
    expect(s.ice).toBeCloseTo(0.6, 6);
    expect(s.irbpnr).toBeCloseTo(0.06, 6);
    expect(s.vat).toBeCloseTo(0.99, 6);
    expect(s.total).toBe(7.65);
    // El desglose de IVA no absorbe el IRBPNR.
    expect(s.taxBreakdown).toEqual([{ label: expect.any(String), rate: 15, base: 6.6, tax: 0.99 }]);
  });

  it("factura 012: subtotal 6.41, descuento 0.24, IVA 0.80, ICE 0.20, IRBPNR 0.02, total 7.19", () => {
    const s = summaryFromCalculation(calculation({
      subtotal: 6.41, totalDiscount: 0.24, taxableBase: 6.17, totalAmount: 7.19,
      taxes: [
        tax("2", 0, 1, 0), tax("2", 15, 5.26, 0.79), tax("2", 5, 0.11, 0.01),
        tax("3", 10, 2, 0.2), tax("5", 0.02, 1, 0.02),
      ],
    }));
    expect(s.subtotal).toBe(6.41);
    expect(s.discount).toBe(0.24);
    expect(s.vat).toBeCloseTo(0.8, 6);
    expect(s.ice).toBeCloseTo(0.2, 6);
    expect(s.irbpnr).toBeCloseTo(0.02, 6);
    expect(s.total).toBe(7.19);
  });

  it("sin impuestos especiales: ICE e IRBPNR en 0", () => {
    const s = summaryFromCalculation(calculation({
      subtotal: 10, totalDiscount: 0, taxableBase: 10, totalAmount: 11.5,
      taxes: [tax("2", 15, 10, 1.5)],
    }));
    expect(s.ice).toBe(0);
    expect(s.irbpnr).toBe(0);
  });
});

describe("amountOf — resumen declarado de una factura en consulta", () => {
  it("suma los grupos «5» del taxSummary persistido (factura 012)", () => {
    const summary: SalesInvoiceTaxSummaryDto[] = [
      { taxCode: "2", taxRateCode: "4", rate: 15, taxableBase: 5.26, taxAmount: 0.79 },
      { taxCode: "3", taxRateCode: "3011", rate: 10, taxableBase: 2, taxAmount: 0.2 },
      { taxCode: "5", taxRateCode: "5001", rate: 0.02, taxableBase: 1, taxAmount: 0.02 },
    ];
    expect(amountOf(summary, IRBPNR_TAX_CODE)).toBeCloseTo(0.02, 6);
    expect(amountOf([], IRBPNR_TAX_CODE)).toBe(0);
  });
});
