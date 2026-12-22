// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import type { SalesReturnDto } from "../api/salesReturnService";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B05) — navegación a la factura original desde una devolución
// autorizada: solo si la factura se pudo consultar. Mismos dobles que la suite de Fase 14.
vi.mock("../components/SalesReturnInvoicePicker", () => ({ SalesReturnInvoicePicker: () => null }));
vi.mock("../components/ReturnableLinesEditor", () => ({ ReturnableLinesEditor: () => null }));
vi.mock("../components/AuthorizeSalesReturnModal", () => ({ AuthorizeSalesReturnModal: () => null }));
vi.mock("../components/SalesReturnSummary", () => ({ SalesReturnSummary: () => null }));
vi.mock("../components/SalesReturnCreditNoteSection", () => ({
  SalesReturnCreditNoteSection: () => null,
}));

const getReturnMock = vi.fn();
vi.mock("../api/salesReturnService", async () => {
  const actual =
    await vi.importActual<typeof import("../api/salesReturnService")>("../api/salesReturnService");
  return {
    ...actual,
    salesReturnService: {
      ...actual.salesReturnService,
      getById: (...a: unknown[]) => getReturnMock(...a),
    },
  };
});
const getInvoiceMock = vi.fn();
vi.mock("../api/salesService", () => ({
  salesService: { getById: (...a: unknown[]) => getInvoiceMock(...a) },
}));

import { SalesReturnFormPage } from "./SalesReturnFormPage";

const authorized: SalesReturnDto = {
  id: "return-1",
  salesInvoiceId: "invoice-1",
  customerId: "customer-1",
  returnNumber: "DEV-001",
  reason: "Producto en mal estado",
  status: "Authorized",
  subtotal: 20,
  totalVat: 3,
  totalIce: 0,
  totalIrbpnr: 0,
  totalDiscount: 0,
  grandTotal: 23,
  lines: [],
  refundAllocations: [
    { id: "ra-1", method: "CustomerAdvance", amount: 23, customerAdvanceId: "adv-9" },
  ],
  createdAt: "2026-07-30T00:00:00Z",
  updatedAt: null,
};

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={["/sales/returns/return-1"]}>
      <Routes>
        <Route path="/sales/returns/:id" element={<SalesReturnFormPage />} />
      </Routes>
    </MemoryRouter>,
  );

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("SalesReturnFormPage — factura original (B05)", () => {
  it("B05 enlaza la factura original consultada", async () => {
    getReturnMock.mockResolvedValue(authorized);
    getInvoiceMock.mockResolvedValue({
      id: "invoice-1",
      invoiceNumber: "001-001-000000045",
      issueDate: "2026-07-01",
      customerId: "customer-1",
      customerName: "Cliente Uno",
      status: "Authorized",
      lines: [],
      grandTotal: 23,
      createdAt: "2026-07-01T00:00:00Z",
      emissionType: "Electronic",
      electronicStatus: "Authorized",
    });
    renderPage();

    const link = await screen.findByRole("link", { name: "001-001-000000045" });
    expect(link.getAttribute("href")).toBe("/sales?invoiceId=invoice-1");
  });

  it("B05 sin acceso a la factura no muestra enlace", async () => {
    getReturnMock.mockResolvedValue(authorized);
    getInvoiceMock.mockRejectedValue(new Error("403"));
    renderPage();

    expect(await screen.findAllByText("invoice-1")).not.toHaveLength(0);
    expect(screen.queryByRole("link")).toBeNull();
  });
});
