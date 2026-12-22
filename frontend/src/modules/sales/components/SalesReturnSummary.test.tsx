// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { act, render, cleanup, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SalesReturnSummary } from "./SalesReturnSummary";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import type {
  SalesReturnDetailDto,
  SalesReturnDto,
} from "../api/salesReturnService";

// B05 — permisos efectivos de la sesión (vacío salvo que la prueba los conceda).
const granted = new Set<string>();
vi.mock("../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));

// SALES-DS-MONEY-12 — todas las columnas/filas de este resumen migraron de
// formatMoney a ZHMoneyValue con currencySymbol="" (el resumen nunca mostró
// "$" — se preserva el texto visible exacto).

function buildLine(overrides: Partial<SalesReturnDetailDto> = {}): SalesReturnDetailDto {
  return {
    id: "line-1",
    originalInvoiceDetailId: "od-1",
    itemId: "item-1",
    description: "Producto X",
    snapshotSku: "SKU-1",
    snapshotItemName: "Producto X",
    warehouseId: "wh-1",
    uomCode: "UND",
    quantity: 2,
    unitPrice: 10,
    discountPct: 0,
    discountAmount: 0,
    vatCode: "10",
    vatRate: 15,
    vatAmount: 3,
    iceCode: null,
    iceRate: 0,
    iceAmount: 0,
    lineSubtotal: 20,
    taxableBase: 20,
    taxInclusiveTotal: 23,
    isFrozen: true,
    ...overrides,
  };
}

function buildSalesReturn(
  overrides: Partial<SalesReturnDto> = {},
): SalesReturnDto {
  return {
    id: "sr-1",
    salesInvoiceId: "inv-1",
    customerId: "cust-1",
    returnNumber: "DEV-001",
    reason: "Producto defectuoso",
    status: "Authorized",
    subtotal: 100,
    totalVat: 15,
    totalIce: 0,
    totalIrbpnr: 0,
    totalDiscount: 5,
    grandTotal: 110,
    lines: [buildLine()],
    refundAllocations: [{ id: "ra-1", method: "Cash", amount: 110, customerAdvanceId: null }],
    createdAt: "2026-07-01T00:00:00Z",
    updatedAt: null,
    ...overrides,
  };
}

afterEach(() => {
  cleanup();
  granted.clear();
});

describe("SalesReturnSummary — totales migrados a ZHMoneyValue (SALES-DS-MONEY-12)", () => {
  it("la fila de línea (P. unitario/IVA/ICE/Total línea) usa ZHMoneyValue sin símbolo de moneda", () => {
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn()} />,
    );

    const cells = container.querySelectorAll(
      ".sr-lines-table .zh-table-cell--num .zh-money-value",
    );
    expect(cells.length).toBeGreaterThan(0);
    const texts = Array.from(cells).map((c) => c.textContent);
    expect(texts).toContain("10.00");
    expect(texts).toContain("3.00");
    expect(texts).toContain("23.00");
  });

  it('"Total a reembolsar" usa ZHMoneyValue con el valor del grandTotal', () => {
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn({ grandTotal: 110 })} />,
    );

    const grandRow = container.querySelector(".sr-totals-grid__grand");
    const moneyValue = grandRow?.querySelector(".zh-money-value");
    expect(moneyValue).toBeTruthy();
    expect(moneyValue?.textContent).toBe("110.00");
  });

  it("el descuento se muestra con el signo - seguido de ZHMoneyValue", () => {
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn({ totalDiscount: 5 })} />,
    );

    const rows = container.querySelectorAll(".zh-summary-grid__value");
    const discountRow = Array.from(rows).find((r) =>
      r.textContent?.startsWith("-"),
    );
    expect(discountRow).toBeTruthy();
    expect(discountRow?.querySelector(".zh-money-value")?.textContent).toBe(
      "5.00",
    );
  });

  it("la asignación de reembolso usa ZHMoneyValue", () => {
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({
          refundAllocations: [{ id: "ra-1", method: "Cash", amount: 110, customerAdvanceId: null }],
        })}
      />,
    );

    const table = Array.from(
      container.querySelectorAll("table.table--neutral"),
    ).find((t) => t.textContent?.includes("Efectivo (Caja)"));
    const moneyValue = table?.querySelector(".zh-money-value");
    expect(moneyValue).toBeTruthy();
    expect(moneyValue?.textContent).toBe("110.00");
  });

  it("muestra crédito CxC y anticipo del cliente como destinos independientes", () => {
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({
          refundAllocations: [
            { id: "ra-1", method: "ReceivableCredit", amount: 60, customerAdvanceId: null },
            { id: "ra-2", method: "CustomerAdvance", amount: 50, customerAdvanceId: null },
          ],
        })}
      />,
    );

    expect(container.textContent).toContain("Crédito a Cuenta por Cobrar");
    expect(container.textContent).toContain("Anticipo del cliente");
    expect(container.textContent).not.toContain("Efectivo (Caja)");
  });

  it("B05 presenta la liquidación persistida: reducción de CxC y anticipo generado con su importe", () => {
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({
          refundAllocations: [
            { id: "ra-1", method: "ReceivableCredit", amount: 60, customerAdvanceId: null },
            { id: "ra-2", method: "CustomerAdvance", amount: 50, customerAdvanceId: null },
          ],
        })}
      />,
    );

    expect(container.textContent).toContain("Liquidación de la devolución");
    const rows = Array.from(container.querySelectorAll("tbody tr")).map((r) => r.textContent);
    expect(rows).toContain(
      "Crédito a Cuenta por CobrarReduce el saldo de la cuenta por cobrar de la factura60.00",
    );
    expect(rows).toContain("Anticipo del clienteGenera un anticipo a favor del cliente50.00");
  });

  const withAdvance = () =>
    buildSalesReturn({
      refundAllocations: [
        { id: "ra-1", method: "ReceivableCredit", amount: 60, customerAdvanceId: null },
        { id: "ra-2", method: "CustomerAdvance", amount: 50, customerAdvanceId: "adv-9" },
      ],
    });

  it("B05 con finance.view enlaza el anticipo generado identificado por el servidor", () => {
    granted.add("finance.view");
    render(
      <MemoryRouter>
        <SalesReturnSummary salesReturn={withAdvance()} />
      </MemoryRouter>,
    );

    const links = screen.getAllByRole("link", { name: "Ver anticipo" });
    expect(links).toHaveLength(1);
    expect(links[0].getAttribute("href")).toBe("/finance/customer-advances/adv-9");
  });

  it("B05 sin finance.view o sin identificador no enlaza el anticipo", () => {
    const { container } = render(
      <MemoryRouter>
        <SalesReturnSummary salesReturn={withAdvance()} />
      </MemoryRouter>,
    );
    expect(screen.queryByRole("link")).toBeNull();
    expect(container.textContent).toContain("Genera un anticipo a favor del cliente");
    cleanup();

    granted.add("finance.view");
    render(
      <MemoryRouter>
        <SalesReturnSummary
          salesReturn={buildSalesReturn({
            refundAllocations: [
              { id: "ra-2", method: "CustomerAdvance", amount: 50, customerAdvanceId: null },
            ],
          })}
        />
      </MemoryRouter>,
    );
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("no hay estilos inline en ningún valor monetario del resumen", () => {
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn()} />,
    );

    container.querySelectorAll(".zh-money-value").forEach((el) => {
      expect(el.getAttribute("style")).toBeNull();
    });
  });
});

describe("SalesReturnSummary — precisión de línea (ERP-PRECISION-FRONTEND-06B)", () => {
  it("cantidad usa quantityDecimals y P. unitario usa salesUnitPriceDecimals; IVA/total siguen en moneyDecimals", () => {
    setPrecisionPolicyForTests({
      ...TEST_PRECISION_POLICY,
      quantityDecimals: 6,
      salesUnitPriceDecimals: 4,
    });
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({
          lines: [buildLine({ quantity: 1.234567, unitPrice: 12.3457, vatAmount: 3, taxInclusiveTotal: 23 })],
        })}
      />,
    );

    const row = container.querySelector(".sr-lines-table tbody tr");
    const texts = Array.from(row?.querySelectorAll("td") ?? []).map((td) => td.textContent);
    expect(texts).toContain("1.234567");
    expect(texts).toContain("12.3457");
    expect(texts).toContain("3.00");
    expect(texts).toContain("23.00");
  });

  it("con quantityDecimals=0 la cantidad se muestra sin decimales", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 0 });
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({ lines: [buildLine({ quantity: 3 })] })}
      />,
    );

    const row = container.querySelector(".sr-lines-table tbody tr");
    const texts = Array.from(row?.querySelectorAll("td") ?? []).map((td) => td.textContent);
    expect(texts).toContain("3");
  });
});

describe("SalesReturnSummary — cantidad reactiva sin remount (ZH-DESIGN-SYSTEM-PRECISION-04E)", () => {
  it("la cantidad (texto compuesto con usePrecisionDecimals) reacciona A → B; sin símbolo $", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 });
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn({ lines: [buildLine({ quantity: 1.5 })] })} />,
    );
    const cells = () =>
      Array.from(container.querySelectorAll(".sr-lines-table tbody tr td")).map((td) => td.textContent);
    expect(cells()).toContain("1.50");

    act(() => setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4 }));
    expect(cells()).toContain("1.5000");
    expect(container.querySelector(".sr-lines-table")?.textContent).not.toContain("$");
  });
});

describe("SalesReturnSummary — IRBPNR en el resumen fiscal (ADR-053)", () => {
  const label = (container: HTMLElement, text: string) =>
    Array.from(container.querySelectorAll(".zh-summary-grid__label")).find((l) => l.textContent === text);

  it("NC-004: subtotal 5.98, descuento 0.24, IVA 0.74, ICE 0.20, IRBPNR 0.02, total 6.70", () => {
    const { container } = render(
      <SalesReturnSummary
        salesReturn={buildSalesReturn({
          subtotal: 5.98, totalDiscount: 0.24, totalVat: 0.74, totalIce: 0.2, totalIrbpnr: 0.02, grandTotal: 6.7,
        })}
      />,
    );
    const values = Array.from(container.querySelectorAll(".zh-summary-grid__value .zh-money-value")).map(
      (el) => el.textContent,
    );
    expect(values).toEqual(["5.98", "0.24", "0.74", "0.20", "0.02", "6.70"]);
    expect(label(container, "IRBPNR")?.nextElementSibling?.textContent).toBe("0.02");
  });

  it("borrador sin IRBPNR no muestra la fila", () => {
    const { container } = render(
      <SalesReturnSummary salesReturn={buildSalesReturn({ status: "Draft", totalIrbpnr: 0 })} />,
    );
    expect(label(container, "IRBPNR")).toBeUndefined();
  });
});
