export interface CompanyLogo {
  id: string;
  url: string;
  lastUpdatedAt: string;
}

export interface CompanyProfile {
  id: string;
  taxIdentificationNumber: string;
  taxIdentificationStatus: "Pending" | "Verified" | "Invalid";
  isTemporaryTaxIdentification: boolean;
  legalName: string;
  tradeName: string | null;
  corporateEmail: string | null;
  phone: string | null;
  website: string | null;
  countryCode: string;
  currencyCode: string;
  timezone: string;
  legalRepName: string | null;
  legalRepPosition: string | null;
  legalRepIdNumber: string | null;
  legalRepEmail: string | null;
  legalRepPhone: string | null;
  taxRegimeCode: string | null;
  isAccountingReq: boolean;
  specialTaxpayerNo: string | null;
  isForeignTrade: boolean;
  withholdsRenta: boolean;
  withholdsVat: boolean;
  /** Anexo 21 — resolución de agente de retención (sin ceros a la izquierda); null = no designada. */
  retentionAgentResolutionNo: string | null;
  /** Fecha de negocio "YYYY-MM-DD" desde la que rige la designación. */
  retentionAgentEffectiveFrom: string | null;
  /** Anexo 24 — resolución de Gran Contribuyente; null = no calificada. */
  largeTaxpayerResolutionNo: string | null;
  largeTaxpayerEffectiveFrom: string | null;
  languageCode: string;
  operationalStatus: string;
  onboardingCompleted: boolean;
  extraLegend: string | null;
  logo: CompanyLogo | null;
  alternateLogo: CompanyLogo | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
  createdBy: string | null;
  updatedBy: string | null;
}

export interface UpdateCompanyProfilePayload {
  legalName: string;
  tradeName?: string | null;
  corporateEmail?: string | null;
  phone?: string | null;
  website?: string | null;
  currencyCode: string;
  timezone: string;
  legalRepName?: string | null;
  legalRepPosition?: string | null;
  legalRepIdNumber?: string | null;
  legalRepEmail?: string | null;
  legalRepPhone?: string | null;
}

export interface UpdateCompanyFiscalPayload {
  taxRegimeCode?: string | null;
  isAccountingReq: boolean;
  specialTaxpayerNo?: string | null;
  isForeignTrade: boolean;
  withholdsRenta: boolean;
  withholdsVat: boolean;
  retentionAgentResolutionNo?: string | null;
  retentionAgentEffectiveFrom?: string | null;
  largeTaxpayerResolutionNo?: string | null;
  largeTaxpayerEffectiveFrom?: string | null;
}

export interface UpdateCompanyOperationPayload {
  languageCode: string;
}

export interface UpdateCompanyDocumentsPayload {
  extraLegend?: string | null;
}

/**
 * CONFIG-FOUNDATION-P1-02: marca de empresa tipada — ya no un JSON crudo
 * (Company.BrandingConfiguration fue eliminado). Respaldada por org_settings vía
 * ICompanyBrandingResolver. El logo no viaja aquí: sigue siendo CompanyProfile.logo/alternateLogo
 * (archivo, MediaFile) — duplicarlo aquí sería una segunda fuente de verdad.
 */
export interface CompanyBrandingDto {
  primaryColor: string | null;
  secondaryColor: string | null;
  slogan: string | null;
  documentFooterText: string | null;
}

export interface UpdateCompanyBrandingPayload {
  primaryColor?: string | null;
  secondaryColor?: string | null;
  slogan?: string | null;
  documentFooterText?: string | null;
}

export type ConsumerFinalMaxAmountSource =
  | "Manual"
  | "TaxRegimeDefault"
  | "Fallback";

/**
 * Política fiscal efectiva de Consumidor Final. BlockConsumerFinalCredit siempre es `true`
 * (regla fija, no editable) — se expone tal cual la calcula el backend, nunca hardcodeada aquí.
 * Los dos mensajes ya vienen formateados por el backend (incluyen el monto máximo).
 */
export interface SalesFiscalPolicy {
  blockConsumerFinalCredit: boolean;
  consumerFinalMaxAmount: number;
  consumerFinalMaxAmountSource: ConsumerFinalMaxAmountSource;
  taxRegimeCode: string | null;
  creditBlockedMessage: string;
  amountExceededMessage: string;
}

/** ADR-032 — responsabilidad de la empresa de aplicar un impuesto especial en sus ventas. */
export interface CompanySpecialTaxResponsibility {
  /** "3" ICE, "5" IRBPNR. */
  sriTaxCategoryCode: string;
  name: string;
  isResponsibleOnSales: boolean;
}

export interface UpdateConsumerFinalMaxAmountPayload {
  consumerFinalMaxAmount: number;
}

/**
 * COMPANY-OPERATING-SETUP-01 — checklist de preparación operativa. Deliberadamente sin texto:
 * el backend solo calcula estado/código, el frontend resuelve label/mensaje vía i18n a partir de
 * `code` (ver OperationalReadinessSection.tsx). No expone entidades de dominio.
 */
export type ReadinessStatus = "Ready" | "Warning" | "Missing" | "NotApplicable";
export type ReadinessSeverity = "Info" | "Warning" | "Blocking";
export type ReadinessBlockingArea =
  | "Sales"
  | "ElectronicInvoicing"
  | "Inventory"
  | "CashRegister";

/**
 * Identificador semántico de la pantalla owner donde se corrige el ítem — el backend nunca
 * conoce el router de React. `operationalReadinessActionRoutes.ts` traduce cada valor a su ruta
 * concreta de React Router; si el backend agrega un target nuevo sin mapeo, el ítem simplemente
 * no muestra acción (fail-safe, nunca navega a una ruta inventada).
 */
export type ReadinessActionTarget =
  | "CompanyProfile"
  | "CompanyBranding"
  | "CompanyFiscalSettings"
  | "CompanySalesSettings"
  | "DecimalSettings"
  | "Branches"
  | "Establishments"
  | "EmissionPoints"
  | "Warehouses"
  | "CashRegisters"
  | "PriceLists"
  | "ElectronicInvoicingSettings"
  | "Items"
  | "AccountingSettings"
  | "PhysicalDocumentAuthorizations";

export interface CompanyOperationalReadinessItem {
  code: string;
  status: ReadinessStatus;
  severity: ReadinessSeverity;
  /** Capacidades no disponibles mientras el ítem esté Missing o Warning (vacío si ninguna). */
  blockingAreas: ReadinessBlockingArea[];
  actionTarget: ReadinessActionTarget | null;
}

export interface CompanyOperationalReadinessSection {
  code: string;
  status: ReadinessStatus;
  items: CompanyOperationalReadinessItem[];
}

/**
 * Validación fiscal de la emisión de una caja, separada de su estado operativo. `Pending`: la
 * política de emisión (electrónica o física) del punto reporta requisitos. `NotVerified`: punto
 * físico que cumple los requisitos verificables localmente; la autorización del SRI no se
 * certifica — nunca se presenta como autorizado.
 */
export type ReadinessFiscalStatus = "Verified" | "Pending" | "NotVerified" | "NotApplicable";

/** Caja activa de la sucursal activa; `requirementCodes` referencia `code` de los ítems de `sections`. */
export interface CompanyOperationalReadinessCashRegister {
  cashRegisterId: string;
  code: string;
  name: string;
  emissionPointId: string | null;
  establishmentCode: string | null;
  emissionPointCode: string | null;
  emissionType: string | null;
  operationalStatus: ReadinessStatus;
  fiscalStatus: ReadinessFiscalStatus;
  requirementCodes: string[];
}

/** Preparación de la empresa en la sucursal activa (`branchId`, la enviada como X-Branch-Id). */
export interface CompanyOperationalReadiness {
  branchId: string;
  overallStatus: ReadinessStatus;
  canSell: boolean;
  canIssueElectronicInvoices: boolean;
  canUseInventory: boolean;
  canUseCashRegister: boolean;
  sections: CompanyOperationalReadinessSection[];
  cashRegisters: CompanyOperationalReadinessCashRegister[];
}
