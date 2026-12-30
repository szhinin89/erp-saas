// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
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
import { apiError, BRAND_ID, CATEGORY_ID, generalRow, ITEM, price, TYPE_ID } from "./commercialSetupFixture";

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
  presentationPricingFacade: { list: vi.fn(), create: vi.fn(), update: vi.fn(), setActive: vi.fn(), simulate: vi.fn(),
    general: vi.fn(), generalPreview: vi.fn() },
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

const items = vi.mocked(itemService);
const pricing = vi.mocked(presentationPricingFacade);
let saved: PresentationPriceDto[] = [];
let unitCost: number | null = 1;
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
      const cost = itemId && unitCost !== null ? unitCost * factor : null;
      return { discountPercent, netPrice: net, vatAmount: net * 0.15, iceAmount: 0, irbpnrAmount: 0, totalTax: net * 0.15, total: net * 1.15,
        cost, marginAmount: cost === null ? null : net - cost, marginPercent: cost === null || net === 0 ? null : 25,
        marginStatus: cost === null ? null : net < cost ? "NEGATIVO" : "SALUDABLE" };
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
const field = (name: string) => document.querySelector(`[name="${name}"]`) as HTMLInputElement;
const fill = (name: string, value: string) => fireEvent.change(field(name), { target: { value } });
const button = (name: string | RegExp, within_: HTMLElement = document.body) => within(within_).getByRole("button", { name }) as HTMLButtonElement;
const click = (name: string | RegExp, scope?: HTMLElement) => fireEvent.click(button(name, scope));
const table = () => document.querySelector(".items-packaging-table") as HTMLElement;
/** Fila de una presentación; en edición su nombre está en un campo. */
const row = (name: string) => {
  const inputs = [...table().querySelectorAll<HTMLInputElement>("td:first-child input")];
  return (inputs.find((i) => i.value === name) ?? within(table()).getByText(name, { selector: "strong" })).closest("tr")!;
};
/** Grupo comercial de la fila como «precio origen»; en edición, el importe escrito y el modo elegido. */
const priceCell = (name: string) => {
  const cell = row(name).querySelector(".items-packaging-commercial") as HTMLElement;
  const [mode, value] = [...cell.querySelectorAll<HTMLElement>(".items-packaging-value")];
  const input = value.querySelector("input");
  const chosen = mode.querySelector('[aria-pressed="true"]') ?? mode;
  return `${input ? Number(input.value).toFixed(2) : value.textContent} ${chosen.textContent!.replace("Precio propio", "Propio")}`;
};
/** Fila abierta: sus grupos y, debajo, el contexto comercial. */
const detail = () => document.querySelector(".items-packaging-detail")?.closest("tr") as HTMLElement;
const general = () => detail().querySelector(".items-packaging-commercial") as HTMLElement;
const listRow = (name: string) => within(detail()).getByRole("cell", { name }).closest("tr")!;
const listMode = (name: string) => within(listRow(name)).getByRole("combobox") as HTMLSelectElement;
const ownPrice = (scope: HTMLElement) => within(scope).getByRole("textbox") as HTMLInputElement;
const typePrice = (scope: HTMLElement, value: string) => fireEvent.change(ownPrice(scope), { target: { value } });
const indicators = () => [...detail().querySelectorAll(".items-commercial__indicator .zh-summary-grid__value")].map((e) => e.textContent!.trim());
const shows = (scope: () => HTMLElement, text: string | RegExp) => waitFor(() => expect(scope().textContent).toMatch(text));
const openSaved = async () => { await open("edit"); await openDetail("CAJA X12"); };
async function openDetail(name: string) {
  click("Editar", row(name));
  await waitFor(() => expect(detail()).toBeTruthy());
}
async function setGeneralPrice(value: string) {
  click("Precio propio", general());
  typePrice(general(), value);
  click(/Aplicar precio|Guardar precio/, detail());
  await waitFor(() => expect(within(detail()).queryByRole("button", { name: /Aplicar precio|Guardar precio/ })).toBeNull());
}
async function setListPrice(name: string, value: string) {
  fireEvent.change(listMode(name), { target: { value: "own" } });
  typePrice(listRow(name), value);
  click(/Aplicar precio|Guardar precio/, listRow(name));
  await waitFor(() => expect(within(listRow(name)).queryByRole("button")).toBeNull());
}

async function open(mode: "new" | "edit" | "view") {
  const store = useItemUiStore.getState();
  if (mode === "new") { store.cancelEdit(); store.setActiveTab("nuevo"); }
  else if (mode === "edit") store.startEdit("item-1");
  else store.startView("item-1");
  render(<MemoryRouter><ItemsPage /></MemoryRouter>);
  await screen.findByRole("button", { name: "Agregar presentación" });
  await waitFor(() => expect(priceCell(mode === "new" ? "Unidad" : "UNIDAD")).toMatch(/Base/));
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
beforeEach(() => {
  vi.clearAllMocks();
  access.denied.clear();
  saved = [];
  unitCost = 1;
  items.getAll.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50 });
  items.getById.mockResolvedValue(ITEM);
  items.create.mockResolvedValue({ id: "nuevo" } as never);
  items.getPriceLists.mockResolvedValue(["l1"]);
  items.setPriceLists.mockResolvedValue([]);
  items.getProfitability.mockResolvedValue(null as never);
  items.quoteSalePrices.mockResolvedValue([]);
  pricing.list.mockImplementation(async () => [...saved]);
  pricing.simulate.mockImplementation(simulate as never);
  pricing.general.mockImplementation(async (_id, r) => r.packagingLevelIds.map((id) => generalRow(id, id === "c12" ? 12 : 1,
    saved.find((s) => s.packagingLevelId === id && s.priceListId === null && s.isActive)?.price, r.baseSalePrice)));
  pricing.generalPreview.mockImplementation(async (r) =>
    r.presentations.map((p) => generalRow(p.key, p.conversionFactor, p.generalPrice, r.baseSalePrice)));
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
    click("Modificar asignación");
    fireEvent.click(screen.getByLabelText("Mayorista"));
    fireEvent.click(await screen.findByLabelText("Distribuidor"));
    // Al aplicar una presentación nueva, su detalle queda abierto para fijar el precio.
    await addPresentation("PACA x6", "PAC", "6");
    await waitFor(() => expect(detail()).toBe(row("PACA x6")));
    await setListPrice("Distribuidor", "11");
    await addPresentation("CAJA x12", "CAJ", "12");
    await waitFor(() => expect(detail()).toBe(row("CAJA x12")));
    expect(document.querySelectorAll(".items-packaging-detail")).toHaveLength(1);
    await shows(general, /USD 24\.0/);
    await waitFor(() => expect(priceCell("CAJA x12")).toMatch(/24\.0.*Automático/));
    await setGeneralPrice("20");
    expect(priceCell("CAJA x12")).toMatch(/20\.0.*Propio/);
    await shows(() => listRow("Distribuidor"), /20\.0/);
    await setListPrice("Mayorista", "0");
    expect(ownPrice(listRow("Mayorista")).value).toBe("0");
    // Un detalle abierto sin cambios no impide guardar; el borrador sobrevive a un rechazo del servidor.
    fireEvent.click(screen.getByRole("tab", { name: "Avanzado" }));
    items.create.mockRejectedValueOnce(apiError(422, "VALIDATION_ERROR", "Datos inválidos",
      { "commercialConfiguration.presentations[0].Name": ["Nombre rechazado"] }));
    click("Crear ítem");
    expect(await screen.findByText("Nombre rechazado")).toBeTruthy();
    expect(screen.getByRole("tabpanel").id).toBe("item-form-panel-principal");
    expect(priceCell("CAJA x12")).toMatch(/20\.0.*Propio/);
    click("Crear ítem");
    await waitFor(() => expect(items.create).toHaveBeenCalledTimes(2));
    const [first, second] = items.create.mock.calls.map(([r]) => r.commercialConfiguration!);
    expect(second).toEqual(first);
    const [pack, box] = second.presentations!;
    expect([pack, box].map((p) => [p.name, p.level, p.baseQuantity, p.uomCode, p.isBaseUnit]))
      .toEqual([["PACA x6", 2, 6, "PAC", false], ["CAJA x12", 3, 12, "CAJ", false]]);
    expect(second.priceListIds).toEqual(["l1", "l2"]);
    expect(second.presentationPrices).toEqual([
      { presentationKey: pack.key, priceListId: "l2", price: 11 },
      { presentationKey: box.key, priceListId: null, price: 20 },
      { presentationKey: box.key, priceListId: "l1", price: 0 },
    ]);
    for (const call of [items.setPriceLists, items.replacePackagingLevels, pricing.create]) expect(call).not.toHaveBeenCalled();
  });

  it("la base usa el precio del ítem, sin precio propio ni costo todavía", async () => {
    await open("new");
    fillRequired();
    await waitFor(() => expect(priceCell("Unidad")).toMatch(/2\.0.*Base/));
    await openDetail("Unidad");
    await shows(detail, "Sin costo disponible");
    for (const role of ["button", "textbox"]) expect(within(general()).queryByRole(role)).toBeNull();
    expect(indicators().slice(1)).toEqual(["—", "—"]);
  });

  it("volver a automático recupera el precio que resuelve el servidor", async () => {
    await open("new");
    fillRequired();
    await addPresentation("CAJA x12", "CAJ", "12");
    await shows(general, /24\.0/);
    // El valor inicial es el precio efectivo vigente.
    click("Precio propio", general());
    expect(ownPrice(general()).value).toBe("24");
    typePrice(general(), "20");
    click("Aplicar precio", detail());
    await waitFor(() => expect(priceCell("CAJA x12")).toMatch(/20\.0.*Propio/));
    click("Automático", general());
    click("Aplicar precio", detail());
    await waitFor(() => expect(priceCell("CAJA x12")).toMatch(/24\.0.*Automático/));
  });

  it("mientras se agrega muestra el precio automático, sin permitir uno propio", async () => {
    await open("new");
    fillRequired();
    click("Agregar presentación");
    const editor = screen.getByPlaceholderText("PACA x12").closest("tr")!;
    fireEvent.change(within(editor).getAllByRole("textbox")[1], { target: { value: "12" } });
    await shows(general, /24\.0/);
    expect(within(general()).queryByRole("button")).toBeNull();
    expect(detail().textContent).toContain("Guarde la presentación");
  });

  it("un precio a medio escribir no se guarda con el ítem", async () => {
    await open("new");
    fillRequired();
    await addPresentation("CAJA x12", "CAJ", "12");
    click("Precio propio", general());
    typePrice(general(), "15");
    expect(button("Agregar presentación").disabled).toBe(true);
    click("Crear ítem");
    await waitFor(() => expect(message.warning).toHaveBeenCalledTimes(1));
    expect(items.create).not.toHaveBeenCalled();
    expect(ownPrice(general()).value).toBe("15");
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
  const respond = (next: PresentationPriceDto) => async () => { saved = [next]; return next; };
  it("una consulta muestra el precio de todas las presentaciones, sin simular ninguna", async () => {
    await open("edit");
    await waitFor(() => expect(priceCell("CAJA X12")).toMatch(/USD.*24\.0.*Automático/));
    expect(priceCell("UNIDAD")).toMatch(/USD.*2\.0.*Base/);
    expect(pricing.general.mock.calls).toEqual([["item-1", { baseSalePrice: 2, packagingLevelIds: ["u1", "c12"] }]]);
    expect(pricing.simulate).not.toHaveBeenCalled();
    for (const gone of ["Simular venta", "Precios por presentación y listas"]) expect(screen.queryByText(gone)).toBeNull();
  });

  it("crea, modifica, desactiva y reactiva con la rowVersion vigente y conserva los campos pendientes", async () => {
    await open("edit");
    await waitFor(() => expect(field("shortName").value).toBe("Nombre guardado"));
    fill("shortName", "Pendiente");
    await openDetail("CAJA X12");
    await shows(general, /24\.0/);
    pricing.create.mockImplementation(respond(price("p1", null, 20)));
    await setGeneralPrice("20");
    expect(pricing.create).toHaveBeenCalledWith("item-1", { packagingLevelId: "c12", priceListId: null, price: 20 });
    pricing.update.mockImplementation(respond(price("p1", null, 0, true, 2)));
    typePrice(general(), "0");
    click("Guardar precio", detail());
    await waitFor(() => expect(priceCell("CAJA X12")).toMatch(/0\.0.*Propio/));
    expect(pricing.update).toHaveBeenCalledWith("item-1", "p1", { price: 0, rowVersion: 1 });
    pricing.setActive.mockImplementation(respond(price("p1", null, 0, false, 3)));
    click("Automático", general());
    click("Guardar precio", detail());
    await waitFor(() => expect(priceCell("CAJA X12")).toMatch(/24\.0.*Automático/));
    expect(pricing.setActive).toHaveBeenCalledWith("item-1", "p1", { isActive: false, rowVersion: 2 });
    // Un registro inactivo se reutiliza: primero el valor y después su activación.
    pricing.update.mockImplementation(respond(price("p1", null, 22, false, 4)));
    pricing.setActive.mockImplementation(respond(price("p1", null, 22, true, 5)));
    await shows(general, /24\.0/);
    await setGeneralPrice("22");
    expect(pricing.update).toHaveBeenLastCalledWith("item-1", "p1", { price: 22, rowVersion: 3 });
    expect(pricing.setActive).toHaveBeenLastCalledWith("item-1", "p1", { isActive: true, rowVersion: 4 });
    expect(pricing.create).toHaveBeenCalledTimes(1);
    expect(field("shortName").value).toBe("Pendiente");
    expect(items.getById).toHaveBeenCalledTimes(1);
  });

  it("si solo falla la reactivación informa lo que quedó guardado y reintenta únicamente eso", async () => {
    saved = [price("p1", null, 20, false)];
    await openSaved();
    await shows(general, /24\.0/);
    pricing.update.mockImplementation(respond(price("p1", null, 22, false, 2)));
    pricing.setActive.mockRejectedValueOnce(apiError(500, "ERROR", "Servicio no disponible"));
    click("Precio propio", general());
    typePrice(general(), "22");
    click("Guardar precio", detail());
    expect(await screen.findByText(/sigue desactivado.*Servicio no disponible/)).toBeTruthy();
    expect(ownPrice(general()).value).toBe("22");
    pricing.setActive.mockImplementation(respond(price("p1", null, 22, true, 3)));
    click("Guardar precio", detail());
    await waitFor(() => expect(priceCell("CAJA X12")).toMatch(/22\.0.*Propio/));
    expect(pricing.update).toHaveBeenCalledTimes(1);
    expect(pricing.setActive).toHaveBeenLastCalledWith("item-1", "p1", { isActive: true, rowVersion: 2 });
  });

  it("ante un conflicto recarga, conserva lo escrito y reintenta con la versión nueva", async () => {
    saved = [price("p1", null, 20)];
    await openSaved();
    typePrice(general(), "18");
    pricing.update.mockImplementationOnce(async () => {
      saved = [price("p1", null, 21, true, 7)];
      throw apiError(409, "CONCURRENCY_CONFLICT", "El precio fue modificado por otro usuario.");
    });
    click("Guardar precio", detail());
    expect(await screen.findByText("El precio fue modificado por otro usuario.")).toBeTruthy();
    expect(ownPrice(general()).value).toBe("18");
    expect(detail().textContent).toContain("Valor guardado ahora: 21");
    pricing.update.mockImplementationOnce(respond(price("p1", null, 18, true, 8)));
    click("Guardar precio", detail());
    await waitFor(() => expect(pricing.update).toHaveBeenLastCalledWith("item-1", "p1", { price: 18, rowVersion: 7 }));
  });

  it("presentación y precio se guardan por separado: guardar una conserva el otro en edición", async () => {
    await openSaved();
    await shows(general, /24\.0/);
    click("Precio propio", general());
    typePrice(general(), "20");
    fireEvent.change(within(row("CAJA X12")).getAllByRole("textbox")[0], { target: { value: "CAJA GRANDE" } });
    const renamed = { ...ITEM, packagingLevels: [ITEM.packagingLevels[0], { ...ITEM.packagingLevels[1], name: "CAJA GRANDE" }] };
    items.replacePackagingLevels.mockResolvedValue(renamed);
    items.getById.mockResolvedValue(renamed);
    click("Guardar", row("CAJA GRANDE"));
    await waitFor(() => expect(within(row("CAJA GRANDE")).queryByRole("button", { name: "Guardar" })).toBeNull());
    expect(pricing.create).not.toHaveBeenCalled();
    expect(ownPrice(general()).value).toBe("20");
    expect(button("Guardar precio", detail())).toBeTruthy();
  });

  it("respeta los permisos de precios de listas", async () => {
    saved = [price("p1", "l1", 20)];
    ["pricing.create", "pricing.update"].forEach((p) => access.denied.add(p));
    await openSaved();
    // Puede volver a automático (desactivar), pero no escribir otro precio.
    expect(listMode("Mayorista").value).toBe("own");
    expect(within(listRow("Mayorista")).queryByRole("textbox")).toBeNull();
    expect(button("Precio propio", general())).toBeTruthy();
    cleanup();
    access.denied.add("pricing.delete");
    await openSaved();
    expect(within(listRow("Mayorista")).queryByRole("combobox")).toBeNull();
    expect(listRow("Mayorista").textContent).toMatch(/Precio propio.*20\.0/);
    cleanup();
    access.denied.add("pricing.view");
    await openSaved();
    expect(within(detail()).queryByRole("table")).toBeNull();
    expect(screen.queryByText("Listas de precios")).toBeNull();
  });

  it("las listas se guardan aparte, con confirmación al retirar, y bloquean el guardado mientras cambian", async () => {
    await openSaved();
    expect(within(detail()).queryByRole("cell", { name: "Distribuidor" })).toBeNull();
    click("Modificar asignación");
    fireEvent.click(screen.getByLabelText("Mayorista"));
    fireEvent.click(screen.getByLabelText("Distribuidor"));
    click("Actualizar ítem");
    await waitFor(() => expect(message.warning).toHaveBeenCalledTimes(1));
    expect(items.update).not.toHaveBeenCalled();
    items.setPriceLists.mockImplementation(async (_id, ids) => { items.getPriceLists.mockResolvedValue(ids); return ids; });
    click("Guardar listas");
    await waitFor(() => expect(listRow("Distribuidor")).toBeTruthy());
    expect(within(detail()).queryByRole("cell", { name: "Mayorista" })).toBeNull();
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(items.setPriceLists).toHaveBeenCalledWith("item-1", ["l2"]);
    expect(screen.queryByRole("button", { name: "Guardar listas" })).toBeNull();
  });

  it("en consulta muestra precios y rentabilidad, sin acciones de edición", async () => {
    saved = [price("p1", null, 20)];
    await open("view");
    expect(within(table()).queryByRole("button", { name: "Editar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Modificar asignación" })).toBeNull();
    click("Ver precios", row("CAJA X12"));
    await waitFor(() => expect(indicators()[0]).toMatch(/12\.0/));
    expect(general().textContent).toMatch(/20\.0/);
    for (const role of ["textbox", "combobox", "checkbox"]) expect(within(detail()).queryByRole(role)).toBeNull();
    expect(within(detail()).getAllByRole("button").map((b) => b.getAttribute("aria-expanded"))).toEqual(["true"]);
  });
});

describe("Rentabilidad de la presentación abierta", () => {
  it("muestra costo, utilidad y margen del servidor, incluida la pérdida, sin impedir guardar", async () => {
    unitCost = 3;
    await openSaved();
    await waitFor(() => expect(indicators()[0]).toMatch(/USD 36\.0/));
    expect(indicators()[1]).toMatch(/-12\.0/);
    click("Precio propio", general());
    typePrice(general(), "50");
    await waitFor(() => expect(indicators()[1]).toMatch(/USD 14\.0/));
    expect(indicators()[2]).toMatch(/^25.*%$/);
    typePrice(general(), "30");
    await waitFor(() => expect(indicators()[1]).toMatch(/-6\.0/));
    expect(button("Guardar precio", detail()).disabled).toBe(false);
    // Impuestos y factor en edición también viajan en la consulta.
    fill("taxConfig.saleVatCode", "0");
    fireEvent.change(within(row("CAJA X12")).getAllByRole("textbox")[1], { target: { value: "10" } });
    await waitFor(() => expect(pricing.simulate.mock.calls.at(-1)![1].presentation)
      .toMatchObject({ packagingLevelId: "c12", conversionFactor: 10, taxes: { vatCode: "0" }, generalPrice: { price: 30 } }));
    for (const call of [pricing.create, pricing.update, items.update]) expect(call).not.toHaveBeenCalled();
  });

  it("con precio cero la utilidad es la pérdida del costo y el margen no está definido", async () => {
    saved = [price("p1", null, 0)];
    await openSaved();
    await waitFor(() => expect(indicators()[1]).toMatch(/-12\.0/));
    expect(indicators()[2]).toBe("—");
  });

  it("sin costo no presenta una rentabilidad ficticia", async () => {
    unitCost = null;
    await openSaved();
    await waitFor(() => expect(indicators()).toEqual(["Sin costo disponible", "—", "—"]));
  });

  it("transmite el descuento máximo vacío, cero o positivo", async () => {
    await openSaved();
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
    await openSaved();
    await shows(general, /24\.0/);
    const pendingAnswers: { price: number; send: () => void }[] = [];
    pricing.simulate.mockImplementation(((id: string, r: PresentationSimulationRequest) =>
      new Promise((resolve) => pendingAnswers.push({
        price: r.presentation.generalPrice?.price ?? -1, send: () => void simulate(id, r).then(resolve as never) }))) as never);
    click("Precio propio", general());
    typePrice(general(), "30");
    await waitFor(() => expect(pendingAnswers.map((p) => p.price)).toContain(30));
    typePrice(general(), "31");
    await waitFor(() => expect(pendingAnswers.map((p) => p.price)).toContain(31));
    await act(async () => pendingAnswers.find((p) => p.price === 30)!.send());
    expect(indicators()[1]).toBe("—");
    await act(async () => pendingAnswers.find((p) => p.price === 31)!.send());
    await waitFor(() => expect(indicators()[1]).toMatch(/19\.0/));
  });
});
