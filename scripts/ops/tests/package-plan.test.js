'use strict';
// package-plan.js (Cloud pre-validation of concurrent Local packages) and the retired/active handling of multi-agent.js.
const test = require('node:test'); const assert = require('node:assert/strict');
const cp = require('node:child_process'); const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path');
const LW = path.resolve(__dirname, '..', 'local-worker');
const PLAN = path.join(LW, 'package-plan.js'); const CORE = path.join(LW, 'multi-agent.js');
const { plan, loadTable } = require(PLAN);
const PS1 = fs.readFileSync(path.join(LW, 'Setup-HasmWorker.ps1'), 'utf8');
const TABLE = loadTable(path.join(LW, 'packages.json'));
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-plan-'));
const run = (args) => cp.spawnSync('node', [PLAN, ...args], { encoding: 'utf8' });
const P = (name, allowed, status = 'active', x = {}) => ({ name, status, allowed, ...x });

test('M8..M11 of the real table are pairwise disjoint (glob-vs-glob) and exit 0', () => {
  const r = plan(TABLE, ['LW-M8', 'LW-M9', 'LW-M10', 'LW-M11'], null);
  assert.equal(r.pairs.length, 6); assert.ok(r.pairs.every((p) => p.conflicts.length === 0), JSON.stringify(r.pairs.filter((p) => p.conflicts.length)));
  assert.deepEqual(r.cloud, []);
  // the consolidated LW-M12 is the union of the four: it is reported as an active package that must be stopped first
  assert.equal(r.ok, false); assert.ok(r.outside.every((o) => o.running === 'LW-M12'));
  const without = TABLE.map((p) => (p.name === 'LW-M12' ? { ...p, status: 'retired' } : p));
  assert.equal(plan(without, ['LW-M8', 'LW-M9', 'LW-M10', 'LW-M11'], null).ok, true);
});
test('the table covers exactly the union: M12 equals M8+M9+M10+M11 plus its own evidence folder', () => {
  const by = Object.fromEntries(TABLE.map((p) => [p.name, p.allowed]));
  const un = ['LW-M8', 'LW-M9', 'LW-M10', 'LW-M11'].flatMap((n) => by[n].filter((g) => !g.startsWith('docs/evidence/')));
  assert.deepEqual([...by['LW-M12'].filter((g) => !g.startsWith('docs/evidence/'))].sort(), [...un].sort());
});
test('retired packages are excluded; overlapping active packages fail (wildcard cover, new-name prefix overlap)', () => {
  const t = [P('A', ['src/a/*']), P('B', ['src/a/x*.cs']), P('R', ['src/a/*'], 'retired')];
  assert.equal(plan([t[0], t[2]], ['A', 'R'], null).ok, true); // retired R is excluded
  assert.equal(plan(t, ['A', 'B'], null).ok, false);
  const nf = [P('C', ['tests/unit/X/Print*.cs']), P('D', ['tests/unit/X/Pri*.cs'])];
  assert.equal(plan(nf, ['C', 'D'], null).ok, false, 'new-files areas are only independent with disjoint name prefixes');
  const nf2 = [P('C', ['tests/unit/X/Print*.cs']), P('D', ['tests/unit/X/Barcode*.cs'])];
  assert.equal(plan(nf2, ['C', 'D'], null).ok, true);
  assert.throws(() => plan(t, ['R'], null), /no non-retired/);
});
test('Cloud-owned files are refused in any allow-list; Program.cs is add-only for at most one package', () => {
  assert.equal(plan([P('A', ['src/backend/Hasm.Infrastructure/Access/*']), P('B', ['x/*'])], ['A', 'B'], null).ok, false);
  assert.equal(plan([P('A', ['.github/workflows/*']), P('B', ['x/*'])], ['A', 'B'], null).ok, false);
  assert.equal(plan([P('A', ['src/backend/Hasm.Api/*']), P('B', ['x/*'])], ['A', 'B'], null).ok, false);
  assert.equal(plan([P('A', ['a/*'], 'active', { addonly: ['src/backend/Hasm.Api/Program.cs'] }), P('B', ['b/*'], 'active', { addonly: ['src/backend/Hasm.Api/Program.cs'] })], ['A', 'B'], null).ok, false);
  assert.equal(plan([P('A', ['a/*'], 'active', { addonly: ['src/backend/Hasm.Api/Program.cs'] }), P('B', ['b/*'])], ['A', 'B'], null).ok, true);
});
test('per-file check against a tree reports the shared files', () => {
  const r = plan([P('A', ['s/*.cs']), P('B', ['s/q*'])], ['A', 'B'], ['s/q1.cs', 's/z.cs']);
  assert.equal(r.ok, false); assert.deepEqual(r.pairs[0].conflicts[0].files, ['s/q1.cs']);
});
test('CLI: exit codes, matrix output, plan file, usage errors', () => {
  const d = tmp(); const tbl = path.join(d, 't.json');
  fs.writeFileSync(tbl, JSON.stringify({ packages: [P('A', ['a/*']), P('B', ['b/*']), P('C', ['a/x*'], 'gated')] }));
  const out = path.join(d, 'plan.md');
  let r = run(['--packages', 'A,B', '--table', tbl, '--out', out, '--date', '2026-12-14']);
  assert.equal(r.status, 0, r.stderr); assert.match(r.stdout, /PROVABLY ORDER-INDEPENDENT/); assert.match(fs.readFileSync(out, 'utf8'), /Launch plan 2026-12-14/);
  r = run(['--packages', 'A,C', '--table', tbl]); assert.equal(r.status, 1); assert.match(r.stdout, /NOT PROVABLE/);
  assert.equal(run(['--packages', 'A']).status, 2); assert.equal(run(['--packages', 'A,Z', '--table', tbl]).status, 2); assert.equal(run(['--packages', 'A,B', '--table', path.join(d, 'none.json')]).status, 2);
});
test('multi-agent: a retired package in --table reserves nothing in section (l); a non-retired row still does', () => {
  const d = tmp(); const coord = path.join(d, 'C.md');
  fs.writeFileSync(coord, '## (l) x\n| Phase | Owner | Code areas | Package | State |\n|---|---|---|---|---|\n| p1 | L | `src/a/*` | LW-OLD | RESERVED |\n| p2 | L | `src/b/*` | LW-LIVE | RESERVED |\n| p3 | L | `src/c/*` | LW-DONE | DELIVERED |\n');
  const tbl = path.join(d, 't.json'); fs.writeFileSync(tbl, JSON.stringify({ packages: [P('LW-OLD', ['src/a/*'], 'retired')] }));
  const ov = (g, extra = []) => cp.spawnSync('node', [CORE, 'overlap', '--root', d, '--package', 'LW-NEW', '--allowed', g, '--coordination', coord, ...extra], { encoding: 'utf8' });
  assert.equal(ov('src/a/*').status, 5); assert.equal(ov('src/a/*', ['--table', tbl]).status, 0);
  assert.equal(ov('src/b/*', ['--table', tbl]).status, 5); assert.equal(ov('src/c/*').status, 0);
  assert.equal(ov('src/a/*', ['--table', path.join(d, 'missing.json')]).status, 5, 'unreadable table fails closed');
});
test('the PowerShell table carries a Status for every package and matches packages.json (PowerShell itself NOT VERIFIED)', () => {
  for (const p of TABLE) { const m = PS1.match(new RegExp("'" + p.name + "' = @\\{ Status = '(\\w+)'")); assert.ok(m, p.name + ' has no Status in the launcher table'); assert.equal(m[1], p.status, p.name); }
  for (const n of ['LW-M8', 'LW-M9', 'LW-M10', 'LW-M11']) { const line = PS1.split('\n').find((l) => l.includes("'" + n + "' = @{")); const al = [...line.matchAll(/'([^']+)'/g)].map((x) => x[1]); for (const g of TABLE.find((p) => p.name === n).allowed) assert.ok(al.includes(g), n + ' ' + g); }
});
