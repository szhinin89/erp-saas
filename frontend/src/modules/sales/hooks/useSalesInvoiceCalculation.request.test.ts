// @vitest-environment jsdom
import { renderHook, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { salesService } from "../api/salesService";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import { useSalesInvoiceCalculation } from "./useSalesInvoiceCalculation";

// ADR-021 F4-A — el borrador en edición se identifica ante el servidor, que decide si proviene de un
// pedido; una venta nueva no envía identificador.

const lines = [{
  _key: 1, itemId: "item", warehouseId: "wh", description: "Producto", quantity: 1, unitPrice: 5,
  vatCode: "4", discountPct: 0, iceCode: null, notes: "", packagingLevelId: "box",
} as unknown as SalesLineFormValues];

afterEach(() => vi.restoreAllMocks());

const requestFor = async (invoiceId?: string) => {
  const calculate = vi.spyOn(salesService, "calculate").mockRejectedValue(new Error("sin servidor"));
  renderHook(() => useSalesInvoiceCalculation("customer", lines, true, "error", invoiceId));
  await waitFor(() => expect(calculate).toHaveBeenCalledTimes(1));
  return calculate.mock.calls[0][0];
};

describe("useSalesInvoiceCalculation — solicitud", () => {
  it("envía el borrador en edición con la presentación y el precio de la línea", async () => {
    const request = await requestFor("draft-1");
    expect(request.invoiceId).toBe("draft-1");
    expect(request.lines[0]).toMatchObject({ packagingLevelId: "box", unitPrice: 5 });
  });

  it("una venta nueva no envía identificador", async () => {
    expect(await requestFor()).not.toHaveProperty("invoiceId");
  });
});
