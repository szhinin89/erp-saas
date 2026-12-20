import { apiGet, apiPost } from "../../lib/apiEnvelope";
import type { DecimalText } from "../../../lib/sanitizers";

const BASE = "/api/v1/purchases/reception";

export type ItemMatchStatus =
  "PENDING" | "NEEDS_REVIEW" | "AUTO_MATCHED" | "MANUALLY_MATCHED";

/**
 * Eje independiente del estado fiscal (`documentStatus`): mide si pudimos interpretar el
 * CONTENIDO del XML ya autorizado. Un documento `VERIFIED` puede tener `processingStatus` `FAILED`
 * — el comprobante es fiscalmente válido aunque su detalle no se haya podido interpretar.
 */
export type ProcessingStatus =
  "PENDING" | "PROCESSED" | "PROCESSED_WITH_WARNINGS" | "FAILED";

export interface ItemMatchCandidate {
  itemId: string;
  sku: string;
  shortName: string;
  description: string;
  matchScore: number;
  matchReason: string;
}

export interface PurchaseReceptionLineMatch {
  lineId: string;
  supplierId: string | null;
  supplierCode: string | null;
  supplierAuxCode: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  itemId: string | null;
  matchStatus: ItemMatchStatus;
  matchedAt: string | null;
  suggestions: ItemMatchCandidate[];
}

export interface BulkMatchEntry {
  purchaseReceptionLineId: string;
  itemId: string;
}

export interface BulkMatchResultEntry {
  purchaseReceptionLineId: string;
  success: boolean;
  error: string | null;
}

export type PurchaseReceptionSourceDocType =
  | "INVOICE"
  | "CREDIT_NOTE"
  | "DEBIT_NOTE"
  | "RETENTION"
  | "UNKNOWN";

/**
 * FASE 5 PURCHASE-UX — estado REAL de la compra relacionada con la recepción (SSOT de Recepción):
 * NONE sin compra; DRAFT/CONFIRMED compra activa; CANCELLED anulada (fue confirmada); DISCARDED
 * borrador descartado (nunca confirmado).
 */
export type ReceptionPurchaseState = "NONE" | "DRAFT" | "CONFIRMED" | "CANCELLED" | "DISCARDED";

export interface PurchaseReceptionItem {
  supplierRuc: string;
  supplierName: string;
  sourceDocType: PurchaseReceptionSourceDocType;
  invoiceNumber: string;
  /** Factura afectada (`NUMERO_DOCUMENTO_MODIFICADO`) — solo en notas de crédito/débito, null en Factura. */
  modifiedDocumentNumber: string | null;
  accessKey: string;
  issueDate: string;
  authorizationDate: string;
  /** Base imponible del comprobante (TXT SRI) — ya se venía persistiendo, ahora se expone aquí. */
  subtotal: number;
  /** IVA del comprobante (TXT SRI) — ídem. */
  vatAmount: number;
  total: number;
  supplierExists: boolean;
  supplierId: string | null;
  supplierIsActive: boolean | null;
  expenseExists?: boolean;
  purchaseId: string | null;
  /** FASE 5 PURCHASE-UX — estado real de la compra relacionada (badge/textos/acciones). */
  purchaseState: ReceptionPurchaseState;
  /** Solo notas de crédito: si `modifiedDocumentNumber` ya existe como compra del mismo proveedor. False en Factura. */
  affectedPurchaseExists: boolean;
  /** Id de la compra afectada, para abrirla en `/purchases?invoiceId=<id>` — null si no existe o no aplica. */
  affectedPurchaseId: string | null;
  status: "IMPORTED" | "PENDING" | "NEW_SUPPLIER";
  /** Id del PurchaseReceptionDocument persistido (Fase 2) — ya no es solo una vista en memoria. */
  documentId: string;
  /** Estado de ciclo de vida del documento persistido, no confundir con `status` (verificación proveedor/compra). */
  documentStatus: "IMPORTED" | "VERIFIED" | "PROCESSED" | "CANCELLED";
  /** Estado de interpretación del detalle XML — independiente de `documentStatus`. */
  processingStatus: ProcessingStatus;
  /** Resumen legible de advertencias/errores de procesamiento — null si no hay ninguna. */
  processingNotes: string | null;
  /** Nombre comercial del emisor (infoTributaria/nombreComercial) — solo disponible después de
   * "Consultar XML" (el TXT del SRI no lo trae); null hasta entonces o si el XML no lo declara. */
  supplierTradeName: string | null;
  /** PURCHASE-CREDIT-NOTE-RECEPTION-IDEMPOTENCY-UI-01 — solo notas de crédito: si esta recepción
   * ya está vinculada a un PurchaseCreditNote ACTIVA (Draft/Authorized). False/undefined en
   * Factura/ND o cuando la única NC previa está Cancelled. */
  creditNoteExists?: boolean;
  /** Id de la NC activa vinculada, para abrirla en `/purchases/credit-notes/<id>` — null si no aplica. */
  creditNoteId?: string | null;
  /** PURCHASE-RECEPTION-CREDIT-NOTE-CANCELLED-REPROCESS-01 — Id de la NC Cancelled más reciente,
   * solo presente cuando NO hay ninguna activa (creditNoteExists=false) — habilita "Procesar
   * nuevamente" + "Ver NC anulada" en vez de "Procesar NC" de primera vez. */
  cancelledCreditNoteId?: string | null;
  /** Última compra histórica (CANCELLED/DISCARDED) o gasto anulado con este AccessKey,
   * solo presente cuando no hay un documento activo. Permite consultar el historial. */
  cancelledPurchaseId?: string | null;
  cancelledExpenseId?: string | null;
}

/** Status por documento del lote de descarga de XML SRI. */
export type BatchDownloadXmlItemStatus =
  | "Downloaded"
  | "SkippedAlreadyHasXml"
  | "NotFoundInSri"
  | "SriError"
  | "ValidationError"
  | "Error";

/**
 * Resumen mínimo por documento — nunca XML ni líneas — suficiente para refrescar los badges de la
 * fila de Recepción sin abrir "Ver XML". Campos ausentes/`null` cuando el documento no existe
 * (`status === "Error"`).
 */
export interface BatchDownloadXmlItemResult {
  documentId: string;
  status: BatchDownloadXmlItemStatus;
  message: string;
  documentStatus: PurchaseReceptionItem["documentStatus"] | null;
  processingStatus: ProcessingStatus | null;
  hasXml: boolean;
  purchaseId: string | null;
  expenseExists: boolean;
  expenseId: string | null;
  creditNoteExists: boolean;
  creditNoteId: string | null;
  cancelledCreditNoteId: string | null;
  /** FASE 5 PURCHASE-UX — estado real de la compra e historial de la última Cancelled. */
  purchaseState: ReceptionPurchaseState | null;
  cancelledPurchaseId: string | null;
}

export interface BatchDownloadXmlResult {
  total: number;
  processed: number;
  downloaded: number;
  skipped: number;
  failed: number;
  items: BatchDownloadXmlItemResult[];
}

export interface PurchaseReceptionImportResult {
  items: PurchaseReceptionItem[];
  totalParsed: number;
  parseErrorCount: number;
  skippedUnsupportedCount: number;
}

export interface DownloadXmlResult {
  documentId: string;
  status: PurchaseReceptionItem["documentStatus"];
  xmlDownloaded: boolean;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  processingStatus: ProcessingStatus;
  linesDetectedCount: number;
  linesProcessedCount: number;
  processingNotes: string | null;
  expenseExists?: boolean;
  purchaseId: string | null;
  /** FASE 5 PURCHASE-UX — estado real de la compra e historial de la última Cancelled. */
  purchaseState: ReceptionPurchaseState;
  cancelledPurchaseId: string | null;
  supplierIsActive: boolean | null;
  /** infoTributaria/nombreComercial del emisor — null si el XML no lo declara. */
  supplierTradeName: string | null;
}

/**
 * Línea del borrador — proviene 1:1 de la `PurchaseReceptionLine` ya persistida y conciliada
 * (Item Matching): `itemId`/`itemMatchStatus` reflejan el estado real de conciliación, nunca se
 * pierden al pasar de Recepción a Compra. `warehouseId`/`notes` siguen null porque no existen en
 * la línea de recepción — el usuario los completa manualmente. Los campos desde `supplierCode` en
 * adelante son de solo lectura: exactamente lo que trae el XML, para mostrar el detalle completo.
 */
/** FLOW-READY-02F.1 — un impuesto crudo del XML, tal como quedó en PurchaseReceptionLineTax. */
export interface PurchaseDraftLineTax {
  purchaseReceptionLineTaxId?: string | null;
  taxCode: string;
  taxRateCode: string;
  tarifa: number;
  taxableBase: number;
  taxAmount: number;
}

/**
 * PURCHASE-XML-LINE-ADDITIONAL-FIELDS-01 — un dato adicional crudo del XML (detAdicional), tal como
 * quedó en PurchaseReceptionLineAdditionalField. Nombre/valor nunca se traducen ni interpretan —
 * solo lectura, en el mismo orden en que aparecen en el comprobante (sortOrder).
 */
export interface PurchaseDraftLineAdditionalField {
  name: string;
  value: string;
  sortOrder: number;
}

export interface PurchaseDraftLineDto {
  purchaseReceptionLineId: string;
  itemId: string | null;
  itemMatchStatus: ItemMatchStatus;
  description: string;
  quantity: number;
  unitPrice: number;
  vatCode: string;
  warehouseId: string | null;
  notes: string | null;
  discountPct: number;
  iceCode: string | null;
  supplierCode: string | null;
  supplierAuxCode: string | null;
  discount: number;
  lineSubtotal: number;
  taxCode: string;
  vatPercentage: number;
  taxValue: number;
  totalLine: number;
  packagingLevelId: string | null;
  uomCode: string;
  baseUomCode: string;
  conversionFactor: number;
  quantityInBaseUom: DecimalText;
  /** FLOW-READY-02F.1 — snapshot fiel de todo impuesto del XML (IVA/ICE/IRBPNR), solo lectura. */
  taxes: PurchaseDraftLineTax[];
  /** PURCHASE-XML-LINE-ADDITIONAL-FIELDS-01 — snapshot fiel de detallesAdicionales/detAdicional, solo lectura. */
  additionalFields: PurchaseDraftLineAdditionalField[];
}

/** Borrador de compra armado desde el PurchaseReceptionDocument ya verificado — para precargar el formulario de Nueva Compra. */
export interface PurchaseDraftDto {
  xmlPaymentTerm?: string | null;
  xmlPaymentTimeUnit?: string | null;
  xmlPaymentCount?: number;
  suggestedDueDate?: string | null;
  supplierId: string | null;
  supplierIsActive?: boolean | null;
  supplierRuc: string;
  supplierName: string;
  docTypeCode: string | null;
  invoiceNumber: string;
  issueDate: string;
  accessKey: string | null;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  sriPaymentMethodCode: string | null;
  lines: PurchaseDraftLineDto[];
  /** Siempre PROCESSED o PROCESSED_WITH_WARNINGS — un draft FAILED nunca llega aquí (createDraft lo rechaza). */
  processingStatus: ProcessingStatus;
  processingNotes: string | null;
}

export interface PurchaseReceptionXmlViewTaxSummary {
  taxCode: string;
  taxRateCode: string;
  taxName: string;
  rate: number | null;
  taxableBase: number;
  amount: number;
}

export interface PurchaseReceptionXmlViewLineTax {
  taxCode: string;
  taxRateCode: string;
  taxName: string;
  rate: number;
  taxableBase: number;
  amount: number;
}

export interface PurchaseReceptionXmlViewAdditionalDetail {
  name: string;
  value: string;
}

export interface PurchaseReceptionXmlViewLine {
  mainCode: string | null;
  auxCode: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  discountAmount: number;
  taxableBase: number;
  iceAmount: number;
  irbpnrAmount: number;
  vatAmount: number;
  totalAmount: number;
  lineTotal: number;
  taxes: PurchaseReceptionXmlViewLineTax[];
  additionalDetails: PurchaseReceptionXmlViewAdditionalDetail[];
}

/**
 * Vista de solo lectura del XML ya guardado en recepción electrónica (FLOW-READY-02E.1) — nunca
 * dispara una nueva descarga/reprocesamiento, solo lee lo que ya está persistido.
 */
export interface PurchaseReceptionXmlView {
  documentId: string;
  documentType: PurchaseReceptionSourceDocType;
  documentNumber: string;
  issueDate: string;
  accessKey: string;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  supplierName: string;
  supplierTradeName: string | null;
  supplierTaxId: string;
  referralGuide: string | null;
  paymentMethodCode: string | null;
  paymentTerm: string | null;
  paymentTimeUnit: string | null;
  modifiedDocumentNumber: string | null;
  modifiedDocumentType: string | null;
  modifiedDocumentDate: string | null;
  modificationReason: string | null;
  subtotal: number;
  discountAmount: number;
  iceAmount: number;
  irbpnrAmount: number;
  vatAmount: number;
  tipAmount: number;
  totalAmount: number;
  lineCalculatedTotal: number;
  roundingDifference: number;
  taxSummaries: PurchaseReceptionXmlViewTaxSummary[];
  lines: PurchaseReceptionXmlViewLine[];
  rawXmlAvailable: boolean;
  rawXml: string | null;
  /** PURCHASE-CREDIT-NOTE-AFFECTED-INVOICE-RESOLVES-CANCELLED-01 — solo notas de crédito: la
   * factura afectada resuelta EN ESTE MOMENTO (ignora Cancelled), nunca el valor calculado en el
   * import original — usar siempre este valor en vez de uno guardado de una importación anterior. */
  affectedPurchaseExists: boolean;
  affectedPurchaseId: string | null;
}

export const purchaseReceptionService = {
  importTxt(
    file: File,
    onProgress?: (percent: number) => void,
  ): Promise<PurchaseReceptionImportResult> {
    const formData = new FormData();
    formData.append("file", file);

    return apiPost<PurchaseReceptionImportResult>(`${BASE}/import`, formData, {
      headers: { "Content-Type": "multipart/form-data" },
      onUploadProgress: (event) => {
        if (!onProgress || !event.total) return;
        onProgress(Math.round((event.loaded / event.total) * 100));
      },
    });
  },

  downloadXml(documentId: string): Promise<DownloadXmlResult> {
    return apiPost<DownloadXmlResult>(`${BASE}/${documentId}/download-xml`, {});
  },

  /**
   * PURCHASE-RECEPTION-BULK-SRI-XML-DOWNLOAD-01 — descarga en lote solo documentos sin XML.
   * `onlyMissingXml` siempre debe ser `true` (el backend rechaza `false`).
   */
  /**
   * FASE 5 PURCHASE-UX — "Actualizar estados": recalcula las filas ya importadas (solo lectura; no
   * reimporta el TXT ni descarga XML). Devuelve el mismo contrato que la importación.
   */
  refreshStatus(documentIds: string[]): Promise<PurchaseReceptionItem[]> {
    return apiPost<PurchaseReceptionItem[]>(`${BASE}/documents/refresh-status`, { documentIds });
  },

  downloadXmlPending(documentIds: string[]): Promise<BatchDownloadXmlResult> {
    return apiPost<BatchDownloadXmlResult>(`${BASE}/documents/download-xml-pending`, {
      documentIds,
      onlyMissingXml: true,
    });
  },

  createExpenseDraft(documentId: string): Promise<ExpenseReceptionDraft> {
    return apiPost<ExpenseReceptionDraft>(`${BASE}/${documentId}/create-expense-draft`, {});
  },

  createDraft(documentId: string): Promise<PurchaseDraftDto> {
    return apiPost<PurchaseDraftDto>(`${BASE}/${documentId}/create-draft`, {});
  },

  getLines(documentId: string): Promise<PurchaseReceptionLineMatch[]> {
    return apiGet<PurchaseReceptionLineMatch[]>(`${BASE}/${documentId}/lines`);
  },

  /** Vista de solo lectura del XML ya guardado — no descarga ni reprocesa nada. */
  getXmlView(documentId: string): Promise<PurchaseReceptionXmlView> {
    return apiGet<PurchaseReceptionXmlView>(`${BASE}/documents/${documentId}/xml-view`);
  },

  /** Estado actual de una única línea, por su Id — usado por /purchases al reabrir una compra ya guardada. */
  getLineMatch(lineId: string): Promise<PurchaseReceptionLineMatch> {
    return apiGet<PurchaseReceptionLineMatch>(`${BASE}/lines/${lineId}`);
  },

  matchItem(
    lineId: string,
    itemId: string,
    packagingLevelId?: string | null,
  ): Promise<PurchaseReceptionLineMatch> {
    return apiPost<PurchaseReceptionLineMatch>(
      `${BASE}/lines/${lineId}/match-item`,
      { itemId, packagingLevelId: packagingLevelId ?? null },
    );
  },

  unmatchItem(lineId: string): Promise<PurchaseReceptionLineMatch> {
    return apiPost<PurchaseReceptionLineMatch>(
      `${BASE}/lines/${lineId}/unmatch-item`,
      {},
    );
  },

  bulkMatch(
    matches: BulkMatchEntry[],
  ): Promise<{ results: BulkMatchResultEntry[] }> {
    return apiPost<{ results: BulkMatchResultEntry[] }>(
      `${BASE}/matching/bulk`,
      matches,
    );
  },

  /**
   * COMPRAS-METODO-ZH-01B — resolución masiva (crear productos + vincular existentes) de líneas XML
   * de UNA recepción. Todo o nada: si `applied` es false no se persistió nada y `errors` trae cada
   * fila con problema.
   */
  /**
   * "Corregir relación": cambia el producto/presentación de una línea ya vinculada y reemplaza la
   * equivalencia Proveedor + Código (atómico). Devuelve todas las líneas del documento afectadas.
   */
  correctMatch(
    lineId: string,
    itemId: string,
    packagingLevelId: string | null,
  ): Promise<CorrectReceptionLineMatchResult> {
    return apiPost<CorrectReceptionLineMatchResult>(
      `${BASE}/lines/${lineId}/correct-match`,
      { itemId, packagingLevelId },
    );
  },

  resolveLines(
    request: ResolveReceptionLinesRequest,
  ): Promise<ResolveReceptionLinesResult> {
    return apiPost<ResolveReceptionLinesResult>(
      `${BASE}/matching/resolve`,
      request,
    );
  },
};

/** Producto nuevo del lote — mismos campos obligatorios que la creación de Items. */
export interface ResolveReceptionNewItem {
  key: string;
  sku: string;
  shortName: string;
  description: string;
  itemTypeId: string;
  categoryNodeId: string;
  brandId: string;
  defaultUomCode: string;
  saleVatCode: string | null;
  purchaseVatCode: string | null;
  exciseTaxCode: string | null;
  baseSalePrice: number;
}

/**
 * Una línea XML: vincular Item existente (itemId) o producto nuevo del lote (newItemKey).
 * `barcode` = código de barras real de la presentación de ESTA línea (factor 1 → Item, con
 * `barcodeType`; factor > 1 → la presentación). Sin código real de la unidad, el backend registra
 * el código del proveedor como Interno provisional.
 */
export interface ResolveReceptionLine {
  purchaseReceptionLineId: string;
  itemId?: string | null;
  newItemKey?: string | null;
  packagingLevelId?: string | null;
  presentationFactor?: number;
  presentationName?: string | null;
  presentationUomCode?: string | null;
  barcode?: string | null;
  barcodeType?: string | null;
}

export interface ResolveReceptionLinesRequest {
  newItems: ResolveReceptionNewItem[];
  lines: ResolveReceptionLine[];
}

export interface ResolveReceptionRowError {
  purchaseReceptionLineId: string | null;
  newItemKey: string | null;
  message: string;
}

export interface ResolvedReceptionLine {
  purchaseReceptionLineId: string;
  itemId: string;
  itemSku: string;
  itemName: string;
  matchStatus: ItemMatchStatus;
  packagingLevelId: string | null;
  uomCode: string;
  baseUomCode: string;
  conversionFactor: number;
  equivalenceLearned: boolean;
}

export interface CorrectReceptionLineMatchResult {
  lines: ResolvedReceptionLine[];
  equivalenceUpdated: boolean;
}

export interface ResolveReceptionLinesResult {
  applied: boolean;
  errors: ResolveReceptionRowError[];
  /** Includes selected lines and any unselected lines automatically matched by the batch. */
  lines: ResolvedReceptionLine[];
  itemsCreated: number;
  linesLinked: number;
  equivalencesLearned: number;
  linesAutoMatched: number;
}

export interface ExpenseReceptionDraft {
  receptionDocumentId: string;
  accessKey: string;
  supplierId: string;
  supplierName: string;
  supplierTaxId: string;
  issueDate: string;
  documentType: string;
  documentNumber: string;
  authorizationNumber: string | null;
  authorizationDate: string | null;
  subtotal: number;
  vatAmount: number;
  total: number;
}
