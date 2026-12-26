// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach } from "vitest";
import { renderHook, waitFor, act } from "@testing-library/react";
import React from "react";
import { I18nProvider } from "../../../../i18n/i18n";
import { useStockTransferPage } from "./useStockTransferPage";
import { warehouseService } from "../../warehouses/api/warehouseService";
import type { WarehouseDto } from "../../warehouses/api/warehouseService";
import { branchLookupFacade } from "../../../branches/facades/branchLookupFacade";
import { stockService } from "../../stock/api/stockService";
import {
  stockTransferService,
  type StockTransferDto,
} from "../api/stockTransferService";
import { message } from "../../../../lib/messages";

/**
 * INVENTORY-AVAILABILITY-SSOT-03 — saldos de la bodega origen asociados al producto y al origen vigente:
 * invalidación al cambiar de origen, respuestas obsoletas, incorporaciones concurrentes y validación.
 */

vi.mock("../../warehouses/api/warehouseService", () => ({
  warehouseService: { list: vi.fn() },
}));

vi.mock("../../../branches/facades/branchLookupFacade", () => ({
  branchLookupFacade: { list: vi.fn() },
}));

vi.mock("../../stock/api/stockService", () => ({
  stockService: { getWarehouseAvailability: vi.fn() },
}));

vi.mock("../api/stockTransferService", () => ({
  stockTransferService: { create: vi.fn(), confirm: vi.fn() },
}));

vi.mock("../../../../lib/messages", () => ({
  message: {
    success: vi.fn(),
    error: vi.fn(),
    warning: vi.fn(),
    confirm: vi.fn(),
  },
}));

function warehouse(id: string, name: string, code: string): WarehouseDto {
  return {
    id, branchId: "branch-1", name, code, storageType: null, address: null, phone: null, email: null,
    manager: null, latitude: null, longitude: null, capacity: null, dailyDispatchGoal: null, isActive: true,
  };
}

const WAREHOUSES: WarehouseDto[] = [warehouse("wh-1", "Bodega Norte", "N01"), warehouse("wh-2", "Bodega Sur", "S01")];

function buildTransfer(overrides: Partial<StockTransferDto> = {}): StockTransferDto {
  return {
    id: "transfer-1",
    transferNumber: "TR-000001",
    sourceWarehouseId: "wh-1",
    targetWarehouseId: "wh-2",
    transferDate: "2026-08-01",
    status: "Draft",
    reason: null,
    notes: null,
    confirmedAt: null,
    lines: [{ id: "line-1", productId: "prod-1", quantity: 5, description: "SKU-1 — Producto 1" }],
    ...overrides,
  };
}

function wrapper({ children }: { children: React.ReactNode }) {
  return React.createElement(I18nProvider, null, children);
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(warehouseService.list).mockResolvedValue(WAREHOUSES);
  vi.mocked(branchLookupFacade.list).mockResolvedValue([
    {
      id: "branch-1",
      name: "Matriz",
      code: "001",
      address: "Av. Principal",
      countryId: null,
      provinceId: null,
      cantonId: null,
      parishId: null,
      phone: null,
      email: null,
      managerName: null,
      isActive: true,
      isMainBranch: true,
    },
  ]);
  vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([
    {
      warehouseId: "wh-1",
      warehouseName: "Bodega Norte",
      available: "20",
      reserved: "0",
      canSell: true,
    },
  ]);
  vi.mocked(message.confirm).mockResolvedValue(true);
});


type AvailabilityRow = Awaited<ReturnType<typeof stockService.getWarehouseAvailability>>[number];

function row(warehouseId: string, available: string): AvailabilityRow {
  return { warehouseId, warehouseName: warehouseId, available, reserved: "0", canSell: true };
}

function deferred<T>() {
  let resolve: (value: T) => void = () => {};
  let reject: (reason: unknown) => void = () => {};
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

const product = (id: string) => ({ id, sku: id.toUpperCase(), name: `Producto ${id}`, baseUomCode: "UNIT" });

async function mountWithSource(source = "wh-1") {
  const { result, unmount } = renderHook(() => useStockTransferPage(), { wrapper });
  await waitFor(() => expect(result.current.warehouses).toEqual(WAREHOUSES));
  act(() => {
    result.current.setSourceWarehouseId(source);
    result.current.setTargetWarehouseId("wh-2");
  });
  return { result, unmount };
}

describe("useStockTransferPage — disponibilidad en origen (SSOT-03)", () => {
  it.each([
    ["bodega ausente", () => Promise.resolve([row("wh-2", "8")]), { status: "unknown", warehouseId: "wh-1" }],
    ["error", () => Promise.reject(new Error("500")), { status: "unknown", warehouseId: "wh-1" }],
    ["cero", () => Promise.resolve([row("wh-1", "0")]), { status: "known", warehouseId: "wh-1", available: "0" }],
    ["negativo", () => Promise.resolve([row("wh-1", "-3")]), { status: "known", warehouseId: "wh-1", available: "-3" }],
  ] as const)("%s: el saldo queda asociado al origen y nunca se inventa 0", async (_, response, expected) => {
    vi.mocked(stockService.getWarehouseAvailability).mockImplementation(response);
    const { result } = await mountWithSource();

    await act(async () => {
      await result.current.addLine(product("p1"));
    });

    expect(result.current.lines[0].sourceAvailability).toEqual(expected);
    expect(result.current.lines[0].baseUomCode).toBe("UNIT");
  });

  it("conserva la inicialización de cantidad al agregar (menos de una unidad disponible)", async () => {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "0.5")]);
    const { result } = await mountWithSource();

    await act(async () => {
      await result.current.addLine(product("p1"));
    });

    expect(result.current.lines[0].quantity).toBe(0.5);
  });

  it("cambiar el origen invalida al instante, relee una vez por producto y conserva las cantidades", async () => {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "20"), row("wh-3", "4")]);
    const { result } = await mountWithSource();
    await act(async () => {
      await result.current.addLine(product("p1"));
      await result.current.addLine(product("p2"));
    });
    act(() => result.current.updateLineQuantity(result.current.lines[0]._key, 7));
    act(() => result.current.setTargetWarehouseId("wh-1"));
    vi.mocked(stockService.getWarehouseAvailability).mockClear();

    const pending = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValue(pending.promise);
    act(() => result.current.setSourceWarehouseId("wh-3"));

    expect(result.current.lines.map((l) => l.sourceAvailability)).toEqual([
      { status: "loading", warehouseId: "wh-3" },
      { status: "loading", warehouseId: "wh-3" },
    ]);
    expect(vi.mocked(stockService.getWarehouseAvailability).mock.calls).toEqual([["p1"], ["p2"]]);

    await act(async () => pending.resolve([row("wh-1", "20"), row("wh-3", "4")]));

    expect(result.current.lines.map((l) => [l.quantity, l.sourceAvailability])).toEqual([
      [7, { status: "known", warehouseId: "wh-3", available: "4" }],
      [1, { status: "known", warehouseId: "wh-3", available: "4" }],
    ]);
    // Editar cantidad o destino no consulta.
    act(() => result.current.updateLineQuantity(result.current.lines[1]._key, 2));
    act(() => result.current.setTargetWarehouseId("wh-2"));
    expect(stockService.getWarehouseAvailability).toHaveBeenCalledTimes(2);
  });

  it("una respuesta tardía de un origen anterior no se aplica (fuera de orden)", async () => {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "20")]);
    const { result } = await mountWithSource();
    await act(async () => {
      await result.current.addLine(product("p1"));
    });
    const toThree = deferred<AvailabilityRow[]>();
    const toOne = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability)
      .mockReturnValueOnce(toThree.promise)
      .mockReturnValueOnce(toOne.promise);

    act(() => result.current.setSourceWarehouseId("wh-3"));
    act(() => result.current.setSourceWarehouseId("wh-1"));
    await act(async () => toOne.resolve([row("wh-1", "11"), row("wh-3", "99")]));
    await act(async () => toThree.resolve([row("wh-1", "50"), row("wh-3", "99")]));

    expect(result.current.lines[0].sourceAvailability).toEqual({
      status: "known",
      warehouseId: "wh-1",
      available: "11",
    });
  });

  it("un cambio de origen durante una incorporación relee para el origen vigente", async () => {
    const first = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability)
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce([row("wh-3", "6")]);
    const { result } = await mountWithSource();

    let adding: Promise<void> = Promise.resolve();
    act(() => {
      adding = result.current.addLine(product("p1"));
    });
    act(() => result.current.setSourceWarehouseId("wh-3"));
    await act(async () => {
      first.resolve([row("wh-1", "20")]);
      await adding;
    });

    expect(result.current.lines).toHaveLength(1);
    expect(result.current.lines[0].sourceAvailability).toEqual({
      status: "known",
      warehouseId: "wh-3",
      available: "6",
    });
  });

  it("incorporaciones concurrentes: sin duplicados y con claves únicas", async () => {
    const calls: ReturnType<typeof deferred<AvailabilityRow[]>>[] = [];
    vi.mocked(stockService.getWarehouseAvailability).mockImplementation(() => {
      const d = deferred<AvailabilityRow[]>();
      calls.push(d);
      return d.promise;
    });
    const { result } = await mountWithSource();

    let all: Promise<unknown> = Promise.resolve();
    act(() => {
      all = Promise.all([
        result.current.addLine(product("p1")),
        result.current.addLine(product("p1")),
        result.current.addLine(product("p2")),
      ]);
    });
    expect(message.warning).toHaveBeenCalledTimes(1);
    await act(async () => {
      calls[1].resolve([row("wh-1", "3")]);
      calls[0].resolve([row("wh-1", "9")]);
      await all;
    });

    expect(result.current.lines.map((l) => l.productId).sort()).toEqual(["p1", "p2"]);
    expect(new Set(result.current.lines.map((l) => l._key)).size).toBe(2);
  });

  it("reset y eliminación durante consultas pendientes descartan las respuestas", async () => {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "20")]);
    const { result } = await mountWithSource();
    await act(async () => {
      await result.current.addLine(product("p1"));
    });
    const refresh = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(refresh.promise);
    act(() => result.current.setSourceWarehouseId("wh-3"));
    act(() => result.current.removeLine(result.current.lines[0]._key));
    await act(async () => refresh.resolve([row("wh-3", "5")]));
    expect(result.current.lines).toEqual([]);

    const adding = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(adding.promise);
    let pending: Promise<void> = Promise.resolve();
    act(() => {
      pending = result.current.addLine(product("p2"));
    });
    act(() => result.current.resetForm());
    await act(async () => {
      adding.resolve([row("wh-3", "5")]);
      await pending;
    });

    expect(result.current.lines).toEqual([]);
    expect(result.current.sourceWarehouseId).toBe("");
    // Tras el reset el mismo producto puede volver a agregarse (sin incorporación fantasma).
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([]);
    await act(async () => {
      await result.current.addLine(product("p2"));
    });
    expect(result.current.lines.map((l) => [l._key, l.sourceAvailability.status])).toEqual([[1, "unknown"]]);
  });

  it("valida suficiencia solo con el saldo vigente y no cambia el payload de creación", async () => {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "5"), row("wh-3", "50")]);
    const { result } = await mountWithSource();
    await act(async () => {
      await result.current.addLine(product("p1"));
    });
    act(() => result.current.updateLineQuantity(result.current.lines[0]._key, 6));

    await act(async () => {
      await result.current.createTransfer();
    });
    expect(result.current.error).toBe("No hay stock suficiente en la bodega origen.");
    expect(stockTransferService.create).not.toHaveBeenCalled();

    // En consulta (origen nuevo) no bloquea con el saldo anterior.
    const refresh = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(refresh.promise);
    act(() => result.current.setSourceWarehouseId("wh-3"));
    vi.mocked(stockTransferService.create).mockResolvedValue(
      buildTransfer({ sourceWarehouseId: "wh-3" }),
    );
    await act(async () => {
      await result.current.createTransfer();
    });

    expect(stockTransferService.create).toHaveBeenCalledWith({
      sourceWarehouseId: "wh-3",
      targetWarehouseId: "wh-2",
      reason: null,
      notes: null,
      lines: [{ productId: "p1", quantity: 6, description: "P1 — Producto p1" }],
    });
  });

  it("una respuesta tras desmontar el formulario no se aplica", async () => {
    const pending = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(pending.promise);
    const { result, unmount } = await mountWithSource();
    let adding: Promise<void> = Promise.resolve();
    act(() => {
      adding = result.current.addLine(product("p1"));
    });
    const errorSpy = vi.spyOn(console, "error").mockImplementation(() => {});
    unmount();
    await act(async () => {
      pending.resolve([row("wh-1", "5")]);
      await adding;
    });
    expect(errorSpy).not.toHaveBeenCalled();
    errorSpy.mockRestore();
  });
});

describe("useStockTransferPage — incorporación pendiente y creación (SSOT-03)", () => {
  async function withLine() {
    vi.mocked(stockService.getWarehouseAvailability).mockResolvedValue([row("wh-1", "20")]);
    const ctx = await mountWithSource();
    await act(async () => {
      await ctx.result.current.addLine(product("p1"));
    });
    return ctx;
  }

  it("con una incorporación pendiente no crea ni envía un payload incompleto", async () => {
    const { result } = await withLine();
    const adding = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(adding.promise);
    let pending: Promise<void> = Promise.resolve();
    act(() => {
      pending = result.current.addLine(product("p2"));
    });
    expect(result.current.addingLines).toBe(true);

    await act(async () => {
      await result.current.createTransfer();
    });
    expect(stockTransferService.create).not.toHaveBeenCalled();
    expect(result.current.error).toBe("Espere a que terminen de agregarse los productos.");

    await act(async () => {
      adding.resolve([row("wh-1", "20")]);
      await pending;
    });
    expect(result.current.addingLines).toBe(false);
    vi.mocked(stockTransferService.create).mockResolvedValue(buildTransfer());
    await act(async () => {
      await result.current.createTransfer();
    });
    expect(vi.mocked(stockTransferService.create).mock.calls[0][0].lines.map((l) => l.productId)).toEqual([
      "p1",
      "p2",
    ]);
  });

  it("durante la creación no se incorporan ni modifican líneas, y al crear coinciden con lo enviado", async () => {
    const { result } = await withLine();
    const creating = deferred<StockTransferDto>();
    vi.mocked(stockTransferService.create).mockReturnValueOnce(creating.promise);
    let create: Promise<void> = Promise.resolve();
    act(() => {
      create = result.current.createTransfer();
    });
    expect(result.current.editingLocked).toBe(true);

    const key = result.current.lines[0]._key;
    await act(async () => {
      await result.current.addLine(product("p2"));
    });
    act(() => {
      result.current.updateLineQuantity(key, 9);
      result.current.removeLine(key);
      result.current.setSourceWarehouseId("wh-3");
      result.current.setTargetWarehouseId("wh-3");
      result.current.setReason("cambio");
    });
    // Un segundo intento mientras la primera solicitud sigue en curso no envía nada.
    await act(async () => {
      await result.current.createTransfer();
    });
    await act(async () => {
      creating.resolve(buildTransfer());
      await create;
    });

    expect(stockTransferService.create).toHaveBeenCalledTimes(1);
    const sent = vi.mocked(stockTransferService.create).mock.calls[0][0];
    expect(sent).toEqual({
      sourceWarehouseId: "wh-1",
      targetWarehouseId: "wh-2",
      reason: null,
      notes: null,
      lines: [{ productId: "p1", quantity: 1, description: "P1 — Producto p1" }],
    });
    expect(result.current.transfer?.id).toBe("transfer-1");
    expect(result.current.lines.map((l) => ({ productId: l.productId, quantity: l.quantity }))).toEqual(
      sent.lines.map((l) => ({ productId: l.productId, quantity: l.quantity })),
    );
    expect([result.current.sourceWarehouseId, result.current.targetWarehouseId, result.current.reason]).toEqual([
      "wh-1",
      "wh-2",
      "",
    ]);
    expect(stockService.getWarehouseAvailability).toHaveBeenCalledTimes(1);
  });

  it("tras crear, una consulta de saldo pendiente no modifica las líneas persistidas", async () => {
    const { result } = await withLine();
    const refresh = deferred<AvailabilityRow[]>();
    vi.mocked(stockService.getWarehouseAvailability).mockReturnValueOnce(refresh.promise);
    act(() => result.current.setSourceWarehouseId("wh-3"));
    vi.mocked(stockTransferService.create).mockResolvedValue(buildTransfer({ sourceWarehouseId: "wh-3" }));
    await act(async () => {
      await result.current.createTransfer();
    });
    const persisted = result.current.lines;
    await act(async () => refresh.resolve([row("wh-3", "99")]));

    expect(result.current.lines).toBe(persisted);
    expect(persisted[0].sourceAvailability).toEqual({ status: "unknown", warehouseId: "wh-3" });
  });

  it("si la creación falla se recupera la edición normal", async () => {
    const { result } = await withLine();
    vi.mocked(stockTransferService.create).mockRejectedValueOnce(new Error("500"));
    await act(async () => {
      await result.current.createTransfer();
    });
    expect(result.current.error).toBe("No se pudo crear la transferencia. Intente nuevamente.");
    expect(result.current.editingLocked).toBe(false);

    act(() => result.current.updateLineQuantity(result.current.lines[0]._key, 3));
    await act(async () => {
      await result.current.addLine(product("p2"));
    });
    vi.mocked(stockTransferService.create).mockResolvedValueOnce(buildTransfer());
    await act(async () => {
      await result.current.createTransfer();
    });

    expect(vi.mocked(stockTransferService.create).mock.calls[1][0].lines).toEqual([
      { productId: "p1", quantity: 3, description: "P1 — Producto p1" },
      { productId: "p2", quantity: 1, description: "P2 — Producto p2" },
    ]);
  });
});
