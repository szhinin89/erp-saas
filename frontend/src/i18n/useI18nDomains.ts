import { useCallback, useEffect, useState } from "react";
import {
  areDomainsLoaded,
  ensureDomainsLoaded,
  registerMountedDomains,
  type Locale,
} from "./dictionaries";
import type { I18nDomain } from "./domains";
import { useOptionalI18n } from "./i18n";

/**
 * Disponibilidad de los dominios de una pantalla en el idioma activo. Se evalúa en cada render (no
 * depende de la primera carga de `React.lazy`), así que cubre revisitas y cambios de idioma. Un
 * fallo se reintenta una vez; después queda en `error` hasta que el usuario pida reintentar.
 * `domains` debe ser una referencia estable.
 */
export function useI18nDomains(domains: readonly I18nDomain[]) {
  const { locale } = useOptionalI18n();
  const [attempt, setAttempt] = useState<{ count: number; failed: Locale | null }>({
    count: 0,
    failed: null,
  });
  const ready = areDomainsLoaded(locale, domains);

  useEffect(() => registerMountedDomains(domains), [domains]);

  useEffect(() => {
    if (ready) return;
    // Al navegar o cambiar de idioma, el resultado pendiente deja de aplicar a esta pantalla.
    let obsolete = false;
    const finish = (failed: Locale | null) => {
      if (!obsolete) setAttempt((current) => ({ ...current, failed }));
    };
    ensureDomainsLoaded(locale, domains)
      .catch(() => (obsolete ? undefined : ensureDomainsLoaded(locale, domains)))
      .then(() => finish(null), () => finish(locale));
    return () => {
      obsolete = true;
    };
  }, [locale, domains, ready, attempt.count]);

  const retry = useCallback(
    () => setAttempt(({ count }) => ({ count: count + 1, failed: null })),
    [],
  );

  const status = ready ? "ready" : attempt.failed === locale ? "error" : "loading";
  return { status, retry } as const;
}
