import { describe, it, expect } from "vitest";
import {
  basePaymentsForAdditionalMethod,
  computeSalesCollectionStatus,
  parseCashReceivedInput,
  quickTenderAmounts,
  syncCashOnlyAppliedAmount,
  type SalesCollectionInput,
} from "./salesCollectionStatus";

// POS-COLLECTION-SSOT-01 — única fuente de verdad del estado del cobro POS.

const CASH = "pm-cash";
const CARD = "pm-card";
const isCash = (id: string) => id === CASH;

function status(overrides: Partial<SalesCollectionInput> = {}) {
  return computeSalesCollectionStatus({
    total: 14.66,
    payments: [{ paymentMethodId: CASH, amount: 14.66 }],
    isCashMethod: isCash,
    cashReceived: null,
    tolerance: 0.01,
    moneyDecimals: 2,
    ...overrides,
  });
}

describe("computeSalesCollectionStatus — efectivo único (flujo B)", () => {
  it("vacío → estado neutro, nunca 'Insuficiente' ni 'Cobro completo', no permite emitir", () => {
    const s = status();
    expect(s.state).toBe("cashPending");
    expect(s.tone).toBe("neutral");
    expect(s.label).toBe("Esperando monto");
    expect(s.isComplete).toBe(false);
  });

  it("menor al debido → Falta por cobrar $X (warning), no permite emitir", () => {
    const s = status({ cashReceived: 10 });
    expect(s.state).toBe("cashShort");
    expect(s.tone).toBe("warning");
    expect(s.label).toBe("Falta por cobrar");
    expect(s.amount).toBe(4.66);
    expect(s.cashShortfall).toBe(4.66);
    expect(s.isComplete).toBe(false);
  });

  it("exacto → Pago exacto, permite emitir, vuelto 0", () => {
    const s = status({ cashReceived: 14.66 });
    expect(s.state).toBe("exact");
    expect(s.label).toBe("Pago exacto");
    expect(s.cashChange).toBe(0);
    expect(s.isComplete).toBe(true);
  });

  it("mayor → Vuelto $X y cobro completo, permite emitir", () => {
    const s = status({ cashReceived: 20 });
    expect(s.state).toBe("change");
    expect(s.label).toBe("Vuelto");
    expect(s.cashChange).toBe(5.34);
    expect(s.amount).toBe(5.34);
    expect(s.isComplete).toBe(true);
  });

  it("0 o texto vacío en el input equivale a 'sin ingresar' (neutral)", () => {
    expect(parseCashReceivedInput("")).toBeNull();
    expect(parseCashReceivedInput("0")).toBeNull();
    expect(parseCashReceivedInput("0.00")).toBeNull();
    expect(parseCashReceivedInput("abc")).toBeNull();
    expect(parseCashReceivedInput("20.5")).toBe(20.5);
  });

  it("estado único: un solo state/label en cada caso (no hay mensajes simultáneos)", () => {
    for (const received of [null, 5, 14.66, 30]) {
      const s = status({ cashReceived: received });
      expect(typeof s.state).toBe("string");
      expect(typeof s.label).toBe("string");
    }
  });
});

describe("computeSalesCollectionStatus — cuadre exacto; la tolerancia de la empresa solo informa (ADR-053 §20)", () => {
  it.each([0, 0.01, 0.02])("diferencia aplicada de 0.01 con tolerancia %s no cuadra ni permite emitir", (tolerance) => {
    const s = status({
      payments: [{ paymentMethodId: CARD, amount: 14.65 }],
      tolerance,
    });
    expect(s.appliedOk).toBe(false);
    expect(s.state).toBe("pending");
    expect(s.amount).toBe(0.01);
    expect(s.isComplete).toBe(false);
    expect(s.withinInformativeMargin).toBe(tolerance >= 0.01);
    expect(s.label).toBe(tolerance >= 0.01 ? "Diferencia de redondeo por cobrar" : "Falta por cobrar");
  });

  it.each([0, 0.01, 0.02])("cobro que excede en 0.01 con tolerancia %s no permite emitir", (tolerance) => {
    const s = status({
      payments: [{ paymentMethodId: CARD, amount: 14.67 }],
      tolerance,
    });
    expect(s.state).toBe("exceeds");
    expect(s.amount).toBe(0.01);
    expect(s.isComplete).toBe(false);
  });

  it.each([0, 0.01, 0.02])("cobro exacto cuadra con tolerancia %s", (tolerance) => {
    const s = status({
      payments: [{ paymentMethodId: CARD, amount: 14.66 }],
      tolerance,
    });
    expect(s.appliedOk).toBe(true);
    expect(s.state).toBe("complete");
    expect(s.isComplete).toBe(true);
    expect(s.withinInformativeMargin).toBe(false);
  });

  it("diferencia de 0.02 con tolerancia 0.01 → Falta por cobrar (no hay estado 'verde' con Emitir bloqueado)", () => {
    const s = status({
      payments: [{ paymentMethodId: CARD, amount: 14.64 }],
    });
    expect(s.appliedOk).toBe(false);
    expect(s.state).toBe("pending");
    expect(s.amount).toBe(0.02);
    expect(s.isComplete).toBe(false);
  });

  it("la misma diferencia con tolerancia 0.02 sigue sin cuadrar: la tolerancia solo cambia el texto", () => {
    const s = status({
      payments: [{ paymentMethodId: CARD, amount: 14.64 }],
      tolerance: 0.02,
    });
    expect(s.appliedOk).toBe(false);
    expect(s.isComplete).toBe(false);
    expect(s.label).toBe("Diferencia de redondeo por cobrar");
  });

  it.each([0, 0.01, 0.02])("efectivo recibido 0.01 menos que lo aplicado con tolerancia %s → falta por cobrar", (tolerance) => {
    const s = status({ cashReceived: 14.65, tolerance });
    expect(s.state).toBe("cashShort");
    expect(s.cashShortfall).toBe(0.01);
    expect(s.isComplete).toBe(false);
  });

  it("efectivo recibido igual a lo aplicado → Pago exacto; mayor → Vuelto", () => {
    expect(status({ cashReceived: 14.66 }).state).toBe("exact");
    const change = status({ cashReceived: 20 });
    expect(change.state).toBe("change");
    expect(change.cashChange).toBe(5.34);
    expect(change.isComplete).toBe(true);
  });
});

describe("computeSalesCollectionStatus — multipago", () => {
  it("sin cobros → neutral 'Seleccione una forma de cobro'", () => {
    const s = status({ payments: [] });
    expect(s.state).toBe("empty");
    expect(s.tone).toBe("neutral");
  });

  it("sin total (sin productos) → noTotal", () => {
    expect(status({ total: 0, payments: [] }).state).toBe("noTotal");
  });

  it("aplicado < total → Falta por cobrar con la diferencia", () => {
    const s = status({
      payments: [
        { paymentMethodId: CASH, amount: 5 },
        { paymentMethodId: CARD, amount: 5 },
      ],
      cashReceived: 5,
    });
    expect(s.state).toBe("pending");
    expect(s.amount).toBe(4.66);
  });

  it("aplicado > total → El cobro excede el total (error)", () => {
    const s = status({
      payments: [
        { paymentMethodId: CASH, amount: 10 },
        { paymentMethodId: CARD, amount: 10 },
      ],
    });
    expect(s.state).toBe("exceeds");
    expect(s.tone).toBe("error");
    expect(s.amount).toBe(5.34);
  });

  it("aplicado = total con efectivo → exige efectivo recibido; vuelto sobre lo aplicado en efectivo", () => {
    const payments = [
      { paymentMethodId: CASH, amount: 4.66 },
      { paymentMethodId: CARD, amount: 10 },
    ];
    expect(status({ payments }).state).toBe("cashPending");
    const s = status({ payments, cashReceived: 5 });
    expect(s.state).toBe("change");
    expect(s.cashChange).toBe(0.34);
    expect(s.isCashOnly).toBe(false);
  });

  it("aplicado = total sin efectivo → Cobro completo", () => {
    const s = status({ payments: [{ paymentMethodId: CARD, amount: 14.66 }] });
    expect(s.state).toBe("complete");
    expect(s.isComplete).toBe(true);
  });
});

describe("syncCashOnlyAppliedAmount — cambio de total después de cobrar", () => {
  it("pago único en efectivo: lo aplicado sigue al nuevo total", () => {
    const payments = [{ _key: 1, paymentMethodId: CASH, amount: 10 }];
    expect(syncCashOnlyAppliedAmount(payments, isCash, 12.5)).toEqual([
      { _key: 1, paymentMethodId: CASH, amount: 12.5 },
    ]);
  });

  it("ya alineado → null (sin escrituras redundantes)", () => {
    const payments = [{ _key: 1, paymentMethodId: CASH, amount: 12.5 }];
    expect(syncCashOnlyAppliedAmount(payments, isCash, 12.5)).toBeNull();
  });

  it("multipago: NUNCA redistribuye — montos explícitos intactos", () => {
    const payments = [
      { _key: 1, paymentMethodId: CASH, amount: 5 },
      { _key: 2, paymentMethodId: CARD, amount: 5 },
    ];
    expect(syncCashOnlyAppliedAmount(payments, isCash, 20)).toBeNull();
  });

  it("pago único NO efectivo: se respeta (muestra Falta/Excede)", () => {
    const payments = [{ _key: 1, paymentMethodId: CARD, amount: 10 }];
    expect(syncCashOnlyAppliedAmount(payments, isCash, 20)).toBeNull();
  });

  it("efectivo recibido se conserva: el estado se recalcula contra el nuevo total", () => {
    const synced = syncCashOnlyAppliedAmount(
      [{ _key: 1, paymentMethodId: CASH, amount: 14.66 }],
      isCash,
      25,
    )!;
    const s = status({ total: 25, payments: synced, cashReceived: 20 });
    expect(s.state).toBe("cashShort");
    expect(s.amount).toBe(5);
  });
});

describe("basePaymentsForAdditionalMethod — de efectivo único a multipago", () => {
  const cashOnly = [{ _key: 1, paymentMethodId: CASH, amount: 14.66 }];

  it("fija lo aplicado en efectivo a lo recibido para que la nueva forma cubra solo el resto", () => {
    expect(basePaymentsForAdditionalMethod(cashOnly, CARD, isCash, 10, 14.66)).toEqual([
      { _key: 1, paymentMethodId: CASH, amount: 10 },
    ]);
  });

  it("si aún no se ingresó efectivo recibido, quita el efectivo (la nueva forma cubre todo)", () => {
    expect(basePaymentsForAdditionalMethod(cashOnly, CARD, isCash, null, 14.66)).toEqual([]);
  });

  it("recibido mayor al total: lo aplicado nunca supera el total", () => {
    expect(basePaymentsForAdditionalMethod(cashOnly, CARD, isCash, 50, 14.66)).toEqual([
      { _key: 1, paymentMethodId: CASH, amount: 14.66 },
    ]);
  });

  it("en multipago devuelve los pagos tal cual", () => {
    const multi = [
      { _key: 1, paymentMethodId: CASH, amount: 4 },
      { _key: 2, paymentMethodId: CARD, amount: 10.66 },
    ];
    expect(basePaymentsForAdditionalMethod(multi, "pm-x", isCash, 4, 14.66)).toEqual(multi);
  });
});

describe("quickTenderAmounts — montos rápidos por escala (SALES-CASH-QUICK-TENDER-01)", () => {
  it.each([
    // Referencias de aceptación.
    [0.08, [0.1, 0.25, 0.5]],
    [0.4, [0.5, 1, 5]],
    [0.5, [1, 2, 5]],
    [1.2, [1.5, 2, 5]],
    [4.66, [5, 10, 20]],
    [5.6, [6, 10, 20]],
    [14.66, [15, 20, 50]],
    [23.4, [25, 30, 50]],
  ])("referencia %s → %j", (cash, expected) => {
    expect(quickTenderAmounts(cash)).toEqual(expected);
  });

  it.each([
    // Menos de $1: monedas reales, billete de $5 y la combinación de dos monedas de $1.
    [0.01, [0.05, 0.1, 0.25]],
    [0.3, [0.5, 1, 5]],
    [0.96, [1, 2, 5]],
    // $1 a < $5: redondeo a $0.50 / $1 y billetes habituales.
    [1.1, [1.5, 2, 5]],
    [3.75, [4, 5, 10]],
    // $5 a < $20: redondeo a $1 / $5 y billetes superiores.
    [7.3, [8, 10, 20]],
    // $20 a < $100: redondeo a $5 / $10 y billetes de $50 / $100.
    [42.1, [45, 50, 100]],
  ])("escala %s → %j", (cash, expected) => {
    expect(quickTenderAmounts(cash)).toEqual(expected);
  });

  it.each([
    // Límites entre escalas: el límite pertenece a la escala superior.
    [0.99, [1, 2, 5]],
    [1, [1.5, 2, 5]],
    [4.99, [5, 10, 20]],
    [5, [6, 10, 20]],
    [19.99, [20, 50, 100]],
    [20, [25, 30, 50]],
    [99.99, [100]],
    [100, [110, 150, 200]],
  ])("límite %s → %j", (cash, expected) => {
    expect(quickTenderAmounts(cash)).toEqual(expected);
  });

  it("importes exactos: nunca sugiere el propio importe (lo cubre «Exacto»)", () => {
    expect(quickTenderAmounts(0.05)).toEqual([0.1, 0.25, 0.5]);
    expect(quickTenderAmounts(0.25)).toEqual([0.5, 1, 5]);
    expect(quickTenderAmounts(2.5)).toEqual([3, 5, 10]);
    expect(quickTenderAmounts(10)).toEqual([11, 15, 20]);
    expect(quickTenderAmounts(15)).toEqual([16, 20, 50]);
    expect(quickTenderAmounts(50)).toEqual([55, 60, 100]);
  });

  it("superiores a $100: redondeo a $10 y combinaciones redondas de billetes de $50 / $100", () => {
    expect(quickTenderAmounts(137.2)).toEqual([140, 150, 200]);
    expect(quickTenderAmounts(1000)).toEqual([1010, 1050, 1100]);
  });

  it("no fabrica importes para completar el cupo", () => {
    expect(quickTenderAmounts(99)).toEqual([100]);
    expect(quickTenderAmounts(250.3)).toEqual([260, 300]);
  });

  it("únicas, ascendentes, superiores al importe y pagables en efectivo en todo un rango", () => {
    for (let cents = 1; cents <= 30000; cents += 37) {
      const cash = cents / 100;
      const amounts = quickTenderAmounts(cash);
      expect(amounts.length).toBeGreaterThan(0);
      expect(amounts.length).toBeLessThanOrEqual(3);
      expect(new Set(amounts).size).toBe(amounts.length);
      expect([...amounts].sort((a, b) => a - b)).toEqual(amounts);
      expect(amounts[0]).toBeGreaterThan(cash);
      // Múltiplos de la moneda mínima de $0.05: importes que el cliente puede entregar.
      expect(amounts.every((v) => Math.round(v * 100) % 5 === 0)).toBe(true);
    }
  });

  it("respeta max sin alterar la prioridad", () => {
    expect(quickTenderAmounts(14.66, 1)).toEqual([15]);
    expect(quickTenderAmounts(14.66, 5)).toEqual([15, 20, 50, 100]);
    expect(quickTenderAmounts(14.66, 0)).toEqual([]);
  });

  it("sin efectivo aplicado, negativo o no finito → ninguno", () => {
    expect(quickTenderAmounts(0)).toEqual([]);
    expect(quickTenderAmounts(-5)).toEqual([]);
    expect(quickTenderAmounts(Number.NaN)).toEqual([]);
  });
});
