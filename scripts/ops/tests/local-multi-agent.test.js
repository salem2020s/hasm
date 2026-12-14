'use strict';
// Multi-agent core (scripts/ops/local-worker/multi-agent.js): real processes, four simulated concurrent slots. The PowerShell launcher is NOT VERIFIED here (no pwsh).
const test = require('node:test'); const assert = require('node:assert/strict');
const cp = require('node:child_process'); const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const crypto = require('node:crypto');
const CORE = path.resolve(__dirname, '..', 'local-worker', 'multi-agent.js');
const PS1 = fs.readFileSync(path.resolve(__dirname, '..', 'local-worker', 'Setup-HasmWorker.ps1'), 'utf8');
const ROOTS = []; const ALLP = [];
const mk = () => { const d = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-multi-')); ROOTS.push(d); return d; };
test.after(() => { for (const p of ALLP) { try { p.kill('SIGKILL'); } catch { /* gone */ } } for (const r of ROOTS) { let n = []; try { n = fs.readdirSync(path.join(r, 'agents')); } catch { /* none */ } for (const a of n) { try { const i = JSON.parse(fs.readFileSync(path.join(r, 'agents', a, 'agent.json'), 'utf8')); if (i.child) process.kill(i.child.pid, 'SIGKILL'); } catch { /* gone */ } } } });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const HOLD = ['node', '-e', 'setInterval(()=>{},1000)'];
function startAgent(root, pkg, allowed, extra = [], cmd = HOLD) {
  const p = cp.spawn('node', [CORE, 'start', '--root', root, '--package', pkg, ...extra, ...allowed.flatMap((a) => ['--allowed', a]), '--', ...cmd], { stdio: ['ignore', 'pipe', 'pipe'] });
  ALLP.push(p); const r = { p, err: '', done: new Promise((res) => p.on('close', (c) => res(c))) }; p.stderr.on('data', (d) => { r.err += d; }); return r;
}
const core = (root, ...a) => cp.spawnSync('node', [CORE, ...a, '--root', root], { encoding: 'utf8' });
const status = (root) => JSON.parse(core(root, 'status', '--json').stdout);
async function until(fn, ms = 25000) { const t = Date.now(); for (;;) { if (fn()) return; if (Date.now() - t > ms) throw new Error('timeout'); await sleep(50); } }
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
const hashTree = (d) => { const o = {}; const w = (x) => { for (const n of fs.readdirSync(x, { withFileTypes: true })) { const f = path.join(x, n.name); if (n.isDirectory()) w(f); else o[f] = crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex'); } }; w(d); return o; };

const gitShow = (ref, f) => { const r = cp.spawnSync('git', ['show', ref + ':' + f], { encoding: 'utf8', cwd: path.resolve(__dirname, '..', '..', '..'), maxBuffer: 1 << 26 }); return r.status === 0 ? r.stdout : null; };
const gitTree = (ref) => { const r = cp.spawnSync('git', ['ls-tree', '-r', '--name-only', ref], { encoding: 'utf8', cwd: path.resolve(__dirname, '..', '..', '..'), maxBuffer: 1 << 28 }); return r.status === 0 ? r.stdout.split('\n').filter(Boolean) : null; };
const psTable = () => { const t = {}; for (const m of PS1.matchAll(/^\$Allowed(M\d+) = @\((.*)\)\s*$/gm)) t['LW-' + m[1]] = [...m[2].matchAll(/'([^']+)'/g)].map((x) => x[1]); return t; };
// the probe looks at every process of the machine and other test files run in parallel: wait (bounded) for foreign consoles to go away before asserting CLEAR
const untilClear = async (probe, home) => { for (let i = 0; i < 60; i++) { const o = probe(home); if (/CLEAR/.test(o)) return o; await sleep(500); } return probe(home); };
const killTree = (r) => { try { r.p.kill('SIGKILL'); } catch { /* gone */ } };

test('glob overlap rules (conservative fallback without a file list)', () => {
  const { globsOverlap } = require(CORE);
  assert.ok(globsOverlap('src/a/Reporting/*', 'src/a/Reporting/X*.cs'));
  assert.ok(globsOverlap('src/a/*', 'src/a/b/c.cs'));
  assert.ok(!globsOverlap('src/a/Sales/CreditLimitSeam.cs', 'src/a/Sales/SalesDocumentService.cs'));
  assert.ok(!globsOverlap('src/a/Recurring/*', 'src/a/Updates/*'));
  assert.ok(globsOverlap('x/y*', 'x/*'));
});

test('H2/N-M1: glob relations: covered refuses, intersecting (also for NEW names) is carved out by deny, provably disjoint never interacts; Cloud-owned files cannot be allowed', () => {
  const { globRelation, globsOverlap, cloudOwnedHit } = require(CORE);
  assert.equal(globRelation('src/Company/*Purchase*', 'src/Company/*Report*'), 'carve', 'a NEW name PurchaseReport.cs could match both');
  assert.equal(globRelation('src/Company/*Credit*', 'src/Company/*Sales*'), 'carve');
  assert.equal(globRelation('src/a/Recurring/*', 'src/a/Updates/*'), 'disjoint');
  assert.equal(globRelation('src/Sales/Doc*.cs', 'src/Sales/*'), 'covered'); assert.equal(globRelation('src/x/*', 'src/x/*'), 'covered'); assert.equal(globRelation('src/x/F.cs', 'src/x/*'), 'covered');
  assert.equal(globRelation('src/Sales/CreditLimitSeam.cs', 'src/Sales/SalesDocumentService.cs'), 'disjoint');
  for (const g of ['tests/unit/X/*', 'docs/api-contracts/*']) assert.equal(globRelation(g, g), 'disjoint', 'new-files-only areas never conflict');
  assert.equal(globRelation('docs/api-contracts/a.md', 'docs/api-contracts/a.md'), 'covered', 'the same literal file is a conflict');
  assert.ok(globsOverlap('x/y*', 'x/*'));
  assert.ok(cloudOwnedHit(['src/backend/Hasm.Infrastructure/Access/*'])); assert.ok(cloudOwnedHit(['.github/workflows/*'])); assert.ok(cloudOwnedHit(['src/frontend/apps/web/src/errorCodes.test.ts']));
  assert.equal(cloudOwnedHit(['tests/unit/Hasm.Infrastructure.Tests/*', 'docs/api-contracts/*']), null);
  const root = mk(); const r = core(root, 'overlap', '--allowed', 'src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs'); assert.equal(r.status, 5); assert.match(r.stderr, /Cloud-owned/);
});

test('H2: the real package table of the launcher against the real tree and the real section (l): M2, M3, M4, M6 together; live-M4 list protected', { skip: !gitTree('origin/main') || !gitShow('origin/main', 'docs/COORDINATION.md') ? 'origin/main not available' : false }, () => {
  const tbl = psTable(); const tree = mk(); const coordText = gitShow('origin/main', 'docs/COORDINATION.md'); const files = gitTree('origin/main');
  fs.writeFileSync(path.join(tree, 'tree.txt'), files.join('\n')); const coord = path.join(tree, 'COORD.md'); fs.writeFileSync(coord, coordText);
  const { globsOverlap, cloudOwnedHit, findOverlap } = require(CORE);
  assert.deepEqual(Object.keys(tbl).sort(), ['LW-M1', 'LW-M12', 'LW-M2', 'LW-M3', 'LW-M4', 'LW-M6']);
  for (const [k, v] of Object.entries(tbl)) { assert.equal(cloudOwnedHit(v), null, k + ' allows a Cloud-owned file'); assert.ok(v.length >= 8, k); }
  // pairwise: only LW-M1 and LW-M6 share an area (Reporting/*: M1 delivered it, M6 builds on it; M6 starts after M1 is released)
  const names = Object.keys(tbl); const clashes = [];
  for (let i = 0; i < names.length; i++) for (let j = i + 1; j < names.length; j++) { const h = findOverlap(tbl[names[i]], tbl[names[j]], files) || findOverlap(tbl[names[j]], tbl[names[i]], files); if (h) clashes.push([names[i], names[j]].sort().join('/') + ': ' + h.join(' vs ')); }
  assert.deepEqual(clashes.map((c) => c.split(':')[0]).sort(), ['LW-M1/LW-M6', 'LW-M12/LW-M3', 'LW-M2/LW-M6'], clashes.join('\n')); // M12 builds on M3's delivered Recurring/BankReconciliation/PrintTemplates; M6's ReceivablesStatement* is covered by M2's *Receivable* (order dependent: started first, M6 only carves M2)
  // the launch check with section (l) as it is on origin/main today: M4 and M2 pass; M3 is refused because (l) still reserves Recurring/* etc. for LW-M1 (register not yet updated by Cloud)
  const dry = (pkg) => core(mk(), 'overlap', '--package', pkg, ...tbl[pkg].flatMap((g) => ['--allowed', g]), '--coordination', coord, '--tree', path.join(tree, 'tree.txt'));
  assert.equal(dry('LW-M4').status, 0, dry('LW-M4').stderr); assert.equal(dry('LW-M2').status, 0, dry('LW-M2').stderr);
  assert.equal(dry('LW-M3').status, 5); assert.match(dry('LW-M3').stderr, /reserved for LW-M1/);
  // with the register corrected (the rows of 3.21, 3.26 and 3.20 belong to LW-M3 per its assignment; LW-M1 released) M3, M4, M6 can run together
  const fixed = coordText.split('\n').map((l) => (/\| LW-M1 \|/.test(l) ? l.replace(/\| LW-M1 \| [^|]*\|$/, '| LW-M1 | RELEASED |') : l)).join('\n'); const coord2 = path.join(tree, 'COORD2.md'); fs.writeFileSync(coord2, fixed);
  const root = mk(); const ag = ['LW-M3', 'LW-M4', 'LW-M6'].map((p) => startAgent(root, p, tbl[p], ['--coordination', coord2, '--tree', path.join(tree, 'tree.txt')]));
  return until(() => status(root).active === 3 && status(root).agents.every((a) => a.childPid), 15000).then(() => {
    assert.equal(status(root).active, 3);
    for (const p of ['LW-M3', 'LW-M4', 'LW-M6']) core(root, 'stop', '--package', p);
    return Promise.all(ag.map((a) => a.done));
  });
});

test('four concurrent slots: distinct dirs/ports/pids, fifth and duplicate refused, no shared file overwritten, per-agent stop', async () => {
  const root = mk(); fs.mkdirSync(path.join(root, 'kit', 'tasks'), { recursive: true }); fs.mkdirSync(path.join(root, 'LW-M4'), { recursive: true });
  fs.writeFileSync(path.join(root, 'kit', 'finish.sh'), 'shared'); fs.writeFileSync(path.join(root, 'LW-M4', 'work.txt'), 'active workspace of another package');
  const before = hashTree(root);
  const pk = ['LW-A', 'LW-B', 'LW-C', 'LW-D']; const ag = pk.map((p, i) => startAgent(root, p, ['area/' + i + '/*'])); // all four started at the same instant
  await until(() => status(root).active === 4 && status(root).agents.every((a) => a.childPid));
  const s = status(root);
  assert.deepEqual(s.agents.map((a) => a.slot).sort(), [1, 2, 3, 4]);
  assert.equal(new Set(s.agents.map((a) => a.pgPort)).size, 4); assert.ok(s.agents.every((a) => a.pgPort >= 5441 && a.pgPort <= 5444 && a.pgPort !== 5432));
  assert.equal(new Set(s.agents.map((a) => a.childPid)).size, 4);
  for (const a of s.agents) for (const sub of ['state', 'logs', 'outbox', 'evidence', 'claude-home', 'tmp', 'pg']) assert.ok(fs.statSync(path.join(root, 'agents', a.package, sub)).isDirectory());
  const fifth = startAgent(root, 'LW-E', ['area/9/*']); assert.equal(await fifth.done, 3); assert.match(fifth.err, /no free agent slot/);
  const dup = startAgent(root, 'LW-A', ['area/0/*']); assert.equal(await dup.done, 4);
  assert.equal(status(root).active, 4, 'refused starts changed nothing');
  const kids = s.agents.map((a) => a.childPid);
  assert.equal(core(root, 'stop', '--package', 'LW-B').status, 0);
  await ag[1].done; await until(() => status(root).active === 3);
  assert.ok(kids.filter((k) => k !== s.agents.find((a) => a.package === 'LW-B').childPid).every(alive), 'stopping one agent never touches the others');
  for (const p of ['LW-A', 'LW-C', 'LW-D']) core(root, 'stop', '--package', p);
  await Promise.all([ag[0].done, ag[2].done, ag[3].done]);
  const after = hashTree(root);
  for (const f of Object.keys(before)) assert.equal(after[f], before[f], 'pre-existing shared file untouched: ' + f);
  const owned = Object.keys(after).filter((f) => !(f in before) && !f.includes(path.join(root, 'agents')) && !f.includes(path.join(root, 'locks')));
  assert.deepEqual(owned, [], 'nothing was written outside agents/ and locks/');
});

test('overlap with an active package and with section (l) is refused at launch; an unreadable or section-less table fails closed (M3)', async () => {
  const root = mk(); const coord = path.join(root, 'COORD.md');
  fs.writeFileSync(coord, '## (l) x\n| Phase | Owner | Code areas | Package | State |\n|---|---|---|---|---|\n| p | Claude Local | `src/Updates/*` | LW-M1 | RESERVED |\n| q | Claude Local | `src/Old/*` | LW-M9 | RELEASED |\n\n## (m) next\n| p | o | `src/Other/*` | LW-ZZ | RESERVED |\n');
  const a = startAgent(root, 'LW-M2', ['src/Sales/*']); await until(() => status(root).active === 1);
  const b = startAgent(root, 'LW-M3', ['src/Sales/Doc*.cs']); assert.equal(await b.done, 5); assert.match(b.err, /overlaps src\/Sales\/\* of active package LW-M2/);
  const c = startAgent(root, 'LW-M3', ['src/Updates/Apply*.cs'], ['--coordination', coord]); assert.equal(await c.done, 5); assert.match(c.err, /reserved for LW-M1/);
  const miss = startAgent(root, 'LW-M3', ['src/Z/*'], ['--coordination', path.join(root, 'nope.md')]); assert.equal(await miss.done, 5); assert.match(miss.err, /unreadable.*fail closed/);
  fs.writeFileSync(path.join(root, 'nosec.md'), '## (a)\nnothing\n');
  const nosec = startAgent(root, 'LW-M3', ['src/Z/*'], ['--coordination', path.join(root, 'nosec.md')]); assert.equal(await nosec.done, 5); assert.match(nosec.err, /no section \(l\)/);
  const d = startAgent(root, 'LW-M3', ['src/Old/*', 'src/Other/*'], ['--coordination', coord]); await until(() => status(root).active === 2); // released row and later section do not reserve
  const dry = core(root, 'overlap', '--allowed', 'src/Sales/x.cs'); assert.equal(dry.status, 5);
  core(root, 'stop', '--package', 'LW-M2'); core(root, 'stop', '--package', 'LW-M3'); await Promise.all([a.done, d.done]);
});

test('simultaneous starts with overlapping files: exactly one wins (no check-then-act gap)', async () => {
  const root = mk(); const rs = ['LW-1', 'LW-2', 'LW-3', 'LW-4'].map((p) => startAgent(root, p, ['same/area/*']));
  await sleep(2000); const codes = []; for (const r of rs) if (r.p.exitCode !== null) codes.push(r.p.exitCode);
  assert.equal(status(root).active, 1); assert.deepEqual(codes, [5, 5, 5]);
  for (const a of status(root).agents.filter((x) => x.active)) core(root, 'stop', '--package', a.package); await Promise.all(rs.map((r) => r.done));
});

test('M1: a crashed supervisor whose child is alive still holds its slot, counts as active and protects its files; its package restarts only after the child is gone', async () => {
  const root = mk(); const ag = [1, 2, 3, 4].map((i) => startAgent(root, 'LW-C' + i, ['c/' + i + '/*']));
  await until(() => status(root).active === 4 && status(root).agents.every((a) => a.childPid));
  const s = status(root); const victim = s.agents.find((a) => a.package === 'LW-C2');
  process.kill(victim.pid, 'SIGKILL'); await until(() => status(root).agents.find((a) => a.package === 'LW-C2').orphan);
  assert.equal(status(root).active, 4, 'the orphan still counts'); assert.equal(core(root, 'status', '--count-active').stdout.trim(), '4');
  assert.ok(s.agents.filter((a) => a !== victim).every((a) => alive(a.pid) && alive(a.childPid)), 'other slots and their agents unaffected');
  const fifth = startAgent(root, 'LW-X', ['x/*']); assert.equal(await fifth.done, 3, 'the orphan keeps its slot');
  process.kill(ag[0].p.pid, 'SIGKILL'); await until(() => status(root).agents.find((a) => a.package === 'LW-C1').orphan); core(root, 'stop', '--package', 'LW-C1'); await until(() => status(root).active === 3);
  const overl = startAgent(root, 'LW-Y', ['c/2/*']); assert.equal(await overl.done, 5); assert.match(overl.err, /overlaps c\/2\/\* of active package LW-C2.*child still running/);
  const early = startAgent(root, 'LW-C2', ['c/2/*']); assert.equal(await early.done, 6, 'orphan still running: refused, never killed'); assert.ok(alive(victim.childPid));
  process.kill(victim.childPid, 'SIGTERM'); await until(() => !alive(victim.childPid));
  const again = startAgent(root, 'LW-C2', ['c/2/*']); await until(() => { const a = status(root).agents.find((x) => x.package === 'LW-C2'); return a && a.active && !a.orphan && a.childPid && a.childPid !== victim.childPid && alive(a.childPid); }); // the stop below needs the recorded child
  for (const i of [3, 4, 2]) { const r = core(root, 'stop', '--package', 'LW-C' + i); assert.equal(r.status, 0, r.stderr); }
  await Promise.race([Promise.all([ag[2].done, ag[3].done, again.done]), sleep(20000).then(() => { throw new Error('agents did not exit after stop'); })]);
});

test('heavy-build and pg mutexes serialize four concurrent holders; a killed holder frees the lock at once', async () => {
  const root = mk(); const log = path.join(root, 'order.log');
  const job = `const fs=require('fs');fs.appendFileSync(${JSON.stringify(log)},'S '+Date.now()+'\\n');setTimeout(()=>{fs.appendFileSync(${JSON.stringify(log)},'E '+Date.now()+'\\n')},300)`;
  for (const kind of ['heavy', 'pg']) {
    fs.writeFileSync(log, '');
    const rs = [1, 2, 3, 4].map(() => cp.spawn('node', [CORE, 'with-lock', '--kind', kind, '--root', root, '--package', 'x', '--', 'node', '-e', job], { stdio: 'ignore' }));
    await Promise.all(rs.map((r) => new Promise((res) => r.on('close', res))));
    const ev = fs.readFileSync(log, 'utf8').trim().split('\n').map((l) => l.split(' ')); assert.equal(ev.length, 8);
    assert.deepEqual(ev.map((e) => e[0]), ['S', 'E', 'S', 'E', 'S', 'E', 'S', 'E'], kind + ': strictly one holder at a time');
  }
  const hold = cp.spawn('node', [CORE, 'with-lock', '--kind', 'pg', '--root', root, '--', 'node', '-e', `require('fs').writeFileSync(${JSON.stringify(path.join(root, 'holder.pid'))},String(process.pid));setInterval(()=>{},1000)`], { stdio: 'ignore' });
  await until(() => fs.existsSync(path.join(root, 'holder.pid'))); hold.kill('SIGKILL'); process.kill(Number(fs.readFileSync(path.join(root, 'holder.pid'), 'utf8')), 'SIGKILL'); // own test processes only
  const next = cp.spawnSync('node', [CORE, 'with-lock', '--kind', 'pg', '--root', root, '--', 'node', '-e', '0'], { encoding: 'utf8', timeout: 10000 });
  assert.equal(next.status, 0, 'the lock of a killed holder is free (kernel release)');
});

// ---------- H1: the two-holder race ----------
const RACE = `const {acquire,release}=require(process.env.CORE_JS);const fs=require('fs');(async()=>{const l=await acquire(process.env.LOCK_FILE,{},30000);if(!l){fs.appendFileSync(process.env.LOG,'TIMEOUT\\n');process.exit(3)}fs.appendFileSync(process.env.LOG,'S '+process.pid+'\\n');await new Promise(r=>setTimeout(r,500));fs.appendFileSync(process.env.LOG,'E '+process.pid+'\\n');release(process.env.LOCK_FILE,l);process.exit(0)})()`;
test('H1: stale lock plus a slowed contender can never give two holders (package, slot, registry, heavy and pg lock files)', async () => {
  for (const name of ['pkg-LW-R.lock', 'slot-1.lock', 'registry.lock', 'heavy.lock', 'pg.lock']) {
    const root = mk(); const locks = path.join(root, 'locks'); fs.mkdirSync(locks, { recursive: true }); const file = path.join(locks, name); const log = path.join(root, 'race.log');
    // stale state: a lock file whose holder is dead (old-format content with a dead pid)
    const dead = cp.spawn('node', ['-e', '0']); await new Promise((r) => dead.on('close', r)); fs.writeFileSync(file, JSON.stringify({ pid: dead.pid, start: '1', token: 'old' }));
    const mkp = (delay) => cp.spawn('node', ['-e', RACE], { env: { ...process.env, CORE_JS: CORE, LOCK_FILE: file, LOG: log, HASM_TEST_LOCK_DELAY_MS: String(delay) }, stdio: 'ignore' });
    const ps = [mkp(0), mkp(400), mkp(0), mkp(150)]; await Promise.all(ps.map((p) => new Promise((r) => p.on('close', r))));
    const ev = fs.readFileSync(log, 'utf8').trim().split('\n').map((l) => l.split(' ')[0]);
    assert.deepEqual(ev, ['S', 'E', 'S', 'E', 'S', 'E', 'S', 'E'], name + ': overlapping holders ' + ev.join(''));
  }
});
test('H1: concurrent restarts of a crashed package and concurrent starts for one slot: exactly one wins', async () => {
  const root = mk(); const first = startAgent(root, 'LW-S', ['s/*']); await until(() => status(root).agents.length === 1 && status(root).agents[0].childPid);
  const st = status(root).agents[0]; process.kill(st.pid, 'SIGKILL'); process.kill(st.childPid, 'SIGKILL'); await until(() => !alive(st.childPid)); await first.done;
  const slow = { ...process.env, HASM_TEST_LOCK_DELAY_MS: '400' };
  const mkr = (env) => { const p = cp.spawn('node', [CORE, 'start', '--root', root, '--package', 'LW-S', '--allowed', 's/*', '--', ...HOLD], { stdio: ['ignore', 'ignore', 'pipe'], env }); const r = { p, done: new Promise((res) => p.on('close', res)) }; return r; };
  const a = mkr(process.env), b = mkr(slow); await sleep(2500);
  const codes = [a.p.exitCode, b.p.exitCode].filter((c) => c !== null); assert.deepEqual(codes, [4], 'one restart refused (already active), one running');
  core(root, 'stop', '--package', 'LW-S'); await Promise.all([a.done, b.done]);
  const r2 = mk(); const x = cp.spawn('node', [CORE, 'start', '--root', r2, '--package', 'LW-P', '--slot', '1', '--allowed', 'p/*', '--', ...HOLD], { stdio: 'ignore' });
  const y = cp.spawn('node', [CORE, 'start', '--root', r2, '--package', 'LW-Q', '--slot', '1', '--allowed', 'q/*', '--', ...HOLD], { stdio: 'ignore', env: slow });
  await sleep(2500); assert.equal(status(r2).active, 1); assert.equal([x, y].filter((p) => p.exitCode === 3).length, 1, 'the other is refused: slot 1 taken');
  for (const a2 of status(r2).agents.filter((q) => q.active)) core(r2, 'stop', '--package', a2.package); await Promise.all([x, y].map((p) => new Promise((r) => (p.exitCode !== null ? r() : p.on('close', r)))));
});
test('L1: a symlinked lock path is refused and its target is never truncated; L5: old .stale/.new leftovers are pruned', () => {
  const root = mk(); const locks = path.join(root, 'locks'); fs.mkdirSync(locks, { recursive: true }); const victim = path.join(root, 'precious.txt'); fs.writeFileSync(victim, 'keep me');
  fs.symlinkSync(victim, path.join(locks, 'heavy.lock'));
  const r = cp.spawnSync('node', [CORE, 'with-lock', '--kind', 'heavy', '--root', root, '--', 'node', '-e', '0'], { encoding: 'utf8' }); assert.notEqual(r.status, 0);
  assert.equal(fs.readFileSync(victim, 'utf8'), 'keep me');
  const old = path.join(locks, 'pkg-A.lock.stale.1.2'); const fresh = path.join(locks, 'pkg-A.lock.new.1.2'); fs.writeFileSync(old, 'x'); fs.writeFileSync(fresh, 'x'); const t = new Date(Date.now() - 7200e3); fs.utimesSync(old, t, t);
  require(CORE).pruneLocks(locks); assert.ok(!fs.existsSync(old)); assert.ok(fs.existsSync(fresh), 'recent files are kept');
});

// ---------- H3: legacy agents of the old launcher ----------
function legacyConsole(root, pkg, withAllowed = true) { // simulated old-launcher console: a process whose argv names hasm_console_v07.py and --workdir
  if (withAllowed) { fs.mkdirSync(path.join(root, 'kit', 'tasks'), { recursive: true }); fs.writeFileSync(path.join(root, 'kit', 'tasks', pkg + '.allowed'), 'src/legacy/Purchasing/*\ntests/unit/Hasm.Infrastructure.Tests/*\n'); }
  const ws = path.join(root, pkg); fs.mkdirSync(ws, { recursive: true });
  return cp.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', 'hasm_console_v07.py', '--supervised', '--workdir', ws, '--autocontinue', 'unlimited'], { cwd: ws, stdio: 'ignore' });
}
test('H3: a legacy console is discovered, counted against the four slots, protected by the overlap check and blocks any termination', async () => {
  const root = mk(); const legacy = legacyConsole(root, 'LW-M4'); await sleep(300);
  try {
    const s = status(root); assert.equal(s.active, 1); assert.equal(s.legacy.length, 1); assert.equal(s.legacy[0].package, 'LW-M4'); assert.equal(core(root, 'status', '--count-active').stdout.trim(), '1');
    const ts = core(root, 'status', '--terminate-safe'); assert.equal(ts.status, 4); assert.match(ts.stdout, /NOT_SAFE: managed=0 legacy=1/);
    const ov = startAgent(root, 'LW-N', ['src/legacy/Purchasing/Doc*.cs']); assert.equal(await ov.done, 5); assert.match(ov.err, /overlaps src\/legacy\/Purchasing\/\* of running legacy agent LW-M4/);
    const same = startAgent(root, 'LW-M4', ['src/other/*']); assert.equal(await same.done, 7); assert.match(same.err, /legacy console of LW-M4/);
    const shared = startAgent(root, 'LW-N', ['tests/unit/Hasm.Infrastructure.Tests/*', 'src/n/*']); await until(() => status(root).agents.some((a) => a.active)); // shared new-file dir does not conflict
    assert.equal(status(root).active, 2);
    const more = ['LW-O', 'LW-P'].map((p, i) => startAgent(root, p, ['o' + i + '/*'])); await until(() => status(root).active === 4);
    const fifth = startAgent(root, 'LW-Z', ['z/*']); assert.equal(await fifth.done, 3, 'legacy plus three managed fill the four slots');
    assert.ok(alive(legacy.pid), 'the legacy console was never signalled');
    for (const p of ['LW-N', 'LW-O', 'LW-P']) core(root, 'stop', '--package', p); await Promise.all([shared.done, ...more.map((m) => m.done)]);
  } finally { legacy.kill('SIGKILL'); }
  await until(() => status(root).active === 0); assert.match(core(root, 'status', '--terminate-safe').stdout, /SAFE_TO_TERMINATE/);
});
test('H3: a legacy console without an allow-list file and an unknown process in a workspace fail closed', async () => {
  const root = mk(); const legacy = legacyConsole(root, 'LW-M9', false); await sleep(300);
  try { const r = startAgent(root, 'LW-N', ['n/*']); assert.equal(await r.done, 5); assert.match(r.err, /no readable allow-list.*fail closed/); } finally { legacy.kill('SIGKILL'); }
  const ws = path.join(root, 'LW-M8'); fs.mkdirSync(ws); const stray = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)'], { cwd: ws, stdio: 'ignore' }); await sleep(300);
  try { const ts = core(root, 'status', '--terminate-safe'); assert.equal(ts.status, 4); assert.match(ts.stdout, /other-processes-in-workspaces=1/); } finally { stray.kill('SIGKILL'); }
});
test('H3: when the active count cannot be determined, nothing is terminated and no start proceeds (fail closed)', async () => {
  const root = mk(); fs.writeFileSync(path.join(root, 'agents'), 'not a directory');
  const ts = core(root, 'status', '--terminate-safe'); assert.equal(ts.status, 8); assert.match(ts.stdout, /^UNKNOWN/);
  const ca = core(root, 'status', '--count-active'); assert.equal(ca.status, 8); assert.match(ca.stdout, /^UNKNOWN/);
});
test('H3: the launcher probe (bash, no node) says BUSY for a legacy console and CLEAR otherwise; the launcher terminates only on CLEAR', async () => {
  const m = /\$AgentProbeScript = @'\r?\n([\s\S]*?)\r?\n'@/.exec(PS1); assert.ok(m); const probe = (home) => cp.spawnSync('bash', [], { input: m[1], encoding: 'utf8', env: { PATH: process.env.PATH, HOME: home } }).stdout;
  const home = mk(); const root = path.join(home, 'hasm-local'); fs.mkdirSync(path.join(root, 'kit'), { recursive: true });
  assert.match(await untilClear(probe, home), /AGENT_PROBE: CLEAR/);
  const legacy = legacyConsole(root, 'LW-M4', false); await sleep(300);
  try { assert.match(probe(home), /AGENT_PROBE: BUSY [1-9]/); } finally { legacy.kill('SIGKILL'); } await sleep(500);
  const ws = path.join(root, 'LW-M2'); fs.mkdirSync(ws); const stray = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)'], { cwd: ws, stdio: 'ignore' }); await sleep(300);
  try { assert.match(probe(home), /AGENT_PROBE: BUSY/); } finally { stray.kill('SIGKILL'); }
  await sleep(500); assert.match(await untilClear(probe, home), /CLEAR/);
  assert.match(PS1, /if \(\$probe -match 'AGENT_PROBE: CLEAR'\) \{[^}]*--terminate/); assert.match(PS1, /UNKNOWN \(probe failed\)/);
  assert.equal((PS1.match(/--terminate \$Worker/g) || []).length, 1, 'exactly one terminate call, guarded by the probe');
});

// ---------- M2: heavy builds go through the heavy mutex ----------
test('M2: the per-agent dotnet shim serializes build/restore/test across agents, is re-entrant and leaves other subcommands unlocked', async () => {
  const root = mk(); const fakebin = path.join(root, 'fakebin'); fs.mkdirSync(fakebin); const log = path.join(root, 'dn.log');
  fs.writeFileSync(path.join(fakebin, 'dotnet'), `#!/bin/sh\necho "S $1" >> ${log}\nsleep 0.4\necho "E $1" >> ${log}\n`, { mode: 0o755 });
  const env = { ...process.env, PATH: fakebin + path.delimiter + process.env.PATH };
  const cmd = ['sh', '-c', 'dotnet restore; dotnet build; dotnet --version; dotnet test'];
  const rs = [1, 2, 3].map((i) => { const p = cp.spawn('node', [CORE, 'start', '--root', root, '--package', 'LW-D' + i, '--allowed', 'd/' + i + '/*', '--', ...cmd], { stdio: 'ignore', env }); return new Promise((r) => p.on('close', r)); });
  await Promise.all(rs);
  const ev = fs.readFileSync(log, 'utf8').trim().split('\n'); const seq = []; let open = null, maxOpen = 0, depth = 0;
  for (const l of ev) { const [k, sub] = l.split(' '); if (sub === '--version') continue; if (k === 'S') { depth++; maxOpen = Math.max(maxOpen, depth); } else depth--; seq.push(l); }
  assert.equal(maxOpen, 1, 'never two heavy dotnet steps at once: ' + ev.join(','));
  assert.equal(ev.filter((l) => l.endsWith('restore')).length, 6); void open;
  assert.match(fs.readFileSync(path.join(root, 'agents', 'LW-D1', 'bin', 'dotnet'), 'utf8'), /with-lock --kind heavy/);
  assert.match(PS1, /with-lock --kind heavy --root ' \+ \$LocalRoot[^\n]*dotnet restore src\/backend\/Hasm\.slnx/, 'restore is inside the mutex');
});

test('launcher: no unconditional terminate; M3 refresh on every launch; L4 prep lock; LW-M6 present, M8/M9 gated; no Cloud-owned file in any allow-list (static; NOT VERIFIED on Windows)', () => {
  assert.match(PS1, /\[ValidateRange\(0, 4\)\]\[int\]\$AgentSlot/); assert.match(PS1, /\[switch\]\$Status/); assert.match(PS1, /multi-agent\.js/); assert.match(PS1, /state-' \+ \$Package/);
  assert.doesNotMatch(PS1.replace(/#.*$/gm, ''), /--terminate \$Worker \| Out-Null\s*\n\s*Normalize-Runtime/);
  assert.doesNotMatch(PS1, /if \(-not \(Done \('kit' \+ \$sfx\)\)\)/, 'the kit/core refresh is not skipped once recorded');
  assert.match(PS1, /KIT_READY/); assert.match(PS1, /ln -sfn "core-/); assert.match(PS1, /prep-__PKG__\.lock/); assert.match(PS1, /flock -n 5 \|\| \{ echo "PACKAGE_ACTIVE/);
  assert.match(PS1, /'LW-M6' = @\{ Status = 'retired'; Brief = 'docs\/local-worker\/ASSIGNMENT-LW-M6\.md'; Allowed = \$AllowedM6; Editable = @\('docs\/api-contracts\/operational-reports\.md', 'docs\/api-contracts\/stock-valuation-export\.md'\); AddOnly = @\('src\/backend\/Hasm\.Api\/Program\.cs'\); Phases = '\(P1-P4 report endpoints\/exports 3\.23 3\.8E 3\.17 3\.19, P5 3\.25 report designer backend, P6 e2e scenarios\)'; Dir = 'lw-m6' \}/);
  assert.match(PS1, /'LW-M8'[^\n]*Gated = \$true/); assert.match(PS1, /'LW-M9'[^\n]*Gated = \$true/); assert.match(PS1, /if \(\$Pk\.Gated\) \{ Fail/);
  assert.ok(!/PermissionCatalog|errorCodes|backend\.yml/.test(PS1.replace(/#.*$/gm, '')), 'no Cloud-owned file in the launcher tables');
  assert.match(PS1, /hasm-iso-test-' \+ \[guid\]/); assert.ok(!/exec [789]>"/.test(PS1), 'no truncating lock open');
  const m6 = psTable()['LW-M6']; for (const g of ['src/backend/Hasm.Api/Program.cs', 'src/backend/Hasm.Infrastructure/Reporting/*', 'docs/evidence/lw-m6/*']) assert.ok(m6.includes(g), g);
});
test('finish.sh and setup.sh: syntax, --newonly support (L1 non-truncating lock)', () => {
  const dir = path.resolve(__dirname, '..', 'local-worker'); for (const f of ['setup.sh', 'finish.sh']) assert.equal(cp.spawnSync('bash', ['-n', path.join(dir, f)]).status, 0, f);
  assert.match(fs.readFileSync(path.join(dir, 'setup.sh'), 'utf8'), /--newonly\) NEWONLY/); assert.match(fs.readFileSync(path.join(dir, 'finish.sh'), 'utf8'), /new-files-only area/);
  assert.ok(!/exec 9>"/.test(fs.readFileSync(path.join(dir, 'setup.sh'), 'utf8')));
});

// ---------- review 2 ----------
const kt = (root, pkg, ext, text) => { const d = path.join(root, 'kit', 'tasks'); fs.mkdirSync(d, { recursive: true }); fs.writeFileSync(path.join(d, pkg + '.' + ext), text); };
test('N-H1: a workspace prepared by an older revision is refused (not deleted); rescope only narrows and never touches a running package', async () => {
  const w = oldWorkspace('LW-OLD', ['src/a/*', 'src/PermissionCatalog.cs']); const before = hashTree(w.ws);
  const r = startAgent(w.root, 'LW-OLD', ['src/a/*'], ['--require-scope']); assert.equal(await r.done, 9); assert.match(r.err, /must be re-prepared \(it is NOT deleted\).*newonly is missing/); assert.deepEqual(hashTree(w.ws), before, 'workspace untouched');
  const wide = core(w.root, 'rescope', '--package', 'LW-OLD', '--allowed', 'src/a/*', '--allowed', 'src/b/*'); assert.equal(wide.status, 9); assert.match(wide.stderr, /re-prepare/);
  const nar = cp.spawnSync('node', [CORE, 'rescope', '--root', w.root, '--package', 'LW-OLD', '--allowed', 'src/a/*', '--newonly', 'tests/*', '--addonly', 'src/Program.cs'], { encoding: 'utf8' }); assert.equal(nar.status, 0, nar.stderr);
  assert.equal(fs.readFileSync(path.join(w.root, 'kit/tasks/LW-OLD.allowed'), 'utf8'), 'src/a/*\n'); assert.equal(fs.readFileSync(path.join(w.ws, '.local-worker/allowed-paths.txt'), 'utf8'), 'src/a/*\n'); assert.equal(fs.readFileSync(path.join(w.ws, 'src/a/x.cs'), 'utf8'), 'x\n');
  const ok = startAgent(w.root, 'LW-OLD', ['src/a/*'], ['--require-scope', '--newonly', 'tests/*', '--addonly', 'src/Program.cs']); await until(() => status(w.root).active === 1);
  assert.equal(fs.readFileSync(path.join(w.root, 'kit/tasks/LW-OLD.deny'), 'utf8'), '', 'the deny list is recorded at launch');
  const run = cp.spawnSync('node', [CORE, 'rescope', '--root', w.root, '--package', 'LW-OLD', '--allowed', 'src/a/*'], { encoding: 'utf8' }); assert.equal(run.status, 4, 'a running package is never rescoped');
  const d2 = startAgent(w.root, 'LW-OLD2', ['src/a/x*.cs'], ['--require-scope']); assert.equal(await d2.done, 5);
  core(w.root, 'stop', '--package', 'LW-OLD'); await ok.done;
});
test('N-M1: carved globs: the later package gets the earlier package\'s overlapping globs in its deny list (enforced by finish.sh); covered globs are refused', async () => {
  const root = mk(); const a = startAgent(root, 'LW-A1', ['src/Company/*Purchase*', 'src/x/*']); await until(() => status(root).active === 1);
  const dry = core(root, 'overlap', '--allowed', 'src/Company/*Report*'); assert.equal(dry.status, 0, dry.stderr); assert.match(dry.stdout, /NO_OVERLAP \(deny: src\/Company\/\*Purchase\*\)/);
  for (const k of ['kit']) fs.mkdirSync(path.join(root, k, 'tasks'), { recursive: true });
  kt(root, 'LW-B1', 'allowed', 'src/Company/*Report*\n'); kt(root, 'LW-B1', 'newonly', ''); kt(root, 'LW-B1', 'addonly', ''); kt(root, 'LW-B1', 'editable', '');
  fs.writeFileSync(path.join(root, 'kit', 'finish-v2.sh'), '#!/bin/sh\n'); fs.mkdirSync(path.join(root, 'LW-B1', '.local-worker'), { recursive: true }); fs.writeFileSync(path.join(root, 'LW-B1', '.local-worker', 'FINISH'), path.join(root, 'kit', 'finish-v2.sh') + '\n');
  const b = startAgent(root, 'LW-B1', ['src/Company/*Report*'], ['--require-scope']); await until(() => status(root).active === 2);
  assert.equal(fs.readFileSync(path.join(root, 'kit/tasks/LW-B1.deny'), 'utf8'), 'src/Company/*Purchase*\n');
  const c = startAgent(root, 'LW-C1', ['src/x/Foo*.cs']); assert.equal(await c.done, 5);
  core(root, 'stop', '--package', 'LW-A1'); core(root, 'stop', '--package', 'LW-B1'); await Promise.all([a.done, b.done]);
});
test('N-M1: the real launcher tables: every pair is carved or disjoint, only truly covered globs refuse; the deny sets make M1/M2, M3/M4 and M2/M4 disjoint for new names', () => {
  const { globRelation } = require(CORE); const tbl = psTable(); const pairs = [['LW-M1', 'LW-M2'], ['LW-M3', 'LW-M4'], ['LW-M2', 'LW-M4'], ['LW-M1', 'LW-M4'], ['LW-M2', 'LW-M3']];
  for (const [x, y] of pairs) {
    const rels = []; for (const a of tbl[x]) for (const b of tbl[y]) rels.push(globRelation(a, b));
    assert.ok(!rels.includes('covered'), x + '/' + y + ' no covered pair');
    assert.ok(rels.includes('carve'), x + '/' + y + ' share intersecting globs for new names (e.g. *Report* vs *Purchase* in one directory) that the deny list carves');
  }
  assert.ok(Object.values(tbl).every((l) => l.length > 5));
});
test('N-M2: legacy console detection: --workdir=<p>, argparse abbreviations, relative workdir, cwd-only, any python path; consoles outside the root block termination', async () => {
  const root = mk(); const procs = [];
  const mkc = (name, args, cwd) => { const ws = path.join(root, name); fs.mkdirSync(ws, { recursive: true }); kt(root, name, 'allowed', 'src/' + name + '/*\n'); const p = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', ...args(ws)], { cwd: cwd(ws), stdio: 'ignore' }); procs.push(p); return p; };
  try {
    mkc('LW-E1', (ws) => ['/home/u/hasm-local/.venv/bin/python3', '-u', '/x/kit/hasm_console_v07.py', '--supervised', '--workdir=' + ws], () => '/');
    mkc('LW-E2', () => ['python', 'hasm_console_v08.py', '--wo', 'LW-E2'], () => root);
    mkc('LW-E3', () => ['python', 'kit/hasm_console_v07.py', '--supervised'], (ws) => ws);
    await sleep(600); const s = status(root);
    assert.deepEqual(s.legacy.map((l) => l.package).sort(), ['LW-E1', 'LW-E2', 'LW-E3']); assert.equal(s.active, 3);
    const out = mkc('outside', () => ['python', 'hasm_console_v07.py', '--workdir', '/tmp'], () => '/'); await sleep(400);
    assert.equal(status(root).legacy.length, 3, 'a console outside the root is not counted against the slots'); const ts = core(root, 'status', '--terminate-safe'); assert.equal(ts.status, 4);
    assert.ok(status(root).otherProcesses.some((x) => x.console), 'but it is reported and blocks termination'); out.kill('SIGKILL');
    const clash = startAgent(root, 'LW-N', ['src/LW-E2/Foo*.cs']); assert.equal(await clash.done, 5);
  } finally { for (const p of procs) p.kill('SIGKILL'); }
});
test('N-M2: the setup probe is BUSY for any console form and for a process in the local root or the kit clone, UNKNOWN when a command line is unreadable', async () => {
  const m = /\$AgentProbeScript = @'\r?\n([\s\S]*?)\r?\n'@/.exec(PS1); const probe = (home, extra = {}) => cp.spawnSync('bash', [], { input: m[1], encoding: 'utf8', env: { PATH: process.env.PATH, HOME: home, ...extra } }).stdout;
  const home = mk(); const root = path.join(home, 'hasm-local'); fs.mkdirSync(path.join(root, 'kit'), { recursive: true }); fs.mkdirSync(path.join(home, 'hasm-kit'));
  assert.match(await untilClear(probe, home), /CLEAR/);
  const forms = [{ args: ['python', 'hasm_console_v07.py', '--workdir=/elsewhere'], cwd: '/' }, { args: ['python3', '/x/hasm_console_v09.py'], cwd: '/' }, { args: ['sleep'], cwd: root }, { args: ['sleep'], cwd: path.join(home, 'hasm-kit') }];
  for (const f of forms) { const p = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', ...f.args], { cwd: f.cwd, stdio: 'ignore' }); await sleep(400); try { assert.match(probe(home), /BUSY/, JSON.stringify(f)); } finally { p.kill('SIGKILL'); } await sleep(400); }
  assert.match(await untilClear(probe, home), /CLEAR/); assert.match(PS1, /\$unreadable/); assert.match(PS1, /AGENT_PROBE: UNKNOWN \(\$unreadable/);
});
test('N-M3: the protected patch and the section 6 text describe the real PostgreSQL serialization (run-oneshot lock and port refusal), not a wrapper that does not exist', () => {
  const patch = fs.readFileSync(path.resolve(__dirname, '..', '..', '..', 'docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.patch'), 'utf8');
  assert.doesNotMatch(patch, /wrapped in the PostgreSQL mutex/); assert.match(patch, /run-oneshot\.sh/); assert.match(patch, /refus/);
  const doc = fs.readFileSync(path.resolve(__dirname, '..', '..', '..', 'docs/LOCAL-MULTI-AGENT.md'), 'utf8'); assert.doesNotMatch(doc, /every run is wrapped in `with-lock --kind pg`/);
});
test('N-L2: the dotnet shim names the pinned file (realpath), not the moving core symlink; the pinned directory is made read-only', async () => {
  const real = fs.mkdtempSync(path.join(os.tmpdir(), 'pin-')); const dir = path.join(real, 'core-abc'); fs.mkdirSync(dir); fs.copyFileSync(CORE, path.join(dir, 'multi-agent.js')); fs.symlinkSync('core-abc', path.join(real, 'core'));
  const root = mk(); const fakebin = path.join(root, 'fb'); fs.mkdirSync(fakebin); fs.writeFileSync(path.join(fakebin, 'dotnet'), '#!/bin/sh\nexit 0\n', { mode: 0o755 });
  const p = cp.spawn('node', [path.join(real, 'core', 'multi-agent.js'), 'start', '--root', root, '--package', 'LW-P', '--allowed', 'p/*', '--', 'true'], { stdio: 'ignore', env: { ...process.env, PATH: fakebin + path.delimiter + process.env.PATH } }); await new Promise((r) => p.on('close', r));
  const shim = fs.readFileSync(path.join(root, 'agents', 'LW-P', 'bin', 'dotnet'), 'utf8'); assert.ok(shim.includes(path.join(dir, 'multi-agent.js')), shim); assert.ok(!shim.includes(path.join(real, 'core', 'multi-agent.js')));
  assert.match(PS1, /chmod -R a-w "\$n"/);
});
test('N-L3: lock status probes never acquire: a held lock reads as held from /proc/locks, and zero-wait starts survive a storm of status probes', async () => {
  const root = mk(); const { isHeld } = require(CORE); const locks = path.join(root, 'locks'); fs.mkdirSync(locks, { recursive: true }); const f = path.join(locks, 'heavy.lock');
  assert.equal(isHeld(f), false); const h = cp.spawn('node', [CORE, 'with-lock', '--kind', 'heavy', '--root', root, '--', 'node', '-e', 'setInterval(()=>{},1000)'], { stdio: 'ignore' });
  try { await until(() => isHeld(f)); }
  finally { h.kill('SIGTERM'); await new Promise((r) => h.on('close', r)); }
  const stopAt = Date.now() + 4000; const storm = (async () => { while (Date.now() < stopAt) { cp.spawnSync('node', [CORE, 'status', '--count-active', '--root', root]); } })();
  const a = []; for (let i = 0; i < 6; i++) a.push(startAgent(root, 'LW-S' + i, ['s/' + i + '/*'])); const rs = await Promise.all([storm, sleep(2500)]); void rs;
  const codes = a.map((x) => x.p.exitCode); assert.deepEqual(codes.filter((c) => c === 4), [], 'no spurious package-active refusal: ' + codes);
  for (const x of a) { try { x.p.kill('SIGKILL'); } catch { /* gone */ } }
});
test('N-L4: a dead lock helper is detected: the guarded command is stopped and the run fails loudly (exit 10)', async () => {
  const root = mk(); const h = cp.spawn('node', [CORE, 'with-lock', '--kind', 'heavy', '--root', root, '--', 'node', '-e', 'setInterval(()=>{},1000)'], { stdio: ['ignore', 'ignore', 'pipe'] }); let err = ''; h.stderr.on('data', (d) => { err += d; });
  const lockFile = path.join(root, 'locks', 'heavy.lock'); await until(() => /mutex acquired/.test(err));
  const helper = fs.readdirSync('/proc').filter((n) => /^\d+$/.test(n)).find((n) => { try { return fs.readFileSync('/proc/' + n + '/cmdline', 'utf8').split('\0').includes(lockFile); } catch { return false; } });
  assert.ok(helper, 'helper found'); process.kill(Number(helper), 'SIGKILL'); const code = await new Promise((r) => h.on('close', r)); assert.equal(code, 10); assert.match(err, /LOCK LOST/);
});
test('N-L1: an orphaned agent (supervisor dead, child alive) keeps its claude-home: the normaliser only reports it', async () => {
  const m = /\$NormalizeRuntimeState = @'\r?\n([\s\S]*?)\r?\n'@/.exec(PS1); assert.ok(m); const home = mk(); const cred = path.join(home, 'hasm-local/agents/LW-O/claude-home/.credentials.json'); fs.mkdirSync(path.dirname(cred), { recursive: true }); fs.writeFileSync(cred, '{}');
  const child = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)'], { stdio: 'ignore', env: { ...process.env, HASM_AGENT_PACKAGE: 'LW-O' } }); await sleep(400);
  try { const r = cp.spawnSync('bash', [], { input: m[1], encoding: 'utf8', env: { PATH: process.env.PATH, HOME: home } }); assert.match(r.stdout, /NORMALIZED_OK/); assert.ok(fs.existsSync(cred), 'orphan claude-home untouched'); assert.match(r.stdout, /QUARANTINE_REPORT: hasm-local\/agents\/LW-O\/claude-home\/\.credentials\.json/); }
  finally { child.kill('SIGKILL'); }
});
test('N-M4/N-L6/N-L7/N-L8: LW-M6 editable contracts and add-only Program.cs are in the launcher; core pin fetches the exact ref; comment cites f32361de; docs name Program.cs ownership', () => {
  assert.match(PS1, /f32361de/); assert.doesNotMatch(PS1, /92f5973c/); assert.match(PS1, /REF_FETCH_FAILED/); assert.match(PS1, /--require-scope/); assert.match(PS1, /rescope/);
  assert.match(PS1, /finish-v2\.sh/); assert.doesNotMatch(PS1, /install -m 0644 [^\n]*finish\.sh:finish\.sh/);
  const doc = fs.readFileSync(path.resolve(__dirname, '..', '..', '..', 'docs/LOCAL-MULTI-AGENT.md'), 'utf8'); assert.match(doc, /Program\.cs/); assert.match(doc, /N-L5/);
});
test('LW-M6 started by the standalone launcher variant (claude/lw-m6-launch, no core) is a LEGACY agent: counted, protected, never signalled', async () => {
  const root = mk(); const variant = ['src/backend/Hasm.Api/Company/OperationalReportEndpoints*.cs', 'src/backend/Hasm.Api/Program.cs', 'src/backend/Hasm.Infrastructure/Reporting/*', 'docs/api-contracts/operational-reports.md'];
  const legacy = legacyConsole(root, 'LW-M6', false); kt(root, 'LW-M6', 'allowed', variant.join('\n') + '\n'); await sleep(300);
  try {
    const s = status(root); assert.equal(s.legacy.length, 1); assert.equal(s.legacy[0].package, 'LW-M6'); assert.equal(s.legacy[0].allowListKnown, true);
    const again = startAgent(root, 'LW-M6', psTable()['LW-M6'], ['--require-scope']); assert.equal(await again.done, 7);
    const other = startAgent(root, 'LW-X6', ['src/backend/Hasm.Infrastructure/Reporting/Foo*.cs']); assert.equal(await other.done, 5); assert.match(other.err, /running legacy agent LW-M6/);
    assert.ok(alive(legacy.pid), 'never signalled');
  } finally { legacy.kill('SIGKILL'); }
});

// ---------- review 3 ----------
const { execSync } = cp; const REPO = path.resolve(__dirname, '..', '..', '..');
function oldWorkspace(pkg, allowed) { // a workspace prepared by ORIGIN/MAIN's setup.sh (the earlier launcher): finish.sh, no .newonly/.deny/.addonly
  const t = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-old-')); ROOTS.push(t); const kit = path.join(t, 'oldkit'); fs.mkdirSync(kit);
  execSync('git archive origin/main scripts/ops/local-worker scripts/ops/local-sdk/console | tar -x -C ' + JSON.stringify(kit), { cwd: REPO, shell: '/bin/bash' });
  const origin = path.join(t, 'origin'); fs.mkdirSync(origin); const g = (cwd, ...a) => cp.execFileSync('git', a, { cwd, encoding: 'utf8' });
  g(origin, 'init', '-q', '-b', 'main'); g(origin, 'config', 'user.email', 'o@x.invalid'); g(origin, 'config', 'user.name', 'o');
  fs.mkdirSync(path.join(origin, 'tests/ops'), { recursive: true }); fs.mkdirSync(path.join(origin, 'src/a'), { recursive: true }); fs.writeFileSync(path.join(origin, 'tests/ops/old.test.js'), 'old\n'); fs.writeFileSync(path.join(origin, 'src/a/x.cs'), 'x\n'); fs.writeFileSync(path.join(origin, 'src/PermissionCatalog.cs'), 'p\n');
  g(origin, 'add', '.'); g(origin, 'commit', '-q', '-m', 'init'); const root = path.join(t, 'root');
  const r = cp.spawnSync('bash', [path.join(kit, 'scripts/ops/local-worker/setup.sh'), '--task', pkg, '--origin', origin, '--root', root, '--no-venv', ...allowed.flatMap((a) => ['--allowed', a])], { encoding: 'utf8', env: { ...process.env, HOME: t } });
  assert.equal(r.status, 0, r.stderr); fs.copyFileSync(path.join(REPO, 'scripts/ops/local-worker/finish.sh'), path.join(root, 'kit', 'finish-v2.sh')); // the kit refresh installs finish-v2.sh
  return { root, ws: path.join(root, pkg), g };
}
test('R3-H1: a workspace of the earlier setup.sh never keeps the old finish.sh: start refuses it; rescope repoints FINISH to finish-v2.sh; a tampered FINISH is refused again', async () => {
  const w = oldWorkspace('LW-OLD', ['src/a/*', 'tests/*', 'src/PermissionCatalog.cs']); const fin = path.join(w.ws, '.local-worker', 'FINISH'); const oldFinish = path.join(w.root, 'kit', 'finish.sh');
  assert.equal(fs.readFileSync(fin, 'utf8').trim(), oldFinish, 'built by the earlier launcher'); const oldHash = crypto.createHash('sha256').update(fs.readFileSync(oldFinish)).digest('hex');
  const args = ['--require-scope', '--newonly', 'tests/*'];
  let r = startAgent(w.root, 'LW-OLD', ['src/a/*', 'tests/*'], args); assert.equal(await r.done, 9); assert.match(r.err, /re-prepared/);
  const nar = cp.spawnSync('node', [CORE, 'rescope', '--root', w.root, '--package', 'LW-OLD', '--allowed', 'src/a/*', '--allowed', 'tests/*', '--newonly', 'tests/*'], { encoding: 'utf8' }); assert.equal(nar.status, 0, nar.stderr);
  assert.equal(fs.readFileSync(fin, 'utf8').trim(), path.join(w.root, 'kit', 'finish-v2.sh')); assert.equal(crypto.createHash('sha256').update(fs.readFileSync(oldFinish)).digest('hex'), oldHash, 'kit/finish.sh never touched');
  // the commit the earlier script would have exported is refused by the script the workspace now uses
  w.g(w.ws, 'checkout', '-q', 'local/LW-OLD'); fs.writeFileSync(path.join(w.ws, 'tests/ops/old.test.js'), 'changed\n'); w.g(w.ws, 'commit', '-qam', 'edit existing test');
  const fr = cp.spawnSync('bash', [fs.readFileSync(fin, 'utf8').trim(), '--dir', w.ws, '--transfer', path.join(w.root, 'tr')], { encoding: 'utf8' }); assert.equal(fr.status, 1); assert.match(fr.stderr, /new-files-only area/);
  w.g(w.ws, 'reset', '-q', '--hard', 'HEAD~1');
  const ok = startAgent(w.root, 'LW-OLD', ['src/a/*', 'tests/*'], args); await until(() => status(w.root).active === 1); core(w.root, 'stop', '--package', 'LW-OLD'); await ok.done;
  fs.writeFileSync(fin, oldFinish + '\n'); r = startAgent(w.root, 'LW-OLD', ['src/a/*', 'tests/*'], args); assert.equal(await r.done, 9); assert.match(r.err, /FINISH does not point to/);
});
test('L-6: rescope refuses (nothing changed) when commits already made fall outside the narrowed scope; L-4: --newonly must cover the new-files-only areas, --editable takes part in the overlap check', async () => {
  const w = oldWorkspace('LW-OLD', ['src/a/*', 'tests/*', 'src/PermissionCatalog.cs']); w.g(w.ws, 'checkout', '-q', 'local/LW-OLD'); fs.writeFileSync(path.join(w.ws, 'src/PermissionCatalog.cs'), 'edited\n'); w.g(w.ws, 'commit', '-qam', 'legacy work');
  const kitAllowed = path.join(w.root, 'kit/tasks/LW-OLD.allowed'); const before = fs.readFileSync(kitAllowed, 'utf8'); const finBefore = fs.readFileSync(path.join(w.ws, '.local-worker/FINISH'), 'utf8');
  const r = cp.spawnSync('node', [CORE, 'rescope', '--root', w.root, '--package', 'LW-OLD', '--allowed', 'src/a/*', '--allowed', 'tests/*', '--newonly', 'tests/*'], { encoding: 'utf8' }); assert.equal(r.status, 9); assert.match(r.stderr, /outside the narrowed scope \(e\.g\. src\/PermissionCatalog\.cs\).*earlier \/finish/);
  assert.equal(fs.readFileSync(kitAllowed, 'utf8'), before); assert.equal(fs.readFileSync(path.join(w.ws, '.local-worker/FINISH'), 'utf8'), finBefore);
  const root = mk(); const nc = startAgent(root, 'LW-NC', ['tests/x/*', 'src/n/*'], ['--require-scope', '--newonly', 'docs/other/*']); assert.equal(await nc.done, 9); assert.match(nc.err, /does not cover the new-files-only areas of tests\/x\/\*/);
  const a = startAgent(root, 'LW-E1', ['src/e/*', 'docs/api-contracts/*'], ['--editable', 'docs/api-contracts/same.md']); await until(() => status(root).active === 1);
  const b = startAgent(root, 'LW-E2', ['src/f/*', 'docs/api-contracts/same.md'], ['--editable', 'docs/api-contracts/same.md']); assert.equal(await b.done, 5); assert.match(b.err, /same\.md/);
  core(root, 'stop', '--package', 'LW-E1'); await a.done;
});
test('L-2: the normaliser treats a console of ANY version as live (shared ~/.claude report-only)', async () => {
  const m = /\$NormalizeRuntimeState = @'\r?\n([\s\S]*?)\r?\n'@/.exec(PS1); const home = mk(); const cred = path.join(home, '.claude/.credentials.json'); fs.mkdirSync(path.dirname(cred), { recursive: true }); fs.writeFileSync(cred, '{}');
  const c = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', path.join(home, 'hasm-local/kit/hasm_console_v12.py'), '--workdir', path.join(home, 'hasm-local/LW-X')], { stdio: 'ignore' }); await sleep(400);
  try { const r = cp.spawnSync('bash', [], { input: m[1], encoding: 'utf8', env: { PATH: process.env.PATH, HOME: home } }); assert.match(r.stdout, /live-agent=1/); assert.ok(fs.existsSync(cred)); } finally { c.kill('SIGKILL'); }
});
test('LW-M12: an agent started by the earlier launcher (4a7141b1, console with --autocontinue unlimited) is a LEGACY agent of the core: counted, protected, never signalled; the table has the package', async () => {
  const tbl = psTable(); assert.ok(tbl['LW-M12'] && tbl['LW-M12'].length > 40); assert.ok(tbl['LW-M12'].includes('docs/evidence/lw-m12/*')); assert.ok(!tbl['LW-M12'].some((g) => /PermissionCatalog|Program\.cs/.test(g)));
  const root = mk(); const ws = path.join(root, 'LW-M12'); fs.mkdirSync(ws, { recursive: true }); kt(root, 'LW-M12', 'allowed', tbl['LW-M12'].join('\n') + '\n');
  const legacy = cp.spawn('node', ['-e', 'setInterval(()=>{},1000)', '--', path.join(root, '.venv/bin/python'), path.join(root, 'kit/hasm_console_v07.py'), '--supervised', '--workdir', ws, '--autocontinue', 'unlimited'], { cwd: ws, stdio: 'ignore' }); await sleep(500);
  try {
    const s = status(root); assert.equal(s.legacy.length, 1); assert.equal(s.legacy[0].package, 'LW-M12'); assert.equal(s.legacy[0].workdir, ws); assert.equal(core(root, 'status', '--terminate-safe').status, 4);
    const same = startAgent(root, 'LW-M12', tbl['LW-M12'], ['--require-scope']); assert.equal(await same.done, 7);
    const other = startAgent(root, 'LW-Z', ['src/backend/Hasm.Api/Company/PrintEndpoints.cs']); assert.equal(await other.done, 5); assert.match(other.err, /running legacy agent LW-M12/);
    assert.ok(alive(legacy.pid));
  } finally { legacy.kill('SIGKILL'); }
});
test('L-1/L-5/L-6 docs: section 2 and 4 follow the code; no old launcher may run while an agent runs (named variants); the deny list is stated as implemented', () => {
  const doc = fs.readFileSync(path.join(REPO, 'docs/LOCAL-MULTI-AGENT.md'), 'utf8');
  assert.doesNotMatch(doc, /only when `multi-agent\.js status --count-active` is 0/); assert.doesNotMatch(doc, /A launch that overlaps is refused \(exit 5\)/);
  assert.match(doc, /AGENT_PROBE/); for (const sha of ['b684af16', '8dd5f1c3', '4a7141b1']) assert.match(doc, new RegExp(sha)); assert.match(doc, /terminates `?HASM-Worker`? on every launch/i); assert.match(doc, /PermissionCatalog\.cs.*(earlier \/finish|deliver)/s);
});
