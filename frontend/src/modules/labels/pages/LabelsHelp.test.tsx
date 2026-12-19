// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ReactElement } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import es from "../../../i18n/locales/es.json";
import en from "../../../i18n/locales/en.json";
import { HELP_KEYS, resolveHelp } from "../../../help";
import { useAuthStore } from "../../../store/authStore";
import { useSessionStore } from "../../../store/sessionStore";
import { labelPrintingService, labelsService, type LabelTemplate } from "../api/labelsService";
import { LabelPrintPage } from "./LabelPrintPage";
import { LabelsSettingsPage } from "./LabelsSettingsPage";

// LABELS-UI-01 — general help (DS-HELP-01) of every tab, the designer, the modals and the print page.
const template: LabelTemplate = { id: "t1", name: "Plantilla uno", isActive: true, currentPublishedVersionId: "v1", draftVersionNumber: null, rowVersion: 10, publishedSize: { widthMm: 50, heightMm: 30 }, draftSize: null };
const definitionJson = JSON.stringify({ schemaVersion: 1, widthMm: 50, heightMm: 30, elements: [{ id: "6f9b0c1e-1d2a-4c3b-9e8f-7a6b5c4d3e2f", type: "Logo", xMm: 0, yMm: 0, widthMm: 10, heightMm: 10 }] });
const paper = { id: "p1", name: "A4", isActive: true, rowVersion: 20, definition: { name: "A4", isRoll: false, widthMm: 210, heightMm: 297, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 } };
const mount = (page: ReactElement) => render(<MemoryRouter><I18nProvider>{page}</I18nProvider></MemoryRouter>);
const texts = es as Record<string, string>;
const general = (root: ParentNode) => [...root.querySelectorAll<HTMLElement>(".zh-help-icon--general")];
/** Exactly one general help in the region, with the expected entry and its localized content. */
async function expectHelp(root: () => ParentNode, entry: string) {
  await waitFor(() => expect(general(root()).map(v => v.getAttribute("aria-label"))).toEqual([texts[`help.labels.${entry}.title`]]));
  fireEvent.click(general(root())[0]);
  const popover = document.querySelector(".zh-help-popover")!;
  expect(popover.textContent).toContain(texts[`help.labels.${entry}.short`]);
  expect(popover.textContent).toContain(texts[`help.labels.${entry}.long`]);
  fireEvent.keyDown(window, { key: "Escape" });
  expect(document.querySelector(".zh-help-popover")).toBeNull();
}
const heading = () => document.querySelector(".zh-screen-heading")!;
const dialog = () => screen.getByRole("dialog");

beforeEach(() => {
  localStorage.clear();
  useAuthStore.setState({ user: null, isAuthenticated: false, companySessionVersion: 1 });
  useSessionStore.setState({ isLoaded: true, authorization: { roles: [], permissions: ["labels.manage", "labels.generate"] } });
  vi.spyOn(labelsService, "templates").mockResolvedValue([template]);
  vi.spyOn(labelsService, "versions").mockResolvedValue([{ id: "v1", versionNumber: 1, isPublished: true, definitionJson, rowVersion: 11, widthMm: 50, heightMm: 30 }]);
  vi.spyOn(labelsService, "papers").mockResolvedValue([paper]);
  vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
  vi.spyOn(labelsService, "getDefault").mockResolvedValue({ context: "Central", templateId: "t1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 30, isValid: true });
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });

describe("Labels general help", () => {
  it("follows the active tab and opens the form help inside each modal", async () => {
    mount(<LabelsSettingsPage />);
    await expectHelp(heading, "templatesOverview");
    fireEvent.click(await screen.findByRole("button", { name: "Historial de versiones" }));
    await screen.findByRole("dialog");
    await expectHelp(dialog, "templatesHistory");
    fireEvent.click(within(dialog()).getAllByRole("button", { name: "Cerrar" })[0]);

    fireEvent.click(screen.getByRole("tab", { name: "Formatos de papel" }));
    await expectHelp(heading, "papersOverview");
    const edit = await screen.findByRole("button", { name: "Editar formato" });
    expect(edit.textContent).toContain("Editar");
    fireEvent.click(edit);
    await expectHelp(dialog, "paperForm");
    // Field and section helps stay next to the groups they explain.
    expect(within(dialog()).getByRole("button", { name: "Márgenes" })).toBeTruthy();
    fireEvent.click(within(dialog()).getAllByRole("button", { name: "Cancelar" })[0]);

    fireEvent.click(screen.getByRole("tab", { name: "Configuración predeterminada" }));
    await expectHelp(heading, "defaultsOverview");
    fireEvent.click(await screen.findByRole("button", { name: "Configurar Central" }));
    await expectHelp(dialog, "defaultForm");
    expect(within(dialog()).getByRole("button", { name: "Perfil de impresión y resolución" })).toBeTruthy();
  });

  it("offers the designer help next to its own header, keeping the block reason of Save", async () => {
    mount(<LabelsSettingsPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Ver" }));
    await screen.findByRole("form", { name: "Diseñador de etiquetas" });
    await expectHelp(() => document.querySelector(".lbl-designer__header")!, "designOverview");
    expect(screen.getByText("Sin cambios para guardar.")).toBeTruthy();
  });

  it("offers the print page help without altering its four steps", async () => {
    vi.spyOn(labelPrintingService, "templates").mockResolvedValue([]);
    vi.spyOn(labelPrintingService, "papers").mockResolvedValue([]);
    vi.spyOn(labelPrintingService, "contextDefault").mockResolvedValue({ context: "Central", templateId: "t1", templateVersionId: "v1", paperFormatId: "p1", profileName: "Perfil", dpi: 203, rowVersion: 1, isValid: true } as never);
    mount(<LabelPrintPage />);
    await expectHelp(heading, "printOverview");
    for (const n of [1, 2, 3, 4]) expect(await screen.findByRole("heading", { name: new RegExp(`^${n}\\. `) })).toBeTruthy();
  });

  it("keeps every Labels entry registered with the same Spanish text and an English translation", () => {
    for (const key of Object.values(HELP_KEYS).filter(v => v.startsWith("labels."))) {
      const entry = resolveHelp(key)!;
      for (const part of ["title", "short", "long"] as const) {
        expect(texts[`${entry.i18nPrefix}.${part}`], `${key}.${part}`).toBe(entry[part]);
        expect((en as Record<string, string>)[`${entry.i18nPrefix}.${part}`], `${key}.${part} en`).toBeTruthy();
      }
    }
  });
});
