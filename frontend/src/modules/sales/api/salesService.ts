import { apiGet, apiPost, apiPut } from "../../lib/apiEnvelope";
import type { DecimalText } from "../../../lib/sanitizers";
import type { SalesOrderCalculationDto } from "../orders/api/salesOrderService";

const BASE = "/api/v1/sales";

// ── DTOs ─────────────────────────────────────────────────────────────────

export interface SalesInvoiceDetailDto {
  id: string;
  itemId: string | null;
  warehouseId: string | null;
  description: string;
  snapshotSku: string | null;
  snapshotItemName: string | null;
  packagingLevelId: string | null;
  uomCode: string;
  baseUomCode: string;
  conversionFactor: number;
  quantityInBaseUom: DecimalText;
  quantity: number;
  unitPrice: number;
  discountPct: number;
  /** ADR-053 §20 — importes exactos de la línea, como texto decimal (`ExactDecimal`). */
  discountAmount: DecimalText;
  taxableBase: DecimalText;
  vatCode: string;
  vatRate: number;
  vatAmount: DecimalText;
  snapshotVatName: string | null;
  iceCode: string | null;
  iceRate: number;
  iceAmount: DecimalText;
  snapshotIceName: string | null;
  taxInclusiveTotal: DecimalText;
  notes: string | null;
  sortOrder: number;
  // SALES-HISTORICAL-PRICING-SNAPSHOT-01 — snapshot comercial histórico, congelado en el Draft y
  // nunca recalculado al autorizar. Todos nullable: null = dato no disponible al momento de
  // vender (nunca se fabrica un valor al leer una factura guardada).
  warehouseName: string | null;
  unitCostAtSale: number | null;
  totalCostAtSale: number | null;
  listPriceAtSale: number | null;
  priceListId: string | null;
  priceListName: string | null;
  pricingSource: string | null;
  discountSource: string | null;
  discountDescription: string | null;
  /** Opcional en TS (la API siempre lo envía): un payload sin el campo se trata como legacy.
   * SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: "Customer" | "CompanyDefault" | null (PVP) — solo
   * significativo cuando la factura tiene pricingTraceabilityVersion === 1. */
  selectionSource?: string | null;
}

/** Impuesto declarado del documento (mismo resumen del comprobante). */
export interface SalesInvoiceTaxSummaryDto {
  taxCode: string;
  taxRateCode: string;
  rate: number;
  taxableBase: number;
  taxAmount: number;
}

export interface CardDetailDto {
  cardBrand: string | null;
  cardLastFour: string | null;
  bankName: string | null;
  authorizationCode: string | null;
  lotNumber: string | null;
}
export interface TransferDetailDto {
  companyBankAccountId: string | null;
  /** Legado — solo facturas autorizadas antes de SALES-TRANSFER-BANK-ACCOUNT-01. */
  bankName: string | null;
  receiptNumber: string | null;
  transferDate: string | null;
}
export interface ChequeDetailDto {
  bankName: string | null;
  chequeNumber: string | null;
  holderName: string | null;
  cashDate: string | null;
}

export interface SalesInvoicePaymentDto {
  id: string;
  paymentMethodId: string;
  paymentMethodCode: string;
  paymentMethodName: string;
  amount: number;
  reference: string | null;
  cardDetail: CardDetailDto | null;
  transferDetail: TransferDetailDto | null;
  chequeDetail: ChequeDetailDto | null;
  /** POS-CASH-TENDERED-01: efectivo entregado (null = no aplica / no registrado). */
  tenderedAmount: number | null;
  /** Vuelto derivado en backend (tenderedAmount − amount); null si no hay efectivo entregado. */
  changeAmount: number | null;
}

export interface CardDetailInput {
  cardBrand?: string;
  cardLastFour?: string;
  bankName?: string;
  authorizationCode?: string;
  lotNumber?: string;
}
export interface TransferDetailInput {
  companyBankAccountId?: string;
  receiptNumber?: string;
  /** Fecha de negocio ISO "YYYY-MM-DD" (backend DateOnly). */
  transferDate?: string;
}
export interface ChequeDetailInput {
  bankName?: string;
  chequeNumber?: string;
  holderName?: string;
  /** Fecha de negocio ISO "YYYY-MM-DD" (backend DateOnly). */
  cashDate?: string;
}

export interface SalesPaymentInput {
  paymentMethodId: string;
  amount: number;
  reference?: string | null;
  cardDetail?: CardDetailInput | null;
  transferDetail?: TransferDetailInput | null;
  chequeDetail?: ChequeDetailInput | null;
  /** POS-CASH-TENDERED-01: efectivo físico entregado — solo formas de cobro con
   * affectsPhysicalCash; nunca cambia `amount` (importe aplicado). El backend lo valida. */
  tenderedAmount?: number | null;
}

export interface SalesPaymentScheduleDto {
  id: string;
  installmentNumber: number;
  dueDate: string;
  amount: number;
  notes: string | null;
}

export interface SalesInvoiceDto {
  id: string;
  customerId: string;
  customerName: string;
  customerTaxId: string;
  customerIdentificationType: string;
  customerEmail: string | null;
  customerAddress: string | null;
  /** SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: lista EXPLÍCITA del cliente al vender (nunca la
   * default de la empresa). Solo significativo si pricingTraceabilityVersion === 1. */
  customerPreferredPriceListId?: string | null;
  customerPreferredPriceListName?: string | null;
  /** SALES-PRICING-TRACEABILITY-VERSION-07B1: null = documento anterior a la captura de
   * trazabilidad — un null en los campos de arriba/`selectionSource` NO significa "sin lista"/PVP. */
  pricingTraceabilityVersion?: number | null;
  docTypeCode: string;
  sriPaymentMethodCode: string | null;
  invoiceNumber: string;
  issueDate: string;
  cashSessionId: string;
  emissionPointId: string | null;
  emissionType: string;
  currencyCode: string;
  exchangeRate: number;
  paymentTermId: string;
  paymentTermName: string;
  paymentTermInstallments: number;
  paymentTermDaysBetween: number;
  creditTermDays: number;
  dueDate: string | null;
  notes: string | null;
  status: string;
  electronicStatus: string;
  accessKey: string | null;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  subtotal: number;
  totalDiscount: number;
  totalIce: number;
  totalVat: number;
  totalTax: number;
  grandTotal: number;
  /** ADR-053 §20 — total sin impuestos declarado (proyección del documento). */
  totalWithoutTaxes: number;
  /** ADR-053 §20 — resumen tributario declarado por (código, codigoPorcentaje). */
  taxSummary: SalesInvoiceTaxSummaryDto[];
  payments: SalesInvoicePaymentDto[];
  lines: SalesInvoiceDetailDto[];
  paymentSchedule: SalesPaymentScheduleDto[];
  isPaymentScheduleManual: boolean;
  createdAt: string;
  updatedAt: string | null;
  /** Motivo del fallo si la emisión electrónica falló en el intento más reciente; null si no aplica o tuvo éxito. */
  electronicIssueError: string | null;
  /** B04 — anticipos del cliente aplicados (componente propio de la liquidación). */
  advanceApplications?: SalesInvoiceAdvanceApplicationDto[];
  /** B04 — Σ anticipos aplicados: total = cobros reales + anticipos + deuda comercial. */
  advanceAppliedAmount?: number;
  /** B04 — forma de pago SRI de los anticipos, congelada al confirmar (null sin anticipos). */
  advanceSriPaymentMethodCode?: string | null;
}

/** B04 — anticipo aplicado por la factura; `customerAdvanceId` enlaza con su detalle. */
export interface SalesInvoiceAdvanceApplicationDto {
  id: string;
  customerAdvanceId: string;
  amount: number;
}

/** B04 — anticipo seleccionado en el borrador (no reserva saldo; la confirmación lo revalida). */
export interface SalesAdvanceApplicationInput {
  customerAdvanceId: string;
  amount: number;
}

export interface SalesListItemDto {
  id: string;
  invoiceNumber: string;
  issueDate: string;
  customerId: string;
  customerName: string;
  status: string;
  lineCount: number;
  grandTotal: number;
  createdAt: string;
  /** POS-EMISSION-TYPE-SNAPSHOT-01: snapshot de la factura ("Electronic" | "Physical"). */
  emissionType: string;
  /** SALES-ELECTRONIC-STATUS-CLARITY-01: estado real de ElectronicDocument ("None" si no existe) —
   * independiente de `status` (comercial). Nunca se infiere en el frontend. */
  electronicStatus: string;
}

export interface SalesListResponse {
  items: SalesListItemDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface SalesReportRowDto {
  id: string;
  invoiceNumber: string;
  issueDate: string;
  customerId: string;
  customerName: string;
  subtotal: number;
  totalVat: number;
  totalDiscount: number;
  grandTotal: number;
  status: string;
  emissionType: string;
}

export interface SalesReportTotalsDto {
  count: number;
  subtotal: number;
  totalVat: number;
  totalDiscount: number;
  grandTotal: number;
}

export interface SalesReportResponse {
  items: SalesReportRowDto[];
  totals: SalesReportTotalsDto;
  dateFrom: string;
  dateTo: string;
}

export interface SalesReceiptLineDto {
  productName: string;
  sku: string | null;
  quantity: number;
  unitPrice: number;
  discount: number;
  subtotal: number;
  vatRate: number;
  vatAmount: number;
  total: number;
  /** SALES-PRESENTATIONS-04: unidad/presentación VISIBLE vendida (ej. "CAJA") — factor 1 =
   * unidad base, sin presentación (comportamiento actual). */
  uomCode: string;
  conversionFactor: number;
}

export interface SalesReceiptPaymentDto {
  method: string;
  amount: number;
  reference: string | null;
}

export interface SalesReceiptTotalsDto {
  subtotalWithoutTaxes: number;
  discountTotal: number;
  vatTotal: number;
  total: number;
}

export interface SalesReceiptPrintPayloadDto {
  tenantId: string;
  companyId: string;
  branchId: string;
  companyName: string;
  tradeName: string | null;
  ruc: string;
  branchName: string;
  establishmentCode: string | null;
  emissionPointCode: string | null;
  cashRegisterName: string | null;
  cashSessionId: string | null;
  invoiceId: string;
  invoiceNumber: string;
  issuedAt: string;
  customerName: string;
  customerIdentification: string;
  customerEmail: string | null;
  documentType: string;
  isElectronic: boolean;
  electronicStatus: string | null;
  accessKey: string | null;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  lines: SalesReceiptLineDto[];
  totals: SalesReceiptTotalsDto;
  payments: SalesReceiptPaymentDto[];
  cashReceived: number | null;
  cashChange: number | null;
  footerMessage: string | null;
}

// ── Payloads ─────────────────────────────────────────────────────────────

export interface SalesLineInput {
  itemId?: string | null;
  warehouseId?: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  vatCode: string;
  discountPct?: number;
  iceCode?: string | null;
  notes?: string | null;
  /** SALES-PRESENTATIONS-03: null/undefined = venta en unidad base (comportamiento actual
   * preservado) — el backend resuelve UomCode/ConversionFactor/QuantityInBaseUom, nunca el
   * frontend; este campo es la única entrada de autoridad, ver SalesLinePackagingResolver. */
  packagingLevelId?: string | null;
}

export interface SalesScheduleInput {
  installmentNumber: number;
  dueDate: string;
  amount: number;
  notes?: string | null;
}

export interface CreateSalesPayload {
  customerId: string;
  issueDate: string;
  lines: SalesLineInput[];
  dueDate?: string | null;
  notes?: string | null;
  paymentTermId?: string | null;
  payments?: SalesPaymentInput[];
  docTypeCode?: string | null;
  sriPaymentMethodCode?: string | null;
  /** ADR-033, Fase 4: detalle de cuotas explícito (cronograma personalizado) — si se omite, el
   * backend genera el cronograma automático a partir de la condición de pago. */
  schedule?: SalesScheduleInput[] | null;
  /** B04 — anticipos aplicados; en la edición, una lista (incluso vacía) reemplaza la selección. */
  advanceApplications?: SalesAdvanceApplicationInput[] | null;
}

export interface UpdateSalesPayload extends CreateSalesPayload {
  id: string;
}

// ── Service ──────────────────────────────────────────────────────────────

/** Solicitud de cálculo de la factura en edición: mismas líneas que el borrador. */
export interface SalesInvoiceCalculationRequest {
  customerId: string | null;
  lines: SalesLineInput[];
  /** Borrador en edición: el servidor verifica si proviene de un pedido de venta. */
  invoiceId?: string;
}

export const salesService = {
  list: (search?: string, status?: string, page = 1, pageSize = 25) => {
    const params = new URLSearchParams();
    if (search?.trim()) params.set("search", search.trim());
    if (status?.trim()) params.set("status", status.trim());
    params.set("pageNumber", String(page));
    params.set("pageSize", String(pageSize));
    return apiGet<SalesListResponse>(`${BASE}?${params}`);
  },
  getById: (id: string) => apiGet<SalesInvoiceDto>(`${BASE}/${id}`),
  getReceiptPrintPayload: (id: string) =>
    apiGet<SalesReceiptPrintPayloadDto>(
      `${BASE}/invoices/${id}/receipt-print-payload`,
    ),
  create: (p: CreateSalesPayload) => apiPost<SalesInvoiceDto>(BASE, p),
  /** ADR-053 — importes e impuestos de la factura en edición, calculados por el servidor (no guarda). */
  calculate: (p: SalesInvoiceCalculationRequest) =>
    apiPost<SalesOrderCalculationDto>(`${BASE}/calculate`, p),
  update: (id: string, p: UpdateSalesPayload) =>
    apiPut<SalesInvoiceDto>(`${BASE}/${id}`, p),
  applyDiscount: (id: string, discountPct: number) =>
    apiPost<SalesInvoiceDto>(`${BASE}/${id}/apply-discount`, { discountPct }),
  /** El servidor resuelve el punto de emisión desde ICurrentCashSession — nunca desde el cliente. */
  authorize: (id: string) =>
    apiPost<SalesInvoiceDto>(`${BASE}/${id}/authorize`, {}),
  cancel: (id: string, reason: string) =>
    apiPost<SalesInvoiceDto>(`${BASE}/${id}/cancel`, { reason }),

  /** Reporte básico de ventas por rango de fechas. Sin fechas, el backend usa el día actual. */
  dailyReport: (dateFrom?: string, dateTo?: string) => {
    const params = new URLSearchParams();
    if (dateFrom) params.set("dateFrom", dateFrom);
    if (dateTo) params.set("dateTo", dateTo);
    const qs = params.toString();
    const url = qs ? `${BASE}/report?${qs}` : `${BASE}/report`;
    return apiGet<SalesReportResponse>(url);
  },
};
