// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ItemFormTabs } from "./ItemFormTabs";
import { itemService } from "../../api/itemService";
import { message } from "../../../../lib/messages";
import type { ItemDetailDto } from "../../../../types/items";

const TYPE_ID = "11111111-1111-4111-8111-111111111111";
const BRAND_ID = "22222222-2222-4222-8222-222222222222";
const CATEGORY_ID = "33333333-3333-4333-8333-333333333333";

vi.mock("../../../../i18n/i18n", () => {
  const t = (key: string, fallback?: string) => (typeof fallback === "string" ? fallback : key);
  return { useI18n: () => ({ t }), useOptionalI18n: () => ({ t }) };
});
vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: () => true }),
}));
vi.mock("../../../../components/items/ItemCodeConflicts", () => ({ ItemCodeConflicts: () => null }));
vi.mock("../../../masterData/facades/supplierPickerFacade", () => ({ SupplierSearchSelect: () => null }));
vi.mock("../../../pricing/facades/priceListLookupFacade", () => ({
  priceListLookupFacade: { list: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../../pricing/facades/presentationPricingFacade", () => ({
  presentationPricingFacade: { list: vi.fn().mockResolvedValue([]), simulate: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../../configuracion/empresa/facades/companyProfileLookupFacade", () => ({
  companyProfileLookupFacade: { getProfile: vi.fn().mockResolvedValue({ currencyCode: "USD" }) },
}));
vi.mock("../../../../lib/messages", () => ({ message: { warning: vi.fn(), confirm: vi.fn() } }));
vi.mock("../../catalog/api/catalogService", () => ({
  attributeDefinitionService: { list: vi.fn().mockResolvedValue([]) },
  barcodeTypeService: { list: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../../../components/items/ItemEditorModal/useItemCreationCatalogs", () => {
  const catalogs = {
    brandOptions: [{ id: "22222222-2222-4222-8222-222222222222", name: "Marca" }],
    categoryOptions: [{ id: "33333333-3333-4333-8333-333333333333", name: "Categoría" }],
    uomOptions: [{ code: "UNI", name: "Unidad", abbrev: "u" }, { code: "PAC", name: "Paca", abbrev: "pac" }],
    vatRateOptions: [{ code: "4", name: "IVA 15%", percentage: 15 }],
    iceRateOptions: [],
    irbpnrRateOptions: [],
    itemTypeOptions: [{ id: "11111111-1111-4111-8111-111111111111", name: "Físico" }],
    barcodeTypeOptions: [{ code: "EAN13", name: "EAN 13" }],
  };
  return { useItemCreationCatalogs: () => catalogs };
});
vi.mock("../../api/itemService", () => ({
  itemService: {
    getById: vi.fn(),
    getProfitability: vi.fn().mockResolvedValue(null),
    quoteSalePrices: vi.fn().mockResolvedValue([]),
    addBarcode: vi.fn(),
    disableBarcode: vi.fn(),
    replacePackagingLevels: vi.fn(),
    getPriceLists: vi.fn().mockResolvedValue([]),
  },
}));

const ITEM = {
  id: "item-1", sku: "SKU-1", shortName: "Nombre guardado", description: "Descripción", observations: null,
  itemTypeId: TYPE_ID, nature: "Product", participatesInInventory: true, defaultUomCode: "UNI",
  categoryNodeId: CATEGORY_ID, brandId: BRAND_ID, baseSalePrice: 10,
  taxConfig: { saleVatCode: "4", purchaseVatCode: "4", exciseTaxCode: null, irbpnrCode: null },
  saleConfig: { isForSale: true, maxDiscountPercent: 5, isAvailableOnWeb: false, isAvailableOnPOS: true,
    isAvailableOnMobile: false, isEcommerceActive: false, isFavorite: false },
  stockConfig: { stockControlEnabled: true, tracksLot: false, tracksSeries: false, allowDecimalQty: false,
    allowDecimalSale: false, minStockQty: null, maxStockQty: null },
  variants: [{ id: "var-1", sku: "SKU-1", name: "Base", isDefault: true, sortOrder: 0, isActive: true, attributes: [],
    barcodes: [{ id: "bc-1", code: "750001", barcodeType: "EAN13", isPrimary: true }] }],
  images: [], unitConversions: [], substitutes: [], supplierCodes: [],
  packagingLevels: [{ id: "pk-1", name: "UNIDAD X1", level: 1, baseQuantity: 1, uomCode: "UNI", uomAbbrev: "u",
    barcode: null, weight: null, isBaseUnit: true, isPurchaseDefault: true, isSaleDefault: true, isActive: true }],
} as unknown as ItemDetailDto;

const service = vi.mocked(itemService);
const onSubmit = vi.fn();

async function renderForm(props: { itemId?: string; disabled?: boolean } = { itemId: "item-1" }) {
  render(
    <MemoryRouter>
      <ItemFormTabs submitting={false} onSubmit={onSubmit} {...props} />
    </MemoryRouter>,
  );
  const name = (await screen.findByLabelText(/^Nombre comercial/)) as HTMLInputElement;
  if (props.itemId) await waitFor(() => expect(name.value).toBe("Nombre guardado"));
  return name;
}
const tab = (name: string) => fireEvent.click(screen.getByRole("tab", { name }));
const submit = (name = "Actualizar ítem") => fireEvent.click(screen.getByRole("button", { name }));
const discount = () => screen.getByLabelText("Descuento máximo permitido (%)") as HTMLInputElement;

beforeEach(() => {
  vi.clearAllMocks();
  service.getById.mockResolvedValue(ITEM);
  service.getProfitability.mockResolvedValue(null as never);
  service.quoteSalePrices.mockResolvedValue([]);
  service.getPriceLists.mockResolvedValue([]);
  service.replacePackagingLevels.mockResolvedValue({ ...ITEM });
  service.addBarcode.mockResolvedValue(undefined as never);
});
afterEach(cleanup);

describe("ItemFormTabs — distribución", () => {
  it("presentaciones y descuento máximo tienen una única ubicación de edición, en Principal", async () => {
    await renderForm();
    const principal = screen.getByRole("tabpanel", { name: "Principal" });
    expect(within(principal).getByRole("button", { name: "Agregar presentación" })).toBeTruthy();
    expect(within(principal).getByLabelText("Descuento máximo permitido (%)")).toBeTruthy();

    ["Inventario", "Imágenes", "Avanzado"].forEach(tab);
    expect(screen.getAllByText(/^Presentaciones y empaques/)).toHaveLength(1);
    expect(screen.getAllByText("Descuento máximo permitido (%)")).toHaveLength(1);
  });

  it("en creación las presentaciones se configuran sin un ítem guardado", async () => {
    await renderForm({});
    expect(screen.getByRole("button", { name: "Agregar presentación" })).toBeTruthy();
    expect(screen.queryByText("Disponible después de guardar el ítem.")).toBeNull();
    expect(service.getById).not.toHaveBeenCalled();
  });

  it("en consulta no permite editar ni guardar", async () => {
    const name = await renderForm({ itemId: "item-1", disabled: true });
    expect(name.disabled).toBe(true);
    expect(discount().disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Agregar presentación" }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Con IVA" }) as HTMLButtonElement).disabled).toBe(true);
    expect(screen.queryByRole("button", { name: "Actualizar ítem" })).toBeNull();
  });
});

describe("ItemFormTabs — cambios pendientes", () => {
  it("guardar una presentación conserva los campos modificados y los envía al actualizar", async () => {
    const name = await renderForm();
    fireEvent.change(name, { target: { value: "Nombre pendiente" } });
    fireEvent.change(discount(), { target: { value: "12" } });

    fireEvent.click(screen.getByRole("button", { name: "Agregar presentación" }));
    const row = screen.getByPlaceholderText("PACA x12").closest("tr")!;
    const [presentation, quantity] = within(row).getAllByRole("textbox");
    fireEvent.change(presentation, { target: { value: "PACA x12" } });
    fireEvent.change(within(row).getByRole("combobox"), { target: { value: "PAC" } });
    fireEvent.change(quantity, { target: { value: "12" } });
    // El refresco devuelve además un dato no modificado localmente: ese sí se actualiza.
    service.getById.mockResolvedValue({ ...ITEM, description: "Descripción del servidor" });
    fireEvent.click(within(row).getByRole("button", { name: "Guardar" }));

    await waitFor(() =>
      expect((screen.getByLabelText(/^Descripción completa/) as HTMLInputElement).value).toBe("Descripción del servidor"));
    expect(name.value).toBe("Nombre pendiente");
    expect(discount().value).toBe("12");

    submit();
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    expect(onSubmit.mock.calls[0][0]).toMatchObject({
      shortName: "Nombre pendiente", description: "Descripción del servidor", baseSalePrice: 10,
      saleConfig: { maxDiscountPercent: 12, isAvailableOnPOS: true },
    });
  });

  it("agregar un código de barras conserva los campos modificados", async () => {
    const name = await renderForm();
    fireEvent.change(name, { target: { value: "Nombre pendiente" } });
    fireEvent.click(screen.getByRole("button", { name: "Agregar código de barras" }));
    const row = screen.getByPlaceholderText("7501234567890").closest("tr")!;
    fireEvent.change(within(row).getByRole("textbox"), { target: { value: "750002" } });
    fireEvent.change(within(row).getByRole("combobox"), { target: { value: "EAN13" } });
    service.getById.mockResolvedValue({ ...ITEM });
    fireEvent.click(within(row).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(service.getById).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(screen.queryByPlaceholderText("7501234567890")).toBeNull());
    expect(name.value).toBe("Nombre pendiente");
  });

  it("cambiar de pestaña conserva el borrador de una presentación y el modo de precio", async () => {
    await renderForm();
    fireEvent.click(screen.getByRole("button", { name: "Con IVA" }));
    fireEvent.click(screen.getByRole("button", { name: "Agregar presentación" }));
    fireEvent.change(screen.getByPlaceholderText("PACA x12"), { target: { value: "CAJA x24" } });
    tab("Inventario");
    expect(screen.getByRole("tabpanel").id).toBe("item-form-panel-inventory");
    tab("Principal");
    expect((screen.getByPlaceholderText("PACA x12") as HTMLInputElement).value).toBe("CAJA x24");
    expect(screen.getByRole("button", { name: "Con IVA" }).getAttribute("aria-pressed")).toBe("true");
  });

  it("no guarda el ítem mientras haya una presentación en edición", async () => {
    await renderForm();
    fireEvent.click(screen.getByRole("button", { name: "Agregar presentación" }));
    submit();
    await waitFor(() => expect(message.warning).toHaveBeenCalledTimes(1));
    expect(onSubmit).not.toHaveBeenCalled();
    const row = screen.getByPlaceholderText("PACA x12").closest("tr")!;
    fireEvent.click(within(row).getByRole("button", { name: "Cancelar" }));
    submit();
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
  });
});

describe("ItemFormTabs — campos numéricos opcionales", () => {
  const LIMITED = { ...ITEM, stockConfig: { ...ITEM.stockConfig, minStockQty: 2, maxStockQty: 8 } } as ItemDetailDto;
  const field = (label: string) => screen.getByLabelText(label) as HTMLInputElement;
  const fill = (discountValue: string, min: string, max: string) => {
    fireEvent.change(discount(), { target: { value: discountValue } });
    tab("Inventario");
    fireEvent.change(field("Stock mínimo"), { target: { value: min } });
    fireEvent.change(field("Stock máximo"), { target: { value: max } });
  };
  const saved = async () => {
    submit();
    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const { saleConfig, stockConfig } = onSubmit.mock.calls[0][0];
    return [saleConfig.maxDiscountPercent, stockConfig.minStockQty, stockConfig.maxStockQty];
  };

  it.each([
    ["limpiarlos guarda null, no cero", ["", "", ""], [null, null, null]],
    ["modificarlos guarda el número", ["12.5", "3", "9.25"], [12.5, 3, 9.25]],
    ["cero se conserva como cero", ["0", "0", "0"], [0, 0, 0]],
  ])("%s", async (_name, [d, min, max], expected) => {
    service.getById.mockResolvedValue(LIMITED);
    await renderForm();
    fill(d, min, max);
    expect(await saved()).toEqual(expected);
  });

  it("sin valor en el servidor permanecen null al abrir Inventario, refrescar y guardar", async () => {
    service.getById.mockResolvedValue({ ...ITEM, saleConfig: { ...ITEM.saleConfig, maxDiscountPercent: null } });
    await renderForm();
    tab("Inventario");
    expect([discount().value, field("Stock mínimo").value, field("Stock máximo").value]).toEqual(["", "", ""]);
    tab("Principal");
    fireEvent.click(screen.getAllByRole("button", { name: "Quitar" })[0]);
    await waitFor(() => expect(service.getById).toHaveBeenCalledTimes(2));
    expect(await saved()).toEqual([null, null, null]);
  });
});

describe("ItemFormTabs — errores", () => {
  it("un descuento máximo inválido abre Principal", async () => {
    await renderForm();
    fireEvent.change(discount(), { target: { value: "150" } });
    tab("Avanzado");
    submit();
    await waitFor(() => expect(screen.getByRole("tabpanel").id).toBe("item-form-panel-principal"));
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("límites de stock inconsistentes abren Inventario", async () => {
    await renderForm();
    tab("Inventario");
    fireEvent.change(screen.getByLabelText("Stock mínimo"), { target: { value: "10" } });
    fireEvent.change(screen.getByLabelText("Stock máximo"), { target: { value: "5" } });
    tab("Principal");
    submit();
    await waitFor(() => expect(screen.getByRole("tabpanel").id).toBe("item-form-panel-inventory"));
    expect(onSubmit).not.toHaveBeenCalled();
  });
});
