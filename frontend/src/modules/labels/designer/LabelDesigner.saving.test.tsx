// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { AxiosError } from "axios";
import { I18nProvider } from "../../../i18n/i18n";
import { useAuthStore } from "../../../store/authStore";
import { message } from "../../../lib/messages";
import { labelsService, type LabelVersion } from "../api/labelsService";
import { LabelDesigner } from "./LabelDesigner";
import { add, clickSave, definition, stubDesignerServices, template } from "./LabelDesigner.testFixtures";

// Single designer: New and View share LabelDesigner; Save creates or publishes in one request; versions are internal.
vi.mock("../../../lib/messages", () => ({ message: { confirm: vi.fn().mockResolvedValue(true) } }));
const close = vi.fn(); const saved = vi.fn();
beforeEach(() => {
  close.mockClear(); saved.mockClear();
  useAuthStore.setState({ isAuthenticated: true, companySessionVersion: 1 });
  vi.mocked(message.confirm).mockReset().mockResolvedValue(true);
  URL.createObjectURL = vi.fn(() => "blob:sample"); URL.revokeObjectURL = vi.fn();
  stubDesignerServices();
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
describe("Single designer: new, view, save, cancel, previous drafts and consultation", () => {
  const rect = (id: string, widthMm: number) => ({ id, type: "Rectangle", xMm: 1, yMm: 1, widthMm, heightMm: 5, strokeMm: 0.2 });
  const doc = (w: number, h: number, elements: unknown[]) => JSON.stringify({ schemaVersion: 1, widthMm: w, heightMm: h, elements });
  const publishedTemplate = { ...template, name: "Góndola", currentPublishedVersionId: "p1", draftVersionNumber: null, rowVersion: 30, publishedSize: { widthMm: 60, heightMm: 40 }, draftSize: null };
  const p1: LabelVersion = { id: "p1", versionNumber: 1, isPublished: true, definitionJson: doc(60, 40, [rect("11111111-1111-4111-8111-111111111111", 10)]), rowVersion: 31, widthMm: 60, heightMm: 40 };
  const render2 = (source: Parameters<typeof LabelDesigner>[0]["source"], useAsBase = vi.fn()) => {
    render(<MemoryRouter><I18nProvider><LabelDesigner source={source} onClose={close} onSaved={saved} onUseAsBase={useAsBase} /></I18nProvider></MemoryRouter>);
    return useAsBase;
  };
  const saveButton = () => screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
  const writes = () => [labelsService.saveTemplate, labelsService.changeTemplate].map(f => vi.mocked(f).mock.calls.length).concat(vi.mocked(labelsService.createTemplate).mock.calls.length);
  beforeEach(() => {
    vi.spyOn(labelsService, "createTemplate").mockResolvedValue({ ...publishedTemplate, id: "n", name: "Nueva", rowVersion: 40 });
  });

  it("creates a template: nothing is written until Save, which creates and publishes in one request", async () => {
    // The server answers with version 1 published (the double returns the definition that was sent).
    vi.mocked(labelsService.versions).mockImplementation(async () => [{ ...p1, definitionJson: vi.mocked(labelsService.createTemplate).mock.calls[0][1] }]);
    render2({ kind: "new", definitionJson: JSON.stringify(definition) });
    expect(screen.getByText("Nueva plantilla")).toBeTruthy();
    expect(saveButton().disabled).toBe(true);
    expect(screen.getByText("Sin cambios para guardar.")).toBeTruthy();
    await add("Rectangle");
    expect(await screen.findByText("Indique el nombre de la plantilla para guardar.")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Nueva" } });
    await clickSave();
    await waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    expect(labelsService.createTemplate).toHaveBeenCalledWith("Nueva", expect.stringContaining("\"Rectangle\""));
    expect(writes()).toEqual([0, 0, 1]);
    expect(await screen.findByText(/Guardado: versión v1 publicada y vigente/)).toBeTruthy();
    expect(screen.getByRole("button", { name: "Cerrar" })).toBeTruthy();
  });
  it("consults a template without writes and closes directly when there are no changes", async () => {
    render2({ kind: "template", template: publishedTemplate, versions: [p1] });
    expect(screen.getByText("Versión vigente v1")).toBeTruthy();
    expect((screen.getByLabelText("Nombre") as HTMLInputElement).value).toBe("Góndola");
    expect(saveButton().disabled).toBe(true);
    expect(screen.getByText("Sin cambios para guardar.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    await waitFor(() => expect(close).toHaveBeenCalledTimes(1));
    expect(message.confirm).not.toHaveBeenCalled();
    expect(writes()).toEqual([0, 0, 0]);
  });
  it("modifies the properties directly and saves a new version with the template token only", async () => {
    render2({ kind: "template", template: publishedTemplate, versions: [p1] });
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Góndola grande" } });
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: "70" } });
    await clickSave();
    await waitFor(() => expect(labelsService.saveTemplate).toHaveBeenCalledTimes(1));
    const [id, body] = vi.mocked(labelsService.saveTemplate).mock.calls[0];
    expect(id).toBe("t");
    expect(body).toMatchObject({ rowVersion: 30, name: "Góndola grande" });
    expect(body.draftId).toBeUndefined();
    expect(JSON.parse(body.definitionJson).widthMm).toBe(70);
    expect(message.confirm).not.toHaveBeenCalled();
  });
  it("cancels pending changes after confirmation without writing", async () => {
    render2({ kind: "template", template: publishedTemplate, versions: [p1] });
    fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: "70" } });
    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));
    await waitFor(() => expect(close).toHaveBeenCalledTimes(1));
    expect(message.confirm).toHaveBeenCalledTimes(1);
    expect(writes()).toEqual([0, 0, 0]);
  });
  it("keeps the values and marks the name when another template already uses it", async () => {
    vi.mocked(labelsService.saveTemplate).mockRejectedValueOnce(new AxiosError("409", undefined, undefined, undefined, { status: 409, data: { code: "UNIQUE_VIOLATION", message: "Ya existe" } } as never));
    render2({ kind: "template", template: publishedTemplate, versions: [p1] });
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Otra" } });
    await clickSave();
    expect(await screen.findByText("Ya existe una plantilla con este nombre.")).toBeTruthy();
    expect((screen.getByLabelText("Nombre") as HTMLInputElement).value).toBe("Otra");
    expect(screen.queryByRole("button", { name: "Recargar datos" })).toBeNull();
    expect(labelsService.versions).not.toHaveBeenCalled();
  });

  describe("previous draft with unpublished changes", () => {
    const withDraft = { ...publishedTemplate, draftVersionNumber: 2, draftSize: { widthMm: 80, heightMm: 40 } };
    const d2: LabelVersion = { id: "d2", versionNumber: 2, isPublished: false, definitionJson: doc(80, 40, [rect("11111111-1111-4111-8111-111111111111", 10)]), rowVersion: 32, widthMm: 80, heightMm: 40 };
    it("identifies it and recovers it without loss; Save publishes it with the draft token", async () => {
      render2({ kind: "template", template: withDraft, versions: [d2, p1] });
      expect(screen.getByText(/Borrador v2 con cambios sin publicar respecto de la vigente v1/)).toBeTruthy();
      expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("60");
      fireEvent.click(screen.getByRole("button", { name: "Recuperar borrador v2" }));
      await waitFor(() => expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).value).toBe("80"));
      expect(screen.getByText(/Borrador v2 recuperado en el diseñador/)).toBeTruthy();
      await clickSave();
      await waitFor(() => expect(labelsService.saveTemplate).toHaveBeenCalledTimes(1));
      expect(vi.mocked(labelsService.saveTemplate).mock.calls[0][1]).toMatchObject({ rowVersion: 30, draftId: "d2", draftRowVersion: 32 });
      expect(JSON.parse(vi.mocked(labelsService.saveTemplate).mock.calls[0][1].definitionJson).widthMm).toBe(80);
      expect(message.confirm).not.toHaveBeenCalled();
    });
    it("replaces it only after confirmation when it was not recovered", async () => {
      vi.mocked(message.confirm).mockResolvedValueOnce(false);
      render2({ kind: "template", template: withDraft, versions: [d2, p1] });
      fireEvent.change(screen.getAllByLabelText("Ancho (mm)")[0], { target: { value: "70" } });
      await clickSave();
      await waitFor(() => expect(message.confirm).toHaveBeenCalledTimes(1));
      expect(labelsService.saveTemplate).not.toHaveBeenCalled();
      await clickSave();
      await waitFor(() => expect(labelsService.saveTemplate).toHaveBeenCalledTimes(1));
      expect(vi.mocked(labelsService.saveTemplate).mock.calls[0][1]).toMatchObject({ draftId: "d2", draftRowVersion: 32 });
    });
  });

  it("consults a stored version read-only and offers it as the base of a new template", async () => {
    const useAsBase = render2({ kind: "version", template: publishedTemplate, version: p1 });
    expect(screen.getByText("Versión v1 · solo lectura")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect((screen.getAllByLabelText("Ancho (mm)")[0] as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByLabelText("Nombre") as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Añadir Texto" }) as HTMLButtonElement).disabled).toBe(true);
    // The test configuration stays available for consultation.
    expect((screen.getByRole("combobox", { name: "Resolución de la impresora" }) as HTMLSelectElement).disabled).toBe(false);
    fireEvent.click(screen.getByRole("button", { name: "Usar como base" }));
    expect(useAsBase).toHaveBeenCalledWith(p1.definitionJson);
    expect(writes()).toEqual([0, 0, 0]);
  });
  it("keeps an inactive template read-only: Save never changes its active state", () => {
    render2({ kind: "template", template: { ...publishedTemplate, isActive: false }, versions: [p1] });
    expect(screen.getByText(/Plantilla inactiva: solo lectura/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
  });
  it("reopens a small label without presenting the sample incompatibility as a template error", async () => {
    const barcode = { id: "22222222-2222-4222-8222-222222222222", type: "Barcode", field: "barcode.value", xMm: 1, yMm: 1, widthMm: 30, heightMm: 20, showText: true };
    const small: LabelVersion = { ...p1, definitionJson: doc(32, 25, [barcode]), widthMm: 32, heightMm: 25 };
    render2({ kind: "template", template: { ...publishedTemplate, publishedSize: { widthMm: 32, heightMm: 25 } }, versions: [small] });
    expect(await screen.findByText(/Con el ejemplo de prueba actual no se pueden componer: Código de barras 1\./)).toBeTruthy();
    expect(screen.getByText("Con el ejemplo")).toBeTruthy();
    expect(screen.queryByText("Revisar")).toBeNull();
    expect(screen.queryByText(/Hay campos por corregir/)).toBeNull();
    expect(screen.getByText("Sin cambios para guardar.")).toBeTruthy();
  });
});
