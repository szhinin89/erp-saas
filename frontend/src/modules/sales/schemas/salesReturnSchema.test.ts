import { describe, expect, it } from "vitest";
import { salesReturnDraftSchema } from "./salesReturnSchema";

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
