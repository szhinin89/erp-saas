import axios, { type AxiosRequestConfig } from "axios";
import { fullLogout } from "../../lib/session/fullLogout";
import {
  clearAccessToken,
  getAccessToken,
} from "../../lib/session/authTokenMemory";
import { shouldAttemptTokenRefresh } from "./authRefreshPolicy";
import { refreshSessionToken } from "../../lib/session/refreshSessionToken";
import { getCorrelationId } from "../../lib/observability/requestContext";
import { logDevApiRequest } from "../../lib/observability/devApiLog";
import { useAuthStore } from "../../store/authStore";
import { useActiveBranchStore } from "../../store/activeBranchStore";
import { useSessionStore } from "../../store/sessionStore";

/**
 * Cliente HTTP centralizado.
 *
 * Tokens:
 * - Access token: memoria (`authTokenMemory`) + espejo en Zustand (no persistido).
 * - Refresh token: cookie httpOnly del backend (`withCredentials: true`).
 * - Refresh coordinado: `authRefreshManager` (Web Locks + BroadcastChannel + single-flight).
 */

const viteApiBase =
  (import.meta.env.VITE_API_URL as string | undefined)?.trim() ?? "";

export const api = axios.create({
  baseURL: viteApiBase.length > 0 ? viteApiBase : "",
  headers: { "Content-Type": "application/json" },
  withCredentials: true,
});

/** @deprecated Usar resetRefreshSessionFlight vía fullLogout. Mantener por compatibilidad de tests. */
export function resetAuthTransportState() {
  /* cola duplicada eliminada — refreshSessionToken dedupe en authRefreshManager */
}

function inferRequestMode(url: string): "masterdata" | "legacy" {
  return url.includes("/api/v1/master/business-partners")
    ? "masterdata"
    : "legacy";
}

api.interceptors.request.use((config) => {
  const token = getAccessToken();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }

  const correlationId = getCorrelationId();
  config.headers["x-correlation-id"] = correlationId;

  const { user, companySessionVersion } = useAuthStore.getState();
  if (user?.companyId) {
    config.headers["X-Company-Id"] = user.companyId;
  }
  config.headers["x-company-session-version"] = String(companySessionVersion);

  const { branch } = useActiveBranchStore.getState();
  if (branch?.id) {
    config.headers["X-Branch-Id"] = branch.id;
  }

  if (import.meta.env.DEV) {
    const url = String(config.url ?? "");
    logDevApiRequest({
      endpoint: url,
      mode: inferRequestMode(url),
      method: (config.method ?? "get").toUpperCase(),
    });
  }

  return config;
});

/**
 * Código de `BranchScopeException` (backend, BranchScopeBehavior/IBranchAccessGuard): indica
 * que la sucursal en `activeBranchStore` específicamente ya no es válida para la empresa activa
 * (revocada después de resolverse en /session/context, o persistida de un contexto anterior) —
 * ver ZH-AUTH-BRANCH-CONTEXT-EXPENSES-AUDIT-12.
 *
 * ERP-CORE-BRANCH-SESSION-PERSISTENCE-01: `COMPANY_SCOPE_FORBIDDEN` se sacó deliberadamente de
 * este conjunto — es el código genérico de CUALQUIER `CompanyScopeException` (sin empresa
 * seleccionada, membership inválida, mismatch de empresa en el body, tenant inactivo — ver
 * ExceptionMiddleware), ninguna de esas causas dice nada sobre si la sucursal sigue siendo
 * válida. Tratarlo como "sucursal inválida" borraba una sucursal recién elegida y correcta ante
 * cualquier 403 de scope de empresa no relacionado (reproducido navegando a Ítems: dos requests
 * ICompanyScopedRequest, nunca branch-scoped, disparaban esto y reabrían el modal de sucursal
 * sin motivo). Un 403 de company-scope debe manejarse por su cuenta (o revalidar company vía su
 * propio flujo), nunca resetear la sucursal.
 */
const BRANCH_CONTEXT_INVALID_CODES = new Set(["BRANCH_SCOPE_FORBIDDEN"]);

/**
 * ZH-PLATFORM-F3 — rechazos del techo comercial del tenant (ManagedSaaS). El mensaje al usuario lo
 * trae el envelope (catálogo del backend); aquí solo se refrescan sesión y menú porque los derechos
 * efectivos pudieron cambiar.
 */
export const COMMERCIAL_REJECTION_CODES = new Set([
  "COMMERCIAL_CAPABILITY_UNAVAILABLE",
  "COMMERCIAL_ACCESS_RESTRICTED",
]);

api.interceptors.response.use(
  (res) => res,
  async (error) => {
    const originalRequest = error.config as AxiosRequestConfig & {
      _retry?: boolean;
    };
    const status = error.response?.status as number | undefined;
    const url = (originalRequest?.url ?? "") as string;

    if (status === 403) {
      const code = (error.response?.data as { code?: string } | undefined)?.code;
      if (code && BRANCH_CONTEXT_INVALID_CODES.has(code)) {
        // Limpiar en vez de dejar la pantalla con un error seco: useBranchGate (AppLayout) ya
        // reacciona a branch=null reabriendo el selector de sucursal automáticamente — reusa
        // esa arquitectura existente en lugar de inventar un mensaje/flujo nuevo aquí.
        useActiveBranchStore.getState().clear();
      }
      if (code && COMMERCIAL_REJECTION_CODES.has(code)) {
        useSessionStore.getState().notifyCommercialRejection();
      }
    }

    if (
      !shouldAttemptTokenRefresh(status, url, originalRequest._retry ?? false)
    ) {
      return Promise.reject(error);
    }

    originalRequest._retry = true;

    try {
      // force:true — el token en memoria en este punto es el mismo que el backend acaba de
      // rechazar con 401; sin forzar, refreshSessionToken() lo devolvía tal cual sin llamar a
      // /auth/refresh y el reintento de abajo fallaba otra vez con el mismo 401
      // (SALES-SAVE-401-AFTER-IDLE-SESSION-01, ver nota en authRefreshManager.ts).
      const newAccessToken = await refreshSessionToken({ force: true });
      originalRequest.headers = {
        ...originalRequest.headers,
        Authorization: `Bearer ${newAccessToken}`,
      };
      return api(originalRequest);
    } catch (refreshError) {
      clearAccessToken();
      // 429 means the refresh endpoint is rate-limiting this user (chain depth or burst limit).
      // Don't log out — let the user stay on the current page; the next navigation or retry
      // will re-attempt once the rate window resets. Logout only on definitive auth failures.
      const refreshStatus = (refreshError as { response?: { status?: number } })
        ?.response?.status;
      if (refreshStatus === 429) {
        return Promise.reject(refreshError);
      }
      fullLogout();
      window.location.href = "/login";
      return Promise.reject(refreshError);
    }
  },
);
