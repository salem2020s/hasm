#!/usr/bin/env node
'use strict';
// Root-side drain of the validated PostgreSQL request queue (installed root-owned; started by `local-sdk-ctl serve`).
// The unprivileged broker only drops <reservation_id>__<shard>.req files into its own queue directory. Root takes ONLY the two validated values from the FILE NAME (never
// from the content), never opens or follows anything in that broker-writable directory (lstat, then unlink of the request itself), calls execute() which re-authorises
// everything against the broker state, and writes the result ONLY into the separate ROOT-OWNED status directory <status_root>/<rid>/<shard>.done (review NEW-M1: no root
// write ever goes through a path the broker uid controls).
const fs = require('fs');
const path = require('path');
const B = require('./boundary');
const { effectiveEnv } = require('../broker/util');

const DRAIN_TIMEOUT_S = 8 * 3600;      // no new request is started once a pass ran this long (one request is bounded by the run limit)
const NAME_RE = /^(RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4})__([A-Za-z0-9._-]{1,64})\.req$/;
function writeStatus(statusRoot, rid, shard, obj) {
  const root = B.assertRootOwnedPath(statusRoot);
  const dir = path.join(root, rid);
  try { fs.mkdirSync(dir, { mode: 0o755 }); } catch (e) { if (e.code !== 'EEXIST') throw e; }
  const ds = fs.lstatSync(dir); if (!ds.isDirectory() || ds.isSymbolicLink() || ds.uid !== 0 || (ds.mode & 0o022)) throw new Error('status directory is not a root-owned plain directory');
  const tmp = path.join(dir, `.${shard}.${process.pid}.tmp`); const fin = path.join(dir, `${shard}.done`);
  const fd = fs.openSync(tmp, fs.constants.O_WRONLY | fs.constants.O_CREAT | fs.constants.O_EXCL | fs.constants.O_NOFOLLOW, 0o644);
  try { fs.writeSync(fd, JSON.stringify(obj)); fs.fsyncSync(fd); } finally { fs.closeSync(fd); }
  fs.renameSync(tmp, fin);          // rename replaces a directory entry, never follows it
  return fin;
}
function drainOnce(cfgFile, env = process.env, exec = B.execute, now = Date.now) {
  const cfg = B.loadBoundaryConfig(cfgFile, env);
  if (!cfg.status_root) throw new Error('status_root is not configured');
  const dir = path.join(cfg.broker_state_dir, 'pg-queue');
  const out = []; const t0 = now(); const limitMs = ((cfg.limits && cfg.limits.drain_timeout_s) || DRAIN_TIMEOUT_S) * 1000;   // review R3-L5: overall limit of one drain pass
  if (!fs.existsSync(dir)) return out;
  B.assertRootOwnedPath(dir, cfg.broker_uid !== undefined ? { allowUid: cfg.broker_uid, allowFrom: cfg.broker_state_dir } : {});
  for (const n of fs.readdirSync(dir).sort()) {
    const m = NAME_RE.exec(n); if (!m) continue;
    if (now() - t0 >= limitMs) { out.push({ name: n, deferred: 'the drain time limit of this pass was reached; the request stays queued for the next pass' }); continue; }
    const f = path.join(dir, n); const st = fs.lstatSync(f);     // lstat: a symlink, FIFO or device is never opened
    if (!st.isFile() || st.nlink !== 1 || st.size > 4096 || (cfg.broker_uid !== undefined && st.uid !== cfg.broker_uid && st.uid !== 0)) { out.push({ name: n, refused: 'not a plain request file of the broker' }); try { fs.unlinkSync(f); } catch (e) { /* ignore */ } continue; }
    const r = exec(cfgFile, ['--reservation-id', m[1], '--shard', m[2]], env);
    writeStatus(cfg.status_root, m[1], m[2], { exit: r.exit, summary: r.summary, at: new Date().toISOString() });
    try { fs.unlinkSync(f); } catch (e) { /* the request is gone */ }
    out.push({ name: n, exit: r.exit });
  }
  return out;
}
if (require.main === module) {
  const env = effectiveEnv(process.env, __dirname);
  const cfg = env.HASM_SDK_ENV === 'test' && process.argv[2] === '--config' ? process.argv[3] : B.installedConfigPath();
  if (!cfg) { console.error('not an installed release'); process.exit(17); }
  try { process.stdout.write(JSON.stringify(drainOnce(path.resolve(cfg), env)) + '\n'); } catch (e) { console.error(e.message); process.exit(e.code === 17 ? 17 : 3); }
}
module.exports = { drainOnce, writeStatus, NAME_RE };
