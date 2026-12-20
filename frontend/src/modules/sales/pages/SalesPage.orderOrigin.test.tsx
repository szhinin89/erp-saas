// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { screen, cleanup, waitFor } from "@testing-library/react";
import { renderSalesUi as render } from "../test/renderSalesUi";
import { MemoryRouter } from "react-router-dom";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { withPosDerivedCtx } from "../test/salesPageCtxTestUtils";

// PEDIDOS-VENTA-V1 F1-B — Facturación con origen en un pedido: aviso, acceso al pedido y datos
// comerciales protegidos. Una venta directa conserva su pantalla.
const detailsProps = vi.fn();
vi.mock("../components/SalesInvoiceDetailsSection", () => ({
  SalesInvoiceDetailsSection: (props: { commercialLocked?: boolean }) => {
    detailsProps(props);
    return null;
  },
}));
const granted = new Set<string>(["sales.orders.view"]);
vi.mock("../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
const originByInvoice = vi.fn();
vi.mock("../orders/api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../orders/api/salesOrderService")>()),
  salesOrderService: { originByInvoice: (id: string) => originByInvoice(id) },
}));
vi.mock("../components/PaymentDetailModal", () => ({
  PaymentDetailModal: () => null,
}));
vi.mock("../components/CreditSimulatorModal", () => ({
  CreditSimulatorModal: () => null,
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

vi.mock("../../masterData/facades/customerLookupFacade", () => ({
  customerLookupFacade: {
    searchCustomers: vi.fn().mockResolvedValue([]),
  },
}));

vi.mock("../../masterData/facades/businessPartnerLookupFacade", () => ({
  businessPartnerLookupFacade: {
    getBusinessPartner: vi.fn().mockResolvedValue({
      id: "cust-1",
      identificationNumber: "1710034065",
      tradeName: "",
      legalName: "Juan Pérez",
      isActive: true,
    }),
  },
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

function buildCtx(overrides: Partial<SalesPageContext> = {}): SalesPageContext {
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
    editing: null,
    hasInsufficientStock: false,

    form: {},
    register: vi.fn(),
    control: {},
    errors: {},
    formWatch: {
      docTypeCode: "",
      sriPaymentMethodCode: "",
      customerId: "cust-1",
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

    customerProfile: {
      name: "Juan Pérez",
      taxId: "1710034065",
      identificationType: "05",
      address: "Av. Siempre Viva 742",
      email: "juan@example.com",
      phone: "0999999999",
      installments: 1,
      daysBetweenInstallments: 0,
    },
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
    openIssueFlow: vi.fn(),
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

const lockedDetails = () => detailsProps.mock.calls.at(-1)?.[0].commercialLocked;
const ORIGIN = { orderId: "ord-1", orderNumber: "PED-00000007", released: false };

describe("SalesPage — factura con origen en un pedido (F1-B)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    cleanup();
  });

  it("una venta directa no consulta origen ni bloquea datos comerciales", () => {
    useSalesPageMock.mockReturnValue(buildCtx());
    renderSalesPage();

    expect(originByInvoice).not.toHaveBeenCalled();
    expect(lockedDetails()).toBe(false);
    expect(screen.queryByText("Origen:")).toBeNull();
    expect(screen.getByText(/Emitir Factura/)).toBeTruthy();
  });

  it("un borrador de venta directa abierto sigue editable", async () => {
    originByInvoice.mockResolvedValue(null);
    useSalesPageMock.mockReturnValue(buildCtx({ editing: { id: "inv-1", status: "Draft" } as never }));
    renderSalesPage();

    await waitFor(() => expect(originByInvoice).toHaveBeenCalledWith("inv-1"));
    expect(lockedDetails()).toBe(false);
    expect(screen.queryByText("Origen:")).toBeNull();
  });

  it("con origen en un pedido protege cliente y líneas y ofrece volver al pedido", async () => {
    originByInvoice.mockResolvedValue(ORIGIN);
    useSalesPageMock.mockReturnValue(buildCtx({ editing: { id: "inv-1", status: "Draft" } as never }));
    renderSalesPage();

    expect(await screen.findByText("PED-00000007")).toBeTruthy();
    expect(screen.getByText("Origen:")).toBeTruthy();
    await waitFor(() => expect(lockedDetails()).toBe(true));
    expect(screen.queryByRole("button", { name: /Cambiar cliente/ })).toBeNull();
    expect(screen.getByRole("button", { name: "Ver pedido" })).toBeTruthy();
    expect(screen.getByText(/Emitir Factura/)).toBeTruthy();
  });

  it("sin permiso de pedidos muestra el origen sin acceso al pedido", async () => {
    granted.clear();
    originByInvoice.mockResolvedValue(ORIGIN);
    useSalesPageMock.mockReturnValue(buildCtx({ editing: { id: "inv-1", status: "Draft" } as never }));
    renderSalesPage();

    expect(await screen.findByText("PED-00000007")).toBeTruthy();
    expect(screen.getByText("Origen:")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Ver pedido" })).toBeNull();
    granted.add("sales.orders.view");
  });

  it("un borrador liberado no ofrece emitir", async () => {
    originByInvoice.mockResolvedValue({ ...ORIGIN, released: true });
    useSalesPageMock.mockReturnValue(buildCtx({ editing: { id: "inv-1", status: "Draft" } as never }));
    renderSalesPage();

    expect(await screen.findByText(/no puede modificarse ni autorizarse/)).toBeTruthy();
    expect(screen.queryByText(/Emitir Factura/)).toBeNull();
  });

  it("si la consulta de origen falla no inventa un pedido", async () => {
    originByInvoice.mockRejectedValue(new Error("403"));
    useSalesPageMock.mockReturnValue(buildCtx({ editing: { id: "inv-1", status: "Draft" } as never }));
    renderSalesPage();

    await waitFor(() => expect(originByInvoice).toHaveBeenCalled());
    expect(screen.queryByText("Origen:")).toBeNull();
  });
});

describe("SalesInvoiceDetailsSection — líneas provenientes de un pedido (F1-B)", () => {
  const line = {
    _key: 1, itemId: "item-1", warehouseId: "wh-1", description: "Arroz 5 kg", quantity: 2, unitPrice: 26,
    vatCode: "4", discountPct: 0, iceCode: undefined, _participatesInInventory: true,
  };

  afterEach(() => {
    cleanup();
  });

  async function renderSection(commercialLocked: boolean) {
    const { SalesInvoiceDetailsSection } = await vi.importActual<
      typeof import("../components/SalesInvoiceDetailsSection")
    >("../components/SalesInvoiceDetailsSection");
    const onUpdateLine = vi.fn();
    const onRemoveLine = vi.fn();
    render(
      <MemoryRouter>
        <SalesInvoiceDetailsSection
          lines={[line as never]}
          readOnly={false}
          commercialLocked={commercialLocked}
          disabled={false}
          onRemoveLine={onRemoveLine}
          onUpdateLine={onUpdateLine}
          onAddItemLine={vi.fn()}
          onUpdateLineWarehouse={vi.fn()}
          warehouses={[{ id: "wh-1", name: "Bodega" } as never]}
          selectedWarehouseId="wh-1"
          onWarehouseChange={vi.fn()}
        />
      </MemoryRouter>,
    );
    return { onUpdateLine, onRemoveLine };
  }

  it("sin buscador ni controles comerciales editables", async () => {
    await renderSection(true);

    expect(screen.queryByPlaceholderText(/nombre del producto/)).toBeNull();
    expect(screen.getByText("Arroz 5 kg")).toBeTruthy();
    for (const input of screen.queryAllByRole("textbox"))
      expect((input as HTMLInputElement).disabled).toBe(true);
    for (const button of screen.queryAllByRole("button", { name: /quitar|eliminar/i }))
      expect((button as HTMLButtonElement).disabled).toBe(true);
  });

  it("una venta directa conserva el buscador y la edición", async () => {
    await renderSection(false);

    expect(screen.getByPlaceholderText(/nombre del producto/)).toBeTruthy();
    expect(screen.getByLabelText("Cantidad")).toHaveProperty("disabled", false);
  });
});
