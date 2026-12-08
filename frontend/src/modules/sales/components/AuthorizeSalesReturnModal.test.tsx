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

// SALES-DS-MONEY-12 — "Asignado" y "Diferencia" del resumen de asignación de
// reembolso migraron de texto plano a ZHMoneyValue (currencySymbol="" para
// conservar el texto visible exacto: nunca mostraron "$"). El subtitle del
// modal (texto compuesto con el número de devolución) se mantiene sin migrar.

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

function renderModal(salesReturn: SalesReturnDto) {
  return render(
    <I18nProvider>
      <AuthorizeSalesReturnModal
        open
        salesReturn={salesReturn}
        onClose={vi.fn()}
        onAuthorized={vi.fn()}
      />
    </I18nProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(null);
});

afterEach(() => {
  cleanup();
});

describe("AuthorizeSalesReturnModal — resumen de asignación migrado a ZHMoneyValue (SALES-DS-MONEY-12)", () => {
  it('"Asignado" usa ZHMoneyValue sin símbolo de moneda (igual que el texto plano anterior)', async () => {
    const { container } = renderModal(buildSalesReturn({ grandTotal: 115 }));
    await screen.findByDisplayValue("115");

    const summary = container.querySelector(".sr-refund-summary");
    const moneyValue = summary?.querySelector(".zh-money-value");
    expect(moneyValue).toBeTruthy();
    // El default inicial asigna el 100% del total (Cash) a la primera fila.
    expect(moneyValue?.textContent).toBe("115.00");
  });

  it('"Coincide con el total" se muestra cuando la asignación cubre el total exacto', async () => {
    renderModal(buildSalesReturn({ grandTotal: 115 }));
    await screen.findByDisplayValue("115");

    expect(screen.getByText("Coincide con el total")).toBeTruthy();
  });

  it("el input de monto por asignación sigue siendo editable, no ZHMoneyValue", async () => {
    renderModal(buildSalesReturn({ grandTotal: 115 }));
    await screen.findByDisplayValue("115");

    const input = screen.getByDisplayValue("115");
    expect(input.tagName).toBe("INPUT");
  });

  it("reducir el monto asignado muestra Diferencia vía ZHMoneyValue", async () => {
    const { container } = renderModal(buildSalesReturn({ grandTotal: 115 }));
    await screen.findByDisplayValue("115");

    const input = screen.getByDisplayValue("115");
    fireEvent.change(input, { target: { value: "50" } });

    const summary = container.querySelector(".sr-refund-summary");
    const pendingSpan = summary?.querySelector(".sr-refund-summary--pending");
    expect(pendingSpan).toBeTruthy();
    expect(pendingSpan?.querySelector(".zh-money-value")).toBeTruthy();
    expect(pendingSpan?.textContent).toContain("Diferencia:");
    expect(pendingSpan?.querySelector(".zh-money-value")?.textContent).toBe(
      "65.00",
    );
  });

  it("no hay estilos inline en el resumen de asignación", async () => {
    const { container } = renderModal(buildSalesReturn({ grandTotal: 115 }));
    await screen.findByDisplayValue("115");

    container
      .querySelectorAll(".sr-refund-summary .zh-money-value")
      .forEach((el) => {
        expect(el.getAttribute("style")).toBeNull();
      });
  });
});

function receivable(balanceDue: number, status = "pending") {
  return { id: "rx-1", invoiceId: "inv-1", balanceDue, status } as NonNullable<Awaited<ReturnType<typeof receivableLookupFacade.byInvoice>>>;
}

describe("SALES-RETURN-REFUND-DEFAULT-01", () => {
  it.each([
    [100, 40, [40], ["ReceivableCredit"]],
    [40, 40, [40], ["ReceivableCredit"]],
    [25, 40, [25, 15], ["ReceivableCredit", "Cash"]],
    [0, 40, [40], ["Cash"]],
    [0.1, 0.3, [0.1, 0.2], ["ReceivableCredit", "Cash"]],
  ])("saldo %s, devolución %s: propuesta exacta", async (balance, total, amounts, methods) => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(balance));
    const { container } = renderModal(buildSalesReturn({ grandTotal: total }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(false));
    expect(vi.mocked(receivableLookupFacade.byInvoice)).toHaveBeenCalledWith("inv-1");
    expect(Array.from(container.querySelectorAll(".sr-refund-row input")).map(e => Number((e as HTMLInputElement).value))).toEqual(amounts);
    expect(Array.from(container.querySelectorAll("select")).map(e => e.value)).toEqual(methods);
    expect(screen.getByText("Coincide con el total")).toBeTruthy();
    expect(salesReturnService.authorize).not.toHaveBeenCalled();
  });

  it("bloquea durante carga y error, permite reintentar sin fallback a efectivo", async () => {
    let reject!: (error: Error) => void;
    vi.mocked(receivableLookupFacade.byInvoice).mockReturnValueOnce(new Promise((_, r) => { reject = r; }));
    renderModal(buildSalesReturn());
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    await act(async () => reject(new Error("network")));
    expect(screen.queryByDisplayValue("115")).toBeNull();
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: "Reintentar consulta" }));
    await screen.findByDisplayValue("115");
    expect(screen.getByText(/La factura no tiene CxC asociada\./)).toBeTruthy();
  });

  it("no interpreta CxC anulada como pagada", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(0, "cancelled"));
    renderModal(buildSalesReturn());
    await screen.findByText(/La CxC asociada está anulada/);
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    expect(screen.queryByDisplayValue("115")).toBeNull();
  });

  it("descarta respuestas tardías al cambiar factura, cerrar y reabrir", async () => {
    let resolve!: (value: ReturnType<typeof receivable>) => void;
    vi.mocked(receivableLookupFacade.byInvoice).mockReturnValueOnce(new Promise(r => { resolve = r; }));
    const props = { onClose: vi.fn(), onAuthorized: vi.fn() };
    const modal = (open: boolean, id: string) => <I18nProvider><AuthorizeSalesReturnModal {...props} open={open} salesReturn={buildSalesReturn({ salesInvoiceId: id })} /></I18nProvider>;
    const view = render(modal(true, "inv-1"));
    view.rerender(modal(false, "inv-1"));
    view.rerender(modal(true, "inv-2"));
    await screen.findByDisplayValue("115");
    fireEvent.change(screen.getByDisplayValue("115"), { target: { value: "90" } });
    await act(async () => resolve(receivable(100)));
    expect(screen.getByDisplayValue("90")).toBeTruthy();
    expect(receivableLookupFacade.byInvoice).toHaveBeenCalledTimes(2);
  });

  it("consulta otra vez la misma factura al reabrir y descarta la lectura anterior", async () => {
    let oldResolve!: (value: ReturnType<typeof receivable>) => void;
    vi.mocked(receivableLookupFacade.byInvoice)
      .mockReturnValueOnce(new Promise(r => { oldResolve = r; }))
      .mockResolvedValueOnce(receivable(25));
    const props = { salesReturn: buildSalesReturn({ grandTotal: 40 }), onClose: vi.fn(), onAuthorized: vi.fn() };
    const view = render(<I18nProvider><AuthorizeSalesReturnModal {...props} open /></I18nProvider>);
    view.rerender(<I18nProvider><AuthorizeSalesReturnModal {...props} open={false} /></I18nProvider>);
    view.rerender(<I18nProvider><AuthorizeSalesReturnModal {...props} open /></I18nProvider>);
    await screen.findByDisplayValue("25");
    await act(async () => oldResolve(receivable(100)));
    expect(screen.getByDisplayValue("25")).toBeTruthy();
    expect(screen.getByDisplayValue("15")).toBeTruthy();
    expect(receivableLookupFacade.byInvoice).toHaveBeenCalledTimes(2);
  });

  it("cambiar de factura abierta descarta una respuesta tardía", async () => {
    let oldResolve!: (value: ReturnType<typeof receivable>) => void;
    vi.mocked(receivableLookupFacade.byInvoice).mockReturnValueOnce(new Promise(r => { oldResolve = r; }));
    const props = { onClose: vi.fn(), onAuthorized: vi.fn() };
    const view = render(<I18nProvider><AuthorizeSalesReturnModal {...props} open salesReturn={buildSalesReturn()} /></I18nProvider>);
    view.rerender(<I18nProvider><AuthorizeSalesReturnModal {...props} open salesReturn={buildSalesReturn({ id: "sr-2", salesInvoiceId: "inv-2", grandTotal: 40 })} /></I18nProvider>);
    await screen.findByDisplayValue("40");
    await act(async () => oldResolve(receivable(100)));
    expect(screen.getByDisplayValue("40")).toBeTruthy();
    expect(screen.queryByDisplayValue("100")).toBeNull();
  });

  it("una edición manual se autoriza solo con confirmación y conserva método e importe", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(100));
    const updated = buildSalesReturn({ grandTotal: 40, status: "Authorized" });
    vi.mocked(salesReturnService.authorize).mockResolvedValue(updated);
    const onAuthorized = vi.fn();
    const { container } = render(<I18nProvider><AuthorizeSalesReturnModal open salesReturn={buildSalesReturn({ grandTotal: 40 })} onClose={vi.fn()} onAuthorized={onAuthorized} /></I18nProvider>);
    await screen.findByDisplayValue("40");
    fireEvent.change(container.querySelector("select")!, { target: { value: "Cash" } });
    expect(salesReturnService.authorize).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Autorizar" }));
    await waitFor(() => expect(onAuthorized).toHaveBeenCalledWith(updated));
    expect(salesReturnService.authorize).toHaveBeenCalledWith("sr-1", { refundAllocations: [{ method: "Cash", amount: 40 }] });
  });

  it("envía exactamente lo confirmado; rechazo no convierte crédito en efectivo y permite actualizar", async () => {
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(25));
    vi.mocked(salesReturnService.authorize).mockRejectedValue(new Error("Saldo insuficiente"));
    const { container } = renderModal(buildSalesReturn({ grandTotal: 40 }));
    await screen.findByDisplayValue("25");
    fireEvent.change(screen.getByDisplayValue("25"), { target: { value: "20" } });
    fireEvent.change(screen.getByDisplayValue("15"), { target: { value: "20" } });
    fireEvent.click(screen.getByRole("button", { name: "Autorizar" }));
    await waitFor(() => expect(salesReturnService.authorize).toHaveBeenCalledWith("sr-1", { refundAllocations: [
      { method: "ReceivableCredit", amount: 20 }, { method: "Cash", amount: 20 },
    ] }));
    await screen.findByRole("button", { name: "Reintentar consulta" });
    expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(true);
    vi.mocked(receivableLookupFacade.byInvoice).mockResolvedValue(receivable(5));
    fireEvent.click(screen.getByRole("button", { name: "Reintentar consulta" }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Autorizar" }).hasAttribute("disabled")).toBe(false));
    expect(Array.from(container.querySelectorAll(".sr-refund-row input")).map(e => (e as HTMLInputElement).value)).toEqual(["20", "20"]);
    expect(salesReturnService.authorize).toHaveBeenCalledTimes(1);
  });
});
