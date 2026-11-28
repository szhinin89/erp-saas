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
    expect(screen.getAllByText("Borrador").length).toBeGreaterThan(0);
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

  it("filtra en el servidor por estado", async () => {
    view();
    await screen.findByText("PED-00000001");

    fireEvent.change(screen.getByLabelText("Estado"), { target: { value: "Cancelled" } });

    await waitFor(() =>
      expect(salesOrderService.list).toHaveBeenLastCalledWith(1, 25, { status: "Cancelled" }),
    );
  });

  it("informa el error y permite reintentar", async () => {
    vi.mocked(salesOrderService.list).mockRejectedValueOnce(new Error("sin red"));
    view();

    fireEvent.click(await screen.findByRole("button", { name: "Reintentar" }));

    expect(await screen.findByText("PED-00000001")).toBeTruthy();
  });
});
