import { z } from "zod";

// ── Draft (crear/editar) ────────────────────────────────────────────────
// Espejo de CreateSalesReturnDraftValidator/UpdateSalesReturnDraftValidator
// (ERP.Application) — la fuente de verdad de la regla de negocio sigue siendo
// el backend; esto es solo feedback inmediato de UI.

export const salesReturnLineSchema = z.object({
  invoiceDetailId: z.string().min(1),
  quantity: z.coerce.number().positive("La cantidad devuelta debe ser mayor a cero."),
});

export type SalesReturnLineFormValues = z.infer<typeof salesReturnLineSchema>;

export const salesReturnDraftSchema = z.object({
  salesInvoiceId: z.string().min(1, "Seleccione la factura origen."),
  reason: z
    .string()
    .min(1, "El motivo de la devolución es obligatorio.")
    .max(500, "El motivo no puede superar 500 caracteres."),
  lines: z
    .array(salesReturnLineSchema)
    .min(1, "Seleccione al menos una línea con cantidad a devolver."),
});

export type SalesReturnDraftFormValues = z.infer<typeof salesReturnDraftSchema>;

export function emptySalesReturnDraftForm(): SalesReturnDraftFormValues {
  return { salesInvoiceId: "", reason: "", lines: [] };
}
