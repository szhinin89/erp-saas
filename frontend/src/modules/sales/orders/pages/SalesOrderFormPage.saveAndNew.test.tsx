// @vitest-environment jsdom
/** SALES-ORDER-UX-01 — acceso inicial, consulta explícita y registro consecutivo de pedidos. */
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, createRoutesFromElements, Outlet, Route, RouterProvider } from "react-router-dom";
import { I18nProvider } from "../../../../i18n/i18n";

const granted = new Set<string>();

vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (key: string) => granted.has(key) }),
}));
vi.mock("../api/salesOrderService", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../api/salesOrderService")>()),
  salesOrderService: {
    list: vi.fn(),
    getById: vi.fn(),
    create: vi.fn(),
    searchItems: vi.fn(),
    itemPricing: vi.fn(),
    calculate: vi.fn(),
    stock: vi.fn(),
  },
}));
vi.mock("../../../inventory/facades/warehouseLookupFacade", () => ({
  warehouseLookupFacade: { list: vi.fn() },
}));
vi.mock("../../../masterData/facades/paymentTermLookupFacade", () => ({
  paymentTermLookupFacade: { list: vi.fn() },
}));
vi.mock("../../../masterData/facades/customerLookupFacade", () => ({
  customerLookupFacade: { searchCustomers: vi.fn() },
}));
vi.mock("../../../masterData/facades/businessPartnerLookupFacade", () => ({
  businessPartnerLookupFacade: { getSalesSettings: vi.fn(), getBusinessPartner: vi.fn() },
}));
vi.mock("../../../../lib/messages", () => ({
  message: { success: vi.fn(), error: vi.fn(), confirm: vi.fn() },
}));

import { useUnsavedChangesNavigationGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { message } from "../../../../lib/messages";
import { salesOrderRoutes } from "../../../../routes/salesOrderRoutes";
import { useActiveBranchStore } from "../../../../store/activeBranchStore";
import { useAuthStore } from "../../../../store/authStore";
import { warehouseLookupFacade } from "../../../inventory/facades/warehouseLookupFacade";
import { businessPartnerLookupFacade } from "../../../masterData/facades/businessPartnerLookupFacade";
import { customerLookupFacade } from "../../../masterData/facades/customerLookupFacade";
import { paymentTermLookupFacade } from "../../../masterData/facades/paymentTermLookupFacade";
import { salesOrderService } from "../api/salesOrderService";

const ITEM = {
  id: "item-s",
  sku: "SRV",
  description: "Instalación",
  uomAbbrev: "UN",
  participatesInInventory: false,
  baseUomCode: "UNIT",
  packagingLevels: [],
  matchedPackagingLevelId: null,
};
const TOTALS = {
  subtotal: 10,
  totalDiscount: 0,
  taxableBase: 10,
  totalTax: 1.5,
  totalAmount: 11.5,
  taxes: [],
};

function Shell() {
  useUnsavedChangesNavigationGuard();
  return <Outlet />;
}

const open = (path: string) => {
  const router = createMemoryRouter(
    createRoutesFromElements(<Route element={<Shell />}>{salesOrderRoutes}</Route>),
    { initialEntries: [path] },
  );
  render(
    <I18nProvider>
      <RouterProvider router={router} />
    </I18nProvider>,
  );
  return router;
};
const url = (router: ReturnType<typeof open>) =>
  router.state.location.pathname + router.state.location.search;

const customerInput = () =>
  screen.findByPlaceholderText(/Buscar por RUC/, {}, { timeout: 5000 }) as Promise<HTMLInputElement>;
const term = () => document.querySelector<HTMLSelectElement>('select[name="paymentTermId"]')!;
const notes = () => document.querySelector<HTMLTextAreaElement>('textarea[name="notes"]')!;
const itemSearch = () => screen.getByLabelText("Buscar producto o servicio") as HTMLInputElement;

const pickCustomer = async () => {
  fireEvent.change(await customerInput(), { target: { value: "cliente" } });
  fireEvent.click(await screen.findByText("Cliente Uno", {}, { timeout: 2000 }));
};
const addLine = async () => {
  fireEvent.change(itemSearch(), { target: { value: "insta" } });
  fireEvent.click(await screen.findByRole("button", { name: /agregar/i }, { timeout: 2000 }));
  await screen.findByText("SRV — Instalación");
};
const fill = async () => {
  await screen.findByRole("option", { name: "Contado" }, { timeout: 5000 });
  await pickCustomer();
  await waitFor(() => expect(term().value).toBe("term-1"));
  fireEvent.change(notes(), { target: { value: "Entregar hoy" } });
  await addLine();
};
const press = async (name: string) => {
  const button = () => screen.getByRole("button", { name }) as HTMLButtonElement;
  await waitFor(() => expect(button().disabled).toBe(false), { timeout: 2000 });
  fireEvent.click(button());
};
const created = (call: number) => vi.mocked(salesOrderService.create).mock.calls[call][0];

beforeEach(() => {
  granted.clear();
  granted.add("sales.orders.view").add("sales.orders.create");
  useAuthStore.setState({ isAuthenticated: true });
  useActiveBranchStore.setState({ branch: { id: "branch-a" } as never });
  vi.mocked(salesOrderService.list).mockResolvedValue({ items: [], total: 0, page: 1, pageSize: 25 });
  vi.mocked(salesOrderService.create).mockResolvedValue({ id: "ord-9" } as never);
  vi.mocked(salesOrderService.getById).mockReturnValue(new Promise(() => {}));
  vi.mocked(salesOrderService.searchItems).mockResolvedValue([ITEM] as never);
  vi.mocked(salesOrderService.itemPricing).mockResolvedValue({ presentationUnitPrice: 15 } as never);
  vi.mocked(salesOrderService.stock).mockResolvedValue([]);
  vi.mocked(salesOrderService.calculate).mockImplementation(
    async ({ lines }) =>
      ({ lines: lines.map(() => ({ taxInclusiveTotal: 11.5, taxes: [] })), totals: TOTALS }) as never,
  );
  vi.mocked(warehouseLookupFacade.list).mockResolvedValue([]);
  vi.mocked(paymentTermLookupFacade.list).mockResolvedValue([
    { id: "term-1", name: "Contado", isActive: true },
  ] as never);
  vi.mocked(customerLookupFacade.searchCustomers).mockResolvedValue([
    { id: "cust-1", fullName: "Cliente Uno", identificationNumber: "1710034065", isActive: true },
  ] as never);
  vi.mocked(businessPartnerLookupFacade.getSalesSettings).mockResolvedValue({
    paymentTermId: "term-1",
  } as never);
});
afterEach(() => {
  cleanup();
  vi.clearAllMocks();
  useAuthStore.setState({ isAuthenticated: false });
  useActiveBranchStore.setState({ branch: null });
});

describe("Gestión de Ventas — acceso inicial", () => {
  it("con permiso de creación abre el formulario sin consultar el listado", async () => {
    const router = open("/sales/orders");

    await customerInput();
    expect(url(router)).toBe("/sales/orders/new");
    expect(salesOrderService.list).not.toHaveBeenCalled();
    expect(screen.queryByRole("button", { name: "Volver" })).toBeNull();
  });

  it("sin permiso de creación muestra el listado y no redirige", async () => {
    granted.delete("sales.orders.create");
    const router = open("/sales/orders");

    expect(await screen.findByText("No hay órdenes de pedido.", {}, { timeout: 5000 })).toBeTruthy();
    expect(url(router)).toBe("/sales/orders");
  });

  it("consulta el listado de forma explícita y vuelve al alta sin ciclos", async () => {
    const router = open("/sales/orders");
    await customerInput();

    fireEvent.click(screen.getByRole("button", { name: "Consultar pedidos" }));
    await screen.findByText("No hay órdenes de pedido.", {}, { timeout: 5000 });
    expect(url(router)).toBe("/sales/orders?view=list");

    fireEvent.click(screen.getByRole("button", { name: "Nueva orden de pedido" }));
    await customerInput();
    expect(url(router)).toBe("/sales/orders/new");

    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));
    await screen.findByText("No hay órdenes de pedido.");
    expect(url(router)).toBe("/sales/orders?view=list");
  });
});

describe("Guardar y nuevo", () => {
  it("dos pedidos idénticos consecutivos usan claves distintas y parten de un formulario limpio", async () => {
    const router = open("/sales/orders/new");
    await fill();
    await press("Guardar y nuevo");

    await waitFor(() => expect(message.success).toHaveBeenCalledTimes(1));
    const input = await customerInput();
    await waitFor(() => expect(document.activeElement).toBe(input));
    expect(input.value).toBe("");
    expect(term().value).toBe("");
    expect(notes().value).toBe("");
    expect(itemSearch().value).toBe("");
    expect(screen.queryByText("SRV — Instalación")).toBeNull();
    expect(screen.queryByText("11.50")).toBeNull();
    expect(url(router)).toBe("/sales/orders/new");

    // El pedido nuevo no hereda el estado «enviado»: no muestra errores hasta intentar guardar.
    fireEvent.change(notes(), { target: { value: "x" } });
    fireEvent.change(notes(), { target: { value: "" } });
    expect(document.querySelector(".zh-field-hint--error")).toBeNull();

    await fill();
    await press("Guardar y nuevo");
    await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(2));

    const { clientRequestId: first, ...firstData } = created(0);
    const { clientRequestId: second, ...secondData } = created(1);
    expect(secondData).toEqual(firstData);
    expect(first).toBeTruthy();
    expect(second).toBeTruthy();
    expect(second).not.toBe(first);
    // Los catálogos vigentes se reutilizan.
    expect(paymentTermLookupFacade.list).toHaveBeenCalledTimes(1);
    expect(warehouseLookupFacade.list).toHaveBeenCalledTimes(1);
  });

  it("Guardar y ver abre el detalle sin pedir confirmación", async () => {
    const router = open("/sales/orders/new");
    await fill();
    await press("Guardar y ver");

    await waitFor(() => expect(url(router)).toBe("/sales/orders/ord-9"));
    expect(message.confirm).not.toHaveBeenCalled();
  });

  it("un fallo conserva los datos y el reintento usa la misma clave, con cualquiera de las acciones", async () => {
    vi.mocked(salesOrderService.create).mockRejectedValueOnce(new Error("sin respuesta"));
    open("/sales/orders/new");
    await fill();
    await press("Guardar y nuevo");

    await screen.findByText("No se pudo guardar el pedido.");
    expect(screen.getByText("Cliente Uno")).toBeTruthy();
    expect(screen.getByText("SRV — Instalación")).toBeTruthy();
    expect(term().value).toBe("term-1");
    expect(notes().value).toBe("Entregar hoy");

    await press("Guardar y ver");
    await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(2));
    expect(created(1)).toEqual(created(0));
  });

  it("no envía dos veces mientras un guardado está en curso", async () => {
    let finish!: (value: never) => void;
    vi.mocked(salesOrderService.create).mockReturnValueOnce(new Promise((done) => { finish = done; }));
    open("/sales/orders/new");
    await fill();
    const form = notes().closest("form")!;
    await press("Guardar y nuevo");
    fireEvent.submit(form);
    await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(1));
    fireEvent.submit(form);
    expect((screen.getByRole("button", { name: "Guardar y ver" }) as HTMLButtonElement).disabled).toBe(true);

    await act(async () => finish({ id: "ord-9" } as never));
    expect(await customerInput()).toBeTruthy();
    expect(salesOrderService.create).toHaveBeenCalledTimes(1);
  });

  it("una respuesta pendiente del pedido anterior no altera el siguiente, aun con el mismo cliente", async () => {
    let late!: (value: never) => void;
    vi.mocked(businessPartnerLookupFacade.getSalesSettings)
      .mockReturnValueOnce(new Promise((done) => { late = done; }))
      .mockResolvedValue(null as never);
    open("/sales/orders/new");
    await screen.findByRole("option", { name: "Contado" }, { timeout: 5000 });
    await pickCustomer();
    fireEvent.change(term(), { target: { value: "term-1" } });
    await addLine();
    await press("Guardar y nuevo");
    await waitFor(() => expect(message.success).toHaveBeenCalledTimes(1));

    await pickCustomer();
    await act(async () => late({ paymentTermId: "term-1" } as never));
    expect(term().value).toBe("");
  });

  describe("bodega del buscador", () => {
    const warehouse = () => document.querySelector(".zh-wh-selector__label")!.textContent;
    const pickWarehouse = (name: string) => {
      fireEvent.click(document.querySelector(".zh-wh-selector__trigger")!);
      fireEvent.click(screen.getByText(name, { selector: ".zh-wh-selector__row-name" }));
      expect(warehouse()).toBe(name);
    };
    const switchBranch = (id: string) =>
      act(async () => useActiveBranchStore.setState({ branch: { id } as never }));
    beforeEach(() => {
      vi.mocked(warehouseLookupFacade.list).mockResolvedValue([
        { id: "wh-a", name: "Bodega A" },
      ] as never);
      vi.mocked(salesOrderService.searchItems).mockResolvedValue([
        { ...ITEM, participatesInInventory: true },
      ] as never);
    });

    it("se conserva para el siguiente pedido de la misma sucursal", async () => {
      open("/sales/orders/new");
      await customerInput();
      pickWarehouse("Bodega A");
      await fill();
      await press("Guardar y nuevo");
      await waitFor(() => expect(message.success).toHaveBeenCalledTimes(1));
      expect(warehouse()).toBe("Bodega A");

      await fill();
      await press("Guardar y nuevo");
      await waitFor(() => expect(salesOrderService.create).toHaveBeenCalledTimes(2));
      expect(created(1).lines[0].warehouseId).toBe("wh-a");
    });

    it("no pasa a otra sucursal ni reaparece al volver", async () => {
      open("/sales/orders/new");
      await customerInput();
      pickWarehouse("Bodega A");

      await switchBranch("branch-b");
      expect(warehouse()).not.toBe("Bodega A");
      await switchBranch("branch-a");
      expect(warehouse()).not.toBe("Bodega A");
    });

    it("se limpia si no figura entre las bodegas cargadas para la sucursal activa", async () => {
      open("/sales/orders/new");
      await customerInput();
      // Las bodegas de la nueva sucursal no llegan: la lista visible aún es la de la anterior.
      vi.mocked(warehouseLookupFacade.list).mockReturnValue(new Promise(() => {}));
      await switchBranch("branch-b");
      pickWarehouse("Bodega A");
      await fill();
      await press("Guardar y nuevo");
      await waitFor(() => expect(message.success).toHaveBeenCalledTimes(1));
      expect(warehouse()).not.toBe("Bodega A");
    });
  });

  it("protege los cambios sin guardar al consultar pedidos; tras guardar no pregunta", async () => {
    vi.mocked(message.confirm).mockResolvedValue(false);
    const router = open("/sales/orders/new");
    await fill();
    fireEvent.click(screen.getByRole("button", { name: "Consultar pedidos" }));
    await waitFor(() => expect(message.confirm).toHaveBeenCalledTimes(1));
    expect(url(router)).toBe("/sales/orders/new");
    expect(screen.getByText("SRV — Instalación")).toBeTruthy();

    await press("Guardar y nuevo");
    await waitFor(() => expect(message.success).toHaveBeenCalledTimes(1));
    await customerInput();
    fireEvent.click(screen.getByRole("button", { name: "Consultar pedidos" }));
    await waitFor(() => expect(url(router)).toBe("/sales/orders?view=list"));
    expect(message.confirm).toHaveBeenCalledTimes(1);
  });
});
