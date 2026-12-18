// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { message } from "../../../lib/messages";
import { labelsService, type LabelVersion } from "../api/labelsService";
import { LabelDesigner } from "./LabelDesigner";
import { LabelsSettingsPage } from "../pages/LabelsSettingsPage";

vi.mock("../../../lib/messages", () => ({ message: { confirm: vi.fn().mockResolvedValue(true) } }));
const definition = { schemaVersion: 1, widthMm: 100, heightMm: 100, elements: [] };
const template = { id: "t", name: "Prueba", isActive: true, currentPublishedVersionId: null, draftVersionNumber: 1, rowVersion: 10 };
const version: LabelVersion = { id: "v", versionNumber: 1, isPublished: false, definitionJson: JSON.stringify(definition), rowVersion: 11 };
const close = vi.fn(); const saved = vi.fn();
function mount() { return render(<MemoryRouter><I18nProvider><LabelDesigner template={template} version={version} onClose={close} onSaved={saved} /></I18nProvider></MemoryRouter>); }
const typeName: Record<string, string> = { Text: "Texto", Barcode: "Código de barras", Logo: "Logotipo", Line: "Línea", Rectangle: "Rectángulo" };
async function add(type: string) {
  const button = () => screen.getByRole("button", { name: `Añadir ${typeName[type]}` }) as HTMLButtonElement;
  await waitFor(() => expect(button().disabled).toBe(false));
  fireEvent.click(button());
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
    expect(barcode).toMatchObject({ xMm: 27.5, yMm: 6, widthMm: 45, heightMm: 27 });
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
    fireEvent.change(screen.getByLabelText("DPI"), { target: { value: "300" } });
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
    fireEvent.change(screen.getByLabelText("DPI"), { target: { value: "300" } });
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
