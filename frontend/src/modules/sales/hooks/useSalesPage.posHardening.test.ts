// @vitest-environment jsdom
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useSalesPage } from "./useSalesPage";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";

vi.mock("../../../hooks/useUnsavedChangesGuard", { spy: true });
import { apiGet, apiPost } from "../../lib/apiEnvelope";
import { salesItemPricingService } from "../api/salesItemPricingService";
import { salesRepricingPreviewService } from "../api/salesRepricingPreviewService";
import { salesService } from "../api/salesService";
import { stockLookupFacade } from "../../inventory/facades/stockLookupFacade";
import type { ItemWarehouseAvailabilityDto } from "../../inventory/facades/stockLookupFacade";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import type { InvoiceItemSearchResultDto } from "../api/invoiceItemSearchService";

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
  message: {
    error: vi.fn(),
    warning: vi.fn(),
    success: vi.fn(),
    confirm: vi.fn().mockResolvedValue(true),
  },
}));
const item = (id: string): InvoiceItemSearchResultDto => ({
  id,
  sku: id,
  description: id,
  participatesInInventory: true,
  availableStock: "100",
  packagingLevels: [],
  baseUomCode: "UNIT",
  productFamilyName: null,
  uomAbbrev: "UNIT",
  warehouseName: "Principal",
  averageCost: 5,
  salePriceWithoutTax: 10,
  finalSalePrice: 11.5,
  vatDisplay: "IVA 15%",
  iceDisplay: "",
  vatCode: "10",
  iceCode: null,
  matchedPackagingLevelId: null,
  priceListName: null,
  discountDescription: null,
  discountedSalePriceWithoutTax: null,
  discountedFinalSalePrice: null,
  presentationPrice: null,
});
const cash = {
  id: "cash",
  code: "CASH",
  name: "Efectivo",
  affectsPhysicalCash: true,
  isCreditAllowed: false,
  detailType: "None",
  sriPaymentMethodCode: "01",
};
let cashWarehouseId: string | null;
let branchWarehouseId: string | null;
beforeEach(() => {
  cashWarehouseId = "wh-1";
  branchWarehouseId = "wh-1";
  vi.mocked(apiGet).mockImplementation(async (url: string) => {
    if (url.includes("precision-policy")) return TEST_PRECISION_POLICY;
    if (url.includes("cash-sessions/my"))
      return {
        id: "session",
        status: "Open",
        emissionType: "Physical",
        defaultWarehouseId: cashWarehouseId,
      };
    if (url.includes("invoice-defaults"))
      return { defaultWarehouseId: branchWarehouseId, configurationWarnings: [] };
    if (url.includes("runtime-context")) return { consumerFinalPolicy: null };
    if (url.includes("/pricing"))
      return { unitPrice: 10, basePrice: 10, vatCode: "10", priceListId: null, packagingLevelId: null, presentationUnitPrice: 10 };
    if (url.includes("payment-methods")) return [cash];
    if (url.includes("warehouses"))
      return [
        { id: "wh-1", name: "Principal" },
        { id: "wh-2", name: "Alterna" },
      ];
    if (url.includes("vat-rates")) return [{ code: "10", percentage: 15 }];
    if (url.startsWith("/api/v1/sales" + "?")) return { items: [] };
    return [];
  });
  vi.mocked(apiPost).mockImplementation(async (url: string, body?: unknown) => {
    // ADR-053: transporte simulado del cálculo oficial del servidor (precio 10, IVA 15 %).
    if (url === "/api/v1/sales/calculate") {
      const cents = (v: number) => Math.round(v * 100) / 100;
      const lines = (body as { lines: { quantity: number; unitPrice: number; discountPct?: number }[] })
        .lines.map((l) => {
          const gross = cents(l.quantity * l.unitPrice);
          const base = cents(l.quantity * l.unitPrice * (1 - (l.discountPct ?? 0) / 100));
          const vat = cents(base * 0.15);
          return {
            discountAmount: cents(gross - base),
            taxableBase: base,
            taxInclusiveTotal: cents(base + vat),
            taxes: [{ taxCode: "2", taxRateCode: "10", taxName: "IVA", rate: 15, taxableBase: base, taxAmount: vat }],
          };
        });
      const sum = (f: (l: (typeof lines)[number]) => number) => cents(lines.reduce((s, l) => s + f(l), 0));
      const base = sum((l) => l.taxableBase);
      const vat = sum((l) => l.taxes[0].taxAmount);
      const discount = sum((l) => l.discountAmount);
      // Contrato ADR-053 §20: importes exactos de línea como texto decimal; totales numéricos.
      const exactLines = lines.map((l) => ({
        discountAmount: String(l.discountAmount),
        taxableBase: String(l.taxableBase),
        taxInclusiveTotal: String(l.taxInclusiveTotal),
        taxes: l.taxes.map((t) => ({ ...t, taxableBase: String(t.taxableBase), taxAmount: String(t.taxAmount) })),
      }));
      return { lines: exactLines, totals: { subtotal: cents(base + discount), totalDiscount: discount, taxableBase: base,
        totalTax: vat, totalAmount: cents(base + vat), taxes: [{ taxCode: "2", taxRateCode: "10", taxName: "IVA",
          rate: 15, taxableBase: base, taxAmount: vat }] } };
    }
    return {
      id: "invoice",
      status: "Authorized",
      emissionType: "Physical",
      totalWithoutTaxes: 0,
      taxSummary: [],
      payments: [],
      lines: [],
    };
  });
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
  vi.restoreAllMocks();
});
async function setup() {
  const hook = renderHook(() => useSalesPage());
  await waitFor(() =>
    expect(hook.result.current.selectedWarehouseId).toBe("wh-1"),
  );
  return hook;
}

describe("POS hardening: real hook, mocked transport only", () => {
  it.each([[1,[1]],[5,[2,4]],[30,[3,15,27]]])("keeps %i rows blocked until every invalid row is corrected", async (count, invalid) => {
    const {result} = await setup();
    await act(async () => { for(let i=1;i<=count;i++) await result.current.addLineWithItem(item(String(i))); });
    act(() => result.current.form.setValue("customerId","customer"));
    await waitFor(() => expect(result.current.summary.status).toBe("ready"));
    act(() => {
      result.current.form.setValue("payments",[{_key:1,paymentMethodId:"cash",amount:result.current.summary.total ?? 0}]);
      result.current.setCashReceivedInput("100000");
      for(const number of invalid) result.current.updateLine(result.current.lines[number-1]._key,"quantity",101);
    });
    expect(new Set(result.current.lineIssues.map(issue=>issue.key)).size).toBe(invalid.length);
    expect(result.current.canEmit).toBe(false);
    expect(result.current.issuePhase).toBe("idle");
    await act(async () => { await result.current.confirmIssue(); });
    // Solo el cálculo oficial (ADR-053) llega al servidor; ni guardado ni emisión.
    expect(vi.mocked(apiPost).mock.calls.filter(([url]) => url !== "/api/v1/sales/calculate")).toHaveLength(0);
    for (let index=0; index<invalid.length; index++) {
      act(() => result.current.updateLine(result.current.lines[invalid[index]-1]._key,"quantity",1));
      expect(new Set(result.current.lineIssues.map(issue=>issue.key)).size).toBe(invalid.length-index-1);
      if (index < invalid.length-1) expect(result.current.canEmit).toBe(false);
    }
    await waitFor(() => expect(result.current.canEmit).toBe(true));
  });
  it("routes server stock errors inline instead of showing a ready footer and global banner", async () => {
    const {result}=await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(()=> {result.current.form.setValue("customerId","customer");result.current.form.setValue("payments",[{_key:1,paymentMethodId:"cash",amount:11.5}]);result.current.setCashReceivedInput("20");});
    await waitFor(() => expect(result.current.canEmit).toBe(true));
    const serverCalculation = vi.mocked(apiPost).getMockImplementation()!;
    vi.mocked(apiPost).mockImplementation(async (url, body) => {
      if(url === "/api/v1/sales/calculate") return serverCalculation(url, body);
      if(url.endsWith("/authorize")) throw {isAxiosError:true,response:{status:422,data:{data:{errors:["L\u00ednea 'A \u2014 A': stock insuficiente en la bodega seleccionada (disponible: 0, solicitado: 1)."]}}}};
      return {id:"invoice",status:"Draft",payments:[],lines:[],emissionType:"Physical"};
    });
    expect(result.current.canEmit).toBe(true);
    await act(async()=> {await result.current.confirmIssue();});
    expect(result.current.saveError).toBeNull();
    expect(result.current.lineIssues).toHaveLength(1);
    expect(result.current.lineIssues[0].column).toBe("stock");
    expect(result.current.canEmit).toBe(false);
    expect(result.current.emitBlockers[0].source).toBe("lines");
    act(()=> result.current.updateLine(result.current.lines[0]._key,"quantity",0.5));
    expect(result.current.lineIssues).toEqual([]);
    await waitFor(() => expect(result.current.canEmit).toBe(true));
  });
  it("a document error also blocks readiness and clears after changing its input", async () => {
    const {result}=await setup();
    await act(async()=> {await result.current.addLineWithItem(item("A"));});
    act(()=> {result.current.form.setValue("customerId","customer");result.current.form.setValue("payments",[{_key:1,paymentMethodId:"cash",amount:11.5}]);result.current.setCashReceivedInput("20");});
    act(()=> result.current.setSaveError({title:"No se puede emitir",detail:"Cliente bloqueado"}));
    expect(result.current.canEmit).toBe(false);
    expect(result.current.emitBlockers.some(blocker=>blocker.source==="document")).toBe(true);
    act(()=> result.current.form.setValue("customerId","other"));
    expect(result.current.saveError).toBeNull();
    await waitFor(() => expect(result.current.canEmit).toBe(true));
  });

  it("does not restore a pending product after clearing the sale", async () => {
    const { result } = await setup();
    let resolvePrice!: (
      value: Awaited<ReturnType<typeof salesItemPricingService.get>>,
    ) => void;
    vi.spyOn(salesItemPricingService, "get").mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          resolvePrice = resolve;
        }),
    );
    let pending!: Promise<void>;
    act(() => {
      pending = result.current.addLineWithItem(item("A"));
    });
    await act(async () => {
      await result.current.clearForm();
    });
    await act(async () => {
      resolvePrice({
        itemId: "A",
        unitPrice: 10,
        basePrice: 10,
        vatCode: "10",
        vatName: null,
        iceCode: null,
        iceName: null,
        maxDiscountPercent: null,
        priceListCode: "",
        priceListName: "",
        discountDescription: null,
        priceListId: null,
        packagingLevelId: null,
        presentationUnitPrice: 10,
      });
      await pending;
    });
    expect(result.current.lines).toEqual([]);
  });

  it("blocks emission during presentation pricing and discards a response after manual editing", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    const key = result.current.lines[0]._key;
    let resolve!: (value: Awaited<ReturnType<typeof salesItemPricingService.get>>) => void;
    vi.spyOn(salesItemPricingService, "get").mockReturnValueOnce(new Promise((done) => { resolve = done; }));
    let pending!: Promise<void>;
    act(() => { pending = result.current.onUpdateLinePresentation(key, ""); });
    expect(result.current.fieldDisabled).toBe(true);
    expect(result.current.canEmit).toBe(false);
    await act(async () => { await result.current.confirmIssue(); });
    expect(vi.mocked(apiPost).mock.calls.filter(([url]) => url !== "/api/v1/sales/calculate")).toHaveLength(0);
    act(() => result.current.updateLine(key, "unitPrice", 7));
    await act(async () => {
      resolve({ unitPrice: 99, presentationUnitPrice: 99 } as Awaited<ReturnType<typeof salesItemPricingService.get>>);
      await pending;
    });
    expect(result.current.lines[0].unitPrice).toBe(7);
    expect(result.current.fieldDisabled).toBe(false);
  });

  it("sends the line presentation for customer repricing and locks prices until it resolves", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.form.setValue("lines.0.packagingLevelId", "box"));
    let resolve!: (value: Awaited<ReturnType<typeof salesRepricingPreviewService.preview>>) => void;
    const preview = vi.spyOn(salesRepricingPreviewService, "preview")
      .mockReturnValueOnce(new Promise((done) => { resolve = done; }));
    act(() => result.current.handleCustomerChange({ id: "new-customer" } as never));
    expect(preview).toHaveBeenCalledWith(expect.objectContaining({ lines: [{ itemId: "A", packagingLevelId: "box" }] }));
    expect(result.current.fieldDisabled).toBe(true);
    await act(async () => { resolve([]); });
    await waitFor(() => expect(result.current.fieldDisabled).toBe(false));
  });
  it("uses distinct row keys for concurrent product additions", async () => {
    const { result } = await setup();
    await act(async () => {
      await Promise.all([
        result.current.addLineWithItem(item("A")),
        result.current.addLineWithItem(item("B")),
      ]);
    });
    expect(result.current.lines).toHaveLength(2);
    expect(new Set(result.current.lines.map((l) => l._key)).size).toBe(2);
    act(() => result.current.removeLine(result.current.lines[0]._key));
    expect(result.current.lines.map((l) => l.itemId)).toEqual(["B"]);
  });
  it("compone «SKU — descripción» hasta 300 y usa solo la descripción completa si los supera", async () => {
    const { result } = await setup();
    const names = [299, 300, 301].map((length) => "N".repeat(length - 6)).concat("N".repeat(300));
    for (const [i, description] of names.entries())
      await act(async () => {
        await result.current.addLineWithItem({ ...item(`SK${i}`), description });
      });
    expect(result.current.lines.map((l) => l.description)).toEqual([
      `SK0 — ${names[0]}`, `SK1 — ${names[1]}`, names[2], names[3],
    ]);
  });
  it("Warehouse A to B keeps B when A responds last and invalidates old stock", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("product")); });
    let resolveA!: (rows: ItemWarehouseAvailabilityDto[]) => void;
    let resolveB!: (rows: ItemWarehouseAvailabilityDto[]) => void;
    vi.spyOn(stockLookupFacade, "getWarehouseAvailability")
      .mockImplementationOnce(() => new Promise((resolve) => { resolveA = resolve; }))
      .mockImplementationOnce(() => new Promise((resolve) => { resolveB = resolve; }));
    act(() => { result.current.handleWarehouseChange("wh-1"); });
    act(() => { result.current.handleWarehouseChange("wh-2"); });
    expect(result.current.lines[0]._stockQty).toBeUndefined();
    expect(result.current.lines[0]._stockWarehouse).toBeUndefined();
    const rows: ItemWarehouseAvailabilityDto[] = [
      { warehouseId: "wh-1", warehouseName: "Principal", canSell: true, reserved: "0", available: "5" },
      { warehouseId: "wh-2", warehouseName: "Alterna", canSell: true, reserved: "0", available: "20" },
    ];
    await act(async () => { resolveB(rows); });
    await act(async () => { resolveA(rows); });
    expect(result.current.lines[0]).toMatchObject({ warehouseId: "wh-2", _stockQty: "20", _stockWarehouse: "Alterna" });
  });

  // F1-B paridad: un borrador reabierto (directo o desde pedido) muestra las existencias actuales
  // con la misma consulta oficial que la cascada de bodega; una factura emitida no consulta.
  const savedInvoice = (status: string) =>
    ({
      id: "inv-1", status, customerId: "customer", customerName: "Cliente", customerTaxId: "1",
      customerIdentificationType: "04", customerEmail: null, customerAddress: null,
      issueDate: "2026-11-28", dueDate: null, notes: null, paymentTermId: null, docTypeCode: "01",
      sriPaymentMethodCode: "01", payments: [], paymentSchedule: [], isPaymentScheduleManual: false,
      pricingTraceabilityVersion: 1, totalWithoutTaxes: 0, taxSummary: [],
      lines: [
        { itemId: "beer", warehouseId: "wh-1", description: "PILSENER", quantity: 2, unitPrice: 2.4348,
          vatCode: "10", discountPct: 0, iceCode: null, notes: null, packagingLevelId: null, uomCode: "19",
          baseUomCode: "19", conversionFactor: 1, snapshotSku: "901002001", snapshotItemName: "PILSENER",
          listPriceAtSale: 2.4348, priceListName: "Precio base", pricingSource: "BaseSalePrice",
          priceListId: null, selectionSource: null, warehouseName: "Bodega Principal" },
        { itemId: "svc", warehouseId: null, description: "Servicio", quantity: 1, unitPrice: 5,
          vatCode: "10", discountPct: 0, iceCode: null, notes: null, packagingLevelId: null, uomCode: "19",
          baseUomCode: "19", conversionFactor: 1, snapshotSku: "S", snapshotItemName: "Servicio",
          listPriceAtSale: 5, priceListName: null, pricingSource: "BaseSalePrice", priceListId: null,
          selectionSource: null, warehouseName: null },
      ],
    }) as never;

  it("reabrir un borrador consulta las existencias de sus productos sin marcarlo modificado", async () => {
    const { result } = await setup();
    vi.spyOn(salesService, "getById").mockResolvedValue(savedInvoice("Draft"));
    const stock = vi.spyOn(stockLookupFacade, "getWarehouseAvailability").mockResolvedValue([
      { warehouseId: "wh-1", warehouseName: "Bodega Principal", canSell: true, reserved: "0", available: "10" },
    ]);

    await act(async () => { await result.current.loadForEdit("inv-1"); });

    await waitFor(() => expect(result.current.lines[0]._stockQty).toBe("10"));
    expect(stock).toHaveBeenCalledTimes(1);
    expect(stock).toHaveBeenCalledWith("beer");
    expect(result.current.lines[0]).toMatchObject({ _stockWarehouse: "Bodega Principal", unitPrice: 2.4348 });
    expect(result.current.lines[1]._stockQty).toBeUndefined();
    expect(result.current.form.formState.isDirty).toBe(false);
  });

  it.each([
    ["sin disponible y sin permiso de venta: advierte y bloquea como una captura", "0", false, true],
    ["sin disponible pero vendible sin stock: no bloquea", "0", true, false],
    ["con disponible insuficiente y política desconocida: decide el backend", "1", true, false],
  ])("al reabrir, %s", async (_label, available, canSell, blocked) => {
    const { result } = await setup();
    vi.spyOn(salesService, "getById").mockResolvedValue(savedInvoice("Draft"));
    vi.spyOn(stockLookupFacade, "getWarehouseAvailability").mockResolvedValue([
      { warehouseId: "wh-1", warehouseName: "Bodega Principal", canSell, reserved: "0", available },
    ]);

    await act(async () => { await result.current.loadForEdit("inv-1"); });

    await waitFor(() => expect(result.current.lines[0]._stockQty).toBe(available));
    expect(result.current.lineIssues.some((issue) => issue.column === "stock")).toBe(blocked);
  });

  it("si la consulta falla no inventa existencias; una factura emitida no consulta", async () => {
    const { result } = await setup();
    const stock = vi.spyOn(stockLookupFacade, "getWarehouseAvailability").mockRejectedValue(new Error("403"));
    vi.spyOn(salesService, "getById").mockResolvedValueOnce(savedInvoice("Draft"));
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    await waitFor(() => expect(stock).toHaveBeenCalledTimes(1));
    expect(result.current.lines[0]._stockQty).toBeUndefined();

    vi.spyOn(salesService, "getById").mockResolvedValueOnce(savedInvoice("Authorized"));
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    expect(stock).toHaveBeenCalledTimes(1);
  });

  it("Warehouse response cannot overwrite a line changed individually", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("product")); });
    let resolve!: (rows: ItemWarehouseAvailabilityDto[]) => void;
    vi.spyOn(stockLookupFacade, "getWarehouseAvailability")
      .mockImplementationOnce(() => new Promise((done) => { resolve = done; }));
    act(() => { result.current.handleWarehouseChange("wh-1"); });
    act(() => { result.current.onUpdateLineWarehouse(result.current.lines[0]._key, "wh-2", {
      warehouseId: "wh-2", warehouseName: "Alterna", canSell: true, reserved: "0", available: "20",
    }); });
    await act(async () => { resolve([{ warehouseId: "wh-1", warehouseName: "Principal", canSell: true, reserved: "0", available: "5" }]); });
    expect(result.current.lines[0]).toMatchObject({ warehouseId: "wh-2", _stockQty: "20", _stockWarehouse: "Alterna" });
  });

  it("merges rescan, edits quantity/discount/net price, changes warehouse and clears", async () => {
    const { result } = await setup();
    await act(async () => {
      await result.current.addLineWithItem(item("A"));
      await result.current.addLineWithItem(item("A"));
    });
    expect(result.current.lines).toHaveLength(1);
    expect(result.current.lines[0].quantity).toBe(2);
    const key = result.current.lines[0]._key;
    act(() => result.current.updateLine(key, "quantity", 3));
    act(() => result.current.updateLine(key, "discountPct", 10));
    await waitFor(() => expect(result.current.summary.status).toBe("ready"));
    expect(result.current.summary.subtotal).toBe(30);
    expect(result.current.summary.netSubtotal).toBe(27);
    expect(result.current.summary.vat).toBe(4.05);
    expect(result.current.summary.total).toBe(31.05);
    act(() => result.current.updateLine(key, "invoicedUnitPrice", 8));
    expect(result.current.lines[0].quantity).toBe(3);
    await waitFor(() => expect(result.current.summary.netSubtotal).toBe(24));
    expect(result.current.summary.vat).toBe(3.6);
    expect(result.current.summary.total).toBe(27.6);
    act(() =>
      result.current.onUpdateLineWarehouse(key, "wh-2", {
        warehouseId: "wh-2",
        warehouseName: "Alterna",
        available: "50",
        reserved: "0",
        canSell: true,
      }),
    );
    expect(result.current.lines[0].warehouseId).toBe("wh-2");
    await act(async () => {
      await result.current.clearForm();
    });
    expect(result.current.lines).toEqual([]);
    expect(result.current.payments).toEqual([]);
  });
  it("does not create or authorize twice when confirmation is called before React rerenders", async () => {
    const { result } = await setup();
    await act(async () => {
      await result.current.addLineWithItem(item("A"));
    });
    act(() => result.current.form.setValue("customerId", "customer"));
    await waitFor(() => expect(result.current.summary.status).toBe("ready"));
    act(() => {
      result.current.form.setValue("payments", [
        {
          _key: 1,
          paymentMethodId: "cash",
          amount: result.current.summary.total ?? 0,
        },
      ]);
      result.current.setCashReceivedInput("20");
    });
    act(() => result.current.setCashReceivedInput("1"));
    expect(result.current.canEmit).toBe(false);
    const applied = result.current.payments[0].amount;
    act(() =>
      result.current.setCashReceivedInput(String(result.current.summary.total)),
    );
    expect(result.current.canEmit).toBe(true);
    expect(result.current.cashChange).toBe(0);
    act(() => result.current.setCashReceivedInput("20"));
    expect(result.current.payments[0].amount).toBe(applied);
    expect(result.current.cashChange).toBeCloseTo(20 - applied, 2);
    await waitFor(() => expect(result.current.canEmit).toBe(true));
    await act(async () => {
      await Promise.all([
        result.current.confirmIssue(),
        result.current.confirmIssue(),
      ]);
    });
    expect(
      vi.mocked(apiPost).mock.calls.filter(([url]) => url === "/api/v1/sales"),
    ).toHaveLength(1);
    expect(
      vi
        .mocked(apiPost)
        .mock.calls.filter(([url]) => url.includes("/authorize")),
    ).toHaveLength(1);
    const create = vi
      .mocked(apiPost)
      .mock.calls.find(([url]) => url === "/api/v1/sales")!;
    expect(create[1]).toMatchObject({
      payments: [{ amount: applied, tenderedAmount: 20 }],
    });
  });

  // SALES-POS-WORKSPACE-01: el POS ya no es dueño del historial — no lo consulta al iniciar; la
  // anulación informa su resultado para que la página navegue (o conserve el documento si falla).
  const isInvoiceListRequest = (url: unknown) => typeof url === "string" && /^\/api\/v1\/sales(\?|$)/.test(url);

  it("al iniciar el POS no se consulta el listado de facturas", async () => {
    await setup();
    expect(vi.mocked(apiGet).mock.calls.filter(([url]) => isInvoiceListRequest(url))).toHaveLength(0);
  });

  it("anulación exitosa devuelve true sin reiniciar ni consultar el listado", async () => {
    const { result } = await setup();
    vi.spyOn(salesService, "getById").mockResolvedValue(savedInvoice("Authorized"));
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    const cancel = vi.spyOn(salesService, "cancel").mockResolvedValue(undefined as never);

    let cancelled: boolean | undefined;
    await act(async () => { cancelled = await result.current.handleCancel("Error de digitación"); });

    expect(cancelled).toBe(true);
    expect(cancel).toHaveBeenCalledWith("inv-1", "Error de digitación");
    expect(result.current.saveError).toBeNull();
    expect(vi.mocked(apiGet).mock.calls.filter(([url]) => isInvoiceListRequest(url))).toHaveLength(0);
  });

  it("anulación fallida devuelve false, conserva el documento y muestra el error existente", async () => {
    const { result } = await setup();
    vi.spyOn(salesService, "getById").mockResolvedValue(savedInvoice("Authorized"));
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    vi.spyOn(salesService, "cancel").mockRejectedValue(new Error("500"));

    let cancelled: boolean | undefined;
    await act(async () => { cancelled = await result.current.handleCancel("Error de digitación"); });

    expect(cancelled).toBe(false);
    expect(result.current.editing?.id).toBe("inv-1");
    expect(result.current.saveError?.title).toBe("No se pudo anular la factura.");
    expect(result.current.saving).toBe(false);
  });
});


describe("bodega predeterminada al iniciar y reiniciar ventas", () => {
  it.each([
    ["caja tiene prioridad", "wh-1", "wh-2", "wh-1"],
    ["solo caja", "wh-1", null, "wh-1"],
    ["fallback de sucursal", null, "wh-2", "wh-2"],
    ["sin configuración", null, null, ""],
  ])("%s: reset y Nueva venta restauran la misma política", async (_name, cashId, branchId, expected) => {
    cashWarehouseId = cashId;
    branchWarehouseId = branchId;
    const { result } = renderHook(() => useSalesPage());
    await waitFor(() => expect(result.current.warehouses).toHaveLength(2));
    expect(result.current.selectedWarehouseId).toBe(expected);
    await waitFor(() => expect(useUnsavedChangesGuard).toHaveBeenLastCalledWith(false));

    act(() => result.current.setSelectedWarehouseId("manual-warehouse"));
    expect(result.current.selectedWarehouseId).toBe("manual-warehouse");
    expect(useUnsavedChangesGuard).toHaveBeenLastCalledWith(true);
    await act(async () => { await result.current.resetForm(); });
    expect(result.current.selectedWarehouseId).toBe(expected);
    expect(useUnsavedChangesGuard).toHaveBeenLastCalledWith(false);

    act(() => result.current.setSelectedWarehouseId("manual-warehouse"));
    await act(async () => { result.current.startNewSale(); });
    await waitFor(() => expect(result.current.selectedWarehouseId).toBe(expected));
    expect(result.current.issuePhase).toBe("idle");
    expect(useUnsavedChangesGuard).toHaveBeenLastCalledWith(false);
  });
});

// SALES-INDEPENDENT-LINES-01 — "Nueva línea" omite la consolidación solo en la siguiente
// incorporación exitosa; "Normal" (default) conserva findMergeableLineIndex intacto.
describe("SALES-INDEPENDENT-LINES-01: incorporación voluntaria de líneas independientes", () => {
  it("Normal consolida el reescaneo; Nueva línea crea una línea idéntica independiente y vuelve a Normal", async () => {
    const { result } = await setup();
    expect(result.current.lineAddMode).toBe("normal");
    await act(async () => {
      await result.current.addLineWithItem(item("A"));
      await result.current.addLineWithItem(item("A"));
    });
    expect(result.current.lines).toHaveLength(1);
    expect(result.current.lines[0].quantity).toBe(2);
    const focusBefore = result.current.productSearchFocusKey;

    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.addLineWithItem(item("A")); });

    expect(result.current.lines).toHaveLength(2);
    const [first, second] = result.current.lines;
    expect(second).toMatchObject({
      itemId: "A", quantity: 1, unitPrice: first.unitPrice, vatCode: first.vatCode,
      warehouseId: first.warehouseId, packagingLevelId: first.packagingLevelId,
    });
    expect(second._key).not.toBe(first._key);
    expect(result.current.lineAddMode).toBe("normal");
    expect(result.current.productSearchFocusKey).toBeGreaterThan(focusBefore);

    // De vuelta en Normal: el siguiente escaneo consolida con las reglas de siempre.
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    expect(result.current.lines.map((l) => l.quantity)).toEqual([3, 1]);
  });

  it("conserva Nueva línea ante un precio rechazado o una incorporación sin bodega", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.setLineAddMode("newLine"));
    vi.spyOn(salesItemPricingService, "get").mockRejectedValueOnce(new Error("offline"));
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    expect(result.current.lines).toHaveLength(1);
    expect(result.current.lineAddMode).toBe("newLine");

    act(() => result.current.handleWarehouseChange(""));
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    expect(result.current.lines).toHaveLength(1);
    expect(result.current.lineAddMode).toBe("newLine");

    act(() => result.current.handleWarehouseChange("wh-1"));
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    expect(result.current.lines).toHaveLength(2);
    expect(result.current.lineAddMode).toBe("normal");
  });

  it("incorporaciones concurrentes: solo una consume Nueva línea, la otra consolida", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => {
      await Promise.all([
        result.current.addLineWithItem(item("A")),
        result.current.addLineWithItem(item("A")),
      ]);
    });
    expect(result.current.lines.map((l) => l.quantity)).toEqual([2, 1]);
    expect(new Set(result.current.lines.map((l) => l._key)).size).toBe(2);
    expect(result.current.lineAddMode).toBe("normal");
  });

  it("la incorporación fallida no libera el modo para que otra concurrente lo duplique", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.setLineAddMode("newLine"));
    vi.spyOn(salesItemPricingService, "get").mockRejectedValueOnce(new Error("offline"));
    await act(async () => {
      await Promise.all([
        result.current.addLineWithItem(item("A")), // reclama y falla
        result.current.addLineWithItem(item("A")), // consolida
      ]);
    });
    expect(result.current.lines.map((l) => l.quantity)).toEqual([2]);
    expect(result.current.lineAddMode).toBe("newLine");
  });

  it("cancelar, limpiar o abrir otra factura restablecen Normal", async () => {
    const { result } = await setup();
    act(() => result.current.setLineAddMode("newLine"));
    act(() => result.current.setLineAddMode("normal"));
    expect(result.current.lineAddMode).toBe("normal");

    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.clearForm(); });
    expect(result.current.lineAddMode).toBe("normal");

    act(() => result.current.setLineAddMode("newLine"));
    vi.spyOn(salesService, "getById").mockResolvedValue({
      id: "inv-1", status: "Authorized", customerId: "c", customerName: "C", customerTaxId: "1",
      customerIdentificationType: "04", customerEmail: null, customerAddress: null, issueDate: "2026-12-23",
      dueDate: null, notes: null, paymentTermId: null, docTypeCode: "01", sriPaymentMethodCode: "01",
      payments: [], paymentSchedule: [], isPaymentScheduleManual: false, pricingTraceabilityVersion: 1,
      totalWithoutTaxes: 0, taxSummary: [], lines: [],
    } as never);
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    expect(result.current.lineAddMode).toBe("normal");
  });

  it("líneas independientes se editan por separado y se guardan y recuperan como líneas distintas", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    const [k1, k2] = result.current.lines.map((l) => l._key);
    act(() => result.current.updateLine(k2, "quantity", 4));
    act(() => result.current.updateLine(k2, "discountPct", 10));
    expect(result.current.lines[0]).toMatchObject({ _key: k1, quantity: 1, discountPct: 0 });
    expect(result.current.lines[1]).toMatchObject({ _key: k2, quantity: 4, discountPct: 10 });

    act(() => result.current.form.setValue("customerId", "customer"));
    await waitFor(() => expect(result.current.summary.status).toBe("ready"));
    act(() => {
      result.current.form.setValue("payments", [
        { _key: 1, paymentMethodId: "cash", amount: result.current.summary.total ?? 0 },
      ]);
      result.current.setCashReceivedInput("1000");
    });
    await waitFor(() => expect(result.current.canEmit).toBe(true));
    await act(async () => { await result.current.confirmIssue(); });
    const create = vi.mocked(apiPost).mock.calls.find(([url]) => url === "/api/v1/sales");
    const sent = (create?.[1] as { lines: { itemId: string; quantity: number; discountPct: number }[] }).lines;
    expect(sent).toHaveLength(2);
    expect(sent.map((l) => [l.itemId, l.quantity, l.discountPct])).toEqual([["A", 1, 0], ["A", 4, 10]]);

    const detail = (quantity: number) => ({
      itemId: "A", warehouseId: "wh-1", description: "A — A", quantity, unitPrice: 10, vatCode: "10",
      discountPct: 0, iceCode: null, notes: null, packagingLevelId: null, uomCode: "UNIT", baseUomCode: "UNIT",
      conversionFactor: 1, snapshotSku: "A", snapshotItemName: "A", listPriceAtSale: 10, priceListName: null,
      pricingSource: "BaseSalePrice", priceListId: null, selectionSource: null, warehouseName: "Principal",
    });
    vi.spyOn(salesService, "getById").mockResolvedValue({
      id: "inv-1", status: "Authorized", customerId: "c", customerName: "C", customerTaxId: "1",
      customerIdentificationType: "04", customerEmail: null, customerAddress: null, issueDate: "2026-12-23",
      dueDate: null, notes: null, paymentTermId: null, docTypeCode: "01", sriPaymentMethodCode: "01",
      payments: [], paymentSchedule: [], isPaymentScheduleManual: false, pricingTraceabilityVersion: 1,
      totalWithoutTaxes: 0, taxSummary: [], lines: [detail(1), detail(1)],
    } as never);
    await act(async () => { await result.current.loadForEdit("inv-1"); });
    expect(result.current.lines).toHaveLength(2);
    expect(result.current.lines.map((l) => l.quantity)).toEqual([1, 1]);
  });
});

// SALES-STOCK-ACCUMULATED-PRECHECK-01 — una sola disponibilidad acumulada, sea cual sea el modo.
describe("SALES-STOCK-ACCUMULATED-PRECHECK-01: stock acumulado en el hook real", () => {
  it("líneas Normal y Nueva línea del mismo producto y bodega comparten la disponibilidad", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.addLineWithItem(item("A")); });
    const [k1, k2] = result.current.lines.map((l) => l._key);
    act(() => { result.current.updateLine(k1, "quantity", 60); result.current.updateLine(k2, "quantity", 50); });

    // Cada línea cabe en las 100 disponibles; juntas (110) no.
    expect(result.current.lineIssues.filter((i) => i.column === "stock").map((i) => i.key)).toEqual([k1, k2]);
    expect(result.current.stockShortages.get(k1)).toMatchObject({ available: "100", demand: "110", lineCount: 2 });
    expect(result.current.hasInsufficientStock).toBe(true);
    expect(result.current.canEmit).toBe(false);

    act(() => result.current.updateLine(k2, "quantity", 40));
    expect(result.current.lineIssues.some((i) => i.column === "stock")).toBe(false);
    expect(result.current.hasInsufficientStock).toBe(false);

    act(() => result.current.updateLine(k2, "quantity", 41));
    expect(result.current.hasInsufficientStock).toBe(true);
    act(() => result.current.removeLine(k1));
    expect(result.current.hasInsufficientStock).toBe(false);
  });

  // ── Corrección final: un único snapshot de disponibilidad por (producto, bodega) ──
  const stocked = (available: string) => ({ ...item("A"), availableStock: available });
  const row = (warehouseId: string, warehouseName: string, available: string) =>
    ({ warehouseId, warehouseName, canSell: true, reserved: "0", available });
  const stockOf = (r: { current: ReturnType<typeof useSalesPage> }) =>
    r.current.lines.map((l) => [l.warehouseId, l._stockQty ?? null]);

  it("la disponibilidad más reciente se aplica a todo el grupo: 10 y luego 7 → ambas comparten 7", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.addLineWithItem(stocked("7")); });
    expect(stockOf(result)).toEqual([["wh-1", "7"], ["wh-1", "7"]]);
    act(() => result.current.updateLine(result.current.lines[0]._key, "quantity", 7));
    expect(result.current.stockShortages.get(result.current.lines[1]._key))
      .toMatchObject({ available: "7", demand: "8", lineCount: 2 });
  });

  it("el reescaneo Normal actualiza disponibilidad y demanda del grupo", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    await act(async () => { await result.current.addLineWithItem(stocked("3")); });
    expect(result.current.lines.map((l) => [l.quantity, l._stockQty])).toEqual([[2, "3"]]);
    await act(async () => { await result.current.addLineWithItem(stocked("2")); });
    expect(result.current.stockShortages.get(result.current.lines[0]._key)).toMatchObject({ available: "2", demand: "3" });
  });

  // INVENTORY-AVAILABILITY-SSOT-01 — el buscador ya trae la disponibilidad (0 si no hay registro).
  it("stock cero del buscador se conserva como dato y los escaneos no consultan disponibilidad", async () => {
    const { result } = await setup();
    const availability = vi.spyOn(stockLookupFacade, "getWarehouseAvailability");
    await act(async () => {
      await result.current.addLineWithItem(stocked("0"));
      await result.current.addLineWithItem(stocked("0"));
    });
    act(() => result.current.setLineAddMode("newLine"));
    await act(async () => { await result.current.addLineWithItem(stocked("0")); });
    expect(stockOf(result)).toEqual([["wh-1", "0"], ["wh-1", "0"]]);
    // La unidad base que rotula el stock sale del mismo resultado del buscador (sin HTTP).
    expect(result.current.lines.map((l) => l._baseUomAbbrev)).toEqual(["UNIT", "UNIT"]);
    expect(result.current.stockShortages.get(result.current.lines[0]._key))
      .toMatchObject({ available: "0", demand: "3", lineCount: 2 });
    expect(availability).not.toHaveBeenCalled();
  });

  it("cambiar la bodega de una línea sincroniza el grupo destino sin tocar otras bodegas; sin dato invalida", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    for (let i = 0; i < 2; i++) {
      act(() => result.current.setLineAddMode("newLine"));
      await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    }
    const [k1, k2, k3] = result.current.lines.map((l) => l._key);
    act(() => result.current.onUpdateLineWarehouse(k3, "wh-2", row("wh-2", "Alterna", "5")));
    act(() => result.current.onUpdateLineWarehouse(k2, "wh-2", row("wh-2", "Alterna", "4")));
    expect(stockOf(result)).toEqual([["wh-1", "10"], ["wh-2", "4"], ["wh-2", "4"]]);
    expect(result.current.lines[1]._stockWarehouse).toBe("Alterna");

    act(() => result.current.onUpdateLineWarehouse(k1, "wh-2"));
    expect(result.current.lines[0]).toMatchObject({ warehouseId: "wh-2", _stockQty: undefined, _stockWarehouse: undefined });
    expect(result.current.stockShortages.size).toBe(0); // grupo con dato incompleto: no se estima
  });

  it("reabrir y la cascada de bodega consultan una sola vez por producto y distribuyen por bodega", async () => {
    const { result } = await setup();
    const detail = (warehouseId: string) => ({
      itemId: "beer", warehouseId, description: "PILSENER", quantity: 1, unitPrice: 2, vatCode: "10",
      discountPct: 0, iceCode: null, notes: null, packagingLevelId: null, uomCode: "19", baseUomCode: "19",
      conversionFactor: 1, snapshotSku: "B", snapshotItemName: "PILSENER", listPriceAtSale: 2,
      priceListName: null, pricingSource: "BaseSalePrice", priceListId: null, selectionSource: null, warehouseName: null,
    });
    vi.spyOn(salesService, "getById").mockResolvedValue({
      id: "inv-1", status: "Draft", customerId: "c", customerName: "C", customerTaxId: "1",
      customerIdentificationType: "04", customerEmail: null, customerAddress: null, issueDate: "2026-12-23",
      dueDate: null, notes: null, paymentTermId: null, docTypeCode: "01", sriPaymentMethodCode: "01",
      payments: [], paymentSchedule: [], isPaymentScheduleManual: false, pricingTraceabilityVersion: 1,
      totalWithoutTaxes: 0, taxSummary: [], lines: [detail("wh-1"), detail("wh-1"), detail("wh-2")],
    } as never);
    const stock = vi.spyOn(stockLookupFacade, "getWarehouseAvailability")
      .mockResolvedValue([row("wh-1", "Principal", "10"), row("wh-2", "Alterna", "3")]);

    await act(async () => { await result.current.loadForEdit("inv-1"); });
    await waitFor(() => expect(stockOf(result)).toEqual([["wh-1", "10"], ["wh-1", "10"], ["wh-2", "3"]]));
    expect(stock).toHaveBeenCalledTimes(1);

    await act(async () => { result.current.handleWarehouseChange("wh-2"); });
    await waitFor(() => expect(stockOf(result)).toEqual([["wh-2", "3"], ["wh-2", "3"], ["wh-2", "3"]]));
    expect(stock).toHaveBeenCalledTimes(2);
  });

  it("una respuesta anterior no sobrescribe un dato más reciente ni alcanza a otra factura", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    let resolve!: (rows: ItemWarehouseAvailabilityDto[]) => void;
    vi.spyOn(stockLookupFacade, "getWarehouseAvailability")
      .mockImplementation(() => new Promise((done) => { resolve = done; }));
    act(() => result.current.handleWarehouseChange("wh-1")); // consulta pendiente
    await act(async () => { await result.current.addLineWithItem(stocked("6")); }); // dato más reciente
    await act(async () => { resolve([row("wh-1", "Principal", "99")]); });
    expect(stockOf(result)).toEqual([["wh-1", "6"]]);

    act(() => result.current.handleWarehouseChange("wh-1"));
    await act(async () => { await result.current.clearForm(); });
    await act(async () => { await result.current.addLineWithItem(stocked("4")); });
    await act(async () => { resolve([row("wh-1", "Principal", "99")]); });
    expect(stockOf(result)).toEqual([["wh-1", "4"]]);
  });

  it("si la consulta falla no fabrica existencias ni conserva las de otra bodega", async () => {
    const { result } = await setup();
    await act(async () => { await result.current.addLineWithItem(stocked("10")); });
    vi.spyOn(stockLookupFacade, "getWarehouseAvailability").mockRejectedValue(new Error("503"));
    await act(async () => { result.current.handleWarehouseChange("wh-2"); });
    expect(result.current.lines[0]).toMatchObject({ warehouseId: "wh-2", _stockQty: undefined });
    expect(result.current.hasInsufficientStock).toBe(false);
  });
});
