import { useAuthStore } from "../store/authStore";
import { useAsync } from "./useAsync";

type AuthState = ReturnType<typeof useAuthStore.getState>;

/**
 * Identidad de la sesión empresarial activa. Incluye la empresa porque `logout` reinicia
 * `companySessionVersion`: la versión sola podría repetirse con otra empresa.
 */
export function companySessionKey(state: AuthState = useAuthStore.getState()): string {
  return `${state.user?.companyId ?? ""}:${state.companySessionVersion}`;
}

/**
 * `useAsync` para datos de la empresa activa: refetch automático al cambiar de sesión empresarial y,
 * mientras llega la respuesta nueva, los datos de la sesión anterior no se exponen (`data` nulo, cargando).
 * Usar en queries operacionales multiempresa para no omitir el aislamiento de sesión.
 */
export function useCompanyScopedAsync<T>(
  fn: () => Promise<T>,
  enabled = true,
  extraDeps: readonly unknown[] = [],
) {
  const session = useAuthStore(companySessionKey);
  const state = useAsync(
    () => fn().then((value) => ({ session, value })),
    enabled,
    [session, ...extraDeps],
  );
  if (state.data && state.data.session !== session)
    return { ...state, data: null, loading: state.loading || (enabled && !state.error) };
  return { ...state, data: state.data ? state.data.value : null };
}
