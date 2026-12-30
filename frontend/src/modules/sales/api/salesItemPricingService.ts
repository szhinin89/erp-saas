import { apiGet } from "../../lib/apiEnvelope";

const BASE = "/api/v1/sales";

export interface SalesItemPricingDto {
  itemId: string;
  unitPrice: number;
  vatCode: string | null;
  vatName: string | null;
  iceCode: string | null;
  iceName: string | null;
  maxDiscountPercent: number | null;
  priceListCode: string;
  /** SALES-PRICE-LIST-DISCOUNT-VISIBILITY-01: precio del ítem antes de la lista de precios —
   * junto con priceListName/discountDescription explican por qué unitPrice puede diferir del
   * precio base. discountDescription es null cuando unitPrice === basePrice (sin regla aplicada). */
  basePrice: number;
  priceListName: string;
  discountDescription: string | null;
  /** SALES-PRICING-UX-TRACEABILITY-07C: null = ninguna lista aplicó (PVP). */
  priceListId: string | null;
  /** ADR-053 §21 — presentación consultada (null = unidad base). */
  packagingLevelId: string | null;
  /** ADR-021 F4-A — precio unitario de la presentación (propio o proporcional), resuelto por el servidor:
   * el precio de la línea. unitPrice y basePrice son por unidad base. */
  presentationUnitPrice: number;
}

export const salesItemPricingService = {
  /** SALES-CONTEXTUAL-PRICING-READ-06A: customerId es el cliente actualmente seleccionado en la
   * venta (o undefined si aún no hay uno) — Sales solo lo informa, nunca decide qué lista de
   * precios corresponde; eso lo resuelve IPricingResolver en el backend (Customer →
   * CompanyDefault → PVP). */
  get: (itemId: string, customerId?: string, packagingLevelId?: string | null) =>
    apiGet<SalesItemPricingDto>(`${BASE}/items/${itemId}/pricing`, {
      params: {
        ...(customerId ? { customerId } : {}),
        ...(packagingLevelId ? { packagingLevelId } : {}),
      },
    }),
};
