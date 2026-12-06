// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, render } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import { mapInvoiceLinesToFormValues } from "../utils/salesInvoiceHydration";
import type { SalesInvoiceDto } from "../api/salesService";

// F1-B — paridad informativa: la misma línea reabierta muestra la misma información (precio de lista,
// tipo de precio, existencias e indicador, unidad y bodega) venga de una factura directa o de un
// pedido; la única diferencia es la protección de los datos comerciales (controles deshabilitados).

afterEach(cleanup);

const saved = {
  pricingTraceabilityVersion: 1,
  lines: [
    {
      itemId: "beer", warehouseId: "wh-1", description: "901002001 — PILSENER LATA TERMO 473CC",
      quantity: 2, unitPrice: 2.4348, vatCode: "4", discountPct: 0, iceCode: null, notes: null,
      packagingLevelId: null, uomCode: "19", baseUomCode: "19", conversionFactor: 1,
      snapshotSku: "901002001", snapshotItemName: "PILSENER LATA TERMO 473CC",
      listPriceAtSale: 2.4348, priceListName: "Precio base", pricingSource: "BaseSalePrice",
      priceListId: null, selectionSource: null, discountSource: null, discountDescription: null,
      warehouseName: "Bodega Principal", unitCostAtSale: null,
    },
  ],
} as unknown as SalesInvoiceDto;

// Existencias hidratadas al reabrir el borrador (loadForEdit, consulta oficial por ítem).
const lines = mapInvoiceLinesToFormValues(saved).map((l) => ({
  ...l,
  _stockQty: "10",
  _stockWarehouse: "Bodega Principal",
}));

const row = (commercialLocked: boolean) => {
  const view = render(
    <MemoryRouter>
      <SalesInvoiceDetailsSection
        lines={lines}
        readOnly={false}
        disabled={false}
        commercialLocked={commercialLocked}
        onRemoveLine={vi.fn()}
        onUpdateLine={vi.fn()}
        onAddItemLine={vi.fn()}
        onUpdateLineWarehouse={vi.fn()}
        warehouses={[{ id: "wh-1", name: "Bodega Principal" } as never]}
        selectedWarehouseId="wh-1"
        onWarehouseChange={vi.fn()}
        vatRates={{ "4": 15 }}
      />
    </MemoryRouter>,
  );
  const el = view.container.querySelector<HTMLElement>(".sf-product")!;
  const info = {
    text: el.textContent,
    controls: [...el.querySelectorAll<HTMLInputElement | HTMLButtonElement>("input, button, select")]
      .map((c) => c.disabled),
  };
  view.unmount();
  return info;
};

describe("Líneas de Facturación — paridad directa / desde pedido", () => {
  it("muestra precio de lista con su tipo, existencias e indicador en un borrador reabierto", () => {
    const { text } = row(false);
    expect(text).toMatch(/\$2\.43/);
    expect(text).toContain("PVP");
    expect(text).toContain("10.0000 UDS");
    expect(text).toContain("Disponible");
    expect(text).toContain("Bodega Principal");
    expect(text).not.toContain("Stock actual no consultado");
  });

  it("desde un pedido muestra exactamente la misma información, solo con controles protegidos", () => {
    const direct = row(false);
    const fromOrder = row(true);

    expect(fromOrder.text).toBe(direct.text);
    expect(direct.controls.some((disabled) => !disabled)).toBe(true);
    expect(fromOrder.controls.length).toBeGreaterThan(0);
    expect(fromOrder.controls.every((disabled) => disabled)).toBe(true);
  });
});
