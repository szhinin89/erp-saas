// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

const granted = new Set<string>();

vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: {
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    searchItems: vi.fn(),
    itemPricing: vi.fn(),
    calculate: vi.fn(),
    stock: vi.fn(),
    previewInvoice: vi.fn(),
    createInvoice: vi.fn(),
  },
}));
vi.mock("../../../inventory/facades/warehouseLookupFacade", () => ({
  warehouseLookupFacade: { list: vi.fn() },
}));
vi.mock("../../../masterData/facades/paymentTermLookupFacade", () => ({
  paymentTermLookupFacade: { list: vi.fn() },
}));
vi.mock("../../../masterData/facades/businessPartnerLookupFacade", () => ({
  businessPartnerLookupFacade: { getSalesSettings: vi.fn() },
}));
vi.mock("../../components/CustomerPicker", () => ({
  CustomerPicker: ({ onChange }: { onChange: (c: { id: string }) => void }) => (
    <button type="button" onClick={() => onChange({ id: "cust-1" })}>
      elegir cliente
    </button>
  ),
}));
vi.mock("../../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn() },
}));

import { message } from "../../../../lib/messages";
import { warehouseLookupFacade } from "../../../inventory/facades/warehouseLookupFacade";
import { businessPartnerLookupFacade } from "../../../masterData/facades/businessPartnerLookupFacade";
import { paymentTermLookupFacade } from "../../../masterData/facades/paymentTermLookupFacade";
import { salesOrderService } from "../api/salesOrderService";
import { SalesOrderFormPage } from "./SalesOrderFormPage";

const SERVICE_ITEM = {
  id: "item-s",
  sku: "SRV",
  description: "Instalación",
  productFamilyName: null,
  uomAbbrev: "UN",
  participatesInInventory: false,
  warehouseName: null,
  availableStock: null,
  averageCost: null,
  salePriceWithoutTax: 15,
  finalSalePrice: 17.25,
  vatDisplay: "IVA 15%",
  iceDisplay: "—",
  vatCode: "4",
  iceCode: null,
  baseUomCode: "UNIT",
  packagingLevels: [],
  matchedPackagingLevelId: null,
  priceListName: null,
  discountDescription: null,
  discountedSalePriceWithoutTax: null,
  discountedFinalSalePrice: null,
  presentationPrice: null,
};

/** Respuesta del servidor para las líneas pedidas: importes arbitrarios que la pantalla solo muestra. */
const calculated = (request: { lines: unknown[] }) => {
  const line = {
    discountAmount: 0,
    taxableBase: 10,
    taxInclusiveTotal: 11.5,
    taxes: [
      { taxCode: "2", taxRateCode: "4", taxName: "IVA 15%", rate: 15, taxableBase: 10, taxAmount: 1.5 },
    ],
  };
  const count = request.lines.length;
  return {
    lines: request.lines.map(() => line),
    totals: {
      subtotal: 10 * count,
      totalDiscount: 0,
      taxableBase: 10 * count,
      totalTax: 1.5 * count,
      totalAmount: 11.5 * count,
      taxes: [{ ...line.taxes[0], taxableBase: 10 * count, taxAmount: 1.5 * count }],
    },
  };
};

/** Guarda cuando el cálculo del servidor ya corresponde a lo escrito. */
const save = async (name = "Guardar pedido") => {
  const button = screen.getByRole("button", { name }) as HTMLButtonElement;
  await waitFor(() => expect(button.disabled).toBe(false), { timeout: 2000 });
  fireEvent.click(button);
  return button;
};

const view = (path: string) =>
  render(
    <I18nProvider>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/sales/orders/new" element={<SalesOrderFormPage />} />
          <Route path="/sales/orders/:id/edit" element={<SalesOrderFormPage />} />
          <Route path="/sales/orders/:id" element={<p>detalle abierto</p>} />
        </Routes>
      </MemoryRouter>
    </I18nProvider>,
  );

const addServiceLine = async () => {
  fireEvent.change(screen.getByLabelText("Buscar producto o servicio"), {
    target: { value: "insta" },
  });
  fireEvent.click(await screen.findByRole("button", { name: /agregar/i }, { timeout: 2000 }));
  await screen.findByText("SRV — Instalación");
};

beforeEach(() => {
  granted.clear();
  granted.add("sales.orders.create").add("sales.orders.update");
  vi.mocked(warehouseLookupFacade.list).mockResolvedValue([] as never);
  vi.mocked(paymentTermLookupFacade.list).mockResolvedValue([
    { id: "term-1", name: "Contado", isActive: true },
  ] as never);
  vi.mocked(businessPartnerLookupFacade.getSalesSettings).mockResolvedValue({
    paymentTermId: "term-1",
  } as never);
  vi.mocked(salesOrderService.searchItems).mockResolvedValue([SERVICE_ITEM]);
  vi.mocked(salesOrderService.calculate).mockImplementation(
    async (request) => calculated(request) as never,
  );
  // ADR-053 §21 — doble del servidor: el precio de la presentación llega calculado.
  vi.mocked(salesOrderService.itemPricing).mockResolvedValue({ unitPrice: 15, presentationUnitPrice: 15 } as never);
  vi.mocked(salesOrderService.stock).mockResolvedValue([]);
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe("SalesOrderFormPage", () => {
  it("sin permiso de alta no monta el formulario ni consulta", () => {
    granted.clear();
    view("/sales/orders/new");

    expect(screen.queryByRole("button", { name: /Guardar/ })).toBeNull();
    expect(paymentTermLookupFacade.list).not.toHaveBeenCalled();
  });

  it("no envía un pedido incompleto y señala lo que falta", async () => {
    view("/sales/orders/new");

    fireEvent.click(screen.getByRole("button", { name: "Guardar y ver" }));

    expect(await screen.findByText("Seleccione un cliente.")).toBeTruthy();
    expect(screen.getByText("Agregue al menos un producto o servicio.")).toBeTruthy();
    expect(salesOrderService.create).not.toHaveBeenCalled();
  });

  it("crea el pedido con la condición del cliente, el precio resuelto y la clave de intención", async () => {
    vi.mocked(salesOrderService.create).mockResolvedValue({ id: "ord-9" } as never);
    view("/sales/orders/new");
    await screen.findByRole("option", { name: "Contado" });

    fireEvent.click(screen.getByText("elegir cliente"));
    await addServiceLine();
    await save("Guardar y ver");

    await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(1));
    const payload = vi.mocked(salesOrderService.create).mock.calls[0][0];
    expect(payload.clientRequestId).toBeTruthy();
    expect(payload).toMatchObject({
      customerId: "cust-1",
      paymentTermId: "term-1",
      lines: [
        { id: null, itemId: "item-s", quantity: 1, unitPrice: 15, warehouseId: null },
      ],
    });
    expect(salesOrderService.itemPricing).toHaveBeenCalledWith("item-s", "cust-1", null);
    expect(await screen.findByText("detalle abierto")).toBeTruthy();
    expect(message.success).toHaveBeenCalled();
    expect(salesOrderService.previewInvoice).not.toHaveBeenCalled();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
  });

  it("un reintento tras un fallo conserva la misma clave y muestra el rechazo del servidor", async () => {
    vi.mocked(salesOrderService.create).mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 422,
        data: {
          code: "VALIDATION_ERROR",
          message: { user: "Datos inválidos." },
          data: { errors: { _: ["Línea 'SRV': el precio ingresado excede el descuento máximo."] } },
        },
      },
    });
    view("/sales/orders/new");
    await screen.findByRole("option", { name: "Contado" });
    fireEvent.click(screen.getByText("elegir cliente"));
    await addServiceLine();

    await save("Guardar y ver");
    expect(await screen.findByText(/excede el descuento máximo/)).toBeTruthy();
    await save("Guardar y ver");
    await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(2));

    const [first, second] = vi.mocked(salesOrderService.create).mock.calls;
    expect(second[0].clientRequestId).toBe(first[0].clientRequestId);
  });

  it("al editar envía la versión leída y los identificadores de línea", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue({
      id: "ord-1",
      orderNumber: "PED-00000001",
      orderDate: "2026-11-27",
      status: "Draft",
      customerId: "cust-1",
      paymentTermId: "term-1",
      notes: null,
      rowVersion: 7,
      billing: { state: "None", invoiceId: null, invoiceNumber: null, canEdit: true, canCancel: true },
      lines: [
        {
          id: "line-1",
          itemId: "item-s",
          description: "SRV — Instalación",
          warehouseId: null,
          packagingLevelId: null,
          uomCode: "UNIT",
          baseUomCode: "UNIT",
          conversionFactor: 1,
          quantity: 2,
          unitPrice: 15,
          discountPct: 0,
          notes: null,
        },
      ],
    } as never);
    vi.mocked(salesOrderService.update).mockResolvedValue({ id: "ord-1" } as never);
    view("/sales/orders/ord-1/edit");
    await screen.findByText("SRV — Instalación");
    await screen.findByRole("option", { name: "Contado" });

    await save();

    await waitFor(() =>
      expect(salesOrderService.update).toHaveBeenCalledWith(
        "ord-1",
        expect.objectContaining({
          rowVersion: 7,
          lines: [expect.objectContaining({ id: "line-1", quantity: 2 })],
        }),
      ),
    );
    expect(salesOrderService.itemPricing).not.toHaveBeenCalled();
  });

  const savedOrder = {
    id: "ord-1",
    orderNumber: "PED-00000001",
    orderDate: "2026-11-27",
    status: "Draft",
    customerId: "cust-9",
    customerName: "Cliente del pedido",
    customerTaxId: "1710034065",
    paymentTermId: "term-9",
    paymentTermName: "Crédito 30 días",
    notes: null,
    rowVersion: 3,
    billing: { state: "None", invoiceId: null, invoiceNumber: null, canEdit: true, canCancel: true },
    lines: [
      {
        id: "line-1",
        itemId: "item-p",
        description: "SKU-1 — Producto",
        warehouseId: "wh-9",
        warehouseName: "Bodega del pedido",
        packagingLevelId: null,
        uomCode: "UNIT",
        baseUomCode: "UNIT",
        conversionFactor: 1,
        quantity: 2,
        unitPrice: 1.25,
        discountPct: 0,
        notes: null,
        availablePresentations: [{ id: "box", name: "Caja x12", uomCode: "BOX", baseQuantity: 12 }],
      },
    ],
  };


  it("bloquea guardar mientras resuelve y convierte el precio manual de la linea", async () => {
    let resolve!: (value: never) => void;
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    vi.mocked(salesOrderService.itemPricing).mockReturnValueOnce(new Promise((done) => { resolve = done; }));
    vi.mocked(salesOrderService.update).mockResolvedValue({ id: "ord-1" } as never);
    view("/sales/orders/ord-1/edit");
    await screen.findByText(/SKU-1.*Producto/);
    const presentation = screen.getByRole("option", { name: "Caja x12" }).closest("select")!;
    fireEvent.change(presentation, { target: { value: "box" } });
    expect(salesOrderService.itemPricing).toHaveBeenCalledWith("item-p", "cust-9", "box", 1.25, null, false);
    expect((screen.getByRole("button", { name: /Guardando|Guardar pedido/ }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.submit(presentation.closest("form")!);
    expect(salesOrderService.update).not.toHaveBeenCalled();
    resolve({ unitPrice: 23.09, presentationUnitPrice: 15 } as never);
    await save();
    await waitFor(() => expect(salesOrderService.update).toHaveBeenCalledTimes(1));
    expect(vi.mocked(salesOrderService.update).mock.calls[0][1].lines[0].unitPrice).toBe(15);
  });

  it("informa si el precio de la línea sigue siendo el propuesto o fue editado, y aplica el del servidor", async () => {
    const level = (id: string, name: string, baseQuantity: number) => ({ id, name, uomCode: id, baseQuantity, barcode: null, isBaseUnit: false });
    const packagingLevels = [level("pack", "Paquete x3", 3), level("box", "Caja x6", 6)];
    vi.mocked(salesOrderService.searchItems).mockResolvedValue([{ ...SERVICE_ITEM, packagingLevels }] as never);
    view("/sales/orders/new");
    fireEvent.click(await screen.findByText("elegir cliente"));
    await addServiceLine();
    const presentation = screen.getByRole("option", { name: "Caja x6" }).closest("select")!;
    const price = () => screen.getByLabelText(/precio/i) as HTMLInputElement;

    vi.mocked(salesOrderService.itemPricing).mockResolvedValueOnce({ unitPrice: 0.95, presentationUnitPrice: 4.7 } as never);
    fireEvent.change(presentation, { target: { value: "box" } });
    expect(salesOrderService.itemPricing).toHaveBeenLastCalledWith("item-s", "cust-1", "box", 15, null, true);
    await waitFor(() => expect(Number(price().value)).toBe(4.7));

    fireEvent.change(price(), { target: { value: "4.9" } });
    fireEvent.blur(price());
    vi.mocked(salesOrderService.itemPricing).mockResolvedValueOnce({ unitPrice: 0.95, presentationUnitPrice: 2.45 } as never);
    fireEvent.change(presentation, { target: { value: "pack" } });
    expect(salesOrderService.itemPricing).toHaveBeenLastCalledWith("item-s", "cust-1", "pack", 4.9, "box", false);
    await waitFor(() => expect(Number(price().value)).toBe(2.45));
  });

  it("descarta el precio que llega después de cambiar la línea", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    let resolve!: (value: never) => void;
    vi.mocked(salesOrderService.itemPricing).mockReturnValueOnce(new Promise((done) => { resolve = done; }));
    view("/sales/orders/ord-1/edit");
    await screen.findByText(/SKU-1.*Producto/);
    const price = () => screen.getByLabelText(/precio/i) as HTMLInputElement;
    fireEvent.change(screen.getByRole("option", { name: "Caja x12" }).closest("select")!, { target: { value: "box" } });
    fireEvent.change(price(), { target: { value: "3" } });
    resolve({ unitPrice: 1, presentationUnitPrice: 99 } as never);
    await waitFor(() => expect((screen.getByRole("button", { name: "Guardar pedido" }) as HTMLButtonElement).disabled).toBe(false), { timeout: 2000 });
    expect(Number(price().value)).toBe(3);
  });

  it("con solo edición y sin permisos auxiliares muestra los datos del pedido y permite buscar ítems", async () => {
    granted.clear();
    granted.add("sales.orders.update");
    vi.mocked(warehouseLookupFacade.list).mockRejectedValue(new Error("403"));
    vi.mocked(paymentTermLookupFacade.list).mockRejectedValue(new Error("403"));
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    vi.mocked(salesOrderService.update).mockResolvedValue({ id: "ord-1" } as never);
    view("/sales/orders/ord-1/edit");

    expect(await screen.findByText("Cliente del pedido")).toBeTruthy();
    expect(screen.queryByText("elegir cliente")).toBeNull();
    expect(screen.queryByRole("button", { name: "Cambiar cliente" })).toBeNull();
    expect(screen.getByRole("option", { name: "Crédito 30 días" })).toBeTruthy();
    expect(screen.getByRole("option", { name: "Bodega del pedido" })).toBeTruthy();
    await addServiceLine();
    await save();

    await waitFor(() => expect(salesOrderService.update).toHaveBeenCalledTimes(1));
    expect(vi.mocked(salesOrderService.update).mock.calls[0][1]).toMatchObject({
      customerId: "cust-9",
      paymentTermId: "term-9",
      lines: [{ id: "line-1", warehouseId: "wh-9" }, { id: null, itemId: "item-s" }],
    });
  });

  it("cambiar la presentación de una línea guardada conserva su identidad y toma el precio del servidor", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    vi.mocked(salesOrderService.update).mockResolvedValue({ id: "ord-1" } as never);
    view("/sales/orders/ord-1/edit");
    await screen.findByText("SKU-1 — Producto");
    const presentation = screen.getByRole("option", { name: "Caja x12" }).closest("select")!;

    fireEvent.change(presentation, { target: { value: "box" } });
    fireEvent.change(presentation, { target: { value: "" } });
    fireEvent.change(presentation, { target: { value: "box" } });
    await save();

    await waitFor(() => expect(salesOrderService.update).toHaveBeenCalledTimes(1));
    expect(salesOrderService.itemPricing).toHaveBeenLastCalledWith(expect.any(String), expect.anything(), "box", 1.25, null, false);
    expect(vi.mocked(salesOrderService.update).mock.calls[0][1]).toMatchObject({
      lines: [{ id: "line-1", packagingLevelId: "box", quantity: 2, unitPrice: 15 }],
    });
    // Guardar el pedido nunca genera ni compara factura: eso es solo «Facturar pedido».
    expect(salesOrderService.previewInvoice).not.toHaveBeenCalled();
    expect(salesOrderService.createInvoice).not.toHaveBeenCalled();
  });

  it("quien puede consultar terceros cambia el cliente con el selector oficial", async () => {
    granted.add("masterdata.businesspartners.view");
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    view("/sales/orders/ord-1/edit");

    fireEvent.click(await screen.findByRole("button", { name: "Cambiar cliente" }));

    expect(await screen.findByText("elegir cliente")).toBeTruthy();
  });

  it("en la grilla identifica cada control, abre la observación bajo demanda y quita la línea elegida", async () => {
    const line = savedOrder.lines[0];
    vi.mocked(salesOrderService.getById).mockResolvedValue({
      ...savedOrder,
      lines: [
        {
          ...line,
          uomCode: "19",
          baseUomCode: "19",
          availablePresentations: [{ id: "base", name: "Unidad", uomCode: "19", baseQuantity: 1 }],
        },
        { ...line, id: "line-2", description: "SKU-2 — Otro", notes: "Ya registrada" },
      ],
    } as never);
    vi.mocked(salesOrderService.update).mockResolvedValue({ id: "ord-1" } as never);
    view("/sales/orders/ord-1/edit");
    await screen.findByText("SKU-1 — Producto");

    // Con una sola presentación se muestra su nombre configurado, sin selector ni código.
    expect(screen.getByText("Unidad")).toBeTruthy();
    expect(screen.queryByText("19")).toBeNull();
    // Una observación existente está a la vista; una vacía se pide.
    expect(screen.getByDisplayValue("Ya registrada")).toBeTruthy();
    expect(screen.queryByLabelText("Observación de la línea, línea 1")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Observación, línea 1" }));
    fireEvent.change(screen.getByLabelText("Observación de la línea, línea 1"), {
      target: { value: "Nueva" },
    });
    fireEvent.change(screen.getByLabelText("Cantidad, línea 1"), { target: { value: "4" } });
    fireEvent.click(screen.getByRole("button", { name: "Quitar línea 2" }));
    await save();

    await waitFor(() => expect(salesOrderService.update).toHaveBeenCalledTimes(1));
    const payload = vi.mocked(salesOrderService.update).mock.calls[0][1];
    expect(payload.lines).toHaveLength(1);
    expect(payload.lines[0]).toMatchObject({ id: "line-1", quantity: 4, notes: "Nueva" });
  });

  it("muestra solo importes del servidor y retira los anteriores en cuanto cambian los datos", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    let release: (value: unknown) => void = () => undefined;
    view("/sales/orders/ord-1/edit");
    await screen.findByText("SKU-1 — Producto");
    await waitFor(() => expect(screen.getAllByText("11.50").length).toBeGreaterThan(0), {
      timeout: 2000,
    });

    // Cambia la cantidad: el resultado anterior deja de mostrarse y no se puede guardar.
    vi.mocked(salesOrderService.calculate).mockImplementation(
      () => new Promise((resolve) => (release = resolve)) as never,
    );
    fireEvent.change(screen.getByLabelText("Cantidad, línea 1"), { target: { value: "5" } });

    await waitFor(() => expect(screen.queryByText("11.50")).toBeNull());
    expect(
      (screen.getByRole("button", { name: "Guardar pedido" }) as HTMLButtonElement).disabled,
    ).toBe(true);
    await waitFor(() => expect(salesOrderService.calculate).toHaveBeenCalledTimes(2), {
      timeout: 2000,
    });

    // Una respuesta que ya no corresponde a lo escrito se descarta.
    const stale = release;
    vi.mocked(salesOrderService.calculate).mockImplementation(
      async (request) => calculated(request) as never,
    );
    fireEvent.change(screen.getByLabelText("Cantidad, línea 1"), { target: { value: "6" } });
    stale({
      ...calculated({ lines: [1] }),
      totals: { ...calculated({ lines: [1] }).totals, totalAmount: 999 },
    });
    await waitFor(() => expect(screen.getAllByText("11.50").length).toBeGreaterThan(0), {
      timeout: 2000,
    });
    expect(screen.queryByText("999.00")).toBeNull();
    expect(vi.mocked(salesOrderService.calculate).mock.lastCall?.[0]).toMatchObject({
      customerId: "cust-9",
      lines: [{ itemId: "item-p", quantity: 6, unitPrice: 1.25 }],
    });
  });

  it("un cálculo rechazado muestra el motivo y no permite guardar; sin cantidad no se calcula", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue(savedOrder as never);
    vi.mocked(salesOrderService.calculate).mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 422,
        data: {
          code: "VALIDATION_ERROR",
          message: { user: "Código ICE '9999' no encontrado o inactivo." },
        },
      },
    });
    view("/sales/orders/ord-1/edit");
    await screen.findByText("SKU-1 — Producto");

    expect(await screen.findByText("No se pudo calcular el pedido.", {}, { timeout: 2000 })).toBeTruthy();
    const button = screen.getByRole("button", { name: "Guardar pedido" }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    vi.mocked(salesOrderService.calculate).mockClear();
    fireEvent.change(screen.getByLabelText("Cantidad, línea 1"), { target: { value: "" } });
    expect(
      await screen.findByText("Complete cantidad, precio y descuento de cada línea para calcular."),
    ).toBeTruthy();
    fireEvent.click(button);
    expect(await screen.findByText(/cantidad debe ser mayor/i)).toBeTruthy();
    expect(salesOrderService.calculate).not.toHaveBeenCalled();
    expect(salesOrderService.update).not.toHaveBeenCalled();
  });

  it("con solo consulta no monta la edición", () => {
    granted.clear();
    granted.add("sales.orders.view");
    view("/sales/orders/ord-1/edit");

    expect(salesOrderService.getById).not.toHaveBeenCalled();
    expect(screen.queryByRole("button", { name: "Guardar pedido" })).toBeNull();
  });

  it("un pedido cancelado no se puede editar", async () => {
    vi.mocked(salesOrderService.getById).mockResolvedValue({
      id: "ord-1",
      orderNumber: "PED-00000001",
      status: "Cancelled",
      lines: [],
      notes: null,
    } as never);
    view("/sales/orders/ord-1/edit");

    expect(await screen.findByText("Solo un pedido en borrador puede modificarse.")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Guardar pedido" })).toBeNull();
  });
});
