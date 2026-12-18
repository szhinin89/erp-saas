// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { message } from "../../../lib/messages";
import { labelsService, type LabelDefault, type LabelTemplate, type LabelVersion } from "../api/labelsService";
import { LabelsSettingsPage } from "./LabelsSettingsPage";

vi.mock("../../../lib/messages", () => ({ message: { confirm: vi.fn().mockResolvedValue(true) } }));
const template: LabelTemplate = { id: "t1", name: "Plantilla uno", isActive: true, currentPublishedVersionId: "v1", draftVersionNumber: null, rowVersion: 10, publishedSize: { widthMm: 50, heightMm: 30 }, draftSize: null };
const validDraft = JSON.stringify({ schemaVersion: 1, widthMm: 50, heightMm: 30, elements: [{ id: "6f9b0c1e-1d2a-4c3b-9e8f-7a6b5c4d3e2f", type: "Logo", xMm: 0, yMm: 0, widthMm: 10, heightMm: 10 }] });
const published: LabelVersion = { id: "v1", versionNumber: 1, isPublished: true, definitionJson: validDraft, rowVersion: 11, widthMm: 50, heightMm: 30 };
const paper = { id: "p1", name: "A4", isActive: true, rowVersion: 20, definition: { name: "A4", isRoll: false, widthMm: 210, heightMm: 297, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 } };
const assignment: LabelDefault = { context: "Central", templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 30, isValid: true };
function httpError(status: number) {
  return new AxiosError("Rejected", undefined, undefined, undefined, { status, data: {}, statusText: "Rejected", headers: {}, config: { headers: {} } } as never);
}
function mount() { return render(<MemoryRouter><I18nProvider><LabelsSettingsPage /></I18nProvider></MemoryRouter>); }
const nameField = () => screen.findByLabelText(/^Nombre/);
async function defaults(context = "Central") {
  fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
  fireEvent.click(await screen.findByRole("button", { name: `Configurar ${context}` }));
  await screen.findByLabelText(/^Nombre del perfil de impresión/);
}
const save = () => fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Guardar" }));
beforeEach(() => {
  localStorage.clear();
  useAuthStore.setState({ user: null, isAuthenticated: false, companySessionVersion: 1 });
  vi.mocked(message.confirm).mockClear().mockResolvedValue(true);
  useSessionStore.setState({ isLoaded: true, authorization: { roles: [], permissions: ["labels.manage"] } });
  vi.spyOn(labelsService, "templates").mockResolvedValue([template]);
  vi.spyOn(labelsService, "versions").mockResolvedValue([published]);
  vi.spyOn(labelsService, "papers").mockResolvedValue([paper]);
  vi.spyOn(labelsService, "createTemplate").mockResolvedValue(template);
  vi.spyOn(labelsService, "changeTemplate").mockResolvedValue(template);
  vi.spyOn(labelsService, "saveTemplate").mockResolvedValue({ ...template, rowVersion: 15 });
  vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
  vi.spyOn(labelsService, "createPaper").mockResolvedValue(paper);
  vi.spyOn(labelsService, "updatePaper").mockResolvedValue(paper);
  vi.spyOn(labelsService, "setPaperActive").mockResolvedValue(paper);
  vi.spyOn(labelsService, "getDefault").mockResolvedValue(assignment);
  vi.spyOn(labelsService, "setDefault").mockResolvedValue({ ...assignment, rowVersion: 31 });
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
describe("Labels administration", () => {
  it.each([{ permissions: [] }, { permissions: ["labels.generate"] }])("denies administration without labels.manage: %j", async ({ permissions }) => {
    useSessionStore.setState({ authorization: { roles: [], permissions } });
    mount();
    expect(screen.queryByRole("tab", { name: "Plantillas" })).toBeNull();
    expect(labelsService.templates).not.toHaveBeenCalled();
  });
  it("shows name, size and printing availability with only View, History and Activate/Deactivate", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, draftVersionNumber: 2 }, { ...template, id: "t3", name: "Otra", isActive: false, currentPublishedVersionId: null, draftVersionNumber: 1, publishedSize: null, draftSize: { widthMm: 10, heightMm: 10 } }]);
    mount(); await screen.findByText("Otra");
    for (const text of ["50 × 30 mm", "10 × 10 mm", "Disponible para imprimir", "No imprimible: inactiva", "Borrador v2 pendiente: ábrala con Ver para recuperarlo"]) expect(screen.getByText(text)).toBeTruthy();
    expect(screen.getAllByRole("button", { name: "Ver" })).toHaveLength(2);
    expect(screen.getAllByRole("button", { name: "Historial de versiones" })).toHaveLength(2);
    for (const name of ["Editar diseño", "Publicar borrador", "Crear borrador", "Renombrar", "Duplicar esta versión"]) expect(screen.queryByRole("button", { name })).toBeNull();
  });
  it("opens New in the designer without any request until Save", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    expect(await screen.findByText("Sin cambios para guardar.")).toBeTruthy();
    expect(screen.getAllByText("Nueva plantilla").length).toBeGreaterThan(0);
    expect(((await nameField()) as HTMLInputElement).value).toBe("");
    expect(labelsService.createTemplate).not.toHaveBeenCalled();
    expect(labelsService.versions).not.toHaveBeenCalled();
  });
  it("View reads the versions and opens the same designer with the current configuration, without writing", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Ver" }));
    expect(((await nameField()) as HTMLInputElement).value).toBe("Plantilla uno");
    expect(screen.getByText("Versión vigente v1")).toBeTruthy();
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("50");
    expect(labelsService.versions).toHaveBeenCalledWith("t1");
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.saveTemplate).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    await screen.findByRole("button", { name: "Ver" });
    expect(message.confirm).not.toHaveBeenCalled();
  });
  it("saves the modified template in one request and offers the next steps on return", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Ver" }));
    fireEvent.change((await screen.findAllByLabelText("Ancho (mm)"))[0], { target: { value: "60" } });
    const saveButton = () => screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
    await waitFor(() => expect(saveButton().disabled).toBe(false));
    fireEvent.click(saveButton());
    await waitFor(() => expect(labelsService.saveTemplate).toHaveBeenCalledTimes(1));
    expect(vi.mocked(labelsService.saveTemplate).mock.calls[0]).toEqual(["t1", expect.objectContaining({ rowVersion: 10, name: "Plantilla uno" })]);
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.createTemplate).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar" }));
    expect(await screen.findByText("«Plantilla uno» publicada y disponible para imprimir.")).toBeTruthy();
    expect(labelsService.templates).toHaveBeenCalledTimes(2);
  });
  it("consults a version read-only in the same designer and returns to the history", async () => {
    vi.mocked(labelsService.versions).mockResolvedValue([{ ...published, id: "v2", versionNumber: 2, rowVersion: 12 }, published]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    const dialog = await screen.findByRole("dialog");
    for (const name of ["Publicar borrador", "Editar diseño", "Crear borrador", "Duplicar esta versión"]) expect(within(dialog).queryByRole("button", { name })).toBeNull();
    expect(within(dialog).getByText("Publicada anterior")).toBeTruthy();
    fireEvent.click(within(dialog).getAllByRole("button", { name: "Consultar" })[1]);
    expect(await screen.findByText("Versión v1 · solo lectura")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).disabled).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    expect(await screen.findByRole("dialog")).toBeTruthy();
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
  });
  it("uses a version as the base of a new template without persisting anything", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await within(await screen.findByRole("dialog")).findByRole("button", { name: "Usar como base" }));
    expect(await screen.findByText("Sin cambios para guardar.")).toBeTruthy();
    expect(((await nameField()) as HTMLInputElement).value).toBe("");
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("50");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(labelsService.createTemplate).not.toHaveBeenCalled();
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
  });
  it("reports 409 without retrying and reloads on request", async () => {
    vi.mocked(labelsService.changeTemplate).mockRejectedValueOnce(httpError(409));
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await screen.findByText(/Los datos cambiaron/);
    expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByRole("button", { name: "Recargar datos" }));
    await waitFor(() => expect(labelsService.templates).toHaveBeenCalledTimes(2));
    expect(labelsService.setDefault).not.toHaveBeenCalled();
  });
  it("edits paper geometry and sends its concurrency token", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    fireEvent.click(await screen.findByRole("button", { name: "Editar formato" }));
    fireEvent.change(await screen.findByLabelText("Margen izquierdo (mm)"), { target: { value: "1,25" } });
    save();
    await waitFor(() => expect(labelsService.updatePaper).toHaveBeenCalledWith("p1", 20, { ...paper.definition, leftMm: 1.25 }));
  });
  it("creates a paper format with all official fields", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
    fireEvent.click(screen.getByRole("button", { name: "Nuevo formato" }));
    fireEvent.change(await nameField(), { target: { value: "Nuevo" } });
    fireEvent.change(screen.getByLabelText("Ancho (mm)"), { target: { value: "100" } });
    fireEvent.change(screen.getByLabelText("Alto (mm)"), { target: { value: "200" } });
    save();
    await waitFor(() => expect(labelsService.createPaper).toHaveBeenCalledWith({ ...paper.definition, name: "Nuevo", widthMm: 100, heightMm: 200 }));
  });
  it("fixes a roll to one row, one column and no separations", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
    fireEvent.click(screen.getByRole("button", { name: "Nuevo formato" }));
    fireEvent.change(await nameField(), { target: { value: "Rollo 50" } });
    fireEvent.change(screen.getByLabelText("Ancho (mm)"), { target: { value: "50" } });
    fireEvent.change(screen.getByLabelText("Alto (mm)"), { target: { value: "30" } });
    fireEvent.change(screen.getByLabelText("Columnas"), { target: { value: "3" } });
    const rollTile = screen.getByText("Rollo", { selector: ".zh-toggle-tile__title" }).closest("button")!;
    fireEvent.click(rollTile);
    // The four layout controls are replaced by an explanation; their contract values are still sent.
    await screen.findByText(/Un rollo imprime una etiqueta tras otra/);
    expect(screen.queryByLabelText("Columnas")).toBeNull();
    expect(screen.queryByLabelText("Espacio entre columnas (mm)")).toBeNull();
    expect(rollTile.getAttribute("aria-pressed")).toBe("true");
    save();
    await waitFor(() => expect(labelsService.createPaper).toHaveBeenCalledWith({ ...paper.definition, name: "Rollo 50", isRoll: true, widthMm: 50, heightMm: 30 }));
  });
  it("shows the labels per sheet and the largest label each one admits, truncated", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
    fireEvent.click(screen.getByRole("button", { name: "Nuevo formato" }));
    fireEvent.change(await nameField(), { target: { value: "A4" } });
    fireEvent.change(screen.getByLabelText("Ancho (mm)"), { target: { value: "210" } });
    fireEvent.change(screen.getByLabelText("Alto (mm)"), { target: { value: "297" } });
    fireEvent.change(screen.getByLabelText("Columnas"), { target: { value: "3" } });
    fireEvent.change(screen.getByLabelText("Filas"), { target: { value: "7" } });
    fireEvent.change(screen.getByLabelText("Margen izquierdo (mm)"), { target: { value: "7.5" } });
    fireEvent.change(screen.getByLabelText("Margen derecho (mm)"), { target: { value: "7.5" } });
    fireEvent.change(screen.getByLabelText("Espacio entre columnas (mm)"), { target: { value: "2.5" } });
    // (210 − 15 − 2 × 2.5) / 3 = 63.333… → 63.33 (never rounded up); 297 / 7 = 42.428… → 42.42.
    expect(await screen.findByText("21 etiquetas por hoja (3 columnas × 7 filas).")).toBeTruthy();
    expect(within(screen.getByRole("dialog")).getByText("Espacio por etiqueta: 63.33 × 42.42 mm")).toBeTruthy();
    expect(within(screen.getByRole("dialog")).getByText("Papel 210 × 297 mm")).toBeTruthy();
  });
  it("validates paper geometry next to the field before sending", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
    fireEvent.click(screen.getByRole("button", { name: "Nuevo formato" }));
    fireEvent.change(await nameField(), { target: { value: "Hoja" } });
    fireEvent.change(screen.getByLabelText("Ancho (mm)"), { target: { value: "50" } });
    fireEvent.change(screen.getByLabelText("Alto (mm)"), { target: { value: "30" } });
    fireEvent.change(screen.getByLabelText("Columnas"), { target: { value: "6" } });
    save();
    await screen.findByText("Con estas medidas caben como máximo 5 columnas de 10 mm. Reduzca columnas, márgenes o separación.");
    expect(labelsService.createPaper).not.toHaveBeenCalled();
  });
  it("distinguishes a missing default and sends null for the first assignment", async () => {
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(404));
    mount(); await defaults();
    expect(screen.getAllByText("Sin configuración predeterminada")).toHaveLength(4);
    fireEvent.change(screen.getByLabelText(/^Plantilla publicada/), { target: { value: "t1" } });
    fireEvent.change(screen.getByLabelText(/^Formato de papel/), { target: { value: "p1" } });
    fireEvent.change(screen.getByLabelText(/^Nombre del perfil de impresión/), { target: { value: "Nuevo perfil" } });
    save();
    await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledWith("Central", { templateId: "t1", paperFormatId: "p1", profileName: "Nuevo perfil", dpi: 203, rowVersion: null }));
  });
  it("shows invalid defaults, retains their token and updates the assignment", async () => {
    vi.mocked(labelsService.getDefault).mockResolvedValue({ ...assignment, isValid: false });
    mount(); await defaults();
    expect(screen.getByText(/configuración guardada es inválida/)).toBeTruthy();
    fireEvent.change(screen.getByLabelText(/^Resolución de la impresora/), { target: { value: "300" } });
    save();
    await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledWith("Central", { templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 300, rowVersion: 30 }));
  });
  it("does not interpret other default errors as absence", async () => {
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(403));
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    await screen.findByText(/No se pudo completar/);
    expect(screen.queryByText("Sin configuración predeterminada")).toBeNull();
    expect(screen.queryByRole("button", { name: "Configurar Central" })).toBeNull();
  });
  it("explains that the default is optional and offers removal only for configured contexts", async () => {
    vi.mocked(labelsService.getDefault).mockImplementation(async context => { if (context === "Central") return assignment; throw httpError(404); });
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    await screen.findByRole("button", { name: "Configurar Central" });
    expect(screen.getByText(/Preferencia opcional por origen: .* sin restringir las plantillas disponibles/)).toBeTruthy();
    expect(screen.getAllByText("Sin configuración predeterminada")).toHaveLength(3);
    expect(screen.getByRole("button", { name: "Quitar predeterminado de Central" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Quitar predeterminado de Ítems" })).toBeNull();
  });
  it("removes a default after confirmation with its token and reloads the context as without default", async () => {
    vi.spyOn(labelsService, "clearDefault").mockResolvedValue(true);
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    const remove = await screen.findByRole("button", { name: "Quitar predeterminado de Central" });
    vi.mocked(message.confirm).mockResolvedValueOnce(false);
    fireEvent.click(remove);
    await waitFor(() => expect(message.confirm).toHaveBeenCalledTimes(1));
    expect(labelsService.clearDefault).not.toHaveBeenCalled();
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(404));
    fireEvent.click(remove);
    await waitFor(() => expect(labelsService.clearDefault).toHaveBeenCalledWith("Central", 30));
    await waitFor(() => expect(screen.getAllByText("Sin configuración predeterminada")).toHaveLength(4));
  });
  it("reports a stale token on removal and offers an explicit reload without retrying", async () => {
    vi.spyOn(labelsService, "clearDefault").mockRejectedValue(httpError(409));
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    fireEvent.click(await screen.findByRole("button", { name: "Quitar predeterminado de Central" }));
    await screen.findByText(/Recargue los datos antes de volver a guardar/);
    expect(labelsService.clearDefault).toHaveBeenCalledTimes(1);
  });
  it("informs about missing published templates, links to them and blocks incomplete defaults", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, currentPublishedVersionId: null, draftVersionNumber: 1 }]);
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(404));
    mount(); await defaults();
    const dialog = screen.getByRole("dialog");
    expect(within(dialog).getByText(/No hay plantillas activas publicadas/)).toBeTruthy();
    expect((within(dialog).getByRole("button", { name: "Guardar" }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(within(dialog).getByRole("button", { name: "Ir a Plantillas" }));
    await waitFor(() => expect(screen.getByRole("tab", { name: "Plantillas" }).getAttribute("aria-selected")).toBe("true"));
    expect(labelsService.setDefault).not.toHaveBeenCalled();
  });
  it("discards old-company reads and reloads in the new operating company", async () => {
    let resolveOld!: (value: LabelTemplate[]) => void;
    vi.mocked(labelsService.templates).mockImplementationOnce(() => new Promise(resolve => { resolveOld = resolve; }));
    mount();
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await screen.findByText(template.name);
    await act(async () => resolveOld([{ ...template, name: "Empresa anterior" }]));
    expect(screen.queryByText("Empresa anterior")).toBeNull();
    expect(labelsService.templates).toHaveBeenCalledTimes(2);
  });
  it("prevents duplicate submissions while saving", async () => {
    vi.mocked(labelsService.changeTemplate).mockImplementation(() => new Promise(() => {}));
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    const row = screen.getByText(template.name).closest("tr")!;
    fireEvent.click(within(row).getByRole("button", { name: "Desactivar" }));
    expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1);
  });
  it("activates inactive templates using the current token", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, isActive: false }]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Activar" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Activate", rowVersion: 10 }));
  });
  it("deactivates paper without automatically reassigning defaults", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    fireEvent.click(await screen.findByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(labelsService.setPaperActive).toHaveBeenCalledWith("p1", 20, false));
    expect(labelsService.setDefault).not.toHaveBeenCalled();
  });
  it("returns from an empty page after a full final page", async () => {
    vi.mocked(labelsService.templates).mockImplementation(async skip => skip ? [] : Array.from({ length: 20 }, (_, i) => ({ ...template, id: `t${i}`, name: `Plantilla ${i}` })));
    mount(); await screen.findByText("Plantilla 0");
    fireEvent.click(screen.getByText("chevron_right").closest("button")!);
    fireEvent.click(await screen.findByRole("button", { name: "Anterior" }));
    await screen.findByText("Plantilla 0");
    expect(vi.mocked(labelsService.templates).mock.calls.map(v => v[0])).toEqual([0, 20, 0]);
  });
  it("keeps the designer values and shows official 422 errors inside it when saving fails", async () => {
    const error = httpError(422);
    error.response!.data = { data: { errors: { name: ["El nombre no está disponible."] } } };
    vi.mocked(labelsService.createTemplate).mockRejectedValueOnce(error);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    fireEvent.click(await screen.findByRole("button", { name: "Añadir Rectángulo" }));
    fireEvent.change(await nameField(), { target: { value: "Conservar" } });
    const saveButton = () => screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
    await waitFor(() => expect(saveButton().disabled).toBe(false));
    fireEvent.click(saveButton());
    await screen.findByText("El nombre no está disponible.");
    expect(screen.getByText(/Revise los campos marcados/)).toBeTruthy();
    expect(((await nameField()) as HTMLInputElement).value).toBe("Conservar");
    expect(screen.getAllByText("Rectángulo 1").length).toBeGreaterThan(0);
    expect(labelsService.versions).not.toHaveBeenCalled();
  });
  it("loads and updates all four registered contexts", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    await screen.findByRole("button", { name: "Configurar Central" });
    for (const context of ["Central", "Items", "Purchases", "Inventory"] as const) expect(labelsService.getDefault).toHaveBeenCalledWith(context, expect.any(AbortSignal));
    for (const [context, name] of [["Items", "Ítems"], ["Purchases", "Compras"], ["Inventory", "Inventario"]] as const) {
      fireEvent.click(await screen.findByRole("button", { name: `Configurar ${name}` }));
      await screen.findByLabelText(/^Nombre del perfil de impresión/);
      save();
      await waitFor(() => expect(labelsService.setDefault).toHaveBeenLastCalledWith(context, { templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 30 }));
      await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    }
  });
  it("ignores an old-company mutation response after a switch", async () => {
    let finish!: (value: LabelTemplate) => void;
    vi.mocked(labelsService.changeTemplate).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await screen.findByText(template.name);
    await act(async () => finish({ ...template, name: "Anterior", isActive: false }));
    expect(labelsService.templates).toHaveBeenCalledTimes(2);
    expect(screen.queryByText("Anterior")).toBeNull();
  });
  it("preserves unsaved form values when tab navigation is cancelled", async () => {
    useAuthStore.setState({ isAuthenticated: true });
    vi.mocked(message.confirm).mockResolvedValueOnce(false);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    fireEvent.change(await nameField(), { target: { value: "Pendiente" } });
    fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await waitFor(() => expect(message.confirm).toHaveBeenCalled());
    expect(((await nameField()) as HTMLInputElement).value).toBe("Pendiente");
    expect(labelsService.papers).not.toHaveBeenCalled();
  });
  it.each(["templates", "papers", "defaults"] as const)("blocks section navigation throughout a pending %s mutation", async section => {
    let finish!: () => void;
    mount(); await screen.findByText(template.name);
    if (section === "defaults") {
      await defaults();
      vi.mocked(labelsService.setDefault).mockImplementationOnce(() => new Promise(resolve => { finish = () => resolve(assignment); }));
      save();
      await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledTimes(1));
    } else if (section === "papers") {
      fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
      await screen.findByText("A4");
      vi.mocked(labelsService.setPaperActive).mockImplementationOnce(() => new Promise(resolve => { finish = () => resolve(paper); }));
      fireEvent.click(await screen.findByRole("button", { name: "Desactivar" }));
      await waitFor(() => expect(labelsService.setPaperActive).toHaveBeenCalledTimes(1));
    } else {
      vi.mocked(labelsService.changeTemplate).mockImplementationOnce(() => new Promise(resolve => { finish = () => resolve(template); }));
      fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
      await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledTimes(1));
    }
    const active = screen.getByRole("tab", { selected: true, name: section === "templates" ? "Plantillas" : section === "papers" ? "Formatos de papel" : "Configuración predeterminada" });
    for (const name of ["Plantillas", "Formatos de papel", "Configuración predeterminada"]) {
      const tab = screen.getByRole("tab", { name });
      expect(tab.getAttribute("aria-disabled")).toBe("true");
      fireEvent.click(tab);
      expect(active.getAttribute("aria-selected")).toBe("true");
    }
    await act(async () => finish());
    await waitFor(() => expect(screen.getByRole("tab", { name: "Plantillas" }).getAttribute("aria-disabled")).not.toBe("true"));
    fireEvent.click(screen.getByRole("tab", { name: section === "papers" ? "Plantillas" : "Formatos de papel" }));
    await screen.findByText(section === "papers" ? template.name : "A4");
  });
  it.each(["templates", "papers"] as const)("locks duplicate and incompatible actions while confirming %s", async section => {
    let confirm!: (answer: boolean) => void;
    vi.mocked(message.confirm).mockImplementationOnce(() => new Promise(resolve => { confirm = resolve; }));
    mount(); await screen.findByText(template.name);
    if (section === "papers") {
      fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
      await screen.findByText("A4");
    }
    const deactivate = screen.getByRole("button", { name: "Desactivar" });
    fireEvent.click(deactivate);
    fireEvent.click(deactivate);
    fireEvent.click(screen.getByRole("button", { name: section === "papers" ? "Editar formato" : "Ver" }));
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.setPaperActive).not.toHaveBeenCalled();
    await act(async () => confirm(false));
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.setPaperActive).not.toHaveBeenCalled();
    expect((deactivate as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(deactivate);
    await waitFor(() => expect(section === "papers" ? labelsService.setPaperActive : labelsService.changeTemplate).toHaveBeenCalledTimes(1));
  });
  it.each(["templates", "papers"] as const)("ignores a %s confirmation resolved after switching company", async section => {
    let confirm!: (answer: boolean) => void;
    vi.mocked(message.confirm).mockImplementationOnce(() => new Promise(resolve => { confirm = resolve; }));
    mount(); await screen.findByText(template.name);
    if (section === "papers") {
      fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
      await screen.findByText("A4");
    }
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    expect(message.confirm).toHaveBeenCalledTimes(1);
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await screen.findByText(template.name);
    await act(async () => confirm(true));
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.setPaperActive).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
  });
  it.each(["templates", "papers"] as const)("releases the %s confirmation lock after failure", async section => {
    vi.mocked(message.confirm).mockRejectedValueOnce(new Error("Confirmation failed"));
    mount(); await screen.findByText(template.name);
    if (section === "papers") {
      fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
      await screen.findByText("A4");
    }
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await screen.findByText("Confirmation failed");
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.setPaperActive).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(section === "papers" ? labelsService.setPaperActive : labelsService.changeTemplate).toHaveBeenCalledTimes(1));
  });
});
