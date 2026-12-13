'use strict';
// Teardown that survives SIGTERM/SIGINT/SIGHUP of the test runner (review NEW2-L4): functions registered here run once on normal exit AND when the runner is signalled (the validate driver's
// timeout sends SIGTERM). Every function must be idempotent and delete ONLY what this run created.
const fs = require('fs');
const path = require('path');
const fns = []; let ran = false;
// Processes of the reserved TEST uid range 59900-59999 (review R3-L4). Identity = pid + start time (clock ticks since boot, /proc/<pid>/stat field 22), so a recycled pid is never killed;
// `since` limits the kill to processes started after this runner (never a concurrent older run); the process group is killed too when it is not ours and its leader is in the range.
const TEST_UID_MIN = 59900, TEST_UID_MAX = 59999;
// F-08: a run only ever touches what IT created. The run id is created by the first process of the run (the validate driver or a test file) and inherited through the environment by every child:
// a process of the reserved uid range is "ours" when it descends from this process or carries our run id in its environment (readable by root). Anything else in that range belongs to ANOTHER
// run or user and is never signalled. Directories under /var/lib are recorded in a per-run ledger when they are created (tmpguard.js patches mkdtempSync); accounts that already existed when the run
// started are never removed.
const crypto = require('crypto');
const RUN_ID = process.env.HASM_LS_RUN || (process.env.HASM_LS_RUN = crypto.randomBytes(8).toString('hex'));
function ppidOf(pid) { try { const st = fs.readFileSync(`/proc/${pid}/stat`, 'utf8'); return Number(st.slice(st.lastIndexOf(')') + 2).split(' ')[1]); } catch (e) { return null; } }
// Review M2: a sandboxed step has a SCRUBBED environment (no run id) and, when its parent died, it is reparented away from us. A small tracker process (started by the first process of the run)
// therefore samples /proc every 250 ms and records the pid + start time of every process of the reserved uid range that descends from the run root or carries the run id; a later leaked process of
// this run is recognised through that ledger. A process that was never one of ours (another run, another user) is never recorded and never touched.
const TRACK_ROOT = Number(process.env.HASM_LS_TRACK_ROOT || 0);
const procLedger = () => (process.env.LSDK_TMPGUARD ? path.join(process.env.LSDK_TMPGUARD, 'process-ledger.jsonl') : null);
function descendsFrom(pid, root) { for (let p = pid, n = 0; p && p > 1 && n < 64; p = ppidOf(p), n += 1) if (p === root) return true; return false; }
function hasRunId(pid) { try { return fs.readFileSync(`/proc/${pid}/environ`, 'utf8').split('\0').includes(`HASM_LS_RUN=${RUN_ID}`); } catch (e) { return false; } }
function ledgerHas(pid) {
  const f = procLedger(); if (!f) return false; const i = procInfo(pid); if (!i) return false;
  try { return fs.readFileSync(f, 'utf8').split('\n').some((l) => { if (!l) return false; const x = JSON.parse(l); return x.pid === pid && x.start === i.start; }); } catch (e) { return false; }
}
function isOurs(pid) { return descendsFrom(pid, process.pid) || (TRACK_ROOT > 1 && descendsFrom(pid, TRACK_ROOT)) || hasRunId(pid) || ledgerHas(pid); }
function startTracker() {
  if (process.env.HASM_LS_TRACK_ROOT || !procLedger()) return null;
  process.env.HASM_LS_TRACK_ROOT = String(process.pid);
  const { spawn } = require('child_process');
  const c = spawn(process.execPath, [__filename, '--track', String(process.pid), procLedger(), RUN_ID], { stdio: 'ignore', detached: true, env: { PATH: process.env.PATH } }); c.unref();
  return c.pid;
}
function trackerMain(root, file, runId) {
  const seen = new Set();
  const tick = () => {
    if (!procInfo(root)) process.exit(0);                                          // the run root is gone: nothing left to track
    for (const n of fs.readdirSync('/proc')) {
      if (!/^\d+$/.test(n)) continue; const i = procInfo(n); if (!i || i.uid < TEST_UID_MIN || i.uid > TEST_UID_MAX) continue; const key = `${i.pid}:${i.start}`; if (seen.has(key)) continue;
      let mine = descendsFrom(i.pid, root); if (!mine) { try { mine = fs.readFileSync(`/proc/${i.pid}/environ`, 'utf8').split('\0').includes(`HASM_LS_RUN=${runId}`); } catch (e) { /* unreadable */ } }
      if (mine) { seen.add(key); try { fs.appendFileSync(file, JSON.stringify({ pid: i.pid, start: i.start }) + '\n'); } catch (e) { /* best effort */ } }
    }
  };
  setInterval(() => { try { tick(); } catch (e) { /* keep tracking */ } }, 250); tick();
}
if (require.main === module && process.argv[2] === '--track') trackerMain(Number(process.argv[3]), process.argv[4], process.argv[5]);
function procInfo(pid) {
  try {
    const st = fs.readFileSync(`/proc/${pid}/stat`, 'utf8'); const rest = st.slice(st.lastIndexOf(')') + 2).split(' ');          // rest[0] = state (field 3)
    const uid = Number((/^Uid:\s+(\d+)/m.exec(fs.readFileSync(`/proc/${pid}/status`, 'utf8')) || [])[1]);
    return { pid: Number(pid), uid, pgid: Number(rest[2]), start: Number(rest[19]), state: rest[0], cmd: fs.readFileSync(`/proc/${pid}/cmdline`, 'utf8').replace(/\0/g, ' ').slice(0, 80) };
  } catch (e) { return null; }
}
function inRange(since, wantOurs) {
  const out = [];
  for (const n of fs.readdirSync('/proc')) { if (!/^\d+$/.test(n)) continue; const i = procInfo(n); if (i && i.uid >= TEST_UID_MIN && i.uid <= TEST_UID_MAX && i.state !== 'Z' && i.start >= since && i.pid !== process.pid && isOurs(i.pid) === wantOurs) out.push(i); }
  return out;
}
const testProcesses = (since = 0) => inRange(since, true);          // processes of THIS run only
const foreignProcesses = (since = 0) => inRange(since, false);      // processes of other runs/users in the range: reported, never touched
function killTestProcesses(since = 0) {
  const own = procInfo(process.pid); const killed = [];
  for (let round = 0; round < 3; round += 1) {
    const list = testProcesses(since); if (!list.length) break;
    for (const i of list) {
      const again = procInfo(i.pid); if (!again || again.start !== i.start) continue;                      // identity re-check immediately before the signal
      try { if (own && i.pgid !== own.pgid && i.pgid > 1) { const lead = procInfo(i.pgid); if (lead && lead.uid >= TEST_UID_MIN && lead.uid <= TEST_UID_MAX && isOurs(lead.pid)) process.kill(-i.pgid, 'SIGKILL'); } process.kill(i.pid, 'SIGKILL'); killed.push(i.pid); } catch (e) { /* gone */ }
    }
  }
  return killed;
}
// Test FIXTURES a SIGKILLed run (no handler can run) can leave behind: accounts with the test-only names in the reserved uid range and the sandbox prefixes under /var/lib. Only these exact name
// patterns are touched; production names/uids (hasm-sdk, hasm-broker, hasm-pgtest, hasm-prefetch, 59870-59872) can never match.
const FIX_ACCOUNT = /^(lsdk[a-z]*|lsinst[a-z]*)$/; const FIX_DIR = /^hasm-(lsdk|lsad|lsin|lskit|lsdr)-/;
function fixtureResidue() {
  const { spawnSync } = require('child_process'); const out = { accounts: [], dirs: [] };
  for (const l of (spawnSync('/usr/bin/getent', ['passwd'], { encoding: 'utf8' }).stdout || '').split('\n')) { const f = l.split(':'); const uid = Number(f[2]); if (f[0] && uid >= TEST_UID_MIN && uid <= TEST_UID_MAX && FIX_ACCOUNT.test(f[0])) out.accounts.push(f[0]); }
  try { for (const n of fs.readdirSync('/var/lib')) if (FIX_DIR.test(n)) out.dirs.push(`/var/lib/${n}`); } catch (e) { /* none */ }
  return out;
}
// The per-run ledger of directories this run created (tmpguard.js appends to it) and the accounts that existed before the run started (never removed by a default scrub).
const ledgerFile = () => (process.env.LSDK_TMPGUARD ? path.join(process.env.LSDK_TMPGUARD, 'fixture-ledger.jsonl') : null);
function recordDir(d) { const f = ledgerFile(); if (f) { try { fs.appendFileSync(f, JSON.stringify({ dir: d }) + '\n'); } catch (e) { /* best effort */ } } }
function ledgerDirs() { const f = ledgerFile(); try { return fs.readFileSync(f, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l).dir); } catch (e) { return []; } }
if (process.env.HASM_LS_PRE_ACCOUNTS === undefined) { try { process.env.HASM_LS_PRE_ACCOUNTS = fixtureResidue().accounts.join(','); } catch (e) { process.env.HASM_LS_PRE_ACCOUNTS = ''; } }
const preAccounts = () => new Set(String(process.env.HASM_LS_PRE_ACCOUNTS || '').split(',').filter(Boolean));
function scrubFixtures(only) {      // `only` = { accounts: [...], dirs: [...] } restricts the scrub to exactly those names (explicit); the default scrub removes ONLY what this run created
  const { spawnSync } = require('child_process'); const r = fixtureResidue();
  if (!only) { const mine = new Set(ledgerDirs()); const pre = preAccounts(); r.dirs = r.dirs.filter((d) => mine.has(d)); r.accounts = r.accounts.filter((a) => !pre.has(a)); }
  if (only) { r.accounts = r.accounts.filter((a) => (only.accounts || []).includes(a)); r.dirs = r.dirs.filter((d) => (only.dirs || []).includes(d)); }
  for (const a of r.accounts) { spawnSync('/usr/sbin/userdel', [a]); spawnSync('/usr/sbin/groupdel', [a]); }
  for (const d of r.dirs) { try { const st = fs.lstatSync(d); if (st.isDirectory() && st.uid === 0) fs.rmSync(d, { recursive: true, force: true }); } catch (e) { /* best effort */ } }
  return r;
}
// ---- stale-run scrub (cancellation / SIGKILL recovery). Every run records an owner file (pid + start time + pre-existing accounts) in its private base directory (tmpguard.js). A run whose owner is
// GONE (pid absent or start time different) is dead: only the entries of ITS OWN ledgers are removed (fixture directories recorded in fixture-ledger.jsonl, test-uid processes recorded in
// process-ledger.jsonl, the base directory). Live runs are never touched. Fixture accounts (test-only names in the reserved uid range) are removed only when NO run is alive and only those absent from
// the pre-existing set of a dead run; production names and uids can never match FIX_ACCOUNT. `opts` is injectable for tests: { tmpRoot, varLib, accounts:false }.
function writeOwner(base) { try { fs.writeFileSync(path.join(base, 'owner.json'), JSON.stringify({ pid: process.pid, start: (procInfo(process.pid) || {}).start || 0, run: RUN_ID, pre_accounts: [...preAccounts()] })); } catch (e) { /* best effort */ } }
function scrubStale(opts = {}) {
  const os = require('os'); const tmpRoot = opts.tmpRoot || process.env.LSDK_TMP_ROOT || os.tmpdir(); const varLib = opts.varLib || process.env.LSDK_VARLIB || '/var/lib'; const me = process.getuid ? process.getuid() : -1;
  const rep = { dead_runs: [], live_runs: 0, dirs: [], processes: [], accounts: [] }; const pres = [];
  let names = []; try { names = fs.readdirSync(tmpRoot).filter((n) => /^lsrun-/.test(n)); } catch (e) { return rep; }
  for (const n of names) {
    const base = path.join(tmpRoot, n); let o; try { const st = fs.lstatSync(base); if (!st.isDirectory() || st.uid !== me) continue; o = JSON.parse(fs.readFileSync(path.join(base, 'owner.json'), 'utf8')); } catch (e) { continue; }
    const cur = procInfo(o.pid); if (cur && cur.start === o.start && cur.state !== 'Z') { rep.live_runs += 1; continue; }
    rep.dead_runs.push(n); pres.push(new Set(o.pre_accounts || []));
    const lines = (f) => { try { return fs.readFileSync(path.join(base, f), 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l)); } catch (e) { return []; } };
    for (const e of lines('process-ledger.jsonl')) { const i = procInfo(e.pid); if (i && i.start === e.start && i.uid >= TEST_UID_MIN && i.uid <= TEST_UID_MAX && i.state !== 'Z') { try { process.kill(i.pid, 'SIGKILL'); rep.processes.push(i.pid); } catch (x) { /* gone */ } } }
    for (const e of lines('fixture-ledger.jsonl')) {
      const d = e.dir; if (typeof d !== 'string' || path.dirname(d) !== varLib || !FIX_DIR.test(path.basename(d))) continue;   // only the exact fixture prefixes directly under var/lib
      try { const st = fs.lstatSync(d); if (st.isDirectory() && st.uid === me) { fs.rmSync(d, { recursive: true, force: true }); rep.dirs.push(d); } } catch (x) { /* already gone */ }
    }
    try { fs.rmSync(base, { recursive: true, force: true }); } catch (x) { /* best effort */ }
  }
  if (opts.accounts !== false && process.env.LSDK_SCRUB_ACCOUNTS !== '0' && me === 0 && rep.dead_runs.length && !rep.live_runs) {
    const { spawnSync } = require('child_process');
    for (const a of fixtureResidue().accounts) if (pres.some((p) => !p.has(a))) { spawnSync('/usr/sbin/userdel', [a]); spawnSync('/usr/sbin/groupdel', [a]); rep.accounts.push(a); }
  }
  return rep;
}
if (require.main === module && process.argv[2] === '--scrub-stale') { const r = scrubStale(); process.stdout.write(`${JSON.stringify(r)}\n`); process.exitCode = 0; }
const STARTED = (procInfo(process.pid) || {}).start || 0;
function runAll() { if (ran) return; ran = true; try { killTestProcesses(STARTED); } catch (e) { /* best effort */ } for (const f of fns.splice(0).reverse()) { try { f(); } catch (e) { /* best effort */ } } }
process.on('exit', runAll);
for (const sg of ['SIGTERM', 'SIGINT', 'SIGHUP']) process.on(sg, () => { runAll(); process.exit(143); });
module.exports = { RUN_ID, scrubStale, writeOwner, isOurs, startTracker, recordDir, foreignProcesses, onExit: (f) => { ran = false; fns.push(f); }, runAll, testProcesses, killTestProcesses, fixtureResidue, scrubFixtures, TEST_UID_MIN, TEST_UID_MAX };
