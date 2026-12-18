import type { SampleBarcodeType } from "../api/labelsService";
import { z } from "zod";

const number = z.number({ invalid_type_error: "Use una medida entre 0 y 500 mm, con hasta dos decimales." }).finite().min(0, "Use una medida no negativa.").max(500, "Use como máximo 500 mm.");
const mm = number.refine(v => /^\d+(\.\d{1,2})?$/.test(String(v)), "Use hasta dos decimales de milímetro.");
const positive = mm.refine(v => v > 0, "Ingrese una medida mayor que cero.");
/** Exact integer hundredths; null when the measure itself is already invalid, so it is never rounded into range. */
const hundredths = (v: number) => mm.safeParse(v).success ? Math.round(v * 100) : null;
const exceeds = (start: number, size: number, limit: number) => {
  const [a, b, max] = [start, size, limit].map(hundredths);
  return a !== null && b !== null && max !== null && a + b > max;
};
/** Physical millimetres for display: decimal point (data-standards), exact value, never rounded. */
export const formatMm = (v: number) => String(v);
const fmt = formatMm;
const box = { id: z.string().uuid().refine(v => v !== "00000000-0000-0000-0000-000000000000"), xMm: mm, yMm: mm, widthMm: positive, heightMm: positive };
export const textFields = ["product.name", "product.sku", "product.brand", "presentation.name", "presentation.baseQuantity", "price.final"] as const;
const text = z.object({ ...box, type: z.literal("Text"), text: z.string().max(500, "Use hasta 500 caracteres.").optional(), field: z.enum(textFields).optional(), fontFamily: z.string().min(1, "Seleccione una familia tipográfica."), fontSizePt: z.number({ invalid_type_error: "Ingrese el tamaño de letra en puntos, por ejemplo 8 o 10,5." }).finite().positive("Ingrese un tamaño mayor que cero.").max(500, "Use como máximo 500 pt."), alignment: z.enum(["Left", "Center", "Right"]), bold: z.boolean(), overflow: z.enum(["Reject", "Wrap", "Truncate"]) }).strict();
export const labelElementSchema = z.discriminatedUnion("type", [text,
  z.object({ ...box, type: z.literal("Barcode"), field: z.literal("barcode.value"), showText: z.boolean() }).strict(),
  z.object({ ...box, type: z.literal("Logo") }).strict(),
  z.object({ ...box, type: z.literal("Line"), strokeMm: positive, orientation: z.enum(["Horizontal", "Vertical"]) }).strict(),
  z.object({ ...box, type: z.literal("Rectangle"), strokeMm: positive }).strict(),
]);
// Mirrors the server schema V1; every issue names the element field the user must correct.
export const labelDefinitionSchema = z.object({ schemaVersion: z.literal(1), widthMm: mm.refine(v => v >= 10, "Use al menos 10 mm."), heightMm: mm.refine(v => v >= 10, "Use al menos 10 mm."), elements: z.array(labelElementSchema).max(50, "Use como máximo 50 elementos.") }).strict().superRefine((doc, ctx) => {
  const ids = new Set<string>();
  doc.elements.forEach((element, i) => {
    const issue = (field: string | null, message: string) => ctx.addIssue({ code: "custom", path: field ? ["elements", i, field] : ["elements", i], message });
    if (ids.has(element.id)) issue(null, "Identificador repetido: elimine el elemento y vuelva a añadirlo.");
    ids.add(element.id);
    if (exceeds(element.xMm, element.widthMm, doc.widthMm))
      issue("widthMm", `X + ancho = ${fmt((Math.round(element.xMm * 100) + Math.round(element.widthMm * 100)) / 100)} mm supera el ancho de la etiqueta (${fmt(doc.widthMm)} mm). Reduzca X o el ancho.`);
    if (exceeds(element.yMm, element.heightMm, doc.heightMm))
      issue("heightMm", `Y + alto = ${fmt((Math.round(element.yMm * 100) + Math.round(element.heightMm * 100)) / 100)} mm supera el alto de la etiqueta (${fmt(doc.heightMm)} mm). Reduzca Y o el alto.`);
    if (element.type === "Text") {
      if ((element.text !== undefined) === (element.field !== undefined)) issue("text", "Elija un campo dinámico o un texto fijo, no ambos.");
      if (element.text !== undefined && (!element.text.trim() || element.text.includes("\0"))) issue("text", "Ingrese el texto que se imprimirá.");
      if (element.fontFamily.includes("\0")) issue("fontFamily", "Seleccione una familia tipográfica del catálogo.");
      if (element.field === "price.final" && element.overflow !== "Reject") issue("overflow", "El precio nunca se divide ni se corta: elija «Detener y avisar».");
    }
    if ((element.type === "Line" || element.type === "Rectangle") && element.strokeMm > Math.min(element.widthMm, element.heightMm))
      issue("strokeMm", "El grosor no puede superar el ancho ni el alto del elemento.");
  });
});
export type LabelDefinition = z.infer<typeof labelDefinitionSchema>;
/**
 * Sample values of the designer representation: the same fictitious constants the server uses for the PDF
 * preview (LabelDesignerSamples), shown as plain text only. Price text follows the composer: symbol + amount.
 */
export const designerSample: Record<(typeof textFields)[number], string> = {
  "product.name": "Producto de muestra", "product.sku": "SKU-MUESTRA", "product.brand": "Marca de muestra",
  "presentation.name": "Unidad", "presentation.baseQuantity": "1", "price.final": "$12.50",
};
/** Fictitious barcode of each designer sample type: the server constants of LabelDesignerSamples. */
export const designerBarcodeSample: Record<SampleBarcodeType, string> = { EAN13: "5901234123457", EAN8: "96385074", Code128: "SKU-MUESTRA" };
export type LabelElement = z.infer<typeof labelElementSchema>;
export type LabelElementType = LabelElement["type"];
export const labelElementTypes: LabelElementType[] = ["Text", "Barcode", "Logo", "Line", "Rectangle"];
export function newLabelElement(type: LabelElementType, fontFamily: string): LabelElement {
  const common = { id: crypto.randomUUID(), xMm: 0, yMm: 0, widthMm: 10, heightMm: 10 };
  switch (type) {
    case "Text": return { ...common, type, field: "product.name", fontFamily, fontSizePt: 8, alignment: "Left", bold: false, overflow: "Wrap" };
    case "Barcode": return { ...common, type, field: "barcode.value", showText: true };
    case "Logo": return { ...common, type };
    case "Line": return { ...common, type, strokeMm: 0.2, orientation: "Horizontal" };
    case "Rectangle": return { ...common, type, strokeMm: 0.2 };
  }
}

/**
 * Desired and minimum initial box per type (mm). Rectangle frames the whole label (decorative overlap is allowed).
 * Barcode has no static size: it is placed with the minimum box computed by the server for the current sample.
 */
const initialBox: Record<Exclude<LabelElementType, "Rectangle" | "Barcode">, { width: number; height: number; minWidth: number; minHeight: number }> = {
  Text: { width: 500, height: 6, minWidth: 5, minHeight: 3 },
  Logo: { width: 15, height: 10, minWidth: 5, minHeight: 5 },
  Line: { width: 500, height: 1, minWidth: 5, minHeight: 0.2 },
};
/** `barcode`: no free box of the server minimum for a new barcode (minWidth × minHeight). */
export type PlacementFailure = { reason: "invalidLabel" } | { reason: "tooNarrow" | "noSpace" | "barcode"; minWidth: number; minHeight: number };
const valid = (v: unknown): v is number => typeof v === "number" && mm.safeParse(v).success;
const floor2 = (v: number) => Math.floor(Math.round(v * 1000) / 10) / 100;
const ceil2 = (v: number) => Math.ceil(Math.round(v * 1000) / 10) / 100;
/**
 * New element with a valid initial geometry: stacked below the lowest valid element, inside the label.
 * Without compatible space it reports why, so the user can enlarge the label or free space.
 */
/** Label width and height the server accepts (schema V1: at least 10 mm, two decimals). */
export const isValidLabelSize = (doc: { widthMm: unknown; heightMm: unknown }) => valid(doc.widthMm) && valid(doc.heightMm) && doc.widthMm >= 10 && doc.heightMm >= 10;
export function placeLabelElement(doc: { widthMm: unknown; heightMm: unknown; elements: Partial<LabelElement>[] }, type: LabelElementType, fontFamily: string, barcodeMinimum?: { widthMm: number; heightMm: number }): { element: LabelElement } | PlacementFailure {
  const { widthMm: width, heightMm: height } = doc;
  if (!isValidLabelSize(doc) || !valid(width) || !valid(height)) return { reason: "invalidLabel" };
  const element = newLabelElement(type, fontFamily);
  if (type === "Rectangle") return { element: { ...element, widthMm: width, heightMm: height } };
  if (type === "Barcode" && !barcodeMinimum) throw new Error("Barcode placement requires the server minimum.");
  const size = type === "Barcode" ? { width: barcodeMinimum!.widthMm, height: barcodeMinimum!.heightMm, minWidth: barcodeMinimum!.widthMm, minHeight: barcodeMinimum!.heightMm } : initialBox[type];
  if (width < size.minWidth) return { reason: "tooNarrow", minWidth: size.minWidth, minHeight: size.minHeight };
  const top = doc.elements.reduce((max, e) => e.type !== "Rectangle" && valid(e.yMm) && valid(e.heightMm) ? Math.max(max, e.yMm + e.heightMm) : max, 0);
  const y = ceil2(top);
  const free = floor2(height - y);
  if (free < size.minHeight) return { reason: "noSpace", minWidth: size.minWidth, minHeight: size.minHeight };
  const w = floor2(Math.min(size.width, width));
  const h = floor2(Math.min(size.height, free));
  const x = floor2((width - w) / 2);
  return { element: { ...element, xMm: x, yMm: y, widthMm: w, heightMm: h } };
}

/** Client check before publishing: the server also rejects empty or invalid drafts. */
export function draftPublishProblem(definitionJson: string): "empty" | "invalid" | null {
  let parsed: unknown;
  try { parsed = JSON.parse(definitionJson); } catch { return "invalid"; }
  const result = labelDefinitionSchema.safeParse(parsed);
  if (!result.success) return "invalid";
  return result.data.elements.length ? null : "empty";
}
export const physicalInput = { setValueAs: (value: string | number) => typeof value === "number" ? value : /^\d+(?:[.,]\d{1,2})?$/.test(value) ? Number(value.replace(",", ".")) : NaN };
export const pointInput = { setValueAs: (value: string | number) => typeof value === "number" ? value : /^\d+(?:[.,]\d+)?$/.test(value) ? Number(value.replace(",", ".")) : NaN };
