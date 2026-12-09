import { apiGet, apiPatch, apiPost, apiPut } from "../../lib/apiEnvelope";

const BASE = "/api/v1/accounting";

// ── DTOs (espejo exacto de AccountDto en ERP.Application) ──

export interface AccountDto {
  id: string;
  code: string;
  name: string;
  parentAccountId: string | null;
  parentAccountCode: string | null;
  parentAccountName: string | null;
  level: number;
  accountType: string;
  nature: string;
  allowsPosting: boolean;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
}

export interface CreateAccountPayload {
  code: string;
  name: string;
  parentAccountId: string | null;
  accountType: string;
  nature: string;
  allowsPosting: boolean;
}

export interface UpdateAccountPayload {
  id: string;
  name: string;
  parentAccountId: string | null;
  allowsPosting: boolean;
}

// ── DTOs (espejo exacto de JournalEntryListItemDto/JournalEntryDetailDto/JournalEntryLineDto en ERP.Application) ──

export interface JournalEntryListItemDto {
  id: string;
  entryNumber: number | null;
  entryDate: string;
  sourceModule: string;
  sourceEventType: string;
  sourceEventId: string;
  description: string;
  totalDebit: number;
  totalCredit: number;
  status: string;
  createdAt: string;
  sourceDocumentType: string | null;
  sourceDocumentNumber: string | null;
  sourceDocumentDate: string | null;
  sourcePartyName: string | null;
  sourceStatus: string | null;
  sourceRoute: string | null;
}

export interface JournalEntryLineDto {
  amountKind?: string | null;
  id: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  description: string | null;
  debit: number;
  credit: number;
  sortOrder: number;
  /** ACCOUNTING-JOURNAL-LINE-DESCRIPTIONS-EXPENSES-PAYABLES-01 — presentación legible resuelta en
   * lectura (nunca persistida); usar `displayDescription ?? description` al renderizar. */
  displayDescription?: string | null;
}

export interface JournalEntryDetailDto {
  id: string;
  entryNumber: number | null;
  entryDate: string;
  accountingPeriodId: string | null;
  fiscalYear: number;
  sourceModule: string;
  sourceEventType: string;
  sourceEventId: string;
  description: string;
  status: string;
  postedAtUtc: string | null;
  originalJournalEntryId: string | null;
  originalJournalEntryNumber: number | null;
  originalJournalEntryDate: string | null;
  /** Reverso resuelto en servidor por la relación persistida `OriginalJournalEntryId` (ACCOUNTING-FINAL-FIX). */
  reverseJournalEntryId: string | null;
  reverseJournalEntryNumber: number | null;
  reverseJournalEntryDate: string | null;
  reversedAtUtc: string | null;
  reverseReason: string | null;
  lines: JournalEntryLineDto[];
  totalDebit: number;
  totalCredit: number;
  isBalanced: boolean;
  createdAt: string;
  sourceDocumentType: string | null;
  sourceDocumentNumber: string | null;
  sourceDocumentDate: string | null;
  sourcePartyName: string | null;
  sourceStatus: string | null;
  sourceRoute: string | null;
  manual?: ManualJournalInfo | null;
}

export interface GetJournalEntriesResponse {
  items: JournalEntryListItemDto[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
}

export interface JournalEntriesFilter {
  manual?: boolean;
  status?: string;
  fromDate?: string;
  toDate?: string;
  sourceModule?: string;
}

// ── DTOs (espejo exacto de PostingRuleDto/PostingRuleLineDto en ERP.Application — ACCOUNTING-POSTING-RULES-UI-12) ──

export interface PostingRuleLineDto {
  id: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  accountType: string;
  accountNature: string;
  accountIsActive: boolean;
  accountAllowsPosting: boolean;
  /** Dirección (Debe/Haber) de ESTA línea — no confundir con accountNature (naturaleza propia de la cuenta). */
  nature: string;
  amountKind: string;
  sortOrder: number;
}

export interface PostingRuleDto {
  id: string;
  sourceModule: string;
  factType: string;
  isActive: boolean;
  /** ACCOUNTING-11: la clave figura en el catálogo de hechos soportados (solo esas reglas se editan). */
  isSupported: boolean;
  lines: PostingRuleLineDto[];
  createdAt: string;
  updatedAt: string | null;
}

/** ACCOUNTING-11 — espejo de PostingFactCatalogItemDto: hecho soportado y la regla de la empresa (ruleId null = falta). */
export interface PostingFactCatalogItemDto {
  sourceModule: string;
  factType: string;
  /** Vacío = regla habilitadora: todas sus líneas las aporta el origen, no admite líneas fijas. */
  allowedAmountKinds: string[];
  dynamicDebit: boolean;
  dynamicCredit: boolean;
  ruleId: string | null;
  ruleIsActive: boolean | null;
}

export interface PostingRuleLinePayload {
  accountId: string;
  nature: string;
  amountKind: string;
}

// ── DTOs (espejo exacto de GeneralJournal/GeneralLedger/TrialBalance en ERP.Application — ACCOUNTING-REPORTS-09) ──

export interface GeneralJournalLineDto {
  amountKind?: string | null;
  journalEntryId: string;
  entryNumber: number | null;
  entryDate: string;
  description: string;
  sourceModule: string;
  sourceEventType: string;
  sourceEventId: string;
  sourceDocumentType: string | null;
  sourceDocumentNumber: string | null;
  accountId: string;
  accountCode: string;
  accountName: string;
  debit: number;
  credit: number;
}

/** ACCOUNTING-CONTINUITY-06 — motivo de incompletitud contable del alcance consultado (sin listar documentos). */
export interface AccountingCompletenessReason {
  code: string;
  count: number;
}

/** ACCOUNTING-CONTINUITY-06 — readiness único de completitud contable (mismo que el cierre de período). */
export interface AccountingCompleteness {
  isComplete: boolean;
  asOf: string;
  reasons: AccountingCompletenessReason[];
}

export interface GetGeneralJournalReportResponse {
  lines: GeneralJournalLineDto[];
  totalDebit: number;
  totalCredit: number;
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  completeness: AccountingCompleteness;
}

export interface GeneralLedgerMovementDto {
  sourceEventType?: string | null;
  amountKind?: string | null;
  journalEntryId: string;
  entryNumber: number | null;
  entryDate: string;
  description: string;
  sourceModule: string;
  sourceDocumentType: string | null;
  sourceDocumentNumber: string | null;
  debit: number;
  credit: number;
  runningBalance: number;
}

export interface GeneralLedgerAccountDto {
  accountId: string;
  accountCode: string;
  accountName: string;
  accountType: string;
  nature: string;
  openingBalance: number;
  periodDebit: number;
  periodCredit: number;
  closingBalance: number;
  movements: GeneralLedgerMovementDto[];
}

export interface GetGeneralLedgerReportResponse {
  accounts: GeneralLedgerAccountDto[];
  completeness: AccountingCompleteness;
}

export interface TrialBalanceLineDto {
  accountId: string;
  accountCode: string;
  accountName: string;
  accountType: string;
  openingDebit: number;
  openingCredit: number;
  periodDebit: number;
  periodCredit: number;
  closingDebit: number;
  closingCredit: number;
}

export interface GetTrialBalanceReportResponse {
  lines: TrialBalanceLineDto[];
  totalOpeningDebit: number;
  totalOpeningCredit: number;
  totalPeriodDebit: number;
  totalPeriodCredit: number;
  totalClosingDebit: number;
  totalClosingCredit: number;
  isBalanced: boolean;
  completeness: AccountingCompleteness;
}

// ── DTOs (espejo exacto de FinancialStatementLineDto/GetIncomeStatementReportResponse/GetBalanceSheetReportResponse — ACCOUNTING-FINANCIAL-STATEMENTS-10) ──

export interface FinancialStatementLineDto {
  accountId: string;
  accountCode: string;
  accountName: string;
  amount: number;
}

export interface GetIncomeStatementReportResponse {
  incomeLines: FinancialStatementLineDto[];
  totalIncome: number;
  costLines: FinancialStatementLineDto[];
  totalCost: number;
  grossProfit: number;
  expenseLines: FinancialStatementLineDto[];
  totalExpense: number;
  netProfit: number;
  completeness: AccountingCompleteness;
}

export interface GetBalanceSheetReportResponse {
  assetLines: FinancialStatementLineDto[];
  totalAssets: number;
  liabilityLines: FinancialStatementLineDto[];
  totalLiabilities: number;
  equityLines: FinancialStatementLineDto[];
  /** ACCOUNTING-11 — filas calculadas (sin asiento): resultado del ejercicio y no cerrado de ejercicios anteriores. */
  currentYearResult: number;
  priorYearsUnclosedResult: number;
  /** Incluye las dos filas calculadas. */
  totalEquity: number;
  difference: number;
  isBalanced: boolean;
  completeness: AccountingCompleteness;
}

/**
 * Consume `AccountingController`. `journal-entries*` es solo lectura (ACCOUNTING-LEDGER-
 * VISIBILITY-01) — el motor de contabilización sigue siendo responsabilidad exclusiva del
 * backend (Posting Engine). `accounts*` sí admite Create/Update/Enable/Disable
 * (ACCOUNTING-CHART-OF-ACCOUNTS-02) — administración del Plan de Cuentas, nunca del motor.
 * `reports/*` (ACCOUNTING-REPORTS-09 / ACCOUNTING-FINANCIAL-STATEMENTS-10) es solo lectura —
 * nunca recalcula, solo lee JournalEntry/JournalEntryLine ya contabilizados; desde
 * ACCOUNTING-FINANCIAL-STATEMENTS-10 el backend expone esas rutas vía
 * `AccountingReportsController` (split mecánico, misma ruta `api/v1/accounting/reports/*`).
 * `posting-rules*` (ACCOUNTING-11): listado, catálogo de hechos soportados y administración
 * (crear regla faltante, reemplazar líneas, activar/desactivar) con `accounting.rules.manage`.
 */
// ── ACCOUNTING-CONTINUITY-01 (espejo de AccountingContinuityDtos.cs en ERP.Application) ──

export type AccountingOperationalMode = "Enabled" | "Disabled";
export type AccountingPostingStatus = "Pending" | "Failed" | "Posted" | "Canceled";
export type AccountingPostingAttemptTrigger = "Initial" | "Manual";

export interface AccountingOperationalPolicyVersionDto {
  id: string;
  mode: AccountingOperationalMode;
  effectiveFrom: string;
  effectiveTo: string | null;
  reason: string | null;
  createdAt: string;
  createdBy: string;
}

export interface AccountingOperationalPolicyDto {
  isAccountingRequired: boolean;
  isConfigured: boolean;
  currentMode: AccountingOperationalMode | null;
  today: string;
  disabledAvailable: boolean;
  /** Fecha de apertura: la primera activación debe regir desde esa fecha o antes. */
  openingBalanceDate: string | null;
  versions: AccountingOperationalPolicyVersionDto[];
}

export interface SetAccountingOperationalModePayload {
  mode: AccountingOperationalMode;
  effectiveFrom: string;
  reason: string | null;
}

export interface AccountingPostingDto {
  id: string;
  sourceModule: string;
  factType: string;
  sourceEventId: string;
  sourceDocumentNumber: string | null;
  businessDate: string;
  entryDate: string;
  status: AccountingPostingStatus;
  errorCode: string | null;
  errorMessage: string | null;
  attempts: number;
  lastAttemptAtUtc: string | null;
  journalEntryId: string | null;
  createdAt: string;
  createdBy: string;
}

export interface AccountingPostingAttemptDto {
  reason: string | null;
  id: string;
  attemptNumber: number;
  trigger: AccountingPostingAttemptTrigger;
  triggeredBy: string;
  correlationId: string | null;
  startedAtUtc: string;
  finishedAtUtc: string;
  outcome: AccountingPostingStatus;
  errorCode: string | null;
  errorMessage: string | null;
  journalEntryId: string | null;
}

export interface AccountingPostingBatchItemDto {
  id: string;
  outcome: "Attempted" | "AlreadyResolved" | "NotFound" | "NotAttempted";
  posting: AccountingPostingDto | null;
  errorMessage?: string | null;
}
export interface AccountingPostingBatchReprocessDto {
  correlationId: string;
  items: AccountingPostingBatchItemDto[];
  summary: { requested: number; attempted: number; alreadyResolved: number; notFound: number; notAttempted: number };
}

export interface AccountingPostingDetailDto {
  posting: AccountingPostingDto;
  attemptHistory: AccountingPostingAttemptDto[];
}

// ── ACCOUNTING-07 (espejo de AccountingPeriodDto/AccountingFiscalYearDto/
// AccountingPeriodClosureReadinessDto en ERP.Application) ──

export type AccountingPeriodStatus = "Open" | "Closed" | "Locked";

export interface AccountingPeriodDto {
  id: string;
  fiscalYear: number;
  periodNumber: number;
  startDate: string;
  endDate: string;
  status: AccountingPeriodStatus;
  closedAtUtc: string | null;
  closedBy: string | null;
  closedByName: string | null;
  lockedAtUtc: string | null;
  lockedBy: string | null;
  lockedByName: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface CreateAccountingPeriodPayload {
  fiscalYear: number;
  periodNumber: number;
  startDate: string;
  endDate: string;
}

export interface AccountingFiscalYearDto {
  fiscalYear: number;
  createdCount: number;
  periods: AccountingPeriodDto[];
}

/** Solo un período Open es elegible; `canClose` = elegible + terminado (fecha empresa) + completo. */
export interface AccountingPeriodClosureReadinessDto {
  periodId: string;
  status: AccountingPeriodStatus;
  isEligible: boolean;
  hasEnded: boolean;
  companyToday: string;
  canClose: boolean;
  completeness: AccountingCompleteness | null;
}

// ── ACCOUNTING-12D (espejo de FiscalYearClosingDto en ERP.Application) ──

export type FiscalYearClosingStatus = "NotGenerated" | "Draft" | "Posted";

/** Estado del cierre anual por ejercicio; `result` = Ingresos − Costos − Gastos trasladado a patrimonio. */
export interface FiscalYearClosingDto {
  fiscalYear: number;
  status: FiscalYearClosingStatus;
  journalEntryId: string | null;
  entryNumber: number | null;
  entryDate: string | null;
  result: number | null;
  lastPeriodId: string | null;
  lastPeriodStatus: AccountingPeriodStatus | null;
}

/** Hecho del asiento de cierre anual (SourceEventType); se publica con el flujo de manuales. */
export const FISCAL_YEAR_CLOSING_FACT = "FiscalYearClosing";

export interface ManualJournalLine { accountId: string; description: string | null; debit: number; credit: number }
export interface ManualJournalPayload { entryDate: string; concept: string; reference: string | null; lines: ManualJournalLine[] }
export interface ManualJournalResult { id: string; status: string; version: number; entryNumber: number | null }
export interface ManualJournalInfo {
  reference: string | null; version: number; createdBy: string; updatedBy: string | null;
  discardedAtUtc: string | null; discardedBy: string | null; discardReason: string | null;
  attempts: { id: string; attemptedAtUtc: string; attemptedBy: string; success: boolean;
    errorCode: string | null; errorMessage: string | null; idempotencyKey: string }[];
}

export const accountingApi = {
  createManualJournal: (payload: ManualJournalPayload & { idempotencyKey: string }) =>
    apiPost<ManualJournalResult>(`${BASE}/manual-journal-entries`, payload),
  editManualJournal: (id: string, version: number, payload: ManualJournalPayload) =>
    apiPut<ManualJournalResult>(`${BASE}/manual-journal-entries/${id}`, { ...payload, id, version }),
  postManualJournal: (id: string, version: number, idempotencyKey: string) =>
    apiPost<ManualJournalResult>(`${BASE}/manual-journal-entries/${id}/post`, { id, version, idempotencyKey }),
  discardManualJournal: (id: string, version: number, reason: string) =>
    apiPost<ManualJournalResult>(`${BASE}/manual-journal-entries/${id}/discard`, { id, version, reason }),
  reverseManualJournal: (id: string, effectiveDate: string, reason: string) =>
    apiPost<ManualJournalResult>(`${BASE}/manual-journal-entries/${id}/reverse`, { id, effectiveDate, reason }),
  listAccounts: () => apiGet<AccountDto[]>(`${BASE}/accounts`),

  getAccountById: (id: string) => apiGet<AccountDto>(`${BASE}/accounts/${id}`),

  getAccountByCode: (code: string) =>
    apiGet<AccountDto>(`${BASE}/accounts/by-code/${encodeURIComponent(code)}`),

  createAccount: (payload: CreateAccountPayload) =>
    apiPost<AccountDto>(`${BASE}/accounts`, payload),

  updateAccount: (id: string, payload: UpdateAccountPayload) =>
    apiPatch<AccountDto>(`${BASE}/accounts/${id}`, payload),

  enableAccount: (id: string) => apiPatch<AccountDto>(`${BASE}/accounts/${id}/enable`, {}),

  disableAccount: (id: string) => apiPatch<AccountDto>(`${BASE}/accounts/${id}/disable`, {}),

  listPostingRules: () => apiGet<PostingRuleDto[]>(`${BASE}/posting-rules`),

  getPostingFactCatalog: () => apiGet<PostingFactCatalogItemDto[]>(`${BASE}/posting-rules/catalog`),

  createPostingRule: (payload: { sourceModule: string; factType: string; lines: PostingRuleLinePayload[] }) =>
    apiPost<PostingRuleDto>(`${BASE}/posting-rules`, payload),

  updatePostingRule: (id: string, lines: PostingRuleLinePayload[]) =>
    apiPatch<PostingRuleDto>(`${BASE}/posting-rules/${id}`, { id, lines }),

  enablePostingRule: (id: string) => apiPatch<PostingRuleDto>(`${BASE}/posting-rules/${id}/enable`, {}),

  disablePostingRule: (id: string) => apiPatch<PostingRuleDto>(`${BASE}/posting-rules/${id}/disable`, {}),

  listJournalEntries: (page = 1, pageSize = 20, filter: JournalEntriesFilter = {}) => {
    const params = new URLSearchParams();
    params.set("pageNumber", String(page));
    params.set("pageSize", String(pageSize));
    if (filter.manual !== undefined) params.set("manual", String(filter.manual));
    if (filter.status) params.set("status", filter.status);
    if (filter.fromDate) params.set("fromDate", filter.fromDate);
    if (filter.toDate) params.set("toDate", filter.toDate);
    if (filter.sourceModule) params.set("sourceModule", filter.sourceModule);
    return apiGet<GetJournalEntriesResponse>(`${BASE}/journal-entries?${params}`);
  },

  getJournalEntryById: (id: string) =>
    apiGet<JournalEntryDetailDto>(`${BASE}/journal-entries/${id}`),

  getJournalEntriesBySource: (sourceModule: string, sourceDocumentId: string) =>
    apiGet<JournalEntryListItemDto[]>(
      `${BASE}/journal-entries/by-source/${encodeURIComponent(sourceModule)}/${sourceDocumentId}`,
    ),

  getGeneralJournalReport: (params: {
    fromDate: string;
    toDate: string;
    sourceModule?: string;
    search?: string;
    pageNumber?: number;
    pageSize?: number;
  }) => {
    const qs = new URLSearchParams();
    qs.set("fromDate", params.fromDate);
    qs.set("toDate", params.toDate);
    if (params.sourceModule) qs.set("sourceModule", params.sourceModule);
    if (params.search) qs.set("search", params.search);
    qs.set("pageNumber", String(params.pageNumber ?? 1));
    qs.set("pageSize", String(params.pageSize ?? 50));
    return apiGet<GetGeneralJournalReportResponse>(`${BASE}/reports/general-journal?${qs}`);
  },

  getGeneralLedgerReport: (params: {
    fromDate: string;
    toDate: string;
    accountId?: string;
    accountCodeFrom?: string;
    accountCodeTo?: string;
  }) => {
    const qs = new URLSearchParams();
    qs.set("fromDate", params.fromDate);
    qs.set("toDate", params.toDate);
    if (params.accountId) qs.set("accountId", params.accountId);
    if (params.accountCodeFrom) qs.set("accountCodeFrom", params.accountCodeFrom);
    if (params.accountCodeTo) qs.set("accountCodeTo", params.accountCodeTo);
    return apiGet<GetGeneralLedgerReportResponse>(`${BASE}/reports/general-ledger?${qs}`);
  },

  getTrialBalanceReport: (params: {
    fromDate: string;
    toDate: string;
    includeZeroMovementAccounts?: boolean;
  }) => {
    const qs = new URLSearchParams();
    qs.set("fromDate", params.fromDate);
    qs.set("toDate", params.toDate);
    if (params.includeZeroMovementAccounts) qs.set("includeZeroMovementAccounts", "true");
    return apiGet<GetTrialBalanceReportResponse>(`${BASE}/reports/trial-balance?${qs}`);
  },

  getIncomeStatementReport: (params: { fromDate: string; toDate: string }) => {
    const qs = new URLSearchParams();
    qs.set("fromDate", params.fromDate);
    qs.set("toDate", params.toDate);
    return apiGet<GetIncomeStatementReportResponse>(`${BASE}/reports/income-statement?${qs}`);
  },

  getBalanceSheetReport: (params: { asOfDate: string }) => {
    const qs = new URLSearchParams();
    qs.set("asOfDate", params.asOfDate);
    return apiGet<GetBalanceSheetReportResponse>(`${BASE}/reports/balance-sheet?${qs}`);
  },

  // ACCOUNTING-CONTINUITY-01 — modo operativo por empresa y obligaciones contables durables.
  getOperationalPolicy: () =>
    apiGet<AccountingOperationalPolicyDto>(`${BASE}/operational-policy`),

  setOperationalMode: (payload: SetAccountingOperationalModePayload) =>
    apiPut<AccountingOperationalPolicyDto>(`${BASE}/operational-policy`, payload),

  listPostings: (filters: { status?: AccountingPostingStatus | ""; sourceModule?: string }) => {
    const params = new URLSearchParams();
    if (filters.status) params.set("status", filters.status);
    if (filters.sourceModule) params.set("sourceModule", filters.sourceModule);
    const qs = params.toString();
    return apiGet<AccountingPostingDto[]>(`${BASE}/postings${qs ? `?${qs}` : ""}`);
  },

  getPosting: (id: string) => apiGet<AccountingPostingDetailDto>(`${BASE}/postings/${id}`),

  reprocessPosting: (id: string, reason: string) =>
    apiPost<AccountingPostingDto>(`${BASE}/postings/${id}/reprocess`, { reason }),
  reprocessPostings: (ids: string[], reason: string) =>
    apiPost<AccountingPostingBatchReprocessDto>(`${BASE}/postings/reprocess`, { ids, reason }),

  // ACCOUNTING-07 — períodos contables.
  listPeriods: () => apiGet<AccountingPeriodDto[]>(`${BASE}/accounting-periods`),
  createPeriod: (payload: CreateAccountingPeriodPayload) =>
    apiPost<AccountingPeriodDto>(`${BASE}/accounting-periods`, payload),
  generateFiscalYear: (fiscalYear: number) =>
    apiPost<AccountingFiscalYearDto>(`${BASE}/accounting-periods/fiscal-years`, { fiscalYear }),
  getPeriodClosureReadiness: (id: string) =>
    apiGet<AccountingPeriodClosureReadinessDto>(`${BASE}/accounting-periods/${id}/closure-readiness`),
  closePeriod: (id: string) =>
    apiPatch<AccountingPeriodDto>(`${BASE}/accounting-periods/${id}/close`, {}),
  lockPeriod: (id: string) =>
    apiPatch<AccountingPeriodDto>(`${BASE}/accounting-periods/${id}/lock`, {}),
  listFiscalYearClosings: () =>
    apiGet<FiscalYearClosingDto[]>(`${BASE}/accounting-periods/fiscal-year-closings`),
  generateFiscalYearClosing: (fiscalYear: number) =>
    apiPost<FiscalYearClosingDto>(`${BASE}/accounting-periods/fiscal-years/${fiscalYear}/closing-entry`, {}),
};
