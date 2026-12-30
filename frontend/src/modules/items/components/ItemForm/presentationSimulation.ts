import { formatApiRequestError } from "../../../lib/apiError";
import {
  presentationPricingFacade,
  type PresentationSimulationRequest,
} from "../../../pricing/facades/presentationPricingFacade";
import { useRetryableCalculation } from "../../hooks/useRetryableCalculation";
import type { ItemPackagingLevelDto } from "../../../../types/items";

/** Presentación en consulta, con los valores de su editor. */
export type PresentationOption = {
  /** null = aún no guardada (ni en el borrador del alta): solo admite el precio automático. */
  id: string | null;
  factor: number;
  /** Factor guardado; si difiere del que se edita, se simula el editado. */
  savedFactor: number | null;
  isBase: boolean;
};

/** Precio en edición; `price` null = volver a automático. */
export type PendingPrice = { priceListId: string | null; price: number | null };

/** Precio independiente guardado (con `rowVersion`) o en el borrador del alta. */
export type PriceEntry = {
  id: string | null;
  presentationId: string;
  priceListId: string | null;
  price: number;
  isActive: boolean;
  rowVersion: number;
};

export type PricingListOption = {
  id: string;
  name: string;
  currencyCode: string;
  /** Vigente hoy: solo entonces interviene en el precio y admite simulación. */
  inForce: boolean;
};

/** Valores del formulario que afectan el precio, guardados o no. */
export type SaleValues = {
  basePrice: number | null;
  maxDiscountPercent: number | null;
  vatCode: string;
  iceCode: string | null;
  irbpnrCode: string | null;
};

type SimulationCall = {
  itemId: string | null;
  /** Identifica lo guardado: al cambiar, un resultado anterior deja de ser vigente aunque la solicitud sea igual. */
  revision: string;
  request: PresentationSimulationRequest;
};

/**
 * Solicitud de simulación. Para un ítem guardado viaja solo lo que está en edición (el resto lo lee el
 * servidor); para uno en creación, todo el borrador. Null si faltan el precio base o el IVA.
 */
export function buildSimulation({
  itemId,
  sale,
  presentation,
  lists,
  entries,
  pending,
}: {
  itemId: string | undefined;
  sale: SaleValues;
  presentation: PresentationOption;
  lists: PricingListOption[];
  entries: PriceEntry[];
  /** Precios en edición, aún sin guardar. */
  pending: PendingPrice[];
}): SimulationCall | null {
  if (sale.basePrice === null || !sale.vatCode) return null;
  const own = entries.filter((e) => e.presentationId === presentation.id);
  const values = new Map<string | null, number | null>();
  if (!presentation.isBase) {
    if (!itemId) for (const e of own) if (e.isActive) values.set(e.priceListId, e.price);
    for (const p of pending) values.set(p.priceListId, p.price);
  }
  const general = values.get(null);
  const listPrices = lists
    .filter((l) => l.inForce && values.has(l.id))
    .map((l) => ({ priceListId: l.id, price: values.get(l.id)! }));
  return {
    itemId: itemId ?? null,
    revision: itemId
      ? JSON.stringify([
          presentation.factor,
          lists.map((l) => l.id),
          own.map((e) => [e.priceListId, e.isActive, e.price, e.rowVersion]),
        ])
      : "",
    request: {
      baseSalePrice: sale.basePrice,
      maxDiscountPercent: sale.maxDiscountPercent,
      clearMaxDiscountPercent: sale.maxDiscountPercent === null,
      presentation: {
        packagingLevelId: itemId ? presentation.id : null,
        conversionFactor:
          presentation.isBase || (itemId && presentation.factor === presentation.savedFactor)
            ? null
            : presentation.factor,
        ...(general !== undefined && { generalPrice: { price: general } }),
        ...(listPrices.length > 0 && { listPrices }),
        discountPercent: null,
        taxes: { vatCode: sale.vatCode, iceCode: sale.iceCode, irbpnrCode: sale.irbpnrCode },
      },
    },
  };
}

/** Simulación oficial (precio, impuestos y rentabilidad del servidor); descarta respuestas obsoletas. */
export function usePresentationSimulation(call: SimulationCall | null) {
  return useRetryableCalculation(call, simulate, formatSimulationError);
}

const simulate = ({ itemId, request }: SimulationCall) =>
  presentationPricingFacade.simulate(itemId, request);

const formatSimulationError = (err: unknown) =>
  formatApiRequestError(err, { generic: "No se pudo simular el precio." });

type GeneralPricesCall = {
  itemId: string | null;
  baseSalePrice: number;
  /** Presentaciones activas; `generalPrice` = precio propio activo. */
  presentations: { key: string; conversionFactor: number; generalPrice: number | null }[];
  /** Versiones guardadas de los precios generales: al cambiar, el resultado anterior deja de ser vigente. */
  revision: [string, number][];
};

/** Consulta agrupada del precio general de todas las presentaciones. Null sin precio base. */
export function buildGeneralPrices(
  itemId: string | undefined,
  basePrice: number | null,
  levels: ItemPackagingLevelDto[],
  entries: PriceEntry[],
): GeneralPricesCall | null {
  const active = levels.filter((l) => l.isActive);
  if (basePrice === null || active.length === 0) return null;
  const own = entries.filter((e) => e.priceListId === null && e.isActive);
  return {
    itemId: itemId ?? null,
    baseSalePrice: basePrice,
    presentations: active.map((l) => ({
      key: l.id,
      conversionFactor: l.baseQuantity,
      generalPrice: own.find((e) => e.presentationId === l.id)?.price ?? null,
    })),
    revision: own.map((e) => [e.presentationId, e.rowVersion]),
  };
}

export function useGeneralPrices(call: GeneralPricesCall | null) {
  return useRetryableCalculation(call, fetchGeneralPrices, formatGeneralPricesError);
}

const fetchGeneralPrices = ({ itemId, baseSalePrice, presentations }: GeneralPricesCall) =>
  itemId
    ? presentationPricingFacade.general(itemId, { baseSalePrice, packagingLevelIds: presentations.map((p) => p.key) })
    : presentationPricingFacade.generalPreview({ baseSalePrice, presentations });

const formatGeneralPricesError = (err: unknown) =>
  formatApiRequestError(err, { generic: "No se pudieron consultar los precios de venta de las presentaciones." });
