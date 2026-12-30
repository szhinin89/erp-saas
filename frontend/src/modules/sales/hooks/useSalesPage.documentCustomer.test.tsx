// @vitest-environment jsdom
import { StrictMode, useEffect, useLayoutEffect, useRef } from "react";
import { act, cleanup, render, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useSalesPage } from "./useSalesPage";
import { CustomerPicker } from "../components/CustomerPicker";
import { apiGet, apiPost, apiPut } from "../../lib/apiEnvelope";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import { fakeServerLine } from "../test/fakeSalesCalculation";

// PRICING-PRESENTATIONS-01 F5-C01 — los valores predeterminados son solo de una venta nueva: ninguna
// respuesta pendiente de la inicialización sustituye el cliente de un documento abierto ni el que
// eligió el usuario. Hook y CustomerPicker reales; solo se simula el transporte.
vi.mock("../../lib/apiEnvelope", () => ({
  apiGet: vi.fn(),
  apiPost: vi.fn(),
  apiPut: vi.fn(),
  apiPatch: vi.fn(),
}));
vi.mock("../../caja/facades/manualCashMovementFacade", () => ({
  useManualCashMovementFlow: () => ({}),
}));
vi.mock("../../../lib/messages", () => ({
  message: { error: vi.fn(), warning: vi.fn(), success: vi.fn(), confirm: vi.fn().mockResolvedValue(true) },
}));

const NAMES: Record<string, string> = {
  cf: "CONSUMIDOR FINAL",
  box: "Cliente de la caja",
  doc: "Cliente del documento",
  manual: "Cliente elegido",
};
const partner = (id: string) => ({
  id, legalName: NAMES[id], tradeName: null, isActive: true, roles: [],
  identificationType: id === "cf" ? "07" : "04",
  identificationNumber: id === "cf" ? "9999999999999" : `17900000${id.length}0001`,
});
const PARTNERS = "/api/v1/master/business-partners";
const DEFAULTS = "invoice-defaults";
const CF_SEARCH = `${PARTNERS}?`;
const profileOf = (id: string) => `${PARTNERS}/${id}/sales-settings`;

const invoice = (overrides: object = {}) => ({
  id: "inv-1", invoiceNumber: "", status: "Draft", emissionType: "Physical", customerId: "doc", customerName: NAMES.doc,
  customerTaxId: "1790000030001", customerIdentificationType: "04", customerEmail: null, customerAddress: null,
  issueDate: "2026-12-30", dueDate: null, notes: null, paymentTermId: "doc-term", docTypeCode: "01",
  sriPaymentMethodCode: "20", paymentSchedule: [], isPaymentScheduleManual: false, pricingTraceabilityVersion: 1,
  totalWithoutTaxes: 0, taxSummary: [],
  payments: [{ paymentMethodId: "cash", amount: 5.75, tenderedAmount: 10 }],
  lines: [{
    itemId: "cola", warehouseId: null, description: "Cola", quantity: 1, unitPrice: 5, vatCode: "10",
    discountPct: 0, iceCode: null, notes: null, packagingLevelId: "box-6", uomCode: "CJ", baseUomCode: "UND",
    conversionFactor: 6, snapshotSku: "COLA", snapshotItemName: "Cola", listPriceAtSale: 5,
    priceListName: "Mayorista", pricingSource: "PriceList", priceListId: "list-1", selectionSource: null,
    warehouseName: null,
  }],
  ...overrides,
});

/** Cálculo oficial simulado de la única línea del documento. */
const calculate = (body: { lines: Parameters<typeof fakeServerLine>[0][] }) => {
  const lines = body.lines.map(fakeServerLine);
  const [line] = lines;
  const base = Number(line.taxableBase);
  return { lines, totals: { subtotal: base, totalDiscount: 0, taxableBase: base,
    totalTax: Number(line.taxInclusiveTotal) - base, totalAmount: Number(line.taxInclusiveTotal), taxes: [] } };
};

let cashCustomerId: string | null;
let document: object;
/** Respuestas retenidas: la petición cuya URL contiene la clave espera a `release(clave)`. */
let held: Map<string, (() => void)[]>;
const hold = (key: string) => held.set(key, []);
const isWaiting = (key: string) => (held.get(key)?.length ?? 0) > 0;
const release = async (key: string) => {
  const waiting = held.get(key) ?? [];
  held.delete(key);
  await act(async () => { waiting.forEach((resolve) => resolve()); });
  await act(async () => { await new Promise((resolve) => setTimeout(resolve, 0)); });
};

function respond(url: string): unknown {
  if (url.includes("precision-policy")) return TEST_PRECISION_POLICY;
  if (url.includes("cash-sessions/my"))
    return { id: "session", status: "Open", emissionType: "Physical", defaultWarehouseId: "wh-1", defaultCustomerId: cashCustomerId };
  if (url.includes(DEFAULTS))
    return { defaultWarehouseId: "wh-1", defaultDocTypeCode: "01", defaultSriPaymentMethodCode: "01", configurationWarnings: [] };
  if (url.includes("runtime-context")) return { consumerFinalPolicy: null };
  if (url.startsWith(CF_SEARCH)) return { items: [partner("cf")], totalCount: 1 };
  if (url.includes("/sales-settings")) return { paymentTermId: null };
  if (url.includes("/locations") || url.includes("/contacts")) return [];
  if (url.startsWith(`${PARTNERS}/`)) return partner(url.slice(PARTNERS.length + 1));
  if (url === "/api/v1/sales/inv-1") return document;
  if (url.includes("payment-methods"))
    return [{ id: "cash", code: "CASH", name: "Efectivo", affectsPhysicalCash: true, isCreditAllowed: false, detailType: "None", sriPaymentMethodCode: "01" }];
  if (url.includes("warehouses")) return [{ id: "wh-1", name: "Principal" }];
  if (url.includes("vat-rates")) return [{ code: "10", percentage: 15 }];
  return [];
}

beforeEach(() => {
  cashCustomerId = null;
  document = invoice();
  held = new Map();
  vi.mocked(apiGet).mockImplementation(async (url: string) => {
    for (const key of held.keys())
      if (url.includes(key)) await new Promise<void>((resolve) => held.get(key)!.push(resolve));
    return respond(url);
  });
  vi.mocked(apiPost).mockImplementation(async (url: string, body?: unknown) =>
    url === "/api/v1/sales/calculate" ? calculate(body as never) : invoice({ status: "Authorized" }));
  vi.mocked(apiPut).mockImplementation(async (_url: string, body?: unknown) => invoice(body as object));
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

let page: ReturnType<typeof useSalesPage>;
function Harness({ invoiceId }: { invoiceId?: string }) {
  const ctx = useSalesPage();
  useLayoutEffect(() => { page = ctx; });
  const opened = useRef(false);
  useEffect(() => {
    if (!invoiceId || opened.current) return;
    opened.current = true;
    void ctx.loadForEdit(invoiceId);
  }, [invoiceId, ctx]);
  return <CustomerPicker value={ctx.formWatch.customerId || null} onChange={ctx.handleCustomerChange} />;
}
const open = (invoiceId?: string) => render(<Harness invoiceId={invoiceId} />);
const shown = (view: ReturnType<typeof open>) =>
  view.container.querySelector(".zh-picker-selected-value__title")?.textContent ?? null;

async function expectCustomer(view: ReturnType<typeof open>, id: string) {
  await waitFor(() => expect(shown(view)).toBe(NAMES[id]));
  expect(page.form.getValues("customerId")).toBe(id);
  await waitFor(() => expect(page.customerProfile?.name).toBe(NAMES[id]));
}

/** Edita el borrador, emite y comprueba el cliente enviado al guardar y el documento autorizado. */
async function expectIssuedFor(customerId: string) {
  act(() => page.setValue("notes", "revisado", { shouldDirty: true }));
  await waitFor(() => expect(page.canEmit).toBe(true));
  await act(async () => { await page.confirmIssue(); });
  expect(vi.mocked(apiPut).mock.calls.map(([url, body]) => [url, (body as { customerId: string }).customerId]))
    .toEqual([["/api/v1/sales/inv-1", customerId]]);
  expect(vi.mocked(apiPost).mock.calls.filter(([url]) => url !== "/api/v1/sales/calculate").map(([url]) => url))
    .toEqual(["/api/v1/sales/inv-1/authorize"]);
  expect(page.issuePhase).toBe("success");
}

describe("F5-C01: la inicialización no sustituye el cliente", () => {
  it("borrador abierto mientras la inicialización sigue pendiente", async () => {
    hold(DEFAULTS);
    const view = open("inv-1");
    await waitFor(() => expect(page.editing?.id).toBe("inv-1"));
    await release(DEFAULTS);

    await waitFor(() => expect(page.selectedWarehouseId).toBe("wh-1")); // datos de referencia aplicados
    await expectCustomer(view, "doc");
    expect(page.form.getValues()).toMatchObject({ paymentTermId: "doc-term", sriPaymentMethodCode: "20" });
    await expectIssuedFor("doc");
  });

  it("el documento responde después de la inicialización completa", async () => {
    hold("/api/v1/sales/inv-1");
    const view = open("inv-1");
    await waitFor(() => expect(page.selectedWarehouseId).toBe("wh-1"));
    await release("nada");
    expect(shown(view)).toBeNull(); // no se muestra un cliente ajeno mientras el documento carga
    await release("/api/v1/sales/inv-1");
    await expectCustomer(view, "doc");
    await expectIssuedFor("doc");
  });

  it.each([
    ["búsqueda de Consumidor Final", null, CF_SEARCH],
    ["perfil comercial de Consumidor Final", null, profileOf("cf")],
    ["perfil comercial del cliente de la caja", "box", profileOf("box")],
  ])("respuesta tardía: %s", async (_label, boxCustomer, pending) => {
    cashCustomerId = boxCustomer;
    hold(pending);
    // Venta nueva ya inicializándose; el documento se abre con esa respuesta en vuelo.
    const view = open();
    await waitFor(() => expect(isWaiting(pending)).toBe(true));
    view.rerender(<Harness invoiceId="inv-1" />);
    await waitFor(() => expect(page.editing?.id).toBe("inv-1"));
    await release(pending);

    await expectCustomer(view, "doc");
    expect(page.form.getValues("paymentTermId")).toBe("doc-term");
    await expectIssuedFor("doc");
  });

  it("la respuesta tardía del perfil no cambia la condición de pago del documento", async () => {
    vi.mocked(apiGet).mockImplementation(((base) => async (url: string) => {
      const value = await base(url, undefined as never);
      if (url.includes("payment-terms")) return [{ id: "box-term", name: "30 días", isActive: true, totalDays: 30, installments: 1 }];
      return url.includes("/sales-settings") ? { paymentTermId: "box-term" } : value;
    })(vi.mocked(apiGet).getMockImplementation()!));
    cashCustomerId = "box";
    const view = open();
    await expectCustomer(view, "box");
    hold(profileOf("box"));
    act(() => { void page.resetForm(); }); // «Limpiar» deja pendiente el perfil del cliente de la caja
    await waitFor(() => expect(isWaiting(profileOf("box"))).toBe(true));
    view.rerender(<Harness invoiceId="inv-1" />);
    await waitFor(() => expect(page.editing?.id).toBe("inv-1"));
    await release(profileOf("box"));

    await expectCustomer(view, "doc");
    expect(page.form.getValues("paymentTermId")).toBe("doc-term");
  });

  it("factura procedente de un pedido: conserva cliente, lista y precio acordado", async () => {
    document = invoice({ sriPaymentMethodCode: null, docTypeCode: null }); // el pedido no los fija
    hold(DEFAULTS);
    const view = open("inv-1");
    await waitFor(() => expect(page.editing?.id).toBe("inv-1"));
    await release(DEFAULTS);

    await expectCustomer(view, "doc");
    expect(page.lines[0]).toMatchObject({ unitPrice: 5, packagingLevelId: "box-6", conversionFactor: 6 });
    // Lo que el documento no trae sí se completa con la configuración, como antes.
    expect(page.form.getValues()).toMatchObject({ docTypeCode: "01", sriPaymentMethodCode: "01" });
    await expectIssuedFor("doc");
    expect((vi.mocked(apiPut).mock.calls[0][1] as { lines: object[] }).lines[0])
      .toMatchObject({ unitPrice: 5, packagingLevelId: "box-6" });
  });

  it("StrictMode: el montaje doble no convierte el documento en venta nueva", async () => {
    const view = render(<StrictMode><Harness invoiceId="inv-1" /></StrictMode>);
    await waitFor(() => expect(page.selectedWarehouseId).toBe("wh-1"));
    await release("nada");
    await expectCustomer(view, "doc");
  });

  it.each([
    ["cliente de la caja", "box"],
    ["fallback a Consumidor Final", null],
  ])("venta nueva y reinicio aplican el %s", async (_label, boxCustomer) => {
    cashCustomerId = boxCustomer;
    const expected = boxCustomer ?? "cf";
    const view = open();
    await expectCustomer(view, expected);
    expect(page.form.getValues()).toMatchObject({ docTypeCode: "01", sriPaymentMethodCode: "01" });

    // Tras abrir un documento, «Nueva venta» vuelve al predeterminado y así se muestra.
    view.rerender(<Harness invoiceId="inv-1" />);
    await expectCustomer(view, "doc");
    await act(async () => { page.startNewSale(); });
    await expectCustomer(view, expected);
    expect(page.editing).toBeNull();
  });

  it.each([
    ["antes de resolver los catálogos", DEFAULTS],
    ["durante la búsqueda de Consumidor Final", CF_SEARCH],
    ["durante el perfil de Consumidor Final", profileOf("cf")],
  ])("selección manual %s", async (_label, pending) => {
    hold(pending);
    const view = open();
    await waitFor(() => expect(isWaiting(pending)).toBe(true));
    await act(async () => { page.handleCustomerChange({ id: "manual" } as never); });
    await waitFor(() => expect(page.form.getValues("customerId")).toBe("manual"));
    await release(pending);

    await waitFor(() => expect(page.selectedWarehouseId).toBe("wh-1"));
    await expectCustomer(view, "manual");
    expect(page.form.getValues()).toMatchObject({ docTypeCode: "01", sriPaymentMethodCode: "01" });
  });
});
