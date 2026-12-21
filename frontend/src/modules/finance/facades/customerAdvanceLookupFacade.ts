import {
  customerAdvanceService,
  type CustomerAdvanceListItemDto,
} from "../api/customerAdvanceService";

export type { CustomerAdvanceListItemDto };

/** Tope de anticipos vigentes de un cliente que se ofrecen al liquidar una venta. */
const USABLE_PAGE_SIZE = 100;

/**
 * customerAdvanceLookupFacade — superficie read-only de Anticipos para Ventas (B04): anticipos
 * vigentes del cliente con saldo utilizable. El servidor decide el saldo utilizable; Ventas solo lo
 * presenta y la confirmación de la factura lo revalida.
 */
export const customerAdvanceLookupFacade = {
  listUsable: async (customerId: string): Promise<CustomerAdvanceListItemDto[]> => {
    const page = await customerAdvanceService.list(1, USABLE_PAGE_SIZE, {
      customerId,
      status: "Confirmed",
    });
    return page.items.filter((a) => a.usableAmount > 0);
  },
};
