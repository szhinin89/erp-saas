// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import { SalesItemSearchResultsGrid } from "./SalesItemSearchResultsGrid";
import type { InvoiceItemSearchResultDto } from "../api/invoiceItemSearchService";

// SALES-ITEM-SEARCH-RESULTS-GRID-COMPONENT-01: tests unitarios del componente extraído —
// grilla horizontal con encabezado de columnas (Código | Producto | Stock | Precio reg. | Promo
// | Precio final | Agregar). Sin mock de servicio de búsqueda: el componente no hace fetch, solo
// recibe `results` ya resueltos. Los tests de integración con el buscador (debounce/Enter/
// escaneo) quedan en SalesInvoiceDetailsSection.searchResults.test.tsx.

afterEach(() => {
  cleanup();
});

/** Precio de la presentación tal como lo entrega el servidor; sin regla, lista = precio. */
const price = (
  unitPrice: number,
  finalPrice: number,
  rule: Partial<NonNullable<InvoiceItemSearchResultDto["presentationPrice"]>> = {},
) => ({
  packagingLevelId: null,
  listPrice: unitPrice,
  unitPrice,
  finalPrice,
  priceListName: null,
  discountDescription: null,
  ...rule,
});

function makeResult(
  overrides: Partial<InvoiceItemSearchResultDto> = {},
): InvoiceItemSearchResultDto {
  return {
    id: "item-1",
    sku: "15865",
    description: "CLUB 850CC RB CAJA X12",
    productFamilyName: null,
    uomAbbrev: "UND",
    participatesInInventory: true,
    warehouseName: "Matriz",
    availableStock: "5",
    averageCost: 18.5,
    salePriceWithoutTax: 24.3,
    finalSalePrice: 27.95,
    vatDisplay: "IVA 15%",
    iceDisplay: "—",
    vatCode: "10",
    iceCode: null,
    baseUomCode: "UNIT",
    packagingLevels: [],
    matchedPackagingLevelId: null,
    priceListName: null,
    discountDescription: null,
    discountedSalePriceWithoutTax: null,
    discountedFinalSalePrice: null,
    presentationPrice: price(24.3, 27.95),
    ...overrides,
  };
}

function getMoneyValueByText(text: string): HTMLElement {
  return screen.getByText((_, element) => {
    if (!element || !element.classList.contains("zh-money-value")) return false;
    return element.textContent === text;
  });
}

function renderGrid(
  results: InvoiceItemSearchResultDto[],
  overrides: Partial<{
    searchTerm: string;
    focusIndex: number;
    onAdd: (item: InvoiceItemSearchResultDto) => void;
  }> = {},
) {
  const onAdd = overrides.onAdd ?? vi.fn();
  const utils = render(
    <SalesItemSearchResultsGrid
      results={results}
      searchTerm={overrides.searchTerm ?? "club"}
      focusIndex={overrides.focusIndex ?? -1}
      onAdd={onAdd}
      onHoverIndex={vi.fn()}
      registerResultRef={vi.fn()}
    />,
  );
  return { onAdd, ...utils };
}

describe("SalesItemSearchResultsGrid", () => {
  it("muestra el encabezado de columnas Código/Producto/Stock/Precio reg./Promo/Precio final/Agregar", () => {
    const { container } = renderGrid([makeResult()]);
    const header = container.querySelector(".sf-search-columns-header");
    expect(header).not.toBeNull();
    const headerText = header?.textContent ?? "";
    expect(headerText).toContain("Código");
    expect(headerText).toContain("Producto");
    expect(headerText).toContain("Stock");
    expect(headerText).toContain("Precio reg.");
    expect(headerText).toContain("Promo");
    expect(headerText).toContain("Precio final");
    expect(headerText).toContain("Agregar");
  });

  it("muestra código y nombre del producto, con highlight del término buscado", () => {
    const { container } = renderGrid([makeResult()], { searchTerm: "club" });
    expect(screen.getByText("15865")).not.toBeNull();
    expect(container.querySelector(".sf-result__name")?.textContent).toBe(
      "CLUB 850CC RB CAJA X12",
    );
    const mark = container.querySelector(".sf-search-highlight");
    expect(mark).not.toBeNull();
    expect(mark?.textContent?.toLowerCase()).toBe("club");
  });

  it("producto con descuento muestra Precio reg. (tachado) → Promo -5% → Precio final", () => {
    const { container } = renderGrid([
      makeResult({
        presentationPrice: price(2.09, 2.09, {
          listPrice: 2.2,
          priceListName: "Lista General",
          discountDescription: "Descuento 5% (regla general)",
        }),
      }),
    ]);

    expect(getMoneyValueByText("$2.20")).toBeTruthy();
    expect(getMoneyValueByText("$2.09")).toBeTruthy();
    expect(screen.getByText("-5%")).toBeTruthy();

    const normalValue = container.querySelector(".sf-result__price-normal");
    expect(normalValue?.className).not.toContain("--flat");
    const finalValue = getMoneyValueByText("$2.09");
    expect(finalValue.className).toContain("sf-result__price-final");
  });

  it("no muestra 'regla general' ni 'excepción' (texto técnico interno) en la fila principal", () => {
    const { container } = renderGrid([
      makeResult({
        presentationPrice: price(23.09, 26.55, {
          discountDescription: "Descuento 5% (regla general)",
          priceListName: "Lista General",
        }),
      }),
    ]);
    expect(screen.queryByText(/regla general/i)).toBeNull();
    expect(screen.queryByText(/excepción/i)).toBeNull();
    expect(screen.queryByText("Lista General")).toBeNull();
    const promoCell = container.querySelector(".sf-result__col-promo");
    expect(promoCell?.getAttribute("title")).toBe(
      "Descuento 5% (regla general) — Lista: Lista General",
    );
  });

  it("producto con recargo muestra +3%, y ajuste no porcentual muestra 'Ajuste aplicado'", () => {
    const { container, unmount } = renderGrid([
      makeResult({
        presentationPrice: price(10.3, 11.85, { listPrice: 10, discountDescription: "Recargo 3% (regla general)" }),
      }),
    ]);
    expect(screen.getByText("+3%")).toBeTruthy();
    unmount();

    renderGrid([
      makeResult({
        presentationPrice: price(8, 9.2, { listPrice: 10, discountDescription: "Precio fijo 8 (excepción)" }),
      }),
    ]);
    expect(screen.getByText("Ajuste aplicado")).toBeTruthy();
    expect(container).toBeDefined();
  });

  it("producto sin descuento muestra Promo '—' (sin inventar porcentaje)", () => {
    const { container } = renderGrid([
      makeResult(),
    ]);
    expect(container.querySelector(".sf-result__discount-tag")).toBeNull();
    expect(container.querySelector(".sf-result__col-promo")?.textContent).toBe(
      "—",
    );
  });

  it("stock bajo (≤5) sigue visible junto a la cantidad, sin mezclarse con el nombre", () => {
    const { container } = renderGrid([makeResult({ availableStock: "2" })]);
    expect(screen.getByText(/stock bajo/i)).not.toBeNull();
    const stockCell = container.querySelector(".sf-result__col-stock");
    expect(stockCell?.textContent).toMatch(/stock bajo/i);
    expect(stockCell?.textContent).not.toContain("CLUB 850CC RB CAJA X12");
  });

  it("sin stock (0) muestra el badge correspondiente y la cantidad real, nunca un guion", () => {
    const { container } = renderGrid([makeResult({ availableStock: "0" })]);
    expect(screen.getByText(/sin stock/i)).not.toBeNull();
    const qty = container.querySelector(".sf-result__stock-qty");
    expect(qty?.getAttribute("data-stock-state")).toBe("zero");
    expect(qty?.textContent).toMatch(/^0(\.0+)? UND$/);
  });

  // INVENTORY-AVAILABILITY-SSOT-01 — la disponibilidad está en unidad base: se rotula con la unidad
  // base del ítem, nunca con la presentación encontrada por el escaneo ni con "UDS" fijo.
  it("rotula el stock con la unidad base aunque el escaneo coincida con una presentación", () => {
    const { container } = renderGrid([
      makeResult({
        uomAbbrev: "kg",
        baseUomCode: "KG",
        availableStock: "30",
        packagingLevels: [
          { id: "base", name: "KILO", uomCode: "KG", baseQuantity: 1, barcode: null, isBaseUnit: true, isSaleDefault: false },
          { id: "box", name: "CAJA", uomCode: "KG", baseQuantity: 12, barcode: "786", isBaseUnit: false, isSaleDefault: true },
        ],
        matchedPackagingLevelId: "box",
      }),
      makeResult({ id: "no-abbrev", uomAbbrev: "", baseUomCode: "LT", availableStock: "2" }),
    ]);
    const quantities = [...container.querySelectorAll(".sf-result__stock-qty")].map((el) => el.textContent);
    expect(quantities[0]).toMatch(/^30(\.0+)? kg$/);
    expect(quantities[1]).toMatch(/^2(\.0+)? LT$/);
    expect(quantities.join(" ")).not.toMatch(/CAJA|UDS/);
  });

  // INVENTORY-AVAILABILITY-SSOT-01 — misma representación que las líneas POS (ZHStockAvailability).
  it("negativo, no inventariable y no determinado se diferencian sin inventar cero", () => {
    const { container } = renderGrid([
      makeResult({ id: "neg", availableStock: "-2.5" }),
      makeResult({ id: "svc", participatesInInventory: false, availableStock: null }),
      makeResult({ id: "unk", availableStock: null }),
    ]);
    const cells = [...container.querySelectorAll(".sf-result__col-stock")];
    expect(cells.map((c) => c.querySelector("[data-stock-state]")?.getAttribute("data-stock-state")))
      .toEqual(["negative", "notApplicable", "unknown"]);
    expect(cells[0]!.textContent).toContain("-2.5");
    expect(cells[0]!.textContent).toContain("Disponibilidad negativa");
    expect(cells[1]!.textContent).toBe("No aplica inventario");
    expect(cells[2]!.textContent).toBe("Stock no determinado");
    expect(cells[2]!.textContent).not.toMatch(/\b0\b|sin stock/i);
    // Diseño compacto: insignias en mayúsculas (Badge upper) y texto atenuado para los estados sin cantidad.
    expect(cells[0]!.querySelector(".badge--upper")).not.toBeNull();
    expect(cells[1]!.querySelector(".sf-result__stock-qty--muted")).not.toBeNull();
  });

  it("sin precio configurado muestra 'Sin precio' / 'Sin precio configurado', nunca $0.00", () => {
    renderGrid([makeResult({ salePriceWithoutTax: null, finalSalePrice: null, presentationPrice: null })]);
    expect(screen.getByText("Sin precio")).not.toBeNull();
    expect(screen.getByText("Sin precio configurado")).not.toBeNull();
    expect(screen.queryByText("$0.00")).toBeNull();
  });

  // PRICING-PRESENTATIONS-01 F4-C
  it("muestra la presentación leída y su precio propio, sin presentarlo como promoción ni usar el de la unidad", () => {
    const { container } = renderGrid([
      makeResult({
        salePriceWithoutTax: 1,
        finalSalePrice: 1.15,
        packagingLevels: [
          { id: "box", name: "CAJA X6", uomCode: "CAJA", baseQuantity: 6, barcode: "786", isBaseUnit: false, isSaleDefault: false },
        ],
        matchedPackagingLevelId: "box",
        presentationPrice: price(4.7, 5.41, { packagingLevelId: "box", priceListName: "Mayorista" }),
      }),
    ]);
    expect(screen.getByText("CAJA X6")).toBeTruthy();
    expect(getMoneyValueByText("$4.70")).toBeTruthy();
    expect(getMoneyValueByText("$5.41").className).toContain("sf-result__price-final");
    expect(container.querySelector(".sf-result__discount-tag")).toBeNull();
    expect(container.textContent).not.toContain("1.15");
  });

  it("un precio cero es un precio, no 'Sin precio'", () => {
    renderGrid([makeResult({ presentationPrice: price(0, 0) })]);
    expect(screen.queryByText("Sin precio")).toBeNull();
    expect(screen.getAllByText((_, el) => el?.classList.contains("zh-money-value") === true && el.textContent === "$0.00")).toHaveLength(2);
  });

  it("el botón Agregar llama a onAdd con el ítem correspondiente", () => {
    const onAdd = vi.fn();
    renderGrid([makeResult()], { onAdd });
    screen.getByRole("button", { name: /agregar/i }).click();
    expect(onAdd).toHaveBeenCalledWith(expect.objectContaining({ id: "item-1" }));
  });

  it("hacer click en la fila también llama a onAdd (misma acción que el botón)", () => {
    const onAdd = vi.fn();
    const { container } = renderGrid([makeResult()], { onAdd });
    const row = container.querySelector(".sf-result") as HTMLElement;
    row.click();
    expect(onAdd).toHaveBeenCalledWith(expect.objectContaining({ id: "item-1" }));
  });

  it("no introduce estilos inline", () => {
    const { container } = renderGrid([makeResult()]);
    expect(container.querySelectorAll("[style]").length).toBe(0);
  });
});
