import { z } from "zod";

const number = z.number({ invalid_type_error: "Use una medida entre 0 y 500 mm, con hasta dos decimales." }).finite().min(0, "Use una medida no negativa.").max(500, "Use como máximo 500 mm.");
const mm = number.refine(v => /^\d+(\.\d{1,2})?$/.test(String(v)), "Use hasta dos decimales de milímetro.");
const positive = mm.refine(v => v > 0, "Ingrese una medida positiva.");
/** Exact integer hundredths; null when the measure itself is already invalid, so it is never rounded into range. */
const hundredths = (v: number) => mm.safeParse(v).success ? Math.round(v * 100) : null;
const exceeds = (start: number, size: number, limit: number) => {
  const [a, b, max] = [start, size, limit].map(hundredths);
  return a !== null && b !== null && max !== null && a + b > max;
};
const box = { id: z.string().uuid().refine(v => v !== "00000000-0000-0000-0000-000000000000"), xMm: mm, yMm: mm, widthMm: positive, heightMm: positive };
export const textFields = ["product.name", "product.sku", "product.brand", "presentation.name", "presentation.baseQuantity", "price.final"] as const;
const text = z.object({ ...box, type: z.literal("Text"), text: z.string().max(500, "Use hasta 500 caracteres.").optional(), field: z.enum(textFields).optional(), fontFamily: z.string().min(1, "Seleccione una familia tipográfica."), fontSizePt: z.number({ invalid_type_error: "Ingrese un tamaño de letra positivo en puntos." }).finite().positive("Ingrese un tamaño positivo.").max(500, "Use como máximo 500 pt."), alignment: z.enum(["Left", "Center", "Right"]), bold: z.boolean(), overflow: z.enum(["Reject", "Wrap", "Truncate"]) }).strict();
export const labelElementSchema = z.discriminatedUnion("type", [text,
  z.object({ ...box, type: z.literal("Barcode"), field: z.literal("barcode.value"), showText: z.boolean() }).strict(),
  z.object({ ...box, type: z.literal("Logo") }).strict(),
  z.object({ ...box, type: z.literal("Line"), strokeMm: positive, orientation: z.enum(["Horizontal", "Vertical"]) }).strict(),
  z.object({ ...box, type: z.literal("Rectangle"), strokeMm: positive }).strict(),
]);
export const labelDefinitionSchema = z.object({ schemaVersion: z.literal(1), widthMm: mm.refine(v => v >= 10, "Use al menos 10 mm."), heightMm: mm.refine(v => v >= 10, "Use al menos 10 mm."), elements: z.array(labelElementSchema).max(50) }).strict().superRefine((doc, ctx) => {
  const ids = new Set<string>();
  doc.elements.forEach((element, i) => {
    const issue = (message: string) => ctx.addIssue({ code: "custom", path: ["elements", i], message });
    if (ids.has(element.id)) issue("Identificador repetido.");
    ids.add(element.id);
    if (exceeds(element.xMm, element.widthMm, doc.widthMm) || exceeds(element.yMm, element.heightMm, doc.heightMm)) issue("El elemento está fuera de la etiqueta.");
    if (element.type === "Text") {
      if ((element.text !== undefined) === (element.field !== undefined)) issue("Indique texto o campo, no ambos.");
      if (element.text !== undefined && (!element.text.trim() || element.text.includes("\0"))) issue("Ingrese un texto válido.");
      if (element.fontFamily.includes("\0")) issue("Fuente inválida.");
      if (element.field === "price.final" && element.overflow !== "Reject") issue("El precio exige Reject.");
    }
    if ((element.type === "Line" || element.type === "Rectangle") && element.strokeMm > Math.min(element.widthMm, element.heightMm)) issue("El grosor excede la caja.");
  });
});
export type LabelDefinition = z.infer<typeof labelDefinitionSchema>;
export type LabelElement = z.infer<typeof labelElementSchema>;
export function newLabelElement(type: LabelElement["type"], fontFamily: string): LabelElement {
  const common = { id: crypto.randomUUID(), xMm: 0, yMm: 0, widthMm: 10, heightMm: 10 };
  switch (type) {
    case "Text": return { ...common, type, field: "product.name", fontFamily, fontSizePt: 8, alignment: "Left", bold: false, overflow: "Wrap" };
    case "Barcode": return { ...common, type, field: "barcode.value", showText: true };
    case "Logo": return { ...common, type };
    case "Line": return { ...common, type, strokeMm: 0.2, orientation: "Horizontal" };
    case "Rectangle": return { ...common, type, strokeMm: 0.2 };
  }
}
export const physicalInput = { setValueAs: (value: string | number) => typeof value === "number" ? value : /^\d+(?:[.,]\d{1,2})?$/.test(value) ? Number(value.replace(",", ".")) : NaN };
export const pointInput = { setValueAs: (value: string | number) => typeof value === "number" ? value : /^\d+(?:[.,]\d+)?$/.test(value) ? Number(value.replace(",", ".")) : NaN };
