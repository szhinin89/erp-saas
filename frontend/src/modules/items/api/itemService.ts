import { itemCodeMutation } from "./itemCodeConflicts";
import { apiGet, apiPatch, apiPost, apiPut } from "../../lib/apiEnvelope";
import type {
  ItemDetailDto,
  ItemImageDto,
  ItemDto,
  ItemVariantDto,
  GetItemsResponse,
} from "../../../types/items";

function codePost<T>(...args: Parameters<typeof apiPost<T>>) {
  return itemCodeMutation(apiPost<T>(...args));
}
function codePut<T>(...args: Parameters<typeof apiPut<T>>) {
  return itemCodeMutation(apiPut<T>(...args));
}

export interface GetItemsParams {
  search?: string;
  sku?: string;
  isActive?: boolean;
  isForSale?: boolean;
  isFavorite?: boolean;
  isEcommerce?: boolean;
  itemTypeId?: string;
  categoryNodeId?: string;
  brandId?: string;
  barcode?: string;
  /** ZH-INVENTORY-STOCK-ITEM-LOOKUP-01 — solo ítems con (true) / sin (false) control de stock; filtrado en el backend antes de paginar. */
  participatesInInventory?: boolean;
  pageNumber?: number;
  pageSize?: number;
}

export interface CreateItemBarcodeRequest {
  code: string;
  barcodeType: string;
  isPrimary: boolean;
}

export interface CreateItemSupplierCodeRequest {
  code: string;
  isPrimary: boolean;
  packagingLevelId?: string | null;
  // Obligatorio (Fase 2) — no existe código de proveedor sin proveedor.
  supplierId: string;
}

/** Configuración comercial opcional del alta: se crea con el ítem en una sola transacción o no se crea nada. */
export interface CreateItemCommercialConfiguration {
  /** `key`: identificador temporal que `presentationPrices` referencia; no se guarda. */
  presentations?: {
    key: string;
    name: string;
    level: number;
    baseQuantity: number;
    uomCode: string;
    barcode: string | null;
    weight: number | null;
    isBaseUnit: boolean;
    isPurchaseDefault: boolean;
    isSaleDefault: boolean;
  }[];
  priceListIds?: string[];
  presentationPrices?: { presentationKey: string; priceListId: string | null; price: number }[];
}

export interface CreateItemRequest {
  sku: string;
  shortName: string;
  description: string;
  itemTypeId: string;
  defaultUomCode: string;
  categoryNodeId: string;
  brandId: string;
  barcodes: CreateItemBarcodeRequest[];
  // NOTA: no existen campos de cuenta contable (vatAccountId/purchaseVatAccountId/
  // exciseAccountId) ni sriServiceCode — no forman parte del contrato.
  saleVatCode: string | null;
  purchaseVatCode: string | null;
  observations?: string | null;
  supplierCodes?: CreateItemSupplierCodeRequest[];
  // SSOT del precio base del ítem (ADR-021) — siempre presente en el payload, nunca
  // omitido: `null` es "sin precio aún", nunca "no lo toqué".
  baseSalePrice: number | null;
  /** Impuestos especiales (ADR-032): conjunto completo; null = no aplica. */
  exciseTaxCode?: string | null;
  irbpnrCode?: string | null;
  isForSale?: boolean;
  maxDiscountPercent?: number | null;
  isAvailableOnWeb?: boolean;
  isAvailableOnPOS?: boolean;
  isAvailableOnMobile?: boolean;
  isEcommerceActive?: boolean;
  stockControlEnabled?: boolean;
  nature: "Product" | "Service";
  tracksLot?: boolean;
  tracksSeries?: boolean;
  allowDecimalQty?: boolean;
  allowDecimalSale?: boolean;
  minStockQty?: number | null;
  maxStockQty?: number | null;
  commercialConfiguration?: CreateItemCommercialConfiguration;
}

export interface UpdateItemRequest extends Omit<
  CreateItemRequest,
  "commercialConfiguration" | "barcodes" | "supplierCodes" | "categoryNodeId" | "brandId" | "itemTypeId" | "nature"
> {
  id: string;
  // SKU es editable (Fase 1) — único por tenant, excluyendo el propio ítem.
  sku: string;
  categoryNodeId?: string | null;
  brandId?: string | null;
  // Obligatorio en Update (UpdateItemCommandValidator.NotNull) — jamás se omite,
  // así el backend nunca puede confundir "no lo toqué" con "bórralo".
  baseSalePrice: number;
}

export interface AddVariantRequest {
  attributes: { attributeDefinitionId: string; value: string }[];
  skuOverride?: string | null;
  sortOrder?: number;
}

function buildParams(params: GetItemsParams): string {
  const q = new URLSearchParams();
  if (params.search) q.set("search", params.search);
  if (params.sku) q.set("sku", params.sku);
  if (params.isActive !== undefined) q.set("isActive", String(params.isActive));
  if (params.isForSale !== undefined)
    q.set("isForSale", String(params.isForSale));
  if (params.isFavorite !== undefined)
    q.set("isFavorite", String(params.isFavorite));
  if (params.isEcommerce !== undefined)
    q.set("isEcommerce", String(params.isEcommerce));
  if (params.itemTypeId) q.set("itemTypeId", params.itemTypeId);
  if (params.categoryNodeId) q.set("categoryNodeId", params.categoryNodeId);
  if (params.brandId) q.set("brandId", params.brandId);
  if (params.barcode) q.set("barcode", params.barcode);
  if (params.participatesInInventory !== undefined)
    q.set("participatesInInventory", String(params.participatesInInventory));
  q.set("pageNumber", String(params.pageNumber ?? 1));
  q.set("pageSize", String(params.pageSize ?? 20));
  return q.toString() ? `?${q.toString()}` : "";
}

export const itemService = {
  getAll: (params: GetItemsParams = {}) =>
    apiGet<GetItemsResponse>(`/api/v1/items${buildParams(params)}`),

  getById: (id: string) => apiGet<ItemDetailDto>(`/api/v1/items/${id}`),

  create: (request: CreateItemRequest) =>
    codePost<ItemDto>("/api/v1/items", request),

  update: (request: UpdateItemRequest) => {
    const { id, ...body } = request;
    return codePut<ItemDto>(`/api/v1/items/${id}`, { id, ...body });
  },

  disable: (id: string) => apiPatch<boolean>(`/api/v1/items/${id}/disable`),
  enable: (id: string) => apiPatch<boolean>(`/api/v1/items/${id}/enable`),

  addVariant: (itemId: string, request: AddVariantRequest) =>
    codePost<ItemVariantDto>(`/api/v1/items/${itemId}/variants`, request),

  updateVariant: (
    itemId: string,
    variantId: string,
    request: AddVariantRequest,
  ) =>
    codePut<ItemVariantDto>(
      `/api/v1/items/${itemId}/variants/${variantId}`,
      request,
    ),

  disableVariant: (itemId: string, variantId: string) =>
    apiPatch<boolean>(`/api/v1/items/${itemId}/variants/${variantId}/disable`),

  enableVariant: (itemId: string, variantId: string) =>
    apiPatch<boolean>(`/api/v1/items/${itemId}/variants/${variantId}/enable`),

  replaceImages: (
    itemId: string,
    images: {
      storageObjectId: string;
      altText?: string | null;
      isMain?: boolean;
      isEcommerce?: boolean;
      sortOrder?: number;
      variantId?: string | null;
    }[],
  ) => codePut<ItemDetailDto>(`/api/v1/items/${itemId}/images`, { images }),

  disableImage: (itemId: string, imageId: string) =>
    apiPatch<boolean>(`/api/v1/items/${itemId}/images/${imageId}/disable`),

  enableImage: (itemId: string, imageId: string) =>
    apiPatch<ItemImageDto>(`/api/v1/items/${itemId}/images/${imageId}/enable`),

  replaceUnitConversions: (
    itemId: string,
    conversions: { fromUomCode: string; toUomCode: string; factor: number }[],
  ) =>
    codePut<ItemDetailDto>(`/api/v1/items/${itemId}/unit-conversions`, {
      conversions,
    }),

  replaceSubstitutes: (
    itemId: string,
    substitutes: {
      substituteItemId: string;
      priority: number;
      note?: string | null;
    }[],
  ) =>
    codePut<ItemDetailDto>(`/api/v1/items/${itemId}/substitutes`, {
      substitutes,
    }),

  replacePackagingLevels: (
    itemId: string,
    levels: {
      id?: string | null;
      name: string;
      level: number;
      baseQuantity: number;
      uomCode: string;
      barcode?: string | null;
      weight?: number | null;
      isBaseUnit?: boolean;
      isPurchaseDefault?: boolean;
      isSaleDefault?: boolean;
    }[],
  ) =>
    codePut<ItemDetailDto>(`/api/v1/items/${itemId}/packaging-levels`, {
      levels,
    }),

  updateSupplierCodePresentation: (
    itemId: string,
    request: {
      supplierId: string;
      code: string;
      packagingLevelId?: string | null;
    },
  ) =>
    codePut<ItemDetailDto>(`/api/v1/items/${itemId}/supplier-codes/presentation`, {
      supplierId: request.supplierId,
      code: request.code,
      packagingLevelId: request.packagingLevelId ?? null,
    }),

  addBarcode: (
    itemId: string,
    variantId: string,
    code: string,
    barcodeType: string,
  ) =>
    codePost<{ id: string; code: string; barcodeType: string }>(
      `/api/v1/items/${itemId}/variants/${variantId}/barcodes`,
      { code, barcodeType },
    ),

  disableBarcode: (itemId: string, variantId: string, barcodeId: string) =>
    apiPatch<boolean>(
      `/api/v1/items/${itemId}/variants/${variantId}/barcodes/${barcodeId}/disable`,
    ),

  getProfitability: (itemId: string) =>
    apiGet<ItemProfitabilityDto>(`/api/v1/items/${itemId}/profitability`),

  /** ADR-053 — precio de venta oficial de una unidad por línea, calculado por el servidor (nada se guarda). */
  quoteSalePrices: (lines: SaleUnitPriceQuoteLine[]) =>
    apiPost<SaleUnitPriceQuoteDto[]>(`/api/v1/items/sale-price-quote`, { lines }),

  /** Listas de precios a las que pertenece el ítem — asignación administrativa, sin reglas ni precios. */
  getPriceLists: (itemId: string) =>
    apiGet<string[]>(`/api/v1/items/${itemId}/price-lists`),

  setPriceLists: (itemId: string, priceListIds: string[]) =>
    codePut<string[]>(`/api/v1/items/${itemId}/price-lists`, { priceListIds }),
};

// Refleja los 5 códigos que produce ItemProfitabilityUseCases.CalcMargin() (backend) —
// única función que decide estos valores. El label/color de cada uno se resuelve en
// tiempo de ejecución vía el catálogo `item-margin-statuses`, no aquí.
export type MarginStatusCode =
  "SALUDABLE" | "BAJO" | "NEGATIVO" | "CERO" | "SIN_PRECIO";

export interface ItemProfitabilityDto {
  itemId: string;
  sku: string;
  itemName: string;
  totalStockQuantity: number;
  totalStockValue: number;
  averageCost: number;
  currentSalePrice: number;
  priceListName: string | null;
  currencyCode: string | null;
  marginAmount: number;
  marginPercent: number;
  marginStatus: MarginStatusCode;
}

/**
 * Línea de cotización: `unitPrice` (sin impuestos) o `targetTotal` (precio final), nunca ambos. Lleva
 * la configuración tributaria que se está editando (IVA, ICE e IRBPNR del catálogo SRI); el servidor
 * aplica ICE/IRBPNR solo si la empresa es responsable de ellos en ventas, igual que la factura.
 */
export interface SaleUnitPriceQuoteLine {
  vatCode: string;
  iceCode: string | null;
  irbpnrCode: string | null;
  unitPrice: number | null;
  targetTotal: number | null;
}

/** Resultado oficial de vender una unidad (ADR-053): lo calcula el backend con el motor fiscal. */
export interface SaleUnitPriceQuoteDto {
  unitPrice: number;
  taxableBase: number;
  vatAmount: number;
  iceAmount: number;
  irbpnrAmount: number;
  /** Impuestos totales oficiales (IVA + ICE + IRBPNR). */
  totalTax: number;
  total: number;
  /** Falso si ningún precio con la precisión configurada produce exactamente el precio final objetivo. */
  representable: boolean;
  /** Impuestos especiales que aplicó la configuración de venta del ítem (null si no aplica). */
  appliedIceCode: string | null;
  appliedIrbpnrCode: string | null;
}
