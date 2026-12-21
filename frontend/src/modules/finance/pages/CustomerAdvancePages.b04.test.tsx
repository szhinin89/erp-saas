// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import { ADVANCE, receivable, resetCatalogs } from "../testing/customerAdvanceFixtures";
import type { CustomerAdvanceDto } from "../api/customerAdvanceService";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — historial del anticipo: factura vinculada a la aplicación
// directa y a su reverso. Mismos dobles que CustomerAdvancePages.test.tsx.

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
// Número de la factura de las aplicaciones directas (sales.view).
vi.mock("../../sales/facades/salesLookupFacade", () => ({
  salesLookupFacade: { getById: vi.fn() },
}));
vi.mock("../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), confirm: vi.fn() },
}));

import { message } from "../../../lib/messages";
import { customerAdvanceService } from "../api/customerAdvanceService";
import { receivableService } from "../api/receivableService";
import { salesLookupFacade } from "../../sales/facades/salesLookupFacade";
import { CustomerAdvanceDetailPage } from "./CustomerAdvanceDetailPage";

/** Permisos de las API de los selectores (mismos que CustomerAdvancePages.test.tsx). */
const LOOKUPS = [
  "masterdata.businesspartners.view",
  "treasury.banks.accounts.view",
  "caja.view",
  "sales.view",
];

const movement = (id: string, movementType: string, extra: Record<string, unknown> = {}) => ({
  id,
  movementType,
  amount: 10,
  lineNumber: 0,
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
  ...extra,
});

const detail = (overrides: Partial<CustomerAdvanceDto> = {}): CustomerAdvanceDto => ({
  ...ADVANCE,
  movements: [movement("m1", "Received", { amount: 100 }) as never],
  ...overrides,
});

const open = async (advance: CustomerAdvanceDto) => {
  vi.mocked(customerAdvanceService.getById).mockResolvedValue(advance);
  render(
    <I18nProvider>
      <MemoryRouter initialEntries={["/finance/customer-advances/adv-1"]}>
        <Routes>
          <Route path="/finance/customer-advances/:id" element={<CustomerAdvanceDetailPage />} />
        </Routes>
      </MemoryRouter>
    </I18nProvider>,
  );
  await screen.findByText("Movimientos");
};

beforeEach(() => {
  granted.clear();
  LOOKUPS.forEach((k) => granted.add(k));
  resetCatalogs();
  vi.mocked(message.confirm).mockResolvedValue(true);
  vi.mocked(receivableService.list).mockResolvedValue({
    items: [receivable()],
    total: 1,
    page: 1,
    pageSize: 100,
  });
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("CustomerAdvanceDetailPage — aplicación directa a facturas (B04)", () => {
  it("B04 muestra la factura vinculada en la aplicación directa y en su reverso", async () => {
    vi.mocked(salesLookupFacade.getById).mockResolvedValue({
      id: "inv-1",
      invoiceNumber: "001-001-000000045",
    } as never);
    await open(
      detail({
        movements: [
          movement("m1", "Received", { amount: 100 }),
          movement("ia", "InvoiceApplication", { amount: 30, salesInvoiceId: "inv-1" }),
          movement("ri", "ReversalOfInvoiceApplication", {
            amount: 30,
            salesInvoiceId: "inv-1",
            reversalOfMovementId: "ia",
            reason: "Anulación",
            reference: "001-001-000000045",
          }),
        ] as never,
      }),
    );

    expect(await screen.findAllByText("Factura 001-001-000000045")).toHaveLength(2);
    expect(screen.getAllByText("Aplicación a factura").length).toBeGreaterThan(0);
    expect(screen.getAllByText("Reverso de aplicación a factura (anulación)").length).toBeGreaterThan(0);
    expect(salesLookupFacade.getById).toHaveBeenCalledTimes(1);
    expect(salesLookupFacade.getById).toHaveBeenCalledWith("inv-1");
  });

  it("B04 sin sales.view no consulta la factura e indica que no está disponible", async () => {
    granted.delete("sales.view");
    await open(
      detail({
        movements: [
          movement("m1", "Received", { amount: 100 }),
          movement("ia", "InvoiceApplication", { amount: 30, salesInvoiceId: "inv-1" }),
        ] as never,
      }),
    );

    expect(screen.getAllByText("Factura no disponible").length).toBeGreaterThan(0);
    expect(salesLookupFacade.getById).not.toHaveBeenCalled();
  });
});
