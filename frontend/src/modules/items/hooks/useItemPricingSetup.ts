import { useCallback, useEffect, useRef, useState } from "react";
import { todayIso } from "../../../lib/formatters/dateFormatters";
import { formatApiRequestError } from "../../lib/apiError";
import {
  presentationPricingFacade,
  type PresentationPriceDto,
} from "../../pricing/facades/presentationPricingFacade";
import { priceListLookupFacade } from "../../pricing/facades/priceListLookupFacade";
import { companyProfileLookupFacade } from "../../configuracion/empresa/facades/companyProfileLookupFacade";
import { itemService } from "../api/itemService";

export type ItemPriceList = {
  id: string;
  code: string;
  name: string;
  currencyCode: string;
  inForce: boolean;
};

type Setup = {
  /** Listas activas de la empresa; vacío sin permiso para ver precios. */
  lists: ItemPriceList[];
  /** Asignaciones y precios guardados; vacíos para un ítem en creación. */
  assignedIds: string[];
  prices: PresentationPriceDto[];
  /** Moneda de los precios sin lista: la de la lista predeterminada o la de la empresa, como en el precio base. */
  currencyCode: string;
};

/** Lectura única de listas, asignaciones y precios por presentación. Recargarla no toca el formulario del ítem. */
export function useItemPricingSetup(itemId: string | undefined, canViewLists: boolean) {
  const [setup, setSetup] = useState<Setup | null>(null);
  const [error, setError] = useState<string | null>(null);
  const latest = useRef(0);

  const reload = useCallback(async () => {
    const request = ++latest.current;
    try {
      const [lists, assignedIds, prices, company] = await Promise.all([
        canViewLists ? priceListLookupFacade.list(true) : [],
        canViewLists && itemId ? itemService.getPriceLists(itemId) : [],
        itemId ? presentationPricingFacade.list(itemId) : [],
        companyProfileLookupFacade.getProfile().catch(() => null),
      ]);
      if (request !== latest.current) return;
      const today = todayIso();
      setSetup({
        lists: lists.map((l) => ({
          id: l.id,
          code: l.code,
          name: l.name,
          currencyCode: l.currencyCode,
          inForce: (!l.validFrom || l.validFrom <= today) && (!l.validUntil || l.validUntil >= today),
        })),
        assignedIds,
        prices,
        currencyCode: lists.find((l) => l.isDefault)?.currencyCode ?? company?.currencyCode ?? "",
      });
      setError(null);
    } catch (err) {
      if (request !== latest.current) return;
      setError(formatApiRequestError(err, { generic: "No se pudieron cargar los precios del ítem." }));
    }
  }, [itemId, canViewLists]);

  useEffect(() => {
    const requests = latest;
    void reload();
    return () => {
      requests.current++;
    };
  }, [reload]);

  return { setup, error, reload };
}
