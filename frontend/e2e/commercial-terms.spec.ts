import { test as base, expect } from "@playwright/test";
import { readFileSync } from "node:fs";
import { createServer } from "vite";
// Visual fixture reads the executable definitions; no product menu is hardcoded.
function moduleMenu(code: string) {
  const source = readFileSync(`../backend/src/ERP.Domain/Kernel/Modules/${code === "settings" ? "Settings" : "Suppliers"}Module.cs`, "utf8");
  const items = [...source.matchAll(/\[NavItem\(([\s\S]*?)\)\]\s*public const string \w+ = "([^"]+)";/g)].map(m => ({
    id: /Id = "([^"]+)"/.exec(m[1])![1], labelKey: /LabelKey = "([^"]+)"/.exec(m[1])![1], routePath: m[2],
    parent: /ParentId = "([^"]+)"/.exec(m[1])?.[1], sort: Number(/SortOrder = (\d+)/.exec(m[1])![1]), children: [] as unknown[],
  }));
  for (const item of items) item.children = items.filter(i => i.parent === item.id).sort((a,b) => a.sort-b.sort);
  return { id: code, code, icon: "", labelKey: `app.nav.group.${code}`, sortOrder: code === "settings" ? 110 : 20, items: items.filter(i => !i.parent).sort((a,b) => a.sort-b.sort) };
}
const test = base.extend<object, { server: string }>({
  server: [async ({}, use) => { const server = await createServer({ server: { host: "127.0.0.1", port: 4197, strictPort: true } }); try { await server.listen(); await use("http://127.0.0.1:4197"); } finally { await server.close(); } }, { scope: "worker" }],
  baseURL: async ({ server }, use) => { await use(server); },
});
const html = `<!doctype html><html><head><meta charset="utf-8"></head><body><div id="root"></div><script type="module">
import RefreshRuntime from '/@react-refresh'; RefreshRuntime.injectIntoGlobalHook(window);
window.$RefreshReg$ = () => {}; window.$RefreshSig$ = () => type => type; window.__vite_plugin_react_preamble_installed__ = true;
await import('/e2e/fixtures/commercial-terms.tsx');</script></body></html>`;
test("menu y favorito estable de condiciones de pago", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.addInitScript(() => localStorage.setItem("zh-favorites", JSON.stringify(["a1000000-0000-4000-9000-000000000103"])));
  await page.route("**/__commercial", r => r.fulfill({ contentType: "text/html", body: html }));
  await page.route(u => u.pathname.startsWith("/api/"), r => r.fulfill({ contentType: "application/json", body: JSON.stringify({ data: [moduleMenu("suppliers"), moduleMenu("settings")] }) }));
  await page.goto("/__commercial");
  await page.locator(".zh-app-header__nav button").click();
  await page.getByRole("button", { name: /Configuración/ }).click();
  await page.getByRole("button", { name: /Catálogos/ }).click();
  const links = page.locator('.zh-launcher__itemLink[href="/settings/catalogs/payment-terms"]');
  await expect(links).toHaveCount(2); // One catalog entry and its existing favorite.
  for (const link of await links.all()) await expect(link).toHaveAttribute("href", "/settings/catalogs/payment-terms");
  await expect(page.getByText("Condiciones de Crédito", { exact: true })).toHaveCount(0);
  await page.addStyleTag({ content: ".material-symbols-outlined{display:inline-block;width:1em;overflow:hidden;white-space:nowrap}" });
  await page.screenshot({ path: "../docs/evidence/ZH-NAV-COMMERCIAL-TERMS-01/settings-catalogs.png", fullPage: true });
  await page.getByRole("button", { name: /Mis accesos/ }).click();
  await links.first().click();
  await expect(page.getByTestId("location")).toHaveText("/settings/catalogs/payment-terms");
  await page.locator(".zh-app-header__nav button").click();
  await page.getByRole("button", { name: /Proveedores/ , exact: true }).click();
  await expect(page.getByRole("button", { name: /Gestión de proveedores/ })).toBeVisible();
  await expect(page.getByRole("button", { name: /Cuentas por pagar/ })).toBeVisible();
  await expect(page.getByText("Condiciones comerciales", { exact: true })).toHaveCount(0);
  await page.screenshot({ path: "../docs/evidence/ZH-NAV-COMMERCIAL-TERMS-01/suppliers.png", fullPage: true });
});
