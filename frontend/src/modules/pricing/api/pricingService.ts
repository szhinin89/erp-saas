import {
  apiGet,
  apiPatch,
  apiPost,
  apiPut,
  apiDelete,
} from "../../lib/apiEnvelope";
import { formatMoney } from "../../../lib/sanitizers";

const BASE = "/api/v1/pricing";

// ── DTOs ─────────────────────────────────────────────────────────────────

export interface PriceListDto {
  id: string;
  code: string;
  name: string;
  currencyCode: string;
  isDefault: boolean;
  validFrom: string | null;
  validUntil: string | null;
  ruleType: string | null;
  ruleValue: number | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
}

/** Excepción de precio (PricingRule) — CRUD crudo, RuleType/RuleValue son correctos aquí porque
 *  es lo que se está editando. Para "por qué se resolvió este precio" ver PricingRuleSummaryDto.
 *  No soporta pricing por variante — ver PricingRule.cs (retirado deliberadamente, auditoría
 *  de cierre 2026-07-07). */
export interface PricingRuleDto {
  id: string;
  priceListId: string;
  itemId: string;
  ruleType: string;
  ruleValue: number;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
  /** Auditoría de dominio (PricingRuleAudit vía IAuditReader) — no UserActivity. */
  lastModifiedAt: string | null;
  lastModifiedByName: string | null;
}

export interface SetPricingRulePayload {
  priceListId: string;
  itemId: string;
  ruleType: string;
  ruleValue: number;
}

export interface EnablePricingRulePayload {
  priceListId: string;
  itemId: string;
}

/** Espejo de PricingRuleSetStatus (backend) — nunca se infiere en el cliente. */
export type PricingRuleSetStatus =
  "Created" | "AlreadyActive" | "ExistsInactive";

/** Resultado de pricingRuleService.set — "ExistsInactive" exige confirmación explícita del
 *  usuario antes de reactivar (ver pricingRuleService.enable); nunca se reactiva sola.
 *  existingRuleType/existingRuleValue solo vienen poblados cuando status es "ExistsInactive" —
 *  permiten mostrar el valor de la excepción deshabilitada antes de confirmar la reactivación. */
export interface PricingRuleSetResultDto {
  status: PricingRuleSetStatus;
  pricingRuleId: string | null;
  existingRuleType: string | null;
  existingRuleValue: number | null;
}

/** Ítem perteneciente a una PriceList — identidad + precio base únicamente (sin reglas). */
export interface PriceListAssignedItemDto {
  itemId: string;
  sku: string;
  itemName: string;
  baseSalePrice: number | null;
}

/** Cliente asignado a una PriceList — identidad + nombre para mostrar, sin datos de pricing. */
export interface PriceListCustomerDto {
  customerId: string;
  customerName: string;
  customerIdentificationNumber: string | null;
}

/** Espejo de PriceListCustomerAssignStatus (backend) — nunca se infiere en el cliente. */
export type PriceListCustomerAssignStatus =
  "Assigned" | "AlreadyActive" | "Conflict" | "Switched";

/** Resultado de priceListCustomerService.assign — "Conflict" exige confirmación explícita del
 *  usuario antes de reintentar con confirmSwitch=true (ver PriceListCustomersTab); nunca se
 *  cambia de lista en silencio. conflictingPriceListId/Name solo vienen poblados cuando status
 *  es "Conflict". */
export interface PriceListCustomerAssignResultDto {
  status: PriceListCustomerAssignStatus;
  conflictingPriceListId: string | null;
  conflictingPriceListName: string | null;
}

/** Espejo de PriceSource (backend) — de dónde proviene el precio resuelto de un ítem en una lista. */
export type PriceSource = "BasePrice" | "GeneralRule" | "Exception";

/** Espejo de PricingRuleSummaryDto (backend) — nunca se recalcula en el cliente. */
export interface PricingRuleSummaryDto {
  source: PriceSource;
  type: string | null;
  value: number | null;
  description: string;
}

// ── Payloads ─────────────────────────────────────────────────────────────

export interface CreatePriceListPayload {
  code: string;
  name: string;
  currencyCode: string;
  isDefault: boolean;
  validFrom?: string | null;
  validUntil?: string | null;
  ruleType?: string | null;
  ruleValue?: number | null;
}

export interface UpdatePriceListPayload {
  id: string;
  name: string;
  currencyCode: string;
  isDefault: boolean;
  validFrom?: string | null;
  validUntil?: string | null;
  ruleType?: string | null;
  ruleValue?: number | null;
}

// ── Regla general (mapeo UI ↔ PricingRuleType del backend) ────────────────
// Los `value` deben coincidir exactamente con los nombres del enum PricingRuleType
// (serializado como string vía JsonStringEnumConverter) — no traducir ni renombrar.

export const RULE_TYPE_OPTIONS = [
  { value: "", label: "Ninguna" },
  { value: "PercentDiscount", label: "Descuento %" },
  { value: "PercentMarkup", label: "Recargo %" },
  { value: "FixedAdjustment", label: "Ajuste fijo" },
  { value: "FixedPrice", label: "Precio fijo" },
] as const;

const CURRENCY_SYMBOLS: Record<string, string> = {
  USD: "$",
  EUR: "€",
  GBP: "£",
};

function currencySymbol(code: string): string {
  return CURRENCY_SYMBOLS[code] ?? code;
}

/**
 * ZH-DESIGN-SYSTEM-PRECISION-06 — escalas del texto de una regla, resueltas por el caller React
 * (`usePrecisionDecimals("percentage" | "salesUnitPrice")`): utilidad pura, no lee la policy.
 */
export type RuleValueScales = {
  percentageDecimals: number;
  salesUnitPriceDecimals: number;
};

/** Texto orientado al usuario para la columna "Regla General" del listado. */
export function formatRuleGeneral(
  ruleType: string | null,
  ruleValue: number | null,
  currencyCode: string,
  scales: RuleValueScales,
  translate?: (key: string, params?: Record<string, string | number>) => string,
): string {
  // Porcentajes → percentage; precio fijo/ajuste unitario → salesUnitPrice.
  const pct = (v: number) => formatMoney(v, scales.percentageDecimals);
  const unit = (v: number) => formatMoney(v, scales.salesUnitPriceDecimals);
  if (translate) {
    if (!ruleType || ruleValue == null) return translate("pricing.ux.rule.none");
    const isPercent = ruleType === "PercentDiscount" || ruleType === "PercentMarkup";
    const value = isPercent ? pct(ruleValue)
      : ruleType === "FixedPrice" ? `${currencyCode} ${unit(ruleValue)}`
      : ruleType === "FixedAdjustment" ? `${ruleValue >= 0 ? "+" : ""}${unit(ruleValue)}`
      : ruleValue;
    return translate(`pricing.ux.rule.${ruleType}`, { value });
  }
  if (!ruleType || ruleValue == null) return "Sin regla";
  switch (ruleType) {
    case "PercentDiscount":
      return `Descuento ${pct(ruleValue)}%`;
    case "PercentMarkup":
      return `Recargo ${pct(ruleValue)}%`;
    case "FixedPrice":
      return `Precio fijo ${currencySymbol(currencyCode)}${unit(ruleValue)}`;
    case "FixedAdjustment":
      return `Ajuste ${ruleValue >= 0 ? "+" : ""}${unit(ruleValue)}`;
    default:
      return "Sin regla";
  }
}

// ── Services ─────────────────────────────────────────────────────────────

export const priceListService = {
  list: (isActive?: boolean, search?: string) => {
    const params = new URLSearchParams();
    if (isActive !== undefined) params.set("isActive", String(isActive));
    if (search?.trim()) params.set("search", search.trim());
    const qs = params.toString();
    return apiGet<PriceListDto[]>(`${BASE}/price-lists${qs ? `?${qs}` : ""}`);
  },
  getById: (id: string) => apiGet<PriceListDto>(`${BASE}/price-lists/${id}`),
  create: (p: CreatePriceListPayload) =>
    apiPost<PriceListDto>(`${BASE}/price-lists`, p),
  update: (id: string, p: UpdatePriceListPayload) =>
    apiPut<PriceListDto>(`${BASE}/price-lists/${id}`, p),
  enable: (id: string) => apiPatch<boolean>(`${BASE}/price-lists/${id}/enable`),
  disable: (id: string) =>
    apiPatch<boolean>(`${BASE}/price-lists/${id}/disable`),
  /**
   * PATCH set-default (API conservada). Configuración → Ventas ya no lo usa: guarda la lista junto
   * con sus preferencias en un único PUT transaccional (orgConfigService.upsertCompanyInvoiceDefaults).
   */
  setDefault: (id: string) =>
    apiPatch<PriceListDto>(`${BASE}/price-lists/${id}/set-default`),
  /** Responsabilidad única: qué ítems pertenecen a esta lista (sin reglas ni excepciones). */
  getAssignedItems: (id: string) =>
    apiGet<PriceListAssignedItemDto[]>(
      `${BASE}/price-lists/${id}/assigned-items`,
    ),
};

/** PRICING-CUSTOMER-PRICE-LIST-ADMIN-05B — administración de clientes por lista de precios.
 *  Todavía no consumido por Sales; solo /products/pricing → tab "Clientes de la lista". */
export const priceListCustomerService = {
  list: (priceListId: string) =>
    apiGet<PriceListCustomerDto[]>(
      `${BASE}/price-lists/${priceListId}/customers`,
    ),
  /** Si status="Conflict", no se escribió nada — reintentar con confirmSwitch=true tras
   *  confirmación explícita del usuario para completar el cambio de lista. */
  assign: (priceListId: string, customerId: string, confirmSwitch = false) =>
    apiPost<PriceListCustomerAssignResultDto>(
      `${BASE}/price-lists/${priceListId}/customers`,
      { customerId, confirmSwitch },
    ),
  remove: (priceListId: string, customerId: string) =>
    apiDelete<boolean>(
      `${BASE}/price-lists/${priceListId}/customers/${customerId}`,
    ),
};

/** Administración de excepciones (PricingRule) por ítem dentro de una PriceList. */
export const pricingRuleService = {
  /** Trae las excepciones de una lista o de un ítem — exactamente uno de los dos parámetros. */
  list: (priceListId?: string, itemId?: string) => {
    const params = new URLSearchParams();
    if (priceListId) params.set("priceListId", priceListId);
    if (itemId) params.set("itemId", itemId);
    return apiGet<PricingRuleDto[]>(
      `${BASE}/pricing-rules?${params.toString()}`,
    );
  },
  /**
   * Crea una excepción nueva o actualiza el valor de una ya activa. Si ya existe una
   * deshabilitada con la misma clave, NO la reactiva sola — devuelve status="ExistsInactive"
   * para que la UI pida confirmación y llame a `enable`.
   */
  set: (p: SetPricingRulePayload) =>
    apiPost<PricingRuleSetResultDto>(`${BASE}/pricing-rules`, p),
  /** Reactivación explícita — único camino oficial para volver a activar una excepción deshabilitada. */
  enable: (p: EnablePricingRulePayload) =>
    apiPost<PricingRuleDto>(`${BASE}/pricing-rules/enable`, p),
  remove: (id: string) => apiDelete<boolean>(`${BASE}/pricing-rules/${id}`),
};

const simulationUrl = (itemId: string | null) =>
  itemId ? `/api/v1/items/${itemId}/pricing-simulation` : "/api/v1/items/pricing-simulation-preview";

export interface ListPriceSimulationRowDto {
  priceListId: string;
  netPrice: number;
  ruleSummary: PricingRuleSummaryDto;
}

/** Existing read-only simulation; prices and draft precedence are resolved by the backend. */
export const pricingSimulationService = {
  simulate: (itemId: string, exceptionPreview?: SetPricingRulePayload) =>
    apiPost<ListPriceSimulationRowDto[]>(
      `/api/v1/items/${itemId}/pricing-simulation`, { exceptionPreview }),
  /** Precio efectivo por unidad en cada lista activa y vigente; sin itemId, con las reglas generales de las listas. */
  simulateLists: (itemId: string | null, baseSalePrice: number) =>
    apiPost<ListPriceSimulationRowDto[]>(simulationUrl(itemId), { baseSalePrice }),
  /** Sin itemId simula un ítem en creación: `conversionFactor` y `taxes` describen lo aún no guardado. */
  simulatePresentation: (itemId: string | null, request: PresentationSimulationRequest) =>
    apiPost<PresentationSimulationRowDto[]>(
      simulationUrl(itemId),
      request,
    ),
};

// ── Precios independientes por presentación (ADR-021) ─────────────────────

/** Precio neto de la presentación completa; `priceListId` null = precio general. */
export interface PresentationPriceDto {
  id: string;
  itemId: string;
  packagingLevelId: string;
  priceListId: string | null;
  price: number;
  isActive: boolean;
  rowVersion: number;
  createdAt: string;
  lastModifiedAt: string;
  lastModifiedByName: string | null;
}

/** Espejo de PresentationPriceOrigin (backend): nivel de la precedencia que determinó el precio. */
export type PresentationPriceOrigin =
  | "ListPresentationPrice"
  | "ItemRule"
  | "ListGeneralRule"
  | "GeneralPresentationPrice"
  | "ProportionalBasePrice";

/** Valores en edición; lo omitido usa lo guardado y `price: null` simula que no hay precio activo. */
export interface PresentationSimulationRequest {
  baseSalePrice: number;
  maxDiscountPercent: number | null;
  /** Sin descuento máximo del producto; en false, un `maxDiscountPercent` nulo conserva el guardado. */
  clearMaxDiscountPercent: boolean;
  presentation: {
    packagingLevelId: string | null;
    conversionFactor: number | null;
    generalPrice?: { price: number | null };
    listPrices?: { priceListId: string; price: number | null }[];
    discountPercent: number | null;
    taxes: { vatCode: string; iceCode: string | null; irbpnrCode: string | null };
  };
}

export interface PresentationSaleSimulationDto {
  discountPercent: number;
  netPrice: number;
  vatAmount: number;
  iceAmount: number;
  irbpnrAmount: number;
  totalTax: number;
  total: number;
  /** null si el ítem aún no existe o no tiene existencias. */
  cost: number | null;
  marginAmount: number | null;
  /** null sin costo o con precio cero. */
  marginPercent: number | null;
  marginStatus: string | null;
}

/** `priceListId` null = precio sin lista. */
export interface PresentationSimulationRowDto {
  priceListId: string | null;
  priceListName: string;
  currencyCode: string;
  presentation: {
    conversionFactor: number;
    origin: PresentationPriceOrigin;
    ruleDescription: string | null;
    generalPresentationPrice: number | null;
    normal: PresentationSaleSimulationDto;
    discounted: PresentationSaleSimulationDto | null;
  };
}

/** Presentación de un ítem en creación; `key` es la clave temporal del borrador. */
export interface DraftPresentationInput {
  key: string;
  conversionFactor: number;
  generalPrice: number | null;
}

/** Precio que rige sin lista; `key` = id de la presentación guardada o clave del borrador. */
export interface GeneralPresentationPriceDto {
  key: string;
  conversionFactor: number;
  netPrice: number;
  origin: PresentationPriceOrigin;
}

const presentationPricesUrl = (itemId: string) => `/api/v1/items/${itemId}/presentation-prices`;

export const presentationPriceService = {
  list: (itemId: string) => apiGet<PresentationPriceDto[]>(presentationPricesUrl(itemId)),
  /** Precio general de varias presentaciones guardadas en una sola consulta. */
  general: (itemId: string, p: { baseSalePrice: number; packagingLevelIds: string[] }) =>
    apiPost<GeneralPresentationPriceDto[]>(`/api/v1/items/${itemId}/general-presentation-prices`, p),
  generalPreview: (p: { baseSalePrice: number; presentations: DraftPresentationInput[] }) =>
    apiPost<GeneralPresentationPriceDto[]>("/api/v1/items/general-presentation-prices-preview", p),
  create: (itemId: string, p: { packagingLevelId: string; priceListId: string | null; price: number }) =>
    apiPost<PresentationPriceDto>(presentationPricesUrl(itemId), p),
  update: (itemId: string, id: string, p: { price: number; rowVersion: number }) =>
    apiPut<PresentationPriceDto>(`${presentationPricesUrl(itemId)}/${id}`, p),
  setActive: (itemId: string, id: string, p: { isActive: boolean; rowVersion: number }) =>
    apiPatch<PresentationPriceDto>(`${presentationPricesUrl(itemId)}/${id}`, p),
};
