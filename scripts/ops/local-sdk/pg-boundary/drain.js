#!/usr/bin/env node
'use strict';
// Root-side drain of the validated PostgreSQL request queue (installed root-owned; started by the installer's service unit or by `local-sdk-ctl pg-drain`).
// The unprivileged broker only drops <reservation_id>__<shard>.req files (names validated by regex). For each one this process takes ONLY the two validated values
// from the FILE NAME (never from its content), then calls the wrapper's execute(), which re-authorises everything against the root-owned broker state (reservation,
// admitted job, workers flag, pins, ...) and runs the steps. The result summary is written to <name>.done (root-owned, 0644) and the request is removed.
const fs = require('fs');
const path = require('path');
const B = require('./boundary');

const NAME_RE = /^(RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4})__([A-Za-z0-9._-]{1,64})\.req$/;
function drainOnce(cfgFile, env = process.env, exec = B.execute) {
  const cfg = B.loadBoundaryConfig(cfgFile, env);
  const dir = path.join(cfg.broker_state_dir, 'pg-queue');
  const out = [];
  if (!fs.existsSync(dir)) return out;
  B.assertRootOwnedPath(dir, cfg.broker_uid !== undefined ? { allowUid: cfg.broker_uid, allowFrom: cfg.broker_state_dir } : {});
  for (const n of fs.readdirSync(dir).sort()) {
    const m = NAME_RE.exec(n); if (!m) continue;
    const f = path.join(dir, n); const st = fs.lstatSync(f);
    if (!st.isFile() || st.size > 4096 || (cfg.broker_uid !== undefined && st.uid !== cfg.broker_uid && st.uid !== 0)) { out.push({ name: n, refused: 'not a plain request file of the broker' }); continue; }
    const r = exec(cfgFile, ['--reservation-id', m[1], '--shard', m[2]], env);
    const done = path.join(dir, n.replace(/\.req$/, '.done'));
    fs.writeFileSync(done, JSON.stringify({ exit: r.exit, summary: r.summary, at: new Date().toISOString() }), { mode: 0o644 });
    fs.rmSync(f, { force: true });
    out.push({ name: n, exit: r.exit });
  }
  return out;
}
if (require.main === module) {
  const cfg = process.argv[2] === '--config' && process.env.HASM_SDK_ENV === 'test' ? process.argv[3] : B.installedConfigPath();
  if (!cfg) { console.error('not an installed release'); process.exit(17); }
  try { process.stdout.write(JSON.stringify(drainOnce(path.resolve(cfg))) + '\n'); } catch (e) { console.error(e.message); process.exit(e.code === 17 ? 17 : 3); }
}
module.exports = { drainOnce, NAME_RE };
