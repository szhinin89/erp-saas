import { test as base, expect } from "@playwright/test";
import { createServer } from "vite";
const test = base.extend<object, { server: string }>({
  server: [async ({}, use) => {
    const server = await createServer({ server: { host: "127.0.0.1", port: 4196, strictPort: true } });
    try { await server.listen(); await use("http://127.0.0.1:4196"); } finally { await server.close(); }
  }, { scope: "worker" }], baseURL: async ({ server }, use) => { await use(server); },
});
const html = `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1.0"></head><body><div id="root"></div><script type="module">
import RefreshRuntime from '/@react-refresh'; RefreshRuntime.injectIntoGlobalHook(window);
window.$RefreshReg$ = () => {}; window.$RefreshSig$ = () => type => type; window.__vite_plugin_react_preamble_installed__ = true;
await import('/e2e/fixtures/app-header.tsx');</script></body></html>`;
for (const width of [1440, 390, 320]) for (const long of [false, true]) {
  test(`header ${width} long=${long}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 });
    await page.route("**/__header*", route => route.fulfill({ contentType: "text/html", body: html }));
    await page.route((url) => url.pathname.startsWith("/api/"), route => route.fulfill({ contentType: "application/json", body: JSON.stringify({ data: long ? [
      { companyId: "one", displayName: "Empresa de nombre extremadamente largo para prueba multiempresa", ruc: "0999999999001" },
      { companyId: "two", displayName: "Segunda empresa", ruc: "0999999999002" }
    ] : [] }) }));
    await page.goto(`/__header${long ? "?long" : ""}`);
    const header = page.locator(".zh-app-tenantHeader");
    await expect(header).toBeVisible();
    if (long) await expect(page.getByRole("combobox")).toBeVisible();
    else await expect(page.getByRole("combobox")).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    if (width === 1440) expect((await header.boundingBox())!.height).toBeLessThanOrEqual(61);
    await expect(header.locator("button:disabled")).toHaveCount(0);
    await expect(header.locator(".zh-app-tenantAvatarStatus, .zh-app-header__actionDot")).toHaveCount(0);
    await expect(page.getByText("Admin", { exact: true })).toHaveCount(1);
    await page.screenshot({ path: `../docs/evidence/ZH-APP-HEADER-UX-01/header-${width}${long ? "-long-multi" : ""}.png` });
    await page.locator(".zh-app-header__nav button").click();
    await expect(page.locator(".zh-app-header__launcherPanel")).toBeVisible();
    await page.keyboard.press("Escape");
    await page.getByRole("link", { name: "Inicio", exact: true }).click();
    const language = page.locator(".lang-switcher__trigger");
    await expect(language).toHaveText(/ES/);
    await language.click();
    await page.getByRole("option", { name: /Ingl/ }).click();
    await expect(language).toHaveText(/EN/);
    await page.getByRole("button", { name: "User menu", exact: true }).click();
    await expect(page.getByText("ana@example.test")).toBeVisible();
    await page.getByRole("menuitem").click();
    await expect(page.locator("body")).toHaveAttribute("data-logged-out", "true");
  });
}

// Solo escenarios afectados por la retirada del indicador; no repite el gate anterior.
for (const width of [1440, 390]) {
  test(`runtime-cleanup header y Dashboard ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 1000 });
    await page.route("**/__header*", route => route.fulfill({ contentType: "text/html", body: html }));
    await page.route((url) => url.pathname.startsWith("/api/"), route => route.fulfill({ contentType: "application/json", body: JSON.stringify({ data: new URL(route.request().url()).pathname.endsWith("/dashboard/kpis") ? {
      salesMtd: 1234.5, invoicesMtd: 7, salesYtd: 9876.12,
      pendingArTotal: 50, pendingArCount: 1, overdueArTotal: 0, overdueArCount: 0,
      pendingApTotal: 20, pendingApCount: 1, overdueApTotal: 0, overdueApCount: 0,
      lowStockSkuCount: 3, outOfStockSkuCount: 1, asOf: "2026-12-10", month: 12, year: 2026
    } : [] }) }));
    await page.goto("/__header?dashboard");
    await page.addStyleTag({ url: "https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&family=Material+Symbols+Outlined:opsz,wght,FILL,GRAD@20..48,100..700,0..1,-50..200&display=swap" }).catch(async () => {
      // Entorno sin acceso a Google Fonts: conserva las cajas de iconos para la captura.
      await page.addStyleTag({ content: ".material-symbols-outlined{display:inline-block;width:1em;overflow:hidden;white-space:nowrap}" });
    });
    await page.evaluate(async () => { await document.fonts.load('24px "Material Symbols Outlined"'); await document.fonts.load('14px Inter'); await document.fonts.ready; });
    await expect(page.getByText("7 facturas", { exact: true })).toBeVisible();
    await expect(page.locator(".zh-app-header__name")).toHaveText("ZH TECH");
    await expect(page.locator(".zh-app-header__branch")).toHaveText("Sucursal principal");
    await expect(page.getByText(/Modo empresa|Company mode|Modo desconocido/)).toHaveCount(0);
    await expect(page.locator(".zh-app-header__context")).toHaveCount(0);
    await expect(page.getByText("12/2026", { exact: true })).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    await page.screenshot({ path: `../docs/evidence/ZH-APP-RUNTIME-BADGE-CLEANUP-01/header-dashboard-${width}.png`, fullPage: true });
  });
}
