import { lazy, Suspense, useEffect, type ComponentType } from "react";
import { LoadingState } from "../components/PageShell";
import { ZHBtn } from "../components/zh/ZHForm";
import { ZHPageNotice } from "../components/zh/ZHPageNotice";
import type { I18nDomain } from "../i18n/domains";
import { useOptionalI18n } from "../i18n/i18n";
import { useI18nDomains } from "../i18n/useI18nDomains";

function lazyPage<P extends object>(
  factory: () => Promise<{ default: ComponentType<P> }>,
  domains: readonly I18nDomain[],
) {
  let request: Promise<{ default: ComponentType<P> }> | undefined;
  const loadPage = () =>
    (request ??= factory().catch((error: unknown) => {
      request = undefined;
      throw error;
    }));
  const LazyPage = lazy(loadPage);

  return function LazyRoutePage(props: P) {
    const { t } = useOptionalI18n();
    const { status, retry } = useI18nDomains(domains);
    // La página se descarga en paralelo con sus traducciones; un fallo lo informa LazyPage.
    useEffect(() => {
      loadPage().catch(() => undefined);
    }, []);

    if (status === "error") {
      return (
        <>
          <ZHPageNotice variant="error" message={t("common.loadError")} />
          <ZHBtn type="button" variant="secondary" onClick={retry}>
            {t("common.retry")}
          </ZHBtn>
        </>
      );
    }
    if (status === "loading") return <LoadingState />;
    return (
      <Suspense fallback={<LoadingState />}>
        <LazyPage {...props} />
      </Suspense>
    );
  };
}

/**
 * Code-splitting por ruta: import dinámico de un export nombrado de página.
 * Mantiene la misma firma del componente para React Router. `domains` declara todos los dominios
 * de traducción que la pantalla consume, propios y de componentes reutilizados de otros módulos.
 */
export function lazyNamedPage<P extends object = Record<string, never>>(
  factory: () => Promise<Record<string, ComponentType<P>>>,
  exportName: string,
  domains: readonly I18nDomain[],
) {
  return lazyPage<P>(
    () => factory().then((module) => ({ default: module[exportName] as ComponentType<P> })),
    domains,
  );
}

/** Import dinámico cuando el módulo exporta `default`. */
export function lazyDefaultPage<P extends object = Record<string, never>>(
  factory: () => Promise<{ default: ComponentType<P> }>,
  domains: readonly I18nDomain[],
) {
  return lazyPage<P>(factory, domains);
}
