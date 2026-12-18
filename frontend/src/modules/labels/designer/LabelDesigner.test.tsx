// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { message } from "../../../lib/messages";
import { labelsService, type DesignerBarcodeSample, type LabelBarcodeCheck, type LabelVersion } from "../api/labelsService";
import { LabelDesigner } from "./LabelDesigner";
import { LabelsSettingsPage } from "../pages/LabelsSettingsPage";

vi.mock("../../../lib/messages", () => ({ message: { confirm: vi.fn().mockResolvedValue(true) } }));
const definition = { schemaVersion: 1, widthMm: 100, heightMm: 100, elements: [] };
const template = { id: "t", name: "Prueba", isActive: true, currentPublishedVersionId: null, draftVersionNumber: 1, rowVersion: 10 };
const version: LabelVersion = { id: "v", versionNumber: 1, isPublished: false, definitionJson: JSON.stringify(definition), rowVersion: 11 };
const close = vi.fn(); const saved = vi.fn();
/** Test double of POST designer/barcode-check: fixed server minimums; the real geometry is verified by backend tests. */
const minimums: Record<number, { withText: [number, number]; withoutText: [number, number] }> = { 203: { withText: [42.42, 29.39], withoutText: [42.42, 26] }, 300: { withText: [38.27, 26.85], withoutText: [38.27, 23.46] } };
/** Code 128 minimums of the double, by sample value and DPI (values from the real-engine evidence). */
const code128: Record<string, Record<number, [number, number, number]>> = {
  "1234": { 203: [19.27, 8.76, 5], 300: [19.56, 8.76, 5] }, "123456": { 203: [22.03, 8.76, 5], 300: [22.36, 8.76, 5] },
  "12345678": { 203: [24.78, 8.76, 5], 300: [25.15, 8.76, 5] }, "SKU-MUESTRA": { 203: [44.05, 9.61, 5.86], 300: [44.71, 9.7, 5.95] },
  "SKU-MUESTRA-2026": { 203: [55.06, 11.27, 7.51], 300: [55.88, 11.38, 7.62] },
};
const invalidSample = () => new AxiosError("422", undefined, undefined, undefined, { status: 422, data: { message: "Código de ejemplo no válido: el código de barras contiene caracteres que Code 128 no admite." } } as never);
function serverCheck(json: string, dpi: number, sample: DesignerBarcodeSample): LabelBarcodeCheck {
  if (sample.value !== null && !(sample.value in code128)) throw invalidSample();
  const doc = JSON.parse(json) as { widthMm: number; heightMm: number; elements: { id: string; type: string; xMm: number; yMm: number; widthMm: number; heightMm: number; showText?: boolean; overflow?: "Reject" | "Wrap" | "Truncate"; field?: string }[] };
  const c = sample.type === "Code128" ? code128[sample.value ?? "SKU-MUESTRA"][dpi] : null;
  const m = c ? { withText: [c[0], c[1]] as [number, number], withoutText: [c[0], c[2]] as [number, number] } : minimums[dpi];
  return { sampleBarcodeType: sample.type, sampleValue: sample.value ?? "x", dpi, minimumWithText: { widthMm: m.withText[0], heightMm: m.withText[1] }, minimumWithoutText: { widthMm: m.withoutText[0], heightMm: m.withoutText[1] },
    elements: doc.elements.filter(e => e.type === "Barcode").map(e => {
      const [w, h] = e.showText ? m.withText : m.withoutText;
      const fits = w <= doc.widthMm && h <= doc.heightMm;
      return { elementId: e.id, available: { widthMm: e.widthMm, heightMm: e.heightMm }, required: { widthMm: w, heightMm: h }, compatible: e.widthMm >= w && e.heightMm >= h,
        adjustment: fits ? { xMm: Math.min(e.xMm, doc.widthMm - w), yMm: Math.min(e.yMm, doc.heightMm - h), widthMm: w, heightMm: h } : null, adjustmentBlocker: fits ? null : "LabelTooSmall" as const };
    }),
    // Text double: one line of 3.26 mm and 26.5 mm of sample width; the real layout is verified by backend tests.
    texts: doc.elements.filter(e => e.type === "Text").map(e => {
      const overflow = e.overflow ?? "Wrap";
      const wide = e.widthMm >= 26.5;
      const status = e.heightMm < 3.26 ? "Overflow" as const : wide ? "Fits" as const : overflow === "Truncate" ? "Truncated" as const : overflow === "Wrap" && e.heightMm >= 6.52 ? "Fits" as const : "Overflow" as const;
      return { elementId: e.id, status, overflow, available: { widthMm: e.widthMm, heightMm: e.heightMm }, required: { widthMm: overflow === "Wrap" ? e.widthMm : 26.5, heightMm: wide || overflow !== "Wrap" ? 3.26 : 6.52 }, lines: wide || overflow !== "Wrap" ? 1 : 2, lineHeightMm: 3.26 };
    }) };
}
function mount() { return render(<MemoryRouter><I18nProvider><LabelDesigner template={template} version={version} onClose={close} onSaved={saved} /></I18nProvider></MemoryRouter>); }
const typeName: Record<string, string> = { Text: "Texto", Barcode: "Código de barras", Logo: "Logotipo", Line: "Línea", Rectangle: "Rectángulo" };
async function add(type: string) {
  const button = () => screen.getByRole("button", { name: `Añadir ${typeName[type]}` }) as HTMLButtonElement;
  await waitFor(() => expect(button().disabled).toBe(false));
  fireEvent.click(button());
  // A barcode is placed after the server returns its minimum: wait until the tools are enabled again.
  await waitFor(() => expect(button().disabled).toBe(false));
}
/** In browsers the answer's microtasks run while window.event is still the click, so React commits before later ones; act() would hide it. */
async function answerInsideClick(answer: () => void) {
  const environment = globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean };
  const original = Object.getOwnPropertyDescriptor(window, "event");
  const previous = environment.IS_REACT_ACT_ENVIRONMENT;
  environment.IS_REACT_ACT_ENVIRONMENT = false;
  Object.defineProperty(window, "event", { configurable: true, value: new MouseEvent("click") });
  try { answer(); await new Promise(resolve => setTimeout(resolve)); }
  finally {
    if (original) Object.defineProperty(window, "event", original); else Reflect.deleteProperty(window, "event");
    environment.IS_REACT_ACT_ENVIRONMENT = previous;
  }
}
beforeEach(() => {
  close.mockClear(); saved.mockClear();
  useAuthStore.setState({ isAuthenticated: true, companySessionVersion: 1 });
  vi.mocked(message.confirm).mockReset().mockResolvedValue(true);
  URL.createObjectURL = vi.fn(() => "blob:sample"); URL.revokeObjectURL = vi.fn();
  vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
  vi.spyOn(labelsService, "preview").mockResolvedValue({ blob: new Blob(["PDF"], { type: "application/pdf" }), notices: [] });
  vi.spyOn(labelsService, "barcodeCheck").mockImplementation(async (json, dpi, sample) => serverCheck(json, dpi, sample));
  vi.spyOn(labelsService, "changeTemplate").mockResolvedValue({ ...template, rowVersion: 20 });
  vi.spyOn(labelsService, "versions").mockResolvedValue([{ ...version, rowVersion: 21 }]);
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
describe("Structured designer", () => {
  it.each(["Text", "Barcode", "Logo", "Line", "Rectangle"])("edits and saves %s using both tokens and no unknown properties", async type => {
    mount(); await add(type);
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[1], { target: { value: "40" } });
    fireEvent.change(screen.getByLabelText("Desde la izquierda (X) (mm)"), { target: { value: "1,25" } });
    if (type === "Text") {
      fireEvent.change(screen.getByLabelText("Qué mostrar"), { target: { value: "text" } });
      fireEvent.change(await screen.findByLabelText("Texto fijo"), { target: { value: "Muestra" } });
      fireEvent.change(screen.getByLabelText("Tamaño de letra (pt)"), { target: { value: "12,5" } });
      fireEvent.change(screen.getByLabelText("Alineación"), { target: { value: "Center" } });
      fireEvent.change(screen.getByLabelText("Si el texto no cabe"), { target: { value: "Reject" } });
      fireEvent.click(screen.getByLabelText("Negrita"));
    }
    if (type === "Barcode") fireEvent.click(screen.getByLabelText("Mostrar texto legible"));
    if (type === "Line" || type === "Rectangle") fireEvent.change(screen.getByLabelText("Grosor de línea (mm)"), { target: { value: "0,5" } });
    if (type === "Line") fireEvent.change(screen.getByLabelText("Orientación"), { target: { value: "Vertical" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    const payload = vi.mocked(labelsService.changeTemplate).mock.calls[0][1];
    expect(payload).toMatchObject({ action: "UpdateDraft", rowVersion: 10, versionId: "v", versionRowVersion: 11 });
    const doc = JSON.parse(payload.definitionJson!);
    expect(doc.elements[0]).toMatchObject({ type, xMm: 1.25 });
    expect(doc.elements[0].formKey).toBeUndefined();
    if (type === "Text") { expect(doc.elements[0]).toMatchObject({ text: "Muestra", fontSizePt: 12.5, alignment: "Center", overflow: "Reject", bold: true }); expect(doc.elements[0].field).toBeUndefined(); }
    if (type === "Barcode") expect(doc.elements[0]).toMatchObject({ field: "barcode.value", showText: false });
    if (type === "Line" || type === "Rectangle") expect(doc.elements[0].strokeMm).toBe(0.5);
    if (type === "Line") expect(doc.elements[0].orientation).toBe("Vertical");
    await waitFor(() => expect(saved).toHaveBeenCalled());
    expect(labelsService.versions).toHaveBeenCalledWith("t");
  });
  it("adds elements with a valid initial geometry stacked inside the label", async () => {
    mount(); await add("Text"); await add("Barcode");
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    const [text, barcode] = JSON.parse(vi.mocked(labelsService.changeTemplate).mock.calls[0][1].definitionJson!).elements;
    expect(text).toMatchObject({ xMm: 0, yMm: 0, widthMm: 100, heightMm: 6 });
    // Server minimum with readable text, centred below the text; never a static size.
    expect(barcode).toMatchObject({ xMm: 28.79, yMm: 6, widthMm: 42.42, heightMm: 29.39 });
    expect(labelsService.barcodeCheck).toHaveBeenCalledWith(expect.stringContaining("\"elements\":[]"), 203, { type: "EAN13", value: null }, expect.anything());
  });
  it("shows server minimum, compatibility and fits an incompatible barcode to the minimum size", async () => {
    mount(); await add("Barcode");
    const panel = await screen.findByRole("group", { name: /Compatibilidad del código de barras/ });
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    expect(panel.textContent).toContain("42.42 × 29.39 mm");
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[1], { target: { value: "30" } });
    await waitFor(() => expect(panel.textContent).toContain("Necesita más espacio"));
    expect(panel.textContent).toContain("El elemento mide 30 × 29.39 mm y el código de ejemplo necesita al menos 42.42 × 29.39 mm a 203 DPI. Use «Ajustar al tamaño mínimo» o aumente su ancho y alto.");
    expect(screen.getByText(/No se puede imprimir: Código de barras 1\./)).toBeTruthy();
    expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByRole("button", { name: /Seleccionar Código de barras 1 — Necesita más espacio/ }).className).toContain("lbl-el--incompatible");
    expect(screen.getByText("Revisar")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Ajustar al tamaño mínimo" }));
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    expect((screen.getAllByLabelText("Ancho (mm)")[1] as HTMLInputElement).value).toBe("42.42");
    expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(false);
  });
  it("revalidates on resolution, sample type and readable text and sends the sample to the PDF preview", async () => {
    mount(); await add("Barcode");
    await waitFor(() => expect(labelsService.barcodeCheck).toHaveBeenCalledTimes(2));
    fireEvent.change(screen.getByRole("combobox", { name: "Resolución de la impresora" }), { target: { value: "300" } });
    await waitFor(() => expect(labelsService.barcodeCheck).toHaveBeenLastCalledWith(expect.any(String), 300, { type: "EAN13", value: null }, expect.anything()));
    fireEvent.change(screen.getByRole("combobox", { name: "Tipo de código de ejemplo" }), { target: { value: "EAN8" } });
    await waitFor(() => expect(labelsService.barcodeCheck).toHaveBeenLastCalledWith(expect.any(String), 300, { type: "EAN8", value: null }, expect.anything()));
    expect(screen.getByRole("group", { name: "Etiqueta de 100 × 100 mm" }).textContent).toContain("96385074");
    fireEvent.click(screen.getByLabelText("Mostrar texto legible"));
    await waitFor(() => expect(JSON.parse(vi.mocked(labelsService.barcodeCheck).mock.lastCall![0]).elements[0].showText).toBe(false));
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await waitFor(() => expect(labelsService.preview).toHaveBeenCalledWith(expect.any(String), 300, { type: "EAN8", value: null }, expect.anything()));
    await screen.findByTitle("Vista previa PDF");
    fireEvent.change(screen.getByRole("combobox", { name: "Tipo de código de ejemplo" }), { target: { value: "Code128" } });
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
  });
  it("debounces edits and never shows an obsolete verification", async () => {
    mount(); await add("Barcode");
    const panel = await screen.findByRole("group", { name: /Compatibilidad del código de barras/ });
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    let finish!: (value: LabelBarcodeCheck) => void;
    const calls = vi.mocked(labelsService.barcodeCheck).mock.calls.length;
    vi.mocked(labelsService.barcodeCheck).mockImplementationOnce((json, dpi, sample) => new Promise(resolve => { finish = () => resolve(serverCheck(json, dpi, sample)); }));
    const width = screen.getAllByLabelText("Ancho (mm)")[1];
    fireEvent.change(width, { target: { value: "30" } });
    fireEvent.change(width, { target: { value: "31" } });
    expect(panel.textContent).toContain("Verificando…");
    await waitFor(() => expect(vi.mocked(labelsService.barcodeCheck).mock.calls.length).toBe(calls + 1));
    const signal = vi.mocked(labelsService.barcodeCheck).mock.lastCall![3];
    fireEvent.change(width, { target: { value: "50" } });
    expect(signal.aborted).toBe(true);
    await act(async () => finish({} as LabelBarcodeCheck));
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    expect(panel.textContent).not.toContain("Necesita más espacio");
  });
  it("reports the server minimum when no free space admits a new barcode", async () => {
    mount();
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: "20" } });
    fireEvent.change(screen.getAllByLabelText("Alto (mm)")[0], { target: { value: "20" } });
    await add("Barcode");
    expect(await screen.findByText("El código de barras necesita al menos 42.42 × 29.39 mm a 203 DPI y no queda un espacio libre de ese tamaño. Utilice una etiqueta más grande o libere espacio reduciendo o eliminando elementos.")).toBeTruthy();
    expect(screen.queryByRole("button", { name: /Seleccionar Código de barras/ })).toBeNull();
    expect(screen.queryByText(/42 × 26/)).toBeNull();
  });
  it("labels the printer resolution with its meaning", () => {
    mount();
    const select = screen.getByRole("combobox", { name: "Resolución de la impresora" }) as HTMLSelectElement;
    expect([...select.options].map(o => o.textContent)).toEqual(["203 DPI — Resolución estándar", "300 DPI — Alta resolución"]);
  });
  const sampleType = () => screen.getByRole("combobox", { name: "Tipo de código de ejemplo" });
  const sampleCode = () => screen.getByRole("textbox", { name: "Código de ejemplo" }) as HTMLInputElement;
  function labelSize(width: string, height: string) {
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: width } });
    fireEvent.change(screen.getAllByLabelText("Alto (mm)")[0], { target: { value: height } });
  }
  it("adds a compatible Code 128 sample of 4 digits to a 20 × 20 label and states the sample scope", async () => {
    mount(); labelSize("20", "20");
    fireEvent.change(sampleType(), { target: { value: "Code128" } });
    expect(sampleCode().disabled).toBe(false);
    fireEvent.change(sampleCode(), { target: { value: "1234" } });
    await add("Barcode");
    expect(labelsService.barcodeCheck).toHaveBeenCalledWith(expect.stringContaining("\"elements\":[]"), 203, { type: "Code128", value: "1234" }, expect.anything());
    const panel = await screen.findByRole("group", { name: /Compatibilidad del código de barras/ });
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    expect(panel.textContent).toContain("Code 128 · 1234");
    expect(panel.textContent).toContain("19.27 × 8.76 mm");
    expect(panel.textContent).toContain("La compatibilidad corresponde al código de ejemplo. Al generar etiquetas se valida el código real de cada producto.");
    expect(screen.getByRole("group", { name: "Etiqueta de 20 × 20 mm" }).textContent).toContain("1234");
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await waitFor(() => expect(labelsService.preview).toHaveBeenCalledWith(expect.any(String), 203, { type: "Code128", value: "1234" }, expect.anything()));
  });
  it.each([["30", "20", "123456"], ["30", "20", "12345678"], ["32", "25", "123456"], ["32", "25", "12345678"]])("Code 128 of %s × %s mm with %s is compatible at 203 DPI and fits at 300 DPI", async (w, h, code) => {
    mount(); labelSize(w, h);
    fireEvent.change(sampleType(), { target: { value: "Code128" } });
    fireEvent.change(sampleCode(), { target: { value: code } });
    await add("Barcode");
    const panel = await screen.findByRole("group", { name: /Compatibilidad del código de barras/ });
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
    fireEvent.change(screen.getByRole("combobox", { name: "Resolución de la impresora" }), { target: { value: "300" } });
    await waitFor(() => expect(labelsService.barcodeCheck).toHaveBeenLastCalledWith(expect.any(String), 300, { type: "Code128", value: code }, expect.anything()));
    // 300 DPI uses 3-dot modules (0.254 mm): the 203 DPI minimum is slightly narrow; the server fit corrects it.
    await waitFor(() => expect(panel.textContent).toContain("Necesita más espacio"));
    fireEvent.click(screen.getByRole("button", { name: "Ajustar al tamaño mínimo" }));
    await waitFor(() => expect(panel.textContent).toContain("Compatible"));
  });
  /** Text element 1 with the given box (properties panel fields), after the label size. */
  async function textBox(width: string, height: string, overflow?: string) {
    await add("Text");
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[1], { target: { value: width } });
    fireEvent.change(screen.getAllByLabelText("Alto (mm)")[1], { target: { value: height } });
    if (overflow) fireEvent.change(screen.getByLabelText("Si el texto no cabe"), { target: { value: overflow } });
    return screen.findByRole("group", { name: /Ajuste del texto/ });
  }
  it("reproduces the owner's case: 32 × 25 label, product name 28 × 3 mm at 8 pt does not fit", async () => {
    mount(); labelSize("32", "25");
    const panel = await textBox("28", "3");
    await waitFor(() => expect(panel.textContent).toContain("No cabe"));
    expect(panel.textContent).toContain("Texto 1 no cabe: una línea de esta letra mide 3.26 mm de alto y su espacio solo 3 mm. Aumente el alto al menos a 3.26 mm o reduzca la letra");
    expect(panel.textContent).toContain("La comprobación usa los datos de ejemplo. Al generar etiquetas se valida el texto real de cada producto.");
    expect(screen.getByText(/No se puede imprimir: Texto 1\./)).toBeTruthy();
    expect(screen.getByText("Revisar")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Seleccionar Texto 1 — No cabe" }).className).toContain("lbl-el--incompatible");
    expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(true);
    const call = vi.mocked(labelsService.barcodeCheck).mock.lastCall!;
    expect(JSON.parse(call[0]).elements[0]).toMatchObject({ type: "Text", widthMm: 28, heightMm: 3, fontSizePt: 8 });
    // Correcting the height (no automatic font reduction) makes it compatible.
    fireEvent.change(screen.getAllByLabelText("Alto (mm)")[1], { target: { value: "3.3" } });
    await waitFor(() => expect(panel.textContent).toContain("Cabe"));
    expect(screen.queryByText(/No se puede imprimir/)).toBeNull();
    expect(JSON.parse(vi.mocked(labelsService.barcodeCheck).mock.lastCall![0]).elements[0].fontSizePt).toBe(8);
  });
  it("distinguishes permitted truncation, which does not block the PDF preview", async () => {
    mount();
    const panel = await textBox("15", "5", "Truncate");
    await waitFor(() => expect(panel.textContent).toContain("Se recorta con «…»"));
    expect(panel.textContent).toContain("está permitido y se avisa al generar. Para mostrarlo completo necesita 26.5 mm de ancho.");
    expect(screen.getByRole("button", { name: "Seleccionar Texto 1 — Se recorta con «…»" }).className).toContain("lbl-el--truncated");
    expect(screen.queryByText(/No se puede imprimir/)).toBeNull();
    expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(false);
  });
  it("explains line wrapping and price overflow without proposing truncation for the price", async () => {
    mount();
    const panel = await textBox("15", "5", "Wrap");
    await waitFor(() => expect(panel.textContent).toContain("Texto 1 necesita 2 líneas (6.52 mm de alto) y su espacio mide 5 mm."));
    fireEvent.change(screen.getByLabelText(/^Dato/), { target: { value: "price.final" } });
    fireEvent.change(screen.getByLabelText("Si el texto no cabe"), { target: { value: "Reject" } });
    await waitFor(() => expect(panel.textContent).toContain("El precio no cabe"));
    expect(panel.textContent).toContain("el precio nunca se corta ni se divide");
    expect(panel.textContent).not.toContain("Cortar con");
  });
  it("selects the affected element from the notice and verifies texts and barcodes in one request", async () => {
    mount();
    await textBox("10", "6", "Reject");
    await add("Logo");
    fireEvent.click(screen.getByRole("button", { name: "Seleccionar Logotipo 2" }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Ir a Texto 1" })).toBeTruthy());
    const calls = vi.mocked(labelsService.barcodeCheck).mock.calls.length;
    fireEvent.click(screen.getByRole("button", { name: "Ir a Texto 1" }));
    expect(screen.getByRole("heading", { name: /Texto 1/ })).toBeTruthy();
    expect(vi.mocked(labelsService.barcodeCheck).mock.calls.length).toBe(calls);
  });
  it("points a barcode that does not fit the label to the test settings", async () => {
    mount(); labelSize("20", "20");
    await add("Barcode");
    expect(await screen.findByText(/Cambiar el ejemplo no modifica el código real del producto/)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Ir a Configuración de prueba" }));
    expect(document.activeElement).toBe(screen.getByRole("combobox", { name: "Tipo de código de ejemplo" }));
  });
  it("rejects adding an alphanumeric sample that exceeds the label and shows its real minimum", async () => {
    mount(); labelSize("30", "20");
    fireEvent.change(sampleType(), { target: { value: "Code128" } });
    fireEvent.change(sampleCode(), { target: { value: "SKU-MUESTRA-2026" } });
    await add("Barcode");
    expect(await screen.findByText(/El código de barras necesita al menos 55.06 × 11.27 mm a 203 DPI/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /Seleccionar Código de barras/ })).toBeNull();
  });
  it("shows the official encoder error for an invalid sample and requires a value", async () => {
    mount(); await add("Barcode");
    fireEvent.change(sampleType(), { target: { value: "Code128" } });
    fireEvent.change(sampleCode(), { target: { value: "Añejo" } });
    expect((await screen.findAllByText("Código de ejemplo no válido: el código de barras contiene caracteres que Code 128 no admite.")).length).toBeGreaterThan(0);
    fireEvent.change(sampleCode(), { target: { value: "" } });
    expect(await screen.findByText("Ingrese un código de ejemplo para verificar el código de barras.")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(sampleType(), { target: { value: "EAN13" } });
    expect(sampleCode().disabled).toBe(true);
    expect(sampleCode().value).toBe("5901234123457");
  });
  it("invalidates the PDF and revalidates when the sample code changes", async () => {
    mount(); labelSize("32", "25");
    fireEvent.change(sampleType(), { target: { value: "Code128" } });
    fireEvent.change(sampleCode(), { target: { value: "123456" } });
    await add("Barcode");
    await waitFor(() => expect((screen.getByRole("button", { name: "Vista previa PDF" }) as HTMLButtonElement).disabled).toBe(false));
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await screen.findByTitle("Vista previa PDF");
    fireEvent.change(sampleCode(), { target: { value: "12345678" } });
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
    expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:sample");
    await waitFor(() => expect(labelsService.barcodeCheck).toHaveBeenLastCalledWith(expect.any(String), 203, { type: "Code128", value: "12345678" }, expect.anything()));
    const saved = JSON.parse(vi.mocked(labelsService.barcodeCheck).mock.lastCall![0]);
    expect(JSON.stringify(saved)).not.toContain("12345678");
  });
  it("explains how to free space when no compatible space remains", async () => {
    mount(); await add("Barcode"); await add("Barcode"); await add("Barcode");
    fireEvent.change(screen.getAllByLabelText("Alto (mm)")[0], { target: { value: "20" } });
    await add("Logo");
    expect(await screen.findByText(/No queda espacio libre debajo de los elementos/)).toBeTruthy();
  });
  it("identifies the element and field to correct, without technical schema messages", async () => {
    mount(); await add("Text");
    fireEvent.change(screen.getByLabelText("Desde la izquierda (X) (mm)"), { target: { value: "1,25" } });
    expect(await screen.findByText("X + ancho = 101.25 mm supera el ancho de la etiqueta (100 mm). Reduzca X o el ancho.")).toBeTruthy();
    expect(screen.getByText("Revisar")).toBeTruthy();
    expect(screen.queryByText(/esquema/)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(screen.getByText(/Hay campos por corregir/)).toBeTruthy());
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
  });
  it("shows representative sample data instead of field names in the approximate view", async () => {
    mount(); await add("Text"); await add("Barcode");
    const label = screen.getByRole("group", { name: "Etiqueta de 100 × 100 mm" });
    expect(label.textContent).toContain("Producto de muestra");
    expect(label.textContent).toContain("5901234123457");
    expect(label.textContent).not.toMatch(/[{}]/);
    fireEvent.click(screen.getByRole("button", { name: "Seleccionar Texto 1" }));
    fireEvent.change(screen.getByLabelText(/^Dato/), { target: { value: "price.final" } });
    fireEvent.change(screen.getByLabelText("Si el texto no cabe"), { target: { value: "Reject" } });
    await waitFor(() => expect(label.textContent).toContain("$12.50"));
  });
  it("selects elements from the proportional representation and reflects property changes", async () => {
    mount(); await add("Logo"); await add("Rectangle");
    const label = screen.getByRole("group", { name: "Etiqueta de 100 × 100 mm" });
    fireEvent.click(screen.getByRole("button", { name: "Seleccionar Logotipo 1" }));
    expect(screen.getByRole("heading", { name: "Logotipo 1" })).toBeTruthy();
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[1], { target: { value: "50" } });
    await waitFor(() => expect((screen.getByRole("button", { name: "Seleccionar Logotipo 1" }) as HTMLElement).style.width).toBe("50%"));
    expect(label.getAttribute("aria-label")).toBe("Etiqueta de 100 × 100 mm");
  });
  it("invalidates and revokes preview after dimensions, DPI changes and close", async () => {
    const view = mount(); await add("Logo");
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await screen.findByTitle("Vista previa PDF");
    fireEvent.change(screen.getByRole("combobox", { name: "Resolución de la impresora" }), { target: { value: "300" } });
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
    expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:sample");
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await screen.findByTitle("Vista previa PDF");
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: "90" } });
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
    view.unmount();
    expect(URL.revokeObjectURL).toHaveBeenCalledTimes(2);
  });
  it("ignores obsolete preview responses and blocks duplicate preview requests", async () => {
    let finish!: (result: { blob: Blob; notices: [] }) => void;
    vi.mocked(labelsService.preview).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    mount();
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await waitFor(() => expect(labelsService.preview).toHaveBeenCalledTimes(1));
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Resolución de la impresora" }), { target: { value: "300" } });
    await act(async () => finish({ blob: new Blob(["OLD"]), notices: [] }));
    expect(URL.createObjectURL).not.toHaveBeenCalled();
    expect(labelsService.preview).toHaveBeenCalledTimes(1);
  });
  it("preserves local changes on 409 and cancellation of discard", async () => {
    vi.mocked(labelsService.changeTemplate).mockRejectedValueOnce(new AxiosError("409", undefined, undefined, undefined, { status: 409 } as never));
    vi.mocked(message.confirm).mockResolvedValueOnce(false);
    mount(); await add("Rectangle");
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await screen.findByText(/Los datos cambiaron/);
    fireEvent.click(screen.getByRole("button", { name: "Recargar datos" }));
    await waitFor(() => expect(message.confirm).toHaveBeenCalled());
    expect(close).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Desde la izquierda (X) (mm)")).toBeTruthy();
    expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1);
  });
  it("preserves UUIDs when moving elements in painting order", async () => {
    mount(); await add("Logo");
    fireEvent.click(screen.getByRole("button", { name: "Vista previa PDF" }));
    await screen.findByTitle("Vista previa PDF");
    const id = JSON.parse(vi.mocked(labelsService.preview).mock.calls[0][0]).elements[0].id;
    await add("Rectangle");
    fireEvent.click(screen.getAllByRole("button", { name: "Subir" })[1]);
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    const elements = JSON.parse(vi.mocked(labelsService.changeTemplate).mock.calls[0][1].definitionJson!).elements;
    expect(elements.map((v: { type: string }) => v.type)).toEqual(["Rectangle", "Logo"]);
    expect(elements[1].id).toBe(id);
  });
  it("uses refreshed template and version tokens for the next save", async () => {
    mount(); await add("Rectangle");
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    await add("Logo");
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(2));
    expect(vi.mocked(labelsService.changeTemplate).mock.calls[1][1]).toMatchObject({ rowVersion: 20, versionRowVersion: 21 });
  });
  it("blocks incompatible actions while confirming discard and releases the lock on cancellation", async () => {
    let answer!: (ok: boolean) => void;
    vi.mocked(message.confirm).mockImplementationOnce(() => new Promise(resolve => { answer = resolve; }));
    mount(); await add("Logo");
    const cancel = screen.getByRole("button", { name: "Cancelar" });
    fireEvent.click(cancel); fireEvent.click(cancel);
    fireEvent.click(screen.getByRole("button", { name: "Guardar borrador" }));
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    await act(async () => answer(false));
    expect(close).not.toHaveBeenCalled();
    expect((screen.getByRole("button", { name: "Guardar borrador" }) as HTMLButtonElement).disabled).toBe(false);
  });
  it.each([true, false])("restores navigation and administration after answering discard with %s", async discard => {
    let answer!: (ok: boolean) => void;
    vi.mocked(message.confirm).mockImplementationOnce(() => new Promise(resolve => { answer = resolve; }));
    vi.spyOn(labelsService, "templates").mockResolvedValue([template]);
    vi.spyOn(labelsService, "papers").mockResolvedValue([]);
    useSessionStore.setState({ isLoaded: true, authorization: { permissions: ["labels.manage"], roles: [] } });
    render(<MemoryRouter><I18nProvider><LabelsSettingsPage /></I18nProvider></MemoryRouter>);
    fireEvent.click(await screen.findByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Editar diseño" }));
    fireEvent.change((await screen.findAllByLabelText("Ancho (mm)"))[0], { target: { value: "90" } });
    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));
    const papers = () => screen.getByRole("tab", { name: "Formatos de papel" });
    await waitFor(() => expect(papers().getAttribute("aria-disabled")).toBe("true"));
    await answerInsideClick(() => answer(discard));
    await waitFor(() => expect(papers().getAttribute("aria-disabled")).not.toBe("true"));
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    if (!discard) {
      expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("90");
      expect((screen.getByRole("button", { name: "Guardar borrador" }) as HTMLButtonElement).disabled).toBe(false);
      return;
    }
    expect(screen.queryByRole("button", { name: "Guardar borrador" })).toBeNull();
    expect((await screen.findByRole("button", { name: "Renombrar" }) as HTMLButtonElement).disabled).toBe(false);
    expect((screen.getByRole("button", { name: "Nueva plantilla" }) as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(papers());
    await waitFor(() => expect(labelsService.papers).toHaveBeenCalledTimes(1));
    expect(papers().getAttribute("aria-selected")).toBe("true");
  });
  it("invalidates pending preview on an actual operating-company change", async () => {
    let finish!: (result: { blob: Blob; notices: [] }) => void;
    vi.mocked(labelsService.preview).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    vi.spyOn(labelsService, "templates").mockResolvedValue([template]);
    useSessionStore.setState({ isLoaded: true, authorization: { permissions: ["labels.manage"], roles: [] } });
    render(<MemoryRouter><I18nProvider><LabelsSettingsPage /></I18nProvider></MemoryRouter>);
    fireEvent.click(await screen.findByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Editar diseño" }));
    fireEvent.click(await screen.findByRole("button", { name: "Vista previa PDF" }));
    await waitFor(() => expect(labelsService.preview).toHaveBeenCalledTimes(1));
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await screen.findByRole("button", { name: "Historial de versiones" });
    await act(async () => finish({ blob: new Blob(["OLD"]), notices: [] }));
    expect(URL.createObjectURL).not.toHaveBeenCalled();
    expect(screen.queryByTitle("Vista previa PDF")).toBeNull();
  });
});
