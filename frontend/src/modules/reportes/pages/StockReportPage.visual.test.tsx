// @vitest-environment jsdom
import { afterAll, afterEach, beforeAll, beforeEach, expect, it, vi } from "vitest";
import { act, cleanup, render } from "@testing-library/react";
import { chromium, type Browser } from "@playwright/test";
import { readFileSync, mkdirSync } from "node:fs";
import { resolve, dirname } from "node:path";
import { I18nProvider } from "../../../i18n/i18n";
import { LayoutFrame } from "../../../components/layout/LayoutFrame";
import { StockReportPage } from "./StockReportPage";
import { stockLookupFacade, type StockReportRowDto } from "../../inventory/facades/stockLookupFacade";

vi.mock("../../inventory/facades/stockLookupFacade", () => ({ stockLookupFacade: { getReport: vi.fn() } }));
vi.mock("../../inventory/facades/warehouseLookupFacade", () => ({ warehouseLookupFacade: { list: async () => [] } }));
vi.mock("../../../store/authStore", () => ({ useAuthStore: (select: (s: { companySessionVersion: number }) => unknown) => select({ companySessionVersion: 1 }) }));
vi.mock("../../../lib/messages", () => ({ message: { error: vi.fn() } }));

const root = resolve(import.meta.dirname, "../../../..");
function cssFile(path: string): string {
  return readFileSync(path, "utf8").replace(/^\uFEFF/, "").replace(/@import\s+"([^"]+)";/g,
    (_, target: string) => cssFile(resolve(dirname(path), target)));
}
const source = readFileSync(resolve(import.meta.dirname, "StockReportPage.tsx"), "utf8");
const css = ["src/index.css", "src/components/ReportPageTemplate.css", "src/components/layout/LayoutFrame.css"]
  .map((path) => cssFile(resolve(root, path))).join("\n") +
  [...source.matchAll(/import "([^"]+\.css)";/g)].map((m) => cssFile(resolve(import.meta.dirname, m[1]))).join("\n");
let browser: Browser;
beforeAll(async () => { browser = await chromium.launch({ headless: true }); });
afterAll(async () => { await browser?.close(); });
afterEach(() => cleanup());
beforeEach(() => vi.clearAllMocks());

function row(sku: string, values: Partial<StockReportRowDto>): StockReportRowDto {
  return {
    productId: `p-${sku}`, warehouseId: "w-1", sku, productName: "Producto de prueba", warehouseName: "Bodega Central",
    quantity: "0", reservedQuantity: "0", availableQuantity: "0", averageCost: 0, stockValue: 0, status: "Disponible",
    ...values,
  };
}

// SSOT-06 — casos representativos: reserva cero y positiva; disponible positivo, cero y negativo;
// física totalmente reservada frente a ausencia de stock; cantidades largas; nombres largos; costos
// y valores de magnitudes distintas.
const RESULTS: StockReportRowDto[] = [
  row("SKU-001", { quantity: "12000", reservedQuantity: "100", availableQuantity: "11900", averageCost: 0.1218575, stockValue: 1462.29 }),
  row("SKU-002", { productName: "Producto agotado", status: "SinStock" }),
  row("SKU-003", { productName: "Producto con cantidades largas", quantity: "1234567.123456", reservedQuantity: "250000.5",
    availableQuantity: "984566.623456", averageCost: 0.123456, stockValue: 152415.79 }),
  row("SKU-004", { productName: "Aceite vegetal de girasol premium botella PET 900 ml caja x 12 unidades",
    warehouseName: "Bodega Matriz Centro de Distribución Norte", quantity: "48", reservedQuantity: "48",
    availableQuantity: "0", averageCost: 25.5, stockValue: 1224 }),
  row("SKU-005", { productName: "Arroz", quantity: "3", reservedQuantity: "5", availableQuantity: "-2",
    averageCost: 1250.75, stockValue: 3752.25, status: "Bajo" }),
];

for (const width of [390, 1024, 1440, 1920]) for (const scenario of ["empty", "loading", "results", "error"]) {
  it(`${scenario} at ${width}px uses the available space without overflow`, async () => {
    const getReport = vi.mocked(stockLookupFacade.getReport);
    if (scenario === "loading") getReport.mockImplementation(() => new Promise(() => {}));
    else if (scenario === "error") getReport.mockRejectedValue(new Error("Fallo simulado"));
    else getReport.mockResolvedValue(scenario === "empty" ? [] : RESULTS);
    let container!: HTMLElement;
    await act(async () => {
      container = render(<I18nProvider><LayoutFrame><StockReportPage /></LayoutFrame></I18nProvider>).container;
    });
    const page = await browser.newPage({ viewport: { width, height: 900 } });
    try {
      await page.emulateMedia({ reducedMotion: "reduce" });
      await page.setContent(`<style>${css}</style>${container.innerHTML}`);
      const stage = process.env.STOCK_CAPTURE_STAGE;
      if (stage) {
        const destination = resolve(root, "../docs/evidence/stock-report-ux-01", stage);
        mkdirSync(destination, { recursive: true });
        await page.screenshot({ path: resolve(destination, `${scenario}-${width}.png`), fullPage: true, animations: "disabled" });
      }
      const geometry = await page.evaluate(() => {
        const grid = document.querySelector(".pg-kpis")!.getBoundingClientRect();
        const cards = Array.from(document.querySelectorAll(".pg-kpi")).map((el) => el.getBoundingClientRect());
        const fields = document.querySelector(".rpt-filters-fields")!.getBoundingClientRect();
        const fieldBoxes = Array.from(document.querySelectorAll(".rpt-filter-field")).map((el) => el.getBoundingClientRect());
        const inputs = Array.from(document.querySelectorAll(".rpt-filter-field input, .rpt-filter-field select")).map((el) => el.getBoundingClientRect());
        const actions = document.querySelector(".rpt-filters-actions")!.getBoundingClientRect();
        const empty = document.querySelector(".empty-state");
        return { unusedKpiWidth: grid.right - cards[2].right,
          kpiRows: new Set(cards.map((r) => r.top)).size,
          kpiWidths: cards.map((r) => r.width),
          kpiHeight: Math.max(...cards.map((r) => r.height)),
          kpiPadding: getComputedStyle(document.querySelector(".pg-kpi")!).paddingTop,
          filterPadding: getComputedStyle(document.querySelector(".rpt-filters")!).paddingTop,
          fieldRatio: fieldBoxes[1].width / fieldBoxes[0].width,
          unusedFieldWidth: fields.right - inputs[1].right,
          inputsAligned: Math.abs(inputs[0].bottom - inputs[1].bottom) < 1,
          actionsAligned: Math.abs(inputs[0].bottom - actions.bottom) < 3,
          pageFits: document.documentElement.scrollWidth <= window.innerWidth + 1,
          emptyHeight: empty?.parentElement?.getBoundingClientRect().height ?? 0,
          emptyCentered: !empty || getComputedStyle(empty).textAlign === "center" };
      });
      expect(geometry.pageFits).toBe(true);
      expect(geometry.unusedKpiWidth).toBeLessThan(2);
      expect(geometry.kpiRows).toBe(width === 390 ? 3 : 1);
      expect(geometry.kpiPadding).toBe("12px");
      expect(geometry.filterPadding).toBe("12px");
      if (width >= 1024) {
        expect(Math.max(...geometry.kpiWidths) - Math.min(...geometry.kpiWidths)).toBeLessThan(1);
        expect(geometry.kpiHeight).toBeLessThan(80);
        expect(geometry.fieldRatio).toBeGreaterThan(1.8);
        expect(geometry.fieldRatio).toBeLessThan(2.2);
        expect(geometry.unusedFieldWidth).toBeLessThan(2);
        expect(geometry.inputsAligned).toBe(true);
        expect(geometry.actionsAligned).toBe(true);
      }
      if (scenario === "empty") {
        expect(geometry.emptyHeight).toBeLessThan(160);
        expect(geometry.emptyCentered).toBe(true);
      }
      if (scenario === "loading") expect(await page.locator(".loading-state").count()).toBe(1);
      if (scenario === "error") expect(await page.getByText("Error", { exact: true }).count()).toBe(1);
      if (scenario === "results") await expectResultsLayout(page, width);
    } finally { await page.close(); }
  });
}

type Page = Awaited<ReturnType<Browser["newPage"]>>;

async function expectResultsLayout(page: Page, width: number) {
  const r = await page.evaluate(() => {
    const color = (prop: string, value: string) => {
      const probe = document.createElement("span");
      probe.style.setProperty(prop, value);
      document.body.appendChild(probe);
      const resolved = getComputedStyle(probe).getPropertyValue(prop);
      probe.remove();
      return resolved;
    };
    const tokens = {
      body: color("color", "var(--color-text-body)"), primary: color("color", "var(--color-text-primary)"),
      muted: color("color", "var(--color-text-secondary)"), amber: color("color", "var(--color-warning-strong)"),
      green: color("color", "var(--color-success)"), red: color("color", "var(--color-error)"),
      groupBorder: color("color", "var(--color-border-interactive)"),
    };
    const rows = Array.from(document.querySelectorAll("tbody tr"));
    const rowOf = (sku: string) => rows.find((tr) => tr.textContent!.includes(sku))!;
    const style = (el: Element) => { const s = getComputedStyle(el); return { size: s.fontSize, weight: s.fontWeight, color: s.color }; };
    const part = (sku: string, p: string) => rowOf(sku).querySelector(`[data-stock-part="${p}"] .zh-number-value`)!;
    const headers = Array.from(document.querySelectorAll("thead th"));
    const th = document.querySelector("th.rpt-stock-col-qty")!;
    const tds = Array.from(document.querySelectorAll("td.rpt-stock-col-qty"));
    const title = th.querySelector(".rpt-stock-qty__title")!;
    const labels = Array.from(th.querySelectorAll(".rpt-stock-qty__labels > span")).map((el) => el.getBoundingClientRect().right);
    const parts = ["physical", "reserved", "available"];
    const gaps = tds.flatMap((td) => parts.map((p, i) =>
      Math.abs(td.querySelector(`[data-stock-part="${p}"]`)!.getBoundingClientRect().right - labels[i])));
    const groupCells = [th, ...tds];
    const edges = groupCells.map((c) => c.getBoundingClientRect());
    const inner = Array.from(document.querySelectorAll(".rpt-stock-qty__grid, .rpt-stock-qty__grid > span, .rpt-stock-qty__title"));
    const table = document.querySelector("table")!.getBoundingClientRect();
    const share = (selector: string) => document.querySelector(selector)!.getBoundingClientRect().width / table.width;
    const thRect = th.getBoundingClientRect();
    // Holgura fila − Producto/SKU: igual en filas normales aunque un nombre largo pase a dos líneas.
    const height = (sku: string) => rowOf(sku).getBoundingClientRect().height
      - rowOf(sku).querySelector('.rpt-stock-product')!.getBoundingClientRect().height;
    const cellOverflow = Array.from(document.querySelectorAll("tbody td, thead th"))
      .filter((c) => c.scrollWidth > c.clientWidth + 1).map((c) => c.textContent);
    const scroller = document.querySelector(".table-scroll")!;
    return {
      tokens,
      headerCount: headers.length,
      headerBg: new Set(headers.map((h) => getComputedStyle(h).backgroundColor)).size,
      headerAlign: headers.filter((h) => h !== th).every((h) => getComputedStyle(h).verticalAlign === "middle"),
      headerHeight: thRect.height,
      titleBg: getComputedStyle(title).backgroundColor,
      title: style(title), titleRule: getComputedStyle(title).borderBottomWidth,
      titleRuleWidth: Math.abs(title.getBoundingClientRect().width - thRect.width),
      labelsBg: getComputedStyle(th.querySelector(".rpt-stock-qty__labels")!).backgroundColor,
      gaps,
      outerBorders: groupCells.every((c) => {
        const s = getComputedStyle(c);
        return s.borderLeftWidth === "1px" && s.borderRightWidth === "1px" && s.borderLeftStyle === "solid"
          && s.borderLeftColor === tokens.groupBorder && s.borderRightColor === tokens.groupBorder;
      }),
      continuousLeft: Math.max(...edges.map((e) => e.left)) - Math.min(...edges.map((e) => e.left)),
      continuousRight: Math.max(...edges.map((e) => e.right)) - Math.min(...edges.map((e) => e.right)),
      groupSpan: edges.at(-1)!.bottom - edges[0].top - (rows.at(-1)!.getBoundingClientRect().bottom - thRect.top),
      noInnerBorders: inner.every((el) => { const s = getComputedStyle(el); return s.borderLeftWidth === "0px" && s.borderRightWidth === "0px"; }),
      cellOverflow,
      longValue: rowOf("SKU-003").querySelector('[data-stock-part="physical"]')!.textContent,
      shares: {
        product: share("th.rpt-stock-col-product"), warehouse: share("th.rpt-stock-col-warehouse"),
        qty: share("th.rpt-stock-col-qty"), cost: share("th.rpt-stock-col-cost"),
        value: share("th.rpt-stock-col-value"), status: share("th.rpt-stock-col-status"),
      },
      normalHeights: [height("SKU-001"), height("SKU-003")],
      qtyFitsProduct: ["SKU-001", "SKU-003"].every((sku) => {
        const tr = rowOf(sku);
        return tr.querySelector(".rpt-stock-qty__grid")!.getBoundingClientRect().height
          <= tr.querySelector(".rpt-stock-product")!.getBoundingClientRect().height + 0.5;
      }),
      badges: { reserved: rowOf("SKU-004").querySelector(".badge")?.textContent, negative: rowOf("SKU-005").querySelector(".badge")?.textContent },
      fullyReservedStatus: rowOf("SKU-004").querySelector(".rpt-stock-col-status")!.textContent,
      noStockStatus: rowOf("SKU-002").querySelector(".rpt-stock-col-status")!.textContent,
      look: {
        product: style(rowOf("SKU-001").querySelector(".rpt-stock-product > .zh-data-value--default")!),
        sku: style(rowOf("SKU-001").querySelector(".rpt-stock-product > .zh-data-value--muted")!),
        warehouse: style(rowOf("SKU-001").querySelector("td.rpt-stock-col-warehouse")!),
        physical: style(part("SKU-001", "physical")), physicalZero: style(part("SKU-002", "physical")),
        reserved: style(part("SKU-001", "reserved")), reservedZero: style(part("SKU-002", "reserved")),
        available: style(part("SKU-001", "available")), availableZero: style(part("SKU-004", "available")),
        availableNegative: style(part("SKU-005", "available")),
        cost: style(rowOf("SKU-001").querySelector("td.rpt-stock-col-cost .zh-number-value")!),
        value: style(rowOf("SKU-001").querySelector("td.rpt-stock-col-value .zh-number-value")!),
        total: style(document.querySelector(".rpt-stock-total .zh-number-value")!),
      },
      rowBackgrounds: Array.from(document.querySelectorAll("tbody td")).every((td) => getComputedStyle(td).backgroundColor === "rgba(0, 0, 0, 0)"),
      footer: {
        count: document.querySelector('[data-testid="stock-report-count"]')!.textContent,
        total: document.querySelector('[data-testid="stock-report-total"] .zh-number-value')!.textContent,
        kpi: Array.from(document.querySelectorAll(".pg-kpi")).find((k) => k.textContent!.includes("Valor de Inventario"))!
          .querySelector(".pg-kpi-value")!.textContent,
        height: document.querySelector(".rpt-stock-footer")!.getBoundingClientRect().height,
        countLeft: document.querySelector('[data-testid="stock-report-count"]')!.getBoundingClientRect().left
          < document.querySelector('[data-testid="stock-report-total"]')!.getBoundingClientRect().left,
      },
      scrollsInside: scroller.scrollWidth > scroller.clientWidth,
    };
  });

  // Cabecera neutra y uniforme, título con separador limitado al grupo, demás cabeceras centradas.
  expect(r.headerCount).toBe(7);
  expect(r.headerBg).toBe(1);
  expect(r.titleBg).toBe("rgba(0, 0, 0, 0)");
  expect(r.labelsBg).toBe("rgba(0, 0, 0, 0)");
  expect(r.title).toEqual({ size: "11px", weight: "600", color: r.tokens.body });
  expect(r.titleRule).toBe("1px");
  // Separador entre los dos bordes del grupo (la celda incluye medio píxel de cada borde colapsado).
  expect(r.titleRuleWidth).toBeLessThan(1.5);
  expect(r.headerAlign).toBe(true);
  expect(r.headerHeight).toBeLessThan(60);
  // Grupo único: separadores exteriores continuos, sin internos; cantidades bajo su etiqueta.
  expect(r.outerBorders).toBe(true);
  expect(r.continuousLeft).toBeLessThan(1);
  expect(r.continuousRight).toBeLessThan(1);
  expect(Math.abs(r.groupSpan)).toBeLessThan(1);
  expect(r.noInnerBorders).toBe(true);
  for (const gap of r.gaps) expect(gap).toBeLessThan(1.5);
  expect(r.cellOverflow).toEqual([]);
  expect(r.longValue).toBe("1234567.123456");
  // Distribución proporcionada en escritorio; desplazamiento contenido en móvil.
  if (width >= 1440) {
    expect(r.shares.product).toBeGreaterThan(0.22);
    expect(r.shares.product).toBeLessThan(0.36);
    expect(r.shares.qty).toBeGreaterThan(0.24);
    expect(r.shares.qty).toBeLessThan(0.36);
    expect(r.shares.warehouse).toBeLessThan(0.17);
    expect(r.shares.cost).toBeLessThan(0.12);
    expect(r.shares.value).toBeLessThan(0.12);
    expect(r.shares.status).toBeLessThan(0.11);
  }
  if (width === 390) expect(r.scrollsInside).toBe(true);
  else expect(r.scrollsInside).toBe(false);
  // Densidad: la altura de las filas normales la determina Producto / SKU, con la misma holgura.
  expect(Math.abs(r.normalHeights[0] - r.normalHeights[1])).toBeLessThan(1);
  expect(r.qtyFitsProduct).toBe(true);
  // Estados comprensibles sin depender solo del color.
  expect(r.badges).toEqual({ reserved: "Sin disponibilidad", negative: "Negativa" });
  expect(r.fullyReservedStatus).toBe("Disponible");
  expect(r.noStockStatus).toBe("Sin stock");
  // Jerarquía tipográfica y cromática aprobada, resuelta contra los tokens oficiales.
  expect(r.look.product).toEqual({ size: "14px", weight: "500", color: r.tokens.primary });
  expect(r.look.sku).toEqual({ size: "12px", weight: "400", color: r.tokens.muted });
  expect(r.look.warehouse).toEqual({ size: "14px", weight: "400", color: r.tokens.primary });
  expect(r.look.physical).toEqual({ size: "14px", weight: "500", color: r.tokens.body });
  expect(r.look.physicalZero.color).toBe(r.tokens.body);
  expect(r.look.reserved).toEqual({ size: "13px", weight: "400", color: r.tokens.amber });
  expect(r.look.reservedZero.color).toBe(r.tokens.muted);
  expect(r.look.available).toEqual({ size: "16px", weight: "600", color: r.tokens.green });
  expect(r.look.availableZero).toEqual({ size: "16px", weight: "600", color: r.tokens.red });
  expect(r.look.availableNegative).toEqual({ size: "16px", weight: "600", color: r.tokens.red });
  expect(r.look.cost).toEqual({ size: "14px", weight: "400", color: r.tokens.body });
  expect(r.look.value).toEqual({ size: "14px", weight: "600", color: r.tokens.primary });
  expect(r.look.total).toEqual({ size: "16px", weight: "700", color: r.tokens.primary });
  expect(r.rowBackgrounds).toBe(true);
  // Pie en una línea: registros a la izquierda, total igual al KPI a la derecha.
  expect(r.footer.count).toBe("5 registros");
  expect(r.footer.total).toBe(r.footer.kpi);
  expect(r.footer.countLeft).toBe(true);
  if (width >= 1024) expect(r.footer.height).toBeLessThan(48);
}
