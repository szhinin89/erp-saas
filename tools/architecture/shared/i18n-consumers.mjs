/**
 * Consumo estático de claves i18n por grafo de imports. Sin dependencias (el job de arquitectura no
 * instala node_modules): reconoce literales con forma de clave, no interpreta TypeScript.
 *
 * Cuenta como consumo un literal igual a una clave, un prefijo de clave (`"masterdata.customers"` o
 * la cabeza de `clave.${x}`) y una ayuda contextual (`HELP_KEYS.X` → `i18nPrefix` del registro).
 */
import fs from 'node:fs';
import path from 'node:path';
import { stripComments } from './rule-utils.mjs';

const IMPORT_RE = /(?:^|[;\n])\s*(?:import|export)\s+(?!type\b)(?:([\w*{}\s,$]+?)\s*from\s*)?["'](\.[^"']+)["']/g;
const DYNAMIC_IMPORT_RE = /\bimport\(\s*["'](\.[^"']+)["']\s*,?\s*\)/g;
const KEY_LITERAL_RE = /(["'`])([A-Za-z][\w-]*(?:\.[\w-]+)*\.?)(?:\1|\$\{)/g;

function isTypeOnly(clause) {
  const named = clause?.match(/^\s*\{([^}]*)\}\s*$/)?.[1].split(',').map((s) => s.trim()).filter(Boolean);
  return Boolean(named?.length) && named.every((s) => s.startsWith('type '));
}

function resolveImport(from, source) {
  const base = path.resolve(path.dirname(from), source);
  return [base, `${base}.ts`, `${base}.tsx`, path.join(base, 'index.ts'), path.join(base, 'index.tsx')]
    .find((file) => fs.existsSync(file) && fs.statSync(file).isFile());
}

/** `HELP_KEYS.X` → prefijo i18n, leído de helpRegistry.ts. */
export function parseHelpPrefixes(registrySource) {
  return new Map([...registrySource.matchAll(/\[HELP_KEYS\.(\w+)\]:\s*\{\s*i18nPrefix:\s*["']([^"']+)["']/g)]
    .map((m) => [m[1], m[2]]));
}

export function createConsumerGraph({ keys, helpPrefixes = new Map(), ignore = () => false }) {
  const known = new Set(keys);
  const cache = new Map();

  function read(file) {
    let node = cache.get(file);
    if (node) return node;
    node = { imports: [], dynamicImports: [], keys: new Set() };
    cache.set(file, node);
    if (!/\.tsx?$/.test(file)) return node;
    const source = stripComments(fs.readFileSync(file, 'utf8'));
    for (const m of source.matchAll(IMPORT_RE)) {
      const target = !isTypeOnly(m[1]) && resolveImport(file, m[2]);
      if (target) node.imports.push(target);
    }
    for (const m of source.matchAll(DYNAMIC_IMPORT_RE)) {
      const target = resolveImport(file, m[1]);
      if (target) node.dynamicImports.push(target);
    }
    if (ignore(file)) return node;
    const addPrefix = (prefix) => {
      for (const key of keys) if (key.startsWith(prefix)) node.keys.add(key);
    };
    for (const m of source.matchAll(KEY_LITERAL_RE)) {
      const literal = m[2];
      if (known.has(literal)) node.keys.add(literal);
      else if (m[0].endsWith('${')) { if (literal.includes('.')) addPrefix(literal); }
      else if (literal.includes('.')) addPrefix(literal.endsWith('.') ? literal : `${literal}.`);
    }
    for (const m of source.matchAll(/\bHELP_KEYS\.(\w+)/g)) {
      if (helpPrefixes.has(m[1])) addPrefix(`${helpPrefixes.get(m[1])}.`);
    }
    return node;
  }

  /** Archivos que se cargan junto con `entries` (imports estáticos transitivos). */
  function closure(entries) {
    const seen = new Set();
    const stack = [...entries];
    while (stack.length) {
      const file = stack.pop();
      if (seen.has(file)) continue;
      seen.add(file);
      stack.push(...read(file).imports);
    }
    return seen;
  }

  return { read, closure };
}
