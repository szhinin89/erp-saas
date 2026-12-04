// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import type { ItemCodeConflict } from "../../items/facades/itemLookupFacade";
import { ResolvePendingProductsModal } from "./ResolvePendingProductsModal";
import type { PendingProductSource } from "../utils/pendingProductsResolution";
import { fakeQuoteServer } from "../test/fakeSaleQuote";

const mocks = vi.hoisted(() => ({ resolve: vi.fn(), conflicts: [] as ItemCodeConflict[], barcodeTypes: [] as { code: string; name: string }[] }));
vi.mock("../api/purchaseReceptionService", () => ({ purchaseReceptionService: { resolveLines: mocks.resolve, getLineMatch: vi.fn() } }));
vi.mock("../../../components/items/useItemCodeConflicts", () => ({ useItemCodeConflicts: () => ({ conflicts: mocks.conflicts, failed: false, verified: true, pending: false }) }));
vi.mock("../../items/facades/itemLookupFacade", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../../items/facades/itemLookupFacade")>();
  const fake = await import("../test/fakeSaleQuote");
  return { ...actual, useSaleUnitPriceQuotes: fake.fakeUseSaleUnitPriceQuotes,
    itemLookupFacade: { ...actual.itemLookupFacade, quoteSalePrices: fake.fakeQuoteSalePrices } };
});
vi.mock("./ProductPicker", () => ({ ProductPicker: () => null }));
vi.mock("../../../i18n/i18n", () => ({ useI18n: () => ({ t: (key: string, fallback?: unknown) => typeof fallback === "string" ? fallback
  : fallback && typeof fallback === "object" && "code" in fallback ? `${key}:${String(fallback.code)}` : key }) }));
vi.mock("../../../components/items/ItemEditorModal/useItemCreationCatalogs", () => ({ useItemCreationCatalogs: () => ({
  barcodeTypeOptions: mocks.barcodeTypes, itemTypeOptions: [{ id: "type", name: "Type" }],
  brandOptions: [{ id: "brand", name: "Brand" }], categoryOptions: [{ id: "category", name: "Category" }],
  uomOptions: [{ code: "19", name: "Unidad" }, { code: "02", name: "Caja" }], vatRateOptions: VAT_RATES,
  vatRateByCode: new Map(VAT_RATES.map((v) => [v.code, v])), iceRateOptions: ICE_RATES, iceRatesState: { data: ICE_RATES },
}) }));
// 3011: ICE específico por cigarrillo; el catálogo lo informa como no operable en la venta de un producto.
const ICE_RATES = vi.hoisted(() => [{ code: "3011", name: "ICE cigarrillos", percentage: null, unitValue: null,
  calculationType: "Specific", saleOperationalError: "El ICE '3011' no tiene valor unitario en el catálogo SRI." }]);
const VAT_RATES = vi.hoisted(() => [{ code: "0", name: "IVA 0", percentage: 0 }, { code: "4", name: "IVA 15", percentage: 15 }]);

const source: PendingProductSource = { rowId: "a", lineKey: 1, supplierCode: "A", supplierAuxCode: "", xmlDescription: "Original XML", quantity: 2, unitPrice: 3, discountPct: 0, vatCode: "0", iceCode: "", matchStatus: "PENDING" };
const props = () => ({ open: true, sources: [source], supplierName: "Proveedor", onClose: vi.fn(), onResolved: vi.fn() });
const input = (name: string) => document.querySelector(`[name="rows.0.${name}"]`) as HTMLInputElement;
const change = (name: string, value: string) => fireEvent.change(input(name), { target: { value } });
beforeEach(() => { fakeQuoteServer.status = "ready"; mocks.conflicts = []; mocks.resolve.mockReset(); mocks.barcodeTypes = [{ code: "Internal", name: "Interno" }]; });
afterEach(cleanup);

describe("bulk resolution modal", () => {
  it("preserves edited ERP fields when catalogs arrive or sources are rerendered", async () => {
    mocks.barcodeTypes = [];
    const p = props();
    const view = render(<ResolvePendingProductsModal {...p} />);
    change("description", "Descripción ERP editada");
    change("shortName", "Nombre ERP");
    mocks.barcodeTypes = [{ code: "Internal", name: "Interno" }];
    view.rerender(<ResolvePendingProductsModal {...p} sources={[{ ...source }]} />);
    // The supplier code is not a barcode: nothing is copied and no internal type is implied.
    await waitFor(() => expect(screen.getByText("purchases.pendingProducts.provisionalBarcode")).toBeTruthy());
    expect(input("barcode").value).toBe("");
    expect(input("barcodeType").value).toBe("");
    expect(input("description").value).toBe("Descripción ERP editada");
    expect(input("shortName").value).toBe("Nombre ERP");
    expect(screen.getByText("Original XML")).toBeTruthy();
  });

  it("keeps the batch and row errors on rejection, then submits corrected data", async () => {
    const p = props();
    mocks.resolve.mockResolvedValueOnce({ applied: false, errors: [{ purchaseReceptionLineId: "a", newItemKey: null, message: "SKU duplicado" }] })
      .mockResolvedValueOnce({ applied: true, errors: [], lines: [], itemsCreated: 1, linesLinked: 1, equivalencesLearned: 1, linesAutoMatched: 0 });
    render(<ResolvePendingProductsModal {...p} />);
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5", description: "Descripción ERP" })) change(name, value);
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(screen.getByRole("button", { name: /SKU duplicado/ })).toBeTruthy());
    expect(p.onResolved).not.toHaveBeenCalled();
    expect(input("description").value).toBe("Descripción ERP");
    change("sku", "CORREGIDO");
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(p.onResolved).toHaveBeenCalledOnce());
    expect(mocks.resolve.mock.calls[1][0].newItems[0]).toMatchObject({ sku: "CORREGIDO", description: "Descripción ERP", baseSalePrice: 5 });
    expect(mocks.resolve.mock.calls[1][0].lines[0]).toMatchObject({ barcode: null, barcodeType: null });
  });

  it("P2 - summarizes a partial rejection once and keeps each reason on its row", async () => {
    const second: PendingProductSource = { ...source, rowId: "b", lineKey: 2, supplierCode: "B", xmlDescription: "Otra línea" };
    mocks.resolve.mockResolvedValueOnce({ applied: false, errors: [
      { purchaseReceptionLineId: "a", newItemKey: null, message: "SKU duplicado" },
      { purchaseReceptionLineId: null, newItemKey: null, message: "Lote sin proveedor" },
    ] });
    render(<ResolvePendingProductsModal {...props()} sources={[source, second]} />);
    fireEvent.click(screen.getByRole("checkbox", { name: "B" }));
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5", description: "Descripción ERP" })) change(name, value);
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(screen.getByRole("button", { name: /SKU duplicado/ })).toBeTruthy());
    const notices = screen.getAllByRole("alert");
    expect(notices).toHaveLength(1);
    expect(notices[0].textContent).not.toContain("purchases.pendingProducts.rowsRejected");
    expect(notices[0].textContent).toContain("Lote sin proveedor");
    expect(notices[0].textContent).not.toContain("SKU duplicado");
    const rowA = screen.getByRole("checkbox", { name: "A" });
    expect(rowA.getAttribute("aria-invalid")).toBe("true");
    expect(rowA.closest("[role=rowgroup]")?.textContent).toContain("SKU duplicado");
    expect(screen.getByRole("checkbox", { name: "B" }).getAttribute("aria-describedby")).toBeNull();
  });

  it("puts a real XML barcode on the box presentation when the line is a box", async () => {
    mocks.barcodeTypes = [{ code: "EAN13", name: "EAN-13" }];
    mocks.resolve.mockResolvedValueOnce({ applied: true, errors: [], lines: [], itemsCreated: 1, linesLinked: 1, equivalencesLearned: 1, linesAutoMatched: 0 });
    const p = props();
    render(<ResolvePendingProductsModal {...p} sources={[{ ...source, supplierAuxCode: "7861234567898" }]} />);
    expect(input("barcode").value).toBe("7861234567898");
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5", presentationFactor: "12" })) change(name, value);
    await waitFor(() => expect(input("barcodeType")).toBeNull());
    change("presentationName", "Caja x12");
    // FASE 5: la presentación necesita su propia unidad (no la de la unidad base).
    change("presentationUomCode", "02");
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(p.onResolved).toHaveBeenCalledOnce());
    expect(mocks.resolve.mock.calls[0][0].lines[0]).toMatchObject({ presentationFactor: 12, barcode: "7861234567898", barcodeType: null });
    expect(screen.getByText("purchases.pendingProducts.provisionalBarcode")).toBeTruthy();
  });

  it("takes the final price with VAT, saves it without VAT and shows XML purchase taxes read-only", async () => {
    mocks.resolve.mockResolvedValueOnce({ applied: true, errors: [], lines: [], itemsCreated: 1, linesLinked: 1, equivalencesLearned: 1, linesAutoMatched: 0 });
    const p = props();
    render(<ResolvePendingProductsModal {...p} sources={[{ ...source, vatCode: "4", iceCode: "3011" }]} />);
    expect(input("purchaseVatCode")).toBeNull();
    expect(screen.getAllByText("IVA 15").some((el) => el.tagName === "DD")).toBe(true);
    expect(screen.getByText("ICE cigarrillos")).toBeTruthy();
    // ICE específico del XML: se conserva en la compra, pero no es operable en la venta del producto.
    expect(screen.getByText(/no se configura como impuesto de venta del producto/)).toBeTruthy();
    expect(screen.getByText("PVP final con IVA (unidad base)")).toBeTruthy();
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5.75" })) change(name, value);
    await waitFor(() => expect(screen.getByText("Sin IVA (se guarda)")).toBeTruthy());
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(p.onResolved).toHaveBeenCalledOnce());
    expect(mocks.resolve.mock.calls[0][0].newItems[0]).toMatchObject({ purchaseVatCode: "4", saleVatCode: "4", exciseTaxCode: null, baseSalePrice: 5 });
  });

  it("uses shared description grids for XML facts and price details", async () => {
    render(<ResolvePendingProductsModal {...props()} sources={[{ ...source, vatCode: "4" }]} />);
    change("salePriceGross", "5.75");
    const net = await screen.findByText("Sin IVA (se guarda)");
    const xml = screen.getByText("Cantidad × costo").closest("dl")!;
    const price = net.closest("dl")!;
    expect(xml.className).toBe("zh-description-grid");
    expect(price.className).toBe("zh-description-grid");
    expect(xml).not.toBe(price);
    expect(document.querySelector(".prl-facts,.prl-price")).toBeNull();
    expect(price.querySelector("dd .zh-money-value")).toBeTruthy();
  });

  it("keeps the rounding warning conditional and uses the shared full-width row", async () => {
    render(<ResolvePendingProductsModal {...props()} sources={[{ ...source, vatCode: "4" }]} />);
    change("salePriceGross", "1.19");
    const warning = await screen.findByRole("alert");
    expect(warning.tagName).toBe("DD");
    expect(warning.classList.contains("zh-description-grid__full-row")).toBe(true);
    expect(warning.classList.contains("prl-row__warning")).toBe(true);
    expect(warning.parentElement?.className).toBe("zh-description-grid");
    expect(warning.textContent).toBe("purchases.pendingProducts.price.differs");
    change("salePriceGross", "1.15");
    await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
  });

  it("never applies without a current official quote: blocks while calculating and shows the server error", () => {
    fakeQuoteServer.status = "calculating";
    const { rerender } = render(<ResolvePendingProductsModal {...props()} sources={[{ ...source, vatCode: "4" }]} />);
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5.75" })) change(name, value);
    const apply = () => screen.getByRole("button", { name: "purchases.pendingProducts.apply" }) as HTMLButtonElement;
    expect(apply().disabled).toBe(true);
    expect(screen.queryByText("Sin IVA (se guarda)")).toBeNull();
    fakeQuoteServer.status = "error";
    fakeQuoteServer.error = "Precio 1: el IVA de venta no existe.";
    rerender(<ResolvePendingProductsModal {...props()} sources={[{ ...source, vatCode: "4" }]} />);
    change("salePriceGross", "5.76");
    expect(screen.getByText("Precio 1: el IVA de venta no existe.")).toBeTruthy();
    expect(apply().disabled).toBe(true);
    fireEvent.click(apply());
    expect(mocks.resolve).not.toHaveBeenCalled();
  });

  it("renders 100 pending lines and selects/deselects the whole batch", () => {
    render(<ResolvePendingProductsModal {...props()} sources={Array.from({ length: 100 }, (_, i) => ({ ...source, rowId: `${i}`, lineKey: i, supplierCode: `CODE-${i}` }))} />);
    expect(screen.getAllByRole("row")).toHaveLength(101);
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar todas" }));
    expect((screen.getByRole("button", { name: "purchases.pendingProducts.apply" }) as HTMLButtonElement).disabled).toBe(true);
  }, 15000);
});

 it("groups diagnostics on the affected row and replaces repeated save errors", async () => {
    const diagnostics: ItemCodeConflict[] = [
      { kind: "Sku", code: "A", itemId: "owner", itemName: "Arroz propietario", rows: ["1"] },
      { kind: "Barcode", code: "7861234567898", itemId: "owner", itemName: "Arroz propietario", rows: ["1"] },
      { kind: "SupplierCode", code: "A", itemId: "owner", itemName: "Arroz propietario", rows: ["1"] },
    ];
    mocks.resolve.mockImplementation(async () => {
      mocks.conflicts = diagnostics;
      return { applied: false, errors: [
      { purchaseReceptionLineId: "a", message: "SKU duplicado" },
      { purchaseReceptionLineId: "a", message: "SKU duplicado" },
      { purchaseReceptionLineId: "a", message: "El código de proveedor ya está asociado a otro ítem." },
    ] }; });
    render(<MemoryRouter><ResolvePendingProductsModal {...props()} /></MemoryRouter>);
    for (const [name, value] of Object.entries({ itemTypeId: "type", brandId: "brand", categoryNodeId: "category", defaultUomCode: "19", salePriceGross: "5", description: "Datos conservados" })) change(name, value);
    const tag = () => document.querySelector(".zh-line-issues button") as HTMLButtonElement;
    expect(screen.queryByRole("alert")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "purchases.pendingProducts.apply" }));
    await waitFor(() => expect(mocks.resolve).toHaveBeenCalledOnce());
    expect(document.querySelectorAll(".zh-line-issues")).toHaveLength(1);
    expect(input("sku").getAttribute("aria-invalid")).toBe("true");
    expect(input("barcode").getAttribute("aria-invalid")).toBe("true");
    expect(input("description").value).toBe("Datos conservados");
    expect(screen.queryByRole("alert")).toBeNull();
    fireEvent.click(tag(), { detail: 1 });
    await waitFor(() => expect(screen.getAllByRole("link", { name: "items.codeConflicts.view" })).toHaveLength(3));
    expect(screen.queryByText("SKU duplicado")).toBeNull();
    expect(screen.queryByText("El código de proveedor ya está asociado a otro ítem.")).toBeNull();
    expect(screen.getAllByRole("link")[0].getAttribute("href")).toBe("/products/items?view=owner");
    expect(screen.getAllByRole("link")[0].getAttribute("target")).toBe("_blank");
 });
