import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { runCheckI18nKeys } from './check-i18n-keys.mjs';

const DOMAINS = `import type { Locale } from "./dictionaries";
export const i18nDomains = ["sales", "caja"] as const;
const resourceUrls = import.meta.glob<string>(
  ["./locales/*/*.json", "!./locales/es/core.json"],
  { query: "?url&no-inline", import: "default", eager: true },
);
`;

const BASE = {
  'main.tsx': 'import { Shell } from "./Shell";\nconst App = lazy(() => import("./App.tsx"));\n',
  'App.tsx': 'import { salesRoutes } from "./routes/salesRoutes";\n',
  'Shell.tsx': 't("common.save");\n',
  'i18n/dictionaries.ts': 'import es from "./locales/es/core.json";\n',
  'i18n/domains.ts': DOMAINS,
  'i18n/locales/es/core.json': { 'common.save': 'Guardar' },
  'i18n/locales/en/core.json': { 'common.save': 'Save' },
  'i18n/locales/es/sales.json': { 'sales.title': 'Venta {{n}}', 'sales.state.Draft': 'Borrador', 'help.sales.short': 'Ayuda' },
  'i18n/locales/en/sales.json': { 'sales.title': 'Sale {{n}}', 'sales.state.Draft': 'Draft', 'help.sales.short': 'Help' },
  'i18n/locales/es/caja.json': { 'caja.title': 'Caja' },
  'i18n/locales/en/caja.json': { 'caja.title': 'Cash' },
  'help/helpRegistry.ts': 'export const R = { [HELP_KEYS.SALES]: {\n i18nPrefix: "help.sales", title: "x" } };\n',
  'modules/sales/SalesPage.tsx': 'import { Cash } from "../caja/Cash";\nt(`sales.state.${s}`);\n',
  'modules/caja/Cash.tsx': '// t("sales.title") en comentario no cuenta\nt("caja.title");\n',
  'routes/salesRoutes.tsx':
    'const SalesPage = lazyNamedPage(\n  () => import("../modules/sales/SalesPage"),\n  "SalesPage",\n  ["caja", "sales"],\n);\n',
};

function run(changes = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'i18n-check-'));
  try {
    for (const [name, content] of Object.entries({ ...BASE, ...changes })) {
      if (content === null) continue;
      const file = path.join(dir, name);
      fs.mkdirSync(path.dirname(file), { recursive: true });
      fs.writeFileSync(file, typeof content === 'string' ? content : JSON.stringify(content));
    }
    return runCheckI18nKeys({ srcDir: dir }).violations.map((v) => `${v.rule}|${v.file}|${v.message}`);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}

const route = (domains) => BASE['routes/salesRoutes.tsx'].replace('["caja", "sales"]', domains);

function expectOnly(violations, rule, pattern) {
  assert.equal(violations.length, 1, violations.join('\n'));
  assert.match(violations[0], new RegExp(`^${rule}\\|`));
  assert.match(violations[0], pattern);
}

test('acepta recursos modulares íntegros con dependencias declaradas', () => {
  assert.deepEqual(run(), []);
});

test('el repositorio cumple la regla', () => {
  assert.deepEqual(runCheckI18nKeys().violations, []);
});

test('exige correspondencia es/en y parámetros iguales por dominio', () => {
  expectOnly(run({ 'i18n/locales/en/caja.json': {} }), 'F-i18n-missing-en', /en\/caja\.json.*caja\.title/);
  expectOnly(run({ 'i18n/locales/en/caja.json': { 'caja.title': 'Cash', 'caja.x': 'X' } }), 'F-i18n-orphan-en', /caja\.x/);
  expectOnly(run({ 'i18n/locales/en/core.json': { 'common.save': 'Save {{x}}' } }), 'F-i18n-params', /common\.save/);
});

test('rechaza claves repetidas dentro de un archivo y entre dominios', () => {
  expectOnly(run({ 'i18n/locales/es/caja.json': '{"caja.title":"a","caja.title":"b"}' }), 'F-i18n-duplicate', /caja\.title/);
  const extra = { 'caja.title': 'Caja', 'sales.title': 'Venta {{n}}' };
  expectOnly(
    run({ 'i18n/locales/es/caja.json': extra, 'i18n/locales/en/caja.json': extra }),
    'F-i18n-duplicate-domain', /sales\.title/,
  );
});

test('exige que registro y archivos coincidan', () => {
  expectOnly(run({ 'i18n/locales/en/caja.json': null }), 'F-i18n-missing-locale', /en\/caja\.json/);
  expectOnly(run({ 'i18n/locales/es/extra.json': {} }), 'F-i18n-registry', /extra\.json/);
  expectOnly(run({ 'i18n/locales/es.json': {} }), 'F-i18n-monolith', /locales\/es\.json/);
  assert.ok(run({ 'i18n/domains.ts': DOMAINS.replace('"caja"', '"caja", "caja"') }).some((v) => /list of unique domains/.test(v)));
});

test('el contenido de los dominios no puede entrar en el bundle', () => {
  const staticImport = (source) => ({ 'i18n/dictionaries.ts': `${BASE['i18n/dictionaries.ts']}${source}\n` });
  expectOnly(run(staticImport('import sales from "./locales/es/sales.json";')), 'F-i18n-static-import', /es\/sales\.json/);
  expectOnly(run(staticImport('import en from "./locales/en/core.json";')), 'F-i18n-static-import', /en\/core\.json/);
  expectOnly(
    run({ 'Shell.tsx': 'const all = import.meta.glob("./i18n/locales/*/*.json", { eager: true });\n/* x */\n' }),
    'F-i18n-static-import', /\*\/\*\.json/,
  );
  for (const domains of [
    DOMAINS.replace('query: "?url&no-inline", ', ''),
    DOMAINS.replace('?url&no-inline', '?url'),
    `${DOMAINS}import sales from "./locales/es/sales.json";\n`,
    `${DOMAINS}const all = import.meta.glob("./locales/es/*.json", { eager: true });\n`,
  ]) expectOnly(run({ 'i18n/domains.ts': domains }), 'F-i18n-static-import', /only by URL/);
});

test('el arranque no puede consumir dominios diferidos', () => {
  expectOnly(run({ 'Shell.tsx': 't("sales.title");\n' }), 'F-i18n-startup', /Shell\.tsx.*"sales"/);
});

test('cada ruta declara exactamente sus dominios, incluidos los de componentes reutilizados', () => {
  expectOnly(run({ 'routes/salesRoutes.tsx': route('["sales"]') }), 'F-i18n-route-domains', /must declare "caja": caja\.title/);
  expectOnly(run({ 'routes/salesRoutes.tsx': route('DOMAINS') }), 'F-i18n-route-domains', /literal list/);
  expectOnly(
    run({ 'modules/sales/SalesPage.tsx': 't("sales.title");\n' }),
    'F-i18n-route-domains', /unused domain "caja"/,
  );
});

test('una ayuda contextual obliga a declarar el dominio de sus textos', () => {
  expectOnly(
    run({
      'modules/sales/SalesPage.tsx': 'import { Cash } from "../caja/Cash";\nHELP_KEYS.SALES;\n',
      'routes/salesRoutes.tsx': route('["caja"]'),
    }),
    'F-i18n-route-domains', /must declare "sales": help\.sales\.short/,
  );
});
