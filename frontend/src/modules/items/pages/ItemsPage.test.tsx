// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  act,
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
} from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ItemsPage } from "./ItemsPage";
import { itemService } from "../api/itemService";
import { itemTypeService } from "../api/itemTypeService";
import { useItemUiStore } from "../store/itemUiStore";
import { invalidateItemTypeOptionsCache } from "../hooks/useItemTypeOptions";
import { message } from "../../../lib/messages";
import type { ItemDto } from "../../../types/items";
import { useAuthStore } from "../../../store/authStore";

vi.mock("../../../i18n/i18n", () => ({
  useI18n: () => ({
    t: (_key: string, fallback?: string) => fallback ?? _key,
  }),
  // DS-HELP-02: la ayuda general del encabezado resuelve su contenido con useOptionalI18n.
  useOptionalI18n: () => ({
    t: (_key: string, fallback?: string) => fallback ?? _key,
  }),
}));

const permissionState = vi.hoisted(() => ({ denied: new Set<string>() }));
const openLabelPrint = vi.hoisted(() => vi.fn((_rows: { itemId: string }[]) => true));
vi.mock("../../labels/facades/labelPrintNavigationFacade", () => ({
  LABEL_PRINT_MAX_REFERENCES: 200,
  useOpenLabelPrint: () => openLabelPrint,
}));

vi.mock("../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({
    canShow: (key: string) => !permissionState.denied.has(key),
  }),
}));

vi.mock("../components/ItemForm/ItemFormTabs", () => ({
  ItemFormTabs: ({ itemId, disabled }: { itemId?: string; disabled?: boolean }) => (
    <div data-testid="item-form">{`${itemId}:${String(disabled)}`}</div>
  ),
}));

vi.mock("../api/itemService", () => ({
  itemService: {
    getAll: vi.fn().mockResolvedValue({
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 50,
    }),
    create: vi.fn(),
    update: vi.fn(),
    enable: vi.fn().mockResolvedValue(true),
    disable: vi.fn().mockResolvedValue(true),
  },
}));

vi.mock("../api/itemTypeService", () => ({
  itemTypeService: {
    list: vi.fn().mockResolvedValue([
      {
        id: "type-physical",
        code: "PHYSICAL",
        name: "Físico",
        isActive: true,
        sortOrder: 1,
      },
      {
        id: "type-service",
        code: "SERVICE",
        name: "Servicio",
        isActive: true,
        sortOrder: 2,
      },
    ]),
  },
}));

vi.mock("../../../lib/messages", () => ({
  message: {
    success: vi.fn(),
    error: vi.fn(),
    warning: vi.fn(),
    confirm: vi.fn(),
  },
}));

const ACTIVE_ITEM: ItemDto = {
  id: "item-1",
  sku: "SKU-001",
  shortName: "Producto Uno",
  description: "Descripción de Producto Uno",
  itemTypeId: "type-physical",
  itemTypeName: "Físico",
  categoryNodeId: null,
  brandId: null,
  defaultUomCode: "UNI",
  defaultUomAbbrev: "u",
  isForSale: true,
  isFavorite: false,
  isEcommerceActive: false,
  participatesInInventory: true,
  stockControlEnabled: true,
  nature: "Product",
  companyId: "company-1",
  tracksLot: false,
  tracksSeries: false,
  baseSalePrice: 10,
  isActive: true,
  createdAt: "2026-08-01T00:00:00Z",
  updatedAt: null,
};

function openListTab() {
  useItemUiStore.setState({
    activeTab: "listado",
    editingItemId: null,
    readOnly: false,
    searchTerm: "",
    filterIsActive: undefined,
    filterItemTypeId: undefined,
  });
}

async function renderItemsPage() {
  openListTab();
  render(<MemoryRouter><ItemsPage /></MemoryRouter>);
  await waitFor(() => {
    expect(itemService.getAll).toHaveBeenCalled();
  });
}

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

beforeEach(() => {
  invalidateItemTypeOptionsCache();
  openListTab();
  vi.mocked(message.confirm).mockResolvedValue(true);
  permissionState.denied.clear();
});

describe("ItemsPage listado", () => {
  it("seleccionar Inactivo y Activo recarga con isActive false/true", async () => {
    await renderItemsPage();

    const statusSelect = screen.getByDisplayValue("Todos los estados");

    fireEvent.change(statusSelect, { target: { value: "false" } });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ isActive: false }),
      );
    });

    fireEvent.change(statusSelect, { target: { value: "true" } });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ isActive: true }),
      );
    });
  });

  it("seleccionar Todos los estados recarga sin isActive", async () => {
    await renderItemsPage();

    const statusSelect = screen.getByDisplayValue("Todos los estados");

    fireEvent.change(statusSelect, { target: { value: "false" } });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ isActive: false }),
      );
    });

    fireEvent.change(statusSelect, { target: { value: "" } });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ isActive: undefined }),
      );
    });
  });

  it("buscar por SKU o nombre recarga con search", async () => {
    await renderItemsPage();

    fireEvent.change(screen.getByPlaceholderText("Buscar por SKU o nombre..."), {
      target: { value: "8431" },
    });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ search: "8431" }),
      );
    });
  });

  it("usa tipos dinámicos en ZhSelect y recarga con itemTypeId", async () => {
    await renderItemsPage();

    await waitFor(() => {
      expect(itemTypeService.list).toHaveBeenCalledWith(true);
    });

    const typeSelect = screen.getByDisplayValue("Todos los tipos");
    expect(typeSelect.className).toContain("zh-select");
    expect(screen.getByText("Físico")).toBeTruthy();
    expect(screen.getByText("Servicio")).toBeTruthy();

    fireEvent.change(typeSelect, { target: { value: "type-service" } });

    await waitFor(() => {
      expect(itemService.getAll).toHaveBeenLastCalledWith(
        expect.objectContaining({ itemTypeId: "type-service" }),
      );
    });
  });

  it("muestra empty state filtrado con i18n y no usa estilos inline", async () => {
    const { container } = render(<MemoryRouter><ItemsPage /></MemoryRouter>);

    await waitFor(() => {
      expect(
        screen.getByText("Cambie la búsqueda, estado o tipo para ver más resultados."),
      ).toBeTruthy();
    });

    expect(container.querySelector("[style]")).toBeNull();
  });
});

describe("ItemsPage — deshabilitar/habilitar ítem: confirmación y feedback (CRITICAL-CONFIRMATIONS-INVENTORY-ACCOUNTING-05)", () => {
  beforeEach(() => {
    vi.mocked(itemService.getAll).mockResolvedValue({
      items: [ACTIVE_ITEM],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 50,
    });
  });

  it("pide confirmación antes de deshabilitar, aclarando que no borra histórico", async () => {
    vi.mocked(itemService.disable).mockResolvedValue(true);
    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());

    fireEvent.click(screen.getByRole("button", { name: "Deshabilitar" }));

    await waitFor(() => {
      expect(message.confirm).toHaveBeenCalledTimes(1);
      expect(itemService.disable).toHaveBeenCalledWith("item-1");
    });
    const options = vi.mocked(message.confirm).mock.calls[0][0];
    expect(String(options.message)).toMatch(/dejará de estar disponible/i);
    expect(String(options.message)).toMatch(/no se eliminan/i);
  });

  it("si se cancela, no llama a itemService.disable", async () => {
    vi.mocked(message.confirm).mockResolvedValue(false);
    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());

    fireEvent.click(screen.getByRole("button", { name: "Deshabilitar" }));

    await waitFor(() => expect(message.confirm).toHaveBeenCalled());
    expect(itemService.disable).not.toHaveBeenCalled();
  });

  it("al deshabilitar exitosamente muestra message.success", async () => {
    vi.mocked(itemService.disable).mockResolvedValue(true);
    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());

    fireEvent.click(screen.getByRole("button", { name: "Deshabilitar" }));

    await waitFor(() =>
      expect(message.success).toHaveBeenCalledWith("Ítem deshabilitado."),
    );
  });

  it("si falla, muestra el mensaje real del backend y no muestra éxito", async () => {
    vi.mocked(itemService.disable).mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 409,
        data: { message: { user: "El ítem tiene movimientos pendientes." } },
      },
    });
    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());

    fireEvent.click(screen.getByRole("button", { name: "Deshabilitar" }));

    await waitFor(() =>
      expect(message.error).toHaveBeenCalledWith("El ítem tiene movimientos pendientes."),
    );
    expect(message.success).not.toHaveBeenCalled();
  });

  it("habilitar explica que vuelve a estar disponible", async () => {
    vi.mocked(itemService.getAll).mockResolvedValue({
      items: [{ ...ACTIVE_ITEM, isActive: false }],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 50,
    });
    vi.mocked(itemService.enable).mockResolvedValue(true);
    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());

    fireEvent.click(screen.getByRole("button", { name: "Habilitar" }));

    await waitFor(() => {
      expect(itemService.enable).toHaveBeenCalledWith("item-1");
    });
    const options = vi.mocked(message.confirm).mock.calls[0][0];
    expect(String(options.message)).toMatch(/volverá a estar disponible/i);
    await waitFor(() =>
      expect(message.success).toHaveBeenCalledWith("Ítem habilitado."),
    );
  });

  it("no usa window.confirm/window.prompt/alert", async () => {
    const confirmSpy = vi.spyOn(window, "confirm").mockReturnValue(true);
    const promptSpy = vi.spyOn(window, "prompt").mockReturnValue("");
    const alertSpy = vi.spyOn(window, "alert").mockImplementation(() => {});
    vi.mocked(itemService.disable).mockResolvedValue(true);

    await renderItemsPage();
    await waitFor(() => expect(screen.getByText("Producto Uno")).toBeTruthy());
    fireEvent.click(screen.getByRole("button", { name: "Deshabilitar" }));
    await waitFor(() => expect(itemService.disable).toHaveBeenCalled());

    expect(confirmSpy).not.toHaveBeenCalled();
    expect(promptSpy).not.toHaveBeenCalled();
    expect(alertSpy).not.toHaveBeenCalled();

    confirmSpy.mockRestore();
    promptSpy.mockRestore();
    alertSpy.mockRestore();
  });
});

describe("ItemsPage — enlace Ver ítem desde conflictos de códigos", () => {
  it("abre en modo consulta el ítem indicado en ?view=", async () => {
    render(
      <MemoryRouter initialEntries={["/products/items?view=item-42"]}>
        <ItemsPage />
      </MemoryRouter>,
    );
    await waitFor(() => {
      expect(useItemUiStore.getState()).toMatchObject({ editingItemId: "item-42", readOnly: true, activeTab: "nuevo" });
    });
    expect((await screen.findByTestId("item-form")).textContent).toBe("item-42:true");
  });
});

describe("ItemsPage — pestañas responsive automáticas (UIUX-GLOBAL-TABS-DEFAULT-01)", () => {
  it("tres pestañas: etiqueta móvil «Nuevo» con nombre accesible completo «Nuevo ítem»", async () => {
    await renderItemsPage();
    const tablist = screen.getByRole("tablist");
    expect(tablist.classList.contains("prd-tabs--responsive-three")).toBe(true);
    const nuevo = screen.getByRole("tab", { name: /^Nuevo ítem$/i });
    expect(nuevo.querySelector(".prd-tab-label--full")?.textContent).toMatch(/^Nuevo ítem$/i);
    expect(nuevo.querySelector(".prd-tab-label--mobile")?.textContent).toBe("Nuevo");
    fireEvent.click(nuevo);
    expect(nuevo.getAttribute("aria-selected")).toBe("true");
  });
});

describe("ItemsPage — generar etiquetas (LABELS-L3-C.3)", () => {
  const item = (n: number, isActive = true): ItemDto => ({ ...ACTIVE_ITEM, id: `item-${n}`, sku: `SKU-${n}`, shortName: `Producto ${n}`, isActive });
  const generateButton = () => screen.getByRole("button", { name: /Generar etiquetas \(\d+\)/ }) as HTMLButtonElement;
  const box = (sku: string) => screen.getByRole("checkbox", { name: `Seleccionar para etiquetas ${sku}` }) as HTMLInputElement;
  function listItems(items: ItemDto[]) {
    vi.mocked(itemService.getAll).mockResolvedValue({ items, totalCount: items.length, pageNumber: 1, pageSize: 50 });
  }

  it("con labels.generate e items.view traslada solo las referencias seleccionadas", async () => {
    listItems([item(1), item(2)]);
    await renderItemsPage();
    await screen.findByText("Producto 1");
    expect(generateButton().disabled).toBe(true);
    fireEvent.click(box("SKU-2"));
    fireEvent.click(box("SKU-1"));
    fireEvent.click(box("SKU-2"));
    expect(generateButton().textContent).toContain("(1)");
    fireEvent.click(generateButton());
    expect(openLabelPrint).toHaveBeenCalledTimes(1);
    expect(openLabelPrint).toHaveBeenCalledWith([{ itemId: "item-1" }]);
  });

  it("sin labels.generate no muestra la acción ni la selección", async () => {
    permissionState.denied.add("labels.generate");
    listItems([item(1)]);
    await renderItemsPage();
    await screen.findByText("Producto 1");
    expect(screen.queryByRole("button", { name: /Generar etiquetas/ })).toBeNull();
    expect(screen.queryByRole("checkbox")).toBeNull();
  });

  it("no permite seleccionar ítems inactivos", async () => {
    listItems([item(1, false)]);
    await renderItemsPage();
    await screen.findByText("Producto 1");
    expect(box("SKU-1").disabled).toBe(true);
  });

  it("limita la selección a 200 productos", async () => {
    listItems(Array.from({ length: 201 }, (_, i) => item(i + 1)));
    await renderItemsPage();
    await screen.findByText("Producto 1");
    const boxes = Array.from(document.querySelectorAll<HTMLInputElement>("input[type=checkbox]"));
    expect(boxes).toHaveLength(201);
    boxes.slice(0, 200).forEach((input) => fireEvent.click(input));
    expect(boxes[200].disabled).toBe(true);
    fireEvent.click(boxes[200]);
    expect(screen.getByText("Puede seleccionar hasta 200 productos para etiquetas.")).toBeTruthy();
    fireEvent.click(generateButton());
    expect(vi.mocked(openLabelPrint).mock.calls[0][0]).toHaveLength(200);
  }, 60000);

  it("descarta la selección al cambiar de empresa o sesión", async () => {
    listItems([item(1)]);
    await renderItemsPage();
    await screen.findByText("Producto 1");
    fireEvent.click(box("SKU-1"));
    expect(generateButton().textContent).toContain("(1)");
    act(() => useAuthStore.setState({ companySessionVersion: useAuthStore.getState().companySessionVersion + 1 }));
    await waitFor(() => expect(generateButton().textContent).toContain("(0)"));
    expect(box("SKU-1").checked).toBe(false);
  });
});
