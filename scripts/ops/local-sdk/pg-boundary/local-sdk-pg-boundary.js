#!/usr/bin/env node
'use strict';
// Wrapper entry (installed root-owned): local-sdk-pg-boundary --reservation-id <id> --shard <name>   (nothing else is accepted).
// The configuration is the installed root-owned file <prefix>/etc/hasm-sdk/pg-boundary.json, never a caller-selected path. Only with HASM_SDK_ENV=test a leading
// `--config <file>` is accepted, and that file must itself carry the root-owned flag test_mode: true. `--_inner <plan> <outer-ns>` is the supervisor entry used by
// supervisor.js inside the private namespace (root only).
const path = require('path');
const B = require('./boundary');
const a = process.argv.slice(2);
const ENV = require('../broker/util').effectiveEnv(process.env, __dirname);
const out = (o, code) => { process.stdout.write(JSON.stringify(o) + '\n'); process.exit(code); };
if (a[0] === '--_inner') {
  try {
    const { runInner } = require('./supervisor');
    const r = runInner(a[1], a[2], B.runStep);
    out({ ok: r.ok, failed: r.failed, steps: r.steps, ns: r.ns }, r.ok ? 0 : 1);
  } catch (e) { out({ ok: false, failed: 'supervisor', steps: [{ id: 'supervisor', status: 3, stderr_tail: e.message }] }, 3); }
}
let cfg;
let rest = a;
if (a[0] === '--config') {
  if (ENV.HASM_SDK_ENV !== 'test') out({ refused: 'CONFIG_REFUSED: --config is not accepted in production; the installed root-owned config is used' }, 17);
  cfg = a[1]; rest = a.slice(2);
} else cfg = B.installedConfigPath();
if (!cfg) out({ refused: 'CONFIG_REFUSED: this copy is not an installed release (no installed config path)' }, 17);
const r = B.execute(path.resolve(cfg), rest, ENV);
out(r.summary, r.exit);
