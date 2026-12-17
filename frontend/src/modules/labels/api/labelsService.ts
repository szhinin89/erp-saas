import { apiGet, apiPost, apiPut } from "../../lib/apiEnvelope";

export type LabelTemplate = { id: string; name: string; isActive: boolean; currentPublishedVersionId: string | null; draftVersionNumber: number | null; rowVersion: number };
export type LabelVersion = { id: string; versionNumber: number; isPublished: boolean; definitionJson: string; rowVersion: number };
export type PaperDefinition = { name: string; isRoll: boolean; widthMm: number; heightMm: number; leftMm: number; topMm: number; rightMm: number; bottomMm: number; columns: number; rows: number; gapXMm: number; gapYMm: number };
export type LabelPaper = { id: string; name: string; isActive: boolean; definition: PaperDefinition; rowVersion: number };
export const labelContexts = ["Central", "Items", "Purchases", "Inventory"] as const;
export type LabelContext = typeof labelContexts[number];
export type LabelDefault = { context: LabelContext; templateId: string; paperFormatId: string; profileName: string; dpi: number; rowVersion: number; isValid: boolean };
export type TemplateAction = "CreateDraft" | "Publish" | "Rename" | "Activate" | "Deactivate" | "Duplicate";
export type TemplateChange = { action: TemplateAction; rowVersion: number; versionId?: string; versionRowVersion?: number; name?: string };
export type DefaultAssignment = { templateId: string; paperFormatId: string; profileName: string; dpi: number; rowVersion: number | null };

const BASE = "/api/v1/labels";
// Empty content is valid in schema V1. Designing content belongs to L3-B.
export const initialLabelDefinition = JSON.stringify({ schemaVersion: 1, widthMm: 10, heightMm: 10, elements: [] });

export const labelsService = {
  templates: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelTemplate[]>(`${BASE}/templates`, { params: { skip, take }, signal }),
  createTemplate: (name: string) => apiPost<LabelTemplate>(`${BASE}/templates`, { name, definitionJson: initialLabelDefinition }),
  versions: (id: string, signal?: AbortSignal) => apiGet<LabelVersion[]>(`${BASE}/templates/${id}/versions`, { signal }),
  changeTemplate: (id: string, change: TemplateChange) => apiPost<LabelTemplate>(`${BASE}/templates/${id}/changes`, change),
  papers: (skip: number, take: number, signal?: AbortSignal) => apiGet<LabelPaper[]>(`${BASE}/paper-formats`, { params: { skip, take }, signal }),
  createPaper: (definition: PaperDefinition) => apiPost<LabelPaper>(`${BASE}/paper-formats`, definition),
  updatePaper: (id: string, rowVersion: number, definition: PaperDefinition) => apiPut<LabelPaper>(`${BASE}/paper-formats/${id}`, { rowVersion, definition }),
  setPaperActive: (id: string, rowVersion: number, active: boolean) => apiPost<LabelPaper>(`${BASE}/paper-formats/${id}/active`, { rowVersion, active }),
  getDefault: (context: LabelContext, signal?: AbortSignal) => apiGet<LabelDefault>(`${BASE}/defaults/${context}`, { signal }),
  setDefault: (context: LabelContext, assignment: DefaultAssignment) => apiPut<LabelDefault>(`${BASE}/defaults/${context}`, assignment),
};
