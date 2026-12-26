import { z } from "zod";
import { todayIso } from "../../../lib/formatters/dateFormatters";

// ── Line sub-schema ────────────────────────────────────────────────────
export const salesLineSchema = z.object({
  _key: z.number(),
  itemId: z.string().nullable().optional(),
  warehouseId: z.string().nullable().optional(),
  description: z.string().min(1, "La descripción es obligatoria.").max(300),
  quantity: z.coerce.number().positive("La cantidad debe ser mayor a 0."),
  unitPrice: z.coerce.number().min(0, "El precio no puede ser negativo."),
  vatCode: z
    .string()
    .min(
      1,
      "El producto no tiene código IVA de venta configurado. Verifique el maestro de productos.",
    ),
  discountPct: z.coerce
    .number()
    .min(0)
    .max(100, "El descuento no puede superar 100%.")
    .default(0),
  iceCode: z.string().nullable().optional(),
  notes: z.string().nullable().optional(),
  // ── SALES-PRESENTATIONS-03: venta por presentación ──────────────────
  // packagingLevelId undefined/null = venta en unidad base (comportamiento actual preservado,
  // igual que en el backend — ver SalesLinePackagingResolver). quantity sigue siendo la cantidad
  // ingresada por el usuario en la presentación seleccionada (nunca la cantidad base).
  packagingLevelId: z.string().nullable().optional(),
  uomCode: z.string().optional(),
  baseUomCode: z.string().optional(),
  conversionFactor: z.number().positive().optional(),
  _sku: z.string().optional(),
  _name: z.string().optional(),
  _cost: z.number().optional(),
  _pvp: z.number().optional(),
  // SALES-PRICE-LIST-DISCOUNT-VISIBILITY-01: snapshot tomado al agregar la línea desde el
  // buscador (o al resolver el precio) — nunca se envía al backend, solo explica en pantalla
  // de dónde salió _pvp/unitPrice. _basePrice != _pvp cuando la lista de precios default aplicó
  // una regla; _discountDescription es null en ese caso.
  _basePrice: z.number().optional(),
  _priceListName: z.string().optional(),
  _discountDescription: z.string().nullable().optional(),
  // true cuando el usuario editó unitPrice a mano (dejó de reflejar el precio resuelto por la
  // lista de precios) — se limpia si el ítem se vuelve a resolver desde cero.
  _isManualPrice: z.boolean().optional(),
  // ADR-053 §21 — existencia exacta en unidad base (texto exacto del contrato).
  _stockQty: z.string().optional(),
  _stockWarehouse: z.string().optional(),
  // INVENTORY-AVAILABILITY-SSOT-01: abreviatura de catálogo de la unidad BASE (baseUomCode) con la que
  // se rotula _stockQty; tomada del buscador al incorporar. Sin ella se rotula con baseUomCode.
  _baseUomAbbrev: z.string().optional(),
  _participatesInInventory: z.boolean().optional(),
  _stockControlEnabled: z.boolean().optional(),
  // SALES-HISTORICAL-PRICING-SNAPSHOT-01: snapshot histórico persistido, hidratado SOLO al
  // cargar una factura ya guardada (loadForEdit) — deliberadamente distinto de los efímeros de
  // captura de arriba (_basePrice/_priceListName/_discountDescription/_stockWarehouse), que
  // reflejan precio/stock EN VIVO al momento de agregar el ítem desde el buscador. Mezclar ambos
  // conceptos en el mismo campo haría que una factura guardada mostrara datos en vivo (el bug
  // original de esta auditoría) o que una venta nueva mostrara "congelado" antes de existir.
  _listPriceAtSale: z.number().nullable().optional(),
  _priceListNameAtSale: z.string().nullable().optional(),
  _pricingSourceAtSale: z.string().nullable().optional(),
  _discountDescriptionAtSale: z.string().nullable().optional(),
  // "Manual" | "PricingRule" — origen del descuento reflejado en _discountDescriptionAtSale (ver
  // SalesInvoiceDetail.DiscountSource backend). Permite distinguir en UI un descuento manual de
  // línea (DiscountPct) de un descuento resuelto por el Pricing Engine v2, sin adivinar a partir
  // del texto de la descripción.
  _discountSourceAtSale: z.string().nullable().optional(),
  // SALES-PRICING-UX-TRACEABILITY-07C: id de la lista efectiva EN VIVO (captura/repricing) —
  // null = PVP (ninguna lista aplicó); undefined = línea sin captura en vivo (p. ej. Draft
  // recargado). Solo para decidir el texto secundario de la línea, nunca se envía al backend.
  _priceListId: z.string().nullable().optional(),
  // Snapshot histórico (hidratado SOLO en loadForEdit): id de la lista efectiva, origen de la
  // selección ("Customer" | "CompanyDefault" | null=PVP) y versión de trazabilidad de la factura
  // (null = legacy: la ausencia de dato NUNCA se interpreta como PVP/sin lista).
  _priceListIdAtSale: z.string().nullable().optional(),
  _selectionSourceAtSale: z.string().nullable().optional(),
  _traceabilityVersionAtSale: z.number().nullable().optional(),
  _warehouseNameAtSale: z.string().nullable().optional(),
  _unitCostAtSale: z.number().nullable().optional(),
  /** Presentaciones disponibles del ítem (snapshot tomado al agregar la línea desde el
   * buscador) — solo para poblar el selector, nunca se envía al backend. */
  _packagingLevels: z
    .array(
      z.object({
        id: z.string(),
        name: z.string(),
        uomCode: z.string(),
        baseQuantity: z.number(),
        barcode: z.string().nullable(),
        isBaseUnit: z.boolean(),
        isSaleDefault: z.boolean(),
      }),
    )
    .optional(),
});

export type SalesLineFormValues = z.infer<typeof salesLineSchema>;

// ── Payment detail sub-schemas ─────────────────────────────────────────
const cardDetailSchema = z.object({
  cardBrand: z.string().optional(),
  cardLastFour: z.string().max(4).optional(),
  bankName: z.string().optional(),
  authorizationCode: z.string().optional(),
  lotNumber: z.string().optional(),
});

const transferDetailSchema = z.object({
  companyBankAccountId: z.string().optional(),
  receiptNumber: z.string().optional(),
  transferDate: z.string().optional(),
});

const chequeDetailSchema = z.object({
  bankName: z.string().optional(),
  chequeNumber: z.string().optional(),
  holderName: z.string().optional(),
  cashDate: z.string().optional(),
});

// ── Payment sub-schema ─────────────────────────────────────────────────
export const salesPaymentSchema = z.object({
  _key: z.number(),
  paymentMethodId: z.string().min(1, "Seleccione un método de pago."),
  amount: z.coerce.number().min(0, "El monto no puede ser negativo."),
  reference: z.string().nullable().optional(),
  cardDetail: cardDetailSchema.nullable().optional(),
  transferDetail: transferDetailSchema.nullable().optional(),
  chequeDetail: chequeDetailSchema.nullable().optional(),
});

export type SalesPaymentFormValues = z.infer<typeof salesPaymentSchema>;

// ── B04: anticipo del cliente aplicado a la factura (opcional; ninguno preseleccionado) ──
// El saldo utilizable y el total los valida la vista (bloqueo de Emitir) y, con autoridad, el backend.
export const salesAdvanceApplicationSchema = z.object({
  customerAdvanceId: z.string().min(1),
  amount: z.coerce.number().min(0, "El importe aplicado no puede ser negativo."),
});

export type SalesAdvanceApplicationFormValues = z.infer<typeof salesAdvanceApplicationSchema>;

// ── Main invoice form schema ───────────────────────────────────────────
export const salesInvoiceSchema = z
  .object({
    customerId: z.string().min(1, "Seleccione un cliente."),
    issueDate: z.string().min(1, "La fecha de emisión es obligatoria."),
    dueDate: z.string().optional().default(""),
    notes: z.string().optional().default(""),
    paymentTermId: z.string().optional().default(""),
    docTypeCode: z.string().default(""),
    sriPaymentMethodCode: z.string().default(""),
    lines: z.array(salesLineSchema).min(1, "Agregue al menos una línea."),
    payments: z.array(salesPaymentSchema).default([]),
    advanceApplications: z.array(salesAdvanceApplicationSchema).default([]),
  })
  .superRefine((data, ctx) => {
    data.lines.forEach((line, idx) => {
      if (line._participatesInInventory && !line.warehouseId) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          path: ["lines", idx, "warehouseId"],
          message:
            "La bodega es obligatoria para productos que controlan inventario.",
        });
      }
    });
  });

export type SalesInvoiceFormValues = z.infer<typeof salesInvoiceSchema>;

// ── Defaults ───────────────────────────────────────────────────────────
export function emptySalesInvoiceForm(): SalesInvoiceFormValues {
  return {
    customerId: "",
    issueDate: todayIso(),
    dueDate: "",
    notes: "",
    paymentTermId: "",
    docTypeCode: "",
    sriPaymentMethodCode: "",
    lines: [],
    payments: [],
    advanceApplications: [],
  };
}
