import { z } from "zod";
import type { LabelSize, PaperDefinition } from "../api/labelsService";

export const labelNameSchema = z.object({ name: z.string().trim().min(1, "Ingrese un nombre.").max(150, "Use hasta 150 caracteres.") });
// Physical millimeters follow LabelGeometry, independently of commercial precision.
// Preserve input and reject excess scale; never round physical dimensions.
const measure = z.string().regex(/^\d+(?:[.,]\d{1,2})?$/, "Use milímetros con hasta dos decimales.")
  .refine(v => Number(v.replace(",", ".")) <= 500, "Use un valor de hasta 500 mm.");
/** Smallest label the server accepts per axis (LabelGeometry.MinLabelAxisMm): every cell must hold it. */
export const PAPER_MIN_CELL_MM = 10;
/** Exact hundredths of a valid measure (never rounded into range). */
export const paperHundredths = (v: string) => Math.round(Number(v.replace(",", ".")) * 100);
const paperFields = z.object({
  name: labelNameSchema.shape.name, isRoll: z.boolean(),
  widthMm: measure.refine(v => Number(v.replace(",", ".")) > 0, "Ingrese un ancho mayor que cero."),
  heightMm: measure.refine(v => Number(v.replace(",", ".")) > 0, "Ingrese un alto mayor que cero."),
  leftMm: measure, topMm: measure, rightMm: measure, bottomMm: measure,
  columns: z.coerce.number().int("Ingrese columnas enteras.").min(1, "Ingrese al menos una columna."),
  rows: z.coerce.number().int("Ingrese filas enteras.").min(1, "Ingrese al menos una fila."),
  gapXMm: measure, gapYMm: measure,
});
/** Labels that fit along one axis with cells of the minimum size: (size − margins + gap) / (cell + gap). */
export function paperCapacity(size: number, before: number, after: number, gap: number) {
  const cell = PAPER_MIN_CELL_MM * 100;
  return Math.max(0, Math.floor((size - before - after + gap) / (cell + gap)));
}
/**
 * Largest label that fits each cell along one axis, in exact hundredths: (size − margins − (count − 1) × gap) / count,
 * truncated (never rounded up, so the physical limit is never exceeded). Null when no positive size remains.
 */
export function paperMaxLabel(size: number, before: number, after: number, gap: number, count: number) {
  const value = Math.floor((size - before - after - (count - 1) * gap) / count);
  return value > 0 ? value / 100 : null;
}
const hundredthsOf = (mm: number) => Math.round(mm * 100);
/** Largest label a format admits per axis (null = no space left). A roll is one cell without separations. */
export type LabelSpace = { widthMm: number | null; heightMm: number | null };
export function paperLabelSpace(d: PaperDefinition): LabelSpace {
  return {
    widthMm: paperMaxLabel(hundredthsOf(d.widthMm), hundredthsOf(d.leftMm), hundredthsOf(d.rightMm), d.isRoll ? 0 : hundredthsOf(d.gapXMm), d.isRoll ? 1 : d.columns),
    heightMm: paperMaxLabel(hundredthsOf(d.heightMm), hundredthsOf(d.topMm), hundredthsOf(d.bottomMm), d.isRoll ? 0 : hundredthsOf(d.gapYMm), d.isRoll ? 1 : d.rows),
  };
}
/**
 * Dimensional compatibility only (LabelGeometry.ValidateFit, exact hundredths): the label fits when it does not exceed the
 * space of each axis. Content, resolution and physical printing are verified by the designer and the generation.
 */
export type LabelFit = { compatible: boolean; excessWidthMm: number; excessHeightMm: number };
export function labelFit(label: LabelSize, space: LabelSpace): LabelFit {
  const excess = (size: number, max: number | null) => Math.max(0, hundredthsOf(size) - (max === null ? 0 : hundredthsOf(max))) / 100;
  const excessWidthMm = excess(label.widthMm, space.widthMm), excessHeightMm = excess(label.heightMm, space.heightMm);
  return { compatible: excessWidthMm === 0 && excessHeightMm === 0, excessWidthMm, excessHeightMm };
}
/** Paper definition of form values, or null while any measure or count is still invalid. */
export function paperFromForm(v: PaperFormValues): PaperDefinition | null {
  const measureKeys = ["widthMm", "heightMm", "leftMm", "topMm", "rightMm", "bottomMm", "gapXMm", "gapYMm"] as const;
  if (!measureKeys.every(k => /^\d+(?:[.,]\d{1,2})?$/.test(v[k] ?? ""))) return null;
  const columns = Number(v.columns), rows = Number(v.rows);
  if (!Number.isInteger(columns) || !Number.isInteger(rows) || columns < 1 || rows < 1) return null;
  const mm = Object.fromEntries(measureKeys.map(k => [k, paperHundredths(v[k]) / 100])) as Record<typeof measureKeys[number], number>;
  return { name: v.name, isRoll: v.isRoll, columns, rows, ...mm };
}
// Mirrors the server paper geometry so each error appears next to the field to correct; the server validates again.
export const paperFormSchema = paperFields.superRefine((v, ctx) => {
  const ok = (key: "widthMm" | "heightMm" | "leftMm" | "topMm" | "rightMm" | "bottomMm" | "gapXMm" | "gapYMm") => paperFields.shape[key].safeParse(v[key]).success;
  if (![ "widthMm", "heightMm", "leftMm", "topMm", "rightMm", "bottomMm", "gapXMm", "gapYMm"].every(k => ok(k as "widthMm"))) return;
  const [width, height, left, top, right, bottom, gapX, gapY] = [v.widthMm, v.heightMm, v.leftMm, v.topMm, v.rightMm, v.bottomMm, v.gapXMm, v.gapYMm].map(paperHundredths);
  const issue = (path: string, message: string) => ctx.addIssue({ code: "custom", path: [path], message });
  if (v.isRoll && v.columns !== 1) issue("columns", "Un rollo imprime una etiqueta por página: use una columna.");
  if (v.isRoll && v.rows !== 1) issue("rows", "Un rollo imprime una etiqueta por página: use una fila.");
  const axes = [
    { size: width, before: left, after: right, gap: gapX, count: v.columns, sizeKey: "widthMm", countKey: "columns", gapKey: "gapXMm", noun: "columnas", sizeName: "ancho", marginNames: "izquierdo y derecho" },
    { size: height, before: top, after: bottom, gap: gapY, count: v.rows, sizeKey: "heightMm", countKey: "rows", gapKey: "gapYMm", noun: "filas", sizeName: "alto", marginNames: "superior e inferior" },
  ] as const;
  for (const a of axes) {
    if (a.gap > a.size) issue(a.gapKey, `La separación no puede superar el ${a.sizeName} del papel.`);
    if (!Number.isInteger(a.count) || a.count < 1) continue;
    const capacity = paperCapacity(a.size, a.before, a.after, a.gap);
    if (capacity < 1) issue(a.sizeKey, `Tras los márgenes ${a.marginNames} deben quedar al menos ${PAPER_MIN_CELL_MM} mm útiles. Aumente el ${a.sizeName} o reduzca los márgenes.`);
    else if (a.count > capacity) issue(a.countKey, `Con estas medidas caben como máximo ${capacity} ${a.noun} de ${PAPER_MIN_CELL_MM} mm. Reduzca ${a.noun}, márgenes o separación.`);
  }
});
export type PaperFormValues = z.infer<typeof paperFormSchema>;
export const defaultFormSchema = z.object({
  templateId: z.string().min(1, "Seleccione una plantilla publicada."),
  paperFormatId: z.string().min(1, "Seleccione un formato activo."),
  profileName: z.string().trim().min(1, "Ingrese el nombre del perfil.").max(100, "Use hasta 100 caracteres."),
  dpi: z.coerce.number().refine(v => v === 203 || v === 300, "Seleccione 203 o 300 DPI."),
});

// Operational printing (LabelPrintRequest). An empty component means "use the valid Central default";
// without a valid default the user must choose it explicitly. Limits mirror the server.
export const LABEL_PRINT_MAX_ROWS = 200;
export const LABEL_PRINT_MAX_COPIES = 1000;
const printRowSchema = z.object({
  selectionId: z.string().min(1), itemId: z.string().min(1), itemLabel: z.string(),
  variantId: z.string(), packagingLevelId: z.string(),
  copies: z.string().trim().regex(/^[1-9]\d{0,3}$/, "Ingrese copias enteras positivas."),
});
export const labelPrintFormSchema = (defaultValid: boolean) => z.object({
  templateId: z.string(), paperFormatId: z.string(), profileName: z.string().trim().max(100, "Use hasta 100 caracteres."),
  dpi: z.enum(["", "203", "300"]), priceListId: z.string(),
  rows: z.array(printRowSchema).min(1, "Agregue al menos un producto.").max(LABEL_PRINT_MAX_ROWS, `Use hasta ${LABEL_PRINT_MAX_ROWS} filas.`),
}).superRefine((v, ctx) => {
  if (!defaultValid && !v.templateId) ctx.addIssue({ code: "custom", path: ["templateId"], message: "Seleccione una plantilla publicada." });
  if (!defaultValid && !v.paperFormatId) ctx.addIssue({ code: "custom", path: ["paperFormatId"], message: "Seleccione un formato activo." });
  if (!v.profileName !== !v.dpi) ctx.addIssue({ code: "custom", path: [v.profileName ? "dpi" : "profileName"], message: "El perfil explícito requiere nombre y DPI." });
  else if (!defaultValid && !v.profileName) ctx.addIssue({ code: "custom", path: ["profileName"], message: "Ingrese el perfil y su DPI." });
  const copies = v.rows.reduce((total, row) => total + (Number(row.copies) || 0), 0);
  if (copies > LABEL_PRINT_MAX_COPIES) ctx.addIssue({ code: "custom", path: ["rows"], message: `Use hasta ${LABEL_PRINT_MAX_COPIES} copias en total.` });
});
export type LabelPrintFormValues = z.infer<ReturnType<typeof labelPrintFormSchema>>;
