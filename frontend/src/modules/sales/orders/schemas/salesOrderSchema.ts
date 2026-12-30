import { z } from "zod";
import { todayIso } from "../../../../lib/formatters/dateFormatters";
import type { BadgeVariant } from "../../../../components/PageShell";
import type {
  SalesOrderBillingDto,
  SalesOrderDto,
  SalesOrderHistoryEntryDto,
  SalesOrderPayload,
  SalesOrderTaxDto,
} from "../api/salesOrderService";

type Translate = (key: string) => string;

/**
 * Validación de interfaz del pedido. Las reglas comerciales (precio, descuento, bodega, precisión)
 * las decide el servidor; aquí solo se evita enviar datos incompletos o fuera de rango.
 */
export function buildSalesOrderSchema(t: Translate) {
  const line = z
    .object({
      id: z.string().nullable(),
      itemId: z.string().min(1),
      description: z.string().trim().min(1, t("sales.orders.validation.description")).max(500),
      participatesInInventory: z.boolean(),
      warehouseId: z.string().nullable(),
      /** Nombre registrado de la bodega de una línea guardada. */
      warehouseName: z.string().nullable().optional(),
      packagingLevelId: z.string().nullable(),
      packagingLevels: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          uomCode: z.string(),
          baseQuantity: z.number(),
        }),
      ),
      uomCode: z.string(),
      baseUomCode: z.string(),
      /** Abreviatura de la unidad base que entrega la búsqueda de ítems (línea nueva). */
      baseUomLabel: z.string().optional(),
      conversionFactor: z.number(),
      quantity: z.coerce
        .number({ invalid_type_error: t("sales.orders.validation.quantity") })
        .positive(t("sales.orders.validation.quantity")),
      unitPrice: z.coerce
        .number({ invalid_type_error: t("sales.orders.validation.price") })
        .min(0, t("sales.orders.validation.price")),
      /**
       * Precio de catálogo que el servidor propuso para una línea nueva. Mientras coincida con `unitPrice`, el
       * precio es automático; ausente en una línea guardada, cuyo precio ya es acordado. No se envía.
       */
      autoUnitPrice: z.number().nullable().optional(),
      discountPct: z.coerce
        .number({ invalid_type_error: t("sales.orders.validation.discount") })
        .min(0, t("sales.orders.validation.discount"))
        .max(100, t("sales.orders.validation.discount")),
      notes: z.string().max(500),
    })
    .superRefine((value, ctx) => {
      if (value.participatesInInventory && !value.warehouseId)
        ctx.addIssue({
          code: "custom",
          path: ["warehouseId"],
          message: t("sales.orders.validation.warehouse"),
        });
    });

  return z.object({
    orderDate: z.string().min(1, t("sales.orders.validation.orderDate")),
    customerId: z.string().min(1, t("sales.orders.validation.customer")),
    paymentTermId: z.string().min(1, t("sales.orders.validation.paymentTerm")),
    notes: z.string().max(1000),
    lines: z.array(line).min(1, t("sales.orders.validation.lines")),
  });
}

export type SalesOrderFormValues = z.infer<ReturnType<typeof buildSalesOrderSchema>>;
export type SalesOrderLineValues = SalesOrderFormValues["lines"][number];

export const emptySalesOrderValues = (): SalesOrderFormValues => ({
  orderDate: todayIso(),
  customerId: "",
  paymentTermId: "",
  notes: "",
  lines: [],
});

/** Carga un pedido guardado sin recalcular ningún valor comercial. */
export function toSalesOrderFormValues(order: SalesOrderDto): SalesOrderFormValues {
  return {
    orderDate: order.orderDate,
    customerId: order.customerId,
    paymentTermId: order.paymentTermId,
    notes: order.notes ?? "",
    lines: order.lines.map((l) => ({
      id: l.id,
      itemId: l.itemId,
      description: l.description,
      participatesInInventory: l.warehouseId != null,
      warehouseId: l.warehouseId,
      warehouseName: l.warehouseName,
      packagingLevelId: l.packagingLevelId,
      packagingLevels: l.availablePresentations ?? [],
      uomCode: l.uomCode,
      baseUomCode: l.baseUomCode,
      conversionFactor: l.conversionFactor,
      quantity: l.quantity,
      unitPrice: l.unitPrice,
      discountPct: l.discountPct,
      notes: l.notes ?? "",
    })),
  };
}

export function toSalesOrderPayload(values: SalesOrderFormValues): SalesOrderPayload {
  return {
    orderDate: values.orderDate,
    customerId: values.customerId,
    paymentTermId: values.paymentTermId,
    notes: values.notes.trim() || null,
    lines: values.lines.map((l) => ({
      id: l.id,
      itemId: l.itemId,
      quantity: Number(l.quantity),
      unitPrice: Number(l.unitPrice),
      discountPct: Number(l.discountPct),
      warehouseId: l.participatesInInventory ? l.warehouseId : null,
      packagingLevelId: l.packagingLevelId,
      description: l.description.trim(),
      notes: l.notes.trim() || null,
    })),
  };
}

/**
 * Denominación configurada de una presentación del ítem. Sin ella se muestra el texto de respaldo
 * (por defecto el código registrado): nunca se inventa una etiqueta.
 */
export function salesOrderPresentationName(
  line: { packagingLevelId: string | null; uomCode: string },
  levels: { id: string; name: string; uomCode: string; baseQuantity: number }[],
  fallback: string = line.uomCode,
): string {
  const match = line.packagingLevelId
    ? levels.find((level) => level.id === line.packagingLevelId)
    : levels.find((level) => level.baseQuantity === 1 && level.uomCode === line.uomCode);
  return match?.name ?? fallback;
}

/**
 * Rótulo de un impuesto según su código SRI. Un impuesto específico no tiene porcentaje: se
 * identifica por su código de tarifa. No calcula nada.
 */
export function salesOrderTaxLabel(
  tax: Pick<SalesOrderTaxDto, "taxCode" | "taxRateCode" | "rate">,
  t: Translate,
): string {
  if (tax.taxCode === "5") return t("sales.orders.totals.irbpnr");
  const name = t(tax.taxCode === "3" ? "sales.orders.totals.ice" : "sales.orders.totals.vat");
  if (tax.taxCode === "3" && !tax.rate) return `${name} (${tax.taxRateCode})`;
  return `${name} ${tax.rate ?? 0}%`;
}

/**
 * Estados operativos que el servidor deriva (SalesOrderOperationalStates) y filtra; la interfaz solo
 * los ofrece como opciones de filtro y los presenta, nunca los calcula.
 */
export const SALES_ORDER_STATES = [
  "NotInvoiced",
  "InvoicingInProgress",
  "Invoiced",
  "Cancelled",
] as const satisfies readonly SalesOrderBillingDto["operationalState"][];
export type SalesOrderOperationalState = SalesOrderBillingDto["operationalState"];

export const SALES_ORDER_STATE_VARIANTS = {
  NotInvoiced: "info",
  InvoicingInProgress: "warning",
  Invoiced: "success",
  Cancelled: "neutral",
} as const satisfies Record<SalesOrderOperationalState, BadgeVariant>;

/** Cambios de una edición en lenguaje comercial: solo lo que difiere entre antes y después. */
export function describeSalesOrderChanges(
  entry: SalesOrderHistoryEntryDto,
  t: Translate,
): string[] {
  const { previous, current } = entry;
  if (!previous || !current) return [];
  const changes: string[] = [];
  const compare = (key: string, before: string, after: string) => {
    if (before !== after) changes.push(`${t(key)}: ${before || "—"} → ${after || "—"}`);
  };
  compare("sales.orders.field.customer", previous.customerName, current.customerName);
  compare("sales.orders.field.orderDate", previous.orderDate, current.orderDate);
  compare("sales.orders.field.paymentTerm", previous.paymentTermName, current.paymentTermName);
  compare("sales.orders.field.notes", previous.notes ?? "", current.notes ?? "");

  const before = new Map(previous.lines.map((l) => [l.lineId, l]));
  const after = new Map(current.lines.map((l) => [l.lineId, l]));
  for (const line of current.lines) {
    const old = before.get(line.lineId);
    if (!old) {
      changes.push(`${t("sales.orders.history.lineAdded")}: ${line.description}`);
      continue;
    }
    const detail: string[] = [];
    const field = (key: string, a: string | number, b: string | number) => {
      if (a !== b) detail.push(`${t(key)} ${a} → ${b}`);
    };
    field("sales.orders.lines.presentation", old.uomCode, line.uomCode);
    field("sales.orders.lines.quantity", old.quantity, line.quantity);
    field("sales.orders.lines.unitPrice", old.unitPrice, line.unitPrice);
    field("sales.orders.lines.discount", old.discountPct, line.discountPct);
    field("sales.orders.lines.total", old.taxInclusiveTotal, line.taxInclusiveTotal);
    if (detail.length) changes.push(`${line.description}: ${detail.join(", ")}`);
  }
  const taxes = (snapshot: typeof previous) =>
    (snapshot.taxes ?? [])
      .map((tax) => `${salesOrderTaxLabel(tax, t)} ${tax.taxAmount}`)
      .join(", ");
  compare("sales.orders.totals.taxes", taxes(previous), taxes(current));
  for (const line of previous.lines)
    if (!after.has(line.lineId))
      changes.push(`${t("sales.orders.history.lineRemoved")}: ${line.description}`);
  return changes;
}
