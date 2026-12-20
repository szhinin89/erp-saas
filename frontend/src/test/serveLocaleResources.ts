import { vi } from "vitest";
import { localeResources } from "./localeDictionaries";

/**
 * Para tests que usan módulos nuevos (`vi.resetModules`) y pierden la precarga de setupI18n: sirve
 * los recursos i18n reales por la misma vía que la app (URL → fetch). Deshacer con
 * `vi.unstubAllGlobals()`.
 */
export function serveLocaleResources(): void {
  vi.stubGlobal("fetch", vi.fn(async (url: string) => {
    const found = localeResources.find((r) => url.includes(`/locales/${r.locale}/${r.name}.json`));
    return found ? Response.json(found.dictionary) : new Response("", { status: 404 });
  }));
}
