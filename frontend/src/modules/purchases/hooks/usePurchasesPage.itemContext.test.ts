// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { renderHook, waitFor, act, cleanup } from "@testing-library/react";
import React from "react";
import { I18nProvider } from "../../../i18n/i18n";
import { useActiveBranchStore } from "../../../store/activeBranchStore";
import { usePurchasesPage } from "./usePurchasesPage";
import { purchaseService, type PurchaseInvoiceDto, type PurchaseItemContextDto } from "../api/purchaseService";
import { businessPartnerLookupFacade } from "../../masterData/facades/businessPartnerLookupFacade";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import type { SupplierPickerRow } from "../../masterData/facades/supplierPickerFacade";

/**
 * INVENTORY-AVAILABILITY-SSOT-05 — vigencia del contexto comercial de la línea: solo la consulta
 * vigente (producto, bodega efectiva, proveedor, documento) se aplica; las respuestas fuera de orden,
 * de líneas eliminadas o de documentos anteriores se descartan, y nunca quedan lecturas de otra bodega.
 */

vi.mock("../api/purchaseService", () => ({
  purchaseService: {
    // ADR-053 §21 — doble de la vista previa de líneas del servidor.
    previewLines: vi.fn(async (inputs: import("../api/purchaseService").PurchaseLinePreviewInput[]) =>
      (await import("../test/fakePurchaseLinePreview")).fakePreviewLines(inputs)),
    list: vi.fn(),
    getById: vi.fn(),
    getByAccessKey: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    applyDiscount: vi.fn(),
    recalculate: vi.fn(),
    replaceCostDistribution: vi.fn(),
    removeCostDistribution: vi.fn(),
    confirm: vi.fn(),
    cancel: vi.fn(),
    retentionPreview: vi.fn(),
    getItemContext: vi.fn(),
    supplierReport: vi.fn(),
    getTaxSummaries: vi.fn(),
  },
}));

vi.mock("../../retentions/facades/purchaseRetentionFacade", () => ({
  purchaseRetentionFacade: {
    getForPurchase: vi.fn().mockResolvedValue(null),
    getElectronicXmlBlob: vi.fn(),
    getRidePdfBlob: vi.fn(),
  },
  SRI_ANNULMENT_REQUIRED_CODE: "ELECTRONIC_DOCUMENT_REQUIRES_SRI_ANNULMENT",
}));

vi.mock("../../emissionPoints/facades/emissionPointLookupFacade", () => ({
  emissionPointLookupFacade: { list: vi.fn().mockResolvedValue([]) },
}));

vi.mock("../../../lib/download", () => ({ downloadBlob: vi.fn() }));

vi.mock("../../../access/usePermissionsUi", () => ({ usePermissionsUi: vi.fn() }));

vi.mock("../api/purchaseReceptionService", () => ({
  purchaseReceptionService: {
    importTxt: vi.fn(),
    downloadXml: vi.fn(),
    getXmlView: vi.fn(),
    getLineMatch: vi.fn(),
    createDraft: vi.fn(),
  },
}));

vi.mock("../../items/facades/itemLookupFacade", () => ({
  itemLookupFacade: {
    search: vi.fn().mockResolvedValue({ items: [], total: 0 }),
    getById: vi.fn(),
  },
}));

vi.mock("../../items/facades/itemTypeLookupFacade", () => ({
  useItemTypeOptions: () => ({ data: [], loading: false, error: null }),
}));

vi.mock("../../masterData/facades/businessPartnerLookupFacade", () => ({
  businessPartnerLookupFacade: { getBusinessPartner: vi.fn() },
}));

vi.mock("../../masterData/facades/businessPartnerPurchaseSettingsFacade", () => ({
  businessPartnerPurchaseSettingsFacade: {
    getPurchaseSettings: vi.fn().mockResolvedValue(null),
  },
}));

vi.mock("../../inventory/facades/warehouseLookupFacade", () => ({
  warehouseLookupFacade: { list: vi.fn().mockResolvedValue([]) },
}));

vi.mock("../../masterData/facades/paymentTermLookupFacade", () => ({
  paymentTermLookupFacade: { list: vi.fn().mockResolvedValue([]), getById: vi.fn() },
}));

vi.mock("../../items/facades/sriLookupFacade", () => ({
  sriLookupFacade: {
    docTypes: vi
      .fn()
      .mockResolvedValue([{ code: "01", name: "Factura", shortName: "FAC", isElectronic: true }]),
    uoms: vi.fn().mockResolvedValue([]),
    vatRates: vi.fn().mockResolvedValue([]),
    iceRates: vi.fn().mockResolvedValue([]),
    retentionCodes: vi.fn().mockResolvedValue([]),
    taxSupportCodes: vi.fn().mockResolvedValue([]),
    paymentMethods: vi.fn().mockResolvedValue([]),
    idTypes: vi.fn().mockResolvedValue([]),
    supplierTypes: vi.fn().mockResolvedValue([]),
    taxRegimes: vi.fn().mockResolvedValue([]),
  },
}));


const baseContext: PurchaseItemContextDto = {
  itemId: "item-1", sku: "A1", shortName: "ARROZ", description: "ARROZ 1KG", baseUomCode: "UNIT",
  participatesInInventory: true,
  packagingLevels: [{ id: "box", name: "CAJA x12", baseQuantity: 12, uomCode: "BOX", isBaseUnit: false, isPurchaseDefault: true }],
  supplierCode: null, currentStock: "10", availableStock: "10", reservedStock: "0", averageCost: 1, lastPurchaseCost: 1,
  pvp: 3, previousPrice: 0, maxDiscountPercent: 0, purchaseVatCode: "4", vatPercent: 15, exciseTaxCode: null,
  icePercent: 0, hasVat: true, hasIce: false, costMargin: 0, costMarginPercent: 0,
};
const context = (over: Partial<PurchaseItemContextDto>): PurchaseItemContextDto => ({ ...baseContext, ...over });

function deferred<T>() {
  let resolve!: (v: T) => void;
  let reject!: (e: unknown) => void;
  const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

/** Cola de respuestas controladas de getItemContext, en el orden de las llamadas. */
function queueContexts() {
  const pending: ReturnType<typeof deferred<PurchaseItemContextDto>>[] = [];
  vi.mocked(purchaseService.getItemContext).mockImplementation(() => {
    const d = deferred<PurchaseItemContextDto>();
    pending.push(d);
    return d.promise;
  });
  return pending;
}

function buildInvoice(overrides: Partial<PurchaseInvoiceDto> = {}): PurchaseInvoiceDto {
  return {
    id: "purchase-1", supplierId: "supplier-1", supplierName: "Proveedor Uno", supplierTaxId: "0999999999001",
    docTypeCode: "01", invoiceNumber: "001-001-000000123", issueDate: "2026-10-01", accessKey: null,
    authorizationNumber: null, authorizationDate: null, taxSupportCode: null, sriPaymentMethodCode: null,
    sriPaymentMethodName: null, currencyCode: "USD", exchangeRate: 1, purchaseOrderId: null, purchaseOrderNumber: null,
    globalWarehouseId: "wh-1", paymentTermId: "term-1", paymentTermName: "Contado", paymentTermInstallments: 1,
    paymentTermDaysBetween: 0, creditTermDays: 0, dueDate: null, notes: null, status: "Draft", cancelReason: null,
    cancelledAt: null, cancelledBy: null, subtotal: 20, totalDiscount: 0, totalIce: 0, totalVat: 3, totalFreight: 0,
    totalOtherCosts: 0, grandTotal: 23, totalIrbpnr: 0,
    lines: [{ id: "line-1", itemId: "item-1", description: "ARROZ 1KG", quantity: 10, unitPrice: 2, vatCode: "4",
      discountPct: 0, iceCode: null, warehouseId: "wh-1", notes: null }] as unknown as PurchaseInvoiceDto["lines"],
    paymentSchedules: [], createdAt: "2026-10-01T10:00:00Z", updatedAt: null,
    ...overrides,
  };
}

function wrapper({ children }: { children: React.ReactNode }) {
  return React.createElement(I18nProvider, null, children);
}

afterEach(cleanup);

beforeEach(() => {
  vi.clearAllMocks();
  useActiveBranchStore.setState({ branch: { id: "branch-1", name: "Matriz", isMainBranch: true } });
  vi.mocked(purchaseService.list).mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 25 });
  vi.mocked(purchaseService.getItemContext).mockResolvedValue(baseContext);
  vi.mocked(businessPartnerLookupFacade.getBusinessPartner).mockResolvedValue({
    id: "supplier-2", identificationNumber: "0999999999001", legalName: "Proveedor Dos", tradeName: null,
    isActive: true, roles: [],
  } as unknown as Awaited<ReturnType<typeof businessPartnerLookupFacade.getBusinessPartner>>);
  vi.mocked(usePermissionsUi).mockReturnValue({
    canShow: () => true, has: () => true, isAdminRole: false,
  } as unknown as ReturnType<typeof usePermissionsUi>);
});

/** Compra cargada con su contexto inicial ya aplicado (bodega wh-1, existencia 10). */
async function setupLoaded(overrides: Partial<PurchaseInvoiceDto> = {}) {
  vi.mocked(purchaseService.getById).mockResolvedValue(buildInvoice(overrides));
  const { result, unmount } = renderHook(() => usePurchasesPage(), { wrapper });
  await act(async () => { await result.current.loadForEdit("purchase-1"); });
  await waitFor(() => expect(result.current.lines[0]?.context?.currentStock).toBe("10"));
  return { result, unmount, key: result.current.lines[0]._key };
}

const line = (result: { current: ReturnType<typeof usePurchasesPage> }) => result.current.lines[0];

describe("INVENTORY-AVAILABILITY-SSOT-05 — vigencia del contexto de línea", () => {
  it("cambio rápido de bodega: la respuesta anterior que llega tarde no pisa la vigente", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.updateLineWarehouse(key, "wh-3"));
    expect(line(result)._contextLoading).toBe(true);
    expect(line(result)._contextStale).toBe(true);

    await act(async () => pending[1].resolve(context({ currentStock: "3", availableStock: "-2", reservedStock: "5" })));
    await act(async () => pending[0].resolve(context({ currentStock: "99", availableStock: "99" })));

    expect(line(result).context?.currentStock).toBe("3");
    expect(line(result).context?.availableStock).toBe("-2");
    expect(line(result)._contextLoading).toBe(false);
    expect(line(result)._contextStale).toBeUndefined();
  });

  it("error de la consulta vigente: no conserva existencias ni costos de la bodega anterior", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.updateLineWarehouse(key, "wh-3"));

    await act(async () => pending[0].resolve(context({ currentStock: "99" })));
    expect(line(result)._contextLoading).toBe(true);
    await act(async () => pending[1].reject(new Error("network")));

    expect(line(result)._contextLoading).toBe(false);
    expect(line(result)._contextStale).toBe(true);
    // Los datos del ítem (presentaciones, IVA) siguen valiendo: el producto no cambió.
    expect(line(result).context?.packagingLevels).toHaveLength(1);
  });

  it("error de una consulta anterior después del éxito vigente: se descarta", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.updateLineWarehouse(key, "wh-3"));

    await act(async () => pending[1].resolve(context({ currentStock: "7" })));
    await act(async () => pending[0].reject(new Error("late")));

    expect(line(result).context?.currentStock).toBe("7");
    expect(line(result)._contextStale).toBeUndefined();
  });

  it("cambio rápido de producto: nunca aplica el contexto del producto anterior", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLine(key, "itemId", "item-2"));
    act(() => void result.current.fetchItemContext(key, "item-2", "wh-1"));
    // Otro producto: el contexto del anterior se descarta de inmediato (presentaciones incluidas).
    expect(line(result).context).toBeUndefined();
    act(() => result.current.updateLine(key, "itemId", "item-3"));
    act(() => void result.current.fetchItemContext(key, "item-3", "wh-1"));

    await act(async () => pending[1].resolve(context({ itemId: "item-3", currentStock: "4" })));
    await act(async () => pending[0].resolve(context({ itemId: "item-2", currentStock: "50" })));

    expect(line(result).context?.itemId).toBe("item-3");
    expect(line(result).context?.currentStock).toBe("4");
  });

  it("cambio de proveedor: reconsulta con el nuevo y descarta la respuesta del anterior", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    await act(async () => {
      await result.current.handleSupplierChange({ id: "supplier-2" } as SupplierPickerRow);
    });
    expect(purchaseService.getItemContext).toHaveBeenLastCalledWith("item-1", "wh-2", "supplier-2");

    await act(async () => pending[1].resolve(context({ supplierCode: "NUEVO", currentStock: "2" })));
    await act(async () => pending[0].resolve(context({ supplierCode: "VIEJO", currentStock: "90" })));

    expect(line(result).context?.supplierCode).toBe("NUEVO");
    expect(line(result).context?.currentStock).toBe("2");
  });

  it("línea eliminada durante la consulta: la respuesta no la recrea ni toca otras líneas", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.removeLine(key));

    await act(async () => pending[0].resolve(context({ currentStock: "5" })));
    expect(result.current.lines).toHaveLength(0);
  });

  it("cambio de documento durante la consulta: no se aplica a la línea con la misma clave", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.resetForm());
    act(() => result.current.addLine());
    expect(line(result)._key).toBe(key);

    await act(async () => pending[0].resolve(context({ currentStock: "5" })));
    expect(line(result).context).toBeUndefined();
    expect(line(result)._contextLoading).toBeUndefined();
  });

  it("pantalla desmontada durante la consulta: la respuesta se descarta sin errores", async () => {
    const { result, key, unmount } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    unmount();
    await act(async () => pending[0].resolve(context({ currentStock: "5" })));
    expect(pending).toHaveLength(1);
  });

  it("quitar la bodega: invalida las lecturas sin consultar y descarta la consulta en curso", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.applyGlobalWarehouse(""));
    expect(pending).toHaveLength(1);
    expect(line(result)._contextLoading).toBe(false);
    expect(line(result)._contextStale).toBe(true);

    await act(async () => pending[0].resolve(context({ currentStock: "5" })));
    expect(line(result)._contextStale).toBe(true);
    expect(line(result).context?.currentStock).toBe("10");
  });

  it("conserva cantidad, presentación y costo editados mientras llega el contexto", async () => {
    const { result, key } = await setupLoaded();
    const pending = queueContexts();
    act(() => result.current.updateLineWarehouse(key, "wh-2"));
    act(() => result.current.updateLine(key, "quantity", 4));
    act(() => result.current.updateLine(key, "unitPrice", 2.75));
    act(() => result.current.updateLine(key, "packagingLevelId", "box"));

    await act(async () => pending[0].resolve(context({ currentStock: "6" })));
    expect(line(result)).toMatchObject({ quantity: 4, unitPrice: 2.75, packagingLevelId: "box", warehouseId: "wh-2" });
    expect(line(result).context?.currentStock).toBe("6");
  });
});
