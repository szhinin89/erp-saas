// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

const granted = new Set<string>();
vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: {
    invoices: vi.fn(),
    previewInvoice: vi.fn(),
    createInvoice: vi.fn(),
    releaseInvoice: vi.fn(),
  },
}));
vi.mock("../../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn() },
}));
const navigate = vi.fn();
vi.mock("react-router-dom", async (importOriginal) => ({
  ...(await importOriginal<typeof import("react-router-dom")>()),
  useNavigate: () => navigate,
}));

import {
  salesOrderService,
  type SalesOrderBillingDto,
  type SalesOrderDto,
  type SalesOrderTotalsDto,
} from "../api/salesOrderService";
import { SalesOrderInvoicePanel } from "./SalesOrderInvoicePanel";

const TOTALS: SalesOrderTotalsDto = {
  subtotal: 24,
  totalDiscount: 0.6,
  taxableBase: 23.4,
  totalTax: 3.51,
  totalAmount: 26.91,
  taxes: [],
};

const billing = (patch: Partial<SalesOrderBillingDto> = {}): SalesOrderBillingDto => ({
  state: "None",
  invoiceId: null,
  invoiceNumber: null,
  canEdit: true,
  canCancel: true,
  operationalState: "NotInvoiced",
  ...patch,
});

const order = (patch: Partial<SalesOrderBillingDto> = {}) =>
  ({
    id: "ord-1",
    orderNumber: "PED-00000001",
    status: "Draft",
    rowVersion: 4,
    totals: TOTALS,
    billing: billing(patch),
  }) as SalesOrderDto;

const onChanged = vi.fn(() => Promise.resolve());

const view = (value: SalesOrderDto) =>
  render(
    <I18nProvider>
      <MemoryRouter>
        <SalesOrderInvoicePanel order={value} onChanged={onChanged} />
      </MemoryRouter>
    </I18nProvider>,
  );

beforeEach(() => {
  vi.clearAllMocks();
  granted.clear();
  ["sales.orders.invoice", "sales.create", "sales.view", "sales.orders.selection.release"].forEach(
    (k) => granted.add(k),
  );
  vi.mocked(salesOrderService.invoices).mockResolvedValue({ billing: billing(), links: [] });
});
afterEach(cleanup);

describe("SalesOrderInvoicePanel (F1-B)", () => {
  const sameValues = () =>
    vi.mocked(salesOrderService.previewInvoice).mockResolvedValue({
      orderTotals: TOTALS,
      currentTotals: TOTALS,
      hasDifferences: false,
      confirmationToken: "tok",
    });

  it("sin diferencias pide confirmación con número y total; Continuar crea un único borrador y lo abre", async () => {
    sameValues();
    let finish: (value: { invoiceId: string; reused: boolean }) => void = () => undefined;
    vi.mocked(salesOrderService.createInvoice).mockReturnValue(
      new Promise((resolve) => (finish = resolve)),
    );
    view(order());

    const button = screen.getByRole("button", { name: "Facturar pedido" });
    fireEvent.click(button);
    fireEvent.click(button);
    const dialog = await screen.findByRole("alertdialog");
    expect(within(dialog).getByText("Facturar pedido")).toBeTruthy();
    expect(within(dialog).getByText(/Se creará un borrador de factura/)).toBeTruthy();
    expect(within(dialog).getByText("PED-00000001")).toBeTruthy();
    expect(within(dialog).getByText(/26\.91/)).toBeTruthy();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();

    const proceed = within(dialog).getByRole("button", { name: "Continuar" });
    fireEvent.click(proceed);
    fireEvent.click(proceed);
    await waitFor(() => expect(salesOrderService.createInvoice).toHaveBeenCalledTimes(1));
    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(screen.getByRole("button", { name: "Cargando..." })).toHaveProperty("disabled", true);
    finish({ invoiceId: "inv-1", reused: false });

    await waitFor(() => expect(navigate).toHaveBeenCalledWith("/sales?invoiceId=inv-1"));
    expect(salesOrderService.previewInvoice).toHaveBeenCalledTimes(1);
    expect(salesOrderService.createInvoice).toHaveBeenCalledTimes(1);
    expect(salesOrderService.createInvoice).toHaveBeenCalledWith("ord-1", null);
  });

  it("Cancelar, Escape o cerrar la confirmación no generan ningún documento", async () => {
    sameValues();
    view(order());

    for (const dismiss of [
      (dialog: HTMLElement) =>
        fireEvent.click(within(dialog).getByRole("button", { name: "Cancelar" })),
      () => fireEvent.keyDown(document, { key: "Escape" }),
      (dialog: HTMLElement) => fireEvent.click(dialog.parentElement!),
    ]) {
      fireEvent.click(screen.getByRole("button", { name: "Facturar pedido" }));
      const dialog = await screen.findByRole("alertdialog");
      // El diálogo registra Escape y toma el foco en su efecto de apertura: se espera a que ocurra.
      await waitFor(() => expect(dialog.contains(document.activeElement)).toBe(true));
      dismiss(dialog);
      await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    }

    expect(salesOrderService.previewInvoice).toHaveBeenCalledTimes(3);
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
  });

  it("con diferencias su diálogo es la única confirmación; volver no genera nada", async () => {
    vi.mocked(salesOrderService.previewInvoice).mockResolvedValue({
      orderTotals: TOTALS,
      currentTotals: { ...TOTALS, totalTax: 0, totalAmount: 23.4 },
      hasDifferences: true,
      confirmationToken: "tok-2",
    });
    view(order());

    fireEvent.click(screen.getByRole("button", { name: "Facturar pedido" }));
    expect(await screen.findByText("Diferencias con el pedido")).toBeTruthy();
    expect(screen.queryByRole("alertdialog")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Volver" }));

    await waitFor(() => expect(screen.queryByText("Diferencias con el pedido")).toBeNull());
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
  });

  it("con diferencias exige confirmar los valores vigentes", async () => {
    vi.mocked(salesOrderService.previewInvoice).mockResolvedValue({
      orderTotals: TOTALS,
      currentTotals: { ...TOTALS, totalTax: 0, totalAmount: 23.4 },
      hasDifferences: true,
      confirmationToken: "tok-2",
    });
    vi.mocked(salesOrderService.createInvoice).mockResolvedValue({
      invoiceId: "inv-2",
      reused: false,
    });
    view(order());

    fireEvent.click(screen.getByRole("button", { name: "Facturar pedido" }));
    expect(await screen.findByText("Diferencias con el pedido")).toBeTruthy();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Confirmar y generar" }));

    await waitFor(() =>
      expect(salesOrderService.createInvoice).toHaveBeenCalledWith("ord-1", "tok-2"),
    );
  });

  it("un rechazo de Facturación se informa y recarga el pedido", async () => {
    vi.mocked(salesOrderService.previewInvoice).mockRejectedValue(
      new Error("No existe una caja abierta para realizar ventas."),
    );
    view(order());

    fireEvent.click(screen.getByRole("button", { name: "Facturar pedido" }));

    await waitFor(() => expect(onChanged).toHaveBeenCalled());
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Facturar pedido" })).toBeTruthy();
  });

  it("un borrador vigente se abre o se libera con motivo; no se vuelve a facturar", async () => {
    vi.mocked(salesOrderService.releaseInvoice).mockResolvedValue({ billing: billing(), links: [] });
    view(order({ state: "Draft", invoiceId: "inv-1", invoiceNumber: "DRAFT-1", canEdit: false }));

    expect(screen.queryByRole("button", { name: "Facturar pedido" })).toBeNull();
    // Factura vigente: su número y el estado interno de la venta (sin repetir el estado del pedido).
    expect(screen.getByText("DRAFT-1")).toBeTruthy();
    expect(screen.getByText("Borrador")).toBeTruthy();
    expect(screen.queryByText("Facturación en proceso")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Continuar facturación" }));
    // Abre exclusivamente el borrador vinculado: no compara ni crea otro.
    expect(navigate).toHaveBeenCalledWith("/sales?invoiceId=inv-1");
    expect(salesOrderService.previewInvoice).not.toHaveBeenCalled();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Liberar factura" }));
    const dialog = await screen.findByRole("dialog");
    fireEvent.click(within(dialog).getByRole("button", { name: "Liberar factura" }));
    expect(await screen.findByText("El motivo es obligatorio.")).toBeTruthy();
    expect(salesOrderService.releaseInvoice).not.toHaveBeenCalled();
    fireEvent.change(dialog.querySelector("textarea")!, { target: { value: "No procede" } });
    fireEvent.click(within(dialog).getByRole("button", { name: "Liberar factura" }));

    await waitFor(() =>
      expect(salesOrderService.releaseInvoice).toHaveBeenCalledWith("ord-1", "inv-1", "No procede"),
    );
    await waitFor(() => expect(onChanged).toHaveBeenCalled());
  });

  it("facturado no se libera ni se vuelve a facturar; anulado permite una nueva carga", () => {
    const invoiced = view(
      order({ state: "Invoiced", invoiceId: "inv-1", invoiceNumber: "001-001-1", canEdit: false }),
    );
    expect(screen.getByText("001-001-1")).toBeTruthy();
    // Estado interno con la terminología de Facturación: «Confirmada», nunca «Borrador».
    expect(screen.getByText("Confirmada")).toBeTruthy();
    expect(screen.queryByText("Borrador")).toBeNull();
    expect(screen.queryByText("Facturado")).toBeNull();
    expect(screen.queryByRole("button", { name: "Continuar facturación" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Ver factura" }));
    expect(navigate).toHaveBeenCalledWith("/sales?invoiceId=inv-1");
    expect(screen.queryByRole("button", { name: "Liberar factura" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Facturar pedido" })).toBeNull();
    invoiced.unmount();

    view(order({ state: "Annulled", invoiceId: "inv-1", invoiceNumber: "001-001-1", canCancel: false }));
    expect(screen.getByText("Sin factura vigente")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Facturar pedido" })).toBeTruthy();
  });

  it("sin el permiso de Facturación no se ofrece facturar ni abrir la factura", () => {
    granted.delete("sales.create");
    granted.delete("sales.view");
    view(order({ state: "Draft", invoiceId: "inv-1", invoiceNumber: "DRAFT-1", canEdit: false }));

    expect(screen.queryByRole("button", { name: "Continuar facturación" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Facturar pedido" })).toBeNull();
  });

  it("separa la factura vigente del historial de liberadas y anuladas, con motivos", async () => {
    vi.mocked(salesOrderService.invoices).mockResolvedValue({
      billing: billing(),
      links: [
        {
          invoiceId: "inv-3",
          invoiceNumber: "001-001-000000003",
          issueDate: "2026-11-28",
          invoiceStatus: "Authorized",
          linkState: "Active",
          linkedAtUtc: "2026-11-28T12:00:00Z",
          closedAtUtc: null,
          closeReason: null,
        },
        {
          invoiceId: "inv-2",
          invoiceNumber: "001-001-000000002",
          issueDate: "2026-11-28",
          invoiceStatus: "Cancelled",
          linkState: "InvoiceCancelled",
          linkedAtUtc: "2026-11-28T11:30:00Z",
          closedAtUtc: "2026-11-28T11:50:00Z",
          closeReason: null,
        },
        {
          invoiceId: "inv-1",
          invoiceNumber: "DRAFT-1",
          issueDate: "2026-11-28",
          invoiceStatus: "Draft",
          linkState: "Released",
          linkedAtUtc: "2026-11-28T10:00:00Z",
          closedAtUtc: "2026-11-28T11:00:00Z",
          closeReason: "Cliente cambia datos",
        },
      ],
    });
    view(order({ state: "Invoiced", invoiceId: "inv-3", invoiceNumber: "001-001-000000003", canEdit: false, canCancel: false }));

    const history = await screen.findByRole("region", { name: "Historial de facturas" });
    expect(within(history).getByText("Historial de facturas (2)")).toBeTruthy();
    // La vigente queda arriba, fuera del historial; el historial conserva todos los vínculos cerrados.
    expect(within(history).queryByText("001-001-000000003")).toBeNull();
    expect(screen.getByText("001-001-000000003")).toBeTruthy();
    expect(within(history).getByText("001-001-000000002")).toBeTruthy();
    expect(within(history).getByText("Factura anulada")).toBeTruthy();
    expect(within(history).getByText("Anulada")).toBeTruthy();
    expect(within(history).getByText("DRAFT-1")).toBeTruthy();
    expect(within(history).getByText("Borrador liberado")).toBeTruthy();
    expect(within(history).getByText("Cliente cambia datos")).toBeTruthy();
    expect(within(history).getByRole("button", { name: "Ver factura DRAFT-1" })).toBeTruthy();
  });
});
