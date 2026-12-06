// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach, beforeEach } from "vitest";
import { render, cleanup, fireEvent } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import { SalesRepricingTable } from "./SalesRepricingTable";
import { roundToDecimals } from "../../../lib/sanitizers";
import { resolveInvoicedUnitPriceEdit } from "../utils/salesCalc";
import type { SalesOrderCalculatedLineDto } from "../orders/api/salesOrderService";
import { mapInvoiceLinesToFormValues } from "../utils/salesInvoiceHydration";
import { useState } from "react";
import { SalesInvoiceLineGridRow } from "./SalesInvoiceLineGridRow";
import type { SalesInvoiceDetailDto, SalesInvoiceDto } from "../api/salesService";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { buildRepricingPlan, mapResolvedPricingToLineFields } from "../hooks/useSalesCustomerRepricing";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import type { WarehouseDto } from "../../inventory/facades/warehouseLookupFacade";
import type { SalesRepricingPreviewItemDto } from "../api/salesRepricingPreviewService";

// SALES-INVOICED-PRICE-CONFIGURED-DECIMALS-07C3 — "Precio facturado" (UnitPrice) y el resto de
// precios de venta siempre con salesUnitPriceDecimals, sin hardcode 2 ni toFixed sobre binario.

// ZH-DESIGN-SYSTEM-PRECISION-03E: la escala se fija en la PrecisionPolicy REAL (fuente única que
// leen tanto getPrecisionPolicy() como los inputs con `precision`), no en un mock paralelo.
function setSalesDecimals(decimals: number) {
  setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, salesUnitPriceDecimals: decimals });
}

beforeEach(() => {
  setSalesDecimals(2);
});
afterEach(() => cleanup());

const WAREHOUSES: WarehouseDto[] = [{ id: "wh-1", name: "Bodega" } as WarehouseDto];

function line(overrides: Partial<SalesLineFormValues> = {}): SalesLineFormValues {
  return {
    _key: 1,
    itemId: "item-1",
    warehouseId: "wh-1",
    description: "MANJAR",
    quantity: 1,
    unitPrice: 0.495, // 0.55 -10%
    vatCode: "10",
    discountPct: 0,
    _sku: "M1",
    _name: "MANJAR",
    _pvp: 0.495,
    _basePrice: 0.55,
    _isManualPrice: false,
    ...overrides,
  };
}

function renderLines(
  lines: SalesLineFormValues[],
  opts: { readOnly?: boolean; onUpdateLine?: (k: number, f: string, v: unknown) => void } = {},
) {
  return render(
    <MemoryRouter>
      <SalesInvoiceDetailsSection
        lines={lines}
        readOnly={opts.readOnly ?? false}
        disabled={opts.readOnly ?? false}
        onRemoveLine={vi.fn()}
        onUpdateLine={opts.onUpdateLine ?? vi.fn()}
        onAddItemLine={vi.fn()}
        onUpdateLineWarehouse={vi.fn()}
        warehouses={WAREHOUSES}
        selectedWarehouseId="wh-1"
        onWarehouseChange={vi.fn()}
        vatRates={{ "10": 15 }}
      />
    </MemoryRouter>,
  );
}

const priceInput = (c: HTMLElement) =>
  c.querySelector<HTMLInputElement>(".sf-product__price-input")!;
const listPriceText = (c: HTMLElement) =>
  c.querySelector(".sf-product__pricelist-value")?.textContent ?? "";

describe("precio facturado unitario neto del descuento", () => {
  function EditableRow() {
    const [current, setCurrent] = useState(line({ unitPrice: 0.3, discountPct: 10, _basePrice: 0.3 }));
    const [snapshot, setSnapshot] = useState<SalesInvoiceDetailDto>();
    return <MemoryRouter>
      <SalesInvoiceLineGridRow
        line={current} backendLine={snapshot} readOnly={false} disabled={false} index={0}
        vatLabel="IVA 15%"
        warehouses={WAREHOUSES} selectedWarehouseId="wh-1"
        onUpdate={(_key, field, value) => setCurrent(previous => ({
          ...previous,
          ...(field === "invoicedUnitPrice"
            ? resolveInvoicedUnitPriceEdit(previous.unitPrice, Number(value), TEST_PRECISION_POLICY.percentageDecimals)
            : { [field]: value }),
        }))}
        onUpdateWarehouse={vi.fn()} onRemove={vi.fn()}
      />
      <output data-testid="reference-price">{current.unitPrice}</output>
      <button onClick={() => {
        // Simulate the existing wire contract: persistDraft sends both fields;
        // hydration reads them back without re-resolving live list/PVP metadata.
        const persisted = JSON.parse(JSON.stringify({ lines: [{
          ...current, listPriceAtSale: 0.3, taxableBase: 9.99,
          vatAmount: 9.99, taxInclusiveTotal: 9.99,
        }] })) as SalesInvoiceDto;
        setSnapshot(persisted.lines[0]);
        setCurrent(mapInvoiceLinesToFormValues(persisted)[0]);
      }}>Reabrir snapshot</button>
    </MemoryRouter>;
  }

  // ADR-053: en edición la fila no calcula importes fiscales ni reutiliza el snapshot persistido
  // (el reparto depende del documento completo): sin resultado vigente del servidor no muestra
  // importes. La relación comercial neto - descuento - precio de referencia sí es local.
  it.each([
    ["0.2250", "25.00", "0.3"],
    ["0.3000", "0.00", "0.3"],
    ["0.4000", "0.00", "0.4"],
  ])("editar neto %s sincroniza descuento y snapshot sin importes provisionales", (net, discount, reference) => {
    setSalesDecimals(4);
    const { container, getByText, getByTestId } = render(<EditableRow />);
    expect(priceInput(container).value).toBe("0.2700");
    const input = priceInput(container);
    fireEvent.focus(input);
    fireEvent.change(input, { target: { value: net } });
    fireEvent.blur(input);
    const assertRelation = () => {
      expect(priceInput(container).value).toBe(net);
      expect(container.querySelector<HTMLInputElement>(".sf-product__disc-input")?.value).toBe(discount);
      expect(getByTestId("reference-price").textContent).toBe(reference);
      expect(container.querySelector(".sf-product__total-amount")?.textContent ?? "").not.toMatch(/[0-9]/);
      expect(container.textContent).not.toContain("9.99");
    };
    assertRelation();
    fireEvent.click(getByText("Reabrir snapshot"));
    assertRelation();
    const discountInput = container.querySelector<HTMLInputElement>(".sf-product__disc-input")!;
    fireEvent.change(discountInput, { target: { value: "10" } });
    fireEvent.blur(discountInput);
    expect(priceInput(container).value).toBe(reference === "0.3" ? "0.2700" : "0.3600");
  });

  function row(
    discountPct: number,
    readOnly = false,
    onUpdate = vi.fn(),
    backendLine?: SalesInvoiceDetailDto,
    calculatedLine?: SalesOrderCalculatedLineDto,
  ) {
    return <MemoryRouter><SalesInvoiceLineGridRow
      line={line({ unitPrice: 0.3, discountPct })}
      backendLine={backendLine}
      calculatedLine={calculatedLine}
      readOnly={readOnly} disabled={readOnly} index={0}
      vatLabel="IVA 15%"
      warehouses={WAREHOUSES} selectedWarehouseId="wh-1"
      onUpdate={onUpdate} onUpdateWarehouse={vi.fn()} onRemove={vi.fn()}
    /></MemoryRouter>;
  }

  it.each([
    [0, 4, "0.3000", 0.30, 0.05, 0.35],
    [10, 4, "0.2700", 0.27, 0.04, 0.31],
    [1.15, 4, "0.2966", 0.30, 0.05, 0.35],
    [1.15, 5, "0.29655", 0.30, 0.05, 0.35],
  ])("dto %s con %s decimales muestra %s y los importes que calcula el servidor", (pct, decimals, expected, base, vat, total) => {
    setSalesDecimals(decimals);
    const server: SalesOrderCalculatedLineDto = {
      discountAmount: "0", taxableBase: String(base), taxInclusiveTotal: String(total), quantityInBaseUom: "1",
      taxes: [{ taxCode: "2", taxRateCode: "4", taxName: "IVA", rate: 15, taxableBase: String(base), taxAmount: String(vat) }],
    };
    const { container } = render(row(pct, false, vi.fn(), undefined, server));
    expect(priceInput(container).value).toBe(expected);
    expect(Array.from(container.querySelectorAll(".sf-product__subtotal-value"), el => el.textContent))
      .toEqual([`$${base.toFixed(2)}`, `$${vat.toFixed(2)}`]);
    expect(container.querySelector(".sf-product__total-amount")?.textContent).toBe(`$${total.toFixed(2)}`);
  });

  it("actualiza el neto al cambiar el descuento en la misma fila", () => {
    setSalesDecimals(4);
    const { container, rerender } = render(row(0));
    expect(priceInput(container).value).toBe("0.3000");
    rerender(row(10));
    expect(priceInput(container).value).toBe("0.2700");
    rerender(row(1.15));
    expect(priceInput(container).value).toBe("0.2966");
  });

  it("reabierto usa precio y porcentaje persistidos sin dividir la base fiscal", () => {
    setSalesDecimals(5);
    const backend = { unitPrice: 0.3, discountPct: 1.15, taxableBase: "0.3",
      vatAmount: "0.05", taxInclusiveTotal: "0.35" } as SalesInvoiceDetailDto;
    const { container } = render(row(1.15, true, vi.fn(), backend));
    expect(priceInput(container).value).toBe("0.29655");
    expect(priceInput(container).disabled).toBe(true);
  });

  it("foco y blur no persisten el neto como precio bruto ni aplican dos veces el descuento", () => {
    setSalesDecimals(4);
    const onUpdate = vi.fn();
    const { container } = render(row(10, false, onUpdate));
    const input = priceInput(container);
    fireEvent.focus(input);
    expect(input.value).toBe("0.2700");
    expect(input.getAttribute("aria-label")).toBe("Precio facturado sin IVA");
    expect(container.textContent).not.toContain("Precio unitario antes del descuento");
    fireEvent.blur(input);
    expect(input.value).toBe("0.2700");
    expect(onUpdate).not.toHaveBeenCalled();
    fireEvent.focus(input);
    fireEvent.change(input, { target: { value: "0.4000" } });
    fireEvent.blur(input);
    expect(onUpdate).toHaveBeenCalledWith(1, "invoicedUnitPrice", 0.4);
  });
});

describe("roundToDecimals — mitad hacia arriba como el backend", () => {
  it("0.495 → 0.50 / 0.495 / 0.495 con 2 / 3 / 4 decimales (toFixed daría 0.49)", () => {
    expect((0.495).toFixed(2)).toBe("0.49"); // el bug de fondo que se evita
    expect(roundToDecimals(0.495, 2)).toBe(0.5);
    expect(roundToDecimals(0.495, 3)).toBe(0.495);
    expect(roundToDecimals(0.495, 4)).toBe(0.495);
  });

  it("absorbe ruido binario de una multiplicación por conversionFactor (0.495 × 3)", () => {
    expect(0.495 * 3).not.toBe(1.485);
    expect(roundToDecimals(0.495 * 3, 2)).toBe(1.49);
    expect(roundToDecimals(0.495 * 3, 3)).toBe(1.485);
  });

  it("negativos, cero y no finitos", () => {
    expect(roundToDecimals(-0.495, 2)).toBe(-0.5);
    expect(roundToDecimals(0, 2)).toBe(0);
    expect(Number.isNaN(roundToDecimals(NaN, 2))).toBe(true);
  });
});

describe("línea de venta nueva — Precio facturado y Precio lista con decimales configurados", () => {
  it.each([
    [2, "0.50", "0.55"],
    [3, "0.495", "0.550"],
    [4, "0.4950", "0.5500"],
  ])("config %i decimales → precio facturado %s y precio lista %s", (decimals, invoiced, list) => {
    setSalesDecimals(decimals);
    const { container } = renderLines([line()]);
    expect(priceInput(container).value).toBe(invoiced);
    expect(listPriceText(container)).toContain(list); // antes: siempre 2 decimales
  });
});

describe("draft reabierto y factura autorizada (read-only)", () => {
  it.each([
    [2, "0.50"],
    [3, "0.495"],
    [4, "0.4950"],
  ])("draft reabierto (editable) con config %i → %s", (decimals, expected) => {
    setSalesDecimals(decimals);
    const { container } = renderLines([
      line({ _priceListIdAtSale: "l1", _priceListNameAtSale: "MAYORISTA001", _traceabilityVersionAtSale: 1 }),
    ]);
    expect(priceInput(container).value).toBe(expected);
  });

  it.each([
    [2, "0.50", "0.55"],
    [3, "0.495", "0.550"],
    [4, "0.4950", "0.5500"],
  ])("factura autorizada con config %i → facturado %s, lista %s", (decimals, invoiced, list) => {
    setSalesDecimals(decimals);
    const { container } = renderLines(
      [
        line({
          _listPriceAtSale: 0.55,
          _priceListIdAtSale: "l1",
          _priceListNameAtSale: "MAYORISTA001",
          _traceabilityVersionAtSale: 1,
        }),
      ],
      { readOnly: true },
    );
    expect(priceInput(container).value).toBe(invoiced);
    expect(listPriceText(container)).toContain(list);
  });
});

// ADR-053 §21 — el precio de la presentación lo calcula el servidor a salesUnitPriceDecimals
// (0.495 × caja de 3 = 1.485 → 1.49 con 2 decimales); la línea lo muestra sin recalcular.
describe("conversionFactor (venta por presentación)", () => {
  it.each([
    [2, 1.49, "1.49"],
    [3, 1.485, "1.485"],
    [4, 1.485, "1.4850"],
  ])("0.495 × caja de 3, config %i → %s", (decimals, presentationUnitPrice, expected) => {
    setSalesDecimals(decimals);
    const fields = mapResolvedPricingToLineFields(0.495, 0.55, "MAYORISTA001", null, presentationUnitPrice, "l1");
    const { container } = renderLines([line({ unitPrice: fields.unitPrice, conversionFactor: 3 })]);
    expect(priceInput(container).value).toBe(expected);
  });
});

describe("precio manual — foco/blur no lo altera", () => {
  it("blur sin cambios NO marca manual ni redondea el precio resuelto (config 2, resuelto 0.495)", () => {
    const onUpdateLine = vi.fn();
    const { container } = renderLines([line()], { onUpdateLine });
    const input = priceInput(container);
    fireEvent.focus(input);
    fireEvent.blur(input);
    expect(onUpdateLine).not.toHaveBeenCalled();
  });

  it("editar a un valor distinto sí se envía, ya con los decimales configurados", () => {
    setSalesDecimals(3);
    const onUpdateLine = vi.fn();
    const { container } = renderLines([line()], { onUpdateLine });
    const input = priceInput(container);
    fireEvent.change(input, { target: { value: "0.480" } });
    fireEvent.blur(input);
    expect(onUpdateLine).toHaveBeenCalledWith(1, "invoicedUnitPrice", 0.48);
  });

  it("línea manual (0.50 tecleado) se muestra con los decimales configurados", () => {
    setSalesDecimals(4);
    const { container } = renderLines([line({ unitPrice: 0.5, _isManualPrice: true })]);
    expect(priceInput(container).value).toBe("0.5000");
  });
});

describe("modal repricing — precios actual y nuevo con decimales configurados", () => {
  const rows = (current: number, next: number) => [
    {
      key: 1,
      itemId: "i",
      description: "MANJAR",
      currentUnitPrice: current,
      fields: mapResolvedPricingToLineFields(next, next, "L", null, next, "l1"),
    },
  ];

  it.each([
    [2, "0.60", "0.50"],
    [3, "0.600", "0.495"],
    [4, "0.6000", "0.4950"],
  ])("config %i → actual %s / nuevo %s", (decimals, current, next) => {
    setSalesDecimals(decimals); // 04E: la tabla declara precision="salesUnitPrice" (sin prop decimals)
    const { container } = render(<SalesRepricingTable rows={rows(0.6, 0.495)} />);
    const amounts = Array.from(container.querySelectorAll(".zh-money-value__amount")).map(
      (n) => n.textContent,
    );
    expect(amounts).toEqual([current, next]);
  });

  it("buildRepricingPlan compara con los mismos decimales configurados (0.495 vs 0.50 a 2 = sin cambio)", () => {
    const preview: SalesRepricingPreviewItemDto[] = [
      {
        itemId: "i",
        oldResolvedPrice: 0,
        newResolvedPrice: 0.495,
        newBasePrice: 0.55,
        changed: true,
        oldPriceListId: null,
        oldPriceListName: "PVP",
        newPriceListId: "l1",
        newPriceListName: "MAYORISTA001",
        oldSelectionSource: null,
        newSelectionSource: "Customer",
        newDiscountDescription: null,
        packagingLevelId: null,
        newPresentationUnitPrice: 0.495,
      },
    ];
    const lines = [
      { key: 1, itemId: "i", description: "MANJAR", unitPrice: 0.5, _priceListId: "l1" },
    ];
    expect(buildRepricingPlan(lines, preview, 2).priceChangedRows).toHaveLength(0); // 0.50 == 0.50
    expect(buildRepricingPlan(lines, preview, 3).priceChangedRows).toHaveLength(1); // 0.500 != 0.495
  });
});
