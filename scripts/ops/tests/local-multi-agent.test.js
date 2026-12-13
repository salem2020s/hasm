'use strict';
// Multi-agent core (scripts/ops/local-worker/multi-agent.js): real processes, four simulated concurrent slots. The PowerShell launcher is NOT VERIFIED here (no pwsh).
const test = require('node:test'); const assert = require('node:assert/strict');
const cp = require('node:child_process'); const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const crypto = require('node:crypto');
const CORE = path.resolve(__dirname, '..', 'local-worker', 'multi-agent.js');
const PS1 = fs.readFileSync(path.resolve(__dirname, '..', 'local-worker', 'Setup-HasmWorker.ps1'), 'utf8');
const mk = () => fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-multi-'));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const HOLD = ['node', '-e', 'setInterval(()=>{},1000)'];
function startAgent(root, pkg, allowed, extra = [], cmd = HOLD) {
  const p = cp.spawn('node', [CORE, 'start', '--root', root, '--package', pkg, ...extra, ...allowed.flatMap((a) => ['--allowed', a]), '--', ...cmd], { stdio: ['ignore', 'pipe', 'pipe'] });
  const r = { p, err: '', done: new Promise((res) => p.on('close', (c) => res(c))) }; p.stderr.on('data', (d) => { r.err += d; }); return r;
}
const core = (root, ...a) => cp.spawnSync('node', [CORE, ...a, '--root', root], { encoding: 'utf8' });
const status = (root) => JSON.parse(core(root, 'status', '--json').stdout);
async function until(fn, ms = 8000) { const t = Date.now(); for (;;) { if (fn()) return; if (Date.now() - t > ms) throw new Error('timeout'); await sleep(50); } }
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
const hashTree = (d) => { const o = {}; const w = (x) => { for (const n of fs.readdirSync(x, { withFileTypes: true })) { const f = path.join(x, n.name); if (n.isDirectory()) w(f); else o[f] = crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex'); } }; w(d); return o; };

test('glob overlap rules', () => {
  const { globsOverlap } = require(CORE);
  assert.ok(globsOverlap('src/a/Reporting/*', 'src/a/Reporting/X*.cs'));
  assert.ok(globsOverlap('src/a/*', 'src/a/b/c.cs'));
  assert.ok(!globsOverlap('src/a/Sales/CreditLimitSeam.cs', 'src/a/Sales/SalesDocumentService.cs'));
  assert.ok(!globsOverlap('src/a/Recurring/*', 'src/a/Updates/*'));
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

test('overlap with an active package and with section (l) is refused at launch', async () => {
  const root = mk(); const coord = path.join(root, 'COORD.md');
  fs.writeFileSync(coord, '## (l) x\n| Phase | Owner | Code areas | Package | State |\n|---|---|---|---|---|\n| p | Claude Local | `src/Updates/*` | LW-M1 | RESERVED |\n| q | Claude Local | `src/Old/*` | LW-M9 | RELEASED |\n\n## (m) next\n| p | o | `src/Other/*` | LW-ZZ | RESERVED |\n');
  const a = startAgent(root, 'LW-M2', ['src/Sales/*']); await until(() => status(root).active === 1);
  const b = startAgent(root, 'LW-M3', ['src/Sales/Doc*.cs']); assert.equal(await b.done, 5); assert.match(b.err, /overlaps src\/Sales\/\* of active package LW-M2/);
  const c = startAgent(root, 'LW-M3', ['src/Updates/Apply*.cs'], ['--coordination', coord]); assert.equal(await c.done, 5); assert.match(c.err, /reserved for LW-M1/);
  const d = startAgent(root, 'LW-M3', ['src/Old/*', 'src/Other/*'], ['--coordination', coord]); await until(() => status(root).active === 2); // released row and later section do not reserve
  const dry = core(root, 'overlap', '--allowed', 'src/Sales/x.cs'); assert.equal(dry.status, 5);
  core(root, 'stop', '--package', 'LW-M2'); core(root, 'stop', '--package', 'LW-M3'); await Promise.all([a.done, d.done]);
});

test('simultaneous starts with overlapping files: exactly one wins (no check-then-act gap)', async () => {
  const root = mk(); const rs = ['LW-1', 'LW-2', 'LW-3', 'LW-4'].map((p) => startAgent(root, p, ['same/area/*']));
  await sleep(1500); const codes = []; for (const r of rs) if (r.p.exitCode !== null) codes.push(r.p.exitCode);
  assert.equal(status(root).active, 1); assert.deepEqual(codes, [5, 5, 5]);
  for (const a of status(root).agents.filter((x) => x.active)) core(root, 'stop', '--package', a.package); await Promise.all(rs.map((r) => r.done));
});

test('a crash (SIGKILL) of one slot does not affect the others; the crashed package restarts only after its orphan is gone, taking over the stale locks', async () => {
  const root = mk(); const ag = [1, 2, 3, 4].map((i) => startAgent(root, 'LW-C' + i, ['c/' + i + '/*']));
  await until(() => status(root).active === 4 && status(root).agents.every((a) => a.childPid));
  const s = status(root); const victim = s.agents.find((a) => a.package === 'LW-C2');
  process.kill(victim.pid, 'SIGKILL'); await until(() => status(root).active === 3);
  assert.ok(s.agents.filter((a) => a !== victim).every((a) => alive(a.pid) && alive(a.childPid)), 'other slots and their agents unaffected');
  const early = startAgent(root, 'LW-C2', ['c/2/*']); assert.equal(await early.done, 6, 'orphan still running: refused, never killed'); assert.ok(alive(victim.childPid));
  process.kill(victim.childPid, 'SIGTERM'); await until(() => !alive(victim.childPid));
  const again = startAgent(root, 'LW-C2', ['c/2/*']); await until(() => status(root).active === 4);
  assert.ok(status(root).agents.find((a) => a.package === 'LW-C2').active);
  for (const i of [1, 2, 3, 4]) core(root, 'stop', '--package', 'LW-C' + i); await Promise.all([ag[0].done, ag[2].done, ag[3].done, again.done]);
});

test('heavy-build and pg mutexes serialize four concurrent holders; a crashed holder does not block the queue', async () => {
  const root = mk(); const log = path.join(root, 'order.log');
  const job = `const fs=require('fs');fs.appendFileSync(${JSON.stringify(log)},'S '+Date.now()+'\\n');setTimeout(()=>{fs.appendFileSync(${JSON.stringify(log)},'E '+Date.now()+'\\n')},300)`;
  const rs = [1, 2, 3, 4].map(() => cp.spawn('node', [CORE, 'with-lock', '--kind', 'heavy', '--root', root, '--package', 'x', '--', 'node', '-e', job], { stdio: 'ignore' }));
  await Promise.all(rs.map((r) => new Promise((res) => r.on('close', res))));
  const ev = fs.readFileSync(log, 'utf8').trim().split('\n').map((l) => l.split(' ')); assert.equal(ev.length, 8);
  assert.deepEqual(ev.map((e) => e[0]), ['S', 'E', 'S', 'E', 'S', 'E', 'S', 'E'], 'strictly one holder at a time');
  const hold = cp.spawn('node', [CORE, 'with-lock', '--kind', 'pg', '--root', root, '--', 'node', '-e', `require('fs').writeFileSync(${JSON.stringify(path.join(root, 'holder.pid'))},String(process.pid));setInterval(()=>{},1000)`], { stdio: 'ignore' });
  await until(() => fs.existsSync(path.join(root, 'holder.pid'))); hold.kill('SIGKILL'); process.kill(Number(fs.readFileSync(path.join(root, 'holder.pid'), 'utf8')), 'SIGKILL'); // own test processes only
  const next = cp.spawnSync('node', [CORE, 'with-lock', '--kind', 'pg', '--root', root, '--', 'node', '-e', '0'], { encoding: 'utf8', timeout: 10000 });
  assert.equal(next.status, 0, 'stale lock of a killed holder is taken over');
});

test('launcher: no unconditional terminate of the shared distro; slot/package handling and status present (static; NOT VERIFIED on Windows)', () => {
  assert.match(PS1, /\[ValidateRange\(0, 4\)\]\[int\]\$AgentSlot/);
  assert.match(PS1, /\[switch\]\$Status/);
  assert.doesNotMatch(PS1.replace(/#.*$/gm, ''), /--terminate \$Worker \| Out-Null\s*\n\s*Normalize-Runtime/, 'the old unconditional terminate is gone');
  assert.match(PS1, /multi-agent\.js/);
  assert.match(PS1, /state-' \+ \$Package/);
});
