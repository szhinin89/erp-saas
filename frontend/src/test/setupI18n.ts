// En la app, `en` y los dominios se descargan bajo demanda (P-01). Los tests leen `dictionaries`,
// montan componentes sin su ruta y cambian de idioma de forma síncrona, así que se precarga todo una
// vez por archivo con el contenido real. Import dinámico: solo resuelve los módulos de diccionarios,
// no `i18n.tsx`, que algunos tests sustituyen con vi.mock.
const { ensureDomainsLoaded, setLocaleLoaderForTests } = await import("../i18n/dictionaries");
const { i18nDomains } = await import("../i18n/domains");
const { localeResources } = await import("./localeDictionaries");

for (const { locale, name, dictionary } of localeResources) {
  setLocaleLoaderForTests(locale, () => Promise.resolve(dictionary), name);
}
await Promise.all([ensureDomainsLoaded("es", i18nDomains), ensureDomainsLoaded("en", i18nDomains)]);

export {};
