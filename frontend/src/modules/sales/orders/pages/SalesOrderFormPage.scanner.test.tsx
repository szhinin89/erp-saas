// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: () => true }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: { searchItems: vi.fn(), itemPricing: vi.fn(), calculate: vi.fn(), stock: vi.fn() },
}));
vi.mock("../../../inventory/facades/warehouseLookupFacade", () => ({
  warehouseLookupFacade: { list: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../../masterData/facades/paymentTermLookupFacade", () => ({
  paymentTermLookupFacade: { list: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../../masterData/facades/businessPartnerLookupFacade", () => ({
  businessPartnerLookupFacade: { getSalesSettings: vi.fn().mockResolvedValue({ paymentTermId: null }) },
}));
vi.mock("../../components/CustomerPicker", () => ({
  CustomerPicker: ({ onChange }: { onChange: (c: { id: string }) => void }) => (
    <button type="button" onClick={() => onChange({ id: "cust-1" })}>
      elegir cliente
    </button>
  ),
}));

import { salesOrderService } from "../api/salesOrderService";
import { SalesOrderFormPage } from "./SalesOrderFormPage";

const SERVICE_ITEM = {
  id: "item-s",
  sku: "SRV",
  description: "Instalación",
  productFamilyName: null,
  uomAbbrev: "UN",
  participatesInInventory: false,
  warehouseName: null,
  availableStock: null,
  averageCost: null,
  salePriceWithoutTax: 15,
  finalSalePrice: 17.25,
  vatDisplay: "IVA 15%",
  iceDisplay: "—",
  vatCode: "4",
  iceCode: null,
  baseUomCode: "UNIT",
  packagingLevels: [],
  matchedPackagingLevelId: null,
  priceListName: null,
  discountDescription: null,
  discountedSalePriceWithoutTax: null,
  discountedFinalSalePrice: null,
  presentationPrice: null,
};

const view = () =>
  render(
    <I18nProvider>
      <MemoryRouter>
        <SalesOrderFormPage />
      </MemoryRouter>
    </I18nProvider>,
  );

beforeEach(() => {
  vi.mocked(salesOrderService.calculate).mockReturnValue(new Promise(() => {}));
  vi.mocked(salesOrderService.stock).mockResolvedValue([]);
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("SalesOrderFormPage — lector de códigos", () => {
  // PRICING-PRESENTATIONS-01 F4-C — un lector escribe el código y envía Enter antes de la espera del buscador.
  it("el lector agrega la presentación de su código con su precio y deja el buscador listo para el siguiente", async () => {
    const box = { id: "box", name: "Caja x6", uomCode: "CAJA", baseQuantity: 6, barcode: "786001", isBaseUnit: false, isSaleDefault: false };
    vi.mocked(salesOrderService.searchItems).mockImplementation(async ({ q }) =>
      q === "786001" ? [{ ...SERVICE_ITEM, packagingLevels: [box], matchedPackagingLevelId: "box" }] : []);
    vi.mocked(salesOrderService.itemPricing).mockResolvedValue({ unitPrice: 1, presentationUnitPrice: 5 } as never);
    view();
    const input = () => screen.getByLabelText("Buscar producto o servicio") as HTMLInputElement;
    const scan = (code: string) => {
      fireEvent.change(input(), { target: { value: code } });
      fireEvent.keyDown(input(), { key: "Enter" });
    };

    scan("786001");
    await screen.findByText("SRV — Instalación");
    expect(salesOrderService.searchItems).toHaveBeenCalledTimes(1);
    expect(salesOrderService.itemPricing).toHaveBeenCalledWith("item-s", undefined, "box");
    expect((screen.getByRole("option", { name: "Caja x6" }).closest("select") as HTMLSelectElement).value).toBe("box");
    expect(Number((screen.getByLabelText(/precio/i) as HTMLInputElement).value)).toBe(5);
    await waitFor(() => expect(document.activeElement).toBe(input()));

    // Código inexistente: no agrega nada.
    scan("000000");
    expect(await screen.findByText("Sin resultados.")).toBeTruthy();
    expect(screen.getAllByText("SRV — Instalación")).toHaveLength(1);
    expect(salesOrderService.itemPricing).toHaveBeenCalledTimes(1);
  });

  it("un producto con descripción de 300 caracteres se agrega sin SKU antepuesto ni truncamiento", async () => {
    const description = "N".repeat(300);
    vi.mocked(salesOrderService.searchItems).mockResolvedValue([{ ...SERVICE_ITEM, description }]);
    vi.mocked(salesOrderService.itemPricing).mockResolvedValue({ unitPrice: 15 } as never);
    view();
    fireEvent.change(screen.getByLabelText("Buscar producto o servicio"), { target: { value: "insta" } });
    fireEvent.click(await screen.findByRole("button", { name: /agregar/i }, { timeout: 2000 }));
    await waitFor(() => expect(document.querySelector(".so-line__title")?.textContent).toBe(description));
  });

  it("descarta el código leído si la búsqueda cambia antes de responder", async () => {
    let resolve!: (rows: never) => void;
    vi.mocked(salesOrderService.searchItems)
      .mockReturnValueOnce(new Promise((done) => { resolve = done; }))
      .mockResolvedValue([]);
    view();
    const input = screen.getByLabelText("Buscar producto o servicio");
    fireEvent.change(input, { target: { value: "786001" } });
    fireEvent.keyDown(input, { key: "Enter" });
    fireEvent.click(screen.getByText("elegir cliente"));
    resolve([SERVICE_ITEM] as never);
    await waitFor(() => expect(salesOrderService.searchItems).toHaveBeenCalledTimes(2), { timeout: 2000 });
    expect(salesOrderService.itemPricing).not.toHaveBeenCalled();
  });
});
