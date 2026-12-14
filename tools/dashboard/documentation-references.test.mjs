import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { relocateDocumentationReferences, projectRoot } from './analyze-functional-v1.mjs';

const moves = { 'docs/OLD.md': 'docs/architecture/current.md' };
const snapshot = () => ({
  global: { approved: 75, total: 75, pct: 100 },
  core: { approved: 43, total: 43, pct: 100 },
  modules: { Test: { approved: 1, total: 1, pct: 100 } },
  features: [{ id: 'Test-01', state: 'approved', scope: 'v1', implemented: true,
    acceptedAt: '2026-12-09', evidence: [{ path: 'docs/OLD.md',
      contains: 'original quotation: docs/OLD.md', section: 'Original heading', line: 17, found: true }] }],
  inputs: { 'docs/OLD.md': 'a'.repeat(64), 'STATUS.md': 'b'.repeat(64) },
});

test('reference relocation preserves every snapshot field except evidence paths and input keys', () => {
  const original = snapshot();
  const result = relocateDocumentationReferences(original, moves);
  const expected = snapshot();
  expected.features[0].evidence[0].path = moves['docs/OLD.md'];
  expected.inputs = { [moves['docs/OLD.md']]: 'a'.repeat(64), 'STATUS.md': 'b'.repeat(64) };
  assert.deepEqual(result, expected);
  assert.deepEqual(original, snapshot());
  assert.deepEqual(relocateDocumentationReferences(result, moves), result);
});

test('reference relocation rejects non-document paths, traversal and duplicate input destinations', () => {
  for (const invalid of [null, [], {}, { 'docs/OLD.md': 'https://example.com/new.md' },
    { 'docs/OLD.md': 'docs/../outside.md' }, { 'docs/OLD.md': 'docs/results.json' }]) {
    assert.throws(() => relocateDocumentationReferences(snapshot(), invalid), /Markdown/);
  }
  const duplicate = snapshot();
  duplicate.inputs['docs/architecture/current.md'] = 'a'.repeat(64);
  assert.throws(() => relocateDocumentationReferences(duplicate, moves), /Duplicate relocated input/);
});

function fixture(t, { missing = false, inconsistent = false } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'erp-dashboard-docs-'));
  t.after(() => fs.rmSync(root, { recursive: true, force: true }));
  for (const name of ['render-dashboard.ps1', 'compose-curated-dashboard.ps1', 'analyze-functional-v1.mjs']) {
    const target = path.join(root, 'tools/dashboard', name);
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.copyFileSync(path.join(projectRoot, 'tools/dashboard', name), target);
  }
  const output = path.join(root, 'docs/progress-dashboard/index.html');
  const data = path.join(root, 'docs/progress-dashboard/data/functional-v1.json');
  fs.mkdirSync(path.dirname(data), { recursive: true });
  const stored = snapshot();
  const embedded = structuredClone(stored);
  if (inconsistent) embedded.global.approved = 74;
  const html = '\uFEFF<header data-date="2026-12-09">75/75, 43/43</header>\r\n'
    + '<a href="../OLD.md#original-heading">Original link</a>\r\n'
    + 'var FUNCTIONAL_V1 = ' + JSON.stringify(embedded) + ';\r\n';
  fs.writeFileSync(output, html);
  fs.writeFileSync(data, JSON.stringify(stored, null, 2) + '\n');
  if (!missing) {
    fs.mkdirSync(path.join(root, 'docs/architecture'), { recursive: true });
    fs.writeFileSync(path.join(root, 'docs/architecture/current.md'), '# Original heading\n');
  }
  const map = path.join(root, 'moves.json');
  fs.writeFileSync(map, JSON.stringify(moves));
  const run = () => execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass',
    '-File', path.join(root, 'tools/dashboard/render-dashboard.ps1'),
    '-DocumentationReferenceMap', map], { encoding: 'utf8', stdio: 'pipe' });
  return { output, data, stored, html, run };
}

test('existing renderer updates references only, retaining HTML BOM, line endings and all metrics', t => {
  const f = fixture(t);
  f.run();
  const expected = f.html.replaceAll('"path":"docs/OLD.md"', '"path":"docs/architecture/current.md"')
    .replace('"docs/OLD.md":', '"docs/architecture/current.md":')
    .replace('../OLD.md#', '../architecture/current.md#');
  assert.equal(fs.readFileSync(f.output, 'utf8'), expected);
  assert.deepEqual(JSON.parse(fs.readFileSync(f.data, 'utf8')),
    relocateDocumentationReferences(f.stored, moves));
  f.run();
  assert.equal(fs.readFileSync(f.output, 'utf8'), expected);
});

for (const options of [{ missing: true }, { inconsistent: true }]) {
  test(`renderer fails before either output changes: ${JSON.stringify(options)}`, t => {
    const f = fixture(t, options);
    const html = fs.readFileSync(f.output);
    const data = fs.readFileSync(f.data);
    assert.throws(f.run);
    assert.deepEqual(fs.readFileSync(f.output), html);
    assert.deepEqual(fs.readFileSync(f.data), data);
  });
}
