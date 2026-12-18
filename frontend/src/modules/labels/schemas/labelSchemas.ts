import { z } from "zod";

export const labelNameSchema = z.object({ name: z.string().trim().min(1, "Ingrese un nombre.").max(150, "Use hasta 150 caracteres.") });
// Physical millimeters follow LabelGeometry, independently of commercial precision.
// Preserve input and reject excess scale; never round physical dimensions.
const measure = z.string().regex(/^\d+(?:[.,]\d{1,2})?$/, "Use milímetros con hasta dos decimales.")
  .refine(v => Number(v.replace(",", ".")) <= 500, "Use un valor de hasta 500 mm.");
export const paperFormSchema = z.object({
  name: labelNameSchema.shape.name, isRoll: z.boolean(),
  widthMm: measure.refine(v => Number(v.replace(",", ".")) > 0, "Ingrese un ancho positivo."),
  heightMm: measure.refine(v => Number(v.replace(",", ".")) > 0, "Ingrese un alto positivo."),
  leftMm: measure, topMm: measure, rightMm: measure, bottomMm: measure,
  columns: z.coerce.number().int("Ingrese columnas enteras.").min(1, "Ingrese al menos una columna."),
  rows: z.coerce.number().int("Ingrese filas enteras.").min(1, "Ingrese al menos una fila."),
  gapXMm: measure, gapYMm: measure,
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
