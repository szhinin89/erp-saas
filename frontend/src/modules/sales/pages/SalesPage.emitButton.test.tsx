// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { screen, cleanup, fireEvent, within } from "@testing-library/react";
import { renderSalesUi as render } from "../test/renderSalesUi";
import { MemoryRouter } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";
import type { SalesInvoiceDto } from "../api/salesService";
import type { PaymentMethodDto } from "../api/paymentMethodService";

// ── Mocks de componentes pesados: esta suite prueba únicamente la migración
// de la acción principal «Cobrar (F8)» y su checkout (SALES-DS-CTA-11, ZH-COLLECTION-01 C03). ──
vi.mock("../components/CustomerPicker", () => ({ CustomerPicker: () => null }));
vi.mock("../components/SalesInvoiceDetailsSection", () => ({
  SalesInvoiceDetailsSection: () => null,
}));
vi.mock("../components/PaymentDetailCapture", () => ({
  PaymentDetailCapture: () => null,
}));
vi.mock("../components/CreditSimulatorCapture", () => ({
  CreditSimulatorCapture: () => null,
}));
vi.mock("../components/QuickCustomerModal", () => ({
  QuickCustomerModal: () => null,
}));
vi.mock("../components/SalesElectronicDiagnosticDrawer", () => ({
  SalesElectronicDiagnosticDrawer: () => null,
}));
vi.mock("../../../components/zh/ZHConfirmModal", () => ({
  ZHConfirmModal: () => null,
  ZHPromptModal: () => null,
}));
vi.mock("../../../components/zh/ZHElectronicEnvironmentBanner", () => ({
  ZHElectronicEnvironmentBanner: () => null,
}));

vi.mock("../../ride/facades/rideGenerationFacade", () => ({
  useRideActions: () => ({
    ridePending: false,
    handleViewRide: vi.fn(),
    handleDownloadRide: vi.fn(),
    handleRegenerateRide: vi.fn(),
  }),
}));

const useSalesPageMock = vi.fn();
vi.mock("../hooks/useSalesPage", () => ({
  useSalesPage: () => useSalesPageMock(),
}));

import { SalesPage } from "./SalesPage";

vi.mock("../../caja/facades/manualCashMovementFacade", () => ({
  ManualCashMovementModal: () => null,
}));


function renderSalesPage() {
  return render(
    <MemoryRouter>
      <SalesPage />
    </MemoryRouter>,
  );
}

function buildInvoice(overrides: Partial<SalesInvoiceDto> = {}): SalesInvoiceDto {
  return {
    id: "inv-1",
    customerId: "cust-1",
    customerName: "Juan Pérez",
    customerTaxId: "1710034065",
    customerIdentificationType: "05",
    customerEmail: null,
    customerAddress: null,
    docTypeCode: "01",
    sriPaymentMethodCode: "01",
    invoiceNumber: "001-001-000000123",
    issueDate: "2026-07-01",
    cashSessionId: "cash-session-1",
    emissionPointId: null,
    emissionType: "Electronic",
    currencyCode: "USD",
    exchangeRate: 1,
    paymentTermId: "pt-1",
    paymentTermName: "Contado",
    paymentTermInstallments: 1,
    paymentTermDaysBetween: 0,
    creditTermDays: 0,
    dueDate: null,
    notes: null,
    status: "Draft",
    electronicStatus: "None",
    accessKey: null,
    authorizationNumber: null,
    authorizationDate: null,
    subtotal: 100,
    totalDiscount: 0,
    totalIce: 0,
    totalVat: 15,
    totalTax: 15,
    grandTotal: 115,
    totalWithoutTaxes: 100,
    taxSummary: [],
    payments: [],
    lines: [],
    paymentSchedule: [],
    isPaymentScheduleManual: false,
    createdAt: "2026-07-01T00:00:00Z",
    updatedAt: null,
    electronicIssueError: null,
    ...overrides,
  };
}

function buildCtx(
  overrides: Partial<SalesPageContext> = {},
): SalesPageContext {
  const base = {
    tab: "nuevo",
    setTab: vi.fn(),
    listItems: [],
    listLoading: false,
    listSearch: "",
    setListSearch: vi.fn(),
    saving: false,
    saveError: null,
    setSaveError: vi.fn(),
    editing: buildInvoice(),
    hasInsufficientStock: false,

    form: {},
    register: vi.fn(),
    control: {},
    errors: {},
    formWatch: { docTypeCode: "", sriPaymentMethodCode: "", customerId: "cust-1" },
    setValue: vi.fn(),
    getValues: vi.fn(),
    reset: vi.fn(),

    lines: [{ itemId: "item-1" }],
    addLineWithItem: vi.fn(),
    removeLine: vi.fn(),
    updateLine: vi.fn(),
    lineKey: 0,
    handleWarehouseChange: vi.fn(),
    onUpdateLineWarehouse: vi.fn(),

    payments: [],
    setInvoicePayments: vi.fn(),
    payKey: 0,
    setPayKey: vi.fn(),
    paymentMethods: [],
    paidTotal: 0,
    paymentOk: true,

    customerProfile: null,
    setCustomerProfile: vi.fn(),
    handleCustomerChange: vi.fn(),

    paymentTermsList: [],
    warehouses: [],
    selectedWarehouseId: null,
    setSelectedWarehouseId: vi.fn(),
    vatRatesMap: {},
    iceRatesMap: {},
    sriDocTypes: [],
    sriPaymentMethods: [],
    sriIdTypes: [],

    hasCashSession: true,
    myCashSession: null,
    manualCashMovement: {
      allowManualMovements: false,
      canRecordManualMovements: false,
      saving: false,
      saveError: null,
      setSaveError: () => {},
      movementForm: { register: () => ({}), formState: { errors: {} } },
      movementTypes: [],
      reasons: [],
      reasonsLoading: false,
      selectedMovementType: null,
      movementModalOpen: false,
      openMovementModal: () => {},
      closeMovementModal: () => {},
      handleRecordMovement: () => {},
    },
    branchName: null,

    isDraft: true,
    readOnly: false,
    fieldDisabled: false,
    canEmit: true,
    cashDue: 0,
    cashInsufficient: false,
    cashReceived: 0,
    cashChange: 0,
    summary: {
      subtotal: 100,
      discount: 0,
      netSubtotal: 100,
      vat: 15,
      ice: 0,
      total: 115,
      taxBreakdown: [],
    },
    grandTotal: 115,
    totalWithoutTaxes: 100,
    taxSummary: [],
    totalDiscount: 0,
    taxBreakdown: [],
    isElectronic: false,
    selectedPt: null,

    fetchList: vi.fn(),
    resetForm: vi.fn(),
    clearForm: vi.fn(),
    loadForEdit: vi.fn(),
    handleCancel: vi.fn(),
    handleGenerateElectronicDocument: vi.fn(),

    issuePhase: "idle",
    issueStepIndex: 0,
    issueResult: null,
    issueError: null,
    xmlDownloading: false,
    productSearchFocusKey: 0,
    closeIssueFlow: vi.fn(),
    confirmIssue: vi.fn(),
    retryIssue: vi.fn(),
    startNewSale: vi.fn(),
    handleDownloadXml: vi.fn(),

    modalCancelReason: false,
    setModalCancelReason: vi.fn(),
    modalNewCustomer: false,
    setModalNewCustomer: vi.fn(),
    modalDetail: false,
    setModalDetail: vi.fn(),
    modalCredit: false,
    setModalCredit: vi.fn(),

    newCustId: "",
    setNewCustId: vi.fn(),
    newCustName: "",
    setNewCustName: vi.fn(),
    newCustIdType: "",
    setNewCustIdType: vi.fn(),
    newCustAddress: "",
    setNewCustAddress: vi.fn(),
    newCustEmail: "",
    setNewCustEmail: vi.fn(),
    newCustPhone: "",
    setNewCustPhone: vi.fn(),
    newCustIsEdit: false,
    newCustSaving: false,
    newCustError: null,
    openNewCustomerModal: vi.fn(),
    openEditCustomerModal: vi.fn(),
    handleSaveQuickCustomer: vi.fn(),

    detailMethodId: null,
    setDetailMethodId: vi.fn(),
    detailMethodType: "None",
    setDetailMethodType: vi.fn(),
    detailMethodName: "",
    setDetailMethodName: vi.fn(),
    detailRows: [],
    setDetailRows: vi.fn(),
    detailKey: 0,
    setDetailKey: vi.fn(),

    creditAmount: 0,
    setCreditAmount: vi.fn(),
    creditRows: [],
    setCreditRows: vi.fn(),
    simulateCreditInstallments: vi.fn(() => []),
  };

  return withPosDerivedCtx({ ...base, ...overrides });
}

const CASH: PaymentMethodDto = {
  id: "pm-cash", code: "01", name: "Efectivo", isActive: true, requiresReference: false,
  isCreditAllowed: false, sortOrder: 1, detailType: "None", affectsPhysicalCash: true,
  accountSource: "PaymentMethodAccount", accountingAccountId: null, sriPaymentMethodCode: null,
};
const CREDIT: PaymentMethodDto = { ...CASH, id: "pm-credit", code: "20", name: "Crédito", isCreditAllowed: true, affectsPhysicalCash: false };

const PAYMENT_BLOCKER = { source: "payment" as const, message: "Complete el cobro en Formas de Cobro." };
const cobrar = () => screen.getByRole("button", { name: /Cobrar \(F8\)/ }) as HTMLButtonElement;
const checkoutDialog = () => screen.queryByRole("dialog", { name: /Cobrar y emitir/ });
const confirmButton = () =>
  within(checkoutDialog()!).getByRole("button", { name: "Confirmar cobro y emitir" }) as HTMLButtonElement;

describe("SalesPage — Cobrar (F8) y checkout transversal (ZH-COLLECTION-01 C03)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it("la acción principal es «Cobrar (F8)» con ZHBtn cta, sin estilos inline, física o electrónica", () => {
    for (const isElectronic of [false, true]) {
      useSalesPageMock.mockReturnValue(buildCtx({ isElectronic }));
      const { container, unmount } = renderSalesPage();
      expect(cobrar().className).toContain("zh-btn--cta");
      expect(cobrar().getAttribute("style")).toBeNull();
      expect(container.querySelector(".sf-bottombar__emit")).toBeNull();
      unmount();
    }
  });

  it("la captura de cobro no se duplica inline: los métodos solo aparecen dentro del checkout", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ paymentMethods: [CASH], canEmit: false, emitBlockers: [PAYMENT_BLOCKER] }));
    renderSalesPage();
    expect(screen.queryByText("Efectivo")).toBeNull();
    fireEvent.click(cobrar());
    const tile = within(checkoutDialog()!).getByText("Efectivo").closest("button")!;
    expect(tile.className).toContain("zh-toggle-tile");
  });

  it("abre con botón o F8 antes de completar el cobro; confirmar queda condicionado a canEmit", () => {
    const ctx = buildCtx({ canEmit: false, emitBlockers: [PAYMENT_BLOCKER] });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    expect(cobrar().disabled).toBe(false);
    fireEvent.keyDown(window, { key: "F8" });
    expect(checkoutDialog()).toBeTruthy();
    expect(confirmButton().disabled).toBe(true);
    fireEvent.click(confirmButton());
    expect(ctx.confirmIssue).not.toHaveBeenCalled();
  });

  it("bloqueantes previos (cliente) impiden abrir el cobro", () => {
    const ctx = buildCtx({ canEmit: false,
      emitBlockers: [{ source: "customer", message: "Seleccione un cliente para comenzar." }, PAYMENT_BLOCKER] });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    expect(cobrar().disabled).toBe(true);
    fireEvent.keyDown(window, { key: "F8" });
    expect(checkoutDialog()).toBeNull();
  });

  it("con canEmit vigente, «Confirmar cobro y emitir» invoca una sola vez el flujo existente", () => {
    const ctx = buildCtx({ canEmit: true, emitBlockers: [] });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    fireEvent.click(cobrar());
    expect(within(checkoutDialog()!).getByText("Esta acción emitirá la factura y no podrá editarse posteriormente.")).toBeTruthy();
    fireEvent.click(confirmButton());
    expect(ctx.confirmIssue).toHaveBeenCalledTimes(1);
  });

  it("Escape desde el resumen regresa a productos sin persistir ni autorizar", () => {
    const ctx = buildCtx({ canEmit: true, emitBlockers: [] });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    fireEvent.click(cobrar());
    fireEvent.keyDown(window, { key: "Escape" });
    expect(checkoutDialog()).toBeNull();
    expect(ctx.confirmIssue).not.toHaveBeenCalled();
    expect(ctx.closeIssueFlow).not.toHaveBeenCalled();
  });

  it("Escape desde la captura de referencia regresa al cobro con un solo modal abierto", () => {
    const ctx = buildCtx({ canEmit: false, emitBlockers: [PAYMENT_BLOCKER], modalDetail: true });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    fireEvent.click(cobrar());
    expect(screen.getAllByRole("dialog")).toHaveLength(1);
    fireEvent.keyDown(window, { key: "Escape" });
    expect(ctx.setModalDetail).toHaveBeenCalledWith(false);
    expect(checkoutDialog()).toBeTruthy();
  });

  it("muestra crédito y anticipos rotulados aparte, sin presentarlos como dinero recibido", () => {
    useSalesPageMock.mockReturnValue(buildCtx({
      canEmit: true, emitBlockers: [], paymentMethods: [CASH, CREDIT],
      payments: [{ _key: 1, paymentMethodId: "pm-credit", amount: 95, reference: null }],
      advanceApplications: [{ customerAdvanceId: "adv-1", amount: 20 }],
    }));
    renderSalesPage();
    fireEvent.click(cobrar());
    const summary = within(checkoutDialog()!).getByLabelText("Resumen del cobro");
    const amount = (label: string) => within(summary).getByText(label).nextElementSibling?.textContent;
    expect(within(checkoutDialog()!).getByText("Aplicado").nextElementSibling?.textContent).toBe("$115.00");
    expect(amount("Anticipos aplicados (no es dinero recibido)")).toBe("$20.00");
    expect(amount("A crédito (cuenta por cobrar)")).toBe("$95.00");
    expect(within(summary).queryByText("Efectivo recibido")).toBeNull();
  });

  it("efectivo: Enter en «Efectivo recibido» confirma solo cuando canEmit lo permite", () => {
    const payments = [{ _key: 1, paymentMethodId: "pm-cash", amount: 115, reference: null }];
    const pending = buildCtx({ paymentMethods: [CASH], payments, cashReceivedInput: "100", canEmit: false,
      emitBlockers: [PAYMENT_BLOCKER] });
    useSalesPageMock.mockReturnValue(pending);
    const { unmount } = renderSalesPage();
    fireEvent.click(cobrar());
    const cash = within(checkoutDialog()!).getByLabelText("Efectivo recibido", { selector: "input" });
    expect(document.activeElement).toBe(cash);
    fireEvent.keyDown(cash, { key: "Enter" });
    expect(pending.confirmIssue).not.toHaveBeenCalled();
    unmount();
    const ready = buildCtx({ paymentMethods: [CASH], payments, cashReceivedInput: "120", canEmit: true, emitBlockers: [] });
    useSalesPageMock.mockReturnValue(ready);
    renderSalesPage();
    fireEvent.click(cobrar());
    const summary = within(checkoutDialog()!).getByLabelText("Resumen del cobro");
    expect(within(summary).getByText("Importe asignado a efectivo").nextElementSibling?.textContent).toBe("$115.00");
    expect(within(checkoutDialog()!).getByText("Vuelto").nextElementSibling?.textContent).toBe("$5.00");
    fireEvent.keyDown(within(checkoutDialog()!).getByLabelText("Efectivo recibido", { selector: "input" }), { key: "Enter" });
    expect(ready.confirmIssue).toHaveBeenCalledTimes(1);
  });

  it("advierte Consumidor Final electrónico y muestra ICE/IRBPNR declarados en el resumen", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ isElectronic: true, isConsumerFinalCustomer: true,
      summary: { subtotal: 6, discount: 0, netSubtotal: 6, vat: 0.99, ice: 0.6, irbpnr: 0.06, total: 7.65,
        taxBreakdown: [] } as unknown as SalesPageContext["summary"] }));
    renderSalesPage();
    fireEvent.click(cobrar());
    const dialog = within(checkoutDialog()!);
    expect(dialog.getByText(/una vez transmitida al SRI/)).toBeTruthy();
    const invoice = within(dialog.getByLabelText("Resumen de la factura"));
    expect(invoice.getByText("ICE").nextElementSibling?.textContent).toBe("$0.60");
    expect(invoice.getByText("IRBPNR").nextElementSibling?.textContent).toBe("$0.06");
    expect(dialog.getAllByText("Total a cobrar")).toHaveLength(1);
    expect(dialog.getByText("Total a cobrar").nextElementSibling?.textContent).toBe("$7.65");
    fireEvent.click(dialog.getByText("Detalle fiscal y cliente"));
    expect(dialog.getByText("Detalle fiscal y cliente").parentElement?.hasAttribute("open")).toBe(true);
  });

  it("sin impuestos especiales ni Consumidor Final no agrega filas ni advertencia", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ isElectronic: true, isConsumerFinalCustomer: false }));
    renderSalesPage();
    fireEvent.click(cobrar());
    const dialog = within(checkoutDialog()!);
    expect(dialog.queryByText(/una vez transmitida al SRI/)).toBeNull();
    expect(dialog.queryByText("ICE")).toBeNull();
    expect(dialog.queryByText("IRBPNR")).toBeNull();
  });

  it("un error de guardado/autorización conserva el checkout y permite corregir y reintentar", () => {
    const setSaveError = vi.fn();
    const ctx = buildCtx({ canEmit: true, emitBlockers: [], setSaveError });
    useSalesPageMock.mockReturnValue(ctx);
    const { rerender } = renderSalesPage();
    fireEvent.click(cobrar());
    fireEvent.click(confirmButton());
    useSalesPageMock.mockReturnValue({ ...ctx, issuePhase: "processing" });
    rerender(<MemoryRouter><SalesPage /></MemoryRouter>);
    expect(checkoutDialog()).toBeNull();
    const saveError = { title: "No se puede emitir la factura.", detail: "Referencia rechazada." };
    useSalesPageMock.mockReturnValue({ ...ctx, saveError, canEmit: false,
      emitBlockers: [{ source: "document", message: saveError.detail }] });
    rerender(<MemoryRouter><SalesPage /></MemoryRouter>);
    const dialog = within(checkoutDialog()!);
    expect(dialog.getByText("Referencia rechazada.")).toBeTruthy();
    expect(confirmButton().disabled).toBe(true);
    fireEvent.click(dialog.getByRole("button", { name: "Revisar y reintentar" }));
    expect(setSaveError).toHaveBeenCalledWith(null);
    expect(ctx.confirmIssue).toHaveBeenCalledTimes(1);
  });

  it("tras la emisión, «Nueva venta» inicia la venta sin reabrir el checkout", () => {
    const ctx = buildCtx({ canEmit: true, emitBlockers: [] });
    useSalesPageMock.mockReturnValue(ctx);
    const { rerender } = renderSalesPage();
    fireEvent.click(cobrar());
    fireEvent.click(confirmButton());
    useSalesPageMock.mockReturnValue({ ...ctx, issuePhase: "success",
      issueResult: buildInvoice({ status: "Authorized", emissionType: "Physical", payments: [] }) });
    rerender(<MemoryRouter><SalesPage /></MemoryRouter>);
    fireEvent.click(screen.getByRole("button", { name: "Nueva venta" }));
    expect(ctx.startNewSale).toHaveBeenCalledTimes(1);
    useSalesPageMock.mockReturnValue(ctx);
    rerender(<MemoryRouter><SalesPage /></MemoryRouter>);
    expect(checkoutDialog()).toBeNull();
  });
});
