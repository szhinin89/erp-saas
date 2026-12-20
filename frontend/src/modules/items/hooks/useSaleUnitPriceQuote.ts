import { useServerCalculation } from "../../../hooks/useServerCalculation";
import { formatApiRequestError, readApiErrorMessage } from "../../lib/apiError";
import { itemService, type SaleUnitPriceQuoteLine } from "../api/itemService";

/**
 * ADR-053 — cotización oficial del precio de venta de una unidad, calculada por el servidor con el
 * motor fiscal de la factura (null = nada que cotizar). Única entrada de Productos al cálculo; el
 * cliente no aplica fórmulas fiscales.
 */
export function useSaleUnitPriceQuote(line: SaleUnitPriceQuoteLine | null) {
  return useServerCalculation(line, quoteOne, formatQuoteError);
}

/**
 * Cotización de varias líneas en una sola solicitud (alta de productos desde Compras): una respuesta
 * por línea, en el mismo orden.
 */
export function useSaleUnitPriceQuotes(lines: SaleUnitPriceQuoteLine[] | null) {
  return useServerCalculation(lines && lines.length > 0 ? lines : null, itemService.quoteSalePrices, formatQuoteError);
}

const quoteOne = async (line: SaleUnitPriceQuoteLine) => (await itemService.quoteSalePrices([line]))[0];

const formatQuoteError = (err: unknown) =>
  readApiErrorMessage(err) ??
  formatApiRequestError(err, { generic: "No se pudo calcular el precio final." });
