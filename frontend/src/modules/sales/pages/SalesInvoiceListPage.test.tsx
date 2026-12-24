// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { renderSalesUi as render } from "../test/renderSalesUi";
import { salesInvoiceListState, salesListRow } from "../test/salesInvoiceListTestUtils";
import type { SalesInvoiceListState } from "../hooks/useSalesInvoiceList";

const useSalesInvoiceListMock = vi.fn();
vi.mock("../hooks/useSalesInvoiceList", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../hooks/useSalesInvoiceList")>()),
  useSalesInvoiceList: () => useSalesInvoiceListMock(),
}));
vi.mock("../../ride/facades/rideGenerationFacade", () => ({
  useRideActions: () => ({ ridePending: false, handleViewRide: vi.fn(), handleDownloadRide: vi.fn(), handleRegenerateRide: vi.fn() }),
}));

import { SalesInvoiceListPage } from "./SalesInvoiceListPage";

function Location() {
  const location = useLocation();
  return <p data-testid="location">{location.pathname + location.search}</p>;
}

function renderPage(state: Partial<SalesInvoiceListState>) {
  const list = salesInvoiceListState(state);
  useSalesInvoiceListMock.mockReturnValue(list);
  render(
    <MemoryRouter initialEntries={["/sales/invoices"]}>
      <Routes>
        <Route path="/sales/invoices" element={<SalesInvoiceListPage />} />
        <Route path="*" element={<Location />} />
      </Routes>
    </MemoryRouter>,
  );
  return list;
}

describe("SalesInvoiceListPage — Facturas de venta (SALES-POS-WORKSPACE-01)", () => {
  beforeEach(() => vi.clearAllMocks());
  afterEach(() => cleanup());

  it("título propio y acceso al Punto de venta", () => {
    renderPage({});
    expect(screen.getByRole("heading", { name: "Facturas de venta" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: /Punto de venta/ }));
    expect(screen.getByTestId("location").textContent).toBe("/sales");
  });

  it("reabrir una factura emitida usa la entrada existente /sales?invoiceId=", () => {
    renderPage({ items: [salesListRow({ id: "inv-1", invoiceNumber: "001-001-000000001" })] });
    fireEvent.click(screen.getByLabelText("Ver / Editar factura 001-001-000000001"));
    expect(screen.getByTestId("location").textContent).toBe("/sales?invoiceId=inv-1");
  });

  it("un borrador se reabre para reintentar su emisión por la misma entrada, sin Kardex ni RIDE", () => {
    renderPage({ items: [salesListRow({ id: "draft-1", invoiceNumber: "001-001-000000002", status: "Draft" })] });
    expect(screen.queryByLabelText(/Ver movimiento de inventario/)).toBeNull();
    expect(screen.queryByTitle("Ver RIDE")).toBeNull();
    fireEvent.click(screen.getByLabelText("Reintentar emisión de factura 001-001-000000002"));
    expect(screen.getByTestId("location").textContent).toBe("/sales?invoiceId=draft-1");
  });

  it("Kardex de una factura confirmada conserva su enlace al movimiento de inventario", () => {
    renderPage({ items: [salesListRow({ id: "inv-3", invoiceNumber: "001-001-000000003" })] });
    fireEvent.click(screen.getByLabelText("Ver movimiento de inventario de factura 001-001-000000003"));
    expect(screen.getByTestId("location").textContent).toBe("/inventory/kardex?docId=inv-3&docType=SalesInvoice");
  });

  it("paginación real con total del servidor; búsqueda, estado y Actualizar delegan en la consulta", () => {
    const list = renderPage({ items: [salesListRow()], total: 60, page: 2 });
    expect(screen.getByText("60 registros")).toBeTruthy();
    expect(screen.getByText("26")).toBeTruthy(); // N° de fila con desplazamiento de página
    const [prev, next] = Array.from(document.querySelectorAll<HTMLButtonElement>(".pg-pagination-btn"));
    fireEvent.click(next);
    expect(list.setPage).toHaveBeenCalledWith(3);
    fireEvent.click(prev);
    expect(list.setPage).toHaveBeenCalledWith(1);

    fireEvent.change(screen.getByPlaceholderText("Buscar por número o cliente..."), { target: { value: "andes" } });
    expect(list.setSearch).toHaveBeenCalledWith("andes");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "Cancelled" } });
    expect(list.setStatus).toHaveBeenCalledWith("Cancelled");
    fireEvent.click(screen.getByRole("button", { name: "Actualizar" }));
    expect(list.refresh).toHaveBeenCalledTimes(1);
  });

  it("carga en curso: no muestra el vacío ni el error", () => {
    renderPage({ loading: true });
    expect(screen.queryByText("Sin facturas registradas.")).toBeNull();
    expect(screen.queryByText("No se pudo cargar el historial de facturas.")).toBeNull();
  });
});
