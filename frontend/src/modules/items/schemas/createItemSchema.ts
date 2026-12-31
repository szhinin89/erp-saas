import { z } from "zod";
import { ITEM_DESCRIPTION_MAX_LENGTH, ITEM_NAME_MAX_LENGTH } from "../../../lib/itemLimits";

// ── Sections as sub-schemas ────────────────────────────────────────────────

// NOTA: no existen campos de cuenta contable (vatAccountId/purchaseVatAccountId/
// exciseAccountId) ni sriServiceCode — no forman parte del contrato.
const taxConfigSchema = z.object({
  saleVatCode: z.string().trim().min(1, "items.validation.saleVatCodeRequired").max(10),
  purchaseVatCode: z.string().trim().min(1, "items.validation.purchaseVatCodeRequired").max(10),
  // Impuestos especiales (ADR-032): código del catálogo SRI; vacío/null = no aplica.
  exciseTaxCode: z.string().max(10).nullable().optional(),
  irbpnrCode: z.string().max(10).nullable().optional(),
});

const saleConfigSchema = z.object({
  isForSale: z.boolean().default(true),
  maxDiscountPercent: z.number().min(0).max(100).nullable().optional(),
  isAvailableOnWeb: z.boolean().default(false),
  isAvailableOnPOS: z.boolean().default(false),
  isAvailableOnMobile: z.boolean().default(false),
  isEcommerceActive: z.boolean().default(false),
});

const stockConfigSchema = z
  .object({
    stockControlEnabled: z.boolean().default(true),
    tracksLot: z.boolean().default(false),
    tracksSeries: z.boolean().default(false),
    allowDecimalQty: z.boolean().default(false),
    allowDecimalSale: z.boolean().default(false),
    minStockQty: z.number().min(0).nullable().optional(),
    maxStockQty: z.number().min(0).nullable().optional(),
  })
  .refine(
    (d) => !d.minStockQty || !d.maxStockQty || d.minStockQty <= d.maxStockQty,
    { message: "items.validation.stockQtyRange", path: ["maxStockQty"] },
  );

// ── Identificación: código de barras (obligatorio) y código de proveedor (opcional) ──

const barcodeSchema = z.object({
  code: z
    .string()
    .trim()
    .min(1, "items.validation.barcodeCodeRequired")
    .max(100, "items.validation.barcodeCodeMax"),
  barcodeType: z.string().trim().min(1, "items.validation.barcodeTypeRequired"),
  isPrimary: z.boolean().default(false),
});

const barcodesArraySchema = z
  .array(barcodeSchema)
  .min(1, "items.validation.barcodesRequired")
  .refine((list) => list.filter((b) => b.isPrimary).length === 1, {
    message: "items.validation.barcodePrimaryRequired",
  })
  .refine(
    (list) =>
      new Set(list.map((b) => b.code.trim().toUpperCase())).size ===
      list.length,
    { message: "items.validation.barcodeDuplicate" },
  );

const supplierCodeSchema = z.object({
  // El proveedor es obligatorio por fila (Fase 2) — no existe código de proveedor sin proveedor.
  supplierId: z.string().uuid("items.validation.supplierRequired"),
  code: z
    .string()
    .trim()
    .min(1, "items.validation.supplierCodeRequired")
    .max(100, "items.validation.supplierCodeMax"),
  packagingLevelId: z.string().uuid().nullable().optional(),
  isPrimary: z.boolean().default(false),
});

const supplierCodesArraySchema = z
  .array(supplierCodeSchema)
  .default([])
  .refine((list) => list.filter((s) => s.isPrimary).length <= 1, {
    message: "items.validation.supplierCodePrimaryMax",
  });

// ── Borrador comercial del alta (presentaciones, listas y precios) ──
// Las reglas de presentaciones y precios las aplican sus editores y el backend; aquí solo la forma.
const commercialDraftSchema = z.object({
  presentations: z.array(
    z.object({
      key: z.string().min(1).max(64),
      name: z.string(),
      level: z.number().int(),
      baseQuantity: z.number(),
      uomCode: z.string(),
      barcode: z.string().nullable(),
      weight: z.number().nullable(),
      isBaseUnit: z.boolean(),
      isPurchaseDefault: z.boolean(),
      isSaleDefault: z.boolean(),
    }),
  ),
  priceListIds: z.array(z.string()),
  presentationPrices: z.array(
    z.object({
      presentationKey: z.string(),
      priceListId: z.string().nullable(),
      price: z.number().min(0),
    }),
  ),
});
export type CommercialDraft = z.output<typeof commercialDraftSchema>;
export const emptyCommercialDraft: CommercialDraft = {
  presentations: [],
  priceListIds: [],
  presentationPrices: [],
};

// ── Full create schema ─────────────────────────────────────────────────────

export const createItemSchema = z.object({
  // Identity
  sku: z
    .string()
    .trim()
    .min(1, "items.validation.skuRequired")
    .max(50, "items.validation.skuMax")
    .regex(/^[A-Za-z0-9\-_.]+$/, "items.validation.skuFormat"),
  shortName: z
    .string()
    .trim()
    .min(1, "items.validation.shortNameRequired")
    .max(ITEM_NAME_MAX_LENGTH, "items.validation.shortNameMax"),
  description: z
    .string()
    .trim()
    .min(1, "items.validation.descriptionRequired")
    .max(ITEM_DESCRIPTION_MAX_LENGTH, "items.validation.descriptionMax"),
  observations: z.string().max(500).nullable().optional(),
  nature: z.enum(["Product", "Service"]).default("Product"),
    itemTypeId: z.string().uuid("items.validation.itemTypeRequired"),
  defaultUomCode: z
    .string()
    .trim()
    .min(1, "items.validation.uomRequired")
    .max(10),

  // Classification (obligatoria en creación)
  categoryNodeId: z.string().uuid("items.validation.categoryNodeRequired"),
  brandId: z.string().uuid("items.validation.brandRequired"),

  // Identificación
  barcodes: barcodesArraySchema,
  supplierCodes: supplierCodesArraySchema,

  // Config sections
  taxConfig: taxConfigSchema,
  saleConfig: saleConfigSchema,
  stockConfig: stockConfigSchema,

  // BaseSalePrice (SSOT, ADR-021) — único campo de precio del ítem en todo el sistema.
  // Opcional en creación: un ítem puede nacer sin PVP definido.
  baseSalePrice: z
    .number()
    .min(0, "items.validation.priceMin")
    .nullable()
    .optional(),

  commercialConfiguration: commercialDraftSchema.default(emptyCommercialDraft),
});

export const updateItemSchema = createItemSchema
  // itemTypeId es inmutable post-creación — UpdateItemCommand no lo acepta;
  // se omite aquí para que Zod lo excluya del payload real de actualización
  // (el <select> sigue mostrando el valor, solo deshabilitado, vía GeneralTab).
  .omit({ barcodes: true, supplierCodes: true, itemTypeId: true, commercialConfiguration: true })
  .extend({
    // SKU es editable (Fase 1): único por tenant, excluyendo el propio ítem — la
    // unicidad se valida en el backend (UpdateItemCommandValidator + índice único BD).
    sku: z
      .string()
      .trim()
      .min(1, "items.validation.skuRequired")
      .max(50, "items.validation.skuMax")
      .regex(/^[A-Za-z0-9\-_.]+$/, "items.validation.skuFormat"),
    categoryNodeId: z.string().uuid().nullable().optional(),
    brandId: z.string().uuid().nullable().optional(),
    // BaseSalePrice es obligatorio en Update — refleja UpdateItemCommandValidator.NotNull().
    // Evita que el formulario envíe un valor ausente que el backend interpretaría
    // como "borrar el precio".
    baseSalePrice: z
      .number({
        required_error: "items.validation.priceRequired",
        invalid_type_error: "items.validation.priceRequired",
      })
      .min(0, "items.validation.priceMin"),
  });

export type CreateItemFormValues = z.output<typeof createItemSchema>;
export type UpdateItemFormValues = z.output<typeof updateItemSchema>;

export const defaultCreateItemValues: CreateItemFormValues = {
  sku: "",
  shortName: "",
  description: "",
  observations: null,
  itemTypeId: "",
  nature: "Product",
  defaultUomCode: "",
  categoryNodeId: "",
  brandId: "",
  barcodes: [{ code: "", barcodeType: "", isPrimary: true }],
  supplierCodes: [],
  taxConfig: {
    saleVatCode: "",
    purchaseVatCode: "",
    exciseTaxCode: null,
    irbpnrCode: null,
  },
  saleConfig: {
    isForSale: true,
    maxDiscountPercent: null,
    isAvailableOnWeb: false,
    isAvailableOnPOS: false,
    isAvailableOnMobile: false,
    isEcommerceActive: false,
  },
  stockConfig: {
    stockControlEnabled: true,
    tracksLot: false,
    tracksSeries: false,
    allowDecimalQty: false,
    allowDecimalSale: false,
    minStockQty: null,
    maxStockQty: null,
  },
  baseSalePrice: null,
  commercialConfiguration: emptyCommercialDraft,
};
