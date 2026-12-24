// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { screen, cleanup } from "@testing-library/react";
import { renderSalesUi as render, openSalesCheckout } from "../test/renderSalesUi";
import { MemoryRouter } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";
import type { SalesInvoiceDto, SalesListItemDto } from "../api/salesService";
import { salesInvoiceListState } from "../test/salesInvoiceListTestUtils";

// ── Mocks de componentes pesados: esta suite prueba la migración de valores
// monetarios read-only restantes de SalesPage a ZHMoneyValue (SALES-DS-MONEY-12):
// listado de facturas, desglose de impuestos, "Total a Cobrar", descuento,
// chip de pago en modo solo lectura, y resumen de cobro (total/cobrado/pendiente). ──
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

// SALES-POS-WORKSPACE-01: el listado vive en /sales/invoices — mismo estado de consulta mockeado.
const useSalesInvoiceListMock = vi.fn();
vi.mock("../hooks/useSalesInvoiceList", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../hooks/useSalesInvoiceList")>()),
  useSalesInvoiceList: () => useSalesInvoiceListMock(),
}));

import { SalesPage } from "./SalesPage";
import { SalesInvoiceListPage } from "./SalesInvoiceListPage";

vi.mock("../../caja/facades/manualCashMovementFacade", () => ({
  ManualCashMovementModal: () => null,
}));


function renderInvoiceList(items: SalesListItemDto[]) {
  useSalesInvoiceListMock.mockReturnValue(salesInvoiceListState({ items }));
  return render(
    <MemoryRouter>
      <SalesInvoiceListPage />
    </MemoryRouter>,
  );
}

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
    paymentMethods: [],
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

function getMoneyValueByText(text: string): HTMLElement {
  return screen.getByText((_, element) => {
    if (!element || !element.classList.contains("zh-money-value")) return false;
    return element.textContent === text;
  });
}

describe("SalesPage — valores monetarios read-only migrados a ZHMoneyValue (SALES-DS-MONEY-12)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it('listado de facturas: columna Total usa ZHMoneyValue con decimals=totalAmount', () => {
    const { container } = renderInvoiceList([
      {
        id: "inv-1",
        invoiceNumber: "001-001-000000123",
        issueDate: "2026-07-01",
        customerId: "cust-1",
        customerName: "Juan Pérez",
        grandTotal: 115,
        lineCount: 2,
        status: "Authorized",
        createdAt: "2026-07-01T00:00:00Z",
        emissionType: "Electronic",
        electronicStatus: "None",
      },
    ]);

    const cell = getMoneyValueByText("$115.00");
    expect(cell).toBeTruthy();
    expect(container.querySelector(".zh-table-cell--num")).toBeTruthy();
  });

  it('listado de facturas: muestra "N°" primero, antes de "Nro. Factura", sin reemplazar el número funcional (ZH-LISTING-MAIN-ROW-NUMBER-FIX-07)', () => {
    renderInvoiceList([
      {
        id: "inv-1",
        invoiceNumber: "001-001-000000123",
        issueDate: "2026-07-01",
        customerId: "cust-1",
        customerName: "Juan Pérez",
        grandTotal: 115,
        lineCount: 2,
        status: "Authorized",
        createdAt: "2026-07-01T00:00:00Z",
        emissionType: "Electronic",
        electronicStatus: "None",
      },
    ]);

    const headers = screen.getAllByRole("columnheader").map((th) => th.textContent);
    expect(headers[0]).toBe("N°");
    expect(headers.indexOf("N°")).toBeLessThan(headers.indexOf("Nro. Factura"));
    expect(screen.getByText("001-001-000000123")).toBeTruthy();
  });

  it('resumen de impuestos: Base e IVA usan ZHMoneyValue', () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        taxBreakdown: [{ rate: 15, label: "IVA 15%", base: 100, tax: 15 }],
      }),
    );
    renderSalesPage();

    expect(getMoneyValueByText("$100.00")).toBeTruthy();
    expect(getMoneyValueByText("$15.00")).toBeTruthy();
  });

  it('"Total a Cobrar" usa ZHMoneyValue y conserva la clase local sf-total-box__amount', () => {
    useSalesPageMock.mockReturnValue(buildCtx({ grandTotal: 199.5 }));
    const { container } = renderSalesPage();

    const totalBox = container.querySelector(".sf-total-box__amount");
    expect(totalBox).toBeTruthy();
    const moneyValue = totalBox?.querySelector(".zh-money-value");
    expect(moneyValue).toBeTruthy();
    expect(moneyValue?.textContent).toBe("$199.50");
  });

  it("descuento usa ZHMoneyValue precedido del signo -", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ totalDiscount: 10 }));
    renderSalesPage();

    expect(getMoneyValueByText("$10.00")).toBeTruthy();
  });

  it("chip de pago en modo solo lectura usa ZHMoneyValue", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        readOnly: true,
        editing: buildInvoice({
          payments: [
            {
              id: "p1",
              paymentMethodId: "pm-cash",
              paymentMethodCode: "01",
              paymentMethodName: "Efectivo",
              amount: 115,
              reference: null,
              cardDetail: null,
              transferDetail: null,
              chequeDetail: null,
              tenderedAmount: null,
              changeAmount: null,
            },
          ],
        }),
      }),
    );
    const { container } = renderSalesPage();

    const chip = container.querySelector(".sales-payment-chip__amount");
    const moneyValue = chip?.querySelector(".zh-money-value");
    expect(moneyValue).toBeTruthy();
    expect(moneyValue?.textContent).toBe("$115.00");
  });

  // SALES-PAYMENT-TOLERANCE-NOTE-01: el pago mostrado sigue siendo el monto real cobrado (nunca
  // se falsea como si se hubiera cobrado el total exacto); cuando la diferencia contra el total
  // cae dentro de la tolerancia de settlement de la empresa (CompanyPrecisionPolicy — 0.01 en el
  // fixture de tests), se aclara con una nota corta.
  it("una factura anterior autorizada con diferencia la muestra tal cual, sin presentarla como saldada", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        readOnly: true,
        grandTotal: 4.0,
        editing: buildInvoice({
          grandTotal: 4.0,
          totalWithoutTaxes: 90,
          taxSummary: [],
          payments: [
            {
              id: "p1",
              paymentMethodId: "pm-cash",
              paymentMethodCode: "01",
              paymentMethodName: "Efectivo",
              amount: 3.99,
              reference: null,
              cardDetail: null,
              transferDetail: null,
              chequeDetail: null,
              tenderedAmount: null,
              changeAmount: null,
            },
          ],
        }),
      }),
    );
    const { container } = renderSalesPage();

    // El chip sigue mostrando el monto real cobrado, no el total.
    const chip = container.querySelector(".sales-payment-chip__amount");
    expect(chip?.querySelector(".zh-money-value")?.textContent).toBe("$3.99");

    const note = container.querySelector(".sales-payment-tolerance-note");
    expect(note?.textContent).toBe(
      "Diferencia de $0.01 entre los cobros y el total de la factura",
    );
  });

  it("no muestra la nota de tolerancia cuando el pago coincide exactamente con el total", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        readOnly: true,
        grandTotal: 4.0,
        editing: buildInvoice({
          grandTotal: 4.0,
          totalWithoutTaxes: 90,
          taxSummary: [],
          payments: [
            {
              id: "p1",
              paymentMethodId: "pm-cash",
              paymentMethodCode: "01",
              paymentMethodName: "Efectivo",
              amount: 4.0,
              reference: null,
              cardDetail: null,
              transferDetail: null,
              chequeDetail: null,
              tenderedAmount: null,
              changeAmount: null,
            },
          ],
        }),
      }),
    );
    const { container } = renderSalesPage();

    expect(container.querySelector(".sales-payment-tolerance-note")).toBeNull();
  });

  it("resumen de cobro (Total / Aplicado / Falta por cobrar) usa ZHMoneyValue", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        paymentMethods: [
          {
            id: "pm-card",
            code: "TARJETA",
            name: "Tarjeta",
            isActive: true,
            requiresReference: false,
            isCreditAllowed: false,
            sortOrder: 1,
            detailType: "None",
            affectsPhysicalCash: false,
            sriPaymentMethodCode: null,
            accountSource: "PaymentMethodAccount",
            accountingAccountId: null,
          },
        ],
        payments: [{ _key: 1, paymentMethodId: "pm-card", amount: 50, reference: null }],
        summary: {
          subtotal: 100,
          discount: 0,
          netSubtotal: 100,
          vat: 15,
          ice: 0,
          irbpnr: 0,
          total: 115,
          taxBreakdown: [],
          status: "ready",
          error: null,
          lines: [],
        },
      }),
    );
    const { container } = renderSalesPage();
    openSalesCheckout();

    // ZH Collection: el modal muestra el Total en el resumen del checkout y omite el
    // total duplicado del resultado (showTotal={false}); el resumen solo lleva Aplicado.
    const total = container.querySelector(".sales-checkout-total .zh-money-value");
    expect(total?.textContent).toBe("$115.00");
    expect(container.querySelector(".zh-collection-result__total")).toBeNull();

    const amounts = Array.from(
      container.querySelectorAll(".zh-collection-result__rows dd .zh-money-value"),
    ).map((el) => el.textContent);
    expect(amounts).toEqual(["$50.00"]);

    const highlight = container.querySelector(".zh-collection-result__highlight");
    expect(highlight?.getAttribute("data-highlight")).toBe("Falta");
    expect(container.querySelector(".zh-collection-result__state")?.textContent)
      .toContain("Falta por cobrar");
    const pendingAmount = highlight?.querySelector(
      ".zh-collection-result__highlight-amount .zh-money-value",
    );
    expect(pendingAmount?.textContent).toBe("$65.00");
  });

  it("ADR-053 — factura 010: el resumen de impuestos muestra ICE e IRBPNR", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        grandTotal: 7.65,
        summary: {
          subtotal: 6, discount: 0, netSubtotal: 6, vat: 0.99, ice: 0.6, irbpnr: 0.06, total: 7.65,
          taxBreakdown: [], status: "ready", error: null, lines: [],
        },
      }),
    );
    const { container } = renderSalesPage();
    const summary = container.querySelector(".sales-tax-summary");
    const values = Array.from(summary?.querySelectorAll(".zh-money-value") ?? []).map((el) => el.textContent);
    expect(values).toEqual(["$6.00", "$0.99", "$0.60", "$0.06"]);
    expect(summary?.textContent).toContain("IRBPNR");
  });

  it("ADR-053 — sin IRBPNR el resumen de impuestos no lo muestra", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();
    expect(container.querySelector(".sales-tax-summary")?.textContent).not.toContain("IRBPNR");
  });

  it("el input editable de efectivo recibido sigue siendo un <input> nativo, no ZHMoneyValue", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        paymentMethods: [
          {
            id: "pm-cash",
            code: "EFECTIVO",
            name: "Efectivo",
            isActive: true,
            requiresReference: false,
            isCreditAllowed: false,
            sortOrder: 1,
            detailType: "None",
            affectsPhysicalCash: true,
            sriPaymentMethodCode: "01",
            accountSource: "CashRegister",
            accountingAccountId: null,
          },
        ],
        payments: [{ _key: 1, paymentMethodId: "pm-cash", amount: 115, reference: null }],
        cashReceivedInput: "50",
      } as unknown as Partial<SalesPageContext>),
    );
    const { container } = renderSalesPage();
    openSalesCheckout();

    const cashInput = container.querySelector<HTMLInputElement>(
      ".zh-collection-tender__input",
    );
    expect(cashInput).toBeTruthy();
    expect(cashInput?.tagName).toBe("INPUT");
  });

  it("no hay estilos inline en los valores monetarios migrados", () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        taxBreakdown: [{ rate: 15, label: "IVA 15%", base: 100, tax: 15 }],
        totalDiscount: 10,
      }),
    );
    const { container } = renderSalesPage();

    container.querySelectorAll(".zh-money-value").forEach((el) => {
      expect(el.getAttribute("style")).toBeNull();
      el.querySelectorAll("*").forEach((child) => {
        expect(child.getAttribute("style")).toBeNull();
      });
    });
  });

  it("no se reintroduce ningún <button> nativo en SalesPage", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();

    container.querySelectorAll("button").forEach((btn) => {
      // Todos los botones deben venir de ZHBtn/ZHIconButton/ZHToggleTile/ZHHelpIcon (clases
      // zh-*/prd-*), no de un <button> local sin clase del Design System. zh-help-icon es el
      // trigger de ayuda contextual (ZHHelpIcon, components/zh/help/) que SalesPage ya usa vía
      // ZHFieldHelp/ZHSectionHelp/ZHNoticeBadge — la lista simplemente no lo incluía todavía.
      const hasDsClass =
        btn.className.includes("zh-btn") ||
        btn.className.includes("prd-icon-btn") ||
        btn.className.includes("zh-toggle-tile") ||
        btn.className.includes("zh-help-icon");
      expect(hasDsClass, `unexpected native button className="${btn.className}"`).toBe(true);
    });
  });
});
