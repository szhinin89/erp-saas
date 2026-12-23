import { describe, expect, it } from "vitest";
import {
  collectSalesLineIssues,
  mapSalesServerLineIssues,
  salesLineCorrectionSummary,
} from "./salesLineIssues";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import { fakeServerLine } from "../test/fakeSalesCalculation";
const line = (key = 1): SalesLineFormValues => ({
  _key: key,
  itemId: `item-${key}`,
  description: `SKU-${key} — Product`,
  quantity: 1,
  unitPrice: 10,
  discountPct: 0,
  vatCode: "10",
  warehouseId: "wh",
  _participatesInInventory: true,
  _stockQty: "10",
});
const error = (errors: unknown) => ({
  isAxiosError: true,
  response: { status: 422, data: { data: { errors } } },
});
describe("POS line issues", () => {
  it("maps every schema field to its actual column without duplicating business rules", () => {
    const issues = collectSalesLineIssues([
      {
        ...line(),
        quantity: 0,
        unitPrice: -1,
        discountPct: 101,
        vatCode: "",
        description: "",
        warehouseId: null,
      },
    ]);
    expect(new Set(issues.map((i) => i.column))).toEqual(
      new Set(["quantity", "price", "discount", "total", "product", "stock"]),
    );
  });
  it("uses stock in base units for packaged quantities", () => {
    // ADR-053 §21 — la cantidad base de la presentación la calcula el servidor.
    const packaged = { ...line(), quantity: 1, conversionFactor: 12, _stockQty: "10" };
    const issues = collectSalesLineIssues([packaged], [], [{ ...fakeServerLine(packaged) }]);
    expect(issues[0].detail).toContain("Solicitado: 12");
    expect(collectSalesLineIssues([packaged])).toEqual([]);
  });
  it("maps indexed server fields to stable keys even when indexes differ from keys", () => {
    const result = mapSalesServerLineIssues(
      error({
        "Lines[1].UnitPrice": ["Precio no permitido"],
        CustomerId: ["Cliente bloqueado"],
      }),
      [line(10), line(90)],
    );
    expect(result.lineIssues[0]).toMatchObject({
      key: 90,
      column: "price",
      message: "Precio no permitido",
    });
    expect(result.globalMessages).toEqual(["Cliente bloqueado"]);
  });
  it("legacy stock messages stay inline; repeated descriptions mark every matching line", () => {
    const a = line(10),
      b = { ...line(20), description: a.description };
    const result = mapSalesServerLineIssues(
      error([
        `Línea '${a.description}': stock insuficiente`,
        `Cliente no válido`,
      ]),
      [a, b],
    );
    expect(result.lineIssues.map((i) => i.key)).toEqual([10, 20]);
    expect(salesLineCorrectionSummary(result.lineIssues)).toBe(
      "2 líneas requieren corrección",
    );
    expect(result.globalMessages).toEqual(["Cliente no válido"]);
  });
  it("server errors expire only when the relevant data changes and do not move to another line", () => {
    const a = line();
    const mapped = mapSalesServerLineIssues(
      error({ "lines.0.quantity": ["Cantidad no permitida"] }),
      [a],
    );
    expect(
      collectSalesLineIssues([{ ...a, unitPrice: 20 }], mapped.lineIssues),
    ).toHaveLength(1);
    expect(
      collectSalesLineIssues([{ ...a, quantity: 2 }], mapped.lineIssues),
    ).toEqual([]);
    expect(collectSalesLineIssues([line(2)], mapped.lineIssues)).toEqual([]);
  });
});

// SALES-STOCK-ACCUMULATED-PRECHECK-01 — el aviso de stock es del grupo (producto, bodega).
describe("POS line issues — stock acumulado por producto y bodega", () => {
  const same = (key: number, quantity: number): SalesLineFormValues => ({ ...line(key), itemId: "beer", quantity });
  it("marca todas las líneas del grupo y se actualiza al editar o eliminar cualquiera", () => {
    const lines = [same(1, 6), same(2, 6), { ...line(3), quantity: 6 }];
    const issues = collectSalesLineIssues(lines);
    expect(issues.map((i) => i.key)).toEqual([1, 2]);
    expect(issues[0].detail).toBe("Disponible: 10 · Solicitado en 2 líneas: 12 UDS");
    expect(collectSalesLineIssues([lines[0], { ...lines[1], quantity: 4 }, lines[2]])).toEqual([]);
    expect(collectSalesLineIssues([lines[1], lines[2]])).toEqual([]);
    expect(collectSalesLineIssues([lines[0], { ...lines[1], warehouseId: "wh-2" }])).toEqual([]);
  });
  it("un rechazo de stock del servidor alcanza al grupo y caduca al cambiar otra línea del grupo", () => {
    const a = same(1, 3), b = { ...same(2, 3), description: "otra descripción" }, other = line(3);
    const mapped = mapSalesServerLineIssues(error([`Línea '${a.description}': stock insuficiente en la bodega 'Principal'`]), [a, b, other]);
    expect(mapped.lineIssues.map((i) => i.key)).toEqual([1, 2]);
    expect(collectSalesLineIssues([a, b, { ...other, quantity: 2 }], mapped.lineIssues).map((i) => i.key)).toEqual([1, 2]);
    expect(collectSalesLineIssues([a, { ...b, quantity: 1 }, other], mapped.lineIssues)).toEqual([]);
    expect(collectSalesLineIssues([a, other], mapped.lineIssues)).toEqual([]);
  });
});
