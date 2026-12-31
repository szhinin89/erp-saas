// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

const granted = new Set<string>();

vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: {
    getById: vi.fn(),
    history: vi.fn(),
    cancel: vi.fn(),
    stock: vi.fn(),
    invoices: vi.fn(),
    previewInvoice: vi.fn(),
    createInvoice: vi.fn(),
    releaseInvoice: vi.fn(),
  },
}));
vi.mock("../../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn() },
}));

import { salesOrderService, type SalesOrderDto } from "../api/salesOrderService";
import { SalesOrderDetailPage } from "./SalesOrderDetailPage";

const ORDER: SalesOrderDto = {
  id: "ord-1",
  orderNumber: "PED-00000001",
  orderDate: "2026-11-27",
  status: "Draft",
  customerId: "cust-1",
  customerName: "Cliente Uno",
  customerTaxId: "1710034065",
  paymentTermId: "term-1",
  paymentTermName: "Contado",
  notes: null,
  totals: {
    subtotal: 60,
    totalDiscount: 0,
    taxableBase: 60,
    totalTax: 9,
    totalAmount: 69,
    taxes: [
      { taxCode: "2", taxRateCode: "4", taxName: "IVA 15%", rate: 15, taxableBase: 60, taxAmount: 9 },
    ],
  },
  rowVersion: 7,
  billing: { state: "None", invoiceId: null, invoiceNumber: null, canEdit: true, canCancel: true, operationalState: "NotInvoiced" },
  cancelledReason: null,
  cancelledAt: null,
  createdAt: "2026-11-27T10:00:00Z",
  updatedAt: null,
  lines: [
    {
      id: "line-1",
      itemId: "item-1",
      itemSku: "SKU-1",
      itemName: "Producto",
      description: "SKU-1 — Producto",
      warehouseId: "wh-1",
      warehouseName: "Principal",
      packagingLevelId: null,
      uomCode: "UNIT",
      baseUomCode: "UNIT",
      conversionFactor: 1,
      quantity: 3,
      quantityInBaseUom: "3",
      unitPrice: 20,
      discountPct: 0,
      discountAmount: "0",
      taxableBase: "60",
      taxInclusiveTotal: "69",
      taxes: [
        {
          taxCode: "2",
          taxRateCode: "4",
          taxName: "IVA 15%",
          rate: 15,
          taxableBase: "60",
          taxAmount: "9",
        },
      ],
      vatCode: "4",
      listPrice: 20,
      priceListName: "PVP",
      notes: null,
      availablePresentations: [],
    },
  ],
};

const ListUrl = () => <p>{`listado${useLocation().search}`}</p>;

const view = () =>
  render(
    <I18nProvider>
      <MemoryRouter initialEntries={["/sales/orders/ord-1"]}>
        <Routes>
          <Route path="/sales/orders/:id" element={<SalesOrderDetailPage />} />
          <Route path="/sales/orders" element={<ListUrl />} />
        </Routes>
      </MemoryRouter>
    </I18nProvider>,
  );

beforeEach(() => {
  granted.clear();
  vi.mocked(salesOrderService.getById).mockResolvedValue(ORDER);
  vi.mocked(salesOrderService.stock).mockResolvedValue([]);
  vi.mocked(salesOrderService.invoices).mockResolvedValue({ billing: ORDER.billing, links: [] });
  vi.mocked(salesOrderService.history).mockResolvedValue([
    {
      id: "audit-1",
      action: "Created",
      userName: "Operador",
      occurredAtUtc: "2026-11-27T10:00:00Z",
      reason: null,
      totalAmount: 69,
      previous: null,
      current: null,
    },
  ]);
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("SalesOrderDetailPage", () => {
  it("volver abre el listado de forma explícita, no el alta", async () => {
    view();
    fireEvent.click(await screen.findByRole("button", { name: "Volver" }));

    expect(await screen.findByText("listado?view=list")).toBeTruthy();
  });

  it("sin permiso de edición no muestra editar ni cancelar", async () => {
    view();

    expect(await screen.findByRole("heading", { name: "PED-00000001" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Editar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Cancelar pedido" })).toBeNull();
  });

  it("solo ofrece las pestañas y acciones implementadas", async () => {
    granted.add("sales.orders.update");
    view();
    await screen.findByRole("heading", { name: "PED-00000001" });

    expect(screen.getAllByRole("tab").map((tab) => tab.textContent)).toEqual([
      "Resumen",
      "Historial",
    ]);
    for (const label of [/confirm/i, /reserv/i, /prepar/i, /factur/i, /entreg/i])
      expect(screen.queryByRole("button", { name: label })).toBeNull();
  });

  it("abrir, recargar, cambiar de pestaña y volver a la ventana no generan factura", async () => {
    for (const key of [
      "sales.orders.view",
      "sales.orders.update",
      "sales.orders.invoice",
      "sales.orders.selection.release",
      "sales.view",
      "sales.create",
    ])
      granted.add(key);
    const first = view();
    expect(await screen.findByRole("button", { name: "Facturar pedido" })).toBeTruthy();

    fireEvent.click(screen.getByRole("tab", { name: "Historial" }));
    await screen.findByText("Creado");
    fireEvent.click(screen.getByRole("tab", { name: "Resumen" }));
    window.dispatchEvent(new Event("focus"));
    document.dispatchEvent(new Event("visibilitychange"));
    first.unmount();
    view();
    await screen.findByRole("button", { name: "Facturar pedido" });
    await waitFor(() => expect(salesOrderService.invoices).toHaveBeenCalledTimes(3));

    expect(salesOrderService.previewInvoice).not.toHaveBeenCalled();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
    expect(salesOrderService.releaseInvoice).not.toHaveBeenCalled();
  });

  it("un pedido facturado muestra un solo estado operativo y prioriza la factura vigente", async () => {
    granted.add("sales.view").add("sales.orders.update");
    const billing = {
      state: "Invoiced" as const,
      invoiceId: "inv-1",
      invoiceNumber: "001-001-000000001",
      canEdit: false,
      canCancel: false,
      operationalState: "Invoiced" as const,
    };
    vi.mocked(salesOrderService.getById).mockResolvedValue({ ...ORDER, billing });
    vi.mocked(salesOrderService.invoices).mockResolvedValue({ billing, links: [] });
    view();

    expect(await screen.findByText("Facturado")).toBeTruthy();
    expect(screen.getByText("001-001-000000001")).toBeTruthy();
    expect(screen.getByText("Confirmada")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Ver factura" })).toBeTruthy();
    expect(screen.queryByText("Borrador")).toBeNull();
    expect(screen.queryByRole("button", { name: "Editar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Cancelar pedido" })).toBeNull();
  });

  it("muestra el historial al abrir su pestaña", async () => {
    view();
    await screen.findByRole("heading", { name: "PED-00000001" });

    fireEvent.click(screen.getByRole("tab", { name: "Historial" }));

    expect(await screen.findByText("Creado")).toBeTruthy();
    expect(screen.getByText(/Operador/)).toBeTruthy();
  });

  it("cancelar exige motivo y envía la versión leída", async () => {
    granted.add("sales.orders.update");
    vi.mocked(salesOrderService.cancel).mockResolvedValue({
      ...ORDER,
      status: "Cancelled",
      cancelledReason: "Cliente desiste",
      rowVersion: 8,
    });
    view();
    await screen.findByRole("heading", { name: "PED-00000001" });

    fireEvent.click(screen.getByRole("button", { name: "Cancelar pedido" }));
    const dialog = screen.getByRole("dialog");
    const confirm = within(dialog).getByRole("button", { name: "Cancelar pedido" });
    fireEvent.click(confirm);
    expect(await within(dialog).findByText("El motivo es obligatorio.")).toBeTruthy();
    expect(salesOrderService.cancel).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByRole("textbox"), {
      target: { value: "Cliente desiste" },
    });
    fireEvent.click(confirm);

    await waitFor(() =>
      expect(salesOrderService.cancel).toHaveBeenCalledWith("ord-1", {
        rowVersion: 7,
        reason: "Cliente desiste",
      }),
    );
    expect(await screen.findByText("Pedido cancelado.")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Editar" })).toBeNull();
  });
});
