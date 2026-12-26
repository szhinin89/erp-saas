// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { I18nProvider } from "../../../../i18n/i18n";
import { AdjustmentLineCard } from "./AdjustmentLineCard";
import { setPrecisionPolicyForTests } from "../../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../../test/precisionPolicyFixture";

/**
 * ZH-DESIGN-SYSTEM-PRECISION-03E — piloto: la cantidad declara `precision="quantity"` y el costo
 * unitario base `precision="unitCost"`; la escala sale de la PrecisionPolicy vía el Design System.
 * Callbacks (onPatch) y payload sin cambios.
 */

afterEach(() => cleanup());

type CardProps = Parameters<typeof AdjustmentLineCard>[0];

type StockBalance = CardProps["view"]["stockBalance"];

const KNOWN_10: StockBalance = { status: "known", warehouseId: "wh-1", quantity: "10", reserved: "0", available: "10" };

function renderCard(
  overrides: {
    quantity?: number;
    unitCostBase?: number | null;
    movementType?: "Ingreso" | "Egreso";
    stockBalance?: StockBalance;
    historical?: boolean;
    stockBefore?: string | null;
    stockAfter?: string | null;
    exceedsAvailable?: boolean;
  } = {},
) {
  const onPatch = vi.fn();
  const view = {
    line: {
      _key: 1,
      itemName: "Arroz",
      sku: "ARZ",
      quantity: overrides.quantity ?? 12.5,
      unitCostBase: overrides.unitCostBase ?? 0.2261,
      packagingLevelId: null,
      packagingLevels: [],
      baseUomCode: "UND",
      lineNotes: "",
      stockBalance: overrides.stockBalance ?? KNOWN_10,
      stockBefore: overrides.stockBefore ?? null,
      stockAfter: overrides.stockAfter ?? null,
    },
    stockBalance: overrides.stockBalance ?? KNOWN_10,
    uomCode: "UND",
    // ADR-053 §21 — cantidad base exacta calculada por el servidor (texto exacto).
    quantityInBaseUom: String(overrides.quantity ?? 12.5),
    insufficientStock: false,
    exceedsAvailable: overrides.exceedsAvailable ?? false,
  } as unknown as CardProps["view"];
  render(
    <I18nProvider>
      <AdjustmentLineCard
        index={0}
        view={view}
        movementType={overrides.movementType ?? "Ingreso"}
        formLocked={overrides.historical ?? false}
        historical={overrides.historical ?? false}
        onPatch={onPatch}
        onRemove={() => {}}
      />
    </I18nProvider>,
  );
  const quantity = screen.getByLabelText(/Cantidad Arroz/) as HTMLInputElement;
  const cost = screen.queryByLabelText(/Costo unitario base Arroz/) as HTMLInputElement;
  return { onPatch, quantity, cost };
}

describe("AdjustmentLineCard — precisión semántica en inputs (03E)", () => {
  it("cantidad usa quantityDecimals y costo base usa unitCostDecimals de la policy", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    const { quantity, cost } = renderCard();
    expect(quantity.value).toBe("12.5000");
    expect(cost.value).toBe("0.226100");
  });

  it("policy A → B sin remount: el límite de teclado y el blur tras editar siguen la nueva escala", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    const { quantity } = renderCard();
    act(() => setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2, unitCostDecimals: 4 }));
    const again = screen.getByLabelText(/Cantidad Arroz/);
    expect(again).toBe(quantity);
    // Campo NO controlado y sin editar: conserva el texto montado (no se reescribe sin edición);
    // la escala B gobierna el teclado y el blur de la próxima edición.
    expect(quantity.value).toBe("12.5000");
    fireEvent.change(quantity, { target: { value: "3.45" } });
    quantity.setSelectionRange(4, 4);
    expect(fireEvent.keyDown(quantity, { key: "6" })).toBe(false); // quantity=2: no admite 3.er decimal
    fireEvent.blur(quantity);
    expect(quantity.value).toBe("3.45");
  });

  it("edición real → onPatch con el mismo valor lógico que antes (cantidad y costo)", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    const { quantity, cost, onPatch } = renderCard();
    fireEvent.focus(quantity);
    fireEvent.change(quantity, { target: { value: "7.25" } });
    fireEvent.blur(quantity);
    expect(quantity.value).toBe("7.2500");
    expect(onPatch).toHaveBeenLastCalledWith(1, { quantity: 7.25 });
    fireEvent.focus(cost);
    fireEvent.change(cost, { target: { value: "0.3" } });
    fireEvent.blur(cost);
    expect(onPatch).toHaveBeenLastCalledWith(1, { unitCostBase: 0.3 });
  });

  // 04A: antes el onBlur del consumidor confirmaba el mismo valor; ahora la guarda local lo evita.
  it("focus → blur sin editar: el input no reescribe ni se llama onPatch (cantidad y costo, 04A)", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    const { quantity, cost, onPatch } = renderCard();
    fireEvent.focus(quantity);
    fireEvent.blur(quantity);
    fireEvent.focus(cost);
    fireEvent.blur(cost);
    expect(quantity.value).toBe("12.5000");
    expect(onPatch).not.toHaveBeenCalled();
  });

  it("hereda la coma del Design System: '1,5' → onPatch quantity 1.5", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4 });
    const { quantity, onPatch } = renderCard();
    fireEvent.focus(quantity);
    fireEvent.paste(quantity, { clipboardData: { getData: () => "1,5" } });
    fireEvent.blur(quantity);
    expect(quantity.value).toBe("1.5000");
    expect(onPatch).toHaveBeenLastCalledWith(1, { quantity: 1.5 });
  });
});

describe("AdjustmentLineCard — displays read-only con precisión semántica (04A)", () => {
  it("equivalencia, stock y costo (Egreso) usan la escala semántica y REACCIONAN a la policy al instante", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    renderCard({ movementType: "Egreso" });
    // ADR-053 §21 — cantidad base y existencia: semántica baseQuantity (mínimo: decimales de cantidad).
    expect(document.body.textContent).toMatch(/Equivale a 12\.5000/);
    expect(stockRow("Física")).toBe("10.0000");
    expect(screen.getByText("0.226100")).toBeTruthy();
    act(() => setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2, unitCostDecimals: 4 }));
    expect(document.body.textContent).toMatch(/Equivale a 12\.50 /);
    expect(stockRow("Física")).toBe("10.00");
    expect(screen.getByText("0.2261")).toBeTruthy();
    // El input editable montado sin tocar conserva su texto (no se reescribe sin edición).
    expect((screen.getByLabelText(/Cantidad Arroz/) as HTMLInputElement).value).toBe("12.5000");
  });
});

describe("AdjustmentLineCard — commit solo tras edición real (04A1)", () => {
  it("cantidad almacenada 12.34567 (quantity=4 → '12.3457'): foco/blur sin editar → onPatch 0; editar 12.3456 → commit", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4, unitCostDecimals: 6 });
    const { quantity, onPatch } = renderCard({ quantity: 12.34567 });
    expect(quantity.value).toBe("12.3457");
    fireEvent.focus(quantity);
    fireEvent.blur(quantity);
    expect(onPatch).not.toHaveBeenCalled();
    fireEvent.focus(quantity);
    fireEvent.change(quantity, { target: { value: "12.3456" } });
    fireEvent.blur(quantity);
    expect(onPatch).toHaveBeenCalledTimes(1);
    expect(onPatch).toHaveBeenCalledWith(1, { quantity: 12.3456 });
  });

  it("policy 4 → 2 sin editar → onPatch 0", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 4 });
    const { quantity, onPatch } = renderCard();
    act(() => setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 }));
    fireEvent.focus(quantity);
    fireEvent.blur(quantity);
    expect(onPatch).not.toHaveBeenCalled();
  });
});

/** Texto del valor de una fila del saldo actual (Física / Reservado / Disponible). */
function stockRow(label: string): string {
  const dt = screen.getByText(label, { selector: "dt" });
  return (dt.nextElementSibling?.textContent ?? "").trim();
}

function stockCell(): HTMLElement {
  return document.querySelector(".adj-line__stock") as HTMLElement;
}

describe("AdjustmentLineCard — saldo actual (INVENTORY-AVAILABILITY-SSOT-04)", () => {
  it("física 100, reservado 30, disponible 70 en unidad base con precisión baseQuantity", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 });
    renderCard({
      stockBalance: { status: "known", warehouseId: "wh-1", quantity: "100", reserved: "30", available: "70" },
    });
    expect(stockCell().textContent).toContain("Stock actual (UND)");
    expect(stockRow("Física")).toBe("100.00");
    expect(stockRow("Reservado")).toBe("30.00");
    expect(stockRow("Disponible")).toBe("70.00");
    expect(stockCell().querySelector("[data-stock-state]")?.getAttribute("data-stock-state")).toBe("available");
  });

  it("cero: muestra 0 y la insignia Sin stock (nunca desconocido)", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 });
    renderCard({ stockBalance: { status: "known", warehouseId: "wh-1", quantity: "0", reserved: "0", available: "0" } });
    expect(stockRow("Física")).toBe("0.00");
    expect(stockRow("Disponible")).toContain("0.00");
    expect(screen.getByText("Sin stock")).toBeTruthy();
  });

  it("negativo: disponible negativo del backend con su insignia", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 });
    renderCard({ stockBalance: { status: "known", warehouseId: "wh-1", quantity: "5", reserved: "8", available: "-3" } });
    expect(stockRow("Disponible")).toContain("-3.00");
    expect(screen.getByText("Disponibilidad negativa")).toBeTruthy();
  });

  it("desconocido (error o sin bodega): sin cero ficticio", () => {
    renderCard({ stockBalance: { status: "unknown", warehouseId: "wh-1" } });
    expect(stockRow("Física")).toBe("—");
    expect(stockRow("Reservado")).toBe("—");
    expect(stockRow("Disponible")).toBe("Stock no determinado");
    expect(stockCell().textContent).not.toMatch(/0\.0/);
  });

  it("en consulta: Consultando…", () => {
    renderCard({ stockBalance: { status: "loading", warehouseId: "wh-1" } });
    expect(stockCell().textContent).toContain("Consultando…");
    expect(screen.queryByText("Física")).toBeNull();
  });

  it("aviso informativo de disponibilidad en la línea", () => {
    renderCard({ movementType: "Egreso", exceedsAvailable: true });
    expect(screen.getByText("Supera lo disponible")).toBeTruthy();
    expect(screen.queryByText("Stock insuficiente")).toBeNull();
  });

  it("histórico: existencias antes/después registradas, sin saldo actual ni reservado", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals: 2 });
    renderCard({ historical: true, stockBefore: "5", stockAfter: "7" });
    expect(document.body.textContent).toContain("Existencia antes");
    expect(document.body.textContent).toContain("5.00 UND");
    expect(document.body.textContent).toContain("7.00 UND");
    expect(stockCell()).toBeNull();
    expect(screen.queryByText("Reservado")).toBeNull();
    expect(screen.queryByText(/Quitar línea/)).toBeNull();
  });
});
