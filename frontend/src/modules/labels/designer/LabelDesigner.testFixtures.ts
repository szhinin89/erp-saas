import { fireEvent, screen, waitFor } from "@testing-library/react";
import { expect, vi } from "vitest";
import { AxiosError } from "axios";
import { labelsService, type DesignerBarcodeSample, type LabelBarcodeCheck, type LabelVersion } from "../api/labelsService";

/** Shared doubles of the designer tests: a draft-only template, the designer/barcode-check double and UI helpers. */
export const definition = { schemaVersion: 1, widthMm: 100, heightMm: 100, elements: [] };
export const template = { id: "t", name: "Prueba", isActive: true, currentPublishedVersionId: null, draftVersionNumber: 1, rowVersion: 10, publishedSize: null, draftSize: { widthMm: 100, heightMm: 100 } };
export const version: LabelVersion = { id: "v", versionNumber: 1, isPublished: false, definitionJson: JSON.stringify(definition), rowVersion: 11, widthMm: 100, heightMm: 100 };
/** Test double of POST designer/barcode-check: fixed server minimums; the real geometry is verified by backend tests. */
const minimums: Record<number, { withText: [number, number]; withoutText: [number, number] }> = { 203: { withText: [42.42, 29.39], withoutText: [42.42, 26] }, 300: { withText: [38.27, 26.85], withoutText: [38.27, 23.46] } };
/** Code 128 minimums of the double, by sample value and DPI (values from the real-engine evidence). */
const code128: Record<string, Record<number, [number, number, number]>> = {
  "1234": { 203: [19.27, 8.76, 5], 300: [19.56, 8.76, 5] }, "123456": { 203: [22.03, 8.76, 5], 300: [22.36, 8.76, 5] },
  "12345678": { 203: [24.78, 8.76, 5], 300: [25.15, 8.76, 5] }, "SKU-MUESTRA": { 203: [44.05, 9.61, 5.86], 300: [44.71, 9.7, 5.95] },
  "SKU-MUESTRA-2026": { 203: [55.06, 11.27, 7.51], 300: [55.88, 11.38, 7.62] },
};
const invalidSample = () => new AxiosError("422", undefined, undefined, undefined, { status: 422, data: { message: "Código de ejemplo no válido: el código de barras contiene caracteres que Code 128 no admite." } } as never);
export function serverCheck(json: string, dpi: number, sample: DesignerBarcodeSample): LabelBarcodeCheck {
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
export const typeName: Record<string, string> = { Text: "Texto", Barcode: "Código de barras", Logo: "Logotipo", Line: "Línea", Rectangle: "Rectángulo" };
export async function add(type: string) {
  const button = () => screen.getByRole("button", { name: `Añadir ${typeName[type]}` }) as HTMLButtonElement;
  await waitFor(() => expect(button().disabled).toBe(false));
  fireEvent.click(button());
  // A barcode is placed after the server returns its minimum: wait until the tools are enabled again.
  await waitFor(() => expect(button().disabled).toBe(false));
}
/** Save is enabled once live validation settles (it is disabled while there are errors or no changes). */
export async function clickSave() {
  const button = () => screen.getByRole("button", { name: "Guardar" }) as HTMLButtonElement;
  await waitFor(() => expect(button().disabled).toBe(false));
  fireEvent.click(button());
}
/** Server doubles used by the designer: fonts, preview, verification, Save and the versions read after saving. */
export function stubDesignerServices() {
  URL.createObjectURL = vi.fn(() => "blob:sample"); URL.revokeObjectURL = vi.fn();
  vi.spyOn(labelsService, "fonts").mockResolvedValue(["Arial"]);
  vi.spyOn(labelsService, "preview").mockResolvedValue({ blob: new Blob(["PDF"], { type: "application/pdf" }), notices: [] });
  vi.spyOn(labelsService, "barcodeCheck").mockImplementation(async (json, dpi, sample) => serverCheck(json, dpi, sample));
  vi.spyOn(labelsService, "saveTemplate").mockResolvedValue({ ...template, rowVersion: 20, currentPublishedVersionId: "v", draftVersionNumber: null });
  vi.spyOn(labelsService, "changeTemplate");
  // After saving, the server returns the published version with the saved definition.
  vi.spyOn(labelsService, "versions").mockImplementation(async () => {
    const last = vi.mocked(labelsService.saveTemplate).mock.calls.at(-1);
    return last ? [{ ...version, isPublished: true, rowVersion: 21, definitionJson: last[1].definitionJson }] : [version];
  });
}
