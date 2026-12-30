import { AxiosError, AxiosHeaders } from "axios";
import type { ItemDetailDto } from "../../../../types/items";
import type { PresentationPriceDto } from "../../../pricing/facades/presentationPricingFacade";

/** Datos de las pruebas de configuración comercial del formulario de ítems. */
export const TYPE_ID = "11111111-1111-4111-8111-111111111111";
export const BRAND_ID = "22222222-2222-4222-8222-222222222222";
export const CATEGORY_ID = "33333333-3333-4333-8333-333333333333";

const level = (id: string, name: string, n: number, baseQuantity: number) => ({
  id, name, level: n, baseQuantity, uomCode: n === 1 ? "UNI" : "CAJ", uomAbbrev: "u", barcode: null, weight: null,
  isBaseUnit: n === 1, isPurchaseDefault: false, isSaleDefault: n === 1, isActive: true });
export const ITEM = {
  id: "item-1", sku: "SKU-1", shortName: "Nombre guardado", description: "Descripción", observations: null,
  itemTypeId: TYPE_ID, nature: "Product", participatesInInventory: true, defaultUomCode: "UNI",
  categoryNodeId: CATEGORY_ID, brandId: BRAND_ID, baseSalePrice: 2,
  taxConfig: { saleVatCode: "4", purchaseVatCode: "4", exciseTaxCode: null, irbpnrCode: null },
  saleConfig: { isForSale: true, maxDiscountPercent: 20, isAvailableOnWeb: false, isAvailableOnPOS: true, isAvailableOnMobile: false, isEcommerceActive: false },
  stockConfig: { stockControlEnabled: true, tracksLot: false, tracksSeries: false, allowDecimalQty: false, allowDecimalSale: false, minStockQty: null, maxStockQty: null },
  variants: [], images: [], unitConversions: [], substitutes: [], supplierCodes: [],
  packagingLevels: [level("u1", "UNIDAD", 1, 1), level("c12", "CAJA X12", 2, 12)],
} as unknown as ItemDetailDto;

export const price = (id: string, priceListId: string | null, value: number, isActive = true, rowVersion = 1) =>
  ({ id, itemId: "item-1", packagingLevelId: "c12", priceListId, price: value, isActive, rowVersion }) as PresentationPriceDto;

/** Precio general de una presentación: el propio activo o el proporcional al precio base. */
export const generalRow = (key: string, conversionFactor: number, own: number | null | undefined, basePrice: number) => ({
  key, conversionFactor, netPrice: own ?? basePrice * conversionFactor,
  origin: own == null ? ("ProportionalBasePrice" as const) : ("GeneralPresentationPrice" as const) });

export const apiError = (status: number, code: string, user: string, errors?: Record<string, string[]>) =>
  new AxiosError(user, code, undefined, undefined, {
    status, statusText: "", headers: {}, config: { headers: new AxiosHeaders() },
    data: { code, message: { user }, data: errors ? { errors } : null },
  });
