import { describe, it, expect } from "vitest";
import { advanceApplicationsIssue, sumAdvanceApplications } from "./salesAdvanceApplications";
import { computeSalesCollectionStatus } from "./salesCollectionStatus";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipos aplicados en la liquidación de Ventas/POS.

const CASH = "pm-cash";
const CREDIT = "pm-credit";
const isCash = (id: string) => id === CASH;

function collection(total: number, advance: number, payments: { paymentMethodId: string; amount: number }[]) {
  return computeSalesCollectionStatus({
    total,
    payments,
    advanceApplied: advance,
    isCashMethod: isCash,
    cashReceived: null,
    tolerance: 0.01,
    moneyDecimals: 2,
  });
}

describe("computeSalesCollectionStatus con anticipos (total = cobros + anticipos + crédito)", () => {
  it("venta de 80: anticipo 50 + cobro 30 → cobro completo; los cobros cubren solo el restante", () => {
    const s = collection(80, 50, [{ paymentMethodId: "pm-card", amount: 30 }]);
    expect(s.paymentsTarget).toBe(30);
    expect(s.appliedTotal).toBe(80);
    expect(s.state).toBe("complete");
    expect(s.isComplete).toBe(true);
  });

  it("factura cubierta solo con anticipos → completa sin formas de cobro", () => {
    const s = collection(30, 30, []);
    expect(s.state).toBe("complete");
    expect(s.paymentsTarget).toBe(0);
  });

  it("venta de 200: anticipo 50 + cobro 30 + crédito 120 → completa", () => {
    const s = collection(200, 50, [
      { paymentMethodId: "pm-card", amount: 30 },
      { paymentMethodId: CREDIT, amount: 120 },
    ]);
    expect(s.isComplete).toBe(true);
    expect(s.advanceApplied).toBe(50);
  });

  it("sin anticipos conserva el comportamiento (sin cobros → vacío)", () => {
    const s = collection(80, 0, []);
    expect(s.state).toBe("empty");
    expect(s.advanceApplied).toBe(0);
    expect(s.paymentsTarget).toBe(80);
  });

  it("anticipos + cobros por encima del total → excede, no permite emitir", () => {
    const s = collection(80, 50, [{ paymentMethodId: "pm-card", amount: 40 }]);
    expect(s.state).toBe("exceeds");
    expect(s.amount).toBe(10);
    expect(s.isComplete).toBe(false);
  });

  it("efectivo único con anticipo: el efectivo aplicado se compara con el restante", () => {
    const s = computeSalesCollectionStatus({
      total: 80,
      advanceApplied: 50,
      payments: [{ paymentMethodId: CASH, amount: 30 }],
      isCashMethod: isCash,
      cashReceived: 40,
      tolerance: 0.01,
      moneyDecimals: 2,
    });
    expect(s.state).toBe("change");
    expect(s.cashChange).toBe(10);
  });
});

describe("advanceApplicationsIssue / sumAdvanceApplications", () => {
  const usable = { a: 50, b: 20 };

  it("suma solo importes positivos (parcial, total y múltiple)", () => {
    expect(
      sumAdvanceApplications([
        { customerAdvanceId: "a", amount: 30.1 },
        { customerAdvanceId: "b", amount: 20 },
        { customerAdvanceId: "c", amount: 0 },
      ], 2),
    ).toBe(50.1);
  });

  it("sin selección o dentro del saldo y del total → sin problema", () => {
    expect(advanceApplicationsIssue([], usable, 80, 2)).toBeNull();
    expect(advanceApplicationsIssue([{ customerAdvanceId: "a", amount: 50 }], usable, 80, 2)).toBeNull();
  });

  it("importe sobre el saldo utilizable o anticipo ya no utilizable → exige corrección", () => {
    expect(advanceApplicationsIssue([{ customerAdvanceId: "a", amount: 50.01 }], usable, 80, 2)).toMatch(
      /saldo utilizable/,
    );
    expect(advanceApplicationsIssue([{ customerAdvanceId: "x", amount: 1 }], usable, 80, 2)).toMatch(
      /saldo utilizable/,
    );
  });

  it("si el total baja y los anticipos lo superan → exige corrección", () => {
    expect(
      advanceApplicationsIssue(
        [
          { customerAdvanceId: "a", amount: 50 },
          { customerAdvanceId: "b", amount: 20 },
        ],
        usable,
        60,
        2,
      ),
    ).toMatch(/superan el total/);
  });

  it("sin saldos en pantalla (sin permiso) solo valida contra el total", () => {
    expect(advanceApplicationsIssue([{ customerAdvanceId: "a", amount: 500 }], null, 1000, 2)).toBeNull();
  });
});
