import {
  calcMarginAmount,
  calcMarginPercent,
  calcMarkupPercent,
} from "./margin";

/**
 * Desglose del precio de venta de una unidad a partir de la cotización oficial del servidor
 * (ADR-053, `POST /api/v1/items/sale-price-quote`). `BaseSalePrice` se guarda siempre sin impuestos
 * (por unidad base); el precio final con impuestos lo calcula el backend con el motor fiscal de la
 * factura. Aquí no se aplica ninguna fórmula fiscal: solo la utilidad comercial contra el costo.
 */
export interface SalePriceBreakdown {
  /** `BaseSalePrice` persistible: sin impuestos, en la precisión de precios de la empresa. */
  net: number;
  /** Impuestos de una unidad (IVA, ICE e IRBPNR) según la cotización oficial. */
  vatAmount: number;
  /** Precio final oficial que resulta del precio sin impuestos — lo que realmente se cobrará. */
  effectiveGross: number;
  /** El precio final ingresado no es alcanzable con la precisión de precios configurada. */
  differs: boolean;
  /** Utilidad, margen sobre precio y recargo sobre costo; `null` sin costo positivo. */
  profit: number | null;
  marginPct: number | null;
  markupPct: number | null;
}

/** Cotización oficial de una unidad, tal como la entrega el servidor. */
export interface SaleUnitQuote {
  unitPrice: number;
  totalTax: number;
  total: number;
  representable: boolean;
}

export function salePriceFromQuote(
  quote: SaleUnitQuote,
  unitCost: number | null,
): SalePriceBreakdown {
  const hasCost = unitCost != null && unitCost > 0;
  return {
    net: quote.unitPrice,
    vatAmount: quote.totalTax,
    effectiveGross: quote.total,
    differs: !quote.representable,
    profit: hasCost ? calcMarginAmount(unitCost, quote.unitPrice) : null,
    marginPct: hasCost ? calcMarginPercent(unitCost, quote.unitPrice) : null,
    markupPct: hasCost ? calcMarkupPercent(unitCost, quote.unitPrice) : null,
  };
}
