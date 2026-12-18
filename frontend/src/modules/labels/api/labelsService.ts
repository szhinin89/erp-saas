import { apiGet, apiPost, apiPut } from "../../lib/apiEnvelope";
import { api } from "../../lib/api";

/** publishedSize/draftSize: physical size of the current published version and of the current draft (server batch projection). */
export type LabelTemplate = { id: string; name: string; isActive: boolean; currentPublishedVersionId: string | null; draftVersionNumber: number | null; rowVersion: number; publishedSize: LabelSize | null; draftSize: LabelSize | null };
export type LabelVersion = { id: string; versionNumber: number; isPublished: boolean; definitionJson: string; rowVersion: number; widthMm: number; heightMm: number };
export type PaperDefinition = { name: string; isRoll: boolean; widthMm: number; heightMm: number; leftMm: number; topMm: number; rightMm: number; bottomMm: number; columns: number; rows: number; gapXMm: number; gapYMm: number };
export type LabelPaper = { id: string; name: string; isActive: boolean; definition: PaperDefinition; rowVersion: number };
export const labelContexts = ["Central", "Items", "Purchases", "Inventory"] as const;
export type LabelContext = typeof labelContexts[number];
/** Contexts with operational printing today; Purchases and Inventory are reserved (their stored defaults and contracts are preserved). */
export const operationalLabelContexts: readonly LabelContext[] = ["Central", "Items"];
export type LabelDefault = { context: LabelContext; templateId: string; paperFormatId: string; profileName: string; dpi: number; rowVersion: number; isValid: boolean };
export type TemplateAction = "Activate" | "Deactivate";
export type TemplateChange = { action: TemplateAction; rowVersion: number };
/** Save: name and complete definition; draftId/draftRowVersion identify the previous draft (required if it exists), which is replaced. */
export type TemplateSave = { rowVersion: number; name: string; definitionJson: string; draftId?: string; draftRowVersion?: number };
/** Fictitious designer sample only: never persisted in the template nor taken from Items. */
export const sampleBarcodeTypes = ["EAN13", "EAN8", "Code128"] as const;
export type SampleBarcodeType = typeof sampleBarcodeTypes[number];
/** Designer sample: `value` is the editable Code 128 example (null = the server sample of the type). Never persisted. */
export type DesignerBarcodeSample = { type: SampleBarcodeType; value: string | null };
const sampleBody = (sample: DesignerBarcodeSample) => ({ sampleBarcodeType: sample.type, ...(sample.value === null ? {} : { sampleBarcodeValue: sample.value }) });
export type LabelSize = { widthMm: number; heightMm: number };
export type LabelBoxSize = LabelSize & { xMm: number; yMm: number };
/** Server verdict per Barcode element (LabelComposer.BarcodeRequirement): the same rule as the PDF preview and generation. */
export type LabelBarcodeFit = { elementId: string; available: LabelSize; required: LabelSize; compatible: boolean; adjustment: LabelBoxSize | null; adjustmentBlocker: "LabelTooSmall" | "Overlap" | null };
/** Server text layout (LabelTextLayout) of each Text element with the sample data: same rule as the PDF preview. */
export type LabelTextFitStatus = "Fits" | "Truncated" | "Overflow" | "Unsupported" | "Empty";
export type LabelTextFit = { elementId: string; status: LabelTextFitStatus; overflow: "Reject" | "Wrap" | "Truncate"; available: LabelSize; required: LabelSize; lines: number; lineHeightMm: number };
export type LabelBarcodeCheck = { sampleBarcodeType: SampleBarcodeType; sampleValue: string; dpi: number; minimumWithText: LabelSize; minimumWithoutText: LabelSize; elements: LabelBarcodeFit[]; texts: LabelTextFit[] };
export type LabelPreviewNotice = { code: "EmptyField" | "TruncatedText" | "MissingLogo"; elementId: string; selectionId: string | null };
export type DefaultAssignment = { templateId: string; paperFormatId: string; profileName: string; dpi: number; rowVersion: number | null };

export type LabelPrintTemplate = { id: string; name: string; versionId: string; versionNumber: number; widthMm: number; heightMm: number };
export type LabelPrintPaper = { id: string; name: string; definition: PaperDefinition };
export type LabelPrintDefault = { context: LabelContext; templateId: string; templateVersionId: string | null; paperFormatId: string; profileName: string; dpi: number; isValid: boolean };
export type LabelPrintSelection = { selectionId: string; itemId: string; variantId: string | null; packagingLevelId: string | null; copies: number };
/** LabelPrintRequest: an omitted optional component lets the server apply the valid context default. */
export type LabelPrintContext = "Central" | "Items";
export type LabelPrintRequest = { context: LabelPrintContext; rows: LabelPrintSelection[]; templateId?: string; templateVersionId?: string; paperFormatId?: string; profileName?: string; dpi?: number; priceListId?: string };
export type LabelConfigurationSource = "Explicit" | "Default";
export type LabelEffectiveConfiguration = { context: LabelContext; templateId: string; templateName: string; templateVersionId: string; versionNumber: number; templateSource: LabelConfigurationSource; paperFormatId: string; paperName: string; paperSource: LabelConfigurationSource; profileName: string; dpi: number; profileSource: LabelConfigurationSource; priceListId: string | null };
/** baseQuantity is an exact decimal string (ExactDecimal); every value is server-resolved and only displayed. */
export type LabelPreparedData = { productName: string | null; sku: string | null; brand: string | null; presentationName: string | null; baseQuantity: string | null; finalPrice: number | null; currencyCode: string | null; barcodeValue: string | null; barcodeType: string | null };
export type LabelPreparedRow = { selectionId: string; itemId: string; variantId: string | null; packagingLevelId: string | null; copies: number; data: LabelPreparedData };
export type LabelPreparation = { configuration: LabelEffectiveConfiguration; rows: LabelPreparedRow[]; labelCount: number; pageCount: number; notices: LabelPreviewNotice[]; resolvedAtUtc: string; fingerprint: string };
export type LabelPrintPdf = { blob: Blob; labelCount: number; pageCount: number; resolvedAtUtc: string; noticeCount: number };

const BASE = "/api/v1/labels";
const PRINTING = `${BASE}/printing`;
export const LABEL_PREPARATION_STALE = "LABEL_PREPARATION_STALE";

/** Reads every page (take = 200, the server maximum) until a short page. */
export async function collectPages<T>(page: (skip: number, take: number, signal: AbortSignal) => Promise<T[]>, signal: AbortSignal): Promise<T[]> {
  const result: T[] = [];
  for (let skip = 0; !signal.aborted; skip += 200) {
    const rows = await page(skip, 200, signal);
    result.push(...rows);
    if (rows.length < 200) return result;
  }
  throw new DOMException("Aborted", "AbortError");
}

/** Binary success uses the existing client; failures retain the official JSON envelope. */
async function binaryPost(url: string, body: unknown, signal: AbortSignal) {
  try {
    return await api.post<Blob>(url, body, { responseType: "blob", signal });
  } catch (error) {
    const response = (error as { response?: { data: unknown } }).response;
    if (response?.data instanceof Blob && response.data.type.includes("json")) response.data = JSON.parse(await response.data.text());
    throw error;
  }
}
// Starting point of a new template in the designer (never sent until Save, which requires content).
export const initialLabelDefinition = JSON.stringify({ schemaVersion: 1, widthMm: 10, heightMm: 10, elements: [] });

export const labelsService = {
  fonts: (signal?: AbortSignal) => apiGet<string[]>(`${BASE}/fonts`, { signal }),
  barcodeCheck: (definitionJson: string, dpi: number, sample: DesignerBarcodeSample, signal: AbortSignal) =>
    apiPost<LabelBarcodeCheck>(`${BASE}/designer/barcode-check`, { definitionJson, dpi, ...sampleBody(sample) }, { signal }),
  async preview(definitionJson: string, dpi: number, sample: DesignerBarcodeSample, signal: AbortSignal): Promise<{ blob: Blob; notices: LabelPreviewNotice[] }> {
    const response = await binaryPost(`${BASE}/designer/preview`, { definitionJson, dpi, ...sampleBody(sample) }, signal);
    return { blob: response.data, notices: JSON.parse(String(response.headers["x-label-notices"] ?? "[]")) as LabelPreviewNotice[] };
  },
  templates: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelTemplate[]>(`${BASE}/templates`, { params: { skip, take }, signal }),
  /** Save of a new template: creates it and publishes version 1 in one server transaction. */
  createTemplate: (name: string, definitionJson: string) => apiPost<LabelTemplate>(`${BASE}/templates`, { name, definitionJson }),
  /** Save of an existing template: name and, if the definition changed, a new published version (one server transaction). */
  saveTemplate: (id: string, save: TemplateSave) => apiPut<LabelTemplate>(`${BASE}/templates/${id}`, save),
  versions: (id: string, signal?: AbortSignal) => apiGet<LabelVersion[]>(`${BASE}/templates/${id}/versions`, { signal }),
  changeTemplate: (id: string, change: TemplateChange) => apiPost<LabelTemplate>(`${BASE}/templates/${id}/changes`, change),
  papers: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelPaper[]>(`${BASE}/paper-formats`, { params: { skip, take }, signal }),
  createPaper: (definition: PaperDefinition) => apiPost<LabelPaper>(`${BASE}/paper-formats`, definition),
  updatePaper: (id: string, rowVersion: number, definition: PaperDefinition) => apiPut<LabelPaper>(`${BASE}/paper-formats/${id}`, { rowVersion, definition }),
  setPaperActive: (id: string, rowVersion: number, active: boolean) => apiPost<LabelPaper>(`${BASE}/paper-formats/${id}/active`, { rowVersion, active }),
  getDefault: (context: LabelContext, signal?: AbortSignal) => apiGet<LabelDefault>(`${BASE}/defaults/${context}`, { signal }),
  setDefault: (context: LabelContext, assignment: DefaultAssignment) => apiPut<LabelDefault>(`${BASE}/defaults/${context}`, assignment),
  /** Removes the optional preference of the context (logical removal); printing then requires an explicit selection. */
  clearDefault: (context: LabelContext, rowVersion: number) => apiPost<boolean>(`${BASE}/defaults/${context}/clear`, { rowVersion }),
};

/** Operational API (labels.generate): published templates, active papers, Central/Items default, prepare and generate. */
export const labelPrintingService = {
  templates: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelPrintTemplate[]>(`${PRINTING}/templates`, { params: { skip, take }, signal }),
  papers: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelPrintPaper[]>(`${PRINTING}/paper-formats`, { params: { skip, take }, signal }),
  contextDefault: (context: LabelPrintContext, signal?: AbortSignal) => apiGet<LabelPrintDefault>(`${PRINTING}/defaults/${context}`, { signal }),
  prepare: (request: LabelPrintRequest, signal: AbortSignal) => apiPost<LabelPreparation>(`${PRINTING}/prepare`, request, { signal }),
  async generate(request: LabelPrintRequest, fingerprint: string, signal: AbortSignal): Promise<LabelPrintPdf> {
    const response = await binaryPost(`${PRINTING}/generate`, { request, fingerprint }, signal);
    const header = (name: string) => response.headers[name] as string | undefined;
    return { blob: response.data, labelCount: Number(header("x-label-count")), pageCount: Number(header("x-label-pages")),
      resolvedAtUtc: header("x-label-resolved-at") ?? "", noticeCount: Number(header("x-label-notice-count")) };
  },
};
