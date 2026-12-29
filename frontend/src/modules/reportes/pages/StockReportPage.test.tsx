// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { I18nProvider } from "../../../i18n/i18n";
import { StockReportPage } from "./StockReportPage";
import { stockLookupFacade, type StockReportRowDto } from "../../inventory/facades/stockLookupFacade";
import { warehouseLookupFacade, type WarehouseDto } from "../../inventory/facades/warehouseLookupFacade";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";

/**
 * ZH-LISTING-COMPLIANCE-AUDIT-08 — /reports/stock es un listado principal en ZHDataTable con "N°"
 * auxiliar. INVENTORY-AVAILABILITY-SSOT-06 — seis columnas funcionales (Producto / SKU, Bodega,
 * Existencias con Física / Reserva / Disponible, Costo promedio, Valor inventario, Estado físico)
 * y vigencia de solicitudes por token.
 */

vi.mock("../../inventory/facades/stockLookupFacade", () => ({
  stockLookupFacade: { getReport: vi.fn() },
}));

vi.mock("../../inventory/facades/warehouseLookupFacade", () => ({
  warehouseLookupFacade: { list: vi.fn() },
}));

const session = vi.hoisted(() => ({ version: 1 }));
vi.mock("../../../store/authStore", () => ({
  useAuthStore: (selector: (s: { companySessionVersion: number }) => unknown) =>
    selector({ companySessionVersion: session.version }),
}));

vi.mock("../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), info: vi.fn(), warning: vi.fn() },
}));

const ROW: StockReportRowDto = {
  productId: "prod-1",
  sku: "SKU-001",
  productName: "Arroz Superior",
  warehouseId: "wh-1",
  warehouseName: "Bodega Central",
  quantity: "100",
  reservedQuantity: "10",
  availableQuantity: "90",
  averageCost: 1.5,
  stockValue: 150,
  status: "Disponible",
};

const WAREHOUSE: WarehouseDto = {
  id: "wh-1", branchId: "branch-1", name: "Central", code: null, storageType: null,
  address: null, phone: null, email: null, manager: null, latitude: null, longitude: null,
  capacity: null, dailyDispatchGoal: null, isActive: true,
};

function deferred<T>() {
  let resolve!: (v: T) => void;
  let reject!: (e: unknown) => void;
  const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

function page() {
  return (
    <I18nProvider>
      <StockReportPage />
    </I18nProvider>
  );
}

function renderPage() {
  return render(page());
}

function rowOf(sku: string) {
  return screen.getByText(sku).closest("tr")!;
}

function stockParts(sku: string) {
  const row = rowOf(sku);
  const part = (name: string) => row.querySelector(`[data-stock-part="${name}"]`)!;
  return {
    physical: part("physical").querySelector(".zh-number-value")!.textContent,
    reserved: part("reserved").querySelector(".zh-number-value")!.textContent,
    available: part("available").querySelector(".zh-number-value")!.textContent,
    availableState: part("available").querySelector("[data-stock-state]")!.getAttribute("data-stock-state"),
    availableText: part("available").textContent,
  };
}

function kpi(label: string) {
  return screen.getByText(label).closest(".pg-kpi")!.querySelector(".pg-kpi-value")!.textContent;
}

afterEach(() => cleanup());

beforeEach(() => {
  vi.clearAllMocks();
  session.version = 1;
  setPrecisionPolicyForTests(TEST_PRECISION_POLICY);
  vi.mocked(warehouseLookupFacade.list).mockResolvedValue([]);
  vi.mocked(stockLookupFacade.getReport).mockResolvedValue([ROW]);
});

describe("StockReportPage — composición (SSOT-06)", () => {
  it("muestra N° auxiliar y exactamente seis columnas funcionales con cabecera agrupada", async () => {
    renderPage();
    await screen.findByText("SKU-001");

    const headers = screen.getAllByRole("columnheader");
    expect(headers[0].textContent).toBe("N°");
    expect(headers.slice(1).map((th) => th.textContent)).toEqual([
      "Producto / SKU",
      "Bodega",
      "ExistenciasFísicaReservaDisponible",
      "Costo promedio",
      "Valor inventario",
      "Estado físico",
    ]);
    const group = headers[3];
    expect([...group.querySelectorAll(".rpt-stock-qty__grid > span")].map((s) => s.textContent))
      .toEqual(["Física", "Reserva", "Disponible"]);
    expect(within(rowOf("SKU-001")).getAllByRole("cell")).toHaveLength(7);
  });

  it("no repite etiquetas por fila y combina nombre y SKU en la primera columna", async () => {
    renderPage();
    await screen.findByText("SKU-001");
    const cells = within(rowOf("SKU-001")).getAllByRole("cell");
    expect(cells[0].textContent).toBe("1");
    expect(cells[1].textContent).toBe("Arroz SuperiorSKU-001");
    expect(cells[2].textContent).toBe("Bodega Central");
    expect(cells[3].textContent).not.toMatch(/Física|Reserva|Disponible/);
    expect(cells[6].textContent).toBe("Disponible");
    expect(screen.getByTestId("stock-report-count").textContent).toBe("1 registro");
  });

  it("muestra física, reserva y disponible exactos del backend", async () => {
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([
      { ...ROW, quantity: "12.3456789", reservedQuantity: "1.25", availableQuantity: "11.0956789" },
    ]);
    renderPage();
    await screen.findByText("SKU-001");
    expect(stockParts("SKU-001")).toMatchObject({
      physical: "12.3456789",
      reserved: "1.2500",
      available: "11.0956789",
      availableState: "available",
    });
    expect(stockParts("SKU-001").availableText).toBe("11.0956789");
  });

  it("existencia positiva con disponible cero conserva el estado físico del backend", async () => {
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([
      { ...ROW, quantity: "5", reservedQuantity: "5", availableQuantity: "0", status: "Disponible" },
    ]);
    renderPage();
    await screen.findByText("SKU-001");
    const parts = stockParts("SKU-001");
    expect(parts).toMatchObject({ physical: "5.0000", reserved: "5.0000", available: "0.0000", availableState: "zero" });
    expect(parts.availableText).toContain("Sin disponibilidad");
    expect(within(rowOf("SKU-001")).getAllByRole("cell")[6].textContent).toBe("Disponible");
  });

  it("distingue disponible negativo y cero real, con costo y valoración intactos", async () => {
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([
      { ...ROW, sku: "NEG", productId: "p-neg", quantity: "2", reservedQuantity: "5", availableQuantity: "-3",
        averageCost: 1.23456789, stockValue: 2.47 },
      { ...ROW, sku: "CERO", productId: "p-0", quantity: "0", reservedQuantity: "0", availableQuantity: "0",
        averageCost: 0, stockValue: 0, status: "SinStock" },
    ]);
    renderPage();
    await screen.findByText("NEG");
    const neg = stockParts("NEG");
    expect(neg).toMatchObject({ physical: "2.0000", reserved: "5.0000", available: "-3.0000", availableState: "negative" });
    expect(neg.availableText).toContain("Negativa");
    const negCells = within(rowOf("NEG")).getAllByRole("cell");
    expect(negCells[4].textContent).toBe("1.234568");
    expect(negCells[5].textContent).toBe("2.47");
    expect(stockParts("CERO")).toMatchObject({ physical: "0.0000", available: "0.0000", availableState: "zero" });
    expect(within(rowOf("CERO")).getAllByRole("cell")[6].textContent).toBe("Sin stock");
  });

  it("marca la reserva positiva con el comparador decimal y deja neutras cero y fracciones nulas", async () => {
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([
      { ...ROW, sku: "R-POS", productId: "p-pos", reservedQuantity: "0.0001" },
      { ...ROW, sku: "R-CERO", productId: "p-0", reservedQuantity: "0.0000" },
    ]);
    renderPage();
    await screen.findByText("R-POS");
    const reserved = (sku: string) =>
      rowOf(sku).querySelector('[data-stock-part="reserved"] .zh-number-value')!.classList;
    expect(reserved("R-POS").contains("rpt-stock-qty__reserved--positive")).toBe(true);
    expect(reserved("R-CERO").contains("rpt-stock-qty__reserved--positive")).toBe(false);
    expect(reserved("R-CERO").contains("rpt-stock-qty__reserved")).toBe(true);
    expect(rowOf("R-POS").querySelector('[data-stock-part="physical"] .rpt-stock-qty__physical')).not.toBeNull();
    expect(rowOf("R-POS").querySelector(".rpt-stock-value")).not.toBeNull();
  });

  it("Productos cuenta productId distintos, Registros cuenta filas y el total inferior coincide con el KPI", async () => {
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([
      { ...ROW, stockValue: 100.1 },
      { ...ROW, warehouseId: "wh-2", warehouseName: "Bodega Norte", stockValue: 0.2 },
      { ...ROW, productId: "prod-2", sku: "SKU-002", stockValue: 50 },
    ]);
    renderPage();
    await screen.findByText("SKU-002");
    expect(kpi("Productos")).toBe("2");
    expect(kpi("Registros de stock")).toBe("3");
    expect(kpi("Valor de Inventario")).toBe("150.30");
    expect(screen.getByTestId("stock-report-total").textContent).toBe("Valor de inventario total150.30");
    expect(screen.getByTestId("stock-report-count").textContent).toBe("3 registros");
    expect(screen.queryByText("Unidades Totales")).toBeNull();
  });
});

describe("StockReportPage — filtros y vigencia de consultas (SSOT-06)", () => {
  it("Buscar aplica los filtros y Limpiar consulta sin filtros con valores explícitos", async () => {
    vi.mocked(warehouseLookupFacade.list).mockResolvedValue([WAREHOUSE]);
    renderPage();
    await screen.findByText("SKU-001");
    await screen.findByRole("option", { name: "Central" });
    expect(stockLookupFacade.getReport).toHaveBeenLastCalledWith(undefined, undefined);
    const warehouse = screen.getByRole("combobox") as HTMLSelectElement;
    const search = screen.getByPlaceholderText("Buscar por producto o SKU…") as HTMLInputElement;
    fireEvent.change(warehouse, { target: { value: "wh-1" } });
    fireEvent.change(search, { target: { value: "SKU-001" } });
    expect(stockLookupFacade.getReport).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: "Buscar" }));
    await waitFor(() => expect(stockLookupFacade.getReport).toHaveBeenLastCalledWith("wh-1", "SKU-001"));
    fireEvent.click(screen.getByRole("button", { name: "Limpiar" }));
    expect(warehouse.value).toBe("");
    expect(search.value).toBe("");
    expect(stockLookupFacade.getReport).toHaveBeenCalledTimes(3);
    expect(stockLookupFacade.getReport).toHaveBeenLastCalledWith(undefined, undefined);
    await screen.findByText("SKU-001");
  });

  it("descarta respuestas fuera de orden: solo la última solicitud actualiza datos y loading", async () => {
    const first = deferred<StockReportRowDto[]>();
    const second = deferred<StockReportRowDto[]>();
    vi.mocked(stockLookupFacade.getReport)
      .mockReturnValueOnce(first.promise)
      .mockReturnValueOnce(second.promise);
    const { container } = renderPage();
    fireEvent.click(screen.getByRole("button", { name: "Buscar" }));

    await act(async () => second.resolve([{ ...ROW, sku: "NUEVO" }]));
    await screen.findByText("NUEVO");
    await act(async () => first.resolve([{ ...ROW, sku: "VIEJO" }]));
    expect(screen.queryByText("VIEJO")).toBeNull();
    expect(screen.getByText("NUEVO")).toBeTruthy();
    expect(container.querySelector(".loading-state")).toBeNull();
  });

  it("un error tardío de una solicitud reemplazada no se muestra; uno vigente limpia los resultados", async () => {
    const stale = deferred<StockReportRowDto[]>();
    vi.mocked(stockLookupFacade.getReport).mockReturnValueOnce(stale.promise).mockResolvedValueOnce([ROW]);
    renderPage();
    fireEvent.click(screen.getByRole("button", { name: "Buscar" }));
    await screen.findByText("SKU-001");
    await act(async () => stale.reject(new Error("tarde")));
    expect(screen.queryByText("Error")).toBeNull();

    vi.mocked(stockLookupFacade.getReport).mockRejectedValueOnce(new Error("Fallo"));
    fireEvent.click(screen.getByRole("button", { name: "Buscar" }));
    await screen.findByText("Error");
    expect(screen.queryByText("SKU-001")).toBeNull();
    expect(kpi("Registros de stock")).toBe("0");
    expect(screen.queryByTestId("stock-report-total")).toBeNull();
  });

  it("al cambiar de empresa limpia datos, filtros y catálogo e ignora respuestas de la empresa anterior", async () => {
    vi.mocked(warehouseLookupFacade.list).mockResolvedValueOnce([WAREHOUSE]);
    const { rerender } = renderPage();
    await screen.findByRole("option", { name: "Central" });
    await screen.findByText("SKU-001");
    fireEvent.change(screen.getByPlaceholderText("Buscar por producto o SKU…"), { target: { value: "arroz" } });
    const staleReport = deferred<StockReportRowDto[]>();
    vi.mocked(stockLookupFacade.getReport).mockReturnValueOnce(staleReport.promise);
    fireEvent.click(screen.getByRole("button", { name: "Buscar" }));

    const companyBReport = deferred<StockReportRowDto[]>();
    const companyBWarehouses = deferred<WarehouseDto[]>();
    vi.mocked(stockLookupFacade.getReport).mockReturnValueOnce(companyBReport.promise);
    vi.mocked(warehouseLookupFacade.list).mockReturnValueOnce(companyBWarehouses.promise);
    session.version = 2;
    rerender(page());

    expect(screen.queryByText("SKU-001")).toBeNull();
    expect(screen.queryByRole("option", { name: "Central" })).toBeNull();
    expect((screen.getByPlaceholderText("Buscar por producto o SKU…") as HTMLInputElement).value).toBe("");
    expect(stockLookupFacade.getReport).toHaveBeenLastCalledWith(undefined, undefined);

    await act(async () => staleReport.resolve([{ ...ROW, sku: "EMPRESA-A" }]));
    expect(screen.queryByText("EMPRESA-A")).toBeNull();
    await act(async () => {
      companyBReport.resolve([{ ...ROW, sku: "EMPRESA-B" }]);
      companyBWarehouses.resolve([{ ...WAREHOUSE, id: "wh-b", name: "Bodega B" }]);
    });
    await screen.findByText("EMPRESA-B");
    expect(screen.getByRole("option", { name: "Bodega B" })).toBeTruthy();
  });

  it("al desmontar ignora la respuesta pendiente sin emitir mensajes", async () => {
    const { message } = await import("../../../lib/messages");
    const pending = deferred<StockReportRowDto[]>();
    vi.mocked(stockLookupFacade.getReport).mockReturnValueOnce(pending.promise);
    const { unmount } = renderPage();
    unmount();
    await act(async () => pending.reject(new Error("tarde")));
    expect(message.error).not.toHaveBeenCalled();
  });

  it("sincroniza document.title con el título del reporte (ZH-APP-PAGE-SHELL-STANDARD-01)", async () => {
    renderPage();
    await screen.findByText("SKU-001");
    expect(document.title).toBe("Reporte de Stock");
  });
});

// ZH-DESIGN-SYSTEM-PRECISION-02B — Costo promedio sale de la PrecisionPolicy.
// ADR-053 §21 — física, reserva y disponible son existencias exactas en unidad base (baseQuantity).
describe("StockReportPage — precisión semántica (02B)", () => {
  const PRECISE_ROW: StockReportRowDto = {
    ...ROW,
    quantity: "12.3456789",
    reservedQuantity: "2",
    availableQuantity: "10.3456789",
    averageCost: 1.23456789,
  };

  async function renderWithPolicy(quantityDecimals: number, averageCostDecimals: number) {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, quantityDecimals, averageCostDecimals });
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([PRECISE_ROW]);
    renderPage();
    await screen.findByText("SKU-001");
    const [physical, reserved, available, averageCost] = [...rowOf("SKU-001").querySelectorAll(".zh-number-value")]
      .map((el) => el.textContent);
    return { physical, reserved, available, averageCost };
  }

  it("policy quantity=2 / averageCost=4", async () => {
    expect(await renderWithPolicy(2, 4)).toEqual({
      physical: "12.3456789", reserved: "2.00", available: "10.3456789", averageCost: "1.2346",
    });
  });

  it("policy quantity=6 / averageCost=8", async () => {
    expect(await renderWithPolicy(6, 8)).toEqual({
      physical: "12.3456789", reserved: "2.000000", available: "10.3456789", averageCost: "1.23456789",
    });
  });
});

// ZH-DESIGN-SYSTEM-PRECISION-04F — Valor inventario (celda, KPI y total) declara money, sin "$", reactivo.
describe("StockReportPage — valor de inventario money (04F)", () => {
  it("celda, KPI y total usan moneyDecimals, sin símbolo, y reaccionan A → B", async () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, moneyDecimals: 2 });
    vi.mocked(stockLookupFacade.getReport).mockResolvedValue([{ ...ROW, stockValue: 150.125 }]);
    const { container } = renderPage();
    await screen.findByText("SKU-001");
    const cell = () => within(rowOf("SKU-001")).getAllByRole("cell")[5].textContent;
    const total = () => screen.getByTestId("stock-report-total").querySelector(".zh-number-value")!.textContent;
    expect(cell()).toBe("150.13");
    expect(kpi("Valor de Inventario")).toBe("150.13");
    expect(total()).toBe("150.13");
    expect(container.textContent).not.toContain("$150");

    act(() => setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, moneyDecimals: 3 }));
    expect(cell()).toBe("150.125");
    expect(kpi("Valor de Inventario")).toBe("150.125");
    expect(total()).toBe("150.125");
  });
});
