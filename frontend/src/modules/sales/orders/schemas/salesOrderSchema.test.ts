import { describe, expect, it } from "vitest";
import type { SalesOrderDto, SalesOrderHistoryEntryDto } from "../api/salesOrderService";
import {
  buildSalesOrderSchema,
  describeSalesOrderChanges,
  emptySalesOrderValues,
  salesOrderTaxLabel,
  salesOrderPresentationName,
  toSalesOrderFormValues,
  toSalesOrderPayload,
} from "./salesOrderSchema";

const t = (key: string) => key;

const ORDER: SalesOrderDto = {
  id: "ord-1",
  orderNumber: "PED-00000001",
  orderDate: "2026-11-27",
  status: "Draft",
  customerId: "cust-1",
  customerName: "Cliente Uno",
  customerTaxId: "1710034065",
  paymentTermId: "term-1",
  paymentTermName: "Contado",
  notes: null,
  totals: {
    subtotal: 54,
    totalDiscount: 0,
    taxableBase: 54,
    totalTax: 8.1,
    totalAmount: 62.1,
    taxes: [
      { taxCode: "2", taxRateCode: "4", taxName: "IVA 15%", rate: 15, taxableBase: 54, taxAmount: 8.1 },
    ],
  },
  rowVersion: 7,
  billing: { state: "None", invoiceId: null, invoiceNumber: null, canEdit: true, canCancel: true, operationalState: "NotInvoiced" },
  cancelledReason: null,
  cancelledAt: null,
  createdAt: "2026-11-27T10:00:00Z",
  updatedAt: null,
  lines: [
    {
      id: "line-1",
      itemId: "item-1",
      itemSku: "SKU-1",
      itemName: "Producto",
      description: "SKU-1 — Producto",
      warehouseId: "wh-1",
      warehouseName: "Principal",
      packagingLevelId: "pack-12",
      uomCode: "CAJA",
      baseUomCode: "UNIT",
      conversionFactor: 12,
      quantity: 3,
      quantityInBaseUom: "36",
      unitPrice: 20,
      discountPct: 10,
      discountAmount: "6",
      taxableBase: "54",
      taxInclusiveTotal: "62.1",
      taxes: [
        {
          taxCode: "2",
          taxRateCode: "4",
          taxName: "IVA 15%",
          rate: 15,
          taxableBase: "54",
          taxAmount: "8.1",
        },
      ],
      vatCode: "4",
      listPrice: 240,
      priceListName: "PVP",
      notes: null,
      availablePresentations: [],
    },
  ],
};

const errorsOf = (values: unknown) => {
  const result = buildSalesOrderSchema(t).safeParse(values);
  return result.success ? [] : result.error.issues.map((i) => i.path.join("."));
};

describe("salesOrderSchema", () => {
  it("un pedido vacío exige cliente, condición de pago y líneas", () => {
    expect(errorsOf(emptySalesOrderValues())).toEqual(
      expect.arrayContaining(["customerId", "paymentTermId", "lines"]),
    );
  });

  it("un producto exige bodega y un servicio no", () => {
    const values = toSalesOrderFormValues(ORDER);
    expect(errorsOf(values)).toEqual([]);
    values.lines[0].warehouseId = null;
    expect(errorsOf(values)).toEqual(["lines.0.warehouseId"]);
    values.lines[0].participatesInInventory = false;
    expect(errorsOf(values)).toEqual([]);
  });

  it("rechaza cantidad cero, precio negativo y descuento fuera de rango", () => {
    const values = toSalesOrderFormValues(ORDER);
    Object.assign(values.lines[0], { quantity: 0, unitPrice: -1, discountPct: 101 });
    expect(errorsOf(values)).toEqual(
      expect.arrayContaining(["lines.0.quantity", "lines.0.unitPrice", "lines.0.discountPct"]),
    );
  });

  it("cargar y volver a enviar conserva identidad, presentación y valores registrados", () => {
    const payload = toSalesOrderPayload(toSalesOrderFormValues(ORDER));
    expect(payload.lines[0]).toEqual({
      id: "line-1",
      itemId: "item-1",
      quantity: 3,
      unitPrice: 20,
      discountPct: 10,
      warehouseId: "wh-1",
      packagingLevelId: "pack-12",
      description: "SKU-1 — Producto",
      notes: null,
    });
    expect(payload.notes).toBeNull();
    expect(Object.keys(payload)).not.toContain("rowVersion");
  });

  it("un servicio nunca envía bodega", () => {
    const values = toSalesOrderFormValues(ORDER);
    values.lines[0].participatesInInventory = false;
    expect(toSalesOrderPayload(values).lines[0].warehouseId).toBeNull();
  });

  it("rotula cada impuesto por su código SRI sin calcular nada", () => {
    const tax = { taxName: "catálogo", taxableBase: 1, taxAmount: 0 };
    expect(salesOrderTaxLabel({ ...tax, taxCode: "2", taxRateCode: "4", rate: 15 }, t)).toBe(
      "sales.orders.totals.vat 15%",
    );
    expect(salesOrderTaxLabel({ ...tax, taxCode: "3", taxRateCode: "3011", rate: 0 }, t)).toBe(
      "sales.orders.totals.ice (3011)",
    );
    expect(salesOrderTaxLabel({ ...tax, taxCode: "5", taxRateCode: "5001", rate: 0.02 }, t)).toBe(
      "sales.orders.totals.irbpnr",
    );
  });

  it("al cargar conserva la bodega registrada (el precio por presentación lo calcula el servidor)", () => {
    const [line] = toSalesOrderFormValues(ORDER).lines;
    expect(line).not.toHaveProperty("baseUnitPrice");
    expect(line.warehouseName).toBe("Principal");
  });

  it("usa la denominación configurada de la presentación y, sin ella, el código registrado", () => {
    const levels = [
      { id: "base", name: "Unidad", uomCode: "19", baseQuantity: 1 },
      { id: "box", name: "Caja x12", uomCode: "BOX", baseQuantity: 12 },
    ];
    expect(salesOrderPresentationName({ packagingLevelId: null, uomCode: "19" }, levels)).toBe("Unidad");
    expect(salesOrderPresentationName({ packagingLevelId: "box", uomCode: "BOX" }, levels)).toBe("Caja x12");
    expect(salesOrderPresentationName({ packagingLevelId: null, uomCode: "19" }, [])).toBe("19");
    expect(salesOrderPresentationName({ packagingLevelId: null, uomCode: "19" }, [], "UN")).toBe("UN");
  });

  it("describe en lenguaje comercial solo lo que cambió", () => {
    const snapshot = (quantity: number, lineId: string, description: string) => ({
      status: "Draft",
      orderDate: "2026-11-27",
      customerName: "Cliente Uno",
      paymentTermName: "Contado",
      notes: null,
      totalAmount: quantity * 10,
      subtotal: quantity * 10,
      totalDiscount: 0,
      taxes: [],
      lines: [
        { lineId, description, quantity, uomCode: "UNIT", unitPrice: 10, discountPct: 0, taxableBase: 10, taxInclusiveTotal: 10 },
      ],
    });
    const entry = (
      previous: ReturnType<typeof snapshot>,
      current: ReturnType<typeof snapshot>,
    ): SalesOrderHistoryEntryDto => ({
      id: "a",
      action: "Updated",
      userName: "u",
      occurredAtUtc: "2026-11-27T10:00:00Z",
      reason: null,
      totalAmount: 0,
      previous,
      current,
    });

    expect(
      describeSalesOrderChanges(entry(snapshot(1, "l1", "A"), snapshot(2, "l1", "A")), t),
    ).toEqual(["A: sales.orders.lines.quantity 1 → 2"]);
    expect(
      describeSalesOrderChanges(entry(snapshot(1, "l1", "A"), snapshot(1, "l2", "B")), t),
    ).toEqual(["sales.orders.history.lineAdded: B", "sales.orders.history.lineRemoved: A"]);
  });
});
