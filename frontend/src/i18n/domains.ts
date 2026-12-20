import type { Locale } from "./dictionaries";

/**
 * Registro único de dominios diferidos de traducción: cada dominio es un archivo por idioma en
 * `locales/{es,en}/{dominio}.json` que se descarga aparte. Las claves comunes viven en `core.json`
 * y no se declaran aquí. Cada ruta declara los dominios que consume, incluidos los de componentes
 * de otros módulos (`routes/*Routes.tsx`); `check-i18n-keys.mjs` lo verifica.
 */
export const i18nDomains = [
  "access",
  "accounting",
  "admin",
  "auth",
  "branches",
  "caja",
  "catalog",
  "dashboard",
  "electronicDocuments",
  "employees",
  "expenses",
  "finance",
  "inventory",
  "items",
  "labels",
  "logistics",
  "masterData",
  "operationalReadiness",
  "pricing",
  "purchases",
  "retentions",
  "sales",
  "settings",
  "unreferenced", // claves sin consumidor en el frontend; ninguna ruta lo descarga
] as const;

export type I18nDomain = (typeof i18nDomains)[number];

/** `core`: claves comunes (estructura, sesión, componentes compartidos). */
export type I18nResource = I18nDomain | "core";

// Solo las URL (con hash) entran en el bundle inicial, nunca el contenido. El `core` español se
// excluye porque viaja en el bundle (`dictionaries.ts`).
const resourceUrls = import.meta.glob<string>(
  ["./locales/*/*.json", "!./locales/es/core.json"],
  { query: "?url&no-inline", import: "default", eager: true },
);

export function i18nResourceUrl(locale: Locale, name: I18nResource): string {
  return resourceUrls[`./locales/${locale}/${name}.json`];
}
