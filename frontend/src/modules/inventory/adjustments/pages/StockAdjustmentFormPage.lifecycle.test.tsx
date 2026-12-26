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
import type { StockAdjustmentDto, StockAdjustmentLineDto } from "../types";

/**
 * INVENTORY-AVAILABILITY-SSOT-04 — exclusión mutua entre Guardar y Ejecutar/Anular en el editor:
 * ninguna operación arranca con otra en curso ni con incorporaciones pendientes, el error recupera
 * la edición solo si el documento sigue siendo borrador y tras ejecutar el bloqueo se conserva.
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
    previewLines: vi.fn(async (lines: { quantity: number; unitCostBase: number | null }[]) =>
      lines.map((l) => ({
        quantityInBaseUom: String(l.quantity),
        totalCost: l.unitCostBase === null ? null : l.quantity * l.unitCostBase,
      }))),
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

const LINE: StockAdjustmentLineDto = {
  id: "l1", itemId: "item-1", itemName: "Arroz 1kg", packagingLevelId: null, uomCode: "UN",
  baseUomCode: "UN", conversionFactor: 1, quantity: 2, quantityInBaseUom: "2", unitCostBase: 4,
  totalCost: null, currentStockBefore: null, currentStockAfter: null, lineNotes: null,
};

function adjustment(over: Partial<StockAdjustmentDto> = {}): StockAdjustmentDto {
  return {
    id: "adj-1", adjustmentNumber: "AJU-000001", warehouseId: "wh-1", warehouseName: "Bodega Central",
    movementType: "Ingreso", reasonId: "rsn-in", reasonName: "Sobrante de conteo", notes: null,
    adjustmentDate: "2026-08-01T00:00:00Z", status: "Draft", executedAt: null, executedBy: null,
    cancelledAt: null, cancelledBy: null, cancelledReason: null, lines: [LINE], ...over,
  };
}

const EXECUTED = adjustment({
  status: "Executed",
  lines: [{ ...LINE, totalCost: 8, currentStockBefore: "5", currentStockAfter: "7" }],
});

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

const button = (text: string | RegExp) => screen.getByText(text).closest("button") as HTMLButtonElement;
const quantityInput = () => screen.getByLabelText("Cantidad Arroz 1kg") as HTMLInputElement;

async function renderDraft() {
  render(
    <I18nProvider>
      <MemoryRouter>
        <StockAdjustmentFormPage />
      </MemoryRouter>
    </I18nProvider>,
  );
  await screen.findByText("Arroz 1kg");
  await waitFor(() => expect(button("Ejecutar").disabled).toBe(false));
}

beforeEach(() => {
  routeParams.id = "adj-1";
  vi.mocked(usePermissionsUi).mockReturnValue({
    canShow: () => true, has: () => true, isAdminRole: false,
  } as unknown as ReturnType<typeof usePermissionsUi>);
  vi.mocked(warehouseService.list).mockResolvedValue([
    { id: "wh-1", name: "Bodega Central", branchId: "b1", isActive: true },
  ] as unknown as Awaited<ReturnType<typeof warehouseService.list>>);
  vi.mocked(inventoryAdjustmentReasonsService.list).mockResolvedValue([
    {
      id: "rsn-in", code: "SOBRA", name: "Sobrante de conteo", allowedMovementType: "Ingreso",
      requiresNotes: false, isActive: true, sortOrder: 1, accountingAccountId: null,
    },
  ]);
  vi.mocked(itemLookupFacade.search).mockResolvedValue({
    items: [{ id: "item-2", sku: "SKU-2", shortName: "Azúcar", description: "Azúcar blanca", participatesInInventory: true, defaultUomCode: "UN" }],
    totalCount: 1, pageNumber: 1, pageSize: 12,
  } as unknown as Awaited<ReturnType<typeof itemLookupFacade.search>>);
  vi.mocked(itemLookupFacade.getById).mockResolvedValue({
    id: "item-1", sku: "SKU-1", packagingLevels: [],
  } as unknown as Awaited<ReturnType<typeof itemLookupFacade.getById>>);
  vi.mocked(stockService.getStock).mockResolvedValue([]);
  vi.mocked(stockAdjustmentsService.getById).mockResolvedValue(adjustment());
});

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("StockAdjustmentFormPage — Guardar vs Ejecutar/Anular (SSOT-04)", () => {
  it("guardado en curso: Ejecutar deshabilitado; al terminar se habilita", async () => {
    const update = deferred<StockAdjustmentDto>();
    vi.mocked(stockAdjustmentsService.update).mockReturnValueOnce(update.promise);
    await renderDraft();
    fireEvent.click(button("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.update).toHaveBeenCalledTimes(1));
    expect(button("Ejecutar").disabled).toBe(true);
    fireEvent.click(button("Ejecutar"));
    expect(screen.queryByText("Sí, ejecutar")).toBeNull();
    update.resolve(adjustment());
    await waitFor(() => expect(button("Ejecutar").disabled).toBe(false));
  });

  it("confirmar Ejecutar con un guardado en curso no ejecuta (handler); sí tras terminar el guardado", async () => {
    const update = deferred<StockAdjustmentDto>();
    vi.mocked(stockAdjustmentsService.update).mockReturnValueOnce(update.promise);
    vi.mocked(stockAdjustmentsService.execute).mockResolvedValue(EXECUTED);
    await renderDraft();
    fireEvent.click(button("Ejecutar")); // abre la confirmación sin operación en curso
    await screen.findByText("Sí, ejecutar");
    fireEvent.click(button("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.update).toHaveBeenCalledTimes(1));
    fireEvent.click(button("Sí, ejecutar"));
    expect(stockAdjustmentsService.execute).not.toHaveBeenCalled();
    update.resolve(adjustment());
    await waitFor(() => expect(button(/^Guardar borrador/).disabled).toBe(false));
    fireEvent.click(button("Sí, ejecutar"));
    await waitFor(() => expect(stockAdjustmentsService.execute).toHaveBeenCalledWith("adj-1"));
  });

  it("ejecución en curso: sin guardar ni editar líneas; tras ejecutar el documento sigue bloqueado", async () => {
    const execute = deferred<StockAdjustmentDto>();
    vi.mocked(stockAdjustmentsService.execute).mockReturnValueOnce(execute.promise);
    await renderDraft();
    fireEvent.click(button("Ejecutar"));
    fireEvent.click(await screen.findByText("Sí, ejecutar"));
    await waitFor(() => expect(stockAdjustmentsService.execute).toHaveBeenCalledTimes(1));
    expect(button("Guardar borrador").disabled).toBe(true);
    expect(quantityInput().disabled).toBe(true);
    expect((screen.getByLabelText("Bodega") as HTMLSelectElement).disabled).toBe(true);
    expect((screen.getByLabelText("Buscar producto por SKU o nombre...") as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByLabelText("Quitar línea Arroz 1kg") as HTMLButtonElement).disabled).toBe(true);

    execute.resolve(EXECUTED);
    await screen.findByText("Este ajuste ya no es un borrador: se muestra en modo consulta.");
    expect(screen.queryByText("Guardar borrador")).toBeNull();
    expect(screen.queryByLabelText("Buscar producto por SKU o nombre...")).toBeNull();
    expect(quantityInput().disabled).toBe(true);
    expect(screen.getByText("Existencia antes")).toBeTruthy();
    expect(stockAdjustmentsService.update).not.toHaveBeenCalled();
  });

  it("error al ejecutar: el borrador vigente recupera la edición y el guardado", async () => {
    vi.mocked(stockAdjustmentsService.execute).mockRejectedValueOnce(new Error("network"));
    vi.mocked(stockAdjustmentsService.update).mockResolvedValue(adjustment());
    await renderDraft();
    fireEvent.click(button("Ejecutar"));
    fireEvent.click(await screen.findByText("Sí, ejecutar"));
    expect(await screen.findByText("No se pudo ejecutar el ajuste. Intente nuevamente.")).toBeTruthy();
    await waitFor(() => expect(quantityInput().disabled).toBe(false));
    fireEvent.change(quantityInput(), { target: { value: "3" } });
    fireEvent.blur(quantityInput());
    await waitFor(() => expect(button("Guardar borrador").disabled).toBe(false));
    fireEvent.click(button("Guardar borrador"));
    await waitFor(() => expect(stockAdjustmentsService.update).toHaveBeenCalledTimes(1));
    expect(vi.mocked(stockAdjustmentsService.update).mock.calls[0][1].lines[0].quantity).toBe(3);
  });

  it("incorporación pendiente: no se ejecuta hasta que termina", async () => {
    const pending = deferred<Awaited<ReturnType<typeof stockService.getStock>>>();
    await renderDraft();
    vi.mocked(stockService.getStock).mockReturnValueOnce(pending.promise);
    fireEvent.change(screen.getByLabelText("Buscar producto por SKU o nombre..."), { target: { value: "azu" } });
    fireEvent.click(await screen.findByText("Azúcar", {}, { timeout: 3000 }));
    await waitFor(() => expect(button("Ejecutar").disabled).toBe(true));
    pending.resolve([]);
    await screen.findByText("SKU-2");
    await waitFor(() => expect(button("Ejecutar").disabled).toBe(false));
    expect(stockAdjustmentsService.execute).not.toHaveBeenCalled();
  });

  it("anulación en curso de un ejecutado: el documento no se desbloquea al terminar", async () => {
    const cancel = deferred<StockAdjustmentDto>();
    vi.mocked(stockAdjustmentsService.getById).mockResolvedValue(EXECUTED);
    vi.mocked(stockAdjustmentsService.cancel).mockReturnValueOnce(cancel.promise);
    render(
      <I18nProvider>
        <MemoryRouter>
          <StockAdjustmentFormPage />
        </MemoryRouter>
      </I18nProvider>,
    );
    fireEvent.click(await screen.findByText("Anular"));
    fireEvent.change(await screen.findByLabelText(/Motivo de anulación/i), { target: { value: "Error" } });
    fireEvent.click(screen.getByText("Sí, anular"));
    await waitFor(() => expect(stockAdjustmentsService.cancel).toHaveBeenCalledWith("adj-1", "Error"));
    cancel.resolve({ ...EXECUTED, status: "Cancelled", cancelledReason: "Error" });
    await waitFor(() => expect(screen.queryByText("Anular")).toBeNull());
    expect(screen.queryByText("Guardar borrador")).toBeNull();
    expect(quantityInput().disabled).toBe(true);
  });
});
