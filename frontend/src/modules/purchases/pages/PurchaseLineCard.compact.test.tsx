// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import type { PurchaseLineReadiness } from "../utils/purchaseLineReadiness";
import {
  PurchaseDetailLines, PurchaseExpandAllButton, PurchaseLineCard, usePurchaseLinesExpansion, type PurchaseLinesExpansion,
} from "../components/PurchaseLineCard";
import {
  brokenDownLine,
  manualLineWithoutCommercialData,
  missingItemReadiness,
  missingWarehouseReadiness,
  unlinkedXmlLine,
  xmlIceEditedLine,
  xmlIrbpnrLine,
} from "./purchaseLineCard.fixture";
import { promo } from "../utils/purchaseXmlBreakdown.fixture";
import { withFakePreview } from "../test/fakePurchaseLinePreview";

// PURCHASE-LINE-COMPACT-01 — cada dato en una sola ubicación visual, cada aviso una sola vez y
// el detalle detrás del disclosure "Detalle" (ZH-DS-DISCLOSURE-01).

type Ctx = Parameters<typeof PurchaseLineCard>[0]["ctx"];

function renderLine(line: PurchaseLineFormValues, readiness?: PurchaseLineReadiness, errors?: Ctx["errors"],
  costDistributionLineIds = new Set<string>(), editing?: Ctx["editing"]) {
  const ctx = {
    editing,
    fieldDisabled: false,
    errors,
    formWatch: { globalWarehouseId: "wh-1" },
    warehouses: [{ id: "wh-1", code: "B01", name: "Bodega principal" }],
    lineReadinessByKey: readiness ? { [line._key]: readiness } : {},
    vatRatesMap: { "0": 0, "4": 15 },
    iceRatesMap: { "3011": 10 },
    matchingKey: null,
    updateLine: vi.fn(),
    applyLineOperation: vi.fn(),
    updateLineWarehouse: vi.fn(),
    duplicateLine: vi.fn(),
    removeLine: vi.fn(),
    fetchItemContext: vi.fn(),
    handleMatchItem: vi.fn(),
    handleUnmatchItem: vi.fn(),
    handleSaveSupplierPresentation: vi.fn(),
    setBreakdownSourceId: vi.fn(),
    lines: [line],
    costDistributionLineIds,
  } as unknown as Ctx;
  const card = () => (
    <MemoryRouter>
      <I18nProvider>
        <PurchaseLineCard line={line} idx={line._key - 1} ctx={ctx} />
      </I18nProvider>
    </MemoryRouter>
  );
  const utils = render(card());
  fireEvent.click(screen.getByRole("button", { name: "Detalle" }));
  return { ...utils, ctx, rerenderLine: () => utils.rerender(card()) };
}

const detailToggle = () => screen.getByRole("button", { name: "Detalle" });
const issuesTag = (container: HTMLElement) =>
  container.querySelector<HTMLButtonElement>(".zh-line-issues button");

beforeEach(() => setPrecisionPolicyForTests(TEST_PRECISION_POLICY));
afterEach(cleanup);

describe("PurchaseLineCard — transporte XML distribuido", () => {
  const source = () => withFakePreview({
    ...manualLineWithoutCommercialData, _key: 1, lineId: "transport", quantity: 1, unitPrice: 10,
    purchaseReceptionLineId: "xml-transport", xmlQuantity: 1, xmlUnitPrice: 10,
    context: { ...xmlIceEditedLine.context!, participatesInInventory: false, pvp: 20 },
  });
  const invoice = (status = "Draft", sourceLineId: string | null = "transport") => ({
    status, costDistributions: [{
      id: "distribution", revision: 1, costType: "Freight", amount: 10, sourceLineId,
      allocations: [{ lineId: "product", amount: 10 }],
    }],
  }) as Ctx["editing"];
  const renderDistributed = (line = source(), editing = invoice()) =>
    renderLine(line, undefined, undefined, new Set(["transport", "product"]), editing);

  it("identifica el origen canónico y conserva editable, precio, impuestos y totales", () => {
    const line = source();
    const before = JSON.stringify(line);
    const { ctx } = renderDistributed(line);
    expect(screen.getByText("Costo distribuido a productos")).toBeTruthy();
    expect(screen.queryByText("Margen")).toBeNull();
    expect(screen.queryByText("50.00%")).toBeNull();
    const input = screen.getByLabelText("Costo unitario de compra") as HTMLInputElement;
    expect(Number(input.value)).toBe(10);
    expect(input.disabled).toBe(false);
    fireEvent.blur(input, { target: { value: "7" } });
    expect(ctx.applyLineOperation).toHaveBeenCalledWith(1, { kind: "RegisteredUnitCost", value: 7 });
    expect(JSON.stringify(line)).toBe(before);
  });

  it("conserva la rentabilidad del destino Product", () => {
    renderDistributed(withFakePreview({
      ...source(), lineId: "product", description: "Producto", unitPrice: 100, freightAllocated: 10,
      context: { ...xmlIceEditedLine.context!, participatesInInventory: true, pvp: 200 },
    }));
    expect(screen.queryByText("Costo distribuido a productos")).toBeNull();
    expect(screen.getByText("Margen")).toBeTruthy();
    expect(screen.getByText("45.00%")).toBeTruthy();
  });

  it("restablece el margen al retirar la distribución sin remontar la tarjeta", () => {
    const { ctx, rerenderLine } = renderDistributed();
    expect(screen.getByText("Costo distribuido a productos")).toBeTruthy();
    ctx.editing = { ...ctx.editing!, costDistributions: [] };
    ctx.costDistributionLineIds = new Set();
    rerenderLine();
    expect(screen.queryByText("Costo distribuido a productos")).toBeNull();
    expect(screen.getByText("50.00%")).toBeTruthy();
  });

  it("conserva un Service ordinario aunque sea destino de un costo externo", () => {
    const external = invoice("Draft", null)!;
    external.costDistributions![0].allocations = [{ lineId: "transport", amount: 10 }];
    renderDistributed(source(), external);
    expect(screen.queryByText("Costo distribuido a productos")).toBeNull();
    expect(screen.getByText("50.00%")).toBeTruthy();
  });

  it.each(["Confirmed", "Cancelled"])("conserva el costo y margen históricos en %s", status => {
    renderDistributed({ ...source(), _historical: {
      quantityInBaseUom: "1", purchaseUnitCost: 0, landedUnitCost: 0, totalLineCost: 0,
    } }, invoice(status));
    expect(screen.queryByText("Costo distribuido a productos")).toBeNull();
    expect(screen.getByText("100.00%")).toBeTruthy();
    expect(Number((screen.getByLabelText("Costo unitario de compra") as HTMLInputElement).value)).toBe(0);
    expect(screen.getByText(/Registro original:/).textContent).toContain("0.00");
  });
});

describe("PurchaseLineCard — layout compacto", () => {
  it("OV-OBS-10 shows server purchase cost with unit-cost presentation precision", () => {
    renderLine({ ...xmlIceEditedLine, _historical: {
      quantityInBaseUom: "10", purchaseUnitCost: 1.234567, landedUnitCost: 1.65, totalLineCost: 16.5,
    } });
    expect((screen.getByLabelText("Costo unitario de compra") as HTMLInputElement).value).toBe("1.234567");
    expect(screen.getByText(/Registro original:/).textContent).toContain("1.650000");
  });
  it("no repite cantidad/costo, margen ni código de proveedor fuera de la cabecera", () => {
    renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    expect(document.body.textContent).not.toMatch(/Se registrarán/);
    expect(document.body.textContent).not.toMatch(/Rentabilidad/);
    expect(screen.getAllByText("Cód. proveedor", { exact: false })).toHaveLength(1);
  });

  it("distingue subtotal de producto (cabecera) de la base imponible tributaria del XML", () => {
    renderLine(xmlIceEditedLine);
    expect(screen.getByText("Subtotal")).toBeTruthy();
    expect(screen.getByText("Base imp. IVA")).toBeTruthy();
    expect(screen.queryByText("BASE IMP.")).toBeNull();
    expect(screen.queryByText("Base imponible")).toBeNull();
  });

  it("colapsa y expande el detalle con el disclosure global, manteniendo cabecera y avisos", () => {
    renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    const toggle = detailToggle();
    expect(toggle.className).toContain("zh-btn--disclosure");
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    const panel = document.getElementById(toggle.getAttribute("aria-controls")!)!;
    expect(within(panel).getByText("Producto recibido (XML)")).toBeTruthy();
    expect(within(panel).getByText("Presentación e inventario")).toBeTruthy();
    expect(within(panel).getByText("Información comercial")).toBeTruthy();

    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    expect(screen.queryByText("Producto recibido (XML)")).toBeNull();
    expect(screen.getByText("Subtotal")).toBeTruthy();
    expect(document.body.textContent).not.toMatch(/Detalle colapsado/);
  });

  it("compra manual: sin valores XML de relleno, sin ICE en cabecera y stock no determinado sin contexto", () => {
    renderLine(manualLineWithoutCommercialData);
    expect(screen.getByText("Compra manual — no proviene de recepción electrónica.")).toBeTruthy();
    expect(screen.queryByText("Base imp. IVA")).toBeNull();
    expect(screen.queryByText(/^ICE/)).toBeNull();
    // INVENTORY-AVAILABILITY-SSOT-05 — con producto y sin contexto, el stock es desconocido (nunca 0).
    expect(screen.getByText("Stock no determinado")).toBeTruthy();
    expect(screen.queryByText("Costo promedio")).toBeNull();
  });

  it("Detalle y estado viven en la cabecera; sin franja secundaria cuando no hay información adicional", () => {
    const { container } = renderLine(manualLineWithoutCommercialData);
    const summary = container.querySelector(".pdl-line__summary")!;
    expect(within(summary as HTMLElement).getByRole("button", { name: "Detalle" })).toBeTruthy();
    expect(container.querySelector(".pdl-line__status")).toBeNull();
  });

  it("sin producto vinculado: etiqueta bloqueante y Detalle en la cabecera", () => {
    const { container } = renderLine(unlinkedXmlLine, missingItemReadiness);
    expect(screen.getByText("Sin producto vinculado")).toBeTruthy();
    expect(issuesTag(container)!.textContent).toBe("Bloqueante: Sin producto");
    expect(within(container.querySelector(".pdl-line__summary") as HTMLElement).getByRole("button", { name: "Detalle" })).toBeTruthy();
    expect(screen.getByText("Cód. proveedor: 13563")).toBeTruthy();
  });

  it("línea desglosada: importes bloqueados y sin acción de recálculo desde XML", () => {
    renderLine(brokenDownLine);
    const inputs = screen.getAllByRole("textbox") as HTMLInputElement[];
    expect(inputs.length).toBeGreaterThan(0);
    inputs.forEach((input) => expect(input.disabled).toBe(true));
    expect(screen.queryByRole("button", { name: /Recalcular desde XML/ })).toBeNull();
    expect(detailToggle()).toBeTruthy();
  });

  it("línea con distribución de costos: no se elimina ni se desglosa y explica cómo liberarla", () => {
    renderLine({ ...unlinkedXmlLine, lineId: "saved-1" }, undefined, undefined, new Set(["saved-1"]));
    const remove = screen.getByRole("button", { name: "Eliminar" }) as HTMLButtonElement;
    expect(remove.disabled).toBe(true);
    expect(remove.title).toContain("distribución de costos");
    cleanup();
    renderLine(promo({ lineId: "saved-2" }), undefined, undefined, new Set(["saved-2"]));
    expect((screen.getByRole("button", { name: "Desglosar" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("IRBPNR sin ICE: muestra IRBPNR en cabecera y XML, omite ICE en cero", () => {
    renderLine(xmlIrbpnrLine);
    expect(screen.getAllByText(/IRBPNR/).length).toBeGreaterThanOrEqual(2);
    expect(screen.queryByText(/^ICE/)).toBeNull();
  });
});

// ZH-DS-LINE-ISSUES-01 — una sola etiqueta anclada por línea con la incidencia de mayor
// prioridad; el detalle lista cada incidencia una vez con sus acciones correctivas.
describe("PurchaseLineCard — etiqueta de incidencias", () => {
  it("muestra la incidencia de mayor prioridad y el número de incidencias adicionales", () => {
    const { container } = renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    const tag = issuesTag(container)!;
    expect(tag.textContent).toBe("Bloqueante: Falta bodega · +2");
    expect(tag.getAttribute("aria-expanded")).toBe("false");
    expect(tag.querySelector(".badge--error")).toBeTruthy();
    expect(container.querySelector(".pdl-line-card--has-issues")).toBeTruthy();
    // La franja inferior solo conserva información operativa (sin avisos).
    expect(container.querySelector(".pdl-line__status .badge")).toBeNull();
  });

  it("abre el detalle con todas las incidencias una vez y ejecuta la acción correctiva", () => {
    const { container, ctx } = renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    const tag = issuesTag(container)!;
    fireEvent.click(tag);
    expect(tag.getAttribute("aria-expanded")).toBe("true");
    const dialog = screen.getByRole("dialog", { name: "Incidencias de la línea (3)" });
    for (const label of ["Falta bodega", "Cantidad o costo distintos al documento del proveedor", "Sin precio de venta"])
      expect(within(dialog).getAllByText(label)).toHaveLength(1);
    fireEvent.click(within(dialog).getByRole("button", { name: "Recalcular desde XML" }));
    // ADR-053 §21 — la acción la calcula el servidor (vista previa con operación).
    expect(ctx.applyLineOperation).toHaveBeenCalledWith(xmlIceEditedLine._key, { kind: "ResetToSupplierOrigin" });
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(tag.getAttribute("aria-expanded")).toBe("false");
  });

  it("cierra el detalle con Escape", () => {
    const { container } = renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    fireEvent.click(issuesTag(container)!);
    expect(screen.getByRole("dialog")).toBeTruthy();
    fireEvent.keyDown(window, { key: "Escape" });
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("una sola incidencia: sin contador; línea bloqueada sin acción de recálculo", () => {
    const { container } = renderLine(brokenDownLine, missingItemReadiness);
    expect(issuesTag(container)!.textContent).toBe("Bloqueante: Sin producto");
    fireEvent.click(issuesTag(container)!);
    expect(within(screen.getByRole("dialog")).queryByRole("button")).toBeNull();
  });

  it("sin incidencias: sin etiqueta ni badge de éxito", () => {
    const { container } = renderLine(xmlIrbpnrLine);
    expect(issuesTag(container)).toBeNull();
    expect(container.querySelector(".pdl-line-card--has-issues")).toBeNull();
    expect(container.querySelector(".badge--success")?.textContent ?? "").not.toMatch(/Ítem/);
  });

  it("sigue visible con la línea colapsada", () => {
    const { container } = renderLine(xmlIceEditedLine, missingWarehouseReadiness);
    fireEvent.click(detailToggle());
    expect(detailToggle().getAttribute("aria-expanded")).toBe("false");
    expect(issuesTag(container)!.textContent).toMatch(/^Bloqueante: Falta bodega/);
  });
});

describe("P0 - field validation on purchase lines", () => {
  it("associates quantity, cost, warehouse and tax errors once, also when collapsed", () => {
    const { container } = renderLine(xmlIceEditedLine, undefined, { lines: [{
      quantity: { type: "too_small", message: "Quantity rejected" },
      unitPrice: { type: "server", message: "Cost rejected" },
      vatCode: { type: "server", message: "Tax rejected" },
      warehouseId: { type: "server", message: "Warehouse rejected" },
    }] });
    for (const label of ["Cantidad a registrar", "Costo unitario de compra", "Bodega"]) {
      const control = screen.getByLabelText(label);
      expect(control.getAttribute("aria-invalid")).toBe("true");
      expect(document.getElementById(control.getAttribute("aria-describedby")!)?.textContent).toMatch(/rejected/);
    }
    fireEvent.click(detailToggle());
    for (const text of ["Quantity rejected", "Cost rejected", "Tax rejected", "Warehouse rejected"])
      expect(screen.getAllByText(text)).toHaveLength(1);
    expect(issuesTag(container)!.textContent).toContain("Campos por corregir");
    fireEvent.click(issuesTag(container)!);
    expect(screen.getAllByText("Quantity rejected")).toHaveLength(1);
  });
  it("retains the indication for collapsed discount/presentation errors without repeating their text", () => {
    const { container } = renderLine(xmlIceEditedLine, undefined, { lines: [{
      discountPct: { type: "server", message: "Discount rejected" },
      packagingLevelId: { type: "server", message: "Presentation rejected" },
    }] });
    expect(screen.getAllByText("Discount rejected")).toHaveLength(1);
    fireEvent.click(detailToggle());
    expect(screen.queryByText("Discount rejected")).toBeNull();
    fireEvent.click(issuesTag(container)!);
    expect(screen.getByRole("button", { name: "Ir al campo" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Ir al campo" }));
    expect(screen.getByText("Discount rejected")).toBeTruthy();
    expect(screen.getAllByText("Presentation rejected")).toHaveLength(1);
    expect(detailToggle().getAttribute("aria-expanded")).toBe("true");
  });
});


function ExpansionHarness({ ctx }: { ctx: Parameters<typeof PurchaseDetailLines>[0]["ctx"] }) {
  const expansion: PurchaseLinesExpansion = usePurchaseLinesExpansion(ctx.lines);
  return <><PurchaseExpandAllButton expansion={expansion} /><PurchaseDetailLines ctx={ctx} expansion={expansion} /></>;
}

it("detalle principal: inicio contraído, expansión global/individual sin mutar líneas", () => {
  const { ctx } = renderLine(xmlIceEditedLine);
  cleanup();
  const lines = [xmlIceEditedLine, { ...manualLineWithoutCommercialData, _key: 900 }];
  const snapshot = JSON.stringify(lines);
  const mount = () => render(<MemoryRouter><I18nProvider>
    <ExpansionHarness ctx={{ ...ctx, lines }} />
    <PurchaseLineCard line={{ ...xmlIceEditedLine, _key: 901 }} idx={2} ctx={ctx} />
  </I18nProvider></MemoryRouter>);
  mount();
  const states = () => screen.getAllByRole("button", { name: "Detalle" }).map(b => b.getAttribute("aria-expanded"));
  expect(states()).toEqual(["false", "false", "false"]);
  expect(screen.queryByText("Producto recibido (XML)")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Expandir todo" }));
  expect(states()).toEqual(["true", "true", "false"]);
  const first = screen.getAllByRole("button", { name: "Detalle" })[0];
  first.focus();
  fireEvent.click(first);
  expect(document.activeElement).toBe(first);
  expect(states()).toEqual(["false", "true", "false"]);
  fireEvent.click(screen.getByRole("button", { name: "Expandir todo" }));
  fireEvent.click(screen.getByRole("button", { name: "Contraer todo" }));
  expect(states()).toEqual(["false", "false", "false"]);
  expect(JSON.stringify(lines)).toBe(snapshot);
  expect(ctx.updateLine).not.toHaveBeenCalled();
  cleanup();
  mount();
  expect(states()).toEqual(["false", "false", "false"]);
});

describe("PurchaseLineCard — disponibilidad centralizada (INVENTORY-AVAILABILITY-SSOT-05)", () => {
  const withStock = (stock: Partial<NonNullable<PurchaseLineFormValues["context"]>>, over: Partial<PurchaseLineFormValues> = {}) =>
    withFakePreview({ ...xmlIceEditedLine, ...over, context: { ...xmlIceEditedLine.context!, ...stock } });
  const commercial = () => screen.getByText("Información comercial").closest("section")!;

  it("existencia física positiva con disponible cero: 'Sin stock' por el disponible, no por la existencia", () => {
    renderLine(withStock({ currentStock: "8", reservedStock: "8", availableStock: "0" }));
    const block = commercial();
    expect(within(block).getByText("Existencia")).toBeTruthy();
    expect(within(block).getByText("Sin stock")).toBeTruthy();
    expect(block.querySelector('[data-stock-state="zero"]')).not.toBeNull();
    expect(within(block).queryByText("Crítico")).toBeNull();
    expect(within(block).queryByText("OK")).toBeNull();
  });

  it("disponibilidad negativa", () => {
    renderLine(withStock({ currentStock: "2", reservedStock: "5", availableStock: "-3" }));
    expect(within(commercial()).getByText("Disponibilidad negativa")).toBeTruthy();
  });

  it("disponible positivo sin insignia redundante y en unidad base genérica", () => {
    renderLine(withStock({ currentStock: "48", reservedStock: "8", availableStock: "40" }));
    const block = commercial();
    expect(block.querySelector('[data-stock-state="available"]')).not.toBeNull();
    expect(within(block).queryByText("Disponible")).toBeNull();
    expect(block.textContent).toMatch(/unidades/);
    expect(block.textContent).not.toMatch(/UNIT|BOX/);
  });

  it("consultando, servicio y error/sin bodega se diferencian", () => {
    const { unmount } = renderLine(withStock({}, { _contextLoading: true }));
    expect(within(commercial()).getByText("Consultando existencias…")).toBeTruthy();
    unmount();
    const service = renderLine(withStock({ participatesInInventory: false }));
    expect(within(commercial()).getByText("No aplica inventario")).toBeTruthy();
    service.unmount();
    renderLine(withStock({}, { _contextStale: true }));
    expect(within(commercial()).getByText("Stock no determinado")).toBeTruthy();
    expect(within(commercial()).getByText("Costo promedio").closest(".zh-info-row")!.textContent).toContain("—");
  });

  it("documento histórico: aclara que las existencias son actuales, no las registradas al confirmar", () => {
    renderLine(withStock({}, { _historical: { quantityInBaseUom: "36", landedUnitCost: 0.55, purchaseUnitCost: 0.5, totalLineCost: 19.8 } }));
    expect(within(commercial()).getByText(/no son los registrados al confirmar/)).toBeTruthy();
  });
});
