/**
 * itemLookupFacade — superficie pública read-only del módulo items para
 * consumidores externos (pickers, matching, lookup en formularios de otros módulos).
 *
 * Expone únicamente búsqueda y detalle; nunca mutaciones (create/update/disable/enable/...).
 * Los módulos externos deben importar desde aquí, nunca directamente de items/api/itemService.
 */

import { itemService } from "../api/itemService";
import { getItemCodeConflicts, refreshItemCodeConflicts } from "../api/itemCodeConflicts";
export { codeConflictRevision, subscribeCodeConflicts } from "../api/itemCodeConflicts";
export type { ItemCodeCandidate, ItemCodeConflict } from "../api/itemCodeConflicts";
import type { GetItemsParams, SaleUnitPriceQuoteDto, SaleUnitPriceQuoteLine } from "../api/itemService";
export type { SaleUnitPriceQuoteDto, SaleUnitPriceQuoteLine };
/** ADR-053 — cotización oficial de varias líneas en una sola solicitud (hook con pausa y sin resultados obsoletos). */
export { useSaleUnitPriceQuotes } from "../hooks/useSaleUnitPriceQuote";
import type { GetItemsResponse, ItemDetailDto, ItemDto } from "../../../types/items";

export type { GetItemsParams, GetItemsResponse, ItemDetailDto, ItemDto };

export const itemLookupFacade = {
  codeConflicts: getItemCodeConflicts,
  refreshCodeConflicts: refreshItemCodeConflicts,
  search: (params?: GetItemsParams): Promise<GetItemsResponse> =>
    itemService.getAll(params),

  getById: (id: string): Promise<ItemDetailDto> => itemService.getById(id),
  /** ADR-053 — precio de venta oficial de una unidad por línea, calculado por el servidor. */
  quoteSalePrices: (lines: SaleUnitPriceQuoteLine[]): Promise<SaleUnitPriceQuoteDto[]> =>
    itemService.quoteSalePrices(lines),
};
