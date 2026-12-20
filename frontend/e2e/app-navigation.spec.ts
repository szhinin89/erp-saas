import { test as base, expect, type Page } from "@playwright/test";
import { createServer } from "vite";
import { TEST_PRECISION_POLICY } from "../src/test/precisionPolicyFixture";
import { CUSTOMER_ROLE, SUPPLIER_ROLE, makeBp } from "../src/modules/masterData/pages/bpDetailTestFixtures";
const test = base.extend<object, { server: string }>({
  server: [async ({}, use) => {
    const server = await createServer({ server: { host: "127.0.0.1", port: 4195, strictPort: true } });
    try { await server.listen(); await use("http://127.0.0.1:4195"); } finally { await server.close(); }
  }, { scope: "worker" }], baseURL: async ({ server }, use) => { await use(server); },
});
const html = `<!doctype html><html><head><meta charset="utf-8" /><meta name="viewport" content="width=device-width, initial-scale=1.0" />
<link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap" rel="stylesheet" />
<link href="https://fonts.googleapis.com/css2?family=Material+Symbols+Outlined:opsz,wght,FILL,GRAD@20..48,100..700,0..1,-50..200" rel="stylesheet" />
</head><body><div id="root"></div><script type="module">
import RefreshRuntime from '/@react-refresh'; RefreshRuntime.injectIntoGlobalHook(window);
window.$RefreshReg$ = () => {}; window.$RefreshSig$ = () => type => type; window.__vite_plugin_react_preamble_installed__ = true;
await import('/e2e/fixtures/app-navigation.tsx');</script></body></html>`;

async function open(page: Page, scenario: string, width: number) {
  await page.setViewportSize({ width, height: 900 });
  await page.route("**/__navigation*", (route) => route.fulfill({ contentType: "text/html", body: html }));
  await page.route((u) => u.pathname.startsWith("/api/"), (route) => {
    const path = new URL(route.request().url()).pathname;
    let data: unknown = [];
    if (path.includes("precision")) data = TEST_PRECISION_POLICY;
    if (path.endsWith("/business-partners/bp-1")) data = makeBp([CUSTOMER_ROLE, SUPPLIER_ROLE]);
    if (path.includes("category-nodes")) data = { nodes: [], maxDepth: 3 };
    if (path.endsWith("/items")) data = { items: [], totalCount: 0 };
    if (path.endsWith("/sales")) data = { items: [], total: 0, page: 1, pageSize: 25 };
    if (path.includes("sri-doc-types")) data = [{ code: "01", name: "Factura", isElectronic: true }, { code: "03", name: "Liquidación", isElectronic: false }];
    if (path.endsWith("/invoice-defaults")) data = { configurationWarnings: [], requiresManualWarehouseSelection: false, fallbackDocTypeCode: "01", fallbackSriPaymentMethodCode: "01" };
    if (path.endsWith("/runtime-context")) data = { consumerFinalPolicy: { blockConsumerFinalCredit: true, consumerFinalMaxAmount: 50 }, defaults: { configurationWarnings: [], requiresManualWarehouseSelection: true, fallbackDocTypeCode: "01", fallbackSriPaymentMethodCode: "01" } };
    if (path.includes("/current") || path.includes("/active")) data = null;
    return route.fulfill({ contentType: "application/json", body: JSON.stringify({ data }) });
  });
  await page.goto(`/__navigation?scenario=${scenario}`);
  await expect(page.locator(".zh-app-tenantHeader")).toBeVisible();
  const fontsLoaded = await page.evaluate(async () => {
    await document.fonts.ready;
    return (await document.fonts.load('24px "Material Symbols Outlined"')).length > 0;
  });
  if (!fontsLoaded) await page.addStyleTag({ content: ".material-symbols-outlined{display:inline-block;width:1em;overflow:hidden;white-space:nowrap}" });
  if (scenario === "items") await page.getByRole("tab", { name: /Nuevo ítem/i }).click();
}

async function viewport(page: Page) {
  expect(await page.evaluate(() => ({ documentScroll: document.documentElement.scrollHeight - innerHeight, horizontal: document.documentElement.scrollWidth - innerWidth }))).toEqual({ documentScroll: 0, horizontal: 0 });
  expect((await page.locator(".zh-app-tenantHeader").boundingBox())!.y).toBe(0);
}

async function expectDestination(page: Page, destination: string) {
  if (destination === "Compras") await expect(page.locator("#purchase-supplier")).toBeVisible();
  else await expect(page.getByRole("heading", { name: destination, exact: true })).toBeVisible();
}

for (const width of [1440, 390]) {
  for (const scenario of ["customer", "supplier"]) {
    test(`${scenario}: ficha real con cambios sin guardar ${width}`, async ({ page }) => {
      await open(page, scenario, width);
      const field = page.getByLabel(/Razón social/);
      await field.fill("Nombre pendiente");
      await page.getByRole("button", { name: "Menú", exact: true }).click();
      await page.locator(".zh-launcher__modules").getByRole("link", { name: "Productos", exact: true }).click();
      await expect(page.getByRole("alertdialog", { name: "¿Descartar cambios?" })).toBeVisible();
      await page.screenshot({ path: `test-results/navigation-${scenario}-confirm-${width}.png`, animations: "disabled" });
      await page.getByRole("alertdialog").getByRole("button", { name: "Cancelar", exact: true }).click();
      await expect(field).toHaveValue("Nombre pendiente");
      await viewport(page);
    });
  }
  test(`guard: cancelar conserva datos y scroll, apertura externa y router ${width}`, async ({ page }) => {
    await open(page, "guard", width);
    await page.getByLabel("Campo 0", { exact: true }).fill("Trabajo sin guardar");
    const scroll = page.locator(".shell-content-frame__scroll");
    await scroll.evaluate((e) => { e.scrollTop = 600; });
    await viewport(page);
    expect((await page.locator(".pf-footer").boundingBox())!.y).toBeLessThan(900);
    const top = await scroll.evaluate((e) => e.scrollTop);
    await page.getByRole("button", { name: "Menú", exact: true }).click();
    await page.getByRole("button", { name: /Mis accesos rápidos/i }).click();
    await page.screenshot({ path: `test-results/navigation-menu-${width}.png`, animations: "disabled" });
    const external = page.getByRole("link", { name: "Productos: Abrir en otra pestaña" }).first();
    const [popup] = await Promise.all([page.waitForEvent("popup"), external.click()]);
    await popup.close();
    // Clics modificados/central: contrato de no interceptación en launcherNavigation.test.tsx.
    expect(await scroll.evaluate((e) => e.scrollTop)).toBe(top);
    await page.getByRole("link", { name: "Productos", exact: true }).first().click();
    await expect(page.getByRole("alertdialog", { name: "¿Descartar cambios?" })).toBeVisible();
    await page.screenshot({ path: `test-results/navigation-confirm-${width}.png`, animations: "disabled" });
    await page.getByRole("alertdialog").getByRole("button", { name: "Cancelar", exact: true }).click();
    await expect(page.getByLabel("Campo 0", { exact: true })).toHaveValue("Trabajo sin guardar");
    expect(await scroll.evaluate((e) => e.scrollTop)).toBe(top);
    await page.getByRole("button", { name: "Menú", exact: true }).click();
    await page.getByRole("link", { name: "Productos", exact: true }).first().click();
    await page.getByRole("button", { name: "Descartar", exact: true }).click();
    await expect(page.getByRole("heading", { name: /Productos|Ítems/ }).first()).toBeVisible();
  });

  for (const scenario of ["items", "purchases", "sales"]) {
    test(`${scenario}: menú limpio navega en la misma pestaña ${width}`, async ({ page }) => {
      const errors: string[] = [];
      page.on("pageerror", (e) => errors.push(e.message));
      await open(page, scenario, width);
      await expect(page.locator(".shell-content-frame__inner")).not.toBeEmpty();
      if (scenario === "items") await expect(page.locator("form")).toBeVisible();
      if (scenario === "purchases") await expect(page.locator("#purchase-supplier")).toBeVisible();
      if (scenario === "sales") await expect(page.locator(".shell-fill-viewport")).toBeVisible();
      expect(errors).toEqual([]);
      const count = page.context().pages().length;
      await page.getByRole("button", { name: "Menú", exact: true }).click();
      const destination = scenario === "items" ? "Compras" : "Productos";
      const link = page.locator(".zh-launcher__modules").getByRole("link", { name: destination, exact: true });
      expect(await link.getAttribute("target")).toBeNull();
      await link.click();
      await expect(page.getByRole("alertdialog")).toHaveCount(0);
      await expectDestination(page, destination);
      expect(page.context().pages()).toHaveLength(count);
      await page.screenshot({ path: `test-results/navigation-clean-${scenario}-${width}.png`, animations: "disabled" });
    });

    test(`${scenario}: menú protege cambios, cancelar y confirmar ${width}`, async ({ page }) => {
      await open(page, scenario, width);
      const destination = scenario === "items" ? "Compras" : "Productos";
      if (scenario === "items") await page.locator('input[name="shortName"]').fill("Producto pendiente");
      if (scenario === "purchases") await page.locator('input[name="invoiceNumber"]').fill("001-001-000000125");
      if (scenario === "sales") {
        await page.getByRole("button", { name: /Configuración/ }).click();
        await page.locator(".sf-emission select").first().selectOption("03");
        await page.getByRole("button", { name: "Cerrar", exact: true }).last().click();
      }
      const scroll = page.locator(".shell-content-frame__scroll");
      const top = await scroll.evaluate(e => e.scrollTop);
      const count = page.context().pages().length;
      await page.getByRole("button", { name: "Menú", exact: true }).click();
      const module = page.locator(".zh-launcher__modules");
      const [popup] = await Promise.all([page.waitForEvent("popup"), module.getByRole("link", { name: `${destination}: Abrir en otra pestaña`, exact: true }).click()]);
      await popup.close();
      await expect(page.getByRole("alertdialog")).toHaveCount(0);
      await module.getByRole("link", { name: destination, exact: true }).click();
      await expect(page.getByRole("alertdialog", { name: "¿Descartar cambios?" })).toBeVisible();
      await page.screenshot({ path: `test-results/navigation-dirty-${scenario}-${width}.png`, animations: "disabled" });
      await page.getByRole("alertdialog").getByRole("button", { name: "Cancelar", exact: true }).click();
      expect(await scroll.evaluate(e => e.scrollTop)).toBe(top);
      if (scenario === "items") await expect(page.locator('input[name="shortName"]')).toHaveValue("Producto pendiente");
      if (scenario === "purchases") await expect(page.locator('input[name="invoiceNumber"]')).toHaveValue("001-001-000000125");
      if (scenario === "sales") {
        await page.getByRole("button", { name: /Configuración/ }).click();
        await expect(page.locator(".sf-emission select").first()).toHaveValue("03");
        await page.getByRole("button", { name: "Cerrar", exact: true }).last().click();
      }
      await page.getByRole("button", { name: "Menú", exact: true }).click();
      await module.getByRole("link", { name: destination, exact: true }).click();
      await page.getByRole("button", { name: "Descartar", exact: true }).click();
      await expectDestination(page, destination);
      expect(page.context().pages()).toHaveLength(count);
    });
  }
}
