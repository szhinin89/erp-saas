// @vitest-environment jsdom
import { useState, type ComponentType } from "react";
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createMemoryRouter, Link, Outlet, RouterProvider } from "react-router-dom";
import type { I18nDomain } from "../i18n/domains";
import type { Locale } from "../i18n/dictionaries";
import { en, es } from "../test/localeDictionaries";
import { serveLocaleResources } from "../test/serveLocaleResources";

/**
 * I18N-BUNDLE-01 — las traducciones de una ruta están disponibles antes de renderizar la página: en
 * acceso directo, revisita, cambio de idioma y tras un fallo. Módulos nuevos por test (sin la
 * precarga de setupI18n) para controlar cada descarga.
 */
type Dict = Record<string, string>;

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (error: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

const flush = () => act(async () => {
  await new Promise((resolve) => setTimeout(resolve, 0));
});

async function setup() {
  vi.resetModules();
  const dictionaries = await import("../i18n/dictionaries");
  const i18n = await import("../i18n/i18n");
  const { lazyNamedPage } = await import("./lazyPage");

  const page = (keys: string[], domains: readonly I18nDomain[]) => {
    function Page() {
      const { t } = i18n.useI18n();
      const [value, setValue] = useState("");
      return (
        <main>
          {keys.map((key) => <p key={key}>{t(key)}</p>)}
          <input aria-label="borrador" value={value} onChange={(e) => setValue(e.target.value)} />
        </main>
      );
    }
    const factory = vi.fn(() => Promise.resolve({ Page } as Record<string, ComponentType>));
    return { Component: lazyNamedPage(factory, "Page", domains), factory };
  };
  const load = (locale: Locale, domain: I18nDomain, loader: () => Promise<Dict>) =>
    dictionaries.setLocaleLoaderForTests(locale, loader, domain);

  function Shell() {
    const { t, setLocale } = i18n.useI18n();
    return (
      <>
        <h1>{t("common.cancel")}</h1>
        <button onClick={() => setLocale("en")}>EN</button>
        <button onClick={() => setLocale("es")}>ES</button>
        <Link to="/a">A</Link>
        <Link to="/b">B</Link>
        <Outlet />
      </>
    );
  }
  const mount = (pages: Record<string, ComponentType>, path = "/a") => {
    const router = createMemoryRouter(
      [{ element: <Shell />, children: Object.entries(pages).map(([p, C]) => ({ path: p, element: <C /> })) }],
      { initialEntries: [path] },
    );
    return render(<i18n.I18nProvider><RouterProvider router={router} /></i18n.I18nProvider>);
  };
  return { ...dictionaries, page, load, mount };
}

beforeEach(() => { localStorage.clear(); serveLocaleResources(); });
afterEach(() => { cleanup(); vi.resetModules(); vi.unstubAllGlobals(); });

describe("lazyNamedPage con dominios i18n", () => {
  it.each(["es", "en"] as const)("acceso directo en %s: página y recursos reales en el idioma guardado", async (locale) => {
    localStorage.setItem("zh.erp.locale", locale);
    const app = await setup();
    await app.ensureLocaleLoaded(locale);
    const { Component } = app.page(["dashboard.welcome"], ["dashboard"]);
    app.mount({ "/a": Component });
    const dict = locale === "es" ? es : en;
    expect(await screen.findByText(dict["dashboard.welcome"])).toBeTruthy();
    expect(screen.getByRole("heading", { name: dict["common.cancel"] })).toBeTruthy();
    // Solo se descargó el idioma activo.
    expect(app.areDomainsLoaded(locale === "es" ? "en" : "es", ["dashboard"])).toBe(false);
  });

  it("descarga página y recursos en paralelo y no muestra claves mientras espera", async () => {
    const app = await setup();
    const download = deferred<Dict>();
    app.load("es", "sales", () => download.promise);
    const { Component, factory } = app.page(["sales.x"], ["sales"]);
    app.mount({ "/a": Component });
    await flush();
    expect(factory).toHaveBeenCalledTimes(1);
    expect(screen.queryByText("sales.x")).toBeNull();
    expect(screen.getByText(es["common.loading"])).toBeTruthy();
    download.resolve({ "sales.x": "Venta" });
    expect(await screen.findByText("Venta")).toBeTruthy();
    expect(factory).toHaveBeenCalledTimes(1);
  });

  it("navega entre dominios, reutiliza componentes de otro módulo y no repite descargas al revisitar", async () => {
    const app = await setup();
    const sales = vi.fn(() => Promise.resolve({ "sales.x": "Venta" }));
    const caja = vi.fn(() => Promise.resolve({ "caja.x": "Caja" }));
    app.load("es", "sales", sales);
    app.load("es", "caja", caja);
    const a = app.page(["caja.x"], ["caja"]);
    const b = app.page(["sales.x", "caja.x"], ["sales", "caja"]);
    app.mount({ "/a": a.Component, "/b": b.Component });
    expect(await screen.findByText("Caja")).toBeTruthy();
    expect(sales).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("B"));
    expect(await screen.findByText("Venta")).toBeTruthy();
    expect(screen.getByText("Caja")).toBeTruthy();
    fireEvent.click(screen.getByText("A"));
    expect(screen.queryByText("Venta")).toBeNull();
    expect(screen.getByText("Caja")).toBeTruthy();
    expect(sales).toHaveBeenCalledTimes(1);
    expect(caja).toHaveBeenCalledTimes(1);
  });

  it("cambio de idioma: pantalla y estructura cambian juntas, sin desmontar la página", async () => {
    const app = await setup();
    const download = deferred<Dict>();
    app.load("es", "sales", () => Promise.resolve({ "sales.x": "Venta" }));
    app.load("en", "sales", () => download.promise);
    app.mount({ "/a": app.page(["sales.x"], ["sales"]).Component });
    fireEvent.change(await screen.findByLabelText("borrador"), { target: { value: "edición" } });
    fireEvent.click(screen.getByText("EN"));
    await flush();
    expect(screen.getByText("Venta")).toBeTruthy();
    expect(screen.getByRole("heading", { name: es["common.cancel"] })).toBeTruthy();
    download.resolve({ "sales.x": "Sale" });
    expect(await screen.findByText("Sale")).toBeTruthy();
    expect(screen.getByRole("heading", { name: en["common.cancel"] })).toBeTruthy();
    expect(screen.getByLabelText<HTMLInputElement>("borrador").value).toBe("edición");
  });

  it("revisita tras cambiar de idioma en otra pantalla: descarga el dominio en el idioma nuevo", async () => {
    const app = await setup();
    const download = deferred<Dict>();
    app.load("es", "sales", () => Promise.resolve({ "sales.x": "Venta" }));
    app.load("en", "sales", () => download.promise);
    app.mount({
      "/a": app.page(["sales.x"], ["sales"]).Component,
      "/b": app.page(["common.back"], []).Component,
    });
    await screen.findByText("Venta");
    fireEvent.click(screen.getByText("B"));
    await screen.findByText(es["common.back"]);
    fireEvent.click(screen.getByText("EN"));
    await screen.findByText(en["common.back"]);
    fireEvent.click(screen.getByText("A"));
    await flush();
    expect(screen.queryByText("sales.x")).toBeNull();
    expect(screen.queryByText("Venta")).toBeNull();
    download.resolve({ "sales.x": "Sale" });
    expect(await screen.findByText("Sale")).toBeTruthy();
  });

  it("fallo transitorio: se recupera con un reintento", async () => {
    const app = await setup();
    const load = vi.fn().mockRejectedValueOnce(new Error("network")).mockResolvedValue({ "sales.x": "Venta" });
    app.load("es", "sales", load);
    app.mount({ "/a": app.page(["sales.x"], ["sales"]).Component });
    expect(await screen.findByText("Venta")).toBeTruthy();
    expect(load).toHaveBeenCalledTimes(2);
  });

  it("fallo persistente: informa, no reintenta solo y se recupera cuando el usuario lo pide", async () => {
    const app = await setup();
    const load = vi.fn<() => Promise<Dict>>(() => Promise.reject(new Error("network")));
    app.load("es", "sales", load);
    app.mount({ "/a": app.page(["sales.x"], ["sales"]).Component });
    expect((await screen.findByRole("alert")).textContent).toContain(es["common.loadError"]);
    expect(screen.queryByText("sales.x")).toBeNull();
    await flush();
    expect(load).toHaveBeenCalledTimes(2);
    load.mockResolvedValue({ "sales.x": "Venta" });
    fireEvent.click(screen.getByRole("button", { name: es["common.retry"] }));
    expect(await screen.findByText("Venta")).toBeTruthy();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("navegar con una descarga pendiente: su fallo posterior no afecta a la pantalla nueva", async () => {
    const app = await setup();
    const download = deferred<Dict>();
    const load = vi.fn(() => download.promise);
    app.load("es", "sales", load);
    app.mount({
      "/a": app.page(["sales.x"], ["sales"]).Component,
      "/b": app.page(["common.back"], []).Component,
    });
    fireEvent.click(screen.getByText("B"));
    await screen.findByText(es["common.back"]);
    download.reject(new Error("network"));
    await flush();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByText(es["common.back"])).toBeTruthy();
    expect(load).toHaveBeenCalledTimes(1);
  });
});
