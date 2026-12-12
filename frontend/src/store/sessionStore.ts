import { create } from "zustand";
import { sessionService } from "../modules/session/api/sessionService";
import { useActiveBranchStore } from "./activeBranchStore";
import type { SessionContextDto } from "../types/session";
import {
  DEFAULT_COMPANY_TIME_ZONE,
  setCompanyTimeZone,
} from "../lib/formatters/dateFormatters";

interface SessionState {
  identity: SessionContextDto["identity"] | null;
  tenant: SessionContextDto["tenant"] | null;
  authorization: SessionContextDto["authorization"] | null;
  preferences: SessionContextDto["preferences"] | null;
  /** ZH-PLATFORM-F3 — estado comercial efectivo (null = Standalone/sin dato). */
  commercial: SessionContextDto["commercial"] | null;
  isLoaded: boolean;
  /** true mientras GET /session/context está en vuelo (bootstrap o refresh post switch-company). */
  isLoading: boolean;
  /**
   * ZH-PLATFORM-F3 — se incrementa cuando el backend rechaza por techo comercial
   * (COMMERCIAL_*): el menú y la sesión se vuelven a pedir (los derechos pudieron cambiar).
   */
  commercialEpoch: number;
  setSession: (dto: SessionContextDto) => void;
  refresh: () => Promise<void>;
  notifyCommercialRejection: () => void;
  clear: () => void;
}

/**
 * Estado de sesión enriquecido (identidad, empresa activa, roles/permisos,
 * preferencias) proveniente de GET /api/v1/session/context.
 * Solo en memoria — no se persiste en sessionStorage/localStorage.
 *
 * `isLoading` es consumido por `useBranchGate` para no decidir "sin sucursales" ni abrir el
 * selector mientras este fetch está en curso (ZH-AUTH-SESSION-HYDRATION-BRANCH-MODAL-10) —
 * evita la carrera contra GET /session/available-branches durante el bootstrap.
 */
/** Ventana mínima entre recargas por rechazo comercial (evita tormentas de peticiones). */
const COMMERCIAL_REFRESH_WINDOW_MS = 10_000;
let lastCommercialRefresh = 0;

export const useSessionStore = create<SessionState>()((set, get) => ({
  identity: null,
  tenant: null,
  authorization: null,
  preferences: null,
  commercial: null,
  commercialEpoch: 0,
  isLoaded: false,
  isLoading: false,

  setSession: (dto) => {
    setCompanyTimeZone(dto.tenant?.timezone);
    set({
      identity: dto.identity,
      tenant: dto.tenant,
      authorization: dto.authorization,
      preferences: dto.preferences,
      commercial: dto.commercial ?? null,
      isLoaded: true,
      isLoading: false,
    });
    useActiveBranchStore.getState().setBranch(dto.branch);
  },

  refresh: async () => {
    set({ isLoading: true });
    try {
      const dto = await sessionService.getContext();
      setCompanyTimeZone(dto.tenant?.timezone);
      set({
        identity: dto.identity,
        tenant: dto.tenant,
        authorization: dto.authorization,
        preferences: dto.preferences,
        commercial: dto.commercial ?? null,
        isLoaded: true,
        isLoading: false,
      });
      useActiveBranchStore.getState().setBranch(dto.branch);
    } catch (err) {
      // No dejamos `isLoading` colgado: si el fetch falla, useBranchGate debe poder
      // seguir con su fallback (GET /session/available-branches) en vez de bloquear
      // el selector de sucursal indefinidamente.
      set({ isLoading: false });
      throw err;
    }
  },

  notifyCommercialRejection: () => {
    const now = Date.now();
    if (now - lastCommercialRefresh < COMMERCIAL_REFRESH_WINDOW_MS) return;
    lastCommercialRefresh = now;
    set((state) => ({ commercialEpoch: state.commercialEpoch + 1 }));
    if (get().isLoaded)
      void get()
        .refresh()
        .catch(() => undefined);
  },

  clear: () => {
    setCompanyTimeZone(DEFAULT_COMPANY_TIME_ZONE);
    set({
      identity: null,
      tenant: null,
      authorization: null,
      preferences: null,
      commercial: null,
      isLoaded: false,
      isLoading: false,
    });
    useActiveBranchStore.getState().clear();
  },
}));
