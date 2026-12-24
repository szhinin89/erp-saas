// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { screen, cleanup, fireEvent, waitFor } from "@testing-library/react";
import { renderSalesUi as render } from "../test/renderSalesUi";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";

// ── Mocks de componentes pesados: esta suite prueba el espacio de trabajo del POS
// (SALES-POS-WORKSPACE-01): cabecera operativa sin pestañas, consulta rápida de solo lectura,
// anulación → listado y layout de caja; no el resto de la maquinaria del formulario de Ventas. ──
vi.mock("../components/CustomerPicker", () => ({ CustomerPicker: () => null }));
// Se registra si los atajos del detalle de líneas (F2/F4/Escape) quedan suspendidos.
const { detailsShortcuts } = vi.hoisted(() => ({ detailsShortcuts: [] as (boolean | undefined)[] }));
vi.mock("../components/SalesInvoiceDetailsSection", () => ({
  SalesInvoiceDetailsSection: ({ shortcutsSuspended }: { shortcutsSuspended?: boolean }) => {
    detailsShortcuts.push(shortcutsSuspended);
    return null;
  },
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
// El motivo de anulación se confirma con un stub: la prueba solo observa la navegación posterior.
vi.mock("../../../components/zh/ZHConfirmModal", () => ({
  ZHConfirmModal: () => null,
  ZHPromptModal: ({ open, onConfirm }: { open: boolean; onConfirm: (reason: string) => void }) =>
    open ? <button type="button" onClick={() => onConfirm("Error de digitación")}>Confirmar anulación</button> : null,
}));

const { listMock, getByIdMock } = vi.hoisted(() => ({ listMock: vi.fn(), getByIdMock: vi.fn() }));
vi.mock("../api/salesService", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../api/salesService")>();
  return { ...actual, salesService: { ...actual.salesService, list: listMock, getById: getByIdMock } };
});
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
    <MemoryRouter initialEntries={["/sales"]}>
      <Routes>
        <Route path="/sales" element={<SalesPage />} />
        <Route path="/sales/invoices" element={<p>Listado de facturas de venta</p>} />
      </Routes>
    </MemoryRouter>,
  );
}

function buildCtx(overrides: Partial<SalesPageContext> = {}): SalesPageContext {
  const resetForm = vi.fn();

  const base = {
    saving: false,
    saveError: null,
    setSaveError: vi.fn(),
    editing: null,
    hasInsufficientStock: false,

    form: {},
    register: vi.fn(),
    control: {},
    errors: {},
    formWatch: {
      docTypeCode: "",
      sriPaymentMethodCode: "",
      customerId: "",
    },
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
    summary: {
      subtotal: 0,
      discount: 0,
      netSubtotal: 0,
      vat: 0,
      ice: 0,
      total: 0,
      taxBreakdown: [],
    },
    grandTotal: 0,
    totalWithoutTaxes: 0,
    taxSummary: [],
    totalDiscount: 0,
    taxBreakdown: [],
    isElectronic: true,
    selectedPt: null,

    resetForm,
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

describe("SalesPage — cabecera operativa (SALES-POS-WORKSPACE-01)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it('cabecera operativa: título "Punto de venta" y "Consultar factura", sin pestañas Nueva Factura / Historial', () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();

    expect(screen.getByRole("heading", { name: "Punto de venta" })).toBeTruthy();
    expect(screen.getByRole("button", { name: /Consultar factura/ })).toBeTruthy();
    expect(screen.queryByText("Historial")).toBeNull();
    expect(screen.queryByText("Nueva Factura")).toBeNull();
    expect(screen.queryByRole("tab")).toBeNull();
    expect(container.querySelector(".prd-tabs")).toBeNull();
  });

  it("al iniciar el POS no se consulta el historial de facturas", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    renderSalesPage();

    expect(listMock).not.toHaveBeenCalled();
    expect(getByIdMock).not.toHaveBeenCalled();
  });

  it('editando una factura, el título muestra "Factura <número>"', () => {
    useSalesPageMock.mockReturnValue(
      buildCtx({
        editing: {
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
        },
      }),
    );
    renderSalesPage();

    expect(screen.getByRole("heading", { name: "Factura 001-001-000000123" })).toBeTruthy();
    expect(screen.queryByRole("heading", { name: "Punto de venta" })).toBeNull();
  });

  it("no rompe el render principal de SalesPage (form visible)", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();

    expect(container.querySelector(".sf-layout")).not.toBeNull();
    expect(container.querySelector(".sf-sidebar")).not.toBeNull();
  });

  it("no hay estilos inline en el título operativo", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();

    const title = container.querySelector(".sf-ophead__title");
    expect(title).not.toBeNull();
    title?.querySelectorAll("*").forEach((el) => {
      expect(el.getAttribute("style")).toBeNull();
    });
    expect(title?.getAttribute("style")).toBeNull();
  });
});

// SALES-POS-WORKSPACE-01 — la consulta rápida es de solo lectura: nunca reinicia, hidrata ni
// modifica la venta activa; se cierra con Escape devolviendo el foco a «Consultar factura».
describe("SalesPage — consulta rápida de facturas", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listMock.mockResolvedValue({
      items: [{
        id: "inv-9", invoiceNumber: "001-001-000000009", issueDate: "2026-07-01", customerId: "c9",
        customerName: "Cliente histórico", status: "Authorized", lineCount: 1, grandTotal: 50,
        createdAt: "", emissionType: "Physical", electronicStatus: "None",
      }],
      total: 1, page: 1, pageSize: 25,
    });
  });
  afterEach(() => cleanup());

  it("abrir, consultar y cerrar con Escape conserva íntegra la venta activa y restaura el foco", async () => {
    const ctx = buildCtx({
      formWatch: { docTypeCode: "01", sriPaymentMethodCode: "01", customerId: "cust-activo" } as never,
      lines: [{ _key: 1, itemId: "item-1", quantity: 3, unitPrice: 2.5 }] as never,
      selectedWarehouseId: "wh-1",
    });
    const snapshot = JSON.stringify(ctx);
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();

    const entry = screen.getByRole("button", { name: /Consultar factura/ });
    entry.focus();
    fireEvent.click(entry);
    expect(await screen.findByText("001-001-000000009")).toBeTruthy();
    expect(listMock).toHaveBeenCalledTimes(1);

    fireEvent.keyDown(window, { key: "Escape" });
    await waitFor(() => expect(screen.queryByRole("heading", { name: "Consultar factura" })).toBeNull());
    expect(screen.queryByText("001-001-000000009")).toBeNull();
    expect(document.activeElement).toBe(entry);

    expect(ctx.resetForm).not.toHaveBeenCalled();
    expect(ctx.loadForEdit).not.toHaveBeenCalled();
    expect(ctx.clearForm).not.toHaveBeenCalled();
    expect(ctx.setValue).not.toHaveBeenCalled();
    expect(ctx.updateLine).not.toHaveBeenCalled();
    expect(ctx.removeLine).not.toHaveBeenCalled();
    expect(JSON.stringify(ctx)).toBe(snapshot);
  });

  it("la consulta suspende los atajos del detalle de líneas y los restaura al cerrarse", async () => {
    const ctx = buildCtx({ setLineAddMode: vi.fn() });
    useSalesPageMock.mockReturnValue(ctx);
    renderSalesPage();
    expect(detailsShortcuts.at(-1)).toBe(false);

    fireEvent.click(screen.getByRole("button", { name: /Consultar factura/ }));
    await screen.findByText("001-001-000000009");
    expect(detailsShortcuts.at(-1)).toBe(true);

    for (const key of ["F2", "F4", "F8"]) fireEvent.keyDown(window, { key });
    expect(screen.getByRole("heading", { name: "Consultar factura" })).toBeTruthy();
    expect(ctx.setLineAddMode).not.toHaveBeenCalled();

    fireEvent.keyDown(window, { key: "Escape" });
    await waitFor(() => expect(screen.queryByRole("heading", { name: "Consultar factura" })).toBeNull());
    expect(detailsShortcuts.at(-1)).toBe(false);
    expect(ctx.setLineAddMode).not.toHaveBeenCalled();
    expect(ctx.resetForm).not.toHaveBeenCalled();
    expect(ctx.clearForm).not.toHaveBeenCalled();
  });

  it("con la consulta abierta F8 no abre el cobro detrás del modal", async () => {
    useSalesPageMock.mockReturnValue(buildCtx({ emitBlockers: [] } as never));
    renderSalesPage();
    fireEvent.click(screen.getByRole("button", { name: /Consultar factura/ }));
    await screen.findByText("001-001-000000009");

    fireEvent.keyDown(window, { key: "F8" });
    expect(screen.queryByRole("heading", { name: /Cobrar y emitir factura/ })).toBeNull();

    // Control: cerrada la consulta, el mismo F8 sí abre el cobro.
    fireEvent.click(screen.getAllByRole("button", { name: "Cerrar" })[0]);
    fireEvent.keyDown(window, { key: "F8" });
    expect(await screen.findByRole("heading", { name: /Cobrar y emitir factura/ })).toBeTruthy();
  });
});

// SALES-POS-WORKSPACE-01 — anulación: éxito → listado independiente; fallo → el documento sigue abierto.
describe("SalesPage — anulación y navegación al listado", () => {
  afterEach(() => cleanup());

  it("anulación exitosa navega a /sales/invoices", async () => {
    const handleCancel = vi.fn().mockResolvedValue(true);
    useSalesPageMock.mockReturnValue(buildCtx({ modalCancelReason: true, handleCancel }));
    renderSalesPage();

    fireEvent.click(screen.getByRole("button", { name: "Confirmar anulación" }));

    expect(await screen.findByText("Listado de facturas de venta")).toBeTruthy();
    expect(handleCancel).toHaveBeenCalledWith("Error de digitación");
  });

  it("anulación fallida conserva el documento abierto y no navega", async () => {
    const handleCancel = vi.fn().mockResolvedValue(false);
    useSalesPageMock.mockReturnValue(buildCtx({ modalCancelReason: true, handleCancel }));
    const { container } = renderSalesPage();

    fireEvent.click(screen.getByRole("button", { name: "Confirmar anulación" }));

    await waitFor(() => expect(handleCancel).toHaveBeenCalledTimes(1));
    expect(screen.queryByText("Listado de facturas de venta")).toBeNull();
    expect(container.querySelector(".sf-layout")).not.toBeNull();
  });
});

// POS-VIEWPORT-LAYOUT-01 — estructura del layout de caja: la venta ocupa el viewport (opt-in del
// shell) y el panel izquierdo separa CONTEXTO (cede altura) de CHECKOUT (siempre visible).
describe("SalesPage — layout de caja (POS-VIEWPORT-LAYOUT-01)", () => {
  afterEach(() => cleanup());

  it("el POS (nueva o abierta) siempre declara el opt-in de altura fija del shell", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();
    const root = container.querySelector(".sales-page-root");
    expect(root?.classList.contains("shell-fill-viewport")).toBe(true);
    expect(root?.classList.contains("sales-page-root--pos")).toBe(true);
  });

  it("Cliente, total y cobro viven en el sidebar; título y contexto en el header", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    const { container } = renderSalesPage();
    const sidebar = container.querySelector(".sf-sidebar");
    expect(container.querySelector(".sf-ophead .sf-ophead__title")).toBeTruthy();
    expect(sidebar?.querySelector(".sf-sidebar__section--customer")).toBeTruthy();
    expect(sidebar?.querySelector(".sf-total-box")).toBeTruthy();
    // ZH-COLLECTION-01 C03: la captura del cobro vive en el checkout, no inline en el sidebar.
    expect(sidebar?.textContent).not.toContain("Formas de Cobro");
    expect(sidebar?.querySelector(".sales-tax-summary")).toBeTruthy();
    expect(sidebar?.querySelector(".sf-ophead__title")).toBeNull();
    expect(screen.getByRole("button", { name: /Cobrar \(F8\)/ })).toBeTruthy();
  });

  it("contador discreto de líneas en la barra inferior (singular / plural)", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ lines: [{ _key: 1 }] as never }));
    const { rerender } = renderSalesPage();
    expect(screen.getByText("1 producto")).toBeTruthy();
    useSalesPageMock.mockReturnValue(
      buildCtx({ lines: [{ _key: 1 }, { _key: 2 }, { _key: 3 }] as never }),
    );
    rerender(
      <MemoryRouter initialEntries={["/sales"]}>
        <Routes>
          <Route path="/sales" element={<SalesPage />} />
        </Routes>
      </MemoryRouter>,
    );
    expect(screen.getByText("3 productos")).toBeTruthy();
  });

  it("sin líneas no muestra contador", () => {
    useSalesPageMock.mockReturnValue(buildCtx({ lines: [] as never }));
    renderSalesPage();
    expect(screen.queryByText(/\d+ productos?$/)).toBeNull();
  });
});
