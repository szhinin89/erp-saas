import { describe, it, expect } from "vitest";
import {
  calcInvoicedUnitPrice,
  resolveInvoicedUnitPriceEdit,
  accumulatedStockShortages,
  presentationEquivalence,
  resolveDefaultLinePresentation,
  resolveLinePresentationChange,
  findMergeableLineIndex,
  stockBadgeInfo,
  parenthesizeRateLabel,
} from "./salesCalc";

describe("resolveInvoicedUnitPriceEdit", () => {
  it.each([
    [0.3, 0.225, 2, 0.3, 25],
    [0.3, 0.3, 2, 0.3, 0],
    [0.3, 0, 2, 0.3, 100],
    [0.3, 0.4, 2, 0.4, 0],
    [0, 0.225, 2, 0.225, 0],
    [0, 0, 2, 0, 0],
    [0.3, 0.2, 2, 0.3, 33.33],
    [0.3, 0.2, 4, 0.3, 33.3333],
    [0.27, 0.243, 2, 0.27, 10],
  ])("reference %s net %s precision %s", (reference, net, decimals, unitPrice, discountPct) => {
    expect(resolveInvoicedUnitPriceEdit(reference, net, decimals)).toEqual({ unitPrice, discountPct });
  });
});

describe("calcInvoicedUnitPrice", () => {
  it.each([
    [0.3, 0, 4, 0.3],
    [0.3, 10, 4, 0.27],
    [0.3, 1.15, 5, 0.29655],
    [0.3, 1.15, 4, 0.2966],
    [0.3, 100, 4, 0],
    [0.495 * 3, 0, 2, 1.49],
    [1.484999, 0, 2, 1.48],
    [-1.485, 0, 2, -1.49],
  ])("price %s discount %s at %s decimals = %s", (price, discount, decimals, expected) => {
    expect(calcInvoicedUnitPrice(price, discount, decimals)).toBe(expected);
  });
});

// ── accumulatedStockShortages — SALES-STOCK-ACCUMULATED-PRECHECK-01 ──
// La disponibilidad es del grupo (producto, bodega); la demanda es la suma exacta de las cantidades
// base (ADR-053 §21: la del servidor con presentación). Sin dato fiable no estima ni bloquea.
describe("accumulatedStockShortages", () => {
  let key = 0;
  const line = (overrides: Record<string, unknown> = {}) => ({
    _key: ++key, itemId: "A", warehouseId: "wh-1", quantity: 1, conversionFactor: 1, baseUomCode: "UNIT",
    _participatesInInventory: true, _stockQty: "10", ...overrides,
  });

  it.each([
    ["inferior", 9, false],
    ["igual", 10, false],
    ["superior", 11, true],
  ])("demanda acumulada %s a la disponibilidad", (_label, second, exceeds) => {
    const lines = [line({ quantity: 4 }), line({ quantity: second - 4 })];
    const result = accumulatedStockShortages(lines, []);
    expect(result.size).toBe(exceeds ? 2 : 0);
    if (exceeds) expect(result.get(lines[0]._key)).toEqual({ available: "10", demand: "11", lineCount: 2, baseUomCode: "UNIT" });
  });

  it("presentaciones distintas suman su cantidad base del servidor, con decimales exactos", () => {
    const lines = [line({ quantity: 0.1, _stockQty: "6.3" }), line({ quantity: 0.5, conversionFactor: 12, _stockQty: "6.3" })];
    expect(accumulatedStockShortages(lines, [null, { quantityInBaseUom: "6" }]).size).toBe(0); // 6.1 ≤ 6.3
    const over = accumulatedStockShortages(lines, [null, { quantityInBaseUom: "6.2000001" }]);
    expect(over.get(lines[1]._key)?.demand).toBe("6.3000001");
  });

  it("no evalúa el grupo sin cantidad base vigente (cálculo ausente u obsoleto)", () => {
    const lines = [line({ quantity: 9 }), line({ quantity: 1, conversionFactor: 12 })];
    expect(accumulatedStockShortages(lines, []).size).toBe(0);
    expect(accumulatedStockShortages(lines, [null, null]).size).toBe(0);
  });

  it("no evalúa sin disponibilidad o con snapshots contradictorios; nunca suma snapshots", () => {
    expect(accumulatedStockShortages([line({ quantity: 50, _stockQty: undefined })], []).size).toBe(0);
    expect(accumulatedStockShortages([line({ quantity: 7, _stockQty: "5" }), line({ quantity: 7, _stockQty: "6" })], []).size).toBe(0);
    // Mismo snapshot en ambas líneas: la disponibilidad es 10, no 20.
    expect(accumulatedStockShortages([line({ quantity: 7 }), line({ quantity: 7 })], []).size).toBe(2);
  });

  it("bodegas y productos distintos son grupos independientes", () => {
    const lines = [line({ quantity: 8 }), line({ quantity: 8, warehouseId: "wh-2" }), line({ quantity: 8, itemId: "B" })];
    expect(accumulatedStockShortages(lines, []).size).toBe(0);
  });

  it("excluye servicios, ítems sin inventario y control de stock deshabilitado", () => {
    const lines = [
      line({ quantity: 20, _participatesInInventory: false }),
      line({ quantity: 20, warehouseId: null }),
      line({ quantity: 20, _stockControlEnabled: false }),
    ];
    expect(accumulatedStockShortages(lines, []).size).toBe(0);
  });
});

describe("presentationEquivalence", () => {
  it("null sin presentación (factor 1) o sin cantidad base calculada", () => {
    expect(presentationEquivalence({ baseUomCode: "UNIT" }, "5")).toBeNull();
    expect(presentationEquivalence({ conversionFactor: 12, baseUomCode: "UNIT" }, null)).toBeNull();
  });

  it("la cantidad base del servidor con presentación de factor ≠ 1", () => {
    expect(presentationEquivalence({ conversionFactor: 12, baseUomCode: "UNIT" }, "24")).toEqual({
      quantityInBaseUom: "24",
      baseUomCode: "UNIT",
    });
  });
});

describe("resolveDefaultLinePresentation", () => {
  const packagingLevels = [
    { id: "unit-1", uomCode: "UNIT", baseQuantity: 1 },
    { id: "caja-12", uomCode: "CAJA", baseQuantity: 12 },
  ];

  it("sin coincidencia de barcode de presentación, usa unidad base por defecto", () => {
    const result = resolveDefaultLinePresentation({
      baseUomCode: "UNIT",
      packagingLevels,
      matchedPackagingLevelId: null,
    });
    expect(result).toEqual({
      packagingLevelId: null,
      uomCode: "UNIT",
      conversionFactor: 1,
    });
  });

  it("con barcode de presentación coincidente (caja x12), la autoselecciona", () => {
    const result = resolveDefaultLinePresentation({
      baseUomCode: "UNIT",
      packagingLevels,
      matchedPackagingLevelId: "caja-12",
    });
    expect(result).toEqual({
      packagingLevelId: "caja-12",
      uomCode: "CAJA",
      conversionFactor: 12,
    });
  });

  it("matchedPackagingLevelId que ya no existe en el catálogo, cae a unidad base (no inventa)", () => {
    const result = resolveDefaultLinePresentation({
      baseUomCode: "UNIT",
      packagingLevels,
      matchedPackagingLevelId: "no-existe",
    });
    expect(result.packagingLevelId).toBeNull();
    expect(result.conversionFactor).toBe(1);
  });
});

// ── resolveLinePresentationChange — unidad y factor de la presentación elegida ──────
describe("resolveLinePresentationChange", () => {
  const packagingLevels = [
    { id: "unit-1", uomCode: "UNIT", baseQuantity: 1 },
    { id: "caja-12", uomCode: "CAJA", baseQuantity: 12 },
    { id: "pack-6", uomCode: "PACK", baseQuantity: 6 },
  ];

  // ADR-053 §21 — solo unidad y factor del catálogo: el precio de la presentación lo calcula el servidor.
  it("cambiar de unidad base a caja x12: unidad y factor de la presentación, sin precio", () => {
    expect(resolveLinePresentationChange("caja-12", packagingLevels, "UNIT")).toEqual({
      packagingLevelId: "caja-12",
      uomCode: "CAJA",
      conversionFactor: 12,
    });
  });

  it("volver a unidad base (packagingLevelId vacío): factor 1", () => {
    expect(resolveLinePresentationChange("", packagingLevels, "UNIT")).toEqual({
      packagingLevelId: null,
      uomCode: "UNIT",
      conversionFactor: 1,
    });
  });
});

// ── findMergeableLineIndex — condición de fusión al reescanear (SALES-RETAIL-READY-01-FIX04) ──
describe("findMergeableLineIndex", () => {
  type TestLine = {
    itemId?: string | null;
    unitPrice: number;
    discountPct?: number | null;
    vatCode: string;
    iceCode?: string | null;
    warehouseId?: string | null;
    quantity: number;
  };

  const existing: TestLine = {
    itemId: "item-1",
    unitPrice: 29.9,
    discountPct: 0,
    vatCode: "0",
    iceCode: null,
    warehouseId: "wh-1",
    quantity: 1,
  };

  it("encuentra la línea y, al aplicar el incremento, la cantidad pasa de 1 a 2 (sin crear otra línea)", () => {
    const lines: TestLine[] = [existing];
    const idx = findMergeableLineIndex(lines, {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
    });

    expect(idx).toBe(0);

    // Mismo merge inmutable que usa useSalesPage.addLineWithItem.
    const merged = lines.map((l, i) =>
      i === idx ? { ...l, quantity: l.quantity + 1 } : l,
    );

    expect(merged).toHaveLength(1); // ninguna línea oculta/nueva
    expect(merged[0].quantity).toBe(2);
    expect(lines[0].quantity).toBe(1); // el original no se mutó (inmutable)
  });

  it("no fusiona si el precio no coincide (precio ya editado manualmente)", () => {
    const idx = findMergeableLineIndex([existing], {
      itemId: "item-1",
      unitPrice: 25, // distinto
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
    });
    expect(idx).toBe(-1);
  });

  it("no fusiona si la línea existente ya tiene un descuento manual aplicado", () => {
    const discounted: TestLine = { ...existing, discountPct: 15 };
    const idx = findMergeableLineIndex([discounted], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
    });
    expect(idx).toBe(-1);
  });

  it("no fusiona si el código de IVA no coincide", () => {
    const idx = findMergeableLineIndex([existing], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "10",
      iceCode: null,
      warehouseId: "wh-1",
    });
    expect(idx).toBe(-1);
  });

  it("no fusiona si el código de ICE no coincide", () => {
    const idx = findMergeableLineIndex([existing], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: "ICE01",
      warehouseId: "wh-1",
    });
    expect(idx).toBe(-1);
  });

  it("no fusiona si la bodega no coincide", () => {
    const idx = findMergeableLineIndex([existing], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-2",
    });
    expect(idx).toBe(-1);
  });

  it("no fusiona si el itemId no coincide (producto distinto)", () => {
    const idx = findMergeableLineIndex([existing], {
      itemId: "item-2",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
    });
    expect(idx).toBe(-1);
  });

  // SALES-PRESENTATIONS-03: reescanear el barcode de una presentación distinta a la ya agregada
  // no debe fusionar — cada presentación es su propia línea (nunca se mezcla "2 unidades" con
  // "1 caja" bajo la misma fila).
  it("no fusiona si la presentación (packagingLevelId) no coincide", () => {
    const withPresentation = { ...existing, packagingLevelId: "caja-x12" };
    const idx = findMergeableLineIndex([withPresentation], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
      packagingLevelId: null,
    });
    expect(idx).toBe(-1);
  });

  it("fusiona cuando la misma presentación se reescanea (packagingLevelId coincide)", () => {
    const withPresentation = { ...existing, packagingLevelId: "caja-x12" };
    const idx = findMergeableLineIndex([withPresentation], {
      itemId: "item-1",
      unitPrice: 29.9,
      vatCode: "0",
      iceCode: null,
      warehouseId: "wh-1",
      packagingLevelId: "caja-x12",
    });
    expect(idx).toBe(0);
  });
});

// ── stockBadgeInfo / parenthesizeRateLabel — buscador POS (SALES-RETAIL-READY-01-FIX05) ──
describe("stockBadgeInfo", () => {
  it("Sin stock (rojo) cuando la cantidad es 0 o negativa", () => {
    expect(stockBadgeInfo(0)).toEqual({ label: "Sin stock", variant: "red" });
  });

  it("Stock bajo (naranja) cuando la cantidad es baja pero positiva (≤5)", () => {
    expect(stockBadgeInfo(2)).toEqual({ label: "Stock bajo", variant: "orange" });
    expect(stockBadgeInfo(5)).toEqual({ label: "Stock bajo", variant: "orange" });
  });

  it("Disponible (verde) cuando la cantidad supera el umbral bajo", () => {
    expect(stockBadgeInfo(6)).toEqual({ label: "Disponible", variant: "green" });
  });
});

describe("parenthesizeRateLabel", () => {
  it("convierte 'IVA 15%' en 'IVA (15%)'", () => {
    expect(parenthesizeRateLabel("IVA 15%")).toBe("IVA (15%)");
  });

  it("convierte 'IVA 0%' en 'IVA (0%)'", () => {
    expect(parenthesizeRateLabel("IVA 0%")).toBe("IVA (0%)");
  });

  it("deja sin cambios un texto que no tiene formato de tasa porcentual", () => {
    expect(parenthesizeRateLabel("Sin IVA")).toBe("Sin IVA");
  });
});
