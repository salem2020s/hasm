#!/usr/bin/env node
'use strict';
// Root-only ADMIN tool of the pg boundary (never callable by workers): ensure-user | prepare-base
//   node admin.js ensure-user --config <boundary.json>
//   node admin.js prepare-base --config <boundary.json> --repo <root-owned repo> --base-sha <40 hex>
// prepare-base prints the pins; a human reviews and records them before workers are enabled (the pin file is the trust anchor for the pinned scripts).
const B = require('./boundary');
const a = process.argv.slice(2);
const get = (k) => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; };
try {
  const cfg = B.loadBoundaryConfig(get('--config') || B.installedConfigPath(), process.env);
  if (a[0] === 'ensure-user') { console.log(JSON.stringify(B.ensureUnprivUser(cfg))); if (cfg.prefetch_unpriv) console.log(JSON.stringify(B.ensureUnprivUser({ ...cfg, unpriv: cfg.prefetch_unpriv }))); }
  else if (a[0] === 'prepare-base') { const r = B.prepareBase({ repo: get('--repo'), baseSha: get('--base-sha'), pinRoot: cfg.pin_root }); console.log(JSON.stringify({ dest: r.dest, pin_file: r.pinFile, files: r.files })); }
  else { console.error('usage: admin.js ensure-user|prepare-base --config <file> [--repo <dir> --base-sha <sha>]'); process.exitCode = 2; }
} catch (e) { console.error(JSON.stringify({ error: e.message })); process.exitCode = e.code === 17 ? 17 : 3; }
