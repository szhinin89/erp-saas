import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiGet } from "../../lib/apiEnvelope";
import { receivableService } from "./receivableService";

vi.mock("../../lib/apiEnvelope", () => ({ apiGet: vi.fn() }));

beforeEach(() => vi.resetAllMocks());

describe("CxC por factura: contrato de lectura", () => {
  it("consulta el endpoint existente y conserva saldo y estado reales", async () => {
    const data = { id: "rx", invoiceId: "inv", status: "pending", balanceDue: 25 };
    vi.mocked(apiGet).mockResolvedValue(data);
    expect(await receivableService.byInvoice("inv")).toEqual(data);
    expect(apiGet).toHaveBeenCalledWith("/api/v1/sales-receivables/by-invoice/inv");
  });

  it("solo 404 NOT_FOUND significa ausencia", async () => {
    vi.mocked(apiGet).mockRejectedValue({ isAxiosError: true, response: { status: 404, data: { code: "NOT_FOUND" } } });
    expect(await receivableService.byInvoice("inv")).toBeNull();
  });

  it.each([401, 403, 500, 404])("no oculta errores HTTP %s sin contrato de ausencia", async (status) => {
    const error = { isAxiosError: true, response: { status, data: {} } };
    vi.mocked(apiGet).mockRejectedValue(error);
    await expect(receivableService.byInvoice("inv")).rejects.toBe(error);
  });

  it("no oculta errores de red", async () => {
    const error = new Error("Network Error");
    vi.mocked(apiGet).mockRejectedValue(error);
    await expect(receivableService.byInvoice("inv")).rejects.toBe(error);
  });

  it.each([null, {}, { id: "rx", invoiceId: "other", status: "pending", balanceDue: 25 },
    ...[undefined, "25", -1, NaN, Infinity].map(balanceDue => ({ id: "rx", invoiceId: "inv", status: "pending", balanceDue })),
    { id: "rx", invoiceId: "inv", status: "unknown", balanceDue: 0 },
  ])("rechaza respuestas inválidas %#", async (data) => {
    vi.mocked(apiGet).mockResolvedValue(data);
    await expect(receivableService.byInvoice("inv")).rejects.toThrow();
  });
});
