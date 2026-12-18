// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { message } from "../../../lib/messages";
import { labelsService, type LabelPaper, type LabelTemplate, type LabelVersion, type PaperDefinition } from "../api/labelsService";
import { LabelsSettingsPage } from "./LabelsSettingsPage";

// LABELS-UI-01-A: dimensions, dimensional compatibility (exact hundredths, paperMaxLabel), errors inside modals and next steps.
vi.mock("../../../lib/messages", () => ({ message: { confirm: vi.fn().mockResolvedValue(true) } }));
const small: LabelTemplate = { id: "t32", name: "Góndola 32", isActive: true, currentPublishedVersionId: "v1", draftVersionNumber: null, rowVersion: 10, publishedSize: { widthMm: 32, heightMm: 25 }, draftSize: null };
const roll: PaperDefinition = { name: "Rollo 32", isRoll: true, widthMm: 32, heightMm: 25, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 };
const paperOf = (definition: PaperDefinition, id = "p1"): LabelPaper => ({ id, name: definition.name, isActive: true, rowVersion: 20, definition });
const logo = { id: "6f9b0c1e-1d2a-4c3b-9e8f-7a6b5c4d3e2f", type: "Logo", xMm: 1, yMm: 1, widthMm: 10, heightMm: 10 };
const published: LabelVersion = { id: "v1", versionNumber: 1, isPublished: true, rowVersion: 11, widthMm: 32, heightMm: 25,
  definitionJson: JSON.stringify({ schemaVersion: 1, widthMm: 32, heightMm: 25, elements: [logo] }) };
function httpError(status: number, data: unknown = {}) {
  return new AxiosError("Rejected", undefined, undefined, undefined, { status, data, statusText: "Rejected", headers: {}, config: { headers: {} } } as never);
}
function mount() { return render(<MemoryRouter><I18nProvider><LabelsSettingsPage /></I18nProvider></MemoryRouter>); }
const dialog = () => screen.getByRole("dialog");
const field = (label: string | RegExp) => within(dialog()).getByLabelText(label);
async function openPaper(name = "Editar formato") {
  fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
  fireEvent.click(await screen.findByRole("button", { name }));
  await screen.findByRole("dialog");
}
const compatibility = (name: string) => within(dialog()).getByText(name).closest("li")!;

beforeEach(() => {
  localStorage.clear();
  useAuthStore.setState({ user: null, isAuthenticated: false, companySessionVersion: 1 });
  vi.mocked(message.confirm).mockClear().mockResolvedValue(true);
  useSessionStore.setState({ isLoaded: true, authorization: { roles: [], permissions: ["labels.manage"] } });
  vi.spyOn(labelsService, "templates").mockResolvedValue([small]);
  vi.spyOn(labelsService, "versions").mockResolvedValue([published]);
  vi.spyOn(labelsService, "papers").mockResolvedValue([paperOf(roll)]);
  vi.spyOn(labelsService, "changeTemplate").mockResolvedValue(small);
  vi.spyOn(labelsService, "saveTemplate").mockResolvedValue({ ...small, currentPublishedVersionId: "v2", draftVersionNumber: null, rowVersion: 15 });
  vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
  vi.spyOn(labelsService, "createPaper").mockResolvedValue(paperOf(roll));
  vi.spyOn(labelsService, "updatePaper").mockResolvedValue(paperOf(roll));
  vi.spyOn(labelsService, "getDefault").mockRejectedValue(httpError(404));
  vi.spyOn(labelsService, "setDefault").mockResolvedValue({ context: "Central", templateId: "t32", paperFormatId: "p1", profileName: "P", dpi: 203, rowVersion: 1, isValid: true });
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });

describe("Paper format compatibility", () => {
  it("shows a 32 × 25 template compatible with a 32 × 25 roll without margins and updates immediately with 1 mm margins", async () => {
    mount(); await openPaper();
    expect(within(compatibility("Góndola 32")).getByText("Compatible")).toBeTruthy();
    expect(within(dialog()).getByText("1 de 1 caben en este formato.")).toBeTruthy();
    for (const label of ["Margen superior (mm)", "Margen derecho (mm)", "Margen inferior (mm)", "Margen izquierdo (mm)"]) fireEvent.change(field(label), { target: { value: "1" } });
    // Physical paper and available space are shown apart: 32 × 25 paper, 30 × 23 space.
    await within(dialog()).findByText("Espacio por etiqueta: 30 × 23 mm");
    expect(within(dialog()).getByText("Papel 32 × 25 mm")).toBeTruthy();
    const row = compatibility("Góndola 32");
    expect(within(row).getByText("Incompatible")).toBeTruthy();
    expect(within(row).getByText(/excede 2 mm de ancho y 2 mm de alto/)).toBeTruthy();
    // Roll keeps one label per page: the distribution controls are not shown.
    expect(within(dialog()).queryByLabelText("Columnas")).toBeNull();
  });
  it("computes an A4 sheet with distribution, margins and separations in exact hundredths", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([
      { ...small, id: "a", name: "Cabe", publishedSize: { widthMm: 63.33, heightMm: 38 } },
      { ...small, id: "b", name: "Excede", publishedSize: { widthMm: 63.34, heightMm: 42.5 } },
      { ...small, id: "c", name: "Borrador", currentPublishedVersionId: null, publishedSize: null, draftSize: { widthMm: 10, heightMm: 10 } },
    ]);
    mount(); await openPaper("Nuevo formato");
    fireEvent.change(field(/^Nombre/), { target: { value: "A4" } });
    for (const [label, value] of [["Ancho (mm)", "210"], ["Alto (mm)", "297"], ["Columnas", "3"], ["Filas", "7"], ["Margen izquierdo (mm)", "7.5"], ["Margen derecho (mm)", "7.5"],
      ["Margen superior (mm)", "10"], ["Margen inferior (mm)", "10"], ["Espacio entre columnas (mm)", "2.5"], ["Espacio entre filas (mm)", "1"]] as const) fireEvent.change(field(label), { target: { value } });
    // (210 − 15 − 5) / 3 = 63.33; (297 − 20 − 6) / 7 = 38.71 (truncated).
    await within(dialog()).findByText("Espacio por etiqueta: 63.33 × 38.71 mm");
    expect(within(compatibility("Cabe")).getByText("Compatible")).toBeTruthy();
    expect(within(compatibility("Excede")).getByText(/excede 0.01 mm de ancho y 3.79 mm de alto/)).toBeTruthy();
    expect(within(dialog()).queryByText("Borrador")).toBeNull();
    fireEvent.change(field("Espacio entre columnas (mm)"), { target: { value: "2.48" } });
    await waitFor(() => expect(within(compatibility("Excede")).getByText(/excede 3.79 mm de alto/)).toBeTruthy());
  });
  it("saves a valid format without compatible templates and offers the next step", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([]);
    mount(); await openPaper("Nuevo formato");
    expect(within(dialog()).getByText(/Puede guardar el formato igualmente/)).toBeTruthy();
    fireEvent.change(field(/^Nombre/), { target: { value: "Rollo 32" } });
    fireEvent.change(field("Ancho (mm)"), { target: { value: "32" } });
    fireEvent.change(field("Alto (mm)"), { target: { value: "25" } });
    fireEvent.click(within(dialog()).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(labelsService.createPaper).toHaveBeenCalled());
    fireEvent.click(await screen.findByRole("button", { name: "Configurar predeterminados" }));
    await waitFor(() => expect(screen.getByRole("tab", { name: "Configuración predeterminada" }).getAttribute("aria-selected")).toBe("true"));
  });
  it("keeps values and shows a 409 inside the open modal with an explicit reload", async () => {
    vi.mocked(labelsService.updatePaper).mockRejectedValueOnce(httpError(409));
    mount(); await openPaper();
    fireEvent.change(field("Margen izquierdo (mm)"), { target: { value: "1.5" } });
    fireEvent.click(within(dialog()).getByRole("button", { name: "Guardar" }));
    await within(dialog()).findByText(/Los datos cambiaron/);
    expect((field("Margen izquierdo (mm)") as HTMLInputElement).value).toBe("1.5");
    expect(labelsService.updatePaper).toHaveBeenCalledTimes(1);
    fireEvent.click(within(dialog()).getByRole("button", { name: "Recargar datos" }));
    await waitFor(() => expect(labelsService.papers).toHaveBeenCalledTimes(2));
  });
  it("discards the compatibility templates of the previous company", async () => {
    let resolveOld!: (value: LabelTemplate[]) => void;
    vi.mocked(labelsService.templates).mockResolvedValueOnce([small]).mockImplementationOnce(() => new Promise(resolve => { resolveOld = resolve; }));
    mount(); await screen.findByText("Góndola 32");
    fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await screen.findByText("Rollo 32");
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...small, id: "n", name: "Nueva empresa" }]);
    act(() => useAuthStore.setState({ companySessionVersion: 2 }));
    await act(async () => resolveOld([{ ...small, id: "o", name: "Empresa anterior" }]));
    fireEvent.click(await screen.findByRole("tab", { name: "Formatos de papel" }));
    fireEvent.click(await screen.findByRole("button", { name: "Editar formato" }));
    await within(await screen.findByRole("dialog")).findByText("Nueva empresa");
    expect(screen.queryByText("Empresa anterior")).toBeNull();
  });
});

describe("Template dimensions and published versions", () => {
  it("shows the current size, the printing availability and a pending previous draft", async () => {
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...small, draftVersionNumber: 2, draftSize: { widthMm: 40, heightMm: 30 } },
      { ...small, id: "u", name: "Nueva", currentPublishedVersionId: null, publishedSize: null, draftVersionNumber: 1, draftSize: { widthMm: 10, heightMm: 10 } }]);
    mount(); await screen.findByText("Nueva");
    expect(screen.getByText("32 × 25 mm")).toBeTruthy();
    expect(screen.getByText("Borrador v2 pendiente: ábrala con Ver para recuperarlo")).toBeTruthy();
    expect(screen.getByText("10 × 10 mm")).toBeTruthy();
    expect(screen.getByText("Disponible para imprimir")).toBeTruthy();
    expect(screen.getByText("No imprimible: sin publicar")).toBeTruthy();
  });
  it("shows version sizes and consults a published version read-only in the designer, without creating drafts", async () => {
    vi.mocked(labelsService.versions).mockResolvedValue([{ ...published, id: "v2", versionNumber: 2, isPublished: false, widthMm: 40, heightMm: 30 }, published]);
    mount(); await screen.findByText("Góndola 32");
    fireEvent.click(screen.getByRole("button", { name: "Historial de versiones" }));
    await within(await screen.findByRole("dialog")).findByText("40 × 30 mm");
    expect(within(dialog()).getByText("Borrador pendiente")).toBeTruthy();
    fireEvent.click(within(dialog()).getAllByRole("button", { name: "Consultar" })[1]);
    expect(await screen.findByText("Versión v1 · solo lectura")).toBeTruthy();
    expect(screen.getAllByText("Logotipo 1").length).toBeGreaterThan(0);
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("32");
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).disabled).toBe(true);
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    await within(await screen.findByRole("dialog")).findByText("40 × 30 mm");
    expect(labelsService.changeTemplate).not.toHaveBeenCalled();
    expect(labelsService.saveTemplate).not.toHaveBeenCalled();
  });
  it("recovers a previous draft in the designer, saves it and offers next steps", async () => {
    const draft = { ...published, id: "v2", versionNumber: 2, isPublished: false, rowVersion: 12,
      definitionJson: JSON.stringify({ schemaVersion: 1, widthMm: 32, heightMm: 25, elements: [{ ...logo, xMm: 5 }] }) };
    vi.mocked(labelsService.templates).mockResolvedValue([{ ...small, draftVersionNumber: 2, draftSize: { widthMm: 32, heightMm: 25 } }]);
    vi.mocked(labelsService.versions).mockResolvedValue([draft, published]);
    mount(); await screen.findByText("Góndola 32");
    fireEvent.click(screen.getByRole("button", { name: "Ver" }));
    fireEvent.click(await screen.findByRole("button", { name: "Recuperar borrador v2" }));
    const saveButton = () => screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
    await waitFor(() => expect(saveButton().disabled).toBe(false));
    vi.mocked(labelsService.versions).mockResolvedValue([{ ...draft, isPublished: true }, published]);
    fireEvent.click(saveButton());
    await waitFor(() => expect(labelsService.saveTemplate).toHaveBeenCalledWith("t32", expect.objectContaining({ rowVersion: 10, draftId: "v2", draftRowVersion: 12 })));
    expect(message.confirm).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar" }));
    fireEvent.click(await screen.findByRole("button", { name: "Ver formatos" }));
    await waitFor(() => expect(screen.getByRole("tab", { name: "Formatos de papel" }).getAttribute("aria-selected")).toBe("true"));
  });
});

describe("Default preferences", () => {
  async function configure(context: string) {
    fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    fireEvent.click(await screen.findByRole("button", { name: `Configurar ${context}` }));
    await screen.findByRole("dialog");
  }
  it("identifies reserved contexts and explains purpose and profile", async () => {
    mount(); await configure("Compras");
    expect(screen.getAllByText("Reservado")).toHaveLength(2);
    expect(within(dialog()).getByText(/Contexto reservado/)).toBeTruthy();
    expect(within(dialog()).getByText(/no selecciona una impresora física/)).toBeTruthy();
    fireEvent.click(within(dialog()).getAllByRole("button", { name: "Cancelar" }).at(-1)!);
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    fireEvent.click(await screen.findByRole("button", { name: "Configurar Central" }));
    expect(within(await screen.findByRole("dialog")).queryByText(/Contexto reservado/)).toBeNull();
  });
  it("blocks a known incompatible combination with the excess per axis and concrete actions", async () => {
    vi.mocked(labelsService.papers).mockResolvedValue([paperOf({ ...roll, name: "Rollo con márgenes", leftMm: 1, rightMm: 1, topMm: 1, bottomMm: 1 }), paperOf({ ...roll, name: "Rollo exacto" }, "p2")]);
    mount(); await configure("Central");
    expect(within(dialog()).getByRole("option", { name: "Góndola 32 · 32 × 25 mm" })).toBeTruthy();
    expect(within(dialog()).getByRole("option", { name: "Rollo con márgenes · espacio 30 × 23 mm" })).toBeTruthy();
    fireEvent.change(field(/^Plantilla publicada/), { target: { value: "t32" } });
    fireEvent.change(field(/^Formato de papel/), { target: { value: "p1" } });
    fireEvent.change(field(/^Nombre del perfil/), { target: { value: "Mostrador" } });
    await within(dialog()).findByText("Incompatible: plantilla 32 × 25 mm, espacio 30 × 23 mm.");
    expect(within(dialog()).getByText(/Excede 2 mm de ancho y 2 mm de alto/)).toBeTruthy();
    const save = within(dialog()).getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
    expect(save.disabled).toBe(true);
    expect(within(dialog()).getByRole("button", { name: "Revisar márgenes" })).toBeTruthy();
    expect(within(dialog()).getByRole("button", { name: "Revisar el diseño" })).toBeTruthy();
    fireEvent.click(within(dialog()).getByRole("button", { name: "Elegir otro formato" }));
    fireEvent.change(field(/^Formato de papel/), { target: { value: "p2" } });
    await within(dialog()).findByText("Compatible: plantilla 32 × 25 mm, espacio 32 × 25 mm.");
    fireEvent.click(save);
    await waitFor(() => expect(labelsService.setDefault).toHaveBeenCalledWith("Central", { templateId: "t32", paperFormatId: "p2", profileName: "Mostrador", dpi: 203, rowVersion: null }));
    expect(await screen.findByText("Preferencia de Central guardada.")).toBeTruthy();
  });
  it("shows a 422 inside the modal next to the field and keeps the values", async () => {
    vi.mocked(labelsService.setDefault).mockRejectedValueOnce(httpError(422, { data: { errors: { profileName: ["Perfil no admitido."] } } }));
    mount(); await configure("Central");
    fireEvent.change(field(/^Plantilla publicada/), { target: { value: "t32" } });
    fireEvent.change(field(/^Formato de papel/), { target: { value: "p1" } });
    fireEvent.change(field(/^Nombre del perfil/), { target: { value: "Raro" } });
    fireEvent.click(within(dialog()).getByRole("button", { name: "Guardar" }));
    await within(dialog()).findByText("Perfil no admitido.");
    expect(within(dialog()).getByText(/Revise los campos marcados/)).toBeTruthy();
    expect((field(/^Nombre del perfil/) as HTMLInputElement).value).toBe("Raro");
    expect(screen.getAllByText(/Revise los campos marcados/)).toHaveLength(1);
  });
});
