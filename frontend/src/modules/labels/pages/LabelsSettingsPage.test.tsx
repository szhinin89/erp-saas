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
async function defaults() { fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" })); await screen.findByLabelText("Nombre del perfil PDF"); }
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
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Nueva" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.createTemplate).toHaveBeenCalledWith("Nueva"));
  });
  it("renames using the template token", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Renombrar" }));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Otro" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Rename", rowVersion: 10, name: "Otro" }));
  });
  it("keeps published versions immutable and creates a draft from the current publication", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Crear borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "CreateDraft", rowVersion: 10, versionId: "v1", versionRowVersion: 11 }));
    expect(screen.queryByRole("button", { name: "Publicar borrador" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Editar diseño" })).toBeNull();
    expect(screen.queryByRole("textbox")).toBeNull();
  });
  it("publishes only a current draft after confirmation", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...template, draftVersionNumber: 2 }]);
    vi.mocked(labelsService.versions).mockResolvedValue([published, { ...published, id: "v2", versionNumber: 2, rowVersion: 12, isPublished: false }]);
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Publicar borrador" }));
    await waitFor(() => expect(labelsService.changeTemplate).toHaveBeenCalledWith("t1", { action: "Publish", rowVersion: 10, versionId: "v2", versionRowVersion: 12 }));
    expect(message.confirm).toHaveBeenCalled();
    expect(screen.queryByRole("button", { name: "Crear borrador" })).toBeNull();
  });
  it("duplicates the selected historical version", async () => {
    mount(); await screen.findByText(template.name);
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    fireEvent.click(await screen.findByRole("button", { name: "Duplicar esta versión" }));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Copia" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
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
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.updatePaper).toHaveBeenCalledWith("p1", 20, { ...paper.definition, leftMm: 1.25 }));
  });
  it("creates a paper format with all official fields", async () => {
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("A4");
    fireEvent.click(screen.getByRole("button", { name: "Nuevo formato" }));
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Nuevo" } });
    fireEvent.change(screen.getByLabelText("Ancho (mm)"), { target: { value: "100" } });
    fireEvent.change(screen.getByLabelText("Alto (mm)"), { target: { value: "200" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.createPaper).toHaveBeenCalledWith({ ...paper.definition, name: "Nuevo", widthMm: 100, heightMm: 200 }));
  });
  it("distinguishes a missing default and sends null for the first assignment", async () => {
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(404));
    mount(); await defaults();
    expect(screen.getByText(/todavía no tiene configuración/)).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Plantilla publicada"), { target: { value: "t1" } });
    fireEvent.change(screen.getByLabelText("Formato de papel"), { target: { value: "p1" } });
    fireEvent.change(screen.getByLabelText("Nombre del perfil PDF"), { target: { value: "Nuevo perfil" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledWith("Central", { templateId: "t1", paperFormatId: "p1", profileName: "Nuevo perfil", dpi: 203, rowVersion: null }));
  });
  it("shows invalid defaults, retains their token and updates the assignment", async () => {
    vi.mocked(labelsService.getDefault).mockResolvedValue({ ...assignment, isValid: false });
    mount(); await defaults();
    expect(screen.getByText(/configuración guardada es inválida/)).toBeTruthy();
    fireEvent.change(screen.getByLabelText("DPI"), { target: { value: "300" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledWith("Central", { templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 300, rowVersion: 30 }));
  });
  it("does not interpret other default errors as absence", async () => {
    vi.mocked(labelsService.getDefault).mockRejectedValue(httpError(403));
    mount(); fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    await screen.findByText(/No se pudo completar/);
    expect(screen.queryByText(/todavía no tiene configuración/)).toBeNull();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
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
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Conservar" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await screen.findAllByText("El nombre no está disponible.");
    expect((screen.getByRole("textbox") as HTMLInputElement).value).toBe("Conservar");
  });
  it("loads and updates all four registered contexts", async () => {
    mount(); await defaults();
    for (const context of ["Items", "Purchases", "Inventory"] as const) {
      fireEvent.change(screen.getByLabelText("Contexto"), { target: { value: context } });
      await waitFor(() => expect(labelsService.getDefault).toHaveBeenLastCalledWith(context, expect.any(AbortSignal)));
      await screen.findByLabelText("Nombre del perfil PDF");
      fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
      await waitFor(() => expect(labelsService.setDefault).toHaveBeenLastCalledWith(context, { templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 30 }));
      await waitFor(() => expect((screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement).disabled).toBe(false));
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
    fireEvent.change(await screen.findByLabelText("Nombre"), { target: { value: "Pendiente" } });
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
      fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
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
