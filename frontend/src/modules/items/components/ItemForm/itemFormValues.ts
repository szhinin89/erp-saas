import {
  defaultCreateItemValues,
  type CreateItemFormValues,
} from "../../schemas/createItemSchema";
import type { ItemDetailDto } from "../../../../types/items";

/** Mapea el DTO ya cargado (fuente única) a los valores del formulario RHF. */
export function toFormValues(item: ItemDetailDto): CreateItemFormValues {
  return {
    ...defaultCreateItemValues,
    sku: item.sku,
    shortName: item.shortName,
    description: item.description,
    observations: item.observations,
    itemTypeId: item.itemTypeId,
    nature: item.nature,
    defaultUomCode: item.defaultUomCode,
    categoryNodeId: item.categoryNodeId,
    brandId: item.brandId,
    barcodes: [],
    supplierCodes: [],
    taxConfig: {
      saleVatCode: item.taxConfig.saleVatCode ?? "",
      purchaseVatCode: item.taxConfig.purchaseVatCode ?? "",
      exciseTaxCode: item.taxConfig.exciseTaxCode,
      irbpnrCode: item.taxConfig.irbpnrCode,
    },
    saleConfig: {
      isForSale: item.saleConfig.isForSale,
      maxDiscountPercent: item.saleConfig.maxDiscountPercent,
      isAvailableOnWeb: item.saleConfig.isAvailableOnWeb,
      isAvailableOnPOS: item.saleConfig.isAvailableOnPOS,
      isAvailableOnMobile: item.saleConfig.isAvailableOnMobile,
      isEcommerceActive: item.saleConfig.isEcommerceActive,
    },
    stockConfig: {
      stockControlEnabled: item.stockConfig.stockControlEnabled,
      tracksLot: item.stockConfig.tracksLot,
      tracksSeries: item.stockConfig.tracksSeries,
      allowDecimalQty: item.stockConfig.allowDecimalQty,
      allowDecimalSale: item.stockConfig.allowDecimalSale,
      minStockQty: item.stockConfig.minStockQty,
      maxStockQty: item.stockConfig.maxStockQty,
    },
    // SSOT (ADR-021): el precio base viene siempre de Item.BaseSalePrice, nunca de
    // un fetch aparte a pricing — ver también ItemsPage.handleSubmit.
    baseSalePrice: item.baseSalePrice,
  } as CreateItemFormValues;
}
