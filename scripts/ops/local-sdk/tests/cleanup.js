'use strict';
// Teardown that survives SIGTERM/SIGINT/SIGHUP of the test runner (review NEW2-L4): functions registered here run once on normal exit AND when the runner is signalled (the validate driver's
// timeout sends SIGTERM). Every function must be idempotent and delete ONLY what this run created.
const fs = require('fs');
const fns = []; let ran = false;
// Processes of the reserved TEST uid range 59900-59999 (review R3-L4). Identity = pid + start time (clock ticks since boot, /proc/<pid>/stat field 22), so a recycled pid is never killed;
// `since` limits the kill to processes started after this runner (never a concurrent older run); the process group is killed too when it is not ours and its leader is in the range.
const TEST_UID_MIN = 59900, TEST_UID_MAX = 59999;
function procInfo(pid) {
  try {
    const st = fs.readFileSync(`/proc/${pid}/stat`, 'utf8'); const rest = st.slice(st.lastIndexOf(')') + 2).split(' ');          // rest[0] = state (field 3)
    const uid = Number((/^Uid:\s+(\d+)/m.exec(fs.readFileSync(`/proc/${pid}/status`, 'utf8')) || [])[1]);
    return { pid: Number(pid), uid, pgid: Number(rest[2]), start: Number(rest[19]), state: rest[0], cmd: fs.readFileSync(`/proc/${pid}/cmdline`, 'utf8').replace(/\0/g, ' ').slice(0, 80) };
  } catch (e) { return null; }
}
function testProcesses(since = 0) {
  const out = [];
  for (const n of fs.readdirSync('/proc')) { if (!/^\d+$/.test(n)) continue; const i = procInfo(n); if (i && i.uid >= TEST_UID_MIN && i.uid <= TEST_UID_MAX && i.state !== 'Z' && i.start >= since && i.pid !== process.pid) out.push(i); }
  return out;
}
function killTestProcesses(since = 0) {
  const own = procInfo(process.pid); const killed = [];
  for (let round = 0; round < 3; round += 1) {
    const list = testProcesses(since); if (!list.length) break;
    for (const i of list) {
      const again = procInfo(i.pid); if (!again || again.start !== i.start) continue;                      // identity re-check immediately before the signal
      try { if (own && i.pgid !== own.pgid && i.pgid > 1) { const lead = procInfo(i.pgid); if (lead && lead.uid >= TEST_UID_MIN && lead.uid <= TEST_UID_MAX) process.kill(-i.pgid, 'SIGKILL'); } process.kill(i.pid, 'SIGKILL'); killed.push(i.pid); } catch (e) { /* gone */ }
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
function scrubFixtures(only) {      // `only` = { accounts: [...], dirs: [...] } restricts the scrub (used by tests that must not touch their own live fixtures)
  const { spawnSync } = require('child_process'); const r = fixtureResidue();
  if (only) { r.accounts = r.accounts.filter((a) => (only.accounts || []).includes(a)); r.dirs = r.dirs.filter((d) => (only.dirs || []).includes(d)); }
  for (const a of r.accounts) { spawnSync('/usr/sbin/userdel', [a]); spawnSync('/usr/sbin/groupdel', [a]); }
  for (const d of r.dirs) { try { const st = fs.lstatSync(d); if (st.isDirectory() && st.uid === 0) fs.rmSync(d, { recursive: true, force: true }); } catch (e) { /* best effort */ } }
  return r;
}
const STARTED = (procInfo(process.pid) || {}).start || 0;
function runAll() { if (ran) return; ran = true; try { killTestProcesses(STARTED); } catch (e) { /* best effort */ } for (const f of fns.splice(0).reverse()) { try { f(); } catch (e) { /* best effort */ } } }
process.on('exit', runAll);
for (const sg of ['SIGTERM', 'SIGINT', 'SIGHUP']) process.on(sg, () => { runAll(); process.exit(143); });
module.exports = { onExit: (f) => { ran = false; fns.push(f); }, runAll, testProcesses, killTestProcesses, fixtureResidue, scrubFixtures, TEST_UID_MIN, TEST_UID_MAX };
