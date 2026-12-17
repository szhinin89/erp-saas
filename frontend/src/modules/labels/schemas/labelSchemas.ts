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
