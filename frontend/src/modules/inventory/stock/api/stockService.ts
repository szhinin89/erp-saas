import { apiGet } from "../../../lib/apiEnvelope";
import type { DecimalText } from "../../../../lib/sanitizers";

export type CurrentStockDto = {
  id: string;
  itemId: string;
  warehouseId: string;
  quantity: DecimalText;
  reservedQuantity: DecimalText;
  availableQuantity: DecimalText;
  totalStockValue: number;
  averageCost: number;
  lastUpdatedAt: string;
};

export type StockMovementDto = {
  id: string;
  itemId: string;
  warehouseId: string;
  movementType: number;
  movementTypeName: string;
  quantity: DecimalText;
  uomCode: string;
  previousQuantity: DecimalText;
  resultQuantity: DecimalText;
  sequenceNumber: number;
  unitCost: number | null;
  totalCost: number | null;
  runningAverageCost: number;
  runningStockValue: number;
  effectiveDate: string;
  reference: string | null;
  sourceDocId: string | null;
  sourceDocType: string | null;
  createdBy: string;
  createdAt: string;
  createdByName: string | null;
};

export type AggregatedStockDto = {
  itemId: string;
  totalQuantity: DecimalText;
  totalStockValue: number;
  averageCost: number;
};

export type ItemWarehouseAvailabilityDto = {
  warehouseId: string;
  warehouseName: string;
  available: DecimalText;
  reserved: DecimalText;
  canSell: boolean;
};

export type StockReportStatus = "SinStock" | "Bajo" | "Disponible";

export type StockReportRowDto = {
  productId: string;
  sku: string;
  productName: string;
  warehouseId: string;
  warehouseName: string;
  quantity: DecimalText;
  reservedQuantity: DecimalText;
  availableQuantity: DecimalText;
  averageCost: number;
  stockValue: number;
  status: StockReportStatus;
};

/**
 * ACCOUNTING-12B — venta con costo de ventas pendiente (`SaleCostObligation`). Solo lectura: la
 * regularización es automática cuando el producto recibe costo válido (compra, ajuste, carga inicial).
 */
export type PendingSaleCostDto = {
  obligationId: string;
  invoiceId: string;
  invoiceNumber: string | null;
  issueDate: string | null;
  invoiceLineId: string;
  productId: string;
  itemSku: string | null;
  itemName: string | null;
  warehouseId: string;
  warehouseName: string | null;
  pendingQuantity: DecimalText;
  provisionalUnitCost: number | null;
  status: "Provisional" | "CostPending";
};

const BASE = "/api/v1/inventory/stock";

export const stockService = {
  getStock: (itemId?: string, warehouseId?: string) => {
    const params = new URLSearchParams();
    if (itemId) params.set("itemId", itemId);
    if (warehouseId) params.set("warehouseId", warehouseId);
    return apiGet<CurrentStockDto[]>(`${BASE}?${params}`);
  },

  getMovements: (
    itemId: string,
    warehouseId: string,
    from?: string,
    to?: string,
  ) => {
    const params = new URLSearchParams({ itemId, warehouseId });
    if (from) params.set("from", from);
    if (to) params.set("to", to);
    return apiGet<StockMovementDto[]>(`${BASE}/movements?${params}`);
  },

  getAggregated: (itemId: string) =>
    apiGet<AggregatedStockDto>(`${BASE}/aggregated/${itemId}`),

  getWarehouseAvailability: (itemId: string) =>
    apiGet<ItemWarehouseAvailabilityDto[]>(
      `${BASE}/items/${itemId}/warehouse-availability`,
    ),

  getPendingCosts: () => apiGet<PendingSaleCostDto[]>(`${BASE}/costs/pending`),

  /** Reporte básico de stock actual por bodega. */
  getReport: (warehouseId?: string, search?: string) => {
    const params = new URLSearchParams();
    if (warehouseId) params.set("warehouseId", warehouseId);
    if (search?.trim()) params.set("search", search.trim());
    const qs = params.toString();
    const url = qs ? `${BASE}/report?${qs}` : `${BASE}/report`;
    return apiGet<StockReportRowDto[]>(url);
  },
};
