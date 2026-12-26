// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import { I18nProvider } from "../../../../i18n/i18n";

vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: { stock: vi.fn() },
}));

import { salesOrderService } from "../api/salesOrderService";
import { useSalesOrderStock } from "../hooks/useSalesOrderStock";
import { SalesOrderStockValue } from "./SalesOrderStockValue";

interface Line {
  itemId: string;
  warehouseId: string | null;
  packagingLevelId: string | null;
}

/** Misma combinación que usa el editor de líneas del pedido. */
function Harness({ lines }: { lines: Line[] }) {
  const stock = useSalesOrderStock(lines);
  return (
    <>
      {lines.map((line, index) => (
        <div key={index} data-testid={`line-${index}`}>
          <SalesOrderStockValue
            stock={stock(index)}
            presentationName={line.packagingLevelId ? "Caja x12" : "Unidad"}
            baseName="Unidad"
          />
        </div>
      ))}
    </>
  );
}

const view = (lines: Line[]) =>
  render(
    <I18nProvider>
      <Harness lines={lines} />
    </I18nProvider>,
  );

const PRODUCT = { itemId: "p", warehouseId: "w1", packagingLevelId: null };

beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

describe("Existencia informativa de las líneas del pedido (F1-B)", () => {
  it("muestra la disponibilidad oficial en unidad base y las presentaciones completas; un servicio no muestra nada", async () => {
    vi.mocked(salesOrderService.stock).mockResolvedValue([
      { status: "Available", quantity: 2.5, uomCode: "CAJA", baseQuantity: "30", baseUomCode: "UNIT" },
      { status: "NotTracked", quantity: null, uomCode: null, baseQuantity: null, baseUomCode: null },
    ]);
    view([{ ...PRODUCT, packagingLevelId: "box" }, { itemId: "s", warehouseId: null, packagingLevelId: null }]);

    await waitFor(() => expect(screen.getByTestId("line-0").textContent).toContain("Caja x12"));
    const line = screen.getByTestId("line-0");
    expect(line.textContent).toMatch(/30[.,]?\d* Unidad · presentaciones completas: 2[.,]5\d* Caja x12/);
    expect(line.querySelector("[data-stock-state]")?.getAttribute("data-stock-state")).toBe("available");
    expect(line.querySelector(".badge")).toBeNull();
    expect(screen.getByTestId("line-1").textContent).toBe("");
    expect(salesOrderService.stock).toHaveBeenCalledWith([
      { itemId: "p", warehouseId: "w1", packagingLevelId: "box" },
      { itemId: "s", warehouseId: null, packagingLevelId: null },
    ]);
  });

  it("un error de consulta se informa como no disponible, nunca como cero", async () => {
    vi.mocked(salesOrderService.stock).mockRejectedValue(new Error("500"));
    view([PRODUCT]);

    await waitFor(() => expect(screen.getByTestId("line-0").textContent).toContain("no disponible"));
    expect(screen.getByTestId("line-0").textContent).not.toMatch(/\b0\b/);
  });

  it("al cambiar bodega o presentación vuelve a consultar y no muestra el dato anterior", async () => {
    vi.mocked(salesOrderService.stock).mockResolvedValueOnce([
      { status: "Available", quantity: 7, uomCode: "UNIT", baseQuantity: "7", baseUomCode: "UNIT" },
    ]);
    const { rerender } = view([PRODUCT]);
    await waitFor(() => expect(screen.getByTestId("line-0").textContent).toMatch(/7/));

    vi.mocked(salesOrderService.stock).mockReturnValueOnce(new Promise(() => undefined));
    rerender(
      <I18nProvider>
        <Harness lines={[{ ...PRODUCT, warehouseId: "w2" }]} />
      </I18nProvider>,
    );

    expect(screen.getByTestId("line-0").textContent).toContain("consultando");
    await waitFor(() =>
      expect(salesOrderService.stock).toHaveBeenLastCalledWith([
        { itemId: "p", warehouseId: "w2", packagingLevelId: null },
      ]),
    );
  });
});

// INVENTORY-AVAILABILITY-SSOT-02 — misma representación de disponibilidad que el POS.
describe("Disponibilidad oficial de las líneas del pedido (SSOT-02)", () => {
  it("cero y negativo se diferencian y conservan el saldo base real", async () => {
    vi.mocked(salesOrderService.stock).mockResolvedValue([
      { status: "Available", quantity: 0, uomCode: "UNIT", baseQuantity: "0", baseUomCode: "UNIT" },
      { status: "Available", quantity: -0.42, uomCode: "CAJA", baseQuantity: "-5", baseUomCode: "UNIT" },
    ]);
    view([PRODUCT, { ...PRODUCT, packagingLevelId: "box" }]);

    await waitFor(() => expect(screen.getByTestId("line-0").textContent).toContain("Sin stock"));
    const zero = screen.getByTestId("line-0");
    const negative = screen.getByTestId("line-1");
    expect(zero.querySelector("[data-stock-state]")?.getAttribute("data-stock-state")).toBe("zero");
    expect(zero.textContent).not.toContain("presentaciones completas");
    expect(negative.querySelector("[data-stock-state]")?.getAttribute("data-stock-state")).toBe("negative");
    expect(negative.textContent).toContain("Disponibilidad negativa");
    expect(negative.textContent).toMatch(/-5[.,]?\d* Unidad\s*Disponibilidad negativa · presentaciones completas: -0[.,]42\d* Caja x12/);
  });

  it("una línea no determinable se informa como no disponible y la carga como consultando", async () => {
    vi.mocked(salesOrderService.stock).mockResolvedValue([
      { status: "Unavailable", quantity: null, uomCode: null, baseQuantity: null, baseUomCode: null },
    ]);
    view([PRODUCT]);

    expect(screen.getByTestId("line-0").textContent).toContain("consultando");
    await waitFor(() => expect(screen.getByTestId("line-0").textContent).toContain("no disponible"));
    expect(screen.getByTestId("line-0").querySelector("[data-stock-state]")).toBeNull();
  });
});
