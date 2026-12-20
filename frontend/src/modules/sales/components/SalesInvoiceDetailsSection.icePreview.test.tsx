// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, render } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import type { SalesInvoiceDetailDto } from "../api/salesService";
import type { SalesOrderCalculatedLineDto } from "../orders/api/salesOrderService";

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

function renderLine(
  calculatedLine: SalesOrderCalculatedLineDto | null,
  backendLine?: SalesInvoiceDetailDto,
  readOnly = false,
) {
  return render(
    <MemoryRouter>
      <SalesInvoiceDetailsSection
        lines={[{ _key: 1, description: "Producto", quantity: 1, unitPrice: 100,
          discountPct: 0, vatCode: "15", iceCode: "ICE10" }]}
        backendLines={backendLine ? [backendLine] : undefined}
        readOnly={readOnly}
        disabled={readOnly}
        onRemoveLine={vi.fn()}
        onUpdateLine={vi.fn()}
        onAddItemLine={vi.fn()}
        onUpdateLineWarehouse={vi.fn()}
        warehouses={[]}
        selectedWarehouseId=""
        onWarehouseChange={vi.fn()}
        vatRates={{ "15": 15 }}
        calculatedLines={[calculatedLine]}
      />
    </MemoryRouter>,
  );
}

function amounts(container: HTMLElement) {
  return {
    subtotals: Array.from(
      container.querySelectorAll(".sf-product__subtotal-value"),
      (el) => el.textContent,
    ),
    total: container.querySelector(".sf-product__total-amount")?.textContent ?? "",
  };
}

const serverLine: SalesOrderCalculatedLineDto = {
  discountAmount: "0",
  quantityInBaseUom: "1",
  taxableBase: "100",
  taxInclusiveTotal: "126.5",
  taxes: [
    { taxCode: "2", taxRateCode: "4", taxName: "IVA", rate: 15, taxableBase: "100", taxAmount: "16.5" },
    { taxCode: "3", taxRateCode: "ICE10", taxName: "ICE", rate: 10, taxableBase: "100", taxAmount: "10" },
  ],
};

describe("ADR-053 — importes de línea con ICE calculados por el servidor", () => {
  it("muestra base, IVA y total de la línea tal como los calcula el servidor (ICE incluido)", () => {
    const { container } = renderLine(serverLine);
    expect(amounts(container)).toEqual({
      subtotals: ["$100.00", "$16.50"],
      total: "$126.50",
    });
  });

  it("sin resultado vigente del servidor no muestra importes provisionales", () => {
    const { container } = renderLine(null);
    expect(amounts(container).total).not.toMatch(/[0-9]/);
    expect(container.textContent).not.toContain("126.50");
  });

  it("en edición no reutiliza el snapshot persistido: el reparto depende del documento completo", () => {
    const backendLine = {
      taxableBase: "200", iceAmount: "20", vatAmount: "33", taxInclusiveTotal: "253",
    } as SalesInvoiceDetailDto;
    const { container } = renderLine(serverLine, backendLine);
    expect(amounts(container).total).toBe("$126.50");
  });

  it("en consulta muestra los importes persistidos, nunca un recálculo", () => {
    const backendLine = {
      taxableBase: "200", iceAmount: "20", vatAmount: "33", taxInclusiveTotal: "253",
    } as SalesInvoiceDetailDto;
    const { container } = renderLine(serverLine, backendLine, true);
    expect(amounts(container)).toEqual({ subtotals: ["$200.00", "$33.00"], total: "$253.00" });
  });
});
