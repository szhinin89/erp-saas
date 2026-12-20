// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

const granted = new Set<string>();

vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: { list: vi.fn() },
}));

import { salesOrderService } from "../api/salesOrderService";
import { SalesOrderListPage } from "./SalesOrderListPage";

const ROW = {
  id: "ord-1",
  orderNumber: "PED-00000001",
  orderDate: "2026-11-27",
  status: "Draft" as const,
  customerId: "cust-1",
  customerName: "Cliente Uno",
  customerTaxId: "1710034065",
  lineCount: 2,
  totalAmount: 54,
  billing: { state: "None" as const, invoiceId: null, invoiceNumber: null, canEdit: true, canCancel: true, operationalState: "NotInvoiced" as const },
};

const view = () =>
  render(
    <I18nProvider>
      <MemoryRouter>
        <SalesOrderListPage />
      </MemoryRouter>
    </I18nProvider>,
  );

beforeEach(() => {
  granted.clear();
  vi.mocked(salesOrderService.list).mockResolvedValue({
    items: [ROW],
    total: 1,
    page: 1,
    pageSize: 25,
  });
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("SalesOrderListPage", () => {
  it("muestra el título permanente y los pedidos con su estado", async () => {
    view();

    expect(screen.getByRole("heading", { name: "Gestión de Ventas" })).toBeTruthy();
    expect(await screen.findByText("PED-00000001")).toBeTruthy();
    expect(screen.getByText("Cliente Uno")).toBeTruthy();
    expect(screen.getAllByText("Sin facturar").length).toBeGreaterThan(0);
  });

  it("presenta el estado operativo único que devuelve el servidor, sin duplicar Borrador y Facturación", async () => {
    vi.mocked(salesOrderService.list).mockResolvedValue({
      items: [
        ROW,
        { ...ROW, id: "o2", orderNumber: "PED-2", billing: { ...ROW.billing, state: "Draft", invoiceId: "i2", invoiceNumber: "DRAFT-1", canEdit: false, canCancel: false, operationalState: "InvoicingInProgress" } },
        { ...ROW, id: "o3", orderNumber: "PED-3", billing: { ...ROW.billing, state: "Invoiced", invoiceId: "i3", invoiceNumber: "001-001-000000001", canEdit: false, canCancel: false, operationalState: "Invoiced" } },
        { ...ROW, id: "o4", orderNumber: "PED-4", billing: { ...ROW.billing, state: "Annulled", invoiceId: "i4", invoiceNumber: "001-001-000000002", canCancel: false } },
        { ...ROW, id: "o5", orderNumber: "PED-5", status: "Cancelled", billing: { ...ROW.billing, canEdit: false, canCancel: false, operationalState: "Cancelled" } },
      ] as never,
      total: 5,
      page: 1,
      pageSize: 25,
    });
    view();
    await screen.findByText("PED-3");

    const states = [...document.querySelectorAll("tbody tr")].map((row) =>
      [...row.querySelectorAll(".badge")].map((b) => b.textContent).join("|"),
    );
    expect(states).toEqual([
      "Sin facturar",
      "Facturación en proceso",
      "Facturado",
      "Sin facturar",
      "Cancelado",
    ]);
    expect(screen.getByText("001-001-000000001")).toBeTruthy();
    expect(screen.queryByText("DRAFT-1")).toBeNull();
    expect(screen.queryByText("Borrador")).toBeNull();
    expect(screen.queryByRole("columnheader", { name: "Facturación" })).toBeNull();
  });

  it("solo quien puede crear ve la acción de alta", async () => {
    view();
    await screen.findByText("PED-00000001");
    expect(screen.queryByRole("button", { name: "Nueva orden de pedido" })).toBeNull();

    cleanup();
    granted.add("sales.orders.create");
    view();
    expect(screen.getByRole("button", { name: "Nueva orden de pedido" })).toBeTruthy();
  });

  it("no ofrece acciones ni estados de fases posteriores", async () => {
    granted.add("sales.orders.create").add("sales.orders.update");
    view();
    await screen.findByText("PED-00000001");

    for (const label of [/confirm/i, /reserv/i, /prepar/i, /factur/i, /entreg/i])
      expect(screen.queryByRole("button", { name: label })).toBeNull();
    expect(screen.queryByRole("option", { name: /confirmado|cerrado/i })).toBeNull();
  });

  it("filtra en el servidor por estado operativo, sobre todo el conjunto", async () => {
    view();
    await screen.findByText("PED-00000001");

    expect(
      [...(screen.getByLabelText("Estado") as HTMLSelectElement).options].map((o) => o.textContent),
    ).toEqual(["Todos", "Sin facturar", "Facturación en proceso", "Facturado", "Cancelado"]);
    for (const state of ["InvoicingInProgress", "Invoiced", "NotInvoiced", "Cancelled"]) {
      fireEvent.change(screen.getByLabelText("Estado"), { target: { value: state } });
      await waitFor(() =>
        expect(salesOrderService.list).toHaveBeenLastCalledWith(1, 25, { state }),
      );
    }
  });

  it("informa el error y permite reintentar", async () => {
    vi.mocked(salesOrderService.list).mockRejectedValueOnce(new Error("sin red"));
    view();

    fireEvent.click(await screen.findByRole("button", { name: "Reintentar" }));

    expect(await screen.findByText("PED-00000001")).toBeTruthy();
  });
});
