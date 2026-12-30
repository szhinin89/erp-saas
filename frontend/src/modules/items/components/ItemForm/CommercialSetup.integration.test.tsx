// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { AxiosError, AxiosHeaders } from "axios";
import { MemoryRouter } from "react-router-dom";
import { ItemsPage } from "../../pages/ItemsPage";
import { itemService } from "../../api/itemService";
import { useItemUiStore } from "../../store/itemUiStore";
import { message } from "../../../../lib/messages";
import {
  presentationPricingFacade,
  type PresentationPriceDto,
  type PresentationSimulationRequest,
} from "../../../pricing/facades/presentationPricingFacade";
import type { ItemDetailDto } from "../../../../types/items";

const TYPE_ID = "11111111-1111-4111-8111-111111111111";
const BRAND_ID = "22222222-2222-4222-8222-222222222222";
const CATEGORY_ID = "33333333-3333-4333-8333-333333333333";
const access = vi.hoisted(() => ({ denied: new Set<string>() }));

vi.mock("../../../../i18n/i18n", () => {
  const t = (key: string, fallback?: unknown) => (typeof fallback === "string" ? fallback : key);
  return { useI18n: () => ({ t }), useOptionalI18n: () => ({ t }) };
});
vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (p: string) => !access.denied.has(p) }),
}));
vi.mock("../../../../components/items/ItemCodeConflicts", () => ({ ItemCodeConflicts: () => null }));
vi.mock("../../../../templates/ErpPageTemplate", () => ({
  ErpPageTemplate: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));
vi.mock("../../../masterData/facades/supplierPickerFacade", () => ({ SupplierSearchSelect: () => null }));
vi.mock("../../../pricing/facades/priceListLookupFacade", () => {
  const list = (id: string, name: string, validUntil: string | null = null) =>
    ({ id, code: id, name, currencyCode: "USD", isDefault: false, isActive: true, validFrom: null, validUntil });
  return { priceListLookupFacade: { list: vi.fn().mockResolvedValue([
    list("l1", "Mayorista"), list("l2", "Distribuidor"), list("l3", "Vencida", "2001-01-01")]) } };
});
vi.mock("../../../pricing/facades/presentationPricingFacade", () => ({
  presentationPricingFacade: { list: vi.fn(), create: vi.fn(), update: vi.fn(), setActive: vi.fn(), simulate: vi.fn() },
}));
vi.mock("../../../configuracion/empresa/facades/companyProfileLookupFacade", () => ({
  companyProfileLookupFacade: { getProfile: vi.fn().mockResolvedValue({ currencyCode: "USD" }) },
}));
vi.mock("../../../../lib/messages", () => ({ message: { warning: vi.fn(), success: vi.fn(), confirm: vi.fn() } }));
vi.mock("../../catalog/api/catalogService", () => ({
  attributeDefinitionService: { list: vi.fn().mockResolvedValue([]) },
  barcodeTypeService: { list: vi.fn().mockResolvedValue([]) },
}));
vi.mock("../../hooks/useItemTypeOptions", () => ({ useItemTypeOptions: () => ({ data: [] }) }));
vi.mock("../../../../components/items/ItemEditorModal/useItemCreationCatalogs", () => {
  const catalogs = {
    brandOptions: [{ id: "22222222-2222-4222-8222-222222222222", name: "Marca" }],
    categoryOptions: [{ id: "33333333-3333-4333-8333-333333333333", name: "Categoría" }],
    uomOptions: [{ code: "UNI", name: "Unidad", abbrev: "u" }, { code: "PAC", name: "Paca", abbrev: "pac" }, { code: "CAJ", name: "Caja", abbrev: "cj" }],
    vatRateOptions: [{ code: "4", name: "IVA 15%", percentage: 15 }, { code: "0", name: "IVA 0%", percentage: 0 }],
    iceRateOptions: [], irbpnrRateOptions: [],
    itemTypeOptions: [{ id: "11111111-1111-4111-8111-111111111111", name: "Físico" }],
    barcodeTypeOptions: [{ code: "EAN13", name: "EAN 13" }],
  };
  return { useItemCreationCatalogs: () => catalogs };
});
vi.mock("../../api/itemService", () => ({
  itemService: {
    getAll: vi.fn(), getById: vi.fn(), create: vi.fn(), update: vi.fn(), getPriceLists: vi.fn(), setPriceLists: vi.fn(),
    getProfitability: vi.fn(), quoteSalePrices: vi.fn(), replacePackagingLevels: vi.fn(),
  },
}));

const level = (id: string, name: string, n: number, baseQuantity: number) => ({
  id, name, level: n, baseQuantity, uomCode: n === 1 ? "UNI" : "CAJ", uomAbbrev: "u", barcode: null, weight: null,
  isBaseUnit: n === 1, isPurchaseDefault: false, isSaleDefault: n === 1, isActive: true });
const ITEM = {
  id: "item-1", sku: "SKU-1", shortName: "Nombre guardado", description: "Descripción", observations: null,
  itemTypeId: TYPE_ID, nature: "Product", participatesInInventory: true, defaultUomCode: "UNI",
  categoryNodeId: CATEGORY_ID, brandId: BRAND_ID, baseSalePrice: 2,
  taxConfig: { saleVatCode: "4", purchaseVatCode: "4", exciseTaxCode: null, irbpnrCode: null },
  saleConfig: { isForSale: true, maxDiscountPercent: 20, isAvailableOnWeb: false, isAvailableOnPOS: true, isAvailableOnMobile: false, isEcommerceActive: false },
  stockConfig: { stockControlEnabled: true, tracksLot: false, tracksSeries: false, allowDecimalQty: false, allowDecimalSale: false, minStockQty: null, maxStockQty: null },
  variants: [], images: [], unitConversions: [], substitutes: [], supplierCodes: [],
  packagingLevels: [level("u1", "UNIDAD", 1, 1), level("c12", "CAJA X12", 2, 12)],
} as unknown as ItemDetailDto;

const items = vi.mocked(itemService);
const pricing = vi.mocked(presentationPricingFacade);
let saved: PresentationPriceDto[] = [];
const price = (id: string, priceListId: string | null, value: number, isActive = true, rowVersion = 1) =>
  ({ id, itemId: "item-1", packagingLevelId: "c12", priceListId, price: value, isActive, rowVersion }) as PresentationPriceDto;

/** Servidor simulado: sin reglas; el precio de lista gana al general y este al proporcional (base × factor). */
const simulate = async (itemId: string | null, r: PresentationSimulationRequest) => {
  const p = r.presentation;
  const factor = p.conversionFactor ?? (p.packagingLevelId === "c12" ? 12 : 1);
  const stored = (list: string | null) => itemId === null ? undefined
    : saved.find((s) => s.packagingLevelId === p.packagingLevelId && s.priceListId === list && s.isActive)?.price;
  const general = p.generalPrice ? (p.generalPrice.price ?? undefined) : stored(null);
  return [null, "l1", "l2"].map((list) => {
    const own = list ? (p.listPrices?.find((x) => x.priceListId === list)?.price ?? stored(list)) : undefined;
    const netPrice = own ?? general ?? r.baseSalePrice * factor;
    const sale = (discountPercent: number) => {
      const net = netPrice * (1 - discountPercent / 100);
      return { discountPercent, netPrice: net, vatAmount: net * 0.15, iceAmount: 0, irbpnrAmount: 0, totalTax: net * 0.15, total: net * 1.15,
        cost: itemId ? 12 : null, marginAmount: itemId ? net - 12 : null, marginPercent: itemId ? 25 : null, marginStatus: itemId ? "SALUDABLE" : null };
    };
    return {
      priceListId: list, priceListName: list ?? "Base", currencyCode: "USD",
      presentation: {
        conversionFactor: factor, ruleDescription: null, generalPresentationPrice: general ?? null,
        origin: own !== undefined ? "ListPresentationPrice" : general !== undefined ? "GeneralPresentationPrice" : "ProportionalBasePrice",
        normal: sale(0), discounted: p.discountPercent === null ? null : sale(p.discountPercent),
      },
    } as const;
  });
};
const apiError = (status: number, code: string, user: string, errors?: Record<string, string[]>) =>
  new AxiosError(user, code, undefined, undefined, {
    status, statusText: "", headers: {}, config: { headers: new AxiosHeaders() },
    data: { code, message: { user }, data: errors ? { errors } : null },
  });

const field = (name: string) => document.querySelector(`[name="${name}"]`) as HTMLInputElement;
const fill = (name: string, value: string) => fireEvent.change(field(name), { target: { value } });
const button = (name: string, within_: HTMLElement = document.body) => within(within_).getByRole("button", { name }) as HTMLButtonElement;
const click = (name: string, scope?: HTMLElement) => fireEvent.click(button(name, scope));
const table = () => document.querySelector(".items-commercial__table") as HTMLElement;
const row = (name: string) => within(table()).getByRole("cell", { name }).closest("tr")!;
const GENERAL = "Sin lista (precio general)";
const presentationSelect = () => screen.getByLabelText("Presentación") as HTMLSelectElement;
const select = (label: string) => {
  const option = within(presentationSelect()).getByRole("option", { name: label }) as HTMLOptionElement;
  fireEvent.change(presentationSelect(), { target: { value: option.value } });
};
const typePrice = (name: string, value: string) =>
  fireEvent.change(within(row(name)).getByRole("textbox"), { target: { value } });
const shows = (name: string, text: string | RegExp) => waitFor(() => expect(row(name).textContent).toMatch(text));

async function open(mode: "new" | "edit" | "view") {
  const store = useItemUiStore.getState();
  if (mode === "new") { store.cancelEdit(); store.setActiveTab("nuevo"); }
  else if (mode === "edit") store.startEdit("item-1");
  else store.startView("item-1");
  render(<MemoryRouter><ItemsPage /></MemoryRouter>);
  await screen.findByLabelText("Presentación");
}
function fillRequired() {
  Object.entries({ sku: "SKU-9", shortName: "Agua", description: "Agua 1L", itemTypeId: TYPE_ID, defaultUomCode: "UNI",
    categoryNodeId: CATEGORY_ID, brandId: BRAND_ID, "taxConfig.saleVatCode": "4", "taxConfig.purchaseVatCode": "4",
    "barcodes.0.code": "750001", "barcodes.0.barcodeType": "EAN13" }).forEach(([n, v]) => fill(n, v));
  fireEvent.change(screen.getByPlaceholderText("0.00"), { target: { value: "2" } });
}
function addPresentation(name: string, uom: string, qty: string) {
  click("Agregar presentación");
  const editor = screen.getByPlaceholderText("PACA x12").closest("tr")!;
  const [nameInput, qtyInput] = within(editor).getAllByRole("textbox");
  fireEvent.change(nameInput, { target: { value: name } });
  fireEvent.change(within(editor).getByRole("combobox"), { target: { value: uom } });
  fireEvent.change(qtyInput, { target: { value: qty } });
  click("Aplicar", editor);
  return waitFor(() => expect(screen.queryByPlaceholderText("PACA x12")).toBeNull());
}
async function setPrice(name: string, value: string) {
  fireEvent.click(within(row(name)).getByRole("button", { name: /Configurar precio|Editar/ }));
  typePrice(name, value);
  fireEvent.click(within(row(name)).getByRole("button", { name: /Aplicar|Guardar/ }));
  await waitFor(() => expect(within(row(name)).queryByRole("textbox")).toBeNull());
}

beforeEach(() => {
  vi.clearAllMocks();
  access.denied.clear();
  saved = [];
  items.getAll.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50 });
  items.getById.mockResolvedValue(ITEM);
  items.create.mockResolvedValue({ id: "nuevo" } as never);
  items.getPriceLists.mockResolvedValue(["l1"]);
  items.setPriceLists.mockResolvedValue([]);
  items.getProfitability.mockResolvedValue(null as never);
  items.quoteSalePrices.mockResolvedValue([]);
  pricing.list.mockImplementation(async () => [...saved]);
  pricing.simulate.mockImplementation(simulate as never);
  vi.mocked(message.confirm).mockResolvedValue(true);
});
afterEach(cleanup);

describe("Alta con configuración comercial", () => {
  it("sin configurarla conserva el alta tradicional", async () => {
    await open("new");
    fillRequired();
    click("Crear ítem");
    await waitFor(() => expect(items.create).toHaveBeenCalledTimes(1));
    expect(items.create.mock.calls[0][0]).toMatchObject({ sku: "SKU-9", baseSalePrice: 2 });
    expect(items.create.mock.calls[0][0]).not.toHaveProperty("commercialConfiguration");
  });

  it("envía paquete, caja, listas y precios en un único POST y conserva el borrador si falla", async () => {
    await open("new");
    fillRequired();
    await addPresentation("PACA x6", "PAC", "6");
    await addPresentation("CAJA x12", "CAJ", "12");
    fireEvent.click(screen.getByLabelText("Mayorista"));
    fireEvent.click(await screen.findByLabelText("Distribuidor"));
    await waitFor(() => expect(row("Distribuidor")).toBeTruthy());

    select("CAJA x12 (×12)");
    await shows(GENERAL, /USD 24\.0.*Proporcional/);
    await setPrice(GENERAL, "20");
    await setPrice("Mayorista", "0");
    await shows("Mayorista", /precio cero.*Precio independiente de la lista/);
    await shows("Distribuidor", /Automático.*20\.0.*Precio general/);
    select("PACA x6 (×6)");
    await setPrice("Distribuidor", "11");

    // El borrador sobrevive a la navegación entre pestañas y a un rechazo del servidor.
    fireEvent.click(screen.getByRole("tab", { name: "Avanzado" }));
    items.create.mockRejectedValueOnce(apiError(422, "VALIDATION_ERROR", "Datos inválidos",
      { "commercialConfiguration.presentations[0].Name": ["Nombre rechazado"] }));
    click("Crear ítem");
    expect(await screen.findByText("Nombre rechazado")).toBeTruthy();
    expect(screen.getByRole("tabpanel").id).toBe("item-form-panel-principal");
    await shows("Distribuidor", "11.0");

    click("Crear ítem");
    await waitFor(() => expect(items.create).toHaveBeenCalledTimes(2));
    const [first, second] = items.create.mock.calls.map(([r]) => r.commercialConfiguration!);
    expect(second).toEqual(first);
    const [pack, box] = second.presentations!;
    expect([pack, box].map((p) => [p.name, p.level, p.baseQuantity, p.uomCode, p.isBaseUnit]))
      .toEqual([["PACA x6", 2, 6, "PAC", false], ["CAJA x12", 3, 12, "CAJ", false]]);
    expect(second.priceListIds).toEqual(["l1", "l2"]);
    expect(second.presentationPrices).toEqual([
      { presentationKey: box.key, priceListId: null, price: 20 },
      { presentationKey: box.key, priceListId: "l1", price: 0 },
      { presentationKey: pack.key, priceListId: "l2", price: 11 },
    ]);
    for (const call of [items.setPriceLists, items.replacePackagingLevels, pricing.create]) expect(call).not.toHaveBeenCalled();
  });

  it("la base no admite precio propio y quitar un precio vuelve a la resolución automática", async () => {
    await open("new");
    fillRequired();
    expect(within(table()).queryByRole("button")).toBeNull();
    await addPresentation("CAJA x12", "CAJ", "12");
    select("CAJA x12 (×12)");
    await setPrice(GENERAL, "20");
    await shows(GENERAL, "Independiente");
    fireEvent.click(within(row(GENERAL)).getByRole("button", { name: "Quitar" }));
    await shows(GENERAL, /Automático.*24\.0/);
  });

  it("un precio a medio escribir no se guarda con el ítem", async () => {
    await open("new");
    fillRequired();
    await addPresentation("CAJA x12", "CAJ", "12");
    select("CAJA x12 (×12)");
    click("Configurar precio", row(GENERAL));
    typePrice(GENERAL, "15");
    click("Crear ítem");
    await waitFor(() => expect(message.warning).toHaveBeenCalledTimes(1));
    expect(items.create).not.toHaveBeenCalled();
    expect((within(row(GENERAL)).getByRole("textbox") as HTMLInputElement).value).toBe("15");
  });

  it("sin permiso para editar ítems no ofrece la configuración que el servidor rechazaría", async () => {
    access.denied.add("items.edit");
    useItemUiStore.getState().setActiveTab("nuevo");
    render(<MemoryRouter><ItemsPage /></MemoryRouter>);
    expect(await screen.findByText(/requiere el permiso para editar ítems/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Agregar presentación" })).toBeNull();
  });
});

describe("Edición de precios por presentación", () => {
  it("crea, modifica, desactiva y reactiva con la rowVersion vigente y conserva los campos pendientes", async () => {
    await open("edit");
    await waitFor(() => expect(field("shortName").value).toBe("Nombre guardado"));
    fill("shortName", "Pendiente");
    select("CAJA X12 (×12)");
    const respond = (next: PresentationPriceDto) => async () => { saved = [next]; return next; };

    pricing.create.mockImplementation(respond(price("p1", null, 20)));
    await setPrice(GENERAL, "20");
    expect(pricing.create).toHaveBeenCalledWith("item-1", { packagingLevelId: "c12", priceListId: null, price: 20 });
    await shows(GENERAL, /Independiente.*20\.0/);

    pricing.update.mockImplementation(respond(price("p1", null, 0, true, 2)));
    await setPrice(GENERAL, "0");
    expect(pricing.update).toHaveBeenCalledWith("item-1", "p1", { price: 0, rowVersion: 1 });
    await shows(GENERAL, "precio cero");

    pricing.setActive.mockImplementation(respond(price("p1", null, 0, false, 3)));
    click("Desactivar", row(GENERAL));
    await shows(GENERAL, /Desactivado.*24\.0.*Proporcional/);
    expect(pricing.setActive).toHaveBeenCalledWith("item-1", "p1", { isActive: false, rowVersion: 2 });

    pricing.setActive.mockImplementation(respond(price("p1", null, 0, true, 4)));
    click("Reactivar", row(GENERAL));
    await shows(GENERAL, "precio cero");
    expect(pricing.setActive).toHaveBeenLastCalledWith("item-1", "p1", { isActive: true, rowVersion: 3 });
    expect(field("shortName").value).toBe("Pendiente");
    expect(items.getById).toHaveBeenCalledTimes(1);
  });

  it("ante un conflicto recarga, conserva lo escrito y reintenta con la versión nueva", async () => {
    saved = [price("p1", null, 20)];
    await open("edit");
    select("CAJA X12 (×12)");
    click("Editar", row(GENERAL));
    typePrice(GENERAL, "18");
    pricing.update.mockImplementationOnce(async () => {
      saved = [price("p1", null, 21, true, 7)];
      throw apiError(409, "CONCURRENCY_CONFLICT", "El precio fue modificado por otro usuario.");
    });
    click("Guardar", row(GENERAL));
    expect(await screen.findByText("El precio fue modificado por otro usuario.")).toBeTruthy();
    expect((within(row(GENERAL)).getByRole("textbox") as HTMLInputElement).value).toBe("18");
    expect(row(GENERAL).textContent).toContain("Valor guardado ahora: 21");
    pricing.update.mockResolvedValueOnce(price("p1", null, 18));
    click("Guardar", row(GENERAL));
    await waitFor(() => expect(pricing.update).toHaveBeenLastCalledWith("item-1", "p1", { price: 18, rowVersion: 7 }));
  });

  it("respeta los permisos de precios de listas", async () => {
    saved = [price("p1", "l1", 20)];
    ["pricing.create", "pricing.update"].forEach((p) => access.denied.add(p));
    await open("edit");
    select("CAJA X12 (×12)");
    expect(within(row("Mayorista")).getAllByRole("button").map((b) => b.textContent)).toEqual(["Desactivar"]);
    expect(button("Configurar precio", row(GENERAL))).toBeTruthy();
    cleanup();

    access.denied.add("pricing.view");
    await open("edit");
    expect(within(table()).getAllByRole("row")).toHaveLength(2);
    expect(screen.queryByText("Listas de precios del ítem")).toBeNull();
  });

  it("las listas se guardan aparte, con confirmación al retirar, y bloquean el guardado mientras cambian", async () => {
    await open("edit");
    fireEvent.click(screen.getByLabelText("Mayorista"));
    fireEvent.click(screen.getByLabelText("Distribuidor"));
    click("Actualizar ítem");
    await waitFor(() => expect(message.warning).toHaveBeenCalledTimes(1));
    expect(items.update).not.toHaveBeenCalled();
    items.setPriceLists.mockImplementation(async (_id, ids) => { items.getPriceLists.mockResolvedValue(ids); return ids; });
    click("Guardar listas");
    await waitFor(() => expect(row("Distribuidor")).toBeTruthy());
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(items.setPriceLists).toHaveBeenCalledWith("item-1", ["l2"]);
    expect(screen.queryByRole("button", { name: "Guardar listas" })).toBeNull();
  });

  it("en consulta muestra los precios y permite simular, sin acciones", async () => {
    saved = [price("p1", null, 20)];
    await open("view");
    select("CAJA X12 (×12)");
    await shows(GENERAL, /Independiente.*20\.0/);
    expect(within(table()).queryByRole("button")).toBeNull();
    expect((screen.getByLabelText("Mayorista") as HTMLInputElement).disabled).toBe(true);
    expect(button("Simular venta").disabled).toBe(false);
  });
});

describe("Simulación", () => {
  const cells = (concept: string) =>
    [...within(document.querySelector(`[id="${button("Simular venta").getAttribute("aria-controls")}"]`)!)
      .getByRole("cell", { name: concept }).closest("tr")!.cells].slice(1).map((c) => c.textContent);

  it("compara la venta normal con el descuento en la lista elegida y con los impuestos del formulario", async () => {
    saved = [price("p1", null, 20), price("p2", "l1", 16)];
    await open("edit");
    select("CAJA X12 (×12)");
    click("Simular venta");
    await shows("Mayorista", "16.0");
    fireEvent.change(screen.getByLabelText("Lista a simular"), { target: { value: "l1" } });
    fireEvent.change(screen.getByLabelText("Descuento temporal (%)"), { target: { value: "10" } });
    await waitFor(() => expect(cells("Precio neto").map(Number)).toEqual([16, 14.4]));
    expect(cells("Costo").map(Number)).toEqual([12, 12]);
    expect(cells("Margen")[0]).toContain("Saludable");
    // El precio proporcional se pide al servidor, no se calcula.
    const proportional = screen.getByText("Precio proporcional al precio base").parentElement!;
    await waitFor(() => expect(proportional.textContent).toContain("24.0"));
    expect(pricing.simulate.mock.calls.some(([, r]) => r.presentation.generalPrice?.price === null)).toBe(true);

    fill("taxConfig.saleVatCode", "0");
    await waitFor(() => expect(pricing.simulate.mock.calls.at(-1)![1].presentation.taxes.vatCode).toBe("0"));
    for (const call of [pricing.create, pricing.update, items.update]) expect(call).not.toHaveBeenCalled();
  });

  it("transmite el descuento máximo vacío, cero o positivo", async () => {
    await open("edit");
    const sent = () => {
      const request = pricing.simulate.mock.calls.at(-1)?.[1];
      return [request?.maxDiscountPercent, request?.clearMaxDiscountPercent];
    };
    await waitFor(() => expect(sent()).toEqual([20, false]));
    for (const [typed, expected] of [["", [null, true]], ["0", [0, false]], ["15", [15, false]]] as const) {
      fill("saleConfig.maxDiscountPercent", typed);
      await waitFor(() => expect(sent()).toEqual(expected));
    }
  });

  it("descarta la respuesta de un precio anterior que llega tarde", async () => {
    await open("edit");
    select("CAJA X12 (×12)");
    await shows(GENERAL, "24.0");
    const pendingAnswers: { price: number; send: () => void }[] = [];
    pricing.simulate.mockImplementation(((id: string, r: PresentationSimulationRequest) =>
      new Promise((resolve) => pendingAnswers.push({
        price: r.presentation.generalPrice?.price ?? -1, send: () => void simulate(id, r).then(resolve as never) }))) as never);
    click("Configurar precio", row(GENERAL));
    typePrice(GENERAL, "30");
    await waitFor(() => expect(pendingAnswers.map((p) => p.price)).toContain(30));
    typePrice(GENERAL, "31");
    await waitFor(() => expect(pendingAnswers.map((p) => p.price)).toContain(31));
    await act(async () => pendingAnswers.find((p) => p.price === 30)!.send());
    expect(row(GENERAL).textContent).toContain("Calculando");
    await act(async () => pendingAnswers.find((p) => p.price === 31)!.send());
    await shows(GENERAL, "31.0");
  });
});
