import { describe, expect, it } from "vitest";
import {
  salesReturnDraftSchema,
  buildAuthorizeSalesReturnSchema,
} from "./salesReturnSchema";

describe("salesReturnDraftSchema", () => {
  const base = {
    salesInvoiceId: "inv-1",
    reason: "Producto en mal estado",
    lines: [{ invoiceDetailId: "line-1", quantity: 2 }],
  };

  it("acepta un borrador válido con al menos una línea", () => {
    expect(salesReturnDraftSchema.safeParse(base).success).toBe(true);
  });

  it("rechaza sin factura origen", () => {
    const result = salesReturnDraftSchema.safeParse({ ...base, salesInvoiceId: "" });
    expect(result.success).toBe(false);
  });

  it("rechaza motivo vacío", () => {
    const result = salesReturnDraftSchema.safeParse({ ...base, reason: "" });
    expect(result.success).toBe(false);
  });

  it("rechaza motivo mayor a 500 caracteres", () => {
    const result = salesReturnDraftSchema.safeParse({
      ...base,
      reason: "a".repeat(501),
    });
    expect(result.success).toBe(false);
  });

  it("rechaza sin líneas", () => {
    const result = salesReturnDraftSchema.safeParse({ ...base, lines: [] });
    expect(result.success).toBe(false);
  });

  it("rechaza cantidad <= 0", () => {
    const result = salesReturnDraftSchema.safeParse({
      ...base,
      lines: [{ invoiceDetailId: "line-1", quantity: 0 }],
    });
    expect(result.success).toBe(false);
  });
});

describe("buildAuthorizeSalesReturnSchema", () => {
  it("acepta una única asignación en efectivo que coincide con el total", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({
      refundAllocations: [{ method: "Cash", amount: 23 }],
    });
    expect(result.success).toBe(true);
  });

  it("acepta una asignación mixta cuya suma coincide con el total", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({
      refundAllocations: [
        { method: "Cash", amount: 15 },
        { method: "ReceivableCredit", amount: 8 },
      ],
    });
    expect(result.success).toBe(true);
  });

  it("rechaza cuando la suma de asignaciones no coincide con el total", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({
      refundAllocations: [{ method: "Cash", amount: 10 }],
    });
    expect(result.success).toBe(false);
  });

  it("rechaza una diferencia de 0.01 y acepta la suma exacta con decimales (ACCOUNTING-10)", () => {
    const schema = buildAuthorizeSalesReturnSchema(4, 2);
    expect(schema.safeParse({ refundAllocations: [{ method: "Cash", amount: 3.99 }] }).success).toBe(false);
    expect(
      schema.safeParse({
        refundAllocations: [
          { method: "Cash", amount: 3.99 },
          { method: "ReceivableCredit", amount: 0.01 },
        ],
      }).success,
    ).toBe(true);
  });

  it("rechaza sin ninguna asignación", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({ refundAllocations: [] });
    expect(result.success).toBe(false);
  });

  it("rechaza un monto de asignación <= 0", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({
      refundAllocations: [{ method: "Cash", amount: 0 }],
    });
    expect(result.success).toBe(false);
  });

  it("rechaza una forma de reembolso inválida", () => {
    const schema = buildAuthorizeSalesReturnSchema(23, 2);
    const result = schema.safeParse({
      refundAllocations: [{ method: "Bitcoin", amount: 23 }],
    });
    expect(result.success).toBe(false);
  });
});

// ZH-DESIGN-SYSTEM-PRECISION-04G — los montos del mensaje usan la escala money recibida; la regla
// (igualdad exacta a 2 decimales) no cambia.
describe("buildAuthorizeSalesReturnSchema — representación del mensaje (04G)", () => {
  function message(decimals: number) {
    const r = buildAuthorizeSalesReturnSchema(23, decimals).safeParse({
      refundAllocations: [{ method: "Cash", amount: 10.5 }],
    });
    expect(r.success).toBe(false);
    return r.error!.issues[0]!.message;
  }

  it("moneyDecimals 2 vs 3: mismo rechazo, solo cambia la representación", () => {
    expect(message(2)).toBe("El total de las asignaciones (10.50) no coincide con el total devuelto (23.00).");
    expect(message(3)).toBe("El total de las asignaciones (10.500) no coincide con el total devuelto (23.000).");
  });
});

it.each([[50.005, 49.995], [100.004]])("H1 rejects fractional refunds %s", (...amounts) => {
  expect(buildAuthorizeSalesReturnSchema(100, 2).safeParse({
    refundAllocations: amounts.map(amount => ({ method: "Cash", amount })),
  }).success).toBe(false);
});
it("H1 accepts exact monetary sum without binary floating point drift", () => {
  expect(buildAuthorizeSalesReturnSchema(20.01, 2).safeParse({
    refundAllocations: [{ method: "Cash", amount: 10.0000 }, { method: "ReceivableCredit", amount: 10.0100 }],
  }).success).toBe(true);
});
