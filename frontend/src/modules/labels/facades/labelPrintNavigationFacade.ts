/**
 * labelPrintNavigationFacade — superficie pública para abrir el formulario operativo de etiquetas
 * (`/labels/print`) desde otros módulos (Ítems) con una selección precargada.
 *
 * Solo viajan referencias (ítem y, si existen, variante/presentación explícitas). Nunca precios,
 * datos comerciales ni permisos: el servidor resuelve y autoriza todo en prepare/generate.
 * La selección vive en memoria (ticket de un solo destino ligado a tenant, empresa, usuario y
 * versión de sesión); el estado de navegación transporta únicamente su identificador opaco. Una
 * recarga, otra empresa u otra sesión la descartan; abrir una nueva selección invalida la anterior.
 * Nada se guarda en almacenamiento persistente.
 */
import { useNavigate } from "react-router-dom";
import { useAuthStore } from "../../../store/authStore";

export const LABEL_PRINT_ROUTE = "/labels/print";
export const LABEL_PRINT_MAX_REFERENCES = 200;

export type LabelPrintReference = { itemId: string; variantId?: string | null; packagingLevelId?: string | null };
export type LabelPrintSelectionResult =
  | { status: "none" }
  | { status: "discarded" }
  | { status: "accepted"; context: "Items"; rows: Required<LabelPrintReference>[] };

type Owner = { tenantId: string; companyId: string | null; userId: string; epoch: number };
type Ticket = Owner & { rows: Required<LabelPrintReference>[] };

const STATE_KEY = "labelPrintSelection";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const tickets = new Map<string, Ticket>();

function currentOwner(): Owner | null {
  const { user, isAuthenticated, companySessionVersion } = useAuthStore.getState();
  if (!isAuthenticated || !user?.userId || !user.tenantId) return null;
  return { tenantId: user.tenantId, companyId: user.companyId ?? null, userId: user.userId, epoch: companySessionVersion };
}
const sameOwner = (a: Owner, b: Owner) => a.tenantId === b.tenantId && a.companyId === b.companyId && a.userId === b.userId && a.epoch === b.epoch;
const optionalGuid = (value: string | null | undefined) => value == null || value === "" || GUID.test(value);

/** Normalized references, or null when the selection is empty, exceeds the limit or carries malformed ids. */
function normalize(rows: readonly LabelPrintReference[]): Required<LabelPrintReference>[] | null {
  if (rows.length === 0 || rows.length > LABEL_PRINT_MAX_REFERENCES) return null;
  if (!rows.every(r => GUID.test(r.itemId) && optionalGuid(r.variantId) && optionalGuid(r.packagingLevelId))) return null;
  return rows.map(r => ({ itemId: r.itemId, variantId: r.variantId || null, packagingLevelId: r.packagingLevelId || null }));
}

/** Opens `/labels/print` in context Items with the given references; returns false when rejected. */
export function useOpenLabelPrint() {
  const navigate = useNavigate();
  return (rows: readonly LabelPrintReference[]): boolean => {
    const owner = currentOwner();
    const normalized = normalize(rows);
    if (!owner || !normalized) return false;
    // Only the latest valid selection stays available: a new ticket invalidates every previous one.
    tickets.clear();
    const id = crypto.randomUUID();
    tickets.set(id, { ...owner, rows: normalized });
    void navigate(LABEL_PRINT_ROUTE, { state: { [STATE_KEY]: id } });
    return true;
  };
}

/** Resolves the navigation state against the current tenant, company, user and session. */
export function readLabelPrintSelection(state: unknown): LabelPrintSelectionResult {
  const id = state && typeof state === "object" ? (state as Record<string, unknown>)[STATE_KEY] : undefined;
  if (id === undefined) return { status: "none" };
  const ticket = typeof id === "string" ? tickets.get(id) : undefined;
  const owner = currentOwner();
  if (!ticket || !owner || !sameOwner(ticket, owner)) {
    if (typeof id === "string") tickets.delete(id);
    return { status: "discarded" };
  }
  return { status: "accepted", context: "Items", rows: ticket.rows.map(r => ({ ...r })) };
}
