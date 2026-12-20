/**
 * check-i18n-keys.mjs
 * Integridad de los recursos i18n modulares (I18N-BUNDLE-01).
 *
 * Recursos: `locales/{es,en}/core.json` (común) y un `{dominio}.json` por dominio de `domains.ts`.
 *
 * Reglas:
 *   - Cada dominio de `i18nDomains` tiene archivo es/en y no hay archivos sin registrar
 *   - es (fuente de verdad) y en tienen las mismas claves por dominio y los mismos parámetros {{x}}
 *   - Ninguna clave se repite dentro de un archivo ni entre dominios
 *   - Solo `core` en español entra en el bundle; domains.ts referencia el resto únicamente por URL
 *   - El arranque consume solo claves `core`; cada ruta declara exactamente los dominios que consume
 *   - Detecta claves vacías en español
 */
import fs from 'node:fs';
import path from 'node:path';
import { REPO_ROOT, walkFiles } from './shared/fs-utils.mjs';
import { createCheckResult, addViolation, addWarning } from './shared/report-utils.mjs';
import { compareLocaleKeys, inspectLocale } from './shared/locale-integrity.mjs';
import { createConsumerGraph, parseHelpPrefixes } from './shared/i18n-consumers.mjs';
import { stripComments } from './shared/rule-utils.mjs';

export const CHECK_NAME = 'i18n-keys';

const CORE = 'core';
const LOCALES = ['es', 'en'];
const DOMAIN_LIST_RE = /\bi18nDomains\s*=\s*\[([^\]]*)\]\s*as\s+const/;
// Única forma admitida de referenciar dominios: por URL, sin incorporar su contenido al bundle.
const URL_GLOB_RE = /import\.meta\.glob<string>\(\s*\["\.\/locales\/\*\/\*\.json", "!\.\/locales\/es\/core\.json"\],\s*\{ query: "\?url&no-inline", import: "default", eager: true \},?\s*\)/;
const LAZY_PAGE_RE = /\blazy(?:Named|Default)Page\(([\s\S]*?)\n?\);/g;

/** Quita comentarios sin confundir con ellos los comodines de una ruta ("./locales/*\/*.json"). */
const maskComments = (source) => source.replace(
  /"(?:[^"\\\n]|\\.)*"|'(?:[^'\\\n]|\\.)*'|`(?:[^`\\]|\\.)*`|\/\*[\s\S]*?\*\/|\/\/.*$/gm,
  (token) => (token.startsWith('/') ? '' : token),
);
const params = (text) => [...new Set([...text.matchAll(/\{\{(\w+)\}\}/g)].map((m) => m[1]))].sort().join(',');
const sample = (items) => `${items.slice(0, 5).join(', ')}${items.length > 5 ? ` (+${items.length - 5})` : ''}`;

export function runCheckI18nKeys({ srcDir = path.join(REPO_ROOT, 'frontend/src') } = {}) {
  const result = createCheckResult(CHECK_NAME);
  const rel = (file) => `frontend/src/${path.relative(srcDir, file).split(path.sep).join('/')}`;
  const fail = (rule, file, message) => addViolation(result, { rule, file: rel(file), message });

  const i18nDir = path.join(srcDir, 'i18n');
  const localesDir = path.join(i18nDir, 'locales');
  const registryFile = path.join(i18nDir, 'domains.ts');
  if (!fs.existsSync(registryFile)) {
    fail('F-i18n-registry', registryFile, 'domain registry not found');
    return result;
  }

  // --- Registro ↔ archivos ---
  const registry = maskComments(fs.readFileSync(registryFile, 'utf8'));
  const domains = [...(registry.match(DOMAIN_LIST_RE)?.[1] ?? '').matchAll(/["'](\w+)["']/g)].map((m) => m[1]);
  if (!domains.length || new Set(domains).size !== domains.length || domains.includes(CORE)) {
    fail('F-i18n-registry', registryFile, 'i18nDomains must be a literal list of unique domains, without "core"');
  }

  const resources = [CORE, ...domains];
  for (const locale of LOCALES) {
    const monolith = path.join(localesDir, `${locale}.json`);
    if (fs.existsSync(monolith)) fail('F-i18n-monolith', monolith, 'monolithic dictionary is not allowed; use a domain file');
    for (const file of walkFiles(path.join(localesDir, locale), { extensions: [] })) {
      const name = path.relative(path.join(localesDir, locale), file);
      if (!resources.some((resource) => name === `${resource}.json`)) {
        fail('F-i18n-registry', file, 'resource is not registered in domains.ts');
      }
    }
  }

  // --- Contenido ---
  const domainOfKey = new Map();
  for (const name of resources) {
    const dictionaries = {};
    for (const locale of LOCALES) {
      const file = path.join(localesDir, locale, `${name}.json`);
      if (!fs.existsSync(file)) {
        fail('F-i18n-missing-locale', file, `resource ${locale}/${name}.json not found`);
        continue;
      }
      const { dictionary, duplicates } = inspectLocale(fs.readFileSync(file, 'utf8'));
      dictionaries[locale] = { file, dictionary };
      for (const key of duplicates) fail('F-i18n-duplicate', file, `duplicate key: ${key}`);
    }
    const { es, en } = dictionaries;
    if (!es) continue;

    for (const [key, value] of Object.entries(es.dictionary)) {
      if (domainOfKey.has(key)) {
        fail('F-i18n-duplicate-domain', es.file, `key also defined in "${domainOfKey.get(key)}": ${key}`);
      } else {
        domainOfKey.set(key, name);
      }
      if (value.trim() === '') {
        addWarning(result, { rule: 'F-i18n-empty', file: rel(es.file), message: `empty value for key: ${key}` });
      }
      if (en && key in en.dictionary && params(value) !== params(en.dictionary[key])) {
        fail('F-i18n-params', en.file, `interpolation differs from es: ${key}`);
      }
    }
    if (!en) continue;
    const { missing, extra } = compareLocaleKeys(es.dictionary, en.dictionary);
    for (const key of missing) fail('F-i18n-missing-en', en.file, `key missing in en: ${key}`);
    for (const key of extra) fail('F-i18n-orphan-en', en.file, `orphan key in en (not in es): ${key}`);
  }

  // --- Puntos de carga permitidos ---
  const isTest = (file) => /\.test\.tsx?$/.test(file) || file.startsWith(path.join(srcDir, 'test') + path.sep);
  const dictionariesFile = path.join(i18nDir, 'dictionaries.ts');
  const sources = walkFiles(srcDir, { extensions: ['.ts', '.tsx'] }).filter((file) => !isTest(file));
  for (const file of sources) {
    if (file === registryFile) continue;
    const source = maskComments(fs.readFileSync(file, 'utf8'));
    for (const [, target] of source.matchAll(/["'`][^"'`\n]*\blocales\/([^"'`\n]*)["'`]/g)) {
      const allowed = file === dictionariesFile && target === `es/${CORE}.json`;
      if (!allowed) fail('F-i18n-static-import', file, `load translations through domains.ts, not locales/${target}`);
    }
  }
  const registryRest = registry.replace(URL_GLOB_RE, '');
  if (registryRest === registry || /\bimport\s*(?:\(|\.meta)|(?:^|\n)\s*import\s+(?!type\b)/.test(registryRest)) {
    fail('F-i18n-static-import', registryFile, 'domains.ts must reference locales only by URL (?url&no-inline)');
  }

  // --- Consumidores: arranque y rutas ---
  const helpDir = path.join(srcDir, 'help');
  const helpRegistry = path.join(helpDir, 'helpRegistry.ts');
  const { read, closure } = createConsumerGraph({
    keys: [...domainOfKey.keys()],
    helpPrefixes: fs.existsSync(helpRegistry) ? parseHelpPrefixes(fs.readFileSync(helpRegistry, 'utf8')) : new Map(),
    // El registro de ayuda enumera todas las ayudas: cuenta la pantalla que usa cada HELP_KEYS.X.
    ignore: (file) => file.startsWith(helpDir + path.sep),
  });
  const keysByDomain = (files) => {
    const used = new Map();
    for (const file of files) {
      for (const key of read(file).keys) {
        const domain = domainOfKey.get(key);
        if (domain === CORE) continue;
        if (!used.has(domain)) used.set(domain, new Set());
        used.get(domain).add(key);
      }
    }
    return used;
  };

  const startup = closure(['main.tsx', 'App.tsx'].map((name) => path.join(srcDir, name)).filter((f) => fs.existsSync(f)));
  for (const file of startup) {
    for (const [domain, keys] of keysByDomain([file])) {
      fail('F-i18n-startup', file, `startup code uses deferred domain "${domain}": ${sample([...keys])}`);
    }
  }

  for (const file of sources) {
    if (!/[\\/]routes[\\/]/.test(file) || path.basename(file) === 'lazyPage.tsx') continue;
    const source = stripComments(fs.readFileSync(file, 'utf8'));
    const calls = [...source.matchAll(LAZY_PAGE_RE)];
    if (calls.length !== (source.match(/\blazy(?:Named|Default)Page\(/g) ?? []).length) {
      fail('F-i18n-route-domains', file, 'lazy page declaration not recognized');
    }
    for (const [, call] of calls) {
      const target = call.match(/\bimport\(\s*["'](\.[^"']+)["']/)?.[1];
      const list = call.match(/\[([^\]]*)\]\s*,?\s*$/)?.[1];
      const page = target && read(file).dynamicImports.find((f) =>
        f.replace(/\.tsx?$/, '') === path.resolve(path.dirname(file), target));
      if (!page || list === undefined) {
        fail('F-i18n-route-domains', file, `lazy page must declare a literal list of i18n domains: ${target ?? call.trim()}`);
        continue;
      }
      const declared = [...list.matchAll(/["'](\w+)["']/g)].map((m) => m[1]);
      const used = keysByDomain([...closure([page])].filter((f) => !startup.has(f)));
      for (const [domain, keys] of used) {
        if (!declared.includes(domain)) {
          fail('F-i18n-route-domains', file, `${target} must declare "${domain}": ${sample([...keys])}`);
        }
      }
      for (const domain of declared) {
        if (!used.has(domain)) fail('F-i18n-route-domains', file, `${target} declares unused domain "${domain}"`);
      }
    }
  }

  return result;
}

if (process.argv[1]?.endsWith('check-i18n-keys.mjs')) {
  const { printCheckResult } = await import('./shared/report-utils.mjs');
  process.exit(printCheckResult(runCheckI18nKeys()) ? 0 : 1);
}
