// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup, fireEvent, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";
import { SalesCustomerAdvancesSection } from "./SalesCustomerAdvancesSection";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — selección opcional de anticipos en la liquidación.

const granted = new Set<string>(["finance.view"]);
vi.mock("../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));

afterEach(() => {
  cleanup();
  granted.clear();
  granted.add("finance.view");
});

const ADVANCE = (id: string, usableAmount: number) => ({
  id,
  customerId: "c-1",
  customerName: "Cliente",
  branchId: "br-1",
  advanceDate: "2026-12-19",
  currencyCode: "USD",
  originalAmount: usableAmount,
  availableAmount: usableAmount,
  usableAmount,
  status: "Confirmed" as const,
  origin: "Direct" as const,
  paymentMethodId: "pm",
  companyBankAccountId: null,
  cashRegisterId: "cr",
  externalReference: null,
  salesInvoiceId: null,
  salesReturnId: null,
  creditNoteDocumentNumber: null,
});

function renderSection(overrides: Record<string, unknown> = {}) {
  const setAdvanceApplicationAmount = vi.fn();
  const ctx = withPosDerivedCtx({
    readOnly: false,
    fieldDisabled: false,
    editing: null,
    summary: { total: 80 },
    formWatch: { customerId: "c-1" },
    payments: [],
    paymentMethods: [],
    setAdvanceApplicationAmount,
    customerAdvances: {
      advances: [ADVANCE("a", 50), ADVANCE("b", 100)],
      usableById: { a: 50, b: 100 },
      loading: false,
      error: null,
      forbidden: false,
    },
    ...overrides,
  }) as SalesPageContext;
  render(
    <MemoryRouter>
      <SalesCustomerAdvancesSection ctx={ctx} />
    </MemoryRouter>,
  );
  return { setAdvanceApplicationAmount };
}

describe("SalesCustomerAdvancesSection", () => {
  it("muestra los anticipos utilizables sin preselección (importe inicial vacío)", () => {
    renderSection();
    const rows = screen.getAllByRole("listitem");
    expect(rows).toHaveLength(2);
    for (const input of screen.getAllByRole("textbox")) expect((input as HTMLInputElement).value).toBe("");
    expect(screen.queryByText(/Anticipos aplicados/)).toBeNull();
  });

  it("«Aplicar» propone el saldo utilizable sin superar el total; el importe parcial se escribe", () => {
    const { setAdvanceApplicationAmount } = renderSection();
    const rowA = screen.getAllByRole("listitem")[0];
    fireEvent.click(within(rowA).getByRole("button", { name: "Aplicar" }));
    expect(setAdvanceApplicationAmount).toHaveBeenLastCalledWith("a", 50);

    const rowB = screen.getAllByRole("listitem")[1];
    fireEvent.click(within(rowB).getByRole("button", { name: "Aplicar" }));
    expect(setAdvanceApplicationAmount).toHaveBeenLastCalledWith("b", 80);

    const input = within(rowA).getByRole("textbox");
    fireEvent.change(input, { target: { value: "12.5" } });
    fireEvent.blur(input);
    expect(setAdvanceApplicationAmount).toHaveBeenLastCalledWith("a", 12.5);
  });

  it("con varios anticipos aplicados muestra el resumen y el restante por cobrar", () => {
    renderSection({
      advanceApplications: [
        { customerAdvanceId: "a", amount: 50 },
        { customerAdvanceId: "b", amount: 10 },
      ],
    });
    expect(screen.getByText(/Anticipos aplicados/)).toBeTruthy();
    expect(screen.getByText(/Restante por cobrar/)).toBeTruthy();
  });

  it("muestra el problema de validación y permite quitar un anticipo ya no disponible", () => {
    const { setAdvanceApplicationAmount } = renderSection({
      advanceApplications: [{ customerAdvanceId: "gone", amount: 5 }],
      advanceIssue: "El importe aplicado de un anticipo supera su saldo utilizable. Corrija los anticipos aplicados.",
    });
    expect(screen.getByText(/supera su saldo utilizable/)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Quitar" }));
    expect(setAdvanceApplicationAmount).toHaveBeenCalledWith("gone", 0);
  });

  it("sin permiso informa la causa; sin cliente no muestra nada", () => {
    renderSection({
      customerAdvances: { advances: [], usableById: null, loading: false, error: null, forbidden: true },
    });
    expect(screen.getByText(/finance\.view/)).toBeTruthy();
    cleanup();
    const { container } = render(
      <MemoryRouter>
        <SalesCustomerAdvancesSection
          ctx={withPosDerivedCtx({ readOnly: false, formWatch: { customerId: "" }, summary: { total: 80 } })}
        />
      </MemoryRouter>,
    );
    expect(container.innerHTML).toBe("");
  });

  it("en lectura muestra los anticipos aplicados con el vínculo a su detalle", () => {
    renderSection({
      readOnly: true,
      editing: { advanceApplications: [{ id: "x", customerAdvanceId: "a", amount: 50 }] },
    });
    const link = screen.getByRole("link", { name: "Ver anticipo" });
    expect(link.getAttribute("href")).toBe("/finance/customer-advances/a");
  });

  it("B05 en lectura sin finance.view conserva el importe aplicado y no enlaza al anticipo", () => {
    granted.delete("finance.view");
    renderSection({
      readOnly: true,
      editing: { advanceApplications: [{ id: "x", customerAdvanceId: "a", amount: 50 }] },
    });
    const applied = screen.getByTestId("sales-advances-applied");
    expect(screen.queryByRole("link")).toBeNull();
    expect(applied.textContent).toContain("Anticipo");
    expect(applied.textContent).toContain("50.00");
  });
});
