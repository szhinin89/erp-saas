import type { Dictionary, Locale } from "../i18n/dictionaries";
import type { I18nResource } from "../i18n/domains";

/** Solo tests: contenido real de los recursos i18n, que la app descarga por URL. */
const files = import.meta.glob<Dictionary>("../i18n/locales/*/*.json", { eager: true, import: "default" });

export const localeResources = Object.entries(files).map(([path, dictionary]) => {
  const [locale, file] = path.split("/").slice(-2);
  return { locale: locale as Locale, name: file.replace(".json", "") as I18nResource, dictionary };
});

const merge = (locale: Locale): Dictionary =>
  Object.assign({}, ...localeResources.filter((r) => r.locale === locale).map((r) => r.dictionary));

/** Catálogo completo por idioma. */
export const es = merge("es");
export const en = merge("en");
