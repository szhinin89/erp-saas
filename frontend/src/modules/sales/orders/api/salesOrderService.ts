import { apiGet, apiPost, apiPut } from "../../../lib/apiEnvelope";
import type { DecimalText } from "../../../../lib/sanitizers";
import type { InvoiceItemSearchResultDto } from "../../api/invoiceItemSearchService";
import type { SalesItemPricingDto } from "../../api/salesItemPricingService";

/** Ruta de la pantalla «Gestión de Ventas» (Órdenes de Pedido). */
export const SALES_ORDERS_ROUTE = "/sales/orders";
/** Consulta explícita del listado: la ruta base sin `view` abre el alta a quien puede crear. */
export const SALES_ORDERS_LIST_ROUTE = `${SALES_ORDERS_ROUTE}?view=list`;

/** Permisos propios de pedidos: ninguno concede Facturación ni se concede desde ella. */
export const SALES_ORDER_PERMISSIONS = {
  view: "sales.orders.view",
  create: "sales.orders.create",
  update: "sales.orders.update",
  invoice: "sales.orders.invoice",
  release: "sales.orders.selection.release",
} as const;

/** Permisos oficiales de Facturación: facturar o abrir la factura de un pedido también los exige. */
export const SALES_BILLING_PERMISSIONS = { view: "sales.view", create: "sales.create" } as const;

/** Situación derivada de la factura real: un borrador nunca es «facturado». */
export interface SalesOrderBillingDto {
  state: "None" | "Draft" | "Invoiced" | "Annulled";
  invoiceId: string | null;
  invoiceNumber: string | null;
  canEdit: boolean;
  canCancel: boolean;
  /** Estado operativo único, derivado solo por el servidor; la interfaz lo presenta. */
  operationalState: "NotInvoiced" | "InvoicingInProgress" | "Invoiced" | "Cancelled";
}

export interface SalesOrderInvoiceLinkDto {
  invoiceId: string;
  invoiceNumber: string;
  issueDate: string;
  invoiceStatus: "Draft" | "Authorized" | "Cancelled";
  linkState: "Active" | "Released" | "InvoiceCancelled";
  linkedAtUtc: string;
  closedAtUtc: string | null;
  closeReason: string | null;
}

export interface SalesOrderInvoicesDto {
  billing: SalesOrderBillingDto;
  links: SalesOrderInvoiceLinkDto[];
}

export interface SalesOrderInvoicePreviewDto {
  orderTotals: SalesOrderTotalsDto;
  currentTotals: SalesOrderTotalsDto;
  hasDifferences: boolean;
  confirmationToken: string;
}

export interface SalesInvoiceOrderOriginDto {
  orderId: string;
  orderNumber: string;
  released: boolean;
}

export interface SalesOrderStockRequestLine {
  itemId: string;
  warehouseId: string | null;
  packagingLevelId: string | null;
}

/** «Unavailable» significa que no se pudo determinar: nunca equivale a cero. */
export interface SalesOrderStockLineDto {
  status: "Available" | "NotTracked" | "Unavailable";
  quantity: number | null;
  uomCode: string | null;
  baseQuantity: DecimalText | null;
  baseUomCode: string | null;
}

export type SalesOrderStatus = "Draft" | "Cancelled";

/**
 * Impuesto exacto de una línea («2» IVA, «3» ICE, «5» IRBPNR), calculado por el servidor: base e
 * importe como texto decimal (`ExactDecimal`, ADR-053 §20).
 */
export interface SalesLineTaxDto {
  taxCode: string;
  taxRateCode: string;
  taxName: string;
  rate: number | null;
  taxableBase: DecimalText;
  taxAmount: DecimalText;
}

/** Impuesto declarado del documento por código y tarifa (totales monetarios). */
export interface SalesOrderTaxDto {
  taxCode: string;
  taxRateCode: string;
  taxName: string;
  rate: number | null;
  taxableBase: number;
  taxAmount: number;
}

export interface SalesOrderTotalsDto {
  subtotal: number;
  totalDiscount: number;
  taxableBase: number;
  totalTax: number;
  totalAmount: number;
  taxes: SalesOrderTaxDto[];
}

export interface SalesOrderCalculatedLineDto {
  discountAmount: DecimalText;
  taxableBase: DecimalText;
  taxInclusiveTotal: DecimalText;
  taxes: SalesLineTaxDto[];
  /** ADR-053 §21 — unidades base exactas de la línea, calculadas por el servidor. */
  quantityInBaseUom: DecimalText;
}

export interface SalesOrderCalculationDto {
  /** En el mismo orden de la solicitud. */
  lines: SalesOrderCalculatedLineDto[];
  totals: SalesOrderTotalsDto;
}

export interface SalesOrderCalculationRequest {
  customerId: string | null;
  lines: Omit<SalesOrderLinePayload, "id" | "warehouseId" | "notes">[];
}

export interface SalesOrderLineDto {
  id: string;
  itemId: string;
  itemSku: string | null;
  itemName: string | null;
  description: string;
  warehouseId: string | null;
  warehouseName: string | null;
  packagingLevelId: string | null;
  uomCode: string;
  baseUomCode: string;
  conversionFactor: number;
  quantity: number;
  quantityInBaseUom: DecimalText;
  unitPrice: number;
  discountPct: number;
  discountAmount: DecimalText;
  taxableBase: DecimalText;
  taxInclusiveTotal: DecimalText;
  taxes: SalesLineTaxDto[];
  vatCode: string;
  listPrice: number | null;
  priceListName: string | null;
  notes: string | null;
  /** Solo en el detalle de un borrador: presentaciones activas del ítem. */
  availablePresentations: { id: string; name: string; uomCode: string; baseQuantity: number }[];
}

export interface SalesOrderDto {
  id: string;
  orderNumber: string;
  orderDate: string;
  status: SalesOrderStatus;
  customerId: string;
  customerName: string;
  customerTaxId: string;
  paymentTermId: string;
  paymentTermName: string;
  notes: string | null;
  totals: SalesOrderTotalsDto;
  rowVersion: number;
  cancelledReason: string | null;
  cancelledAt: string | null;
  createdAt: string;
  updatedAt: string | null;
  lines: SalesOrderLineDto[];
  billing: SalesOrderBillingDto;
}

export interface SalesOrderListItemDto {
  id: string;
  orderNumber: string;
  orderDate: string;
  status: SalesOrderStatus;
  customerId: string;
  customerName: string;
  customerTaxId: string;
  lineCount: number;
  totalAmount: number;
  billing: SalesOrderBillingDto;
}

export interface SalesOrderListResponse {
  items: SalesOrderListItemDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface SalesOrderListFilters {
  search?: string;
  /** Estado operativo (`NotInvoiced`, `InvoicingInProgress`, `Invoiced`, `Cancelled`); se filtra en servidor. */
  state?: string;
  customerId?: string | null;
  fromDate?: string;
  toDate?: string;
}

export interface SalesOrderSnapshotDto {
  status: string;
  orderDate: string;
  customerName: string;
  paymentTermName: string;
  notes: string | null;
  totalAmount: number;
  subtotal: number;
  totalDiscount: number;
  taxes: SalesOrderTaxDto[];
  lines: {
    lineId: string;
    description: string;
    quantity: number;
    uomCode: string;
    unitPrice: number;
    discountPct: number;
    taxableBase: number;
    taxInclusiveTotal: number;
  }[];
}

export interface SalesOrderHistoryEntryDto {
  id: string;
  action: "Created" | "Updated" | "Cancelled" | "InvoiceLinked" | "InvoiceReleased";
  userName: string;
  occurredAtUtc: string;
  reason: string | null;
  totalAmount: number;
  previous: SalesOrderSnapshotDto | null;
  current: SalesOrderSnapshotDto | null;
}

export interface SalesOrderLinePayload {
  id: string | null;
  itemId: string;
  quantity: number;
  unitPrice: number;
  discountPct: number;
  warehouseId: string | null;
  packagingLevelId: string | null;
  description: string;
  notes: string | null;
}

export interface SalesOrderPayload {
  orderDate: string;
  customerId: string;
  paymentTermId: string;
  notes: string | null;
  lines: SalesOrderLinePayload[];
}

const BASE = "/api/v1/sales/orders";

export const salesOrderService = {
  list: (page: number, pageSize: number, filters: SalesOrderListFilters = {}) => {
    const params = new URLSearchParams();
    params.set("page", String(page));
    params.set("pageSize", String(pageSize));
    if (filters.search?.trim()) params.set("search", filters.search.trim());
    if (filters.state) params.set("state", filters.state);
    if (filters.customerId) params.set("customerId", filters.customerId);
    if (filters.fromDate) params.set("fromDate", filters.fromDate);
    if (filters.toDate) params.set("toDate", filters.toDate);
    return apiGet<SalesOrderListResponse>(`${BASE}?${params.toString()}`);
  },

  getById: (id: string) => apiGet<SalesOrderDto>(`${BASE}/${id}`),

  history: (id: string) => apiGet<SalesOrderHistoryEntryDto[]>(`${BASE}/${id}/history`),

  /** Importes e impuestos sin guardar, con las mismas reglas del guardado. */
  calculate: (payload: SalesOrderCalculationRequest) =>
    apiPost<SalesOrderCalculationDto>(`${BASE}/calculate`, payload),

  create: (payload: SalesOrderPayload & { clientRequestId: string }) =>
    apiPost<SalesOrderDto>(BASE, payload),

  update: (id: string, payload: SalesOrderPayload & { rowVersion: number }) =>
    apiPut<SalesOrderDto>(`${BASE}/${id}`, payload),

  cancel: (id: string, payload: { rowVersion: number; reason: string }) =>
    apiPost<SalesOrderDto>(`${BASE}/${id}/cancel`, payload),

  /** Existencia informativa por línea, en el mismo orden. */
  stock: (lines: SalesOrderStockRequestLine[]) =>
    apiPost<SalesOrderStockLineDto[]>(`${BASE}/stock`, { lines }),

  invoices: (id: string) => apiGet<SalesOrderInvoicesDto>(`${BASE}/${id}/invoices`),

  previewInvoice: (id: string) =>
    apiPost<SalesOrderInvoicePreviewDto>(`${BASE}/${id}/invoice-preview`, {}),

  /** Crea el borrador oficial de factura o devuelve el vigente. */
  createInvoice: (id: string, confirmationToken: string | null) =>
    apiPost<{ invoiceId: string; reused: boolean }>(`${BASE}/${id}/invoice`, {
      confirmationToken,
    }),

  releaseInvoice: (id: string, invoiceId: string, reason: string) =>
    apiPost<SalesOrderInvoicesDto>(`${BASE}/${id}/invoices/${invoiceId}/release`, { reason }),

  /** Pedido que originó una factura; null en una venta directa. */
  originByInvoice: (invoiceId: string) =>
    apiGet<SalesInvoiceOrderOriginDto | null>(`${BASE}/by-invoice/${invoiceId}`),

  /** Misma búsqueda que Ventas con la autorización de Pedidos; el servidor no envía costos. */
  searchItems: async (params: {
    q: string;
    warehouseId?: string;
    pageSize?: number;
    customerId?: string;
  }): Promise<InvoiceItemSearchResultDto[]> => {
    const found = await apiGet<Omit<InvoiceItemSearchResultDto, "averageCost">[]>(
      `${BASE}/item-search`,
      { params },
    );
    return found.map((item) => ({ ...item, averageCost: null }));
  },

  /** ADR-053 §21 — `presentationUnitPrice` es el precio de la presentación indicada (servidor). */
  itemPricing: (itemId: string, customerId?: string, packagingLevelId?: string | null, sourceUnitPrice?: number, sourcePackagingLevelId?: string | null, sourcePriceIsAutomatic = false) =>
    apiGet<SalesItemPricingDto>(`${BASE}/items/${itemId}/pricing`, {
      params: {
        ...(customerId ? { customerId } : {}),
        ...(packagingLevelId ? { packagingLevelId } : {}),
        ...(sourceUnitPrice != null ? { sourceUnitPrice, sourcePackagingLevelId: sourcePackagingLevelId ?? undefined, ...(sourcePriceIsAutomatic ? { sourcePriceIsAutomatic } : {}) } : {}),
      },
    }),
};
