import { useServerCalculation } from "../../../../hooks/useServerCalculation";
import { formatApiRequestError } from "../../../lib/apiError";
import {
  presentationPricingFacade,
  type PresentationSimulationRequest,
} from "../../../pricing/facades/presentationPricingFacade";

/** Presentación consultable; `id` null = unidad base de un ítem sin presentaciones. */
export type PresentationOption = {
  id: string | null;
  name: string;
  factor: number;
  isBase: boolean;
};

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
  /** Precio que se está escribiendo, aún sin guardar. */
  pending: { priceListId: string | null; price: number } | null;
}): SimulationCall | null {
  if (sale.basePrice === null || !sale.vatCode) return null;
  const own = entries.filter((e) => e.presentationId === presentation.id);
  const values = new Map<string | null, number>();
  if (!presentation.isBase) {
    if (!itemId) for (const e of own) if (e.isActive) values.set(e.priceListId, e.price);
    if (pending) values.set(pending.priceListId, pending.price);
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
        conversionFactor: itemId || presentation.isBase ? null : presentation.factor,
        ...(general !== undefined && { generalPrice: { price: general } }),
        ...(listPrices.length > 0 && { listPrices }),
        discountPercent: null,
        taxes: { vatCode: sale.vatCode, iceCode: sale.iceCode, irbpnrCode: sale.irbpnrCode },
      },
    },
  };
}

/** La misma presentación sin precio general: la fila sin lista es su precio proporcional. */
export function withoutGeneralPrice(call: SimulationCall): SimulationCall {
  const { listPrices: _listPrices, ...presentation } = call.request.presentation;
  return {
    ...call,
    request: { ...call.request, presentation: { ...presentation, generalPrice: { price: null } } },
  };
}

export function withDiscount(call: SimulationCall, discountPercent: number): SimulationCall {
  return {
    ...call,
    request: { ...call.request, presentation: { ...call.request.presentation, discountPercent } },
  };
}

/** Simulación oficial (precio, impuestos y rentabilidad del servidor); descarta respuestas obsoletas. */
export function usePresentationSimulation(call: SimulationCall | null) {
  return useServerCalculation(call, simulate, formatSimulationError);
}

const simulate = ({ itemId, request }: SimulationCall) =>
  presentationPricingFacade.simulate(itemId, request);

const formatSimulationError = (err: unknown) =>
  formatApiRequestError(err, { generic: "No se pudo simular el precio." });
