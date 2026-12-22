// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { itemLookupFacade } from "../../items/facades/itemLookupFacade";
import { priceListLookupFacade } from "../../pricing/facades/priceListLookupFacade";
import { labelPrintingService, type LabelPreparation, type LabelPrintDefault, type LabelPrintPdf, type LabelPrintRequest } from "../api/labelsService";
import { LabelPrintPage } from "./LabelPrintPage";
import { LabelPrintReview } from "../components/LabelPrintResult";
import { readLabelPrintSelection, useOpenLabelPrint, type LabelPrintReference } from "../facades/labelPrintNavigationFacade";
import { setPrecisionPolicyForTests } from "../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";

vi.mock("../../items/facades/itemPickerFacade", () => ({
  ItemLookupPicker: ({ onSelect, disabled }: { onSelect: (item: unknown) => void; disabled?: boolean }) =>
    <button type="button" disabled={disabled} onClick={() => onSelect({ id: "i1", sku: "SKU1", shortName: "Arroz" })}>pick</button>,
}));

const template = { id: "t1", name: "Góndola", versionId: "v1", versionNumber: 3, widthMm: 50, heightMm: 30 };
const paper = { id: "p1", name: "Rollo", definition: { name: "Rollo", isRoll: true, widthMm: 50, heightMm: 30, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 } };
const central: LabelPrintDefault = { context: "Central", templateId: "t1", templateVersionId: "v1", paperFormatId: "p1", profileName: "Térmica", dpi: 203, isValid: true };
const pdf: LabelPrintPdf = { blob: new Blob(["%PDF"], { type: "application/pdf" }), labelCount: 1, pageCount: 1, resolvedAtUtc: "2026-12-17T10:00:00Z", noticeCount: 0 };
function preparation(request: LabelPrintRequest): LabelPreparation {
  return {
    configuration: { context: "Central", templateId: "t1", templateName: "Góndola", templateVersionId: "v1", versionNumber: 3, templateSource: "Default", paperFormatId: "p1", paperName: "Rollo", paperSource: "Default", profileName: "Térmica", dpi: 203, profileSource: "Default", priceListId: null },
    rows: request.rows.map(r => ({ ...r, data: { productName: "Arroz", sku: "SKU1", brand: null, presentationName: "Funda", baseQuantity: "1", finalPrice: 1.25, currencyCode: "USD", barcodeValue: "786", barcodeType: "Ean13" } })),
    labelCount: 1, pageCount: 1, notices: [{ code: "TruncatedText", elementId: "e1", selectionId: request.rows[0]?.selectionId ?? null }], resolvedAtUtc: "2026-12-17T10:00:00Z", fingerprint: "a".repeat(64),
  };
}
function httpError(status: number, code?: string) {
  return new AxiosError("Rejected", undefined, undefined, undefined, { status, data: code ? { code, message: "stale" } : {}, statusText: "Rejected", headers: {}, config: { headers: {} } } as never);
}
function deferred<T>() { let resolve!: (v: T) => void; const promise = new Promise<T>(r => { resolve = r; }); return { promise, resolve }; }
function mount() { return render(<MemoryRouter><I18nProvider><LabelPrintPage /></I18nProvider></MemoryRouter>); }
const createUrl = vi.fn(() => "blob:pdf");
const revokeUrl = vi.fn();

async function addRow() {
  fireEvent.click(await screen.findByRole("button", { name: "pick" }));
  await screen.findByText("SKU1 · Arroz");
}
async function prepared() {
  await addRow();
  fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
  await screen.findByText("Revisión de datos preparados");
}

beforeEach(() => {
  localStorage.clear();
  setPrecisionPolicyForTests(TEST_PRECISION_POLICY);
  useAuthStore.setState({ user: null, isAuthenticated: false, companySessionVersion: 1 });
  useSessionStore.setState({ isLoaded: true, authorization: { roles: [], permissions: ["labels.generate", "items.view", "pricing.view"] } });
  Object.assign(URL, { createObjectURL: createUrl, revokeObjectURL: revokeUrl });
  createUrl.mockClear(); revokeUrl.mockClear();
  vi.spyOn(labelPrintingService, "templates").mockResolvedValue([template]);
  vi.spyOn(labelPrintingService, "papers").mockResolvedValue([paper]);
  vi.spyOn(labelPrintingService, "contextDefault").mockResolvedValue(central);
  vi.spyOn(labelPrintingService, "prepare").mockImplementation(async request => preparation(request));
  vi.spyOn(labelPrintingService, "generate").mockResolvedValue(pdf);
  vi.spyOn(priceListLookupFacade, "list").mockResolvedValue([]);
  vi.spyOn(itemLookupFacade, "getById").mockResolvedValue({ variants: [], packagingLevels: [
    { id: "pk1", name: "Funda", uomAbbrev: "u", isActive: true }, { id: "pk2", name: "Caja", uomAbbrev: "u", isActive: true },
  ] } as never);
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });

describe("Label printing (Central)", () => {
  it("shows only the variant code when its description is blank", async () => {
    vi.mocked(itemLookupFacade.getById).mockResolvedValue({ variants: [
      { id: "variant1", sku: "901002001", name: "   ", isActive: true },
    ], packagingLevels: [] } as never);
    mount();
    await addRow();
    const option = await screen.findByRole("option", { name: "901002001", exact: true });
    expect(option.textContent).toBe("901002001");
  });
  for (const mode of ["matching", "default", "different"] as const) {
    it(`shows effective configuration only for defaults or differences: ${mode}`, () => {
      const request: LabelPrintRequest = { context: "Central", rows: [], templateId: "t1", templateVersionId: "v1", paperFormatId: "p1", profileName: "Térmica", dpi: 203 };
      const result = preparation(request);
      result.configuration.templateSource = mode === "default" ? "Default" : "Explicit";
      result.configuration.paperSource = mode === "default" ? "Default" : "Explicit";
      result.configuration.profileSource = mode === "default" ? "Default" : "Explicit";
      if (mode === "different") {
        result.configuration.templateVersionId = "v2";
        result.configuration.paperFormatId = "p2";
        result.configuration.dpi = 300;
      }
      render(<I18nProvider><LabelPrintReview prepared={{ request, result }} /></I18nProvider>);
      const review = document.querySelector(".lbl-review")!;
      expect(review.textContent?.includes("Góndola v3")).toBe(mode !== "matching");
      expect(review.textContent?.includes("Rollo")).toBe(mode !== "matching");
      expect(review.textContent?.includes("Térmica")).toBe(mode !== "matching");
    });
  }
  it("denies the screen without labels.generate", async () => {
    useSessionStore.setState({ authorization: { roles: [], permissions: ["labels.manage", "items.view"] } });
    mount();
    expect(screen.queryByRole("button", { name: "Preparar" })).toBeNull();
    expect(labelPrintingService.templates).not.toHaveBeenCalled();
  });

  it("offers the valid default without picking an arbitrary option and omits it from the request", async () => {
    mount();
    const select = await screen.findByLabelText("Plantilla publicada");
    expect((select as HTMLSelectElement).value).toBe("");
    // Only pertinent controls: the valid default is summarised and the explicit configuration stays folded.
    expect(screen.getByText("Góndola · Rollo · Térmica (203 DPI)")).toBeTruthy();
    const customize = screen.getByRole("button", { name: "Cambiar configuración" });
    expect(customize.getAttribute("aria-expanded")).toBe("false");
    expect(screen.queryByRole("option", { name: "Default del contexto Central: Góndola" })).toBeNull();
    fireEvent.click(customize);
    expect(screen.getByRole("option", { name: "Default del contexto Central: Góndola" })).toBeTruthy();
    await prepared();
    const request = vi.mocked(labelPrintingService.prepare).mock.calls[0][0];
    expect(request).toEqual({ context: "Central", rows: [{ selectionId: expect.any(String), itemId: "i1", variantId: null, packagingLevelId: null, copies: 1 }] });
    expect(screen.getByText(/Texto truncado en la etiqueta \(fila 1\)/)).toBeTruthy();
  });

  it("presents the flow in four ordered steps and enables the PDF step only after preparing", async () => {
    mount(); await screen.findByText("Góndola · Rollo · Térmica (203 DPI)");
    const titles = [...document.querySelectorAll(".zh-form-section-title")].map(v => v.textContent);
    expect(titles).toEqual(["1. Productos y presentaciones", "2. Configuración", "3. Preparación y revisión", "4. PDF, descarga e impresión"]);
    expect(screen.getByText("Disponible después de preparar y revisar los datos.")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Generar PDF" }) as HTMLButtonElement).disabled).toBe(true);
    await prepared();
    expect(screen.getByText("1 fila · 1 etiqueta")).toBeTruthy();
    expect(screen.getByText("1 etiqueta en 1 página")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Generar PDF" })).toBeTruthy();
  });

  it("requires explicit choices when the default is missing and sends them jointly", async () => {
    vi.mocked(labelPrintingService.contextDefault).mockRejectedValue(httpError(404));
    mount();
    await screen.findByText(/Sin configuración predeterminada para Central/);
    await addRow();
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await screen.findByText("Seleccione una plantilla publicada.");
    expect(labelPrintingService.prepare).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(/^Plantilla publicada/), { target: { value: "t1" } });
    fireEvent.change(screen.getByLabelText(/^Formato de papel/), { target: { value: "p1" } });
    fireEvent.change(screen.getByLabelText(/^Nombre del perfil de impresión/), { target: { value: "Láser" } });
    fireEvent.change(screen.getByLabelText(/^Resolución de la impresora/), { target: { value: "300" } });
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await waitFor(() => expect(labelPrintingService.prepare).toHaveBeenCalledTimes(1));
    expect(vi.mocked(labelPrintingService.prepare).mock.calls[0][0]).toMatchObject({ templateId: "t1", templateVersionId: "v1", paperFormatId: "p1", profileName: "Láser", dpi: 300 });
  });

  it("shows an invalid default and blocks preparation without explicit components", async () => {
    vi.mocked(labelPrintingService.contextDefault).mockResolvedValue({ ...central, templateVersionId: null, isValid: false });
    mount();
    await screen.findByText(/no es válida/);
    await addRow();
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await screen.findByText("Seleccione un formato activo.");
    expect(labelPrintingService.prepare).not.toHaveBeenCalled();
  });

  it("generates once with the prepared request and reuses the same PDF for download and print", async () => {
    mount(); await prepared();
    const request = vi.mocked(labelPrintingService.prepare).mock.calls[0][0];
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await screen.findByTitle("Vista previa PDF");
    expect(labelPrintingService.generate).toHaveBeenCalledTimes(1);
    expect(vi.mocked(labelPrintingService.generate).mock.calls[0].slice(0, 2)).toEqual([request, "a".repeat(64)]);
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    fireEvent.click(screen.getByRole("button", { name: "Descargar" }));
    expect((click.mock.instances[0] as unknown as HTMLAnchorElement).href).toBe("blob:pdf");
    const frame = screen.getByTitle("Vista previa PDF") as HTMLIFrameElement;
    const print = vi.fn();
    Object.defineProperty(frame, "contentWindow", { value: { print } });
    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    expect(print).toHaveBeenCalledTimes(1);
    expect(createUrl).toHaveBeenCalledTimes(1);
    expect(labelPrintingService.generate).toHaveBeenCalledTimes(1);
  });

  it("invalidates preparation and PDF when the selection changes", async () => {
    mount(); await prepared();
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await screen.findByTitle("Vista previa PDF");
    fireEvent.change(screen.getByLabelText("Copias"), { target: { value: "3" } });
    await waitFor(() => expect(screen.queryByText("Revisión de datos preparados")).toBeNull());
    expect(revokeUrl).toHaveBeenCalledWith("blob:pdf");
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await screen.findByText("Revisión de datos preparados");
    expect(vi.mocked(labelPrintingService.prepare).mock.calls[1][0].rows[0].copies).toBe(3);
  });

  it("drops the preparation on 409 LABEL_PREPARATION_STALE and waits for an explicit new preparation", async () => {
    vi.mocked(labelPrintingService.generate).mockRejectedValue(httpError(409, "LABEL_PREPARATION_STALE"));
    mount(); await prepared();
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await screen.findByText(/Los datos cambiaron desde la preparación/);
    expect(screen.queryByText("Revisión de datos preparados")).toBeNull();
    expect(labelPrintingService.prepare).toHaveBeenCalledTimes(1);
    expect(labelPrintingService.generate).toHaveBeenCalledTimes(1);
  });

  it("prevents duplicate preparation and ignores an obsolete late answer", async () => {
    const pending = deferred<LabelPreparation>();
    vi.mocked(labelPrintingService.prepare).mockReturnValueOnce(pending.promise);
    mount(); await addRow();
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await waitFor(() => expect(labelPrintingService.prepare).toHaveBeenCalledTimes(1));
    const [request, signal] = vi.mocked(labelPrintingService.prepare).mock.calls[0];
    fireEvent.change(screen.getByLabelText("Copias"), { target: { value: "2" } });
    await waitFor(() => expect(signal.aborted).toBe(true));
    await act(async () => { pending.resolve(preparation(request)); await pending.promise; });
    expect(screen.queryByText("Revisión de datos preparados")).toBeNull();
  });

  it("discards preparation and pending work when the company changes", async () => {
    mount(); await prepared();
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await waitFor(() => expect(screen.queryByText("Revisión de datos preparados")).toBeNull());
    expect(screen.queryByText("SKU1 · Arroz")).toBeNull();
    await waitFor(() => expect(labelPrintingService.templates).toHaveBeenCalledTimes(2));
  });

  it("hides the price list without pricing.view and adds multiple presentations", async () => {
    useSessionStore.setState({ authorization: { roles: [], permissions: ["labels.generate", "items.view"] } });
    mount(); await addRow();
    expect(screen.queryByLabelText("Lista de precios")).toBeNull();
    expect(priceListLookupFacade.list).not.toHaveBeenCalled();
    const add = await screen.findByRole("button", { name: "Agregar presentaciones" }) as HTMLButtonElement;
    await waitFor(() => expect(add.disabled).toBe(false));
    fireEvent.click(add);
    await waitFor(() => expect(screen.getAllByLabelText("Copias")).toHaveLength(3));
  });

  async function generated() {
    mount(); await prepared();
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await screen.findByTitle("Vista previa PDF");
  }

  it("D1: a new preparation withdraws the previous preparation and PDF before answering", async () => {
    await generated();
    const pending = deferred<LabelPreparation>();
    vi.mocked(labelPrintingService.prepare).mockReturnValueOnce(pending.promise);
    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await waitFor(() => expect(screen.queryByText("Revisión de datos preparados")).toBeNull());
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
    expect(revokeUrl).toHaveBeenCalledWith("blob:pdf");
    const [request] = vi.mocked(labelPrintingService.prepare).mock.calls[1];
    await act(async () => { pending.resolve(preparation(request)); await pending.promise; });
    await screen.findByText("Revisión de datos preparados");
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
  });

  it("D1: a new generation withdraws the previous PDF, keeps the preparation and exposes no PDF on failure", async () => {
    await generated();
    const pending = deferred<LabelPrintPdf>();
    vi.mocked(labelPrintingService.generate).mockReturnValueOnce(pending.promise);
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await waitFor(() => expect(screen.queryByTitle("Vista previa PDF")).toBeNull());
    expect(revokeUrl).toHaveBeenCalledWith("blob:pdf");
    expect(screen.getByText("Revisión de datos preparados")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Descargar" }) as HTMLButtonElement).disabled).toBe(true);
    vi.mocked(labelPrintingService.generate).mockRejectedValueOnce(httpError(500));
    await act(async () => { pending.resolve(pdf); await pending.promise; });
    await screen.findByTitle("Vista previa PDF");
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await waitFor(() => expect(labelPrintingService.generate).toHaveBeenCalledTimes(3));
    await waitFor(() => expect(screen.queryByTitle("Vista previa PDF")).toBeNull());
    expect(screen.getByText("Revisión de datos preparados")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Imprimir" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("D1: HTTP 403 on generation invalidates the preparation and the PDF", async () => {
    await generated();
    vi.mocked(labelPrintingService.generate).mockRejectedValueOnce(httpError(403));
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await waitFor(() => expect(screen.queryByText("Revisión de datos preparados")).toBeNull());
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
    expect(screen.queryByText(/Los datos cambiaron desde la preparación/)).toBeNull();
    expect(labelPrintingService.prepare).toHaveBeenCalledTimes(1);
  });

  it("D2: shows the prepared price with the server currency code, zero included", async () => {
    vi.mocked(labelPrintingService.prepare).mockImplementation(async request => {
      const result = preparation(request);
      return { ...result, rows: result.rows.map(r => ({ ...r, data: { ...r.data, finalPrice: 0, currencyCode: "EUR" } })) };
    });
    mount(); await prepared();
    const price = document.querySelector(".zh-money-value") as HTMLElement;
    expect(price.querySelector(".zh-money-value__symbol")?.textContent).toBe("EUR ");
    expect(price.textContent).toMatch(/^EUR 0\.0+$/);
  });
});

describe("Label printing opened from Items", () => {
  const guid = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
  const [item1, item2, variant, presentation] = [guid(1), guid(2), guid(3), guid(4)];
  const opened: boolean[] = [];
  function Opener({ rows }: { rows: LabelPrintReference[] }) {
    const open = useOpenLabelPrint();
    return <button type="button" onClick={() => opened.push(open(rows))}>open</button>;
  }
  function mountFromItems(rows: LabelPrintReference[]) {
    return render(<MemoryRouter initialEntries={["/products/items"]}><I18nProvider><Routes>
      <Route path="/products/items" element={<Opener rows={rows} />} />
      <Route path="/labels/print" element={<LabelPrintPage />} />
    </Routes></I18nProvider></MemoryRouter>);
  }
  const signIn = (companyId: string, version: number) =>
    useAuthStore.setState({ isAuthenticated: true, companySessionVersion: version, user: { userId: "u1", tenantId: "t1", companyId } as never });
  beforeEach(() => { opened.length = 0; signIn("c1", 1); });

  it("preloads the references in context Items with one copy each and the Items default, without preparing", async () => {
    mountFromItems([{ itemId: item1 }, { itemId: item2, variantId: variant, packagingLevelId: presentation }]);
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    await screen.findByText(/Selección recibida desde Ítems/);
    await waitFor(() => expect(screen.getAllByLabelText("Copias")).toHaveLength(2));
    expect(opened).toEqual([true]);
    expect(labelPrintingService.contextDefault).toHaveBeenCalledWith("Items", expect.anything());
    expect(labelPrintingService.contextDefault).not.toHaveBeenCalledWith("Central", expect.anything());
    fireEvent.click(screen.getByRole("button", { name: "Cambiar configuración" }));
    expect(screen.getByRole("option", { name: "Default del contexto Ítems: Góndola" })).toBeTruthy();
    expect(screen.getAllByLabelText("Copias").map(v => (v as HTMLInputElement).value)).toEqual(["1", "1"]);
    await waitFor(() => expect(itemLookupFacade.getById).toHaveBeenCalledTimes(2));
    expect((screen.getAllByLabelText("Presentación")[1] as HTMLSelectElement).value).toBe(presentation);
    expect(labelPrintingService.prepare).not.toHaveBeenCalled();
    expect(labelPrintingService.generate).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Preparar" }));
    await screen.findByText("Revisión de datos preparados");
    const request = vi.mocked(labelPrintingService.prepare).mock.calls[0][0];
    expect(request.context).toBe("Items");
    expect(request.rows.map(({ itemId, variantId, packagingLevelId, copies }) => ({ itemId, variantId, packagingLevelId, copies }))).toEqual([
      { itemId: item1, variantId: null, packagingLevelId: null, copies: 1 },
      { itemId: item2, variantId: variant, packagingLevelId: presentation, copies: 1 },
    ]);
    fireEvent.click(screen.getByRole("button", { name: "Generar PDF" }));
    await screen.findByTitle("Vista previa PDF");
    expect(vi.mocked(labelPrintingService.generate).mock.calls[0][0]).toBe(request);
  });

  it("discards the selection when the company or session changes", async () => {
    mountFromItems([{ itemId: item1 }]);
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    await waitFor(() => expect(screen.getAllByLabelText("Copias")).toHaveLength(1));
    act(() => signIn("c2", 2));
    await screen.findByText(/no pertenece a la empresa o sesión vigente/);
    await waitFor(() => expect(labelPrintingService.contextDefault).toHaveBeenLastCalledWith("Central", expect.anything()));
    expect(screen.queryByLabelText("Copias")).toBeNull();
    expect(screen.queryByText(/Selección recibida desde Ítems/)).toBeNull();
  });

  it("discards an unknown or reloaded navigation state and opens as Central", async () => {
    render(<MemoryRouter initialEntries={[{ pathname: "/labels/print", state: { labelPrintSelection: guid(9) } }]}><I18nProvider><LabelPrintPage /></I18nProvider></MemoryRouter>);
    await screen.findByText(/no pertenece a la empresa o sesión vigente/);
    await waitFor(() => expect(labelPrintingService.contextDefault).toHaveBeenCalledWith("Central", expect.anything()));
    expect(screen.queryByLabelText("Copias")).toBeNull();
  });

  it("rejects selections beyond the limit or with malformed references", async () => {
    mountFromItems(Array.from({ length: 201 }, (_, i) => ({ itemId: guid(100 + i) })));
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    expect(opened).toEqual([false]);
    expect(screen.queryByRole("button", { name: "Preparar" })).toBeNull();
    cleanup();
    mountFromItems([{ itemId: "not-a-guid" }]);
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    expect(opened).toEqual([false, false]);
  });

  it("a new ticket invalidates the previous one while the current one stays readable", async () => {
    const states: unknown[] = [];
    function Recorder() {
      const location = useLocation();
      const navigate = useNavigate();
      states.push(location.state);
      return <button type="button" onClick={() => void navigate("/products/items")}>back</button>;
    }
    render(<MemoryRouter initialEntries={["/products/items"]}><Routes>
      <Route path="/products/items" element={<Opener rows={[{ itemId: item1 }]} />} />
      <Route path="/labels/print" element={<Recorder />} />
    </Routes></MemoryRouter>);
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    const first = states.at(-1);
    fireEvent.click(await screen.findByRole("button", { name: "back" }));
    fireEvent.click(await screen.findByRole("button", { name: "open" }));
    const second = states.at(-1);
    expect(opened).toEqual([true, true]);
    expect(second).not.toEqual(first);
    expect(readLabelPrintSelection(first).status).toBe("discarded");
    expect(readLabelPrintSelection(second)).toEqual({ status: "accepted", context: "Items", rows: [{ itemId: item1, variantId: null, packagingLevelId: null }] });
    expect(readLabelPrintSelection(second).status).toBe("accepted");
  });

  it("accepts exactly the 200-reference limit", async () => {
    mountFromItems(Array.from({ length: 200 }, (_, i) => ({ itemId: guid(100 + i) })));
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    expect(opened).toEqual([true]);
    await waitFor(() => expect(screen.getAllByLabelText("Copias")).toHaveLength(200));
  });
});
