import type { BadgeVariant } from "../../../components/PageShell";
import type {
  CustomerAdvanceDto,
  CustomerAdvanceMovementType,
  CustomerAdvanceOrigin,
  CustomerAdvanceStatus,
} from "../api/customerAdvanceService";

export const CUSTOMER_ADVANCES_ROUTE = "/finance/customer-advances";

export const CUSTOMER_ADVANCE_PERMISSIONS = {
  create: "finance.customer-advances.create",
  apply: "finance.customer-advances.apply",
  reverse: "finance.customer-advances.reverse",
  refund: "finance.customer-advances.refund",
} as const;

/** Permisos que exigen las API de cada selector; Anticipos no los concede ni los sustituye. */
export const CUSTOMER_ADVANCE_LOOKUP_PERMISSIONS = {
  customers: "masterdata.businesspartners.view",
  bankAccounts: "treasury.banks.accounts.view",
  cashRegisters: "caja.view",
  receivables: "sales.view",
  // Consulta de facturas y devoluciones de Ventas (GET /sales/{id}, /sales/returns/{id}).
  salesDocuments: "sales.view",
} as const;

/** Rutas de los documentos de Ventas vinculados a un anticipo (detalle de factura y devolución). */
export const SALES_DOCUMENT_ROUTES = {
  invoice: (salesInvoiceId: string) => `/sales?invoiceId=${salesInvoiceId}`,
  salesReturn: (salesReturnId: string) => `/sales/returns/${salesReturnId}`,
} as const;

export const advanceOriginKey = (origin: CustomerAdvanceOrigin) =>
  `finance.customerAdvances.origin.${origin}`;

export const advanceStatusKey = (status: CustomerAdvanceStatus) =>
  `finance.customerAdvances.status.${status}`;

export const advanceStatusVariant = (status: CustomerAdvanceStatus): BadgeVariant =>
  status === "Confirmed" ? "green" : "gray";

export const movementTypeKey = (type: CustomerAdvanceMovementType) =>
  `finance.customerAdvances.movement.${type}`;

const MOVEMENT_VARIANT: Record<CustomerAdvanceMovementType, BadgeVariant> = {
  Received: "green",
  Application: "blue",
  ReversalOfApplication: "orange",
  Refund: "red",
  ReversalOfRefund: "orange",
  IncomeReversed: "gray",
  SourceCancelled: "gray",
  SalesReturnCredit: "green",
  InvoiceApplication: "blue",
  ReversalOfInvoiceApplication: "orange",
};

export const movementTypeVariant = (type: CustomerAdvanceMovementType) => MOVEMENT_VARIANT[type];

const BALANCE_INCREASES: readonly CustomerAdvanceMovementType[] = [
  "Received",
  "SalesReturnCredit",
  "ReversalOfApplication",
  "ReversalOfRefund",
  "ReversalOfInvoiceApplication",
];

/** Sentido del movimiento sobre el saldo del anticipo (mismo criterio que el dominio). */
export const movementBalanceSign = (type: CustomerAdvanceMovementType): 1 | -1 =>
  BALANCE_INCREASES.includes(type) ? 1 : -1;

/**
 * Anticipo directo sin aplicaciones ni devoluciones vigentes: condición del servidor para anular o
 * revertir el ingreso (un saldo por devolución de venta no admite ninguna de las dos).
 */
export const isIntactAdvance = (advance: CustomerAdvanceDto) =>
  advance.origin === "Direct" &&
  advance.status === "Confirmed" &&
  advance.availableAmount === advance.originalAmount;

/** Separa el destino codificado en el formulario ("bank:<id>" | "cash:<id>"). */
export function splitDestination(destination: string) {
  return {
    companyBankAccountId: destination.startsWith("bank:") ? destination.slice(5) : null,
    cashRegisterId: destination.startsWith("cash:") ? destination.slice(5) : null,
  };
}

export const joinDestination = (bankAccountId: string | null, cashRegisterId: string | null) =>
  cashRegisterId ? `cash:${cashRegisterId}` : bankAccountId ? `bank:${bankAccountId}` : "";
