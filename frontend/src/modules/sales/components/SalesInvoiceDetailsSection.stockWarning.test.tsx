// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";

// SALES-RETAIL-READY-01-FIX03 / SALES-STOCK-ACCUMULATED-PRECHECK-01 — advertencia preventiva de
// stock por grupo (producto, bodega): accumulatedStockShortages.

afterEach(() => {
  cleanup();
});

function baseLine(overrides: Partial<SalesLineFormValues>): SalesLineFormValues {
  return {
    _key: 1,
    itemId: "item-1",
    warehouseId: "wh-1",
    description: "CUBHUEVO — CUBETA DE HUEVO",
    quantity: 1,
    unitPrice: 3.5,
    vatCode: "0",
    discountPct: 0,
    iceCode: undefined,
    _sku: "CUBHUEVO",
    _name: "CUBETA DE HUEVO",
    _participatesInInventory: true,
    ...overrides,
  };
}

function renderSection(lines: SalesLineFormValues[]) {
  return render(
    <MemoryRouter>
      <SalesInvoiceDetailsSection
        lines={lines}
        // SALES-HISTORICAL-PRICING-SNAPSHOT-01: esta advertencia preventiva es de CAPTURA en
        // vivo (stock consultado al agregar el ítem, antes de guardar) — readOnly (factura ya
        // guardada) deliberadamente deja de mostrar cualquier dato de stock en vivo (incluida
        // esta advertencia), reemplazado por bodega usada + "Stock actual no consultado". Antes
        // de esta fase, este test ejercía la advertencia con readOnly=true porque loadForEdit
        // nunca poblaba _stockQty — coincidía por accidente, nunca reflejaba el flujo real.
        readOnly={false}
        disabled={false}
        onRemoveLine={vi.fn()}
        onUpdateLine={vi.fn()}
        onAddItemLine={vi.fn()}
        onUpdateLineWarehouse={vi.fn()}
        warehouses={[]}
        selectedWarehouseId=""
        onWarehouseChange={vi.fn()}
        vatRates={{ "0": 0 }}
      />
    </MemoryRouter>,
  );
}

describe("SalesInvoiceDetailsSection — advertencia de stock por línea", () => {
  it("muestra advertencia cuando la cantidad solicitada supera el stock disponible", () => {
    renderSection([
      baseLine({ quantity: 5, _stockQty: "0" }),
    ]);

    expect(screen.getByText(/Cantidad excede stock/i)).not.toBeNull();
    expect(screen.getByText(/Disponible:.*Solicitado:/i)).not.toBeNull();
  });

  it("no muestra advertencia cuando la cantidad no supera el stock disponible", () => {
    renderSection([baseLine({ quantity: 1, _stockQty: "10" })]);

    expect(screen.queryByText(/Cantidad excede stock/i)).toBeNull();
    expect(screen.queryByText(/Disponible:.*Solicitado:/i)).toBeNull();
  });

  it("no bloquea/advierte cuando el dato de stock no está disponible (undefined) — no inventa stock", () => {
    renderSection([baseLine({ quantity: 100, _stockQty: undefined })]);

    expect(screen.queryByText(/Cantidad excede stock/i)).toBeNull();
    expect(screen.queryByText(/Disponible:.*Solicitado:/i)).toBeNull();
  });
});

describe("SalesInvoiceDetailsSection — stock acumulado del mismo producto y bodega", () => {
  it("advierte en todas las líneas del grupo aunque cada una por separado quepa", () => {
    renderSection([
      baseLine({ _key: 1, quantity: 6, _stockQty: "10" }),
      baseLine({ _key: 2, quantity: 6, _stockQty: "10", discountPct: 10 }),
    ]);
    expect(screen.getAllByText("Acumulado excede stock")).toHaveLength(2);
    expect(screen.getAllByText(/Solicitado en 2 líneas: 12/)).toHaveLength(2);
  });

  it("la misma cantidad en otra bodega no acumula", () => {
    renderSection([
      baseLine({ _key: 1, quantity: 6, _stockQty: "10" }),
      baseLine({ _key: 2, quantity: 6, _stockQty: "10", warehouseId: "wh-2" }),
    ]);
    expect(screen.queryByText(/excede stock/i)).toBeNull();
  });
});
