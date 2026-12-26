// @vitest-environment jsdom
import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render } from "@testing-library/react";
import { ZHStockAvailability } from "./ZHStockAvailability";
import { resolveStockAvailabilityState } from "./stockAvailabilityState";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";

// INVENTORY-AVAILABILITY-SSOT-01 — representación de disponibilidad: estados y precisión.

afterEach(() => cleanup());

const CLASSES = { quantity: "qty", empty: "qty--empty", uom: "uom" };

function view(participatesInInventory: boolean, available: string | number | null | undefined, extra = {}) {
  const { container } = render(
    <ZHStockAvailability
      participatesInInventory={participatesInInventory}
      available={available}
      uomLabel="UDS"
      lowStockThreshold={5}
      classNames={CLASSES}
      {...extra}
    />,
  );
  return {
    state: container.querySelector("[data-stock-state]")?.getAttribute("data-stock-state"),
    text: container.textContent ?? "",
    badge: container.querySelector(".badge")?.textContent ?? null,
    empty: !!container.querySelector(".qty--empty"),
  };
}

describe("resolveStockAvailabilityState", () => {
  it.each([
    [true, "12", "available"],
    [true, "5", "low"],
    [true, "0", "zero"],
    [true, "0.000", "zero"],
    [true, "-0.25", "negative"],
    [true, null, "unknown"],
    [true, undefined, "unknown"],
    [true, "", "unknown"],
    [false, "10", "notApplicable"],
    [false, null, "notApplicable"],
  ] as const)("participa=%s, disponible=%s → %s", (participates, available, expected) => {
    expect(resolveStockAvailabilityState(participates, available, 5)).toBe(expected);
  });

  it("sin umbral no hay estado de stock bajo", () => {
    expect(resolveStockAvailabilityState(true, "1")).toBe("available");
  });
});

describe("ZHStockAvailability", () => {
  it("disponible y stock bajo muestran cantidad, unidad e insignia", () => {
    expect(view(true, "12")).toMatchObject({ state: "available", badge: "Disponible" });
    expect(view(true, "3")).toMatchObject({ state: "low", badge: "Stock bajo" });
    cleanup();
    expect(view(true, "12").text).toContain("UDS");
  });

  it("sin stock muestra el cero, nunca un vacío", () => {
    const zero = view(true, "0");
    expect(zero).toMatchObject({ state: "zero", badge: "Sin stock", empty: false });
    expect(zero.text).toMatch(/^0\b/);
  });

  it("disponibilidad negativa se distingue de sin stock y conserva el signo", () => {
    const negative = view(true, "-2.5");
    expect(negative).toMatchObject({ state: "negative", badge: "Disponibilidad negativa" });
    expect(negative.text).toContain("-2.5");
  });

  it("no aplica inventario y stock no determinado son textos, sin cantidad ni insignia", () => {
    expect(view(false, null)).toMatchObject({ state: "notApplicable", text: "No aplica inventario", badge: null, empty: true });
    cleanup();
    expect(view(true, undefined)).toMatchObject({ state: "unknown", text: "Stock no determinado", badge: null, empty: true });
  });

  it("el aviso del consumidor reemplaza la insignia sin alterar la cantidad", () => {
    const alerted = view(true, "2", { alert: { label: "Cantidad excede stock", variant: "red" } });
    expect(alerted).toMatchObject({ state: "low", badge: "Cantidad excede stock" });
    expect(alerted.text).toContain("2");
  });

  it("respeta la precisión exacta de cantidad base sin redondear el texto del contrato", () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY });
    expect(view(true, "0.123456789").text).toContain("0.123456789");
  });

  it("los textos del consumidor reemplazan o ocultan la insignia sin cambiar el estado (SSOT-02)", () => {
    const labels = { available: null, zero: "Out of stock", unknown: "Not determined" };
    expect(view(true, "12", { labels })).toMatchObject({ state: "available", badge: null });
    cleanup();
    expect(view(true, "0", { labels })).toMatchObject({ state: "zero", badge: "Out of stock" });
    cleanup();
    expect(view(true, "-1", { labels })).toMatchObject({ state: "negative", badge: "Disponibilidad negativa" });
    cleanup();
    expect(view(true, null, { labels })).toMatchObject({ state: "unknown", text: "Not determined" });
  });
});
