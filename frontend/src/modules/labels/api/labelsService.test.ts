import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiGet, apiPost, apiPut } from "../../lib/apiEnvelope";
import { api } from "../../lib/api";
import { initialLabelDefinition, labelsService } from "./labelsService";

vi.mock("../../lib/apiEnvelope", () => ({ apiGet: vi.fn(), apiPost: vi.fn(), apiPut: vi.fn() }));
vi.mock("../../lib/api", () => ({ api: { post: vi.fn() } }));
beforeEach(() => vi.clearAllMocks());
describe("Labels administrative HTTP contracts", () => {
  it("saves an existing template in one request with its token and, if present, the previous draft token", async () => {
    const save = { rowVersion: 10, name: "Góndola", definitionJson: initialLabelDefinition, draftId: "d", draftRowVersion: 11 };
    await labelsService.saveTemplate("t", save);
    expect(apiPut).toHaveBeenCalledTimes(1);
    expect(apiPut).toHaveBeenCalledWith("/api/v1/labels/templates/t", save);
    expect(apiPost).not.toHaveBeenCalled();
  });
  it("uses the official binary client and separate preview metadata without base64", async () => {
    const blob = new Blob(["PDF"], { type: "application/pdf" });
    const notices = [{ code: "MissingLogo", elementId: "e", selectionId: null }];
    vi.mocked(api.post).mockResolvedValueOnce({ data: blob, headers: { "x-label-notices": JSON.stringify(notices) } });
    const signal = new AbortController().signal;
    await expect(labelsService.preview(initialLabelDefinition, 300, { type: "EAN8", value: null }, signal)).resolves.toEqual({ blob, notices });
    expect(api.post).toHaveBeenCalledWith("/api/v1/labels/designer/preview", { definitionJson: initialLabelDefinition, dpi: 300, sampleBarcodeType: "EAN8" }, { responseType: "blob", signal });
    await labelsService.barcodeCheck(initialLabelDefinition, 203, { type: "Code128", value: "1234" }, signal);
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/designer/barcode-check", { definitionJson: initialLabelDefinition, dpi: 203, sampleBarcodeType: "Code128", sampleBarcodeValue: "1234" }, { signal });
    await labelsService.fonts(signal);
    expect(apiGet).toHaveBeenCalledWith("/api/v1/labels/fonts", { signal });
  });
  it("paginates both catalogs and propagates cancellation", async () => {
    const signal = new AbortController().signal;
    await labelsService.templates(20, 20, signal);
    await labelsService.papers(40, 20, signal);
    expect(apiGet).toHaveBeenNthCalledWith(1, "/api/v1/labels/templates", { params: { skip: 20, take: 20 }, signal });
    expect(apiGet).toHaveBeenNthCalledWith(2, "/api/v1/labels/paper-formats", { params: { skip: 40, take: 20 }, signal });
  });
  it("creates a new template with the designer definition in one request; the starting point has no fabricated content", async () => {
    const definition = JSON.stringify({ schemaVersion: 1, widthMm: 50, heightMm: 30, elements: [{ id: "e", type: "Rectangle" }] });
    await labelsService.createTemplate("Nombre", definition);
    expect(JSON.parse(initialLabelDefinition)).toEqual({ schemaVersion: 1, widthMm: 10, heightMm: 10, elements: [] });
    expect(apiPost).toHaveBeenCalledTimes(1);
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/templates", { name: "Nombre", definitionJson: definition });
  });
  it.each(["Activate", "Deactivate"] as const)("changes only the active state with the template token for %s", async action => {
    await labelsService.changeTemplate("template", { action, rowVersion: 45 });
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/templates/template/changes", { action, rowVersion: 45 });
  });
  it("preserves paper and default tokens including null for an initial default", async () => {
    const definition = { name: "A4", isRoll: false, widthMm: 210, heightMm: 297, leftMm: 0, topMm: 0, rightMm: 0, bottomMm: 0, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0 };
    await labelsService.createPaper(definition);
    await labelsService.updatePaper("paper", 92, definition);
    await labelsService.setPaperActive("paper", 93, false);
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/paper-formats", definition);
    expect(apiPut).toHaveBeenCalledWith("/api/v1/labels/paper-formats/paper", { rowVersion: 92, definition });
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/paper-formats/paper/active", { rowVersion: 93, active: false });
    const assignment = { templateId: "template", paperFormatId: "paper", profileName: "Perfil", dpi: 300, rowVersion: null };
    await labelsService.setDefault("Inventory", assignment);
    await labelsService.setDefault("Purchases", { ...assignment, rowVersion: 99 });
    expect(apiPut).toHaveBeenCalledWith("/api/v1/labels/defaults/Inventory", assignment);
    expect(apiPut).toHaveBeenCalledWith("/api/v1/labels/defaults/Purchases", { ...assignment, rowVersion: 99 });
    await labelsService.clearDefault("Central", 41);
    expect(apiPost).toHaveBeenCalledWith("/api/v1/labels/defaults/Central/clear", { rowVersion: 41 });
  });
  it("propagates HTTP errors without mutation retries", async () => {
    const conflict = new Error("409");
    vi.mocked(apiPost).mockRejectedValueOnce(conflict);
    await expect(labelsService.changeTemplate("template", { action: "Activate", rowVersion: 5 })).rejects.toBe(conflict);
    expect(apiPost).toHaveBeenCalledTimes(1);
  });
});
