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
