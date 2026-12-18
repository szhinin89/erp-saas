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
const template: LabelTemplate = { id: "t1", name: "Plantilla uno", isActive: true, currentPublishedVersionId: "v1", draftVersionNumber: null, rowVersion: 10 };
const published: LabelVersion = { id: "v1", versionNumber: 1, isPublished: true, definitionJson: "{}", rowVersion: 11 };
const paper = { id: "p1", name: "A4", isActive: true, rowVersion: 20, definition: { name: "A4", isRoll: false, widthMm: 210, heightMm: 297, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 } };
const assignment: LabelDefault = { context: "Central", templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 30, isValid: true };
function httpError(status: number) {
  return new AxiosError("Rejected", undefined, undefined, undefined, { status, data: {}, statusText: "Rejected", headers: {}, config: { headers: {} } } as never);
}
function mount() { return render(<MemoryRouter><I18nProvider><LabelsSettingsPage /></I18nProvider></MemoryRouter>); }
const validDraft = JSON.stringify({ schemaVersion: 1, widthMm: 50, heightMm: 30, elements: [{ id: "6f9b0c1e-1d2a-4c3b-9e8f-7a6b5c4d3e2f", type: "Logo", xMm: 0, yMm: 0, widthMm: 10, heightMm: 10 }] });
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
  it("loads with labels.manage and creates an initial draft by name", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    fireEvent.change(await nameField(), { target: { value: "Nueva" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear y diseñar" }));
    await waitFor(() => expect(labelsService.createTemplate).toHaveBeenCalledWith("Nueva"));
  });
  it("opens the designer of the new draft right after creating a template", async () => {
    const created = { ...template, id: "t2", name: "Nueva", currentPublishedVersionId: null, draftVersionNumber: 1 };
    vi.mocked(labelsService.createTemplate).mockResolvedValue(created);
    vi.mocked(labelsService.versions).mockResolvedValue([{ id: "d1", versionNumber: 1, isPublished: false, definitionJson: JSON.stringify({ schemaVersion: 1, widthMm: 10, heightMm: 10, elements: [] }), rowVersion: 5 }]);
    vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    fireEvent.change(await nameField(), { target: { value: "Nueva" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear y diseñar" }));
    await screen.findByRole("button", { name: "Guardar borrador" });
    expect(labelsService.versions).toHaveBeenCalledWith("t2");
    expect(screen.getByRole("heading", { name: "Nueva" })).toBeTruthy();
  });
  it("shows understandable template states", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, draftVersionNumber: 2 }, { ...template, id: "t3", name: "Otra", isActive: false, currentPublishedVersionId: null, draftVersionNumber: 1 }]);
    mount(); await screen.findByText("Otra");
    for (const text of ["Publicada", "Borrador v2", "Sin publicar", "Inactiva", "Borrador v1"]) expect(screen.getByText(text)).toBeTruthy();
    expect(screen.getAllByRole("button", { name: "Editar diseño" })).toHaveLength(1);
  });
  it("blocks publishing an empty draft and explains how to complete it", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, draftVersionNumber: 2 }]);
    vi.mocked(labelsService.versions).mockResolvedValue([published, { ...published, id: "v2", versionNumber: 2, rowVersion: 12, isPublished: false, definitionJson: JSON.stringify({ schemaVersion: 1, widthMm: 10, heightMm: 10, elements: [] }) }]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Publicar borrador" }));
    await screen.findByText(/El borrador no tiene elementos/);
    expect(message.confirm).not.toHaveBeenCalled();
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
  });
  it("renames using the template token", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Renombrar" }));
    fireEvent.change(await nameField(), { target: { value: "Otro" } });
    save();
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Rename", rowVersion: 10, name: "Otro" }));
  });
  it("keeps published versions immutable and creates a draft from the current publication", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).queryByRole("button", { name: "Publicar borrador" })).toBeNull();
    expect(within(dialog).queryByRole("button", { name: "Editar diseño" })).toBeNull();
    expect(within(dialog).queryByRole("textbox")).toBeNull();
    fireEvent.click(within(dialog).getByRole("button", { name: "Crear borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "CreateDraft", rowVersion: 10, versionId: "v1", versionRowVersion: 11 }));
  });
  it("publishes only a current draft after confirmation", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, draftVersionNumber: 2 }]);
    vi.mocked(labelsService.versions).mockResolvedValue([published, { ...published, id: "v2", versionNumber: 2, rowVersion: 12, isPublished: false, definitionJson: validDraft }]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await within(await screen.findByRole("dialog")).findByRole("button", { name: "Publicar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Publish", rowVersion: 10, versionId: "v2", versionRowVersion: 12 }));
    expect(message.confirm).toHaveBeenCalled();
    expect(screen.queryByRole("button", { name: "Crear borrador" })).toBeNull();
  });
  it("duplicates the selected historical version", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Duplicar esta versión" }));
    fireEvent.change(await nameField(), { target: { value: "Copia" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear y diseñar" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Duplicate", rowVersion: 10, versionId: "v1", versionRowVersion: 11, name: "Copia" }));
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
    expect(screen.getByText("Cada etiqueta puede medir hasta 63.33 × 42.42 mm.")).toBeTruthy();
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
    expect(screen.getAllByText("Sin configurar")).toHaveLength(4);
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
    expect(screen.queryByText("Sin configurar")).toBeNull();
    expect(screen.queryByRole("button", { name: "Configurar Central" })).toBeNull();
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
  it("keeps field values and displays official 422 errors", async () => {
    const error = httpError(422);
    error.response!.data = { data: { errors: { name: ["El nombre no está disponible."] } } };
    vi.mocked(labelsService.createTemplate).mockRejectedValueOnce(error);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Nueva plantilla" }));
    fireEvent.change(await nameField(), { target: { value: "Conservar" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear y diseñar" }));
    await screen.findAllByText("El nombre no está disponible.");
    expect((screen.getByRole("textbox") as HTMLInputElement).value).toBe("Conservar");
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
    expect((screen.getByRole("textbox") as HTMLInputElement).value).toBe("Pendiente");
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
    fireEvent.click(screen.getByRole("button", { name: section === "papers" ? "Editar formato" : "Renombrar" }));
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
