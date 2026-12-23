// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { screen, cleanup, fireEvent, waitFor } from "@testing-library/react";
import { renderSalesUi as render, openSalesCheckout } from "../test/renderSalesUi";
import { MemoryRouter } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";
import type { SalesInvoiceDto } from "../api/salesService";
import type { PaymentMethodDto } from "../api/paymentMethodService";

// ── Mocks de componentes pesados: esta suite prueba únicamente la migración
// del selector de método de pago a ZHToggleTile (SALES-DS-TOGGLE-TILE-10). ──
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

function buildPaymentMethod(
  overrides: Partial<PaymentMethodDto> = {},
): PaymentMethodDto {
  return {
    id: "pm-cash",
    code: "01",
    name: "Efectivo",
    isActive: true,
    requiresReference: false,
    isCreditAllowed: false,
    sortOrder: 1,
    detailType: "None",
    affectsPhysicalCash: false,
    sriPaymentMethodCode: null,
    accountSource: "CashRegister",
    accountingAccountId: null,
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
    formWatch: { docTypeCode: "", sriPaymentMethodCode: "", customerId: "" },
    setValue: vi.fn(),
    getValues: vi.fn(),
    reset: vi.fn(),

    lines: [],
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
    paymentMethods: [buildPaymentMethod()],
    paidTotal: 0,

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
    canEmit: false,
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
    isElectronic: true,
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

describe("SalesPage — selector de método de pago (ZHToggleTile, SALES-DS-TOGGLE-TILE-10)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it("renderiza los métodos de pago disponibles", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        paymentMethods: [
          buildPaymentMethod({ id: "pm-cash", name: "Efectivo" }),
          buildPaymentMethod({ id: "pm-card", code: "19", name: "Tarjeta" }),
        ],
      }),
    );
    renderSalesPage();
    openSalesCheckout();

    expect(screen.getByText("Efectivo")).toBeTruthy();
    expect(screen.getByText("Tarjeta")).toBeTruthy();
  });

  it("click en un método sin monto registrado agrega un pago por el saldo pendiente", () => {
    const setInvoicePayments = vi.fn();
    const setPayKey = vi.fn();
    useSalesPageMock.mockReturnValue(
      buildCtx({ setInvoicePayments, setPayKey }),
    );
    renderSalesPage();
    openSalesCheckout();

    screen.getByText("Efectivo").click();

    expect(setInvoicePayments).toHaveBeenCalledTimes(1);
    expect(setPayKey).toHaveBeenCalledTimes(1);
  });

  it("click Efectivo enfoca recibido sin solicitar scroll, incluso al montarse el campo", async () => {
    const focus = vi.spyOn(HTMLInputElement.prototype, "focus");
    const cash = buildPaymentMethod({ affectsPhysicalCash: true });
    const ctx = buildCtx({ editing: null, paymentMethods: [cash] });
    useSalesPageMock.mockReturnValue(ctx);
    const { rerender } = renderSalesPage();
    openSalesCheckout();
    fireEvent.click(screen.getByRole("button", { name: /Efectivo$/ }));
    useSalesPageMock.mockReturnValue(buildCtx({
      editing: null,
      paymentMethods: [cash],
      payments: [{ _key: 1, paymentMethodId: cash.id, amount: 115, reference: null }],
    }));
    rerender(<MemoryRouter><SalesPage /></MemoryRouter>);
    const received = document.getElementById("sales-cash-received");
    await waitFor(() => expect(document.activeElement).toBe(received));
    expect(focus).toHaveBeenLastCalledWith({ preventScroll: true });
    focus.mockClear();
    fireEvent.click(screen.getByRole("button", { name: /Efectivo$/ }));
    await waitFor(() => expect(focus).toHaveBeenCalledWith({ preventScroll: true }));
    focus.mockRestore();
  });

  it("el método con pago registrado se ve como activo (aria-pressed=true)", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        payments: [
          {
            _key: 1,
            paymentMethodId: "pm-cash",
            amount: 115,
            reference: null,
          },
        ],
      }),
    );
    renderSalesPage();
    openSalesCheckout();

    const tile = screen.getByText("Efectivo").closest("button")!;
    expect(tile.getAttribute("aria-pressed")).toBe("true");
    expect(tile.className).toContain("zh-toggle-tile--active");
  });

  it("el método sin pago registrado no está activo (aria-pressed=false)", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    renderSalesPage();
    openSalesCheckout();

    const tile = screen.getByText("Efectivo").closest("button")!;
    expect(tile.getAttribute("aria-pressed")).toBe("false");
    expect(tile.className).not.toContain("zh-toggle-tile--active");
  });

  it("ya no queda ningún .zh-collection-method__btn en el DOM", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();
    openSalesCheckout();

    expect(
      container.querySelector(".zh-collection-method__btn"),
    ).toBeNull();
  });

  it("el tile del método de pago no usa estilos inline", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    renderSalesPage();
    openSalesCheckout();

    const tile = screen.getByText("Efectivo").closest("button")!;
    expect(tile.getAttribute("style")).toBeNull();
  });

  it("no afecta el botón Anular (EmitButton fuera de alcance de esta migración)", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({ editing: buildInvoice({ status: "Authorized" }) }),
    );
    renderSalesPage();

    const btn = screen.getByText("Anular").closest("button")!;
    expect(btn.className).toContain("sales-bottombar-btn--danger");
  });
});
