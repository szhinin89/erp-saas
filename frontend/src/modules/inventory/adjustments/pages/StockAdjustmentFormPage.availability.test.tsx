// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";
import { StockAdjustmentFormPage } from "./StockAdjustmentFormPage";
import { stockAdjustmentsService } from "../api/stockAdjustmentsService";
import { inventoryAdjustmentReasonsService } from "../../adjustmentReasons/api/inventoryAdjustmentReasonsService";
import { warehouseService } from "../../warehouses/api/warehouseService";
import { stockService } from "../../stock/api/stockService";
import { itemLookupFacade } from "../../../items/facades/itemLookupFacade";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { message } from "../../../../lib/messages";
import type { StockAdjustmentDto } from "../types";
import type { InventoryAdjustmentReasonDto } from "../../adjustmentReasons/types";

/**
 * INVENTORY-AVAILABILITY-SSOT-04 — saldos actuales del editor de ajustes: física / reservado /
 * disponible del backend por producto y bodega, vigencia frente a cambios de bodega y documento,
 * incorporaciones concurrentes, guardado protegido y conservación de los históricos.
 */

const routeParams: { id?: string } = {};

vi.mock("react-router-dom", async () => {
  const actual = await vi.importActual<typeof import("react-router-dom")>("react-router-dom");
  return { ...actual, useNavigate: () => vi.fn(), useParams: () => routeParams };
});

vi.mock("../api/stockAdjustmentsService", () => ({
  stockAdjustmentsService: {
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    execute: vi.fn(),
    cancel: vi.fn(),
    // ADR-053 §21 — doble del servidor: cantidad base exacta y costo de cada línea.
    previewLines: vi.fn(async (lines: { packagingLevelId: string | null; quantity: number; unitCostBase: number | null }[]) =>
      lines.map((l) => {
        const base = l.quantity * (l.packagingLevelId === "pk-12" ? 12 : 1);
        return { quantityInBaseUom: String(base), totalCost: l.unitCostBase === null ? null : base * l.unitCostBase };
      })),
  },
}));
vi.mock("../../adjustmentReasons/api/inventoryAdjustmentReasonsService", () => ({
  inventoryAdjustmentReasonsService: { list: vi.fn() },
}));
vi.mock("../../warehouses/api/warehouseService", () => ({ warehouseService: { list: vi.fn() } }));
vi.mock("../../stock/api/stockService", () => ({ stockService: { getStock: vi.fn() } }));
vi.mock("../../../items/facades/itemLookupFacade", () => ({
  itemLookupFacade: { search: vi.fn(), getById: vi.fn() },
}));
vi.mock("../../../../access/usePermissionsUi", () => ({ usePermissionsUi: vi.fn() }));
vi.mock("../../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), info: vi.fn(), warning: vi.fn() },
}));

const reason = (over: Partial<InventoryAdjustmentReasonDto>): InventoryAdjustmentReasonDto => ({
  id: "rsn-in", code: "SOBRA", name: "Sobrante de conteo", allowedMovementType: "Ingreso",
  requiresNotes: false, isActive: true, sortOrder: 1, accountingAccountId: null, ...over,
});

const ITEM = {
  id: "item-1", sku: "SKU-1", shortName: "Arroz 1kg", description: "Arroz",
  participatesInInventory: true, defaultUomCode: "UN",
};

const CAJA_X12 = {
  id: "pk-12", name: "CAJA X12", level: 2, baseQuantity: 12, uomCode: "CJ", uomAbbrev: "CJ",
  barcode: null, weight: null, isBaseUnit: false, isPurchaseDefault: false, isSaleDefault: false, isActive: true,
};

function renderPage() {
  return render(
    <I18nProvider>
      <MemoryRouter>
        <StockAdjustmentFormPage />
      </MemoryRouter>
    </I18nProvider>,
  );
}

/** Agrega una línea a través del picker real (búsqueda → selección del resultado). */
async function addProductLine() {
  await selectProduct();
  await screen.findByText("SKU-1");
}

function adjustment(over: Partial<StockAdjustmentDto>): StockAdjustmentDto {
  return {
    id: "adj-1", adjustmentNumber: "AJU-000001", warehouseId: "wh-1", warehouseName: "Bodega Central",
    movementType: "Ingreso", reasonId: "rsn-in", reasonName: "Sobrante de conteo", notes: null,
    adjustmentDate: "2026-08-01T00:00:00Z", status: "Draft", executedAt: null, executedBy: null,
    cancelledAt: null, cancelledBy: null, cancelledReason: null, lines: [], ...over,
  };
}

beforeEach(() => {
  delete routeParams.id;
  vi.mocked(usePermissionsUi).mockReturnValue({
    canShow: () => true, has: () => true, isAdminRole: false,
  } as unknown as ReturnType<typeof usePermissionsUi>);
  vi.mocked(warehouseService.list).mockResolvedValue([
    { id: "wh-1", name: "Bodega Central", branchId: "b1", isActive: true },
  ] as unknown as Awaited<ReturnType<typeof warehouseService.list>>);
  vi.mocked(inventoryAdjustmentReasonsService.list).mockResolvedValue([
    reason({}),
    reason({ id: "rsn-eg", code: "MERMA", name: "Merma", allowedMovementType: "Egreso", requiresNotes: true, sortOrder: 2 }),
  ]);
  vi.mocked(itemLookupFacade.search).mockResolvedValue({
    items: [ITEM], totalCount: 1, pageNumber: 1, pageSize: 12,
  } as unknown as Awaited<ReturnType<typeof itemLookupFacade.search>>);
  vi.mocked(itemLookupFacade.getById).mockResolvedValue({
    ...ITEM, packagingLevels: [CAJA_X12],
  } as unknown as Awaited<ReturnType<typeof itemLookupFacade.getById>>);
  vi.mocked(stockService.getStock).mockResolvedValue([]);
});

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});


type StockRows = Awaited<ReturnType<typeof stockService.getStock>>;

function stockRow(warehouseId: string, quantity: string, reserved: string, available: string, averageCost = 2) {
  return {
    id: `s-${warehouseId}`,
    itemId: "item-1",
    warehouseId,
    quantity,
    reservedQuantity: reserved,
    availableQuantity: available,
    totalStockValue: 0,
    averageCost,
    lastUpdatedAt: "2026-08-01T00:00:00Z",
  };
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

/** Valor de una fila del saldo actual de la (única) línea. */
function lineStock(label: "Física" | "Reservado" | "Disponible"): string {
  const dt = screen.getByText(label, { selector: "dt" });
  return (dt.nextElementSibling?.textContent ?? "").trim();
}

/** Selecciona el producto en el picker sin esperar a que la línea aparezca. */
async function selectProduct() {
  fireEvent.change(screen.getByLabelText("Buscar producto por SKU o nombre..."), {
    target: { value: "arroz" },
  });
  fireEvent.click(await screen.findByText("Arroz 1kg", {}, { timeout: 3000 }));
}

async function setupNewIngreso() {
  vi.mocked(warehouseService.list).mockResolvedValue([
    { id: "wh-1", name: "Bodega Central", branchId: "b1", isActive: true },
    { id: "wh-2", name: "Bodega Norte", branchId: "b1", isActive: true },
  ] as unknown as Awaited<ReturnType<typeof warehouseService.list>>);
  renderPage();
  await screen.findByText("SOBRA — Sobrante de conteo");
  await screen.findByText("Bodega Norte");
  fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "rsn-in" } });
}

describe("StockAdjustmentFormPage — saldos actuales (SSOT-04)", () => {
  it("física 100, reservado 30, disponible 70 desde una sola consulta por producto y bodega", async () => {
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70")]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await waitFor(() => expect(lineStock("Física")).toMatch(/^100\.0+$/));
    expect(lineStock("Reservado")).toMatch(/^30\.0+$/);
    expect(lineStock("Disponible")).toMatch(/^70\.0+$/);
    expect(stockService.getStock).toHaveBeenCalledTimes(1);
    expect(stockService.getStock).toHaveBeenCalledWith("item-1", "wh-1");
    // Editar la cantidad no vuelve a consultar.
    const qty = screen.getByLabelText("Cantidad Arroz 1kg");
    fireEvent.change(qty, { target: { value: "3" } });
    fireEvent.blur(qty);
    await waitFor(() => expect(document.body.textContent).toMatch(/Equivale a 3\.0+ unidades base/));
    expect(stockService.getStock).toHaveBeenCalledTimes(1);
  });

  it("sin registro para un par válido: cero conocido; error: desconocido y sin costo prellenado", async () => {
    vi.mocked(stockService.getStock).mockResolvedValueOnce([] as StockRows);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await waitFor(() => expect(lineStock("Física")).toMatch(/^0\.0+$/));
    expect(screen.getByText("Sin stock")).toBeTruthy();

    vi.mocked(stockService.getStock).mockRejectedValueOnce(new Error("boom"));
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-2" } });
    await screen.findByText("Stock no determinado");
    expect(lineStock("Física")).toBe("—");
    expect(lineStock("Reservado")).toBe("—");
  });

  it("error al incorporar: desconocido, nunca cero, y no se prellena el costo", async () => {
    vi.mocked(stockService.getStock).mockRejectedValue(new Error("boom"));
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await screen.findByText("Stock no determinado");
    expect((screen.getByLabelText("Costo unitario base Arroz 1kg") as HTMLInputElement).value).toBe("");
  });

  it("Ingreso: conserva el prellenado del costo promedio", async () => {
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70", 2.5)]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    expect(Number((screen.getByLabelText("Costo unitario base Arroz 1kg") as HTMLInputElement).value)).toBe(2.5);
  });

  it("cambio de bodega: invalida al instante, relee y conserva cantidad, presentación y costo editados", async () => {
    vi.mocked(stockService.getStock).mockResolvedValueOnce([stockRow("wh-1", "100", "30", "70")]);
    vi.mocked(stockAdjustmentsService.create).mockResolvedValue(adjustment({ id: "adj-new" }));
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await waitFor(() => expect(lineStock("Física")).toMatch(/^100/));

    fireEvent.change(screen.getByLabelText("Presentación Arroz 1kg"), { target: { value: "pk-12" } });
    const qty = screen.getByLabelText("Cantidad Arroz 1kg");
    fireEvent.change(qty, { target: { value: "4" } });
    fireEvent.blur(qty);
    const cost = screen.getByLabelText("Costo unitario base Arroz 1kg");
    fireEvent.change(cost, { target: { value: "9" } });
    fireEvent.blur(cost);
    const notes = screen.getByLabelText("Observación de línea Arroz 1kg");
    fireEvent.change(notes, { target: { value: "conteo" } });
    fireEvent.blur(notes);

    const wh2 = deferred<StockRows>();
    vi.mocked(stockService.getStock).mockReturnValueOnce(wh2.promise);
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-2" } });
    // Inmediato: el saldo de wh-1 deja de mostrarse.
    expect(screen.getByText("Consultando…")).toBeTruthy();
    expect(screen.queryByText("Física")).toBeNull();
    wh2.resolve([stockRow("wh-2", "8", "1", "7")]);
    await waitFor(() => expect(lineStock("Física")).toMatch(/^8\.0+$/));
    expect(lineStock("Disponible")).toMatch(/^7\.0+$/);
    expect(stockService.getStock).toHaveBeenLastCalledWith("item-1", "wh-2");

    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(1));
    expect(vi.mocked(stockAdjustmentsService.create).mock.calls[0][0]).toMatchObject({
      warehouseId: "wh-2",
      lines: [{ itemId: "item-1", packagingLevelId: "pk-12", quantity: 4, unitCostBase: 9, lineNotes: "conteo" }],
    });
  });

  it("quitar la bodega: saldo desconocido sin consultar", async () => {
    vi.mocked(stockService.getStock).mockResolvedValueOnce([stockRow("wh-1", "100", "30", "70")]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await waitFor(() => expect(lineStock("Física")).toMatch(/^100/));
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "" } });
    expect(lineStock("Física")).toBe("—");
    expect(lineStock("Disponible")).toBe("Stock no determinado");
    expect(stockService.getStock).toHaveBeenCalledTimes(1);
  });

  it("respuestas fuera de orden: solo se aplica la de la bodega vigente", async () => {
    vi.mocked(stockService.getStock).mockResolvedValueOnce([stockRow("wh-1", "100", "30", "70")]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    await waitFor(() => expect(lineStock("Física")).toMatch(/^100/));

    const toWh2 = deferred<StockRows>();
    const backToWh1 = deferred<StockRows>();
    vi.mocked(stockService.getStock).mockReturnValueOnce(toWh2.promise).mockReturnValueOnce(backToWh1.promise);
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-2" } });
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    backToWh1.resolve([stockRow("wh-1", "50", "0", "50")]);
    await waitFor(() => expect(lineStock("Física")).toMatch(/^50\.0+$/));
    toWh2.resolve([stockRow("wh-2", "8", "1", "7")]);
    await new Promise((r) => setTimeout(r, 0));
    expect(lineStock("Física")).toMatch(/^50\.0+$/);
  });

  it("línea quitada durante la consulta: la respuesta tardía no la recrea", async () => {
    vi.mocked(stockService.getStock).mockResolvedValueOnce([stockRow("wh-1", "100", "30", "70")]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();
    const late = deferred<StockRows>();
    vi.mocked(stockService.getStock).mockReturnValueOnce(late.promise);
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-2" } });
    fireEvent.click(screen.getByLabelText("Quitar línea Arroz 1kg"));
    late.resolve([stockRow("wh-2", "8", "1", "7")]);
    await new Promise((r) => setTimeout(r, 0));
    expect(screen.queryByText("SKU-1")).toBeNull();
    expect(screen.getByText("Agregue al menos un producto al ajuste.")).toBeTruthy();
  });

  it("incorporación pendiente: resuelve contra la bodega y el tipo vigentes", async () => {
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    const first = deferred<StockRows>();
    vi.mocked(stockService.getStock)
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce([stockRow("wh-2", "8", "1", "7", 3)]);
    await selectProduct();
    await waitFor(() => expect(stockService.getStock).toHaveBeenCalledWith("item-1", "wh-1"));
    fireEvent.change(screen.getByLabelText("Tipo de movimiento"), { target: { value: "Egreso" } });
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-2" } });
    first.resolve([stockRow("wh-1", "100", "30", "70", 2)]);
    await screen.findByText("SKU-1");
    await waitFor(() => expect(lineStock("Física")).toMatch(/^8\.0+$/));
    expect(stockService.getStock).toHaveBeenLastCalledWith("item-1", "wh-2");
    // Egreso vigente al incorporar: sin costo prellenado ni input de costo.
    expect(screen.queryByLabelText("Costo unitario base Arroz 1kg")).toBeNull();
    expect(screen.getByText("Lo calcula el sistema")).toBeTruthy();
  });

  it("incorporaciones concurrentes del mismo producto: una sola línea, sin claves repetidas", async () => {
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    const lookup = deferred<Awaited<ReturnType<typeof itemLookupFacade.getById>>>();
    vi.mocked(itemLookupFacade.getById).mockReturnValueOnce(lookup.promise);
    await selectProduct();
    await selectProduct();
    expect(message.warning).toHaveBeenCalledTimes(1);
    lookup.resolve({ ...ITEM, packagingLevels: [CAJA_X12] } as unknown as Awaited<ReturnType<typeof itemLookupFacade.getById>>);
    await screen.findByText("SKU-1");
    await new Promise((r) => setTimeout(r, 0));
    expect(screen.getAllByText("SKU-1")).toHaveLength(1);
    expect(itemLookupFacade.getById).toHaveBeenCalledTimes(1);
  });

  it("no guarda mientras hay incorporaciones pendientes", async () => {
    vi.mocked(stockAdjustmentsService.create).mockResolvedValue(adjustment({ id: "adj-new" }));
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    const pending = deferred<StockRows>();
    vi.mocked(stockService.getStock).mockReturnValueOnce(pending.promise);
    await selectProduct();
    await waitFor(() =>
      expect((screen.getByText("Guardar borrador").closest("button") as HTMLButtonElement).disabled).toBe(true),
    );
    fireEvent.click(screen.getByText("Guardar borrador"));
    expect(stockAdjustmentsService.create).not.toHaveBeenCalled();
    pending.resolve([stockRow("wh-1", "100", "30", "70")]);
    await screen.findByText("SKU-1");
    await waitFor(() =>
      expect((screen.getByText("Guardar borrador").closest("button") as HTMLButtonElement).disabled).toBe(false),
    );
    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(1));
  });

  it("guardado: bloquea la edición mientras envía y la recupera si falla", async () => {
    const first = deferred<StockAdjustmentDto>();
    vi.mocked(stockAdjustmentsService.create)
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce(adjustment({ id: "adj-new" }));
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70")]);
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await addProductLine();

    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(1));
    expect((screen.getByLabelText("Cantidad Arroz 1kg") as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByLabelText("Bodega") as HTMLSelectElement).disabled).toBe(true);
    expect((screen.getByLabelText("Buscar producto por SKU o nombre...") as HTMLInputElement).disabled).toBe(true);
    // Un segundo clic durante el guardado no envía otra vez.
    fireEvent.click(screen.getByText(/^Guardando/));
    expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(1);

    first.reject(new Error("network"));
    expect(await screen.findByText("No se pudo guardar el ajuste. Intente nuevamente.")).toBeTruthy();
    const qty = screen.getByLabelText("Cantidad Arroz 1kg") as HTMLInputElement;
    await waitFor(() => expect(qty.disabled).toBe(false));
    fireEvent.change(qty, { target: { value: "2" } });
    fireEvent.blur(qty);
    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(2));
    expect(vi.mocked(stockAdjustmentsService.create).mock.calls[1][0].lines[0].quantity).toBe(2);
  });

  it("Egreso superior a lo disponible pero inferior a la física: aviso informativo sin bloquear el borrador", async () => {
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70")]);
    vi.mocked(stockAdjustmentsService.create).mockResolvedValue(adjustment({ id: "adj-eg", movementType: "Egreso" }));
    await setupNewIngreso();
    fireEvent.change(screen.getByLabelText("Tipo de movimiento"), { target: { value: "Egreso" } });
    fireEvent.change(screen.getByLabelText("Bodega"), { target: { value: "wh-1" } });
    await screen.findByText("MERMA — Merma");
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "rsn-eg" } });
    fireEvent.change(screen.getByLabelText("Observaciones"), { target: { value: "Merma" } });
    await addProductLine();
    const qty = screen.getByLabelText("Cantidad Arroz 1kg");
    fireEvent.change(qty, { target: { value: "80" } });
    fireEvent.blur(qty);
    expect(await screen.findByText("Supera lo disponible")).toBeTruthy();
    expect(
      screen.getByText(/Hay líneas que superan la disponibilidad/),
    ).toBeTruthy();
    expect(screen.queryByText("Stock insuficiente")).toBeNull();

    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.create).toHaveBeenCalledTimes(1));

    // Sobre la física: se conserva el aviso vigente de insuficiencia (sin duplicar el informativo).
    fireEvent.change(qty, { target: { value: "120" } });
    fireEvent.blur(qty);
    expect(await screen.findByText("Stock insuficiente")).toBeTruthy();
    expect(screen.queryByText("Supera lo disponible")).toBeNull();
  });

  it("borrador existente: consulta el saldo de su bodega", async () => {
    routeParams.id = "adj-1";
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70")]);
    vi.mocked(stockAdjustmentsService.getById).mockResolvedValue(
      adjustment({
        status: "Draft",
        lines: [
          {
            id: "l1", itemId: "item-1", itemName: "Arroz 1kg", packagingLevelId: null, uomCode: "UN",
            baseUomCode: "UN", conversionFactor: 1, quantity: 2, quantityInBaseUom: "2", unitCostBase: 4,
            totalCost: null, currentStockBefore: null, currentStockAfter: null, lineNotes: null,
          },
        ],
      }),
    );
    renderPage();
    await waitFor(() => expect(lineStock("Disponible")).toMatch(/^70\.0+$/));
    expect(stockService.getStock).toHaveBeenCalledWith("item-1", "wh-1");
  });

  it("documento ejecutado: conserva existencias antes/después y no consulta ni muestra saldos actuales", async () => {
    routeParams.id = "adj-1";
    vi.mocked(stockAdjustmentsService.getById).mockResolvedValue(
      adjustment({
        status: "Executed",
        lines: [
          {
            id: "l1", itemId: "item-1", itemName: "Arroz 1kg", packagingLevelId: null, uomCode: "UN",
            baseUomCode: "UN", conversionFactor: 1, quantity: 2, quantityInBaseUom: "2", unitCostBase: 4,
            totalCost: 8, currentStockBefore: "5", currentStockAfter: "7", lineNotes: null,
          },
        ],
      }),
    );
    renderPage();
    await screen.findByText("Existencia antes");
    expect(screen.getByText("Existencia después")).toBeTruthy();
    expect(document.body.textContent).toMatch(/5\.0+ UN/);
    expect(document.body.textContent).toMatch(/7\.0+ UN/);
    expect(screen.queryByText("Reservado")).toBeNull();
    expect(screen.queryByText("Stock actual (UN)")).toBeNull();
    expect(stockService.getStock).not.toHaveBeenCalled();
  });

  it("al ejecutar un borrador se muestran las existencias registradas, no el saldo actual", async () => {
    routeParams.id = "adj-1";
    const line = {
      id: "l1", itemId: "item-1", itemName: "Arroz 1kg", packagingLevelId: null, uomCode: "UN",
      baseUomCode: "UN", conversionFactor: 1, quantity: 2, quantityInBaseUom: "2", unitCostBase: 4,
      totalCost: null, currentStockBefore: null, currentStockAfter: null, lineNotes: null,
    };
    vi.mocked(stockService.getStock).mockResolvedValue([stockRow("wh-1", "100", "30", "70")]);
    vi.mocked(stockAdjustmentsService.getById).mockResolvedValue(adjustment({ status: "Draft", lines: [line] }));
    vi.mocked(stockAdjustmentsService.execute).mockResolvedValue(
      adjustment({
        status: "Executed",
        lines: [{ ...line, totalCost: 8, currentStockBefore: "100", currentStockAfter: "102" }],
      }),
    );
    renderPage();
    await waitFor(() => expect(lineStock("Reservado")).toMatch(/^30/));
    fireEvent.click(await screen.findByText("Ejecutar"));
    fireEvent.click(await screen.findByText("Sí, ejecutar"));
    await screen.findByText("Existencia después");
    expect(document.body.textContent).toMatch(/102\.0+ UN/);
    expect(screen.queryByText("Reservado")).toBeNull();
  });
});
