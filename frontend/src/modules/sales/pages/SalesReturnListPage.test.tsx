// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import type { SalesReturnListItemDto } from "../api/salesReturnService";
import { I18nProvider } from "../../../i18n/i18n";

// SALES-DS-MONEY-12 — la columna "Total" del listado de devoluciones migró
// de formatMoney a ZHMoneyValue (decimals=dc.totalAmount, sin símbolo de
// moneda — nunca mostró "$").

const listMock = vi.fn();
vi.mock("../api/salesReturnService", async () => {
  const actual = await vi.importActual<
    typeof import("../api/salesReturnService")
  >("../api/salesReturnService");
  return {
    ...actual,
    salesReturnService: {
      ...actual.salesReturnService,
      list: (...a: unknown[]) => listMock(...a),
    },
  };
});

import { SalesReturnListPage } from "./SalesReturnListPage";

function buildItem(
  overrides: Partial<SalesReturnListItemDto> = {},
): SalesReturnListItemDto {
  return {
    id: "sr-1",
    returnNumber: "DEV-001",
    salesInvoiceId: "inv-1",
    customerId: "cust-1",
    status: "Authorized",
    lineCount: 2,
    grandTotal: 115,
    createdAt: "2026-07-01T00:00:00Z",
    creditNoteDocumentNumber: "001-001-000000001",
    invoiceNumber: "001-001-000000005",
    customerName: "Juan Pérez",
    customerTaxId: "1710034065",
    electronicStatus: "Authorized",
    ...overrides,
  };
}

function renderPage() {
  return render(
    <I18nProvider>
      <MemoryRouter>
        <SalesReturnListPage />
      </MemoryRouter>
    </I18nProvider>,
  );
}

afterEach(() => {
  cleanup();
  listMock.mockReset();
});

describe("SalesReturnListPage — columna Total migrada a ZHMoneyValue (SALES-DS-MONEY-12)", () => {
  it("la columna Total usa ZHMoneyValue sin símbolo de moneda", async () => {
    listMock.mockResolvedValue({
      items: [buildItem({ grandTotal: 115 })],
      total: 1,
      page: 1,
      pageSize: 25,
    });

    const { container } = renderPage();

    await screen.findByText("DEV-001");

    const cell = container.querySelector(
      "td.zh-text-align-right .zh-money-value",
    );
    expect(cell).toBeTruthy();
    expect(cell?.textContent).toBe("115.00");
  });

  it("no hay estilos inline en el valor migrado", async () => {
    listMock.mockResolvedValue({
      items: [buildItem()],
      total: 1,
      page: 1,
      pageSize: 25,
    });

    const { container } = renderPage();

    await screen.findByText("DEV-001");

    container.querySelectorAll(".zh-money-value").forEach((el) => {
      expect(el.getAttribute("style")).toBeNull();
    });
  });
});

describe("SalesReturnListPage — ZH-LISTING-COMPLIANCE-AUDIT-08, showRowNumber", () => {
  it('muestra "N°" como primera columna, conservando "Nro." de devolución', async () => {
    listMock.mockResolvedValue({
      items: [buildItem()],
      total: 1,
      page: 1,
      pageSize: 25,
    });

    renderPage();
    await screen.findByText("DEV-001");

    const headers = screen.getAllByRole("columnheader").map((th) => th.textContent);
    expect(headers[0]).toBe("N°");
    expect(screen.getByText("DEV-001")).toBeTruthy();

    const rows = screen.getAllByRole("row").slice(1);
    const firstCell = within(rows[0]).getAllByRole("cell")[0];
    expect(firstCell.textContent).toBe("1");
  });
});

describe("SalesReturnListPage — identificación comercial y fiscal (ADR-053)", () => {
  it("muestra NC, factura de origen, cliente con identificación y estado interno y SRI separados", async () => {
    listMock.mockResolvedValue({
      items: [
        buildItem({
          id: "sr-3",
          returnNumber: "DEV-1cef7f35e2",
          creditNoteDocumentNumber: "001-001-000000003",
          invoiceNumber: "001-001-000000011",
          electronicStatus: "Rejected",
        }),
        buildItem({
          id: "sr-4",
          returnNumber: "DEV-b57d9432b3",
          creditNoteDocumentNumber: "001-001-000000004",
          invoiceNumber: "001-001-000000012",
          electronicStatus: "Authorized",
        }),
      ],
      total: 2,
      page: 1,
      pageSize: 25,
    });

    renderPage();
    await screen.findByText("001-001-000000003");

    const headers = screen.getAllByRole("columnheader").map((th) => th.textContent);
    expect(headers).toEqual([
      "N°", "Nota de crédito", "Factura origen", "Cliente", "Fecha de creación", "Total",
      "Estado devolución", "Estado SRI", "",
    ]);
    const [nc003, nc004] = screen.getAllByRole("row").slice(1);
    expect(within(nc003).getByText("DEV-1cef7f35e2")).toBeTruthy();
    expect(within(nc003).getByText("001-001-000000011")).toBeTruthy();
    expect(within(nc003).getByText("Juan Pérez")).toBeTruthy();
    expect(within(nc003).getByText("1710034065")).toBeTruthy();
    expect(within(nc003).queryByText("cust-1")).toBeNull();
    expect(within(nc003).getByText("Autorizada")).toBeTruthy();
    expect(within(nc003).getByText("Rechazada por SRI")).toBeTruthy();
    expect(within(nc004).getByText("001-001-000000004")).toBeTruthy();
    expect(within(nc004).getByText("Autorizada por SRI")).toBeTruthy();
  });

  it("un borrador sin NC emitida conserva su referencia interna y no tiene documento electrónico", async () => {
    listMock.mockResolvedValue({
      items: [buildItem({ status: "Draft", creditNoteDocumentNumber: null, electronicStatus: "None" })],
      total: 1,
      page: 1,
      pageSize: 25,
    });

    renderPage();
    await screen.findByText("DEV-001");

    const [row] = screen.getAllByRole("row").slice(1);
    expect(within(row).getByText("Sin emitir")).toBeTruthy();
    expect(within(row).getByText("Borrador")).toBeTruthy();
    expect(within(row).getByText("Sin documento electrónico")).toBeTruthy();
  });
});
