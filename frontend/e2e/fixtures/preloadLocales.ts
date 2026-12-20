import { ensureDomainsLoaded } from "../../src/i18n/dictionaries";
import { i18nDomains } from "../../src/i18n/domains";

// Las fixtures montan páginas sin su ruta, que es quien descarga los dominios i18n en la app.
await Promise.all([ensureDomainsLoaded("es", i18nDomains), ensureDomainsLoaded("en", i18nDomains)]);
