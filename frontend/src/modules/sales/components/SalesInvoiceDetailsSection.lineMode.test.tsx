// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup, fireEvent, waitFor } from "@testing-library/react";
import { useRef, useState } from "react";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import type { InvoiceItemSearchResultDto } from "../api/invoiceItemSearchService";
import type { SalesLineAddMode } from "../utils/salesCalc";

// SALES-INDEPENDENT-LINES-01: selector Normal / Nueva línea del buscador. El consumo del modo lo
// prueba useSalesPage.posHardening.test.ts; aquí, que toda vía de incorporación (escáner, código
// digitado, buscador) llega con el modo vigente y que teclado y foco no interrumpen el escaneo.

const searchMock = vi.fn();
vi.mock("../api/invoiceItemSearchService", () => ({
  invoiceItemSearchService: { search: (...args: unknown[]) => searchMock(...args) },
}));

afterEach(() => {
  cleanup();
  searchMock.mockReset();
});

const result = { id: "item-1", sku: "15865", description: "CLUB 850CC", packagingLevels: [] } as unknown as
  InvoiceItemSearchResultDto;

/** Doble mínimo del contrato de useSalesPage: un éxito consume "newLine", un fallo lo conserva. */
function Harness({ fail = false, seen }: { fail?: boolean; seen: SalesLineAddMode[] }) {
  const [mode, setMode] = useState<SalesLineAddMode>("normal");
  const modeRef = useRef(mode);
  modeRef.current = mode;
  return (
    <SalesInvoiceDetailsSection
      lines={[]} readOnly={false} disabled={false}
      onRemoveLine={vi.fn()} onUpdateLine={vi.fn()} onUpdateLineWarehouse={vi.fn()}
      onAddItemLine={async () => {
        seen.push(modeRef.current);
        if (!fail) setMode("normal");
      }}
      warehouses={[]} selectedWarehouseId="" onWarehouseChange={vi.fn()} vatRates={{ "10": 15 }}
      lineAddMode={mode} onLineAddModeChange={setMode}
    />
  );
}

const input = () => screen.getByRole("textbox") as HTMLInputElement;
const newLineBtn = () => screen.getByRole("button", { name: "Nueva línea" });
const normalBtn = () => screen.getByRole("button", { name: "Normal" });

describe("SALES-INDEPENDENT-LINES-01 — selector de incorporación", () => {
  it("Normal es el predeterminado; sin onLineAddModeChange no se renderiza el selector", () => {
    const { unmount } = render(<Harness seen={[]} />);
    expect(normalBtn().getAttribute("aria-pressed")).toBe("true");
    expect(newLineBtn().getAttribute("aria-pressed")).toBe("false");
    unmount();
    render(
      <SalesInvoiceDetailsSection lines={[]} readOnly={false} disabled={false} onRemoveLine={vi.fn()}
        onUpdateLine={vi.fn()} onAddItemLine={vi.fn()} onUpdateLineWarehouse={vi.fn()} warehouses={[]}
        selectedWarehouseId="" onWarehouseChange={vi.fn()} />,
    );
    expect(screen.queryByRole("group", { name: /Modo de incorporación/ })).toBeNull();
  });

  it("escáner (código + Enter antes del debounce) incorpora con Nueva línea y vuelve a Normal con el foco en el buscador", async () => {
    searchMock.mockResolvedValue([result]);
    const seen: SalesLineAddMode[] = [];
    render(<Harness seen={seen} />);
    fireEvent.mouseDown(newLineBtn());
    fireEvent.click(newLineBtn());
    expect(document.activeElement).toBe(input());
    expect(input().placeholder).toMatch(/Nueva línea/);
    fireEvent.change(input(), { target: { value: "15865" } });
    fireEvent.keyDown(input(), { key: "Enter" });
    await waitFor(() => expect(seen).toEqual(["newLine"]));
    await waitFor(() => expect(normalBtn().getAttribute("aria-pressed")).toBe("true"));
    await waitFor(() => expect(input().disabled).toBe(false));
  });

  it("código digitado y selección en el buscador llegan con el modo vigente", async () => {
    searchMock.mockResolvedValue([result]);
    const seen: SalesLineAddMode[] = [];
    render(<Harness seen={seen} />);
    fireEvent.change(input(), { target: { value: "15865" } });
    await screen.findByText("CLUB 850CC");
    fireEvent.keyDown(input(), { key: "Enter" }); // código digitado, resultados ya cargados
    await waitFor(() => expect(seen).toEqual(["normal"]));

    fireEvent.click(newLineBtn());
    fireEvent.change(input(), { target: { value: "club" } });
    fireEvent.click(await screen.findByRole("button", { name: /agregar/i })); // buscador
    await waitFor(() => expect(seen).toEqual(["normal", "newLine"]));
    await waitFor(() => expect(normalBtn().getAttribute("aria-pressed")).toBe("true"));
  });

  it("F4 alterna desde el buscador; Esc cierra resultados primero y luego cancela Nueva línea", async () => {
    searchMock.mockResolvedValue([result]);
    render(<Harness seen={[]} />);
    input().focus();
    fireEvent.keyDown(input(), { key: "F4" });
    expect(newLineBtn().getAttribute("aria-pressed")).toBe("true");
    expect(document.activeElement).toBe(input());

    fireEvent.change(input(), { target: { value: "15865" } });
    await screen.findByText("CLUB 850CC");
    fireEvent.keyDown(input(), { key: "Escape" });
    expect(screen.queryByText("CLUB 850CC")).toBeNull();
    expect(newLineBtn().getAttribute("aria-pressed")).toBe("true");
    fireEvent.keyDown(input(), { key: "Escape" });
    expect(normalBtn().getAttribute("aria-pressed")).toBe("true");

    fireEvent.keyDown(input(), { key: "F4" });
    fireEvent.keyDown(input(), { key: "F4" });
    expect(normalBtn().getAttribute("aria-pressed")).toBe("true");
  });

  it("F4 no actúa desde otro campo editable (mismo guard que F2)", () => {
    render(<Harness seen={[]} />);
    const external = document.createElement("input");
    document.body.appendChild(external);
    external.focus();
    fireEvent.keyDown(external, { key: "F4" });
    expect(normalBtn().getAttribute("aria-pressed")).toBe("true");
    expect(document.activeElement).toBe(external);
    document.body.removeChild(external);
  });

  it("una incorporación fallida conserva Nueva línea", async () => {
    searchMock.mockResolvedValue([result]);
    const seen: SalesLineAddMode[] = [];
    render(<Harness fail seen={seen} />);
    fireEvent.click(newLineBtn());
    fireEvent.change(input(), { target: { value: "15865" } });
    fireEvent.keyDown(input(), { key: "Enter" });
    await waitFor(() => expect(seen).toEqual(["newLine"]));
    expect(newLineBtn().getAttribute("aria-pressed")).toBe("true");
  });

  it("búsqueda sin resultados no incorpora ni consume el modo", async () => {
    searchMock.mockResolvedValue([]);
    const seen: SalesLineAddMode[] = [];
    render(<Harness seen={seen} />);
    fireEvent.click(newLineBtn());
    fireEvent.change(input(), { target: { value: "000000" } });
    fireEvent.keyDown(input(), { key: "Enter" });
    await waitFor(() => expect(searchMock).toHaveBeenCalled());
    await screen.findByText(/Sin resultados/);
    expect(seen).toEqual([]);
    expect(newLineBtn().getAttribute("aria-pressed")).toBe("true");
  });
});
