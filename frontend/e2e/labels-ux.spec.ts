import { test as base, expect, type Page, type Route } from "@playwright/test";
import { createServer } from "vite";

// LABELS-UX-01 — Etiquetas reales (páginas + CSS + LayoutFrame reales; API simulada): Plantillas,
// Diseñador, Formatos, Predeterminados y Generación operativa en escritorio y móvil, sin desbordar
// horizontalmente el documento. Capturas en test-results/labels-ux/.
const test = base.extend<object, { server: string }>({
  server: [async ({}, use) => {
    const server = await createServer({ server: { host: "127.0.0.1", port: 4194, strictPort: true } });
    try { await server.listen(); await use("http://127.0.0.1:4194"); } finally { await server.close(); }
  }, { scope: "worker" }],
  baseURL: async ({ server }, use) => { await use(server); },
});

const SHELL = `<!doctype html><html><head><meta name="viewport" content="width=device-width, initial-scale=1.0" />
<style>.fx-header{height:56px;background:#fff;border-bottom:1px solid #ddd}</style>
<link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap" rel="stylesheet" />
<link href="https://fonts.googleapis.com/css2?family=Material+Symbols+Outlined:opsz,wght,FILL,GRAD@20..48,100..700,0..1,-50..200" rel="stylesheet" />
</head><body><div id="root"></div><script type="module">
import RefreshRuntime from '/@react-refresh'; RefreshRuntime.injectIntoGlobalHook(window);
window.$RefreshReg$ = () => {}; window.$RefreshSig$ = () => type => type; window.__vite_plugin_react_preamble_installed__ = true;
await import('/e2e/fixtures/labels-ux.tsx');</script></body></html>`;

const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
const design = {
  schemaVersion: 1, widthMm: 60, heightMm: 40, elements: [
    { id: id(101), type: "Rectangle", xMm: 0, yMm: 0, widthMm: 60, heightMm: 40, strokeMm: 0.3 },
    { id: id(102), type: "Text", xMm: 2, yMm: 2, widthMm: 56, heightMm: 7, field: "product.name", fontFamily: "DejaVu Sans", fontSizePt: 10, alignment: "Center", bold: true, overflow: "Wrap" },
    { id: id(103), type: "Text", xMm: 2, yMm: 10, widthMm: 30, heightMm: 9, field: "price.final", fontFamily: "DejaVu Sans", fontSizePt: 18, alignment: "Left", bold: true, overflow: "Reject" },
    { id: id(104), type: "Text", xMm: 33, yMm: 10, widthMm: 25, heightMm: 9, field: "presentation.name", fontFamily: "DejaVu Sans", fontSizePt: 8, alignment: "Right", bold: false, overflow: "Truncate" },
    { id: id(105), type: "Barcode", xMm: 6, yMm: 21, widthMm: 48, heightMm: 17, field: "barcode.value", showText: true },
  ],
};
const templates = [
  { id: id(1), name: "Góndola 60 × 40", isActive: true, currentPublishedVersionId: id(11), draftVersionNumber: 3, rowVersion: 7, publishedSize: { widthMm: 60, heightMm: 40 }, draftSize: { widthMm: 62, heightMm: 40 } },
  { id: id(2), name: "Precio oferta", isActive: true, currentPublishedVersionId: null, draftVersionNumber: 1, rowVersion: 3, publishedSize: null, draftSize: { widthMm: 10, heightMm: 10 } },
  { id: id(4), name: "Precio 32 × 25", isActive: true, currentPublishedVersionId: id(51), draftVersionNumber: null, rowVersion: 4, publishedSize: { widthMm: 32, heightMm: 25 }, draftSize: null },
  { id: id(3), name: "Caja master", isActive: false, currentPublishedVersionId: id(31), draftVersionNumber: null, rowVersion: 5, publishedSize: { widthMm: 100, heightMm: 50 }, draftSize: null },
];
const versions = [
  { id: id(11), versionNumber: 2, isPublished: true, definitionJson: JSON.stringify(design), rowVersion: 8, widthMm: 60, heightMm: 40 },
  { id: id(12), versionNumber: 3, isPublished: false, definitionJson: JSON.stringify({ ...design, widthMm: 62 }), rowVersion: 9, widthMm: 62, heightMm: 40 },
];
const paper = (n: number, name: string, isRoll: boolean, w: number, h: number, columns: number, rows: number, active = true, vertical = 12.5) => ({
  id: id(n), name, isActive: active, rowVersion: n,
  definition: { name, isRoll, widthMm: w, heightMm: h, leftMm: isRoll ? 0 : 7.5, topMm: isRoll ? 0 : vertical, rightMm: isRoll ? 0 : 7.5, bottomMm: isRoll ? 0 : vertical, columns, rows, gapXMm: isRoll ? 0 : 2.5, gapYMm: 0 },
});
// Geometry compatible with the 60 × 40 mm template: roll 60 × 40 (one exact cell) and A4 3 × 7 with 5 mm top/bottom
// margins, whose cells admit up to 63.33 × 41 mm ((210 − 15 − 5) / 3 and (297 − 10) / 7).
const SHEET_CELLS = 21;
const papers = [paper(21, "Rollo térmico 60 × 40", true, 60, 40, 1, 1), paper(24, "Rollo 32 × 25", true, 32, 25, 1, 1), paper(22, "Hoja A4 3 × 7", false, 210, 297, 3, 7, true, 5), paper(23, "Hoja carta antigua", false, 216, 279, 2, 5, false)];
const defaults: Record<string, unknown> = {
  Central: { context: "Central", templateId: id(1), paperFormatId: id(21), profileName: "Térmica mostrador", dpi: 203, rowVersion: 4, isValid: true },
  Items: { context: "Items", templateId: id(1), paperFormatId: id(22), profileName: "Láser oficina", dpi: 300, rowVersion: 2, isValid: true },
  Inventory: { context: "Inventory", templateId: id(3), paperFormatId: id(23), profileName: "Bodega", dpi: 203, rowVersion: 6, isValid: false },
};
const item = (n: number, sku: string, name: string) => ({ id: id(n), sku, shortName: name, variants: [], packagingLevels: [
  { id: id(40), name: "Funda x6", uomAbbrev: "und", isActive: true }, { id: id(41), name: "Caja x24", uomAbbrev: "und", isActive: true }] });
/** Server-side presentation resolution simulated from the request: null = base unit. */
const presentations: Record<string, { name: string; quantity: string; price: number }> = {
  [id(40)]: { name: "Funda x6", quantity: "6", price: 14.4 }, [id(41)]: { name: "Caja x24", quantity: "24", price: 55.2 },
};
const preparedRequests: { rows: { packagingLevelId: string | null; copies: number }[] }[] = [];
const preparation = (request: { rows: { selectionId: string; itemId: string; variantId: string | null; packagingLevelId: string | null; copies: number }[] }) => ({
  configuration: { context: "Items", templateId: id(1), templateName: "Góndola 60 × 40", templateVersionId: id(11), versionNumber: 2, templateSource: "Default", paperFormatId: id(22), paperName: "Hoja A4 3 × 7", paperSource: "Default", profileName: "Láser oficina", dpi: 300, profileSource: "Default", priceListId: null },
  // The simulated answer reflects the request: presentation of each row, and one label per copy.
  rows: request.rows.map((r, i) => {
    const p = r.packagingLevelId ? presentations[r.packagingLevelId] : { name: "Unidad", quantity: "1", price: i ? 2.4 : 2.65 };
    return { ...r, data: { productName: i ? "Aceite girasol 1 L" : "Arroz grano largo 2 kg", sku: i ? "ACE-001" : "ARR-002", brand: i ? "Girasol" : null,
      presentationName: p.name, baseQuantity: p.quantity, finalPrice: p.price, currencyCode: "USD", barcodeValue: "7861234567897", barcodeType: "Ean13" } };
  }),
  labelCount: request.rows.reduce((total, r) => total + r.copies, 0),
  pageCount: Math.ceil(request.rows.reduce((total, r) => total + r.copies, 0) / SHEET_CELLS), notices: [{ code: "EmptyField", elementId: id(102), selectionId: request.rows[0].selectionId }], resolvedAtUtc: "2026-12-18T15:00:00Z", fingerprint: "a".repeat(64),
});

async function open(page: Page, width: number, screen: "settings" | "print") {
  await page.setViewportSize({ width, height: width > 600 ? 900 : 844 });
  const json = (route: Route, body: unknown, status = 200) => route.fulfill({ status, contentType: "application/json", body: JSON.stringify(status === 200 ? { data: body } : { message: "No encontrado" }) });
  await page.route("**/__labels*", route => route.fulfill({ contentType: "text/html", body: SHELL }));
  await page.route(u => u.pathname.startsWith("/api/"), async route => {
    const url = new URL(route.request().url()), path = url.pathname;
    if (path.endsWith("/labels/fonts")) return json(route, ["DejaVu Sans", "Liberation Sans"]);
    // Simulated verdict (UX only): barcode geometry is accepted against the real backend, never against this mock.
    if (path.endsWith("/labels/designer/barcode-check")) {
      const body = route.request().postDataJSON() as { definitionJson: string; dpi: number; sampleBarcodeType: string; sampleBarcodeValue?: string };
      const doc = JSON.parse(body.definitionJson) as { elements: { id: string; type: string; widthMm: number; heightMm: number; xMm: number; yMm: number }[] };
      // Real-engine minimums at 203 DPI (LABELS-UX-02 evidence) for the Code 128 samples used here; EAN-13 otherwise.
      const code128: Record<string, [number, number]> = { "1234": [19.27, 8.76], "12345678": [24.78, 8.76] };
      const c = body.sampleBarcodeType === "Code128" ? code128[body.sampleBarcodeValue ?? ""] : undefined;
      const required = c ? { widthMm: c[0], heightMm: c[1] } : { widthMm: 42.42, heightMm: 29.39 };
      return json(route, { sampleBarcodeType: body.sampleBarcodeType, sampleValue: body.sampleBarcodeValue ?? "5901234123457", dpi: body.dpi, minimumWithText: required, minimumWithoutText: { widthMm: required.widthMm, heightMm: c ? 5 : 26 },
        elements: doc.elements.filter(e => e.type === "Barcode").map(e => ({ elementId: e.id, available: { widthMm: e.widthMm, heightMm: e.heightMm }, required,
          ...(e.widthMm >= required.widthMm && e.heightMm >= required.heightMm
            ? { compatible: true, adjustment: { xMm: e.xMm, yMm: e.yMm, ...required }, adjustmentBlocker: null }
            : { compatible: false, adjustment: null, adjustmentBlocker: "Overlap" }) })),
        texts: doc.elements.filter(e => e.type === "Text").map(e => ({ elementId: e.id, status: "Fits", overflow: "Wrap", available: { widthMm: e.widthMm, heightMm: e.heightMm }, required: { widthMm: e.widthMm, heightMm: 4 }, lines: 1, lineHeightMm: 4 })) });
    }
    if (/\/labels\/templates\/[^/]+\/versions$/.test(path)) return json(route, versions);
    if (path.endsWith("/labels/templates")) return json(route, Number(url.searchParams.get("skip")) ? [] : templates);
    if (path.endsWith("/labels/paper-formats")) return json(route, Number(url.searchParams.get("skip")) ? [] : papers);
    const ctx = /\/labels\/defaults\/(\w+)$/.exec(path)?.[1];
    if (ctx) return defaults[ctx] ? json(route, defaults[ctx]) : json(route, null, 404);
    if (path.endsWith("/printing/templates")) return json(route, [{ id: id(1), name: "Góndola 60 × 40", versionId: id(11), versionNumber: 2, widthMm: 60, heightMm: 40 }]);
    if (path.endsWith("/printing/paper-formats")) return json(route, papers.filter(v => v.isActive).map(({ id: pid, name, definition }) => ({ id: pid, name, definition })));
    if (/\/printing\/defaults\/Items$/.test(path)) return json(route, { ...(defaults.Items as object), templateVersionId: id(11) });
    if (path.endsWith("/printing/prepare")) { const body = route.request().postDataJSON(); preparedRequests.push(body); return json(route, preparation(body)); }
    if (/\/items\/[^/]+$/.test(path)) return json(route, path.endsWith("1") ? item(1, "ARR-002", "Arroz grano largo 2 kg") : item(2, "ACE-001", "Aceite girasol 1 L"));
    return json(route, []);
  });
  await page.goto(screen === "print" ? "/__labels?screen=print" : "/__labels");
  const loaded = await page.evaluate(async () => {
    try { await document.fonts.load('24px "Material Symbols Outlined"', "help"); } catch { /* sin red */ }
    return document.fonts.check('24px "Material Symbols Outlined"');
  });
  if (!loaded) await page.addStyleTag({ content: ".material-symbols-outlined{display:inline-block;width:1em;overflow:hidden;white-space:nowrap}" });
}
// Document overflow, plus any section wider than the viewport (clipped content counts as overflow too).
const overflow = (page: Page) => page.evaluate(() => Math.max(document.documentElement.scrollWidth - document.documentElement.clientWidth,
  ...[...document.querySelectorAll(".zh-form-section, .lbl-toolbar, .lbl-designer__header, .lbl-designer__panel, .lbl-designer__stage")].map(e => Math.round(e.getBoundingClientRect().right - document.documentElement.clientWidth))));
const shot = async (page: Page, name: string) => {
  expect(await overflow(page), `${name}: sin desborde horizontal del documento`).toBeLessThanOrEqual(0);
  // A dialog is captured once its entrance animation has finished; otherwise the viewport grows to the content
  // height (the layout scrolls inside its own frame), keeping the width under test.
  if (await page.getByRole("dialog").count()) {
    await page.waitForFunction(() => document.getAnimations().every(a => a.playState !== "running"));
    await page.waitForTimeout(300);
    await page.screenshot({ path: `test-results/labels-ux/${name}.png`, animations: "disabled" });
    return;
  }
  const size = page.viewportSize()!;
  const height = await page.evaluate(() => Math.max(...[...document.querySelectorAll("*")].map(e => e.scrollHeight)));
  await page.setViewportSize({ width: size.width, height: Math.min(height + 80, 6000) });
  await page.screenshot({ path: `test-results/labels-ux/${name}.png`, animations: "disabled" });
  await page.setViewportSize(size);
};
/** Every table fits its container: no horizontal scroll is needed to reach data or actions. */
const tablesFit = (page: Page) => page.evaluate(() => [...document.querySelectorAll(".table-scroll")].every(e => e.scrollWidth <= e.clientWidth + 1));
/** The element is visible and lies entirely inside the viewport width (reachable without horizontal scrolling). */
async function reachable(page: Page, locator: ReturnType<Page["locator"]>) {
  await locator.scrollIntoViewIfNeeded();
  await expect(locator).toBeVisible();
  const box = (await locator.boundingBox())!;
  expect(box.x).toBeGreaterThanOrEqual(0);
  expect(box.x + box.width).toBeLessThanOrEqual(page.viewportSize()!.width);
}

for (const [width, label] of [[1440, "desktop"], [390, "mobile"]] as const) {
  test(`${label}: diseñador con datos de ejemplo y formatos con tamaño máximo`, async ({ page }) => {
    await open(page, width, "settings");
    await expect(page.getByRole("button", { name: "Ver", exact: true }).first()).toBeVisible();
    await shot(page, `${label}-00-plantillas`);
    // Ver opens the single designer on the current publication (60 × 40) and identifies the previous draft v3.
    await page.getByRole("button", { name: "Ver", exact: true }).first().click();
    await expect(page.getByRole("group", { name: "Etiqueta de 60 × 40 mm" })).toBeVisible();
    await expect(page.getByText(/Borrador v3 con cambios sin publicar/)).toBeVisible();
    await expect(page.getByRole("button", { name: "Guardar" })).toBeDisabled();
    await expect(page.getByText("Sin cambios para guardar.")).toBeVisible();
    await page.getByRole("button", { name: "Recuperar borrador v3" }).click();
    const view = page.getByRole("group", { name: "Etiqueta de 62 × 40 mm" });
    await expect(view).toContainText("Producto de muestra");
    await expect(view).toContainText("$12.50");
    await expect(view).toContainText("5901234123457");
    await expect(view).not.toContainText("{");
    await page.getByRole("button", { name: "Seleccionar Texto 3" }).click();
    await expect(page.getByLabel("Desde la izquierda (X) (mm)")).toHaveValue("2");
    await shot(page, `${label}-01-disenador`);
    // LABELS-UX-02: a 48 × 17 mm barcode is reported as incompatible (simulated verdict), never drawn as valid.
    await page.getByRole("button", { name: /Seleccionar Código de barras 5/ }).click();
    await expect(page.getByRole("button", { name: /Seleccionar Código de barras 5 — Necesita más espacio/ })).toHaveClass(/lbl-el--incompatible/);
    await expect(page.getByRole("group", { name: /Compatibilidad del código de barras/ })).toContainText("42.42 × 29.39 mm");
    await expect(page.getByRole("button", { name: "Vista previa PDF" })).toBeDisabled();
    // The sample incompatibility is not a template error: Save stays available for the recovered changes.
    await expect(page.getByText(/No es un error de la plantilla y no impide guardar/)).toBeVisible();
    await expect(page.getByRole("button", { name: "Guardar" })).toBeEnabled();
    await expect(page.getByRole("combobox", { name: "Resolución de la impresora" })).toContainText("203 DPI — Resolución estándar");
    await shot(page, `${label}-01b-codigo-barras`);

    // LABELS-UX-02: small labels with an editable Code 128 sample (name, price and barcode).
    for (const [w, h, code, shotName] of [["20", "20", "1234", "01c-pequena-20x20"], ["32", "25", "12345678", "01d-pequena-32x25"]] as const) {
      await open(page, width, "settings");
      await page.getByRole("button", { name: "Ver", exact: true }).first().click();
      await expect(page.getByRole("button", { name: /^Eliminar elemento/ })).toHaveCount(5);
      while (await page.getByRole("button", { name: /^Eliminar elemento/ }).count()) await page.getByRole("button", { name: /^Eliminar elemento/ }).first().click();
      await page.getByLabel("Ancho (mm)").first().fill(w);
      await page.getByLabel("Alto (mm)").first().fill(h);
      await page.getByRole("combobox", { name: "Tipo de código de ejemplo" }).selectOption("Code128");
      await page.getByRole("textbox", { name: "Código de ejemplo" }).fill(code);
      await page.getByRole("button", { name: "Añadir Texto" }).click();
      await page.getByRole("button", { name: "Añadir Código de barras" }).click();
      await page.getByRole("button", { name: /Seleccionar Código de barras 2/ }).click();
      const panel = page.getByRole("group", { name: /Compatibilidad del código de barras/ });
      await expect(panel).toContainText("Compatible");
      await expect(panel).toContainText(`Code 128 · ${code}`);
      await expect(page.getByRole("group", { name: `Etiqueta de ${w} × ${h} mm` })).toContainText(code);
      await expect(page.getByRole("button", { name: "Vista previa PDF" })).toBeEnabled();
      await shot(page, `${label}-${shotName}`);
    }

    await open(page, width, "settings");
    await page.getByRole("tab", { name: "Formatos de papel" }).click();
    await expect(page.getByText("Espacio por etiqueta: 63.33 × 41 mm")).toBeVisible();
    await shot(page, `${label}-02-formatos`);
    await page.getByRole("row", { name: /Hoja A4 3 × 7/ }).getByRole("button", { name: "Editar formato" }).click();
    const sheetSpace = page.getByRole("dialog").getByText("Espacio por etiqueta: 63.33 × 41 mm");
    await sheetSpace.scrollIntoViewIfNeeded();
    await expect(sheetSpace).toBeVisible();
    await shot(page, `${label}-03-formato-hoja`);
    await page.locator(".zh-toggle-tile", { hasText: "Rollo" }).click();
    await page.getByText(/Un rollo imprime una etiqueta tras otra/).scrollIntoViewIfNeeded();
    await expect(page.getByText(/Un rollo imprime una etiqueta tras otra/)).toBeVisible();
    await expect(page.getByLabel("Columnas")).toHaveCount(0);
    await shot(page, `${label}-04-formato-rollo`);
  });

  test(`${label}: predeterminados utilizables sin desplazamiento horizontal`, async ({ page }) => {
    await open(page, width, "settings");
    await page.getByRole("tab", { name: "Configuración predeterminada" }).click();
    await expect(page.getByText("Sin configuración predeterminada", { exact: true })).toBeVisible();
    expect(await tablesFit(page)).toBe(true);
    for (const context of ["Central", "Ítems", "Compras", "Inventario"]) await reachable(page, page.getByRole("button", { name: `Configurar ${context}` }));
    await reachable(page, page.getByText("Inválido"));
    await reachable(page, page.getByText("Perfil: Láser oficina · 300 DPI"));
    await shot(page, `${label}-05-predeterminados`);
    await page.getByRole("button", { name: "Configurar Central" }).click();
    await expect(page.getByLabel(/^Nombre del perfil de impresión/)).toHaveValue("Térmica mostrador");
    await shot(page, `${label}-06-predeterminado-central`);
  });

  test(`${label}: administración con dimensiones, compatibilidad y consulta de versiones`, async ({ page }) => {
    await open(page, width, "settings");
    // Published size and a different draft size; availability for printing.
    // Name, size and printing availability; the list offers only Ver, Historial and Activar/Desactivar.
    await expect(page.getByText("Borrador v3 pendiente: ábrala con Ver para recuperarlo")).toBeVisible();
    await expect(page.getByText("Disponible para imprimir").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Editar diseño" })).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Publicar borrador" })).toHaveCount(0);
    expect(await tablesFit(page)).toBe(true);
    for (const row of ["Góndola 60 × 40", "Precio oferta", "Precio 32 × 25", "Caja master"]) {
      const actions = page.getByRole("row", { name: new RegExp(row) });
      await reachable(page, actions.getByRole("button", { name: "Ver", exact: true }));
      await reachable(page, actions.getByRole("button", { name: "Historial de versiones" }));
      await reachable(page, actions.getByRole("button", { name: /^(Activar|Desactivar)$/ }));
    }
    await shot(page, `${label}-10-plantillas-dimensiones`);
    await page.getByRole("row", { name: /Góndola 60 × 40/ }).getByRole("button", { name: "Historial de versiones" }).click();
    await expect(page.getByRole("dialog").getByText("62 × 40 mm")).toBeVisible();
    expect(await tablesFit(page)).toBe(true);
    await reachable(page, page.getByRole("dialog").getByRole("button", { name: "Usar como base" }).first());
    await shot(page, `${label}-11-historial-dimensiones`);
    // History reuses the designer read-only; closing returns to the history.
    await page.getByRole("dialog").getByRole("button", { name: "Consultar" }).first().click();
    await expect(page.getByText("Versión v2 · solo lectura")).toBeVisible();
    await expect(page.getByRole("group", { name: "Etiqueta de 60 × 40 mm" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Guardar" })).toHaveCount(0);
    await shot(page, `${label}-12-version-publicada`);
    await page.getByRole("button", { name: "Cerrar" }).click();
    await expect(page.getByRole("dialog").getByText("62 × 40 mm")).toBeVisible();

    // Roll 32 × 25: compatible without margins; 1 mm margins leave 30 × 23 mm and the template no longer fits.
    await open(page, width, "settings");
    await page.getByRole("tab", { name: "Formatos de papel" }).click();
    await page.getByRole("row", { name: /Rollo 32 × 25/ }).getByRole("button", { name: "Editar formato" }).click();
    const dialog = page.getByRole("dialog");
    const fit = dialog.locator(".lbl-fit-list li", { hasText: "Precio 32 × 25" });
    await expect(fit).toContainText("Compatible");
    for (const margin of ["Margen superior (mm)", "Margen derecho (mm)", "Margen inferior (mm)", "Margen izquierdo (mm)"]) await dialog.getByLabel(margin).fill("1");
    await expect(dialog.getByText("Espacio por etiqueta: 30 × 23 mm")).toBeVisible();
    await expect(fit).toContainText("excede 2 mm de ancho y 2 mm de alto");
    await fit.scrollIntoViewIfNeeded();
    await shot(page, `${label}-13-rollo-margenes-incompatible`);
    await dialog.getByRole("button", { name: "Cancelar" }).last().click();

    // Defaults: an incompatible combination shows the excess per axis and cannot be saved.
    await open(page, width, "settings");
    await page.getByRole("tab", { name: "Configuración predeterminada" }).click();
    await expect(page.getByText("Reservado").first()).toBeVisible();
    await page.getByRole("button", { name: "Configurar Ítems" }).click();
    await page.getByLabel(/^Plantilla publicada/).selectOption({ index: 1 });
    await page.getByLabel(/^Formato de papel/).selectOption({ label: "Rollo 32 × 25 · espacio 32 × 25 mm" });
    await expect(page.getByRole("dialog").getByText(/Incompatible: plantilla 60 × 40 mm/)).toBeVisible();
    await expect(page.getByRole("dialog").getByRole("button", { name: "Guardar" })).toBeDisabled();
    await reachable(page, page.getByRole("dialog").getByRole("button", { name: "Elegir otro formato" }));
    await shot(page, `${label}-14-predeterminado-incompatible`);
  });

  test(`${label}: selección y revisión utilizables sin desplazamiento horizontal`, async ({ page }) => {
    await open(page, width, "print");
    await expect(page.getByLabel("Copias")).toHaveCount(2);
    const sections = page.locator(".lbl-print-layout > .zh-form-section");
    const selectionBox = await sections.nth(0).boundingBox();
    const configurationBox = await sections.nth(1).boundingBox();
    expect(selectionBox).not.toBeNull();
    expect(configurationBox).not.toBeNull();
    if (width === 1440) {
      expect(Math.abs(selectionBox!.y - configurationBox!.y)).toBeLessThan(2);
      expect(selectionBox!.width / configurationBox!.width).toBeCloseTo(65 / 35, 1);
    } else {
      expect(configurationBox!.y).toBeGreaterThan(selectionBox!.y);
    }
    for (const name of ["Preparar", "Generar PDF", "Descargar", "Imprimir"]) {
      await expect(page.locator(".lbl-print-actions").getByRole("button", { name, exact: true })).toBeVisible();
    }
    expect(await tablesFit(page)).toBe(true);
    const copies = page.getByLabel("Copias").first();
    await reachable(page, copies);
    await copies.fill("3");
    const presentation = page.getByLabel("Presentación").first();
    await reachable(page, presentation);
    await presentation.selectOption({ label: "Funda x6 (und)" });
    await reachable(page, page.getByRole("button", { name: "Agregar presentaciones" }).first());
    await reachable(page, page.getByRole("button", { name: "Quitar fila" }).nth(1));
    await expect(page.getByText("2 filas · 4 etiquetas")).toBeVisible();
    await shot(page, `${label}-07-generacion-seleccion`);
    await page.getByRole("button", { name: "Preparar" }).click();
    await expect(page.getByText("Revisión de datos preparados")).toBeVisible();
    expect(await tablesFit(page)).toBe(true);
    // The request carries the edited copies and the chosen presentation; the review reflects both (4 labels, 1 page).
    const sent = preparedRequests.at(-1)!.rows;
    expect(sent.map(r => [r.packagingLevelId, r.copies])).toEqual([[id(40), 3], [id(40), 1]]);
    const review = page.locator(".lbl-review");
    await reachable(page, review.getByText("4 etiquetas en 1 página"));
    const rows = review.locator("tbody tr");
    await expect(rows.nth(0)).toContainText("Funda x6 × 6");
    await expect(rows.nth(0)).toContainText("3 copias");
    await expect(rows.nth(1)).toContainText("Funda x6 × 6");
    await expect(rows.nth(1)).toContainText("Girasol");
    await expect(rows.nth(1)).toContainText("1 copia");
    for (const text of ["ARR-002 · Arroz grano largo 2 kg", "7861234567897 (Ean13)", "3 copias"]) await reachable(page, review.getByText(text).first());
    await reachable(page, review.locator(".zh-money-value").first());
    await reachable(page, page.getByRole("button", { name: "Generar PDF" }));
    await shot(page, `${label}-08-generacion-revision`);
  });
}
