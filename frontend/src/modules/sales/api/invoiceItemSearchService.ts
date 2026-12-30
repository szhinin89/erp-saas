import { apiGet } from "../../lib/apiEnvelope";
import type { DecimalText } from "../../../lib/sanitizers";

const BASE = "/api/v1/sales";

/** SALES-PRESENTATIONS-03 — presentación vendible de un ítem (ItemPackagingLevel activo),
 * expuesta por el buscador de ventas. Espejo de PurchaseItemPackagingLevelDto (Compras); no se
 * comparte el mismo tipo TS porque cada módulo consume su propio endpoint/contrato de API. */
export interface InvoiceItemPackagingLevelDto {
  id: string;
  name: string;
  uomCode: string;
  baseQuantity: number;
  barcode: string | null;
  isBaseUnit: boolean;
  isSaleDefault: boolean;
}

/** Precio de una presentación completa, resuelto por el servidor: el mismo que se propone al agregarla.
 * No se multiplica por el factor. Cero es un precio válido. */
export interface InvoiceItemPresentationPriceDto {
  packagingLevelId: string | null;
  /** Sin impuestos, antes de la regla comercial; igual a `unitPrice` si no se aplicó ninguna. */
  listPrice: number;
  unitPrice: number;
  /** Total con impuestos; null si la configuración tributaria no es cotizable. */
  finalPrice: number | null;
  priceListName: string | null;
  /** Regla comercial aplicada; un precio propio de la presentación no es una promoción. */
  discountDescription: string | null;
}

export interface InvoiceItemSearchResultDto {
  id: string;
  sku: string;
  description: string;
  productFamilyName: string | null;
  /** Abreviatura de catálogo de la unidad BASE (`baseUomCode`, Item.DefaultUomCode): rotula `availableStock`. */
  uomAbbrev: string;
  participatesInInventory: boolean;
  stockControlEnabled?: boolean;
  warehouseName: string | null;
  availableStock: DecimalText | null;
  averageCost: number | null;
  salePriceWithoutTax: number | null;
  finalSalePrice: number | null;
  vatDisplay: string;
  iceDisplay: string;
  vatCode: string | null;
  iceCode: string | null;
  baseUomCode: string;
  packagingLevels: InvoiceItemPackagingLevelDto[];
  /** Si el texto buscado coincidió con el barcode de una presentación específica (no la unidad
   * base), esa presentación debe autoseleccionarse al agregar la línea — ver useSalesPage.ts. */
  matchedPackagingLevelId: string | null;
  /** SALES-PRICE-LIST-DISCOUNT-VISIBILITY-01 / SALES-CONTEXTUAL-PRICING-READ-06A: presentes
   * solo cuando IPricingResolver resolvió una lista (cliente o default) que aplica un
   * descuento/recargo sobre este ítem — salePriceWithoutTax/finalSalePrice de arriba siguen
   * siendo el precio base sin resolver. Null = sin ajuste, el precio final real es el ya
   * mostrado arriba. */
  priceListName: string | null;
  discountDescription: string | null;
  discountedSalePriceWithoutTax: number | null;
  discountedFinalSalePrice: number | null;
  /** Presentación que se agrega al elegir el resultado (la del código leído o la unidad base) y su
   * precio para el cliente consultado; null si el ítem no tiene precio. Los precios de arriba son
   * siempre por unidad base. */
  presentationPrice: InvoiceItemPresentationPriceDto | null;
}

export const invoiceItemSearchService = {
  /** SALES-CONTEXTUAL-PRICING-READ-06A: customerId es el cliente actualmente seleccionado en la
   * venta (o undefined si aún no hay uno) — Sales solo lo informa, nunca decide qué lista de
   * precios corresponde; eso lo resuelve IPricingResolver en el backend. */
  search: (params: { q: string; warehouseId?: string; pageSize?: number; customerId?: string }) =>
    apiGet<InvoiceItemSearchResultDto[]>(`${BASE}/item-search`, { params }),
};
