'use strict';
// Live per-suite progress of the validation driver (item D). Lines go to STDERR (stdout stays the machine-readable JSON summary, the final table is unchanged: no gate semantics here):
//   [HH:MM:SS +elapsed] START <suite>
//   [HH:MM:SS +elapsed] PASS|FAIL|NOT_VERIFIED|SKIPPED <suite> (pass N, fail N, skipped N, <duration>)
//   [HH:MM:SS +elapsed] still running: <suite>, elapsed N s          (every 30 s, from a small helper process because the driver blocks in spawnSync)
// ASCII only; written with a single synchronous write per line so wsl.exe relays each line immediately.
const fs = require('fs');
const path = require('path');
const T0 = Number(process.env.HASM_PROGRESS_T0 || Date.now()); process.env.HASM_PROGRESS_T0 = String(T0);
const pad = (n) => String(n).padStart(2, '0');
function fmtDur(ms) { const s = Math.max(0, Math.round(ms / 1000)); const m = Math.floor(s / 60); const h = Math.floor(m / 60); return h ? `${h}h${pad(m % 60)}m${pad(s % 60)}s` : (m ? `${m}m${pad(s % 60)}s` : `${s}s`); }
function stamp(now = Date.now()) { const d = new Date(now); return `[${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())} +${fmtDur(now - T0)}]`; }
function line(text, now = Date.now()) { return `${stamp(now)} ${text}\n`; }
const stateFile = () => (process.env.LSDK_TMPGUARD ? path.join(process.env.LSDK_TMPGUARD, 'progress-state.json') : null);
let current = null;
function emit(s) { try { fs.writeSync(2, s); } catch (e) { /* stderr closed */ } }
function start(name) { current = { name, at: Date.now() }; emit(line(`START ${name}`)); const f = stateFile(); if (f) { try { fs.writeFileSync(f, JSON.stringify({ suite: name, at: current.at })); } catch (e) { /* best effort */ } } }
function finish(name, status, c = {}) {
  if (!current || current.name !== name) return;
  const counts = c.pass !== undefined ? `pass ${c.pass}, fail ${c.fail}, skipped ${c.skipped}, ` : '';
  emit(line(`${status} ${name} (${counts}${fmtDur(Date.now() - current.at)})`)); current = null;
  const f = stateFile(); if (f) { try { fs.writeFileSync(f, JSON.stringify({ suite: null })); } catch (e) { /* best effort */ } }
}
function startHeartbeat() {   // returns the helper pid (or null); it exits by itself when this process is gone
  const f = stateFile(); if (!f) return null;
  const { spawn } = require('child_process');
  const c = spawn(process.execPath, [__filename, '--heartbeat', f, String(process.pid)], { stdio: ['ignore', 'ignore', 'inherit'], env: { PATH: process.env.PATH, HASM_PROGRESS_T0: String(T0), HASM_PROGRESS_HEARTBEAT_S: process.env.HASM_PROGRESS_HEARTBEAT_S || '30' } });
  c.unref(); return c.pid;
}
function heartbeatMain(file, parent) {
  const every = Math.max(1, Number(process.env.HASM_PROGRESS_HEARTBEAT_S || 30)) * 1000; let last = Date.now();
  setInterval(() => {
    try { process.kill(parent, 0); } catch (e) { process.exit(0); }
    let st = null; try { st = JSON.parse(fs.readFileSync(file, 'utf8')); } catch (e) { /* no state yet */ }
    if (st && st.suite && Date.now() - Math.max(last, st.at) >= every) { last = Date.now(); emit(line(`still running: ${st.suite}, elapsed ${Math.round((Date.now() - st.at) / 1000)} s`)); }
  }, 500);
}
if (require.main === module && process.argv[2] === '--heartbeat') heartbeatMain(process.argv[3], Number(process.argv[4]));
module.exports = { start, finish, startHeartbeat, line, stamp, fmtDur };
