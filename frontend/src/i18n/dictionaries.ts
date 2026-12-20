import es from "./locales/es/core.json";
import { downloadStaticJson } from "../lib/staticResource";
import { i18nResourceUrl, type I18nDomain, type I18nResource } from "./domains";

export type Locale = "es" | "en";
export type Dictionary = Record<string, string>;

/**
 * Claves disponibles por idioma. El `core` en español (idioma por defecto) viaja en el bundle
 * inicial; el resto de recursos se descarga bajo demanda (P-01) y se agrega a estos objetos.
 */
export const dictionaries: Record<Locale, Dictionary> = {
  es: { ...es },
  en: {},
};

export const defaultLocale: Locale = "es";
export const storageKey = "zh.erp.locale";

const testLoaders = new Map<string, () => Promise<Dictionary>>();
const loaded = new Set<string>([`${defaultLocale}/core`]);
const pending = new Map<string, Promise<void>>();

function download(locale: Locale, name: I18nResource): Promise<Dictionary> {
  const testLoader = testLoaders.get(`${locale}/${name}`);
  return testLoader ? testLoader() : downloadStaticJson(i18nResourceUrl(locale, name));
}

/** Solo tests: sustituye la descarga de un recurso (red lenta o fallida) sin simular el JSON. */
export function setLocaleLoaderForTests(
  locale: Locale,
  loader: () => Promise<Dictionary>,
  name: I18nResource = "core",
): void {
  testLoaders.set(`${locale}/${name}`, loader);
}

/** Descarga cada recurso una sola vez; si falla, el siguiente intento vuelve a descargarlo. */
function ensureResource(locale: Locale, name: I18nResource): Promise<void> {
  const id = `${locale}/${name}`;
  if (loaded.has(id)) return Promise.resolve();
  let request = pending.get(id);
  if (!request) {
    request = download(locale, name)
      .then((dict) => {
        Object.assign(dictionaries[locale], dict);
        loaded.add(id);
      })
      .finally(() => pending.delete(id));
    pending.set(id, request);
  }
  return request;
}

/** Un idioma está disponible cuando lo está su `core`; los dominios se comprueban aparte. */
export function isLocaleLoaded(locale: Locale): boolean {
  return loaded.has(`${locale}/core`);
}

export function ensureLocaleLoaded(locale: Locale): Promise<void> {
  return ensureResource(locale, "core");
}

/** Estructura compartida (`core`) más los dominios indicados, todos en el mismo idioma. */
export function areDomainsLoaded(locale: Locale, domains: readonly I18nDomain[]): boolean {
  return isLocaleLoaded(locale) && domains.every((domain) => loaded.has(`${locale}/${domain}`));
}

export async function ensureDomainsLoaded(
  locale: Locale,
  domains: readonly I18nDomain[],
): Promise<void> {
  await Promise.all([
    ensureLocaleLoaded(locale),
    ...domains.map((domain) => ensureResource(locale, domain)),
  ]);
}

/** Dominios de las pantallas montadas: son los que un cambio de idioma debe tener listos. */
const mountedDomains = new Map<symbol, readonly I18nDomain[]>();

export function registerMountedDomains(domains: readonly I18nDomain[]): () => void {
  const id = Symbol();
  mountedDomains.set(id, domains);
  return () => {
    mountedDomains.delete(id);
  };
}

export function getMountedDomains(): I18nDomain[] {
  return [...new Set([...mountedDomains.values()].flat())];
}

/**
 * Diccionario efectivo de un idioma: el suyo si ya se descargó; si no (p. ej. falló la descarga de
 * `en`), el del idioma por defecto. Toda lectura de textos pasa por aquí para que la UI y los
 * mensajes fuera de React muestren siempre el mismo idioma.
 */
export function getDictionary(locale: Locale): Dictionary {
  return isLocaleLoaded(locale) ? dictionaries[locale] : dictionaries[defaultLocale];
}

export function safeGetStoredLocale(): Locale {
  const raw = localStorage.getItem(storageKey);
  if (raw === "es" || raw === "en") return raw;
  return defaultLocale;
}

/** Idioma que muestra la UI; puede diferir del guardado si este no se pudo descargar completo. */
let displayedLocale: Locale | null = null;

export function setDisplayedLocale(locale: Locale | null): void {
  displayedLocale = locale;
}

/** Idioma para textos fuera de React: el de la UI o, sin provider montado, el guardado. */
export function getDisplayedLocale(): Locale {
  return displayedLocale ?? safeGetStoredLocale();
}
