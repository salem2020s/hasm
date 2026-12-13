#!/usr/bin/env node
'use strict';
// Pure installer logic (unit-tested). Reads the owner's REAL hasm_resource_policy.json (snake_case keys only, via broker/kit-policy.js, fail closed), builds the broker and
// boundary configs and merges without ever overwriting owner-tuned values. No mutex name, helper or preflight key is read from the kit (they were guesses and are gone).
// CLI: node install-logic.js kit-info <kitDir> | adapter-manifest <dir> | build-config --kit <kitDir> --state-dir <dir> --existing <file|-> --adapters <releaseAdapterDir> --release-adapters <installed dir> [--worker-uid N]
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { readKitPolicy, mapToBroker } = require('../broker/kit-policy');
const { DEFAULT_MUTEX } = require('../broker/config');
const L = require('../lib.js');

const POLICY_FILE = 'hasm_resource_policy.json';
const ADAPTERS = { mutex: 'hasm-mutex-adapter.ps1', sampler: 'hasm-sampler-adapter.ps1' };
const BROKER_UID = 59870;
const sha256File = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');

function readKit(kitDir) { return readKitPolicy(path.join(kitDir, POLICY_FILE)); }
function adapterManifest(dir) {
  const files = {};
  for (const n of Object.values(ADAPTERS)) { const f = path.join(dir, n); const st = fs.lstatSync(f); if (!st.isFile()) throw new Error(`${n} is not a regular file`); files[n] = sha256File(f); }
  return { schema: 'hasm-local-sdk-adapter-manifest/1', files };
}
// New config. Policy values come from the owner's kit file; workers are disabled; the lock is the ONE production mutex through the hash-verified release adapter.
function buildConfig({ kitPolicy, stateDir, releaseAdapterDir, manifest, workerUids = [1000], socketPath, group = 'hasm-sdk', pgStatusDir = null, repo = null, cloudLogin = null }) {
  const m = mapToBroker(kitPolicy);
  const ad = (n) => ({ file: path.join(releaseAdapterDir, ADAPTERS[n]), sha256: manifest.files[ADAPTERS[n]] });
  return {
    schema: 'hasm-local-sdk-broker-config/1', state_dir: stateDir, test_mode: false,
    lock: { provider: 'command', name: DEFAULT_MUTEX, command: [], timeout_ms: 5000, heavy_timeout_ms: 600000, flock_path: null, adapter: ad('mutex') },
    sampler: { provider: 'wsl-host', command: [], max_age_s: m.sampler.max_age_s, samples: 2, interval_s: m.sampler.interval_s, low_window_s: m.sampler.low_window_s, high_window_s: m.sampler.high_window_s, adapter: ad('sampler') },
    policy: m.policy,
    admission: { socket_path: socketPath, allowed_uids: workerUids, max_request_bytes: 4096, rate_per_minute: 60, handler_timeout_s: 120, max_concurrent: 4, socket_group: group, pg_status_dir: pgStatusDir },
    task: { repo, cloud_login: cloudLogin, coordination_branch: 'local-sdk-coordination', brief_dir: null },
  };
}
// Merge rule: an existing file is NEVER replaced. Differences are reported (and the new defaults are written next to it as <file>.new by the caller).
function mergeDecision(existing, fresh) {
  if (existing === null) return { action: 'create', config: fresh, tuned: [] };
  const tuned = [];
  const walk = (a, b, p) => { for (const k of Object.keys(b)) { const q = p ? `${p}.${k}` : k; if (!(k in (a || {}))) tuned.push({ key: q, note: 'missing in existing config (default not injected)' }); else if (b[k] && typeof b[k] === 'object' && !Array.isArray(b[k])) walk(a[k], b[k], q); else if (JSON.stringify(a[k]) !== JSON.stringify(b[k])) tuned.push({ key: q, existing: a[k], default: b[k] }); } };
  walk(existing, fresh, '');
  return { action: 'keep', config: existing, tuned };
}
// A Windows path (C:\HASM\AgentSDK) to its WSL view (/mnt/c/HASM/AgentSDK).
function winToWsl(p) { const m = /^([A-Za-z]):[\\/](.*)$/.exec(p); if (!m) throw new Error(`not a Windows drive path: ${p}`); return `/mnt/${m[1].toLowerCase()}/${m[2].replace(/\\/g, '/')}`.replace(/\/+$/, ''); }

function main(argv) {
  const get = (k) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : undefined; };
  try {
    if (argv[0] === 'kit-info') { const k = readKit(argv[1]); console.log(JSON.stringify({ ...k, mapped: mapToBroker(k.policy) })); return 0; }
    if (argv[0] === 'adapter-manifest') { console.log(JSON.stringify(adapterManifest(argv[1]))); return 0; }
    if (argv[0] === 'build-config') {
      const k = readKit(get('--kit')); const manifest = adapterManifest(get('--adapters'));
      const fresh = buildConfig({ kitPolicy: k.policy, stateDir: get('--state-dir'), releaseAdapterDir: get('--release-adapters'), manifest, workerUids: (get('--worker-uid') || '1000').split(',').map(Number), socketPath: get('--socket'), group: get('--group') || 'hasm-sdk', pgStatusDir: get('--pg-status') || null });
      let existing = null; const ex = get('--existing'); if (ex && fs.existsSync(ex)) existing = JSON.parse(L.readTextFileTolerant(ex));
      const d = mergeDecision(existing, fresh);
      console.log(JSON.stringify({ action: d.action, tuned: d.tuned, ignored_kit_keys: k.ignored_keys, config: d.config, fresh })); return 0;
    }
  } catch (e) { console.error(JSON.stringify({ error: e.message })); return e.code === 3 ? 3 : 1; }
  console.error('usage: install-logic.js kit-info <dir> | adapter-manifest <dir> | build-config --kit <dir> --state-dir <dir> --adapters <dir> --release-adapters <dir> --socket <path> [--existing <file>] [--worker-uid n,m]'); return 2;
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { readKit, adapterManifest, buildConfig, mergeDecision, winToWsl, POLICY_FILE, ADAPTERS, BROKER_UID, DEFAULT_MUTEX };
