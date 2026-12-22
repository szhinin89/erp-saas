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
    act(() => result.current.openIssueFlow());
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
    act(()=> result.current.openIssueFlow());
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
    act(() => result.current.openIssueFlow());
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
