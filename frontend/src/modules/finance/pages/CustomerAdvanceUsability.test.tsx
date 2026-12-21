// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import {
  ADVANCE,
  receivable,
  resetCatalogs,
} from "../testing/customerAdvanceFixtures";
import type { CustomerAdvanceDto } from "../api/customerAdvanceService";

/**
 * Saldo utilizable (SALES-RETURN-CUSTOMER-ADVANCE-01 B02): la UI solo ofrece consumir la parte
 * utilizable y nunca anular ni revertir el ingreso de un saldo originado por devolución.
 */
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
vi.mock("../../sales/facades/customerPickerFacade", () => ({
  CustomerPicker: ({ onChange }: { onChange: (c: { id: string }) => void }) => (
    <button type="button" onClick={() => onChange({ id: "cust-1" })}>
      elegir cliente
    </button>
  ),
}));
vi.mock("../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), confirm: vi.fn() },
}));

import { message } from "../../../lib/messages";
import { customerAdvanceService } from "../api/customerAdvanceService";
import { receivableService } from "../api/receivableService";
import { AccountsReceivablePage } from "./AccountsReceivablePage";
import { CustomerAdvanceDetailPage } from "./CustomerAdvanceDetailPage";

const grant = (...keys: string[]) => keys.forEach((k) => granted.add(k));
const query = (name: string | RegExp) => screen.queryByRole("button", { name });

const SALES_RETURN_ADVANCE: CustomerAdvanceDto = {
  ...ADVANCE,
  origin: "SalesReturn",
  paymentMethodId: null,
  companyBankAccountId: null,
  cashRegisterId: null,
  externalReference: null,
  salesInvoiceId: "inv-1",
  salesReturnId: "ret-1",
  creditNoteDocumentNumber: "001-001-000000010",
  movements: [
    {
      id: "m1",
      movementType: "SalesReturnCredit",
      amount: 100,
      lineNumber: 0,
      operationId: "op-m1",
      branchId: "br-1",
      effectiveDate: ADVANCE.advanceDate,
      evidenceDate: null,
      reason: null,
      reference: "001-001-000000010",
      receivableId: null,
      installmentId: null,
      reversalOfMovementId: null,
      cashSessionId: null,
      cashMovementId: null,
      createdByUserId: "user-1",
      createdAtUtc: "2026-11-20T10:00:00Z",
      salesInvoiceId: null,
    },
  ],
};

const at = (path: string) =>
  render(
    <I18nProvider>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route
            path="/finance/customer-advances/:id"
            element={<CustomerAdvanceDetailPage />}
          />
          <Route
            path="/finance/receivables"
            element={<AccountsReceivablePage />}
          />
        </Routes>
      </MemoryRouter>
    </I18nProvider>,
  );

beforeEach(() => {
  granted.clear();
  grant(
    "masterdata.businesspartners.view",
    "treasury.banks.accounts.view",
    "caja.view",
    "sales.view",
  );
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

describe("CustomerAdvanceDetailPage — saldo por devolución", () => {
  it.each([
    [0, false],
    [100, true],
  ])(
    "con utilizable %s: consumir = %s; nunca anular ni revertir el ingreso",
    async (usableAmount, canConsume) => {
      grant(
        ...["create", "apply", "reverse", "refund"].map(
          (a) => `finance.customer-advances.${a}`,
        ),
      );
      vi.mocked(customerAdvanceService.getById).mockResolvedValue({
        ...SALES_RETURN_ADVANCE,
        usableAmount,
      });
      at("/finance/customer-advances/adv-1");
      await screen.findByText("Movimientos");

      expect(!!query("Aplicar anticipo")).toBe(canConsume);
      expect(!!query("Devolver dinero")).toBe(canConsume);
      expect(query("Revertir ingreso")).toBeNull();
      expect(query("Anulación administrativa")).toBeNull();
      expect(screen.getByText("Crédito por devolución de venta")).toBeTruthy();
    },
  );
});

describe("AccountsReceivablePage — saldo utilizable", () => {
  it.each([
    [0, false],
    [40, true],
  ])(
    "con saldo financiero 40 y utilizable %s: aplicar = %s",
    async (usableAmount, canApply) => {
      vi.mocked(customerAdvanceService.balance).mockResolvedValue({
        customerId: "cust-1",
        currencyCode: "USD",
        availableAmount: 40,
        usableAmount,
      });
      vi.mocked(customerAdvanceService.byReceivable).mockResolvedValue([]);
      vi.mocked(customerAdvanceService.list).mockResolvedValue({
        items: [],
        total: 0,
        page: 1,
        pageSize: 100,
      });
      grant("finance.view", "finance.customer-advances.apply");
      at("/finance/receivables");
      fireEvent.click(
        await screen.findByRole("button", { name: /^Acciones de factura/ }),
      );
      fireEvent.click(screen.getByRole("menuitem", { name: "Anticipos" }));

      const row = (
        await screen.findByText("Saldo disponible del cliente en anticipos")
      ).parentElement!;
      await waitFor(() => expect(row.textContent).not.toContain("—"));
      expect(row.textContent).toContain(canApply ? "40" : "0");
      expect(!!query("Aplicar anticipo")).toBe(canApply);
    },
  );
});
