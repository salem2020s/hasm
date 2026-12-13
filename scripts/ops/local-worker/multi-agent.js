#!/usr/bin/env node
'use strict';
// HASM-Worker multi-agent core (docs/LOCAL-MULTI-AGENT.md): up to 4 concurrently active Claude Local agents, one per slot.
// Linux/WSL, no dependency, no network, no credential. Every shared runtime file is created atomically (link/rename) and never overwritten;
// a process is only ever signalled when it is the recorded child of the caller's own slot (never by name, never another slot).
//   multi-agent.js start --package P [--slot 0..4] --allowed GLOB... [--root R] [--coordination FILE] [--] CMD ARGS...
//   multi-agent.js status [--root R] [--json|--count-active]
//   multi-agent.js stop --package P [--root R]            (SIGTERM to that agent's recorded child only)
//   multi-agent.js with-lock --kind heavy|pg [--root R] [--slot N] [--] CMD ARGS...   (global mutex; FIFO-ish by polling)
//   multi-agent.js overlap --allowed GLOB... [--package P] [--root R] [--coordination FILE]   (dry-run of the launch check)
// Exit: child's code | 2 usage | 3 no free slot | 4 package already active | 5 file-ownership overlap | 6 orphan of this package still running.
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const cp = require('node:child_process');
const MAX_SLOTS = 4;
const PG_PORT_BASE = 5440; // slot N -> 5440+N (isolated range, never 5432); see docs section 6
const die = (m, c = 2) => { process.stderr.write('multi-agent: ' + m + '\n'); process.exit(c); };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function procStart(pid) { // field 22 of /proc/<pid>/stat; distinguishes a recycled pid
  try { const s = fs.readFileSync('/proc/' + pid + '/stat', 'utf8'); const f = s.slice(s.lastIndexOf(')') + 2).split(' '); return f[0] === 'Z' || f[0] === 'X' ? null : (f[19] || null); } catch { return null; }
}
const alive = (i) => !!i && Number.isInteger(i.pid) && procStart(i.pid) !== null && procStart(i.pid) === i.start;
function readJson(f) { try { return JSON.parse(fs.readFileSync(f, 'utf8')); } catch { return null; } }
function writeAtomic(f, obj) { const t = f + '.tmp.' + process.pid + '.' + Math.random().toString(36).slice(2); fs.writeFileSync(t, JSON.stringify(obj, null, 1)); fs.renameSync(t, f); }

// Lock = a file created complete by link(2) (EEXIST if held). Stale (holder dead or pid recycled) locks are renamed away, never unlinked blindly.
async function acquire(file, meta, waitMs) {
  const me = { pid: process.pid, start: procStart(process.pid), token: Math.random().toString(36).slice(2) + Date.now(), ...meta };
  const deadline = Date.now() + waitMs;
  for (;;) {
    const tmp = file + '.new.' + process.pid + '.' + Math.random().toString(36).slice(2);
    fs.writeFileSync(tmp, JSON.stringify(me));
    try { fs.linkSync(tmp, file); fs.unlinkSync(tmp); return me; } catch (e) { fs.unlinkSync(tmp); if (e.code !== 'EEXIST') throw e; }
    const cur = readJson(file);
    if (!cur || !alive(cur)) { try { fs.renameSync(file, file + '.stale.' + process.pid + '.' + Date.now()); } catch { /* another process took it over */ } continue; }
    if (Date.now() >= deadline) return null;
    await sleep(100 + Math.floor(Math.random() * 100));
  }
}
function release(file, me) { const cur = readJson(file); if (cur && cur.token === me.token) { try { fs.unlinkSync(file); } catch { /* gone */ } } }

// Two allow-list globs may touch the same file when one literal prefix (before the first wildcard) is a prefix of the other ('*' crosses '/', as in finish.sh).
const prefix = (g) => { const m = g.search(/[*?[]/); return m < 0 ? g : g.slice(0, m); };
const globsOverlap = (a, b) => { const x = prefix(a), y = prefix(b); return a === b || x.startsWith(y) || y.startsWith(x); };
function findOverlap(mine, theirs) { for (const a of mine) for (const b of theirs) if (globsOverlap(a, b)) return [a, b]; return null; }

// docs/COORDINATION.md section (l): | Phase | Owner | Code areas (backticked globs) | Package | State |; rows of OTHER packages that are not released reserve their areas.
function coordinationAreas(file, pkg) {
  const out = []; if (!file) return out; let txt; try { txt = fs.readFileSync(file, 'utf8'); } catch { return out; }
  const i = txt.indexOf('## (l)'); if (i < 0) return out;
  const rest = txt.slice(i + 6); const j = rest.search(/\n## /); const sec = j < 0 ? rest : rest.slice(0, j);
  for (const row of sec.split('\n')) {
    const c = row.split('|').map((s) => s.trim()); if (c.length < 7 || !/^LW-|^[A-Z]{2,}-/.test(c[4] || '')) continue;
    if (c[4] === pkg || /RELEASED|MERGED|DONE/i.test(c[5])) continue;
    for (const m of c[3].matchAll(/`([^`]+)`/g)) out.push({ pkg: c[4], glob: m[1].trim() });
  }
  return out;
}
const dirs = (root) => ({ root, locks: path.join(root, 'locks'), agents: path.join(root, 'agents') });
function activeAgents(root) {
  const d = dirs(root); const res = [];
  let names = []; try { names = fs.readdirSync(d.agents); } catch { return res; }
  for (const n of names) {
    const info = readJson(path.join(d.agents, n, 'agent.json')); if (!info) continue;
    const lock = readJson(path.join(d.locks, 'pkg-' + n + '.lock'));
    res.push({ ...info, active: alive(lock), childAlive: !!info.child && procStart(info.child.pid) === info.child.start });
  }
  return res;
}
function parse(argv) {
  const o = { allowed: [], cmd: [] };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--') { o.cmd = argv.slice(i + 1); break; }
    const v = () => { if (i + 1 >= argv.length) die('missing value for ' + a); return argv[++i]; };
    if (a === '--root') o.root = v(); else if (a === '--package') o.package = v(); else if (a === '--slot') o.slot = Number(v());
    else if (a === '--allowed') o.allowed.push(v()); else if (a === '--coordination') o.coordination = v(); else if (a === '--kind') o.kind = v();
    else if (a === '--json') o.json = true; else if (a === '--count-active') o.count = true; else die('unknown argument: ' + a);
  }
  o.root = path.resolve(o.root || process.env.HASM_LOCAL_ROOT || path.join(os.homedir(), 'hasm-local'));
  if (o.package !== undefined && !/^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$/.test(o.package)) die('--package must match [A-Za-z0-9][A-Za-z0-9._-]{0,48}');
  if (o.slot !== undefined && !(Number.isInteger(o.slot) && o.slot >= 0 && o.slot <= MAX_SLOTS)) die('--slot must be 0 (auto) or 1..' + MAX_SLOTS);
  for (const g of o.allowed) if (!g || g[0] === '/' || g.includes('..')) die('unsafe allowed glob: ' + g);
  return o;
}
// overlap of `mine` against every other ACTIVE package and the coordination register; returns null or a description
function checkOverlap(o) {
  for (const a of activeAgents(o.root)) { if (a.package === o.package || !a.active) continue; const h = findOverlap(o.allowed, a.allowed || []); if (h) return `${h[0]} overlaps ${h[1]} of active package ${a.package}`; }
  for (const r of coordinationAreas(o.coordination, o.package)) { const h = findOverlap(o.allowed, [r.glob]); if (h) return `${h[0]} overlaps ${r.glob} reserved for ${r.pkg} in section (l)`; }
  return null;
}

async function start(o) {
  if (!o.package) die('--package is required'); if (!o.allowed.length) die('at least one --allowed glob is required'); if (!o.cmd.length) die('a command after -- is required');
  const d = dirs(o.root); fs.mkdirSync(d.locks, { recursive: true, mode: 0o700 }); fs.mkdirSync(d.agents, { recursive: true, mode: 0o700 });
  const A = path.join(d.agents, o.package);
  // 1. package lock (one live agent per package), then orphan check, then slot lock
  const pkgFile = path.join(d.locks, 'pkg-' + o.package + '.lock');
  const pkgLock = await acquire(pkgFile, { package: o.package }, 0); if (!pkgLock) die('package ' + o.package + ' is already active', 4);
  let slotLock = null, slotFile = null;
  const undo = () => { if (slotLock) release(slotFile, slotLock); release(pkgFile, pkgLock); };
  const prev = readJson(path.join(A, 'agent.json'));
  if (prev && prev.child && procStart(prev.child.pid) === prev.child.start) { undo(); die('an earlier process of ' + o.package + ' (pid ' + prev.child.pid + ') is still running; it is never killed by a start', 6); }
  const wanted = o.slot ? [o.slot] : [1, 2, 3, 4];
  for (const s of wanted) { const f = path.join(d.locks, 'slot-' + s + '.lock'); const l = await acquire(f, { package: o.package, slot: s }, 0); if (l) { slotLock = l; slotFile = f; o.slot = s; break; } }
  if (!slotLock) { undo(); die('no free agent slot (maximum ' + MAX_SLOTS + ' concurrent agents)', 3); }
  // 2. the overlap check and the registry write are one critical section (no time-of-check/time-of-use gap between two concurrent starts)
  const regFile = path.join(d.locks, 'registry.lock'); const reg = await acquire(regFile, { op: 'register' }, 30000);
  if (!reg) { undo(); die('registry lock busy'); }
  const ov = checkOverlap(o);
  if (ov) { release(regFile, reg); undo(); die('REFUSED: allowed files overlap an active or reserved package: ' + ov, 5); }
  for (const sub of ['state', 'logs', 'outbox', 'evidence', 'claude-home', 'tmp', 'pg']) fs.mkdirSync(path.join(A, sub), { recursive: true, mode: 0o700 });
  const info = { schema: 'hasm-agent/1', package: o.package, slot: o.slot, pid: process.pid, start: procStart(process.pid), allowed: o.allowed,
    workspace: path.join(o.root, o.package), dir: A, pgPort: PG_PORT_BASE + o.slot, startedAt: new Date().toISOString(), child: null, state: 'starting' };
  writeAtomic(path.join(A, 'agent.json'), info); release(regFile, reg);
  // 3. run the agent with its own environment; only this child is ever signalled
  const env = { ...process.env, HASM_LOCAL_ROOT: o.root, HASM_AGENT_SLOT: String(o.slot), HASM_AGENT_PACKAGE: o.package, HASM_AGENT_DIR: A, HASM_OUTBOX: path.join(A, 'outbox'),
    CLAUDE_CONFIG_DIR: path.join(A, 'claude-home'), HASM_ISO_TMP: path.join(A, 'tmp'), HASM_PG_PORT: String(info.pgPort), HASM_LOCK_DIR: d.locks };
  const child = cp.spawn(o.cmd[0], o.cmd.slice(1), { stdio: 'inherit', env });
  child.on('error', (e) => { process.stderr.write('multi-agent: cannot start: ' + e.message + '\n'); });
  await new Promise((r) => child.once('spawn', r).once('error', r));
  if (child.pid) { info.child = { pid: child.pid, start: procStart(child.pid) }; info.state = 'running'; writeAtomic(path.join(A, 'agent.json'), info); }
  for (const sg of ['SIGTERM', 'SIGINT']) process.on(sg, () => { try { child.kill(sg); } catch { /* exited */ } });
  const code = await new Promise((r) => child.once('close', (c, s) => r(c === null ? 128 + (os.constants.signals[s] || 0) : c)));
  info.state = 'exited'; info.exitCode = code; info.child = null; info.endedAt = new Date().toISOString(); writeAtomic(path.join(A, 'agent.json'), info);
  undo(); process.exit(code);
}
function status(o) {
  const ag = activeAgents(o.root); const act = ag.filter((a) => a.active);
  if (o.count) { console.log(String(act.length)); return; }
  const holder = (k) => { const l = readJson(path.join(dirs(o.root).locks, k + '.lock')); return l && alive(l) ? { package: l.package || null, slot: l.slot || null, pid: l.pid } : null; };
  const out = { max: MAX_SLOTS, active: act.length, agents: ag.map((a) => ({ package: a.package, slot: a.slot, active: a.active, state: a.state, pid: a.pid, childPid: a.child ? a.child.pid : null, pgPort: a.pgPort, workspace: a.workspace, startedAt: a.startedAt })),
    heavyBuild: holder('heavy'), pgRun: holder('pg') };
  if (o.json) { console.log(JSON.stringify(out, null, 1)); return; }
  console.log(`agents active: ${out.active}/${MAX_SLOTS}   heavy-build: ${out.heavyBuild ? 'held by ' + out.heavyBuild.package : 'free'}   pg-run: ${out.pgRun ? 'held by ' + out.pgRun.package : 'free'}`);
  for (const a of out.agents) console.log(`  slot ${a.slot}  ${a.package.padEnd(12)} ${a.active ? 'ACTIVE ' : 'inactive'} state=${a.state} pid=${a.pid} child=${a.childPid} pg-port=${a.pgPort}`);
}
function stop(o) {
  if (!o.package) die('--package is required'); const info = readJson(path.join(dirs(o.root).agents, o.package, 'agent.json'));
  if (!info || !info.child || procStart(info.child.pid) !== info.child.start) die('no running child recorded for ' + o.package, 1);
  process.kill(info.child.pid, 'SIGTERM'); console.log('SIGTERM sent to the recorded child pid ' + info.child.pid + ' of ' + o.package);
}
async function withLock(o) {
  if (!['heavy', 'pg'].includes(o.kind)) die('--kind must be heavy or pg'); if (!o.cmd.length) die('a command after -- is required');
  const d = dirs(o.root); fs.mkdirSync(d.locks, { recursive: true, mode: 0o700 });
  const f = path.join(d.locks, o.kind + '.lock'); const t0 = Date.now();
  const l = await acquire(f, { kind: o.kind, package: process.env.HASM_AGENT_PACKAGE || o.package || null, slot: Number(process.env.HASM_AGENT_SLOT || o.slot || 0) }, 24 * 3600 * 1000);
  if (!l) die('could not acquire the ' + o.kind + ' mutex');
  process.stderr.write(`multi-agent: ${o.kind} mutex acquired after ${Date.now() - t0} ms\n`);
  const child = cp.spawn(o.cmd[0], o.cmd.slice(1), { stdio: 'inherit' });
  for (const sg of ['SIGTERM', 'SIGINT']) process.on(sg, () => { try { child.kill(sg); } catch { /* exited */ } });
  const code = await new Promise((r) => child.once('close', (c, s) => r(c === null ? 128 + (os.constants.signals[s] || 0) : c)));
  release(f, l); process.exit(code);
}
async function main() {
  const [cmd, ...rest] = process.argv.slice(2); const o = parse(rest);
  switch (cmd) {
    case 'start': return start(o);
    case 'status': case 'list': return status(o);
    case 'stop': return stop(o);
    case 'with-lock': return withLock(o);
    case 'overlap': { if (!o.allowed.length) die('--allowed is required'); const r = checkOverlap(o); if (r) die('REFUSED: ' + r, 5); console.log('NO_OVERLAP'); return undefined; }
    default: die('usage: multi-agent.js start|status|stop|with-lock|overlap ... (see the header)');
  }
  return undefined;
}
if (require.main === module) main().catch((e) => die(e.stack || String(e), 1));
module.exports = { globsOverlap, findOverlap, coordinationAreas, procStart, alive, acquire, release, MAX_SLOTS };
