import { describe, expect, it, vi } from "vitest";
import { calcMarginPercent, calcPriceForMargin } from "../../../lib/margin";
import { pendingProductsFormSchema } from "../schemas/pendingProductsSchema";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import type { PurchaseLineReadiness } from "./purchaseLineReadiness";
import { applyBulkAssignment, applyMarginToSelected, applyResolvedReceptionLines, buildInitialRow,
  buildResolveRequest, groupRowErrors, isRealBarcode, lacksNetSalePrice, netUnitCost, pendingRowIssues, needsProvisionalUnitBarcode, rowSalePrice,
  salePriceQuoteLines, selectPendingProductSources, summarizeXmlLines, type PendingProductSource,
  type SalePricing } from "./pendingProductsResolution";
import type { ResolvedReceptionLine } from "../api/purchaseReceptionService";
import type { SaleUnitPriceQuoteDto, SaleUnitPriceQuoteLine } from "../../items/facades/itemLookupFacade";

const UNIT_EAN = "7861234567898";
const BOX_EAN = "7860000000010";
const source: PendingProductSource = {
  rowId: "a", lineKey: 1, supplierCode: "XML/A", supplierAuxCode: UNIT_EAN,
  xmlDescription: " ORIGINAL XML ", quantity: 2, unitPrice: 120, discountPct: 10,
  vatCode: "0", iceCode: "", matchStatus: "PENDING",
};
const row = () => ({ ...buildInitialRow(source, ["EAN13", "Internal"]),
  itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: 15 });
// Cotización oficial tal como la entrega el servidor (ADR-053); aquí no se calcula ningún impuesto.
const quote = (patch: Partial<SaleUnitPriceQuoteDto> = {}): SaleUnitPriceQuoteDto => ({
  unitPrice: 15, taxableBase: 15, vatAmount: 0, iceAmount: 0, irbpnrAmount: 0, totalTax: 0, total: 15, representable: true,
  appliedIceCode: null, appliedIrbpnrCode: null, ...patch,
});
// ICE operables en venta según el indicador del catálogo (3023 ad valorem); 3011 específico no lo es.
const SALE_ICE: ReadonlySet<string> = new Set(["3023"]);
// Catálogo SRI de IVA (código → %), precisión de precios y cotizaciones vigentes por fila.
const pricing = (
  priceDecimals = 2,
  quotes: Record<string, SaleUnitPriceQuoteDto> | null = Object.fromEntries(["a", "b", "c", "d"].map(id => [id, quote()])),
): SalePricing => ({
  vatPercentByCode: new Map([["0", 0], ["4", 15]]), priceDecimals, quotes: quotes && new Map(Object.entries(quotes)),
  saleIceCodes: SALE_ICE,
});
// Servidor simulado: devuelve el total que "calcularía" para cada precio sin impuestos.
const quoting = (totalOf: (unitPrice: number) => number) =>
  vi.fn(async (lines: SaleUnitPriceQuoteLine[]) => lines.map(l => quote({ unitPrice: l.unitPrice!, total: totalOf(l.unitPrice!) })));
const line = (patch: Partial<PurchaseLineFormValues> = {}): PurchaseLineFormValues => ({
  _key: 1, description: "XML", quantity: 3, unitPrice: 5, discountPct: 0, vatCode: "0", ...patch,
});

describe("pending products schema", () => {
  it.each(["", "   "])("treats %j as absent through preload, validation and payload", (barcode) => {
    const initial = buildInitialRow({ ...source, supplierAuxCode: barcode, supplierCode: "SUP-A" }, ["EAN13"]);
    expect(initial).toMatchObject({ barcode: "", barcodeType: "" });
    const rows = ["a", "b"].map(rowId => ({ ...row(), rowId, sku: rowId, barcode, barcodeType: "" }));
    expect(pendingProductsFormSchema.safeParse({ rows }).success).toBe(true);
    expect(buildResolveRequest(rows, pricing()).lines.every(l => l.barcode === null && l.barcodeType === null)).toBe(true);
    expect(needsProvisionalUnitBarcode(rows, "a")).toBe(true);
  });
  it.each(["0", " 0 ", "07", "300067162", "7861234567890", "12345670123"])("never preloads the non-GTIN XML code %j as barcode", (code) => {
    for (const xml of [{ supplierAuxCode: code, supplierCode: "SUP-A" }, { supplierAuxCode: "", supplierCode: code }])
      expect(buildInitialRow({ ...source, ...xml }, ["EAN13"])).toMatchObject({ barcode: "", barcodeType: "" });
  });
  it.each(["7861234567898", "12345670"])("preloads the valid XML GTIN %j as unit barcode", (code) => {
    expect(buildInitialRow({ ...source, supplierAuxCode: "", supplierCode: code }, ["EAN13", "EAN8"]))
      .toMatchObject({ barcode: code, barcodeType: code.length === 13 ? "EAN13" : "EAN8" });
  });
  it("keeps an explicit barcode, requires its type and accepts an explicit Internal code", () => {
    const parse = (patch: object) => pendingProductsFormSchema.safeParse({ rows: [{ ...row(), ...patch }] }).success;
    expect(parse({ barcode: "07", barcodeType: "" })).toBe(false);
    const rows = [{ ...row(), barcode: " 5077 ", barcodeType: "Internal" }];
    expect(pendingProductsFormSchema.safeParse({ rows }).success).toBe(true);
    expect(buildResolveRequest(rows, pricing()).lines[0]).toMatchObject({ barcode: "5077", barcodeType: "Internal" });
    expect(needsProvisionalUnitBarcode(rows, "a")).toBe(false);
  });
  it("accepts create, link and another presentation without requiring new-item fields on links", () => {
    expect(pendingProductsFormSchema.safeParse({ rows: [row(),
      { ...buildInitialRow({ ...source, rowId: "b" }, []), mode: "link", linkItemId: "existing" },
      { ...buildInitialRow({ ...source, rowId: "c" }, []), mode: "presentation", parentRowId: "a",
        presentationFactor: 12, presentationName: "Caja", presentationUomCode: "02", barcode: BOX_EAN },
    ] }).success).toBe(true);
  });
  it.each(["sku", "shortName", "description", "itemTypeId", "brandId", "categoryNodeId", "defaultUomCode", "purchaseVatCode", "saleVatCode"])("requires %s on selected creates", (field) => {
    expect(pendingProductsFormSchema.safeParse({ rows: [{ ...row(), [field]: "" }] }).success).toBe(false);
  });
  it("makes the barcode optional and requires a type only for a unit barcode", () => {
    const parse = (patch: object) => pendingProductsFormSchema.safeParse({ rows: [{ ...row(), ...patch }] }).success;
    expect(parse({ barcode: "", barcodeType: "" })).toBe(true);
    expect(parse({ barcodeType: "" })).toBe(false);
    expect(parse({ barcode: BOX_EAN, barcodeType: "", presentationFactor: 12, presentationName: "Caja", presentationUomCode: "02" })).toBe(true);
  });
  it("allows the same barcode on lines of one presentation but not a code with two barcodes", () => {
    const box = { ...row(), rowId: "b", mode: "presentation" as const, parentRowId: "a", presentationFactor: 12,
      presentationName: "Caja", presentationUomCode: "02", barcode: BOX_EAN };
    expect(pendingProductsFormSchema.safeParse({ rows: [row(), box, { ...box, rowId: "c" }] }).success).toBe(true);
    const result = pendingProductsFormSchema.safeParse({ rows: [row(), box, { ...box, rowId: "c", barcode: "7860000000027" }] });
    expect(result.success).toBe(false);
    if (!result.success) expect(result.error.issues.map(i => i.path.join("."))).toEqual(["rows.1.barcode", "rows.2.barcode"]);
  });
  it.each([0, -1, Infinity, NaN])("rejects invalid price and factor %s", (value) => {
    expect(pendingProductsFormSchema.safeParse({ rows: [{ ...row(), salePriceGross: value }] }).success).toBe(false);
    expect(pendingProductsFormSchema.safeParse({ rows: [{ ...row(), presentationFactor: value }] }).success).toBe(false);
  });
  it("reports duplicate SKUs/barcodes on both rows and missing selected parents", () => {
    const result = pendingProductsFormSchema.safeParse({ rows: [row(), { ...row(), rowId: "b", sku: row().sku.toLowerCase() },
      { ...row(), rowId: "c", mode: "presentation", parentRowId: "absent" }] });
    expect(result.success).toBe(false);
    if (!result.success) expect(result.error.issues.map(i => i.path.join("."))).toEqual(expect.arrayContaining([
      "rows.0.sku", "rows.1.sku", "rows.0.barcode", "rows.1.barcode", "rows.2.parentRowId",
    ]));
  });
  it("ignores incomplete unselected rows and requires box details", () => {
    expect(pendingProductsFormSchema.safeParse({ rows: [{ ...buildInitialRow(source, []), selected: false }] }).success).toBe(true);
    expect(pendingProductsFormSchema.safeParse({ rows: [{ ...row(), presentationFactor: 12 }] }).success).toBe(false);
  });
});

describe("XML sources and initial values", () => {
  it("selects only unmatched reception lines and prefers immutable XML quantity/price including zero", () => {
    const sources = selectPendingProductSources([line(), line({ itemId: "known", purchaseReceptionLineId: "known" }),
      line({ purchaseReceptionLineId: "a", xmlQuantity: 0, xmlUnitPrice: 0, xmlSupplierCode: "ABC" })]);
    expect(sources).toHaveLength(1);
    expect(sources[0]).toMatchObject({ rowId: "a", quantity: 0, unitPrice: 0, supplierCode: "ABC" });
  });
  it("prefills XML taxes, editable ERP names and barcode type without mutating XML", () => {
    const initial = buildInitialRow(source, ["EAN13"]);
    expect(initial).toMatchObject({ shortName: "ORIGINAL XML", description: "ORIGINAL XML", barcodeType: "EAN13", purchaseVatCode: "0", saleVatCode: "0" });
    initial.description = "ERP";
    expect(source.xmlDescription).toBe(" ORIGINAL XML ");
    expect(buildInitialRow({ ...source, supplierAuxCode: "" }, []).sku).toBe("XML-A");
    expect(buildInitialRow(source, []).barcodeType).toBe("");
  });
  it("keeps the full XML name up to 300 characters and rejects 301", () => {
    const name = "N".repeat(300);
    expect(buildInitialRow({ ...source, xmlDescription: name }, [])).toMatchObject({ shortName: name, description: name });
    const parse = (shortName: string) => pendingProductsFormSchema.safeParse({ rows: [{ ...row(), shortName }] }).success;
    expect([50, 51, 300, 301].map((n) => parse("N".repeat(n)))).toEqual([true, true, true, false]);
  });
  it("prefills only a real barcode, never a supplier code, and never an implicit internal type", () => {
    expect(isRealBarcode(UNIT_EAN)).toBe(true);
    expect(isRealBarcode("12345670")).toBe(true);
    expect(isRealBarcode("1234567890123")).toBe(false);
    expect(isRealBarcode("XML/A")).toBe(false);
    expect(buildInitialRow(source, ["EAN13"])).toMatchObject({ barcode: UNIT_EAN, barcodeType: "EAN13" });
    expect(buildInitialRow({ ...source, supplierAuxCode: "", supplierCode: UNIT_EAN }, ["EAN13"]).barcode).toBe(UNIT_EAN);
    // An XML reference without a valid GTIN stays out of the proposed barcode.
    expect(buildInitialRow({ ...source, supplierAuxCode: "AUX-9" }, ["EAN13", "Internal"]))
      .toMatchObject({ barcode: "", barcodeType: "" });
  });
  it("requests generated Internal for a missing unit barcode, including box-only purchases", () => {
    const box = { ...row(), rowId: "b", mode: "presentation" as const, parentRowId: "a", presentationFactor: 12, barcode: BOX_EAN };
    expect(needsProvisionalUnitBarcode([row(), box], "a")).toBe(false);
    expect(needsProvisionalUnitBarcode([{ ...row(), barcode: "" }, box], "a")).toBe(true);
    expect(needsProvisionalUnitBarcode([{ ...row(), barcode: BOX_EAN, presentationFactor: 12 }], "a")).toBe(true);
  });
  it("uses the original XML description and discount after editing the purchase fields", () => {
    const [result] = selectPendingProductSources([line({ purchaseReceptionLineId: "a", description: "ERP edited",
      xmlDescription: "XML original", quantity: 7, unitPrice: 99, discountPct: 50,
      xmlQuantity: 2, xmlUnitPrice: 120, xmlDiscount: 24 })]);
    expect(result).toMatchObject({ xmlDescription: "XML original", quantity: 2, unitPrice: 120, discountPct: 10 });
    expect(netUnitCost(result, 12)).toBe(9);
  });
});

describe("bulk assignment and margin SSOT", () => {
  it("changes only selected rows and ignores blank assignments without mutating input", () => {
    const original = [row(), { ...row(), selected: false }];
    const result = applyBulkAssignment(original, { brandId: "new", saleVatCode: "0", categoryNodeId: "" });
    expect(result[0]).toMatchObject({ brandId: "new", categoryNodeId: "category", saleVatCode: "0" });
    expect(result[1]).toBe(original[1]);
    expect(original[0].brandId).toBe("brand");
  });
  it("uses net cost per base unit and margin on price; the final price comes from the server", async () => {
    expect(netUnitCost(source, 12)).toBe(9);
    const server = quoting(() => 13.8);
    const result = await applyMarginToSelected([{ ...row(), presentationFactor: 12, saleVatCode: "4" }], new Map([["a", source]]), 25, pricing(), server);
    expect(server).toHaveBeenCalledWith([{ vatCode: "4", iceCode: null, irbpnrCode: null, unitPrice: 12, targetTotal: null }]);
    expect(result[0].salePriceGross).toBe(13.8);
    expect(calcMarginPercent(9, 12)).toBe(25);
    expect(calcPriceForMargin(9, 25)).toBe(12);
  });
  it("rounds the margin price only once, to the company price precision", async () => {
    const server = quoting(p => p);
    await applyMarginToSelected([{ ...row(), presentationFactor: 7 }], new Map([["a", source]]), 25, pricing(4), server);
    // 120 −10 % / 7 = 15.428571… por unidad base; margen 25 % → 20.571428… → 20.5714.
    expect(server.mock.calls[0][0][0].unitPrice).toBe(20.5714);
  });
  it.each([100, 120, NaN, Infinity, -Infinity])("ignores unreachable/nonfinite margins %s without asking the server", async margin => {
    const server = quoting(p => p);
    expect(calcPriceForMargin(9, margin)).toBeNull();
    expect((await applyMarginToSelected([row()], new Map([["a", source]]), margin, pricing(), server))[0].salePriceGross).toBe(15);
    expect(server).not.toHaveBeenCalled();
  });
  it("does not price existing links, presentations, unselected rows or rows without sales VAT", async () => {
    const rows = [{ ...row(), selected: false }, { ...row(), mode: "link" as const }, { ...row(), mode: "presentation" as const },
      { ...row(), saleVatCode: "" }];
    const server = quoting(p => p);
    expect(await applyMarginToSelected(rows, new Map([["a", source]]), 25, pricing(), server)).toEqual(rows);
    expect(server).not.toHaveBeenCalled();
    expect(calcPriceForMargin(Infinity, 25)).toBeNull();
    expect(calcPriceForMargin(Number.MAX_VALUE, 99)).toBeNull();
    expect(calcPriceForMargin(0, 25)).toBeNull();
  });
});

describe("PVP final → BaseSalePrice sin impuestos desde la cotización oficial (ADR-053)", () => {
  const vatRow = (gross: number) => ({ ...row(), saleVatCode: "4", salePriceGross: gross });
  it("quotes the entered final price of each row that creates a product, with the taxes it will be created with", () => {
    const rows = [vatRow(1.19), { ...row(), rowId: "b", selected: false }, { ...row(), rowId: "c", mode: "link" as const },
      { ...row(), rowId: "d", saleVatCode: "" }, { ...row(), rowId: "e", salePriceGross: null },
      { ...vatRow(20.15), rowId: "f", exciseTaxCode: " 3023 " }, { ...vatRow(5), rowId: "g", exciseTaxCode: "3011" }];
    expect(salePriceQuoteLines(rows, SALE_ICE)).toEqual([
      { rowId: "a", line: { vatCode: "4", iceCode: null, irbpnrCode: null, unitPrice: null, targetTotal: 1.19 } },
      { rowId: "f", line: { vatCode: "4", iceCode: "3023", irbpnrCode: null, unitPrice: null, targetTotal: 20.15 } },
      { rowId: "g", line: { vatCode: "4", iceCode: null, irbpnrCode: null, unitPrice: null, targetTotal: 5 } },
    ]);
  });
  it("creates the product with the XML ICE only when it is operable on sales; the purchase keeps it", () => {
    const request = buildResolveRequest([
      { ...row(), exciseTaxCode: "3023" }, { ...row(), rowId: "b", sku: "B", exciseTaxCode: "3011" },
    ], pricing());
    expect(request.newItems.map(n => n.exciseTaxCode)).toEqual(["3023", null]);
  });
  it("persists the quoted price without taxes and shows the official final price, warning when it differs", () => {
    const official = pricing(2, { a: quote({ unitPrice: 1.03, vatAmount: 0.15, totalTax: 0.15, total: 1.18, representable: false }) });
    expect(rowSalePrice(vatRow(1.19), source, official)).toMatchObject({ net: 1.03, vatAmount: 0.15, effectiveGross: 1.18, differs: true });
    expect(buildResolveRequest([vatRow(1.19)], official).newItems[0].baseSalePrice).toBe(1.03);
    const exact = pricing(4, { a: quote({ unitPrice: 1.0348, vatAmount: 0.16, total: 1.19 }) });
    expect(rowSalePrice(vatRow(1.19), source, exact)).toMatchObject({ net: 1.0348, effectiveGross: 1.19, differs: false });
  });
  it("shows the official total tax (VAT + ICE + IRBPNR) without adding it locally", () => {
    const official = pricing(2, { a: quote({ unitPrice: 10, vatAmount: 2.63, iceAmount: 7.5, irbpnrAmount: 0.02, totalTax: 10.15, total: 20.15 }) });
    expect(rowSalePrice(vatRow(20.15), source, official)).toMatchObject({ net: 10, vatAmount: 10.15, effectiveGross: 20.15 });
  });
  it("reports profit, margin on price and markup on cost against the net cost per base unit", () => {
    // Caja x12 a 120 −10 % → 9 por unidad base; cotización: 12 sin impuestos.
    const official = pricing(2, { a: quote({ unitPrice: 12, vatAmount: 1.8, totalTax: 1.8, total: 13.8 }) });
    const breakdown = rowSalePrice({ ...vatRow(13.8), presentationFactor: 12 }, source, official);
    expect(breakdown).toMatchObject({ net: 12, profit: 3, marginPct: 25 });
    expect(breakdown?.markupPct).toBeCloseTo(33.3333, 4);
    expect(rowSalePrice(vatRow(13.8), undefined, official)).toMatchObject({ profit: null, marginPct: null, markupPct: null });
  });
  it("without a current official quote there is no price to show or send; never an invented one", () => {
    expect(rowSalePrice(vatRow(1.19), source, pricing(2, null))).toBeNull();
    expect(rowSalePrice(vatRow(1.19), source, pricing(2, {}))).toBeNull();
    expect(buildResolveRequest([vatRow(1.19)], pricing(2, {})).newItems[0].baseSalePrice).toBe(0);
  });
});

describe("readiness of each row (same validations as submit)", () => {
  const NO_NET = "sin precio neto";
  it("lists the schema issues of selected rows only, keyed by row", () => {
    const issues = pendingRowIssues([{ ...row(), brandId: "" }, { ...row(), rowId: "b", sku: "B", brandId: "", selected: false }], pricing(), NO_NET);
    expect([...issues.keys()]).toEqual(["a"]);
    expect(issues.get("a")).toEqual([{ field: "brandId", message: "La marca es obligatoria." }]);
  });
  it("includes cross-row rules from the form schema", () => {
    const issues = pendingRowIssues([row(), { ...row(), rowId: "b" }], pricing(), NO_NET);
    expect(issues.get("a")).toContainEqual({ field: "sku", message: "El SKU está repetido en el lote." });
    expect(issues.get("b")).toContainEqual({ field: "sku", message: "El SKU está repetido en el lote." });
  });
  it("adds the submit-time net price check once, only when the schema accepted the price", () => {
    expect(lacksNetSalePrice(row(), pricing(2, {}))).toBe(true);
    expect(lacksNetSalePrice(row(), pricing(2, { a: quote({ unitPrice: 0, total: 0.01 }) }))).toBe(true);
    expect(lacksNetSalePrice({ ...row(), mode: "link" }, pricing(2, {}))).toBe(false);
    expect(pendingRowIssues([row()], pricing(2, {}), NO_NET).get("a")).toEqual([{ field: "salePriceGross", message: NO_NET }]);
    // Mientras se calcula, el precio aún no se conoce: no se informa como dato faltante.
    expect(pendingRowIssues([row()], pricing(2, null), NO_NET).size).toBe(0);
    expect(pendingRowIssues([{ ...row(), salePriceGross: null }], pricing(), NO_NET).get("a")).toEqual([{ field: "salePriceGross", message: "Ingrese el PVP final (mayor a cero)." }]);
  });
  it("reports a complete row as ready (no entry)", () => {
    expect(pendingRowIssues([row()], pricing(), NO_NET).size).toBe(0);
  });
});

describe("resolved/corrected reception lines on the purchase form", () => {
  const resolved = (patch: Partial<ResolvedReceptionLine> = {}): ResolvedReceptionLine => ({
    purchaseReceptionLineId: "r1", itemId: "C", itemSku: "C-1", itemName: "Correcto", matchStatus: "MANUALLY_MATCHED",
    packagingLevelId: "box", uomCode: "CJ", baseUomCode: "UND", conversionFactor: 12, equivalenceLearned: true, ...patch,
  });
  it("relinks the corrected line to the new product and base quantity and reloads its context", () => {
    const lines = [
      line({ _key: 1, purchaseReceptionLineId: "r1", itemId: "B", quantity: 2, context: { shortName: "B" } as PurchaseLineFormValues["context"] }),
      line({ _key: 2, purchaseReceptionLineId: "r2", itemId: "B", quantity: 1 }),
    ];
    const [corrected, untouched] = applyResolvedReceptionLines(lines, [resolved()]);
    expect(corrected).toMatchObject({ itemId: "C", packagingLevelId: "box", uomCode: "CJ", conversionFactor: 12, quantityInBaseUom: undefined, context: undefined });
    expect(untouched).toBe(lines[1]);
  });
  it("keeps the loaded context when only the presentation changes", () => {
    const context = { shortName: "C" } as PurchaseLineFormValues["context"];
    const [result] = applyResolvedReceptionLines([line({ purchaseReceptionLineId: "r1", itemId: "C", context })], [resolved()]);
    expect(result.context).toBe(context);
  });
});

describe("request, row errors and XML summary", () => {
  it("builds a mixed batch with one item and unit/box references, excludes unselected rows", () => {
    const request = buildResolveRequest([row(), { ...row(), rowId: "b", mode: "presentation", parentRowId: "a", presentationFactor: 12, presentationName: " Caja ", presentationUomCode: "02", barcode: ` ${BOX_EAN} ` },
      { ...row(), rowId: "c", mode: "link", linkItemId: "item", linkPackagingLevelId: "level" }, { ...row(), rowId: "d", selected: false }], pricing());
    expect(request.newItems).toHaveLength(1);
    expect(request.newItems[0]).toMatchObject({ key: "a", baseSalePrice: 15, exciseTaxCode: null });
    expect(request.newItems[0]).not.toHaveProperty("barcode");
    expect(request.lines).toEqual([
      { purchaseReceptionLineId: "a", newItemKey: "a", presentationFactor: 1, presentationName: null, presentationUomCode: null, barcode: UNIT_EAN, barcodeType: "EAN13" },
      { purchaseReceptionLineId: "b", newItemKey: "a", presentationFactor: 12, presentationName: "Caja", presentationUomCode: "02", barcode: BOX_EAN, barcodeType: null },
      { purchaseReceptionLineId: "c", itemId: "item", packagingLevelId: "level" },
    ]);
  });
  it("sends no barcode when the line has none", () => {
    expect(buildResolveRequest([{ ...row(), barcode: "", barcodeType: "" }], pricing()).lines[0])
      .toMatchObject({ barcode: null, barcodeType: null });
  });
  it("groups all row messages and keeps general errors", () => {
    const result = groupRowErrors([
      { purchaseReceptionLineId: "a", newItemKey: "b", message: "line" },
      { purchaseReceptionLineId: null, newItemKey: "a", message: "item" },
      { purchaseReceptionLineId: null, newItemKey: null, message: "general" },
    ]);
    expect(result.byRow.get("a")).toEqual(["line", "item"]);
    expect(result.general).toEqual(["general"]);
  });
  it("counts only XML lines, including nonblocking warnings", () => {
    const ready: PurchaseLineReadiness = { status: "READY", label: "", detail: "", tone: "success", blocking: false, primaryAction: "NONE" };
    expect(summarizeXmlLines([line(), line({ purchaseReceptionLineId: "a" }),
      line({ _key: 2, purchaseReceptionLineId: "b", itemId: "item" }),
      line({ _key: 3, purchaseReceptionLineId: "c", itemId: "item" })], {
        2: ready, 3: { ...ready, warning: { status: "MISSING_SALE_PRICE_FOR_MARGIN", label: "", detail: "", tone: "warning" } },
      })).toEqual({ total: 3, resolved: 1, pending: 1, warnings: 1 });
  });
});

describe("FASE 5 — código auxiliar del XML: código de barras, nunca SKU", () => {
  // Caso real: código principal 8433, código auxiliar 001013300320845306 (18 dígitos, no GTIN).
  const xml: PendingProductSource = { ...source, supplierCode: "8433", supplierAuxCode: "001013300320845306" };
  const ready = (r: ReturnType<typeof buildInitialRow>) => ({
    ...r, itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: 15,
  });

  it("1. auxiliar sin GTIN → Interno automático, sin alterar SKU", () => {
    const initial = buildInitialRow(xml, ["EAN13", "Code128", "Internal"]);

    expect(initial.barcode).toBe("");
    expect(initial.barcodeType).toBe("");
    expect(initial.sku).toBe("8433");
    expect(initial.sku).not.toContain("001013300320845306");

    const request = buildResolveRequest([{ ...ready(initial), barcodeType: "Code128" }], pricing());
    expect(request.newItems[0].sku).toBe("8433");
    expect(request.lines[0]).toMatchObject({ barcode: null, barcodeType: null });
  });

  it("1b. auxiliar GTIN real → código de barras con su tipo EAN sugerido", () => {
    expect(buildInitialRow({ ...xml, supplierAuxCode: UNIT_EAN }, ["EAN13"])).toMatchObject({
      barcode: UNIT_EAN, barcodeType: "EAN13", sku: "8433",
    });
  });

  it("2. auxiliar no válido → no contamina SKU ni código de barras (queda como evidencia XML)", () => {
    const tooLong = "9".repeat(101);
    const initial = buildInitialRow({ ...xml, supplierAuxCode: tooLong }, ["EAN13"]);

    expect(initial).toMatchObject({ barcode: "", barcodeType: "", sku: "8433" });
    // La evidencia XML no se toca.
    expect({ ...xml, supplierAuxCode: tooLong }.supplierAuxCode).toBe(tooLong);
    // Sin auxiliar válido, un código principal GTIN real sigue siendo el código de barras (FASE 3).
    expect(buildInitialRow({ ...xml, supplierAuxCode: tooLong, supplierCode: UNIT_EAN }, ["EAN13"]).barcode)
      .toBe(UNIT_EAN);
  });

  it("3. el código del proveedor sigue siendo la relación aprendida (línea de recepción → producto nuevo)", () => {
    const initial = ready(buildInitialRow(xml, ["Code128"]));
    const request = buildResolveRequest([{ ...initial, barcodeType: "Code128" }], pricing());

    // El backend aprende Proveedor + código principal desde la línea de recepción indicada.
    expect(request.lines[0]).toMatchObject({ purchaseReceptionLineId: xml.rowId, newItemKey: xml.rowId });
    expect(request.newItems[0]).toMatchObject({ key: xml.rowId, sku: "8433" });
    // The supplier reference stays separate from the automatically generated Internal code.
    expect(needsProvisionalUnitBarcode([{ ...initial, barcode: "" }], xml.rowId)).toBe(true);
  });

  it("4. creación sin código auxiliar sigue funcionando", () => {
    const initial = ready(buildInitialRow({ ...xml, supplierAuxCode: "" }, ["EAN13"]));

    expect(initial).toMatchObject({ barcode: "", barcodeType: "", sku: "8433" });
    expect(pendingProductsFormSchema.safeParse({ rows: [initial] }).success).toBe(true);
    const request = buildResolveRequest([initial], pricing());
    expect(request.newItems[0].sku).toBe("8433");
    expect(request.lines[0]).toMatchObject({ barcode: null, barcodeType: null });
  });
});

describe("OV-OBS-03 — presentaciones únicas por unidad + factor en el producto nuevo", () => {
  // Caso real DINADEC: 8433, unidad base = Unidad (19), SIXPACK X6 con unidad de presentación Unidad.
  const sixpack = (presentationUomCode: string) => ({
    ...buildInitialRow({ ...source, supplierCode: "8433", supplierAuxCode: "001013300320845306" }, []),
    itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: 15,
    presentationFactor: 6, presentationName: "SIXPACK X6", presentationUomCode, barcodeType: "",
  });

  it("acepta SIXPACK X6 con la misma unidad que la unidad base (otro factor)", () => {
    expect(pendingProductsFormSchema.safeParse({ rows: [sixpack("19")] }).success).toBe(true);
  });

  it("acepta la presentación con su propia unidad (Paquete)", () => {
    expect(pendingProductsFormSchema.safeParse({ rows: [sixpack("14")] }).success).toBe(true);
  });

  it("acepta dos presentaciones del mismo producto nuevo con la misma unidad y distinto factor", () => {
    const base = { ...sixpack("02"), rowId: "a" };
    const box = { ...sixpack("02"), rowId: "b", mode: "presentation" as const, parentRowId: "a",
      presentationFactor: 12, presentationName: "CAJA X12", barcode: "" };
    const parsed = pendingProductsFormSchema.safeParse({ rows: [base, box] });

    expect(parsed.success ? [] : parsed.error.issues.filter((i) => i.path.at(-1) === "presentationUomCode"))
      .toEqual([]);
  });
});
