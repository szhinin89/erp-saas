import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve, sep } from 'node:path';
import { test } from 'node:test';
import { SELECTIVE_ENABLED, classifyFiles, createPlan, detectChanges, evaluateGate } from './ci_changes.mjs';

const sha = 'a'.repeat(40);
const options = { eventName: 'push', ref: 'refs/heads/development', sha, selectiveEnabled: true };
const plan = (files, extra = {}) => createPlan({ ...options, files, ...extra });
const outcomes = p => Object.fromEntries(Object.entries({ changes: true, architecture: true,
  backend: p.backend, frontend: p.frontend, security: true })
  .map(([job, required]) => [job, { result: required ? 'success' : 'skipped' }]));

test('stage 2 enables selection by default and preserves explicit full validation', () => {
  assert.equal(SELECTIVE_ENABLED, true);
  const p = createPlan({ files: ['STATUS.md'], eventName: 'push', sha });
  assert.equal(p.proposed, 'documentation');
  assert.equal(p.profile, 'documentation');
  assert.equal(p.backend || p.frontend, false);
  assert.equal(p.security, true);
  for (const extra of [{ selectiveEnabled: false }, { forceFull: true }]) {
    const full = createPlan({ files: ['STATUS.md'], eventName: 'push', sha, ...extra });
    assert.equal(full.profile, 'full');
    assert.equal(full.backend && full.frontend && full.security, true);
  }
});

for (const [name, files, profile] of [
  ['STATUS only', ['STATUS.md'], 'documentation'],
  ['document references', ['docs/architecture/enforcement.md', 'docs/testing/backend-tests.md'], 'documentation'],
  ['functional SSOT relocation', ['docs/architecture/items.md', 'docs/functional/items.md', 'docs/functional/README.md'], 'documentation'],
  ['frontend', ['frontend/src/modules/purchases/Invoice.tsx'], 'frontend'],
  ['backend', ['backend/src/ERP.Application/Modules/Sales/Invoice.cs'], 'backend'],
  ['mixed', ['frontend/src/main.tsx', 'backend/src/ERP.Domain/Invoice.cs', 'STATUS.md'], 'mixed'],
  ['identity', ['backend/src/ERP.Infrastructure/Identity/AccessTokenService.cs'], 'full'],
  ['frontend security', ['frontend/src/access/permissionUi.ts'], 'full'],
  ['session state', ['frontend/src/store/sessionStore.ts'], 'full'],
  ['migration', ['backend/src/ERP.Infrastructure/Migrations/Baseline.cs'], 'full'],
  ['workflow', ['.github/workflows/ci.yml'], 'full'],
  ['guardrail', ['tools/architecture/run-all.mjs'], 'full'],
  ['CI selector', ['tools/ci/ci_changes.mjs'], 'full'],
  ['infrastructure', ['infrastructure/docker/compose.base.yml'], 'full'],
  ['SDK', ['global.json'], 'full'],
  ['dependency', ['frontend/package-lock.json'], 'full'],
  ['unknown', ['new-subsystem/file.txt'], 'full'],
  ['executable docs', ['docs/progress-dashboard/index.html'], 'full'],
  ['dashboard data', ['docs/progress-dashboard/data/production.json'], 'full'],
  ['runtime help', ['frontend/src/help/content.md'], 'full'],
  ['agent policy', ['CLAUDE.md'], 'full'],
  ['empty diff', [], 'full'],
  ['case mismatch', ['status.md'], 'full'],
]) test(`classification: ${name}`, () => assert.equal(plan(files).profile, profile));

test('malformed paths never qualify for documentation', () => {
  for (const file of ['docs/ci/../file.md', '/STATUS.md', 'docs\\ci\\file.md', '', 'docs//ci/file.md']) {
    assert.deepEqual(classifyFiles([file]), ['full']);
  }
});

test('publication requires API impact and full validation on eligible events', () => {
  for (const event of [{ eventName: 'push', ref: 'refs/heads/main' },
    { eventName: 'push', ref: 'refs/heads/develop' },
    { eventName: 'pull_request', baseRef: 'main' }]) {
    for (const files of [['STATUS.md'], ['frontend/src/main.tsx'], ['.github/workflows/ci.yml']]) {
      assert.equal(plan(files, event).publish, false);
    }
    const p = plan(['backend/src/ERP.Domain/Invoice.cs'], event);
    assert.equal(p.publish, true);
    assert.equal(p.profile, 'full');
    assert.equal(evaluateGate(p, outcomes(p), sha).length, 0);
  }
  assert.equal(plan(['backend/src/ERP.Domain/Invoice.cs']).publish, false);
});

test('manual validation is full and publication is opt-in on main/develop only', () => {
  const manual = { eventName: 'workflow_dispatch', ref: 'refs/heads/main' };
  assert.equal(plan(['STATUS.md'], manual).profile, 'full');
  assert.equal(plan(['STATUS.md'], manual).publish, false);
  assert.equal(plan([], { ...manual, publishRequested: true }).publish, true);
  assert.equal(plan([], { ...manual, ref: 'refs/heads/feature', publishRequested: true }).publish, false);
});

test('release, merge queue, unknown events and uncertainty require full validation', () => {
  for (const extra of [{ ref: 'refs/heads/release/v1' }, { baseRef: 'release/v1' },
    { eventName: 'merge_group' }, { eventName: 'unknown' }, { uncertain: true }, { forceFull: true }]) {
    assert.equal(plan(['STATUS.md'], extra).profile, 'full');
  }
});

test('gate accepts only the exact planned outcomes for every profile', () => {
  for (const files of [['STATUS.md'], ['frontend/src/main.tsx'], ['backend/src/ERP.Domain/Invoice.cs'],
    ['frontend/src/main.tsx', 'backend/src/ERP.Domain/Invoice.cs'], ['global.json']]) {
    const p = plan(files);
    assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
    for (const [job, outcome] of Object.entries(outcomes(p))) {
      for (const result of ['failure', 'cancelled', 'skipped', 'success', undefined]) {
        if (result === outcome.result) continue;
        const needs = outcomes(p);
        needs[job] = { result };
        assert.ok(evaluateGate(p, needs, sha).length, `${p.profile}/${job}/${result}`);
      }
    }
  }
});

test('gate rejects missing, corrupt, downgraded, foreign-SHA and forged plans', () => {
  const p = plan(['STATUS.md']);
  for (const bad of [null, {}, { ...p, version: 2 }, { ...p, sha: 'b'.repeat(40) },
    { ...p, backend: undefined }, { ...p, publish: true }, { ...p, security: false },
    { ...p, selectiveEnabled: false }, { ...p, files: [null] },
    { ...p, files: ['global.json'] }, { ...p, ref: 'refs/heads/release/v1' }]) {
    assert.ok(evaluateGate(bad, outcomes(p), sha).length);
  }
});

function fixture(t) {
  const cwd = mkdtempSync(join(tmpdir(), 'erp-ci-changes-'));
  const git = (args, input) => execFileSync('git', args, { cwd, input, encoding: 'utf8',
    stdio: ['pipe', 'pipe', 'pipe'] }).trim();
  git(['init', '--initial-branch=main']);
  let previous;
  // Synthetic history only in a disposable repo. Never stages/commits the workspace.
  const commit = (files, { parent, merge } = {}) => {
    let stream = 'commit refs/heads/main\ncommitter CI fixture <ci@example.invalid> 1700000000 +0000\ndata 7\nfixture\n';
    if (parent || previous) stream += `from ${parent || previous}\n`;
    if (merge) stream += `merge ${merge}\n`;
    for (const [file, content] of Object.entries(files)) {
      stream += content === null ? `D ${JSON.stringify(file)}\n`
        : `M 100644 inline ${JSON.stringify(file)}\ndata ${Buffer.byteLength(content)}\n${content}\n`;
    }
    git(['fast-import', '--quiet', '--force'], `${stream}\ndone\n`);
    previous = git(['rev-parse', 'HEAD']);
    return previous;
  };
  t.after(() => {
    const target = resolve(cwd);
    assert.ok(target.startsWith(resolve(tmpdir()) + sep) && target.split(sep).at(-1).startsWith('erp-ci-changes-'));
    rmSync(target, { recursive: true, force: true });
  });
  return { cwd, git, commit };
}

test('real Git: push includes all commits, deletes and both rename paths with spaces/newlines', t => {
  const { cwd, commit } = fixture(t);
  const before = commit({ 'old name.md': 'old', 'removed.md': 'remove', 'STATUS.md': 'initial' });
  commit({ 'frontend/src/some file.ts': 'code', 'removed.md': null });
  const head = commit({ 'old name.md': null, 'backend/src/new name.cs': 'old',
    'STATUS.md': 'final', 'frontend/src/line\nbreak.ts': 'code' });
  const result = detectChanges({ cwd, eventName: 'push', event: { before }, sha: head });
  assert.equal(result.uncertain, false);
  assert.deepEqual(new Set(result.files), new Set(['old name.md', 'removed.md', 'STATUS.md',
    'frontend/src/some file.ts', 'backend/src/new name.cs', 'frontend/src/line\nbreak.ts']));
});

test('real Git: PR uses fixed merge base and validates the synthetic merge SHA', t => {
  const { cwd, commit } = fixture(t);
  const ancestor = commit({ 'STATUS.md': 'initial' });
  const head = commit({ 'frontend/src/main.tsx': 'feature' });
  const base = commit({ 'backend/src/base.cs': 'base-only' }, { parent: ancestor });
  const merge = commit({ 'frontend/src/main.tsx': 'feature' }, { parent: base, merge: head });
  const result = detectChanges({ cwd, eventName: 'pull_request', sha: merge,
    event: { pull_request: { base: { sha: base }, head: { sha: head } } } });
  assert.equal(result.diffBase, ancestor);
  assert.deepEqual(result.files, ['frontend/src/main.tsx']);
});

test('real Git: merge and squash pushes include the resulting tree changes', t => {
  const { cwd, commit } = fixture(t);
  const before = commit({ 'STATUS.md': 'initial' });
  const feature = commit({ 'backend/src/Invoice.cs': 'feature' });
  const base = commit({ 'STATUS.md': 'base' }, { parent: before });
  const merge = commit({ 'backend/src/Invoice.cs': 'feature' }, { parent: base, merge: feature });
  assert.deepEqual(detectChanges({ cwd, eventName: 'push', sha: merge,
    event: { before: base } }).files, ['backend/src/Invoice.cs']);
  const squash = commit({ 'backend/src/Invoice.cs': 'feature' }, { parent: base });
  assert.deepEqual(detectChanges({ cwd, eventName: 'push', sha: squash,
    event: { before: base } }).files, ['backend/src/Invoice.cs']);
});

test('real Git: missing/shallow history, new branches, invalid SHA and checkout mismatch fail closed', t => {
  const { cwd, commit } = fixture(t);
  const initial = commit({ 'STATUS.md': 'initial' });
  const head = commit({ 'STATUS.md': 'changed' });
  // A shallow boundary makes merge-base unable to walk to the event base.
  writeFileSync(join(cwd, '.git', 'shallow'), `${head}\n`);
  const pr = detectChanges({ cwd, eventName: 'pull_request', sha: head,
    event: { pull_request: { base: { sha: initial }, head: { sha: head } } } });
  assert.equal(pr.uncertain, true);
  for (const before of ['b'.repeat(40), '0'.repeat(40), '--help', undefined]) {
    const detected = detectChanges({ cwd, eventName: 'push', sha: head, event: { before } });
    assert.equal(detected.uncertain, true);
    assert.equal(createPlan({ ...options, ...detected }).profile, 'full');
  }
  assert.equal(detectChanges({ cwd, eventName: 'push', sha: initial, event: { before: head } }).uncertain, true);
});

test('CLI selects documentation, ignores activation overrides and enforces the Actions gate', t => {
  const { cwd, commit } = fixture(t);
  const before = commit({ 'STATUS.md': 'initial\n' });
  const head = commit({ 'STATUS.md': 'changed\n' });
  const eventPath = join(cwd, 'event.json');
  const output = join(cwd, 'output.txt');
  writeFileSync(eventPath, JSON.stringify({ before, inputs: { selective_enabled: 'false' } }));
  const script = resolve('tools/ci/ci_changes.mjs');
  const env = { ...process.env, GITHUB_EVENT_PATH: eventPath, GITHUB_EVENT_NAME: 'push',
    GITHUB_SHA: head, GITHUB_REF: 'refs/heads/main', GITHUB_OUTPUT: output,
    CI_SELECTIVE_ENABLED: 'false',
    GITHUB_STEP_SUMMARY: join(cwd, 'summary.md') };
  const p = JSON.parse(execFileSync(process.execPath, [script], { cwd, env, encoding: 'utf8' }));
  assert.equal(p.profile, 'documentation');
  assert.equal(p.proposed, 'documentation');
  assert.equal(p.publish, false);
  assert.match(readFileSync(output, 'utf8'), /backend=false/);
  assert.match(readFileSync(output, 'utf8'), /frontend=false/);
  assert.match(readFileSync(output, 'utf8'), /architecture_profile=documentation/);
  const gateEnv = { ...env, CI_PLAN: JSON.stringify(p), CI_NEEDS: JSON.stringify(outcomes(p)) };
  execFileSync(process.execPath, [script, '--gate'], { cwd, env: gateEnv });
  assert.throws(() => execFileSync(process.execPath, [script, '--gate'], { cwd,
    env: { ...gateEnv, CI_NEEDS: '{}' }, stdio: 'pipe' }));
  assert.throws(() => execFileSync(process.execPath, [script, '--gate'], { cwd,
    env: { ...gateEnv, CI_PLAN: JSON.stringify({ ...p, selectiveEnabled: false }) }, stdio: 'pipe' }));
  writeFileSync(eventPath, JSON.stringify({ inputs: { publish_api: 'false' } }));
  const manual = JSON.parse(execFileSync(process.execPath, [script], { cwd,
    env: { ...env, GITHUB_EVENT_NAME: 'workflow_dispatch' }, encoding: 'utf8' }));
  assert.equal(manual.profile, 'full');
  assert.equal(manual.publish, false);
});

test('active CLI: push/PR selection matrix, gate outcomes and publication eligibility', t => {
  const { cwd, commit } = fixture(t);
  let before = commit({ 'STATUS.md': 'initial\n' });
  const script = resolve('tools/ci/ci_changes.mjs');
  const eventPath = join(cwd, 'event.json');
  const cases = [
    [['STATUS.md'], 'documentation', false],
    [['docs/testing/backend-tests.md'], 'documentation', false],
    [['frontend/src/main.tsx'], 'frontend', false],
    [['backend/src/ERP.Domain/Invoice.cs'], 'full', true],
    [['frontend/src/main.tsx', 'backend/src/ERP.Domain/Invoice.cs'], 'full', true],
    [['frontend/src/access/permissionUi.ts'], 'full', false],
    [['backend/src/ERP.Infrastructure/Identity/AccessTokenService.cs'], 'full', true],
    [['.github/workflows/ci.yml'], 'full', false],
    [['infrastructure/docker/compose.base.yml'], 'full', true],
    [['new-subsystem/file.txt'], 'full', true],
  ];
  let sequence = 0;
  for (const eventName of ['push', 'pull_request']) {
    for (const [files, profile, publish] of cases) {
      const head = commit(Object.fromEntries(files.map(file => [file, `${++sequence}\n`])));
      writeFileSync(eventPath, JSON.stringify(eventName === 'push' ? { before }
        : { pull_request: { base: { sha: before }, head: { sha: head } } }));
      const env = { ...process.env, GITHUB_EVENT_PATH: eventPath, GITHUB_EVENT_NAME: eventName,
        GITHUB_SHA: head, GITHUB_REF: eventName === 'push' ? 'refs/heads/main' : 'refs/pull/1/merge',
        GITHUB_BASE_REF: eventName === 'push' ? '' : 'main',
        GITHUB_OUTPUT: join(cwd, 'output.txt'), GITHUB_STEP_SUMMARY: join(cwd, 'summary.md') };
      const p = JSON.parse(execFileSync(process.execPath, [script], { cwd, env, encoding: 'utf8' }));
      assert.equal(p.profile, profile, `${eventName}: ${files}`);
      assert.equal(p.publish, publish, `${eventName}: ${files}`);
      assert.deepEqual(new Set(p.files), new Set(files));
      execFileSync(process.execPath, [script, '--gate'], { cwd,
        env: { ...env, CI_PLAN: JSON.stringify(p), CI_NEEDS: JSON.stringify(outcomes(p)) } });
      before = head;
    }
  }
});

test('valid admitted documentation never automatically publishes on any eligible event', () => {
  const docs = ['STATUS.md', 'README.md', 'FEATURES.md', 'CONTEXT.md', 'CONTRIBUTING.md',
    'ARCHITECTURE_GATES.md', 'ERP_CORE_FREEZE.md', 'docs/security/security.md',
    'docs/functional/accounting.md', 'docs/functional/README.md',
    'docs/decisions/ADR-example.md', 'docs/agent/note.md', 'docs/QA/check.md',
    'docs/evidence/check.md', 'docs/testing/backend-tests.md'];
  for (const event of [{ eventName: 'push', ref: 'refs/heads/main' },
    { eventName: 'push', ref: 'refs/heads/develop' },
    { eventName: 'pull_request', ref: 'refs/pull/1/merge', baseRef: 'main' }]) {
    for (const files of [...docs.map(file => [file]), docs]) {
      const p = createPlan({ ...options, ...event, files });
      assert.equal(p.profile, 'documentation');
      assert.equal(p.publish, false);
      assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
    }
  }
});

// CI-SELECTIVE-OPTIMIZATION-02 — documentation inventory; nominal security matches and ratchet stay full.
const CI_1301 = ['ERP_CORE_FREEZE.md', 'STATUS.md', 'docs/agent/WORK_QUEUE.md',
  'docs/architecture/architecture.md', 'docs/decisions/ADR-ERP-001-core-independence.md',
  'docs/decisions/ADR-ERP-002-platform-separation.md', 'docs/decisions/README.md',
  'docs/platform/README.md', 'docs/platform/erp-platform-integration-architecture-01.md',
  'docs/platform/platform-v1-approved-decisions.md'];
const NEW_DOCS = ['docs/architecture/system-overview.md', 'docs/database/database.md', 'docs/development/development.md',
  'docs/frontend/architecture-baseline.md', 'docs/testing/frontend-qa-checklist.md', 'docs/security/identity.md',
  'docs/ROADMAP.md', 'docs/frontend/layout-conventions.md', 'docs/future-platform/CLEAN_TARGET_MODEL.md',
  'docs/archive/audits/audit-legacy-sweep.md', 'docs/accounting/sales-collection-account-routing.md',
  'docs/integration/communications.md', 'docs/deployment/README.md',
  'docs/design-system/rules.md', 'docs/diagrams/README.md', 'docs/integration/event-catalog/core-events.md',
  'docs/frontend/design-system-rules.md', 'docs/masterdata/BP-MIGRATION-ROADMAP.md',
  'docs/navigation/menu-map.md', 'docs/observability/metrics.md', 'docs/operations/go-live-checklist.md',
  'docs/security/auth/refresh-rotation.md', 'docs/sri/electronic-compliance-architecture.md',
  'docs/user-guide/user-manual.md', 'docs/ProgressDashboard/DASHBOARD_HEALTH.md',
  'docs/ProgressDashboard/specs/DashboardModel.md', 'RELEASES/README.md',
  'docs/evidence/p0-clean-install-20261031/database.txt', 'docs/evidence/run/output.log',
  'docs/evidence/kardex-ux-01/capture.png'];
const BACKEND = 'backend/src/ERP.Domain/Invoice.cs';
const FRONTEND = 'frontend/src/modules/purchases/Invoice.tsx';
const eligible = [{ eventName: 'push', ref: 'refs/heads/main' }, { eventName: 'push', ref: 'refs/heads/develop' },
  { eventName: 'pull_request', ref: 'refs/pull/1/merge', baseRef: 'main' },
  { eventName: 'pull_request', ref: 'refs/pull/2/merge', baseRef: 'development' }];
const docOnly = p => ({ profile: p.profile, backend: p.backend, frontend: p.frontend,
  security: p.security, publish: p.publish, architectureProfile: p.architectureProfile });
const DOC_RESULT = { profile: 'documentation', backend: false, frontend: false, security: true,
  publish: false, architectureProfile: 'documentation' };

test('CI #1301: the ten documentation paths select the documentation profile on every event', () => {
  assert.equal(CI_1301.length, 10);
  for (const event of [{}, ...eligible]) {
    const p = plan(CI_1301, event);
    assert.deepEqual(docOnly(p), DOC_RESULT, JSON.stringify(event));
    assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
  }
});

test('every newly admitted documentation path is documentation alone and combined across folders', () => {
  for (const file of NEW_DOCS) assert.deepEqual(classifyFiles([file]), ['documentation'], file);
  for (const event of eligible) assert.deepEqual(docOnly(plan([...NEW_DOCS, ...CI_1301], event)), DOC_RESULT);
});

test('agent instructions, executable data and unlisted docs keep full validation', () => {
  for (const file of ['AGENTS.md', 'CLAUDE.md', 'backend/CLAUDE.md', 'frontend/CLAUDE.md',
    '.github/INSTRUCCIONES-COPILOT.md', '.github/pull_request_template.md', '.cursor/rules/erp-unified-rules.mdc',
    'docs/architecture-rules.md', 'docs/prompts/refactor-3tabs-simple.md',
    'docs/future-platform/api-usage-graph.json', 'docs/progress-dashboard/index.html',
    'docs/progress-dashboard/data/roadmap.json', 'docs/progress-dashboard/templates/dashboard-curated.html',
    'docs/evidence/run/results.trx', 'docs/evidence/run/data.json', 'docs/evidence/run/page.html',
    'docs/future-platform/script.mjs', 'docs/future-platform/README.MD', 'docs/new-folder/NOTES.md',
    'docs/FICHA TECNICA COMPROBANTES ELECTRONICOS ESQUEMA OFFLINE Versio232.pdf', 'docs/UNLISTED.md',
    'RELEASES/v1/artifact.zip', 'backend/README.md', 'frontend/src/help/content.md', 'tools/README.md']) {
    assert.deepEqual(classifyFiles([file]), ['full'], file);
  }
});

test('documentation combined with code, sensitive or unknown paths never stays documentation', () => {
  for (const [extra, profile] of [[[BACKEND], 'backend'], [[FRONTEND], 'frontend'],
    [[BACKEND, FRONTEND], 'mixed'], [['backend/src/ERP.Infrastructure/Identity/TokenService.cs'], 'full'],
    [['frontend/src/access/permissionUi.ts'], 'full'], [['scripts/dev-launcher.ps1'], 'full'],
    [['new-subsystem/file.txt'], 'full'], [['docs/future-platform/api-usage-graph.json'], 'full'],
    [['tools/ci/ci_changes.mjs'], 'full'], [['.github/workflows/ci.yml'], 'full']]) {
    const p = plan([...CI_1301, ...extra]);
    assert.equal(p.profile, profile, extra.join());
    assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
  }
  for (const event of eligible.slice(0, 3)) {
    const p = plan([...CI_1301, BACKEND], event);
    assert.equal(p.publish, true);
    assert.equal(p.profile, 'full');
  }
});

test('nominal security matches stay full: no path exception without a verifiable isolation guarantee', () => {
  // Reviewed in CI-SELECTIVE-OPTIMIZATION-02 and kept full: reportScope.tsx reads sessionStore and no
  // existing architecture rule prevents utils/ from importing auth, session or API code.
  for (const file of ['frontend/src/modules/accounting/pages/reports/reportScope.tsx',
    'frontend/src/modules/expenses/utils/expenseSupplierScopeModel.ts',
    'frontend/src/modules/expenses/utils/expenseSupplierScopeModel.test.ts',
    'frontend/src/modules/expenses/hooks/useExpenseSupplierScope.ts',
    'frontend/src/hooks/useCompanyScopedAsync.ts', 'backend/src/ERP.Application/Behaviors/CompanyScopeBehavior.cs']) {
    assert.deepEqual(classifyFiles([file]), ['full'], file);
    for (const event of eligible) assert.equal(plan([...CI_1301, file], event).profile, 'full', file);
  }
});

const GF = 'tools/architecture/architecture-grandfather.json';
const ratchet = entries => JSON.stringify({ tsxMaxLines500: entries.map(([file, maxLines]) =>
  ({ file, maxLines, baselineCommit: 'c', adr: 'a' })), frontendIndexChunkMaxKb: 650 }, null, 2);

test('architecture grandfather: any change, including a pure reduction, keeps full validation', t => {
  for (const event of [{}, ...eligible]) {
    const p = plan([GF], event);
    assert.equal(p.profile, 'full');
    assert.equal(p.architectureProfile, 'full');
    assert.equal(p.backend && p.frontend && p.security, true);
  }
  assert.equal(plan([GF, FRONTEND]).profile, 'full');
  const { cwd, commit } = fixture(t);
  const before = commit({ [GF]: ratchet([['a.tsx', 600], ['b.tsx', 700]]) });
  for (const content of [ratchet([['b.tsx', 700]]), ratchet([['b.tsx', 900], ['c.tsx', 800]])]) {
    const head = commit({ [GF]: content });
    const p = createPlan({ ...options, ...detectChanges({ cwd, eventName: 'push', sha: head, event: { before } }) });
    assert.equal(p.profile, 'full');
    assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
  }
});

test('gate rejects internally coherent plans that downgrade the grandfather by a declared reduction', () => {
  const genuine = plan([FRONTEND]);
  for (const forged of [
    // Every derived field consistent with a frontend profile; only the classification is false.
    { ...plan([GF]), profile: 'frontend', proposed: 'frontend', kinds: ['frontend'], backend: false,
      frontend: true, architectureProfile: 'full', verifiedReductions: [GF] },
    // A widening of exceptions declared as a reduction.
    { ...genuine, files: [GF], verifiedReductions: [GF], reductionEvidence: { before: '[]', after: '[{"file":"x"}]' } },
  ]) {
    const errors = evaluateGate(forged, outcomes(forged), sha);
    assert.ok(errors.includes('Invalid plan field: profile'), JSON.stringify(errors));
  }
});

test('real Git: documentation renames and deletions across admitted folders stay documentation', t => {
  const { cwd, commit } = fixture(t);
  const before = commit({ 'docs/future-platform/OLD.md': 'same content\n', 'docs/archive/gone.md': 'x\n' });
  const head = commit({ 'docs/future-platform/OLD.md': null, 'docs/archive/OLD.md': 'same content\n',
    'docs/archive/gone.md': null, 'docs/evidence/run/summary.txt': 'ok\n' });
  const detected = detectChanges({ cwd, eventName: 'push', sha: head, event: { before } });
  assert.deepEqual(new Set(detected.files), new Set(['docs/future-platform/OLD.md', 'docs/archive/OLD.md',
    'docs/archive/gone.md', 'docs/evidence/run/summary.txt']));
  assert.equal(createPlan({ ...options, ...detected, ref: 'refs/heads/main' }).profile, 'documentation');
  const moved = commit({ 'docs/archive/OLD.md': null, 'docs/new-folder/OLD.md': 'same content\n' });
  assert.equal(createPlan({ ...options, ...detectChanges({ cwd, eventName: 'push', sha: moved,
    event: { before: head } }) }).profile, 'full');
});

// DOC-03R.2: all destination families and the complete authorized rename set stay documentation.
test('technical documentation relocation retains CI classification without publication', () => {
  const moves = {
      "docs/architecture/frontend.md": "docs/frontend/frontend.md",
      "docs/architecture/form-validation.md": "docs/frontend/form-validation.md",
      "docs/architecture/modal-standard.md": "docs/frontend/modal-standard.md",
      "docs/architecture/visual-messages.md": "docs/frontend/visual-messages.md",
      "docs/FRONTEND_ARCHITECTURE_BASELINE.md": "docs/frontend/architecture-baseline.md",
      "docs/frontend-layout-conventions.md": "docs/frontend/layout-conventions.md",
      "docs/frontend/DESIGN_SYSTEM_RULES.md": "docs/frontend/design-system-rules.md",
      "docs/frontend/ELECTRONIC_ENVIRONMENT_BANNER.md": "docs/frontend/electronic-environment-banner.md",
      "docs/architecture/security.md": "docs/security/security.md",
      "docs/IDENTITY.md": "docs/security/identity.md",
      "docs/architecture/audit-infrastructure.md": "docs/security/audit-infrastructure.md",
      "docs/DATABASE.md": "docs/database/database.md",
      "docs/architecture/contracts.md": "docs/integration/contracts.md",
      "docs/architecture/events.md": "docs/integration/events.md",
      "docs/architecture/error-handling.md": "docs/integration/error-handling.md",
      "docs/communications/COMMUNICATIONS-ARCHITECTURE.md": "docs/integration/communications.md",
      "docs/event-catalog/README.md": "docs/integration/event-catalog/README.md",
      "docs/event-catalog/core-events.md": "docs/integration/event-catalog/core-events.md"
  };
  const destinations = [...Object.values(moves), 'docs/frontend/README.md',
    'docs/database/README.md', 'docs/integration/README.md', 'docs/security/README.md'];
  for (const file of destinations) assert.deepEqual(classifyFiles([file]), ['documentation'], file);
  for (const event of eligible) {
    for (const files of [destinations, [...Object.keys(moves), ...destinations]]) {
      assert.deepEqual(docOnly(createPlan({ ...event, sha: sha, files })), DOC_RESULT);
    }
  }
  for (const file of ['docs/database/unknown.json', 'docs/integration/unknown.json']) {
    assert.deepEqual(classifyFiles([file]), ['full'], file);
  }
});

// DOC-03R.3: recognized families preserve the documentation plan for both sides of moves.
test('specifications and platform relocation preserves CI profiles and graph classification', () => {
  const moves = {
      "docs/decisions/CUSTOMER-ADVANCES-V1-DESIGN-01.md": "docs/specifications/customer-advances-v1-design-01.md",
      "docs/decisions/DOCUMENT-SEQUENCES-DESIGN-02.md": "docs/specifications/document-sequences-design-02.md",
      "docs/decisions/EMPLOYEES-V1-CONTRACT-SPEC-01.md": "docs/specifications/employees-v1-contract-spec-01.md",
      "docs/decisions/EXPENSE-SUPPLIER-SUBCATEGORIES-DESIGN-01.md": "docs/specifications/expense-supplier-subcategories-design-01.md",
      "docs/decisions/PEDIDOS-VENTA-V1-FUNCTIONAL-SPEC-01.md": "docs/specifications/sales-orders-v1-functional-spec-01.md",
      "docs/decisions/RETENTIONS-MODULE-DESIGN-01.md": "docs/specifications/retentions-module-design-01.md",
      "docs/decisions/RETENTIONS-SRI-AUTHORIZATION-WIRING-DESIGN-04B.md": "docs/specifications/retentions-sri-authorization-wiring-design-04b.md",
      "docs/decisions/SPA-V1.1-CONTRACT-SPEC-01.md": "docs/specifications/spa-v1.1-contract-spec-01.md",
      "docs/decisions/SPA-V1.1-APPROVED-DECISIONS-01.md": "docs/specifications/spa-v1.1-approved-decisions-01.md",
      "docs/decisions/SPA-V1.1-IMPLEMENTATION-PLAN-01.md": "docs/specifications/spa-v1.1-implementation-plan-01.md",
      "docs/future-platform/README.md": "docs/platform/README.md",
      "docs/future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md": "docs/platform/erp-platform-integration-architecture-01.md",
      "docs/future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md": "docs/platform/platform-v1-approved-decisions.md"
  };
  const destinations = [...Object.values(moves), 'docs/specifications/README.md'];
  for (const file of destinations) assert.deepEqual(classifyFiles([file]), ['documentation'], file);
  for (const event of eligible) {
    for (const files of [destinations, [...Object.keys(moves), ...destinations]]) {
      const p = createPlan({ ...options, ...event, files });
      assert.deepEqual(docOnly(p), DOC_RESULT);
      assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
    }
  }
  for (const file of ['docs/specifications/data.json', 'docs/platform/data.json',
    'docs/future-platform/api-usage-graph.json']) {
    assert.deepEqual(classifyFiles([file]), ['full'], file);
  }
});

// DOC-03R.4: documentation relocation must retain CI plans without changing publication rules.
test('development testing evidence and archive relocation preserves CI classification', () => {
  const moves = {
      "docs/DEVELOPMENT.md": "docs/development/development.md",
      "docs/FRONTEND_QA_CHECKLIST.md": "docs/testing/frontend-qa-checklist.md",
      "docs/ci/BACKEND_TESTS.md": "docs/testing/backend-tests.md",
      "docs/QA/PURCHASES-EXPENSES-PAYABLES-CLOSEOUT.md": "docs/evidence/closeouts/purchases-expenses-payables-closeout.md",
      "docs/QA/RECEIVABLES-COLLECTIONS-CLOSEOUT.md": "docs/evidence/closeouts/receivables-collections-closeout.md",
      "docs/QA/TESTCONTAINERS-FULL-REGRESSION-STABILITY.md": "docs/evidence/testing/testcontainers-full-regression-stability.md",
      "docs/QA/TREASURY-CASH-ARCHITECTURE-I18N-AUDIT-04A.md": "docs/evidence/audits/treasury-cash-architecture-i18n-audit-04a.md",
      "docs/design-system/DS_MASSIVE_CLEANUP_PLAN.md": "docs/archive/plans/ds-massive-cleanup-plan.md",
      "docs/design-system/DS_AUDIT_access.md": "docs/evidence/design-system/ds-audit-access.md",
      "docs/design-system/DS_AUDIT_admin.md": "docs/evidence/design-system/ds-audit-admin.md",
      "docs/design-system/DS_AUDIT_auth.md": "docs/evidence/design-system/ds-audit-auth.md",
      "docs/design-system/DS_AUDIT_cashRegisters.md": "docs/evidence/design-system/ds-audit-cash-registers.md",
      "docs/design-system/DS_AUDIT_company-management.md": "docs/evidence/design-system/ds-audit-company-management.md",
      "docs/design-system/DS_AUDIT_dashboard.md": "docs/evidence/design-system/ds-audit-dashboard.md",
      "docs/design-system/DS_AUDIT_electronicDocuments.md": "docs/evidence/design-system/ds-audit-electronic-documents.md",
      "docs/design-system/DS_AUDIT_inventory.md": "docs/evidence/design-system/ds-audit-inventory.md",
      "docs/design-system/DS_AUDIT_items.md": "docs/evidence/design-system/ds-audit-items.md",
      "docs/design-system/DS_AUDIT_logistica.md": "docs/evidence/design-system/ds-audit-logistica.md",
      "docs/design-system/DS_AUDIT_masterData.md": "docs/evidence/design-system/ds-audit-master-data.md",
      "docs/design-system/DS_AUDIT_REPORT.md": "docs/evidence/design-system/ds-audit-report.md",
      "docs/design-system/DS_AUDIT_settings.md": "docs/evidence/design-system/ds-audit-settings.md",
      "docs/archive/RELEASE-ARCHITECTURE-v1.0.md": "docs/archive/architecture/release-architecture-v1.0.md",
      "docs/archive/RELEASE-FRONTEND-GOVERNANCE-v1.0.md": "docs/archive/frontend/release-frontend-governance-v1.0.md",
      "docs/archive/FRONTEND_MAINTAINABILITY.md": "docs/archive/frontend/frontend-maintainability.md",
      "docs/archive/ADR-008-saas-commercial-model.md": "docs/archive/platform/ADR-008-saas-commercial-model.md",
      "docs/archive/SAAS-COMMERCIAL.md": "docs/archive/platform/saas-commercial.md",
      "docs/archive/SUBSCRIBER-SCOPE-SEALED.md": "docs/archive/platform/subscriber-scope-sealed.md",
      "docs/archive/BUSINESSPARTNER-READINESS.md": "docs/archive/masterdata/business-partner-readiness.md",
      "docs/archive/BUSINESS_PARTNER_REWRITE_EXECUTION_PLAN.md": "docs/archive/masterdata/business-partner-rewrite-execution-plan.md",
      "docs/archive/LEGACY-DROP-READINESS.md": "docs/archive/audits/legacy-drop-readiness.md",
      "docs/archive/AUDIT-LEGACY-SWEEP.md": "docs/archive/audits/audit-legacy-sweep.md"
  };
  const destinations = [...Object.values(moves), 'docs/development/README.md', 'docs/testing/README.md'];
  for (const file of destinations) assert.deepEqual(classifyFiles([file]), ['documentation'], file);
  for (const event of eligible) {
    for (const files of [destinations, [...Object.keys(moves), ...destinations]]) {
      const p = createPlan({ ...options, ...event, files });
      assert.deepEqual(docOnly(p), DOC_RESULT);
      assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
    }
  }
  for (const file of ['docs/development/data.json', 'docs/testing/results.trx', 'docs/testing/script.mjs']) {
    assert.deepEqual(classifyFiles([file]), ['full'], file);
  }
});

// DOC-03R.5: preserve classification for current entries and both sides of final document moves.
test('final permanent documentation moves and general index retain safe CI plans', () => {
  const moves = {
      "docs/ARCHITECTURE.md": "docs/architecture/system-overview.md",
      "docs/design-system/DS_RULES.md": "docs/design-system/rules.md",
      "docs/accounting/SALES_COLLECTION_ACCOUNT_ROUTING.md": "docs/accounting/sales-collection-account-routing.md",
      "docs/navigation/MENU_MAP.md": "docs/navigation/menu-map.md",
      "docs/observability/METRICS.md": "docs/observability/metrics.md",
      "docs/operations/BACKUP_RESTORE.md": "docs/operations/backup-restore.md",
      "docs/operations/DAILY_RUNBOOK.md": "docs/operations/daily-runbook.md",
      "docs/operations/GO_LIVE_CHECKLIST.md": "docs/operations/go-live-checklist.md",
      "docs/sri/SRI-ELECTRONIC-COMPLIANCE-ARCHITECTURE.md": "docs/sri/electronic-compliance-architecture.md",
      "docs/user-guide/USER_MANUAL_SOURCE.md": "docs/user-guide/user-manual.md"
  };
  const files = [...Object.values(moves), 'docs/README.md', 'docs/design-system/README.md',
    'docs/navigation/README.md', 'docs/observability/README.md'];
  for (const file of files) assert.deepEqual(classifyFiles([file]), ['documentation'], file);
  for (const event of eligible) {
    for (const changed of [files, [...Object.keys(moves), ...files], Object.keys(moves)]) {
      const p = createPlan({ ...options, ...event, files: changed });
      assert.deepEqual(docOnly(p), DOC_RESULT);
      assert.deepEqual(evaluateGate(p, outcomes(p), sha), []);
    }
  }
  assert.deepEqual(classifyFiles(['docs/README.json']), ['full']);
});
