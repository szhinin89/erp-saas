// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, cleanup, fireEvent, waitFor, act } from "@testing-library/react";
import { AuthorizeSalesReturnModal } from "./AuthorizeSalesReturnModal";
import { receivableLookupFacade } from "../../finance/facades/receivableLookupFacade";
import { salesReturnService } from "../api/salesReturnService";
import type { SalesReturnDto } from "../api/salesReturnService";
import { I18nProvider } from "../../../i18n/i18n";

vi.mock("../../finance/facades/receivableLookupFacade", () => ({ receivableLookupFacade: { byInvoice: vi.fn() } }));

vi.mock("../api/salesReturnService", async () => {
  const actual = await vi.importActual<
    typeof import("../api/salesReturnService")
  >("../api/salesReturnService");
  return {
    ...actual,
    salesReturnService: {
      authorize: vi.fn(),
    },
  };
});

// SALES-RETURN-CUSTOMER-ADVANCE-01 — el backend liquida la devolución (crédito CxC hasta el
// saldo vigente y excedente como anticipo); el modal solo muestra la liquidación prevista y
// autoriza sin asignaciones.

function buildSalesReturn(overrides: Partial<SalesReturnDto> = {}): SalesReturnDto {
  return {
    id: "sr-1",
    salesInvoiceId: "inv-1",
    customerId: "cust-1",
    returnNumber: "DEV-001",
    reason: "Producto defectuoso",
    status: "Draft",
    subtotal: 100,
    totalVat: 15,
    totalIce: 0,
    totalIrbpnr: 0,
    totalDiscount: 0,
    grandTotal: 115,
    lines: [],
    refundAllocations: [],
    createdAt: "2026-07-01T00:00:00Z",
    updatedAt: null,
    ...overrides,
  };
}

function receivable(balanceDue: number, status = "pending") {
  return { id: "rx-1", invoiceId: "inv-1", balanceDue, status } as NonNullable<Awaited<ReturnType<typeof receivableLookupFacade.byInvoice>>>;
}

function renderModal(salesReturn: SalesReturnDto, onAuthorized = vi.fn()) {
  return render(
    <I18nProvider>
      <AuthorizeSalesReturnModal open salesReturn={salesReturn} onClose={vi.fn()} onAuthorized={onAuthorized} />
    </I18nProvider>,
  );
}

function previewRows(container: HTMLElement) {
  return Array.from(container.querySelectorAll(".sr-refund-summary")).map((row) => row.textContent);
}

async function waitReady() {
  await waitFor(() => expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(false));
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(null);
});

afterEach(() => {
  cleanup();
});

describe("AuthorizeSalesReturnModal — liquidación automática", () => {
  it.each([
    [100, 40, ["Crédito a Cuenta por Cobrar40.00"]],
    [40, 40, ["Crédito a Cuenta por Cobrar40.00"]],
    [25, 40, ["Crédito a Cuenta por Cobrar25.00", "Anticipo del cliente15.00"]],
    [0, 40, ["Anticipo del cliente40.00"]],
    [0.1, 0.3, ["Crédito a Cuenta por Cobrar0.10", "Anticipo del cliente0.20"]],
  ])("saldo %s, devolución %s: liquidación prevista exacta", async (balance, total, rows) => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(balance));
    const { container } = renderModal(buildSalesReturn({ grandTotal: total }));
    await waitReady();
    expect(previewRows(container)).toEqual(rows);
    expect(container.querySelector("input")).toBeNull();
    expect(screen.queryByText(/Efectivo/)).toBeNull();
    expect(salesReturnService.authorize).not.toHaveBeenCalled();
  });

  it("sin CxC todo el total se muestra como anticipo", async () => {
    const { container } = renderModal(buildSalesReturn({ grandTotal: 115 }));
    await waitReady();
    expect(screen.getByText(/La factura no tiene CxC asociada\./)).toBeTruthy();
    expect(previewRows(container)).toEqual(["Anticipo del cliente115.00"]);
  });

  it("autoriza sin asignaciones y notifica la devolución autorizada", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(25));
    const updated = buildSalesReturn({ grandTotal: 40, status: "Authorized" });
    vi.mocked(salesReturnService.authorize).mockResolvedValue(updated);
    const onAuthorized = vi.fn();
    renderModal(buildSalesReturn({ grandTotal: 40 }), onAuthorized);
    await waitReady();
    fireEvent.click(screen.getByRole("button", { name: "Autorizar" }));
    await waitFor(() => expect(onAuthorized).toHaveBeenCalledWith(updated));
    expect(salesReturnService.authorize).toHaveBeenCalledWith("sr-1");
  });

  it("un rechazo bloquea hasta actualizar el saldo y no reintenta solo", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(25));
    vi.mocked(salesReturnService.authorize).mockRejectedValue(new Error("Saldo cambiado"));
    renderModal(buildSalesReturn({ grandTotal: 40 }));
    await waitReady();
    fireEvent.click(screen.getByRole("button", { name: "Autorizar" }));
    await screen.findByRole("button", { name: "Reintentar consulta" });
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: "Reintentar consulta" }));
    await waitReady();
    expect(salesReturnService.authorize).toHaveBeenCalledTimes(1);
  });

  it("bloquea durante carga y error de la consulta y permite reintentar", async () => {
    let reject!: (error: Error) => void;
    vi.mocked(receivableLookupFacade.byInvoice).mockReturnValueOnce(new Promise((_, r) => { reject = r; }));
    renderModal(buildSalesReturn());
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    await act(async () => reject(new Error("network")));
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: "Reintentar consulta" }));
    await waitReady();
  });

  it("no interpreta CxC anulada como pagada", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(0, "cancelled"));
    const { container } = renderModal(buildSalesReturn());
    await screen.findByText(/La CxC asociada está anulada/);
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    expect(previewRows(container)).toEqual([]);
  });

  it("descarta una respuesta tardía al cambiar de devolución", async () => {
    let oldResolve!: (value: ReturnType<typeof receivable>) => void;
    vi.mocked(receivableLookupFacade.byInvoice)
      .mockReturnValueOnce(new Promise(r => { oldResolve = r; }))
      .mockResolvedValueOnce(receivable(0));
    const props = { onClose: vi.fn(), onAuthorized: vi.fn() };
    const view = render(<I18nProvider><AuthorizeSalesReturnModal {...props} open salesReturn={buildSalesReturn()} /></I18nProvider>);
    view.rerender(<I18nProvider><AuthorizeSalesReturnModal {...props} open salesReturn={buildSalesReturn({ id: "sr-2", salesInvoiceId: "inv-2", grandTotal: 40 })} /></I18nProvider>);
    await waitReady();
    await act(async () => oldResolve(receivable(100)));
    expect(previewRows(view.container)).toEqual(["Anticipo del cliente40.00"]);
  });

  it("los importes usan ZHMoneyValue sin estilos inline", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(25));
    const { container } = renderModal(buildSalesReturn({ grandTotal: 40 }));
    await waitReady();
    const values = container.querySelectorAll(".sr-refund-summary .zh-money-value");
    expect(values.length).toBe(2);
    values.forEach((el) => expect(el.getAttribute("style")).toBeNull());
  });
});
