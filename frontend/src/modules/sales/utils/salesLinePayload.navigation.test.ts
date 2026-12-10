import { describe, expect, it } from "vitest";
import { emptySalesInvoiceForm, type SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import { salesFormSnapshot } from "./salesLinePayload";

describe("huella de trabajo del POS", () => {
  it("el enriquecimiento de stock y las claves internas no son cambios del usuario", () => {
    const line = { _key: 1, itemId: "item", warehouseId: "wh", description: "Producto", quantity: 1,
      unitPrice: 2, vatCode: "4", discountPct: 0, iceCode: null, notes: "", packagingLevelId: null } as SalesLineFormValues;
    const base = { ...emptySalesInvoiceForm(), lines: [line] };
    const enriched = { ...base, lines: [{ ...line, _key: 2, _stockQty: "50" }] };
    expect(salesFormSnapshot(enriched)).toBe(salesFormSnapshot(base));
    expect(salesFormSnapshot({ ...enriched, lines: [{ ...enriched.lines[0], quantity: 2 }] })).not.toBe(salesFormSnapshot(base));
  });

  it("detecta configuración cambiada por setValue sin shouldDirty", () => {
    const base = { ...emptySalesInvoiceForm(), customerId: "default-customer", docTypeCode: "01" };
    expect(salesFormSnapshot({ ...base })).toBe(salesFormSnapshot(base));
    expect(salesFormSnapshot({ ...base, docTypeCode: "03" })).not.toBe(salesFormSnapshot(base));
  });
});
