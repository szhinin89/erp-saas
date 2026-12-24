// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { renderSalesUi as render } from "../test/renderSalesUi";
import { salesListRow } from "../test/salesInvoiceListTestUtils";
import type { SalesInvoiceDto, SalesListResponse } from "../api/salesService";

// writeMocks: toda escritura o recálculo del documento — la consulta nunca debe invocarlos.
const { listMock, getByIdMock, writeMocks } = vi.hoisted(() => ({
  listMock: vi.fn(),
  getByIdMock: vi.fn(),
  writeMocks: { calculate: vi.fn(), create: vi.fn(), update: vi.fn(), applyDiscount: vi.fn(), authorize: vi.fn(), cancel: vi.fn() },
}));
vi.mock("../api/salesService", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../api/salesService")>();
  return {
    ...actual,
    salesService: { ...actual.salesService, list: listMock, getById: getByIdMock, ...writeMocks },
  };
});

const handleViewRide = vi.fn();
const handleDownloadRide = vi.fn();
const handleRegenerateRide = vi.fn();
vi.mock("../../ride/facades/rideGenerationFacade", () => ({
  useRideActions: () => ({ ridePending: false, handleViewRide, handleDownloadRide, handleRegenerateRide }),
}));

import { SalesInvoiceLookupModal } from "./SalesInvoiceLookupModal";

const listResponse = (rows = [salesListRow({ id: "inv-e", invoiceNumber: "001-001-000000010" })]): SalesListResponse => ({
  items: rows,
  total: rows.length,
  page: 1,
  pageSize: 25,
});

/** Documento persistido con importes declarados que NO coinciden con un recálculo ingenuo:
 * la vista debe mostrarlos tal cual (ADR-053), nunca recalcularlos. */
function persistedInvoice(overrides: Partial<SalesInvoiceDto> = {}): SalesInvoiceDto {
  return {
    id: "inv-e", customerId: "c1", customerName: "Comercial Andes", customerTaxId: "1790012345001",
    customerIdentificationType: "04", customerEmail: "andes@example.com", customerAddress: "Av. Amazonas",
    docTypeCode: "01", sriPaymentMethodCode: "20", invoiceNumber: "001-001-000000010", issueDate: "2026-07-01",
    cashSessionId: "cs", emissionPointId: "ep", emissionType: "Electronic", currencyCode: "USD", exchangeRate: 1,
    paymentTermId: "pt", paymentTermName: "Contado", paymentTermInstallments: 1, paymentTermDaysBetween: 0,
    creditTermDays: 0, dueDate: null, notes: null, status: "Authorized", electronicStatus: "Authorized",
    accessKey: "0107202601179001234500110010010000000101234567811", authorizationNumber: "AUT-77",
    authorizationDate: "2026-07-01T15:00:00Z", subtotal: 20, totalDiscount: 1.11, totalIce: 0, totalVat: 2.77,
    totalTax: 2.77, grandTotal: 21.66, totalWithoutTaxes: 18.89,
    taxSummary: [{ taxCode: "2", taxRateCode: "4", rate: 15, taxableBase: 18.89, taxAmount: 2.77 }],
    payments: [{ id: "p1", paymentMethodId: "pm", paymentMethodCode: "CASH", paymentMethodName: "Efectivo",
      amount: 21.66, reference: null, cardDetail: null, transferDetail: null, chequeDetail: null,
      tenderedAmount: 25, changeAmount: 3.34 }],
    lines: [{
      id: "l1", itemId: "i1", warehouseId: "w1", description: "Aceite 1L", snapshotSku: "ACE-1",
      snapshotItemName: "Aceite", packagingLevelId: null, uomCode: "UND", baseUomCode: "UND", conversionFactor: 1,
      quantityInBaseUom: "2", quantity: 2, unitPrice: 10, discountPct: 5.55, discountAmount: "1.11",
      taxableBase: "18.89", vatCode: "4", vatRate: 15, vatAmount: "2.77", snapshotVatName: "IVA 15%",
      iceCode: null, iceRate: 0, iceAmount: "0", snapshotIceName: null, taxInclusiveTotal: "21.66", notes: null,
      sortOrder: 1, warehouseName: "Bodega Principal", unitCostAtSale: null, totalCostAtSale: null,
      listPriceAtSale: null, priceListId: null, priceListName: null, pricingSource: null, discountSource: null,
      discountDescription: null,
    }],
    paymentSchedule: [], isPaymentScheduleManual: false, createdAt: "", updatedAt: null,
    electronicIssueError: null, advanceApplications: [{ id: "a1", customerAdvanceId: "adv", amount: 0 }],
    ...overrides,
  };
}

/** ZHMoneyValue separa símbolo e importe en spans: se compara el texto completo del valor. */
const money = (root: HTMLElement, text: string) =>
  Array.from(root.querySelectorAll(".zh-money-value")).filter((el) => el.textContent === text);

function openDetail(invoiceNumber = "001-001-000000010") {
  fireEvent.click(screen.getByRole("button", { name: `Ver detalle de factura ${invoiceNumber}` }));
}

describe("SalesInvoiceLookupModal (SALES-POS-WORKSPACE-01)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    listMock.mockResolvedValue(listResponse());
  });
  afterEach(() => cleanup());

  it("consulta el listado al abrir y distingue error de ausencia de resultados", async () => {
    listMock.mockRejectedValueOnce(new Error("500"));
    render(<SalesInvoiceLookupModal onClose={vi.fn()} />);
    expect(await screen.findByText("No se pudo cargar el historial de facturas.")).toBeTruthy();
    expect(screen.queryByText("Sin facturas registradas.")).toBeNull();
    expect(listMock).toHaveBeenCalledTimes(1);

    listMock.mockResolvedValueOnce(listResponse([]));
    fireEvent.click(screen.getByRole("button", { name: "Actualizar" }));
    expect(await screen.findByText("Sin facturas registradas.")).toBeTruthy();
  });

  it("búsqueda sin coincidencias muestra un vacío propio de filtros", async () => {
    render(<SalesInvoiceLookupModal onClose={vi.fn()} />);
    await screen.findByText("001-001-000000010");
    listMock.mockResolvedValueOnce(listResponse([]));
    fireEvent.change(screen.getByPlaceholderText("Buscar por número o cliente..."), { target: { value: "zzz" } });
    expect(await screen.findByText("Ninguna factura coincide con los filtros.")).toBeTruthy();
    expect(listMock).toHaveBeenLastCalledWith("zzz", undefined, 1, 25);
  });

  it("detalle de solo lectura: muestra lo persistido sin recalcular ni mutar", async () => {
    getByIdMock.mockResolvedValue(persistedInvoice());
    render(<SalesInvoiceLookupModal onClose={vi.fn()} />);
    await screen.findByText("001-001-000000010");
    openDetail();

    const detail = await screen.findByLabelText("Detalle de factura 001-001-000000010");
    const d = within(detail);
    expect(getByIdMock).toHaveBeenCalledWith("inv-e");
    expect(d.getByText("Comercial Andes")).toBeTruthy();
    expect(d.getByText("Aceite 1L")).toBeTruthy();
    expect(d.getByText("Bodega Principal")).toBeTruthy();
    expect(d.getByText("AUT-77")).toBeTruthy();
    // Importes declarados del documento, tal como los devolvió el servidor.
    for (const amount of ["$18.89", "$2.77", "$1.11", "$21.66", "$3.34", "$25.00"])
      expect(money(detail, amount).length, amount).toBeGreaterThan(0);
    expect(d.getByText("Efectivo")).toBeTruthy();
    expect(d.getByText("Anticipo aplicado")).toBeTruthy();
    expect(d.getByTestId("sales-commercial-status").textContent).toBe("Confirmada");
    expect(d.getByTestId("sales-electronic-status").textContent).toBe("Autorizada por SRI");
    // Sin recálculo ni escrituras.
    for (const write of Object.values(writeMocks)) expect(write).not.toHaveBeenCalled();
    expect(detail.querySelectorAll("input, select, textarea")).toHaveLength(0);
  });

  it("RIDE solo para facturas electrónicas autorizadas; una física no ofrece RIDE", async () => {
    getByIdMock.mockResolvedValueOnce(persistedInvoice());
    render(<SalesInvoiceLookupModal onClose={vi.fn()} />);
    await screen.findByText("001-001-000000010");
    openDetail();
    await screen.findByLabelText("Detalle de factura 001-001-000000010");
    fireEvent.click(screen.getByRole("button", { name: /Ver RIDE/ }));
    fireEvent.click(screen.getByRole("button", { name: /Descargar RIDE/ }));
    expect(handleViewRide).toHaveBeenCalledWith("inv-e");
    expect(handleDownloadRide).toHaveBeenCalledWith("inv-e", "001-001-000000010");
    expect(screen.queryByRole("button", { name: /Regenerar RIDE/ })).toBeNull();

    getByIdMock.mockResolvedValueOnce(persistedInvoice({
      emissionType: "Physical", electronicStatus: "None", accessKey: null, authorizationNumber: null,
    }));
    fireEvent.click(screen.getByRole("button", { name: "Volver al listado" }));
    openDetail();
    const detail = await screen.findByLabelText("Detalle de factura 001-001-000000010");
    expect(within(detail).queryByTestId("sales-electronic-status")).toBeNull();
    expect(screen.queryByRole("button", { name: /RIDE/ })).toBeNull();
  });

  it("cambiar de factura descarta el detalle pendiente de la anterior", async () => {
    listMock.mockResolvedValue(listResponse([
      salesListRow({ id: "inv-a", invoiceNumber: "001-001-000000001" }),
      salesListRow({ id: "inv-b", invoiceNumber: "001-001-000000002" }),
    ]));
    let resolveA!: (inv: SalesInvoiceDto) => void;
    getByIdMock
      .mockImplementationOnce(() => new Promise<SalesInvoiceDto>((res) => { resolveA = res; }))
      .mockResolvedValueOnce(persistedInvoice({ id: "inv-b", invoiceNumber: "001-001-000000002", customerName: "Cliente B" }));
    render(<SalesInvoiceLookupModal onClose={vi.fn()} />);
    await screen.findByText("001-001-000000001");

    openDetail("001-001-000000001");
    fireEvent.click(screen.getByRole("button", { name: "Volver al listado" }));
    openDetail("001-001-000000002");
    expect(await screen.findByText("Cliente B")).toBeTruthy();

    resolveA(persistedInvoice({ id: "inv-a", invoiceNumber: "001-001-000000001", customerName: "Cliente A" }));
    await waitFor(() => expect(screen.queryByText("Cliente A")).toBeNull());
    expect(screen.getByText("Cliente B")).toBeTruthy();
  });

  it("Escape cierra la consulta", async () => {
    const onClose = vi.fn();
    render(<SalesInvoiceLookupModal onClose={onClose} />);
    await screen.findByText("001-001-000000010");
    fireEvent.keyDown(window, { key: "Escape" });
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
