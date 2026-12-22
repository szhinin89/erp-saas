// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { Link, MemoryRouter, Route, Routes } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import { ADVANCE, receivable, resetCatalogs } from "../testing/customerAdvanceFixtures";
import type { CustomerAdvanceDto } from "../api/customerAdvanceService";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B05) — origen, saldo financiero vs. utilizable y navegación
// documental del anticipo. Mismos dobles que CustomerAdvancePages.b04.test.tsx.

const granted = new Set<string>();

vi.mock("../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({
    isAdminRole: false,
    canShow: (key: string) => granted.has(key),
    has: (key: string) => granted.has(key),
  }),
}));
vi.mock("../api/customerAdvanceService", () => ({
  customerAdvanceService: {
    list: vi.fn(),
    getById: vi.fn(),
    balance: vi.fn(),
    byReceivable: vi.fn(),
    refund: vi.fn(),
    apply: vi.fn(),
  },
}));
vi.mock("../api/receivableService", () => ({
  receivableService: { list: vi.fn() },
}));
vi.mock("../api/bankAccountService", () => ({
  bankAccountService: { list: vi.fn() },
}));
vi.mock("../../sales/facades/paymentMethodLookupFacade", () => ({
  paymentMethodLookupFacade: { list: vi.fn() },
}));
vi.mock("../../caja/facades/cashRegisterLookupFacade", () => ({
  cashRegisterLookupFacade: { getCashRegisters: vi.fn() },
}));
vi.mock("../../session/facades/sessionBranchFacade", () => ({
  sessionBranchFacade: { listAvailable: vi.fn() },
}));
vi.mock("../../sales/facades/salesLookupFacade", () => ({
  salesLookupFacade: { getById: vi.fn() },
}));
vi.mock("../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), confirm: vi.fn() },
}));

import { customerAdvanceService } from "../api/customerAdvanceService";
import { receivableService } from "../api/receivableService";
import { salesLookupFacade } from "../../sales/facades/salesLookupFacade";
import { CustomerAdvanceDetailPage } from "./CustomerAdvanceDetailPage";
import { CustomerAdvanceListPage } from "./CustomerAdvanceListPage";

const LOOKUPS = [
  "masterdata.businesspartners.view",
  "treasury.banks.accounts.view",
  "caja.view",
  "sales.view",
];
const OPERATIONS = ["create", "apply", "reverse", "refund"].map(
  (a) => `finance.customer-advances.${a}`,
);

const movement = (id: string, movementType: string, extra: Record<string, unknown> = {}) => ({
  id,
  movementType,
  amount: 10,
  lineNumber: 1,
  operationId: `op-${id}`,
  branchId: "br-1",
  effectiveDate: ADVANCE.advanceDate,
  evidenceDate: null,
  reason: null,
  reference: null,
  receivableId: null,
  installmentId: null,
  reversalOfMovementId: null,
  cashSessionId: null,
  cashMovementId: null,
  createdByUserId: "user-1",
  createdAtUtc: "2026-11-20T10:00:00Z",
  salesInvoiceId: null,
  ...extra,
});

/** Saldo por devolución: sin medio ni destino; NC aún no autorizada (utilizable 0). */
const fromReturn = (overrides: Partial<CustomerAdvanceDto> = {}): CustomerAdvanceDto => ({
  ...ADVANCE,
  origin: "SalesReturn",
  paymentMethodId: null,
  companyBankAccountId: null,
  cashRegisterId: null,
  externalReference: null,
  note: null,
  salesInvoiceId: "inv-9",
  salesReturnId: "sr-1",
  creditNoteDocumentNumber: "001-001-000000077",
  usableAmount: 0,
  movements: [movement("m1", "SalesReturnCredit", { amount: 100 })] as never,
  ...overrides,
});

const direct = (overrides: Partial<CustomerAdvanceDto> = {}): CustomerAdvanceDto => ({
  ...ADVANCE,
  movements: [movement("m1", "Received", { amount: 100 })] as never,
  ...overrides,
});

const invoiceNumbers: Record<string, string> = {
  "inv-9": "001-001-000000009",
  "inv-1": "001-001-000000045",
};

const openDetail = async (path = "/finance/customer-advances/adv-1") => {
  render(
    <I18nProvider>
      <MemoryRouter initialEntries={[path]}>
        <Link to="/finance/customer-advances/adv-2">Otro anticipo</Link>
        <Routes>
          <Route path="/finance/customer-advances/:id" element={<CustomerAdvanceDetailPage />} />
        </Routes>
      </MemoryRouter>
    </I18nProvider>,
  );
  await screen.findByText("Movimientos");
};

const row = (label: string) => {
  const labelEl = screen
    .getAllByText(label)
    .find((el) => el.classList.contains("zh-summary-grid__label"));
  return labelEl?.parentElement as HTMLElement;
};
const query = (name: string) => screen.queryByRole("button", { name });

beforeEach(() => {
  granted.clear();
  [...LOOKUPS, ...OPERATIONS].forEach((k) => granted.add(k));
  resetCatalogs();
  vi.mocked(receivableService.list).mockResolvedValue({
    items: [receivable()],
    total: 1,
    page: 1,
    pageSize: 100,
  });
  vi.mocked(salesLookupFacade.getById).mockImplementation((id: string) =>
    invoiceNumbers[id]
      ? Promise.resolve({ id, invoiceNumber: invoiceNumbers[id] } as never)
      : Promise.reject(new Error("403")),
  );
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("CustomerAdvanceDetailPage — origen y saldos (B05)", () => {
  it("B05 anticipo directo: origen, medio y destino; sin documentos de devolución", async () => {
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(direct());
    await openDetail();

    expect(row("Origen").textContent).toContain("Ingreso directo");
    expect(row("Medio de pago")).toBeTruthy();
    expect(row("Destino")).toBeTruthy();
    expect(screen.queryByText("Factura original")).toBeNull();
    expect(screen.queryByText("Nota de crédito")).toBeNull();
    expect(screen.getByText("Saldo utilizable")).toBeTruthy();
    expect(query("Aplicar anticipo")).toBeTruthy();
  });

  it("B05 devolución con saldo financiero y utilizable 0: diferencia ambos, documentos y sin medio ni destino", async () => {
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(fromReturn());
    await openDetail();

    expect(row("Origen").textContent).toContain("Devolución de venta");
    expect(row("Saldo disponible").textContent).toContain("100.00");
    expect(row("Saldo utilizable").textContent).toContain("0.00");
    expect(
      screen.getByText(/Saldo no utilizable hasta que la nota de crédito electrónica/),
    ).toBeTruthy();
    expect(screen.queryByText("Medio de pago")).toBeNull();
    expect(screen.queryByText("Destino")).toBeNull();
    expect(row("Nota de crédito").textContent).toContain("001-001-000000077");

    const invoice = await within(row("Factura original")).findByRole("link");
    expect(invoice.textContent).toBe("Factura 001-001-000000009");
    expect(invoice.getAttribute("href")).toBe("/sales?invoiceId=inv-9");
    const salesReturn = within(row("Devolución de venta")).getByRole("link");
    expect(salesReturn.getAttribute("href")).toBe("/sales/returns/sr-1");

    // El movimiento inicial nombra su devolución de origen.
    const history = screen.getAllByRole("link", { name: "Ver devolución" });
    expect(history).toHaveLength(2);
    // Acciones condicionadas por saldo utilizable y origen.
    expect(query("Aplicar anticipo")).toBeNull();
    expect(query("Devolver dinero")).toBeNull();
    expect(query("Revertir ingreso")).toBeNull();
    expect(query("Anulación administrativa")).toBeNull();
  });

  it("B05 sin sales.view no consulta ni enlaza la factura ni la devolución", async () => {
    granted.delete("sales.view");
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(fromReturn());
    await openDetail();

    expect(row("Factura original").textContent).toContain("Factura no disponible");
    expect(row("Devolución de venta").textContent).toContain("Devolución no disponible");
    expect(screen.queryAllByRole("link")).toHaveLength(1); // solo el enlace del arnés
    expect(salesLookupFacade.getById).not.toHaveBeenCalled();
  });

  it("B05 consulta denegada de la factura: no enlaza la factura ni la devolución", async () => {
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(
      fromReturn({ salesInvoiceId: "inv-denied" }),
    );
    await openDetail();

    await waitFor(() => expect(salesLookupFacade.getById).toHaveBeenCalledWith("inv-denied"));
    expect(row("Factura original").textContent).toContain("Factura no disponible");
    expect(row("Devolución de venta").textContent).toContain("Devolución no disponible");
    expect(screen.queryByRole("link", { name: /Factura/ })).toBeNull();
  });

  it("B05 al cambiar de anticipo no conserva los documentos del anterior", async () => {
    vi.mocked(customerAdvanceService.getById).mockImplementation((id: string) =>
      Promise.resolve(
        id === "adv-1" ? fromReturn() : fromReturn({ id: "adv-2", salesInvoiceId: "inv-pending" }),
      ),
    );
    vi.mocked(salesLookupFacade.getById).mockImplementation((id: string) =>
      id === "inv-9"
        ? Promise.resolve({ id, invoiceNumber: invoiceNumbers[id] } as never)
        : new Promise(() => {}),
    );
    await openDetail();
    await screen.findByRole("link", { name: "Factura 001-001-000000009" });

    fireEvent.click(screen.getByRole("link", { name: "Otro anticipo" }));
    await waitFor(() => expect(customerAdvanceService.getById).toHaveBeenCalledWith("adv-2"));
    await screen.findByText("Movimientos");

    expect(screen.queryByText("Factura 001-001-000000009")).toBeNull();
    expect(row("Factura original").textContent).toContain("Factura no disponible");
    expect(screen.queryByRole("link", { name: "Ver devolución" })).toBeNull();
  });
});

describe("CustomerAdvanceHistory — documentos y navegación (B05)", () => {
  it("B05 columna Documento enlaza la factura de la aplicación directa y de su reversa", async () => {
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(
      direct({
        availableAmount: 100,
        movements: [
          movement("m1", "Received", { amount: 100 }),
          movement("ia", "InvoiceApplication", { amount: 30, salesInvoiceId: "inv-1" }),
          movement("ri", "ReversalOfInvoiceApplication", {
            amount: 30,
            salesInvoiceId: "inv-1",
            reversalOfMovementId: "ia",
          }),
          movement("ap", "Application", { amount: 20, receivableId: "ar-1" }),
        ] as never,
      }),
    );
    await openDetail();

    const headers = screen.getAllByRole("columnheader").map((h) => h.textContent);
    expect(headers).toContain("Documento");
    expect(headers).not.toContain("Cuenta por cobrar");
    const invoiceLinks = await screen.findAllByRole("link", { name: "Factura 001-001-000000045" });
    expect(invoiceLinks).toHaveLength(2);
    invoiceLinks.forEach((l) => expect(l.getAttribute("href")).toBe("/sales?invoiceId=inv-1"));
    // La aplicación a CxC enlaza la factura de esa CxC.
    const receivableLink = await screen.findByRole("link", { name: "F-1" });
    expect(receivableLink.getAttribute("href")).toBe("/sales?invoiceId=inv-1");
    // La reversa de la aplicación sigue disponible.
    expect(query("Revertir aplicación")).toBeTruthy();
  });

  it("B05 sin sales.view el historial conserva el movimiento sin enlaces", async () => {
    granted.delete("sales.view");
    vi.mocked(customerAdvanceService.getById).mockResolvedValue(
      direct({
        movements: [
          movement("m1", "Received", { amount: 100 }),
          movement("ia", "InvoiceApplication", { amount: 30, salesInvoiceId: "inv-1" }),
        ] as never,
      }),
    );
    await openDetail();

    expect(screen.getAllByText("Factura no disponible").length).toBeGreaterThan(0);
    expect(screen.queryAllByRole("link")).toHaveLength(1); // solo el enlace del arnés
  });
});

describe("CustomerAdvanceListPage — origen y saldo utilizable (B05)", () => {
  it("B05 distingue ingreso directo y devolución, con saldo financiero y utilizable del servidor", async () => {
    vi.mocked(customerAdvanceService.list).mockResolvedValue({
      items: [direct({ id: "adv-1" }), fromReturn({ id: "adv-2" })],
      total: 2,
      page: 1,
      pageSize: 25,
    });
    render(
      <I18nProvider>
        <MemoryRouter initialEntries={["/finance/customer-advances"]}>
          <Routes>
            <Route path="/finance/customer-advances" element={<CustomerAdvanceListPage />} />
          </Routes>
        </MemoryRouter>
      </I18nProvider>,
    );
    await screen.findAllByText("Cliente Uno");

    const headers = screen.getAllByRole("columnheader").map((h) => h.textContent);
    expect(headers.slice(1, 5)).toEqual([
      "Cliente",
      "Saldo disponible",
      "Estado",
      "Saldo utilizable",
    ]);
    const [, directRow, returnRow] = screen.getAllByRole("row");
    const directCells = within(directRow).getAllByRole("cell");
    const returnCells = within(returnRow).getAllByRole("cell");
    await waitFor(() => expect(directCells[1].textContent).toContain("Transferencia"));
    expect(directCells[1].textContent).toContain("Ingreso directo");
    expect(returnCells[1].textContent).toContain("Devolución de venta");
    expect(returnCells[1].textContent).toContain("Nota de crédito: 001-001-000000077");
    expect(returnCells[1].textContent).not.toContain("Transferencia");
    expect(returnCells[2].textContent).toContain("100.00");
    expect(returnCells[4].textContent).toContain("0.00");
  });
});
