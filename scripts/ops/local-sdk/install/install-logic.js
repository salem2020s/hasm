#!/usr/bin/env node
'use strict';
// Pure installer logic (unit-tested): reads the owner's existing kit configuration, builds the broker and boundary config JSON, and merges without ever overwriting
// owner-tuned values. CLI: node install-logic.js kit-info <kitDir> | build-config --kit <kitDir> --state-dir <dir> --existing <file|-> --out <file> [--adapter-dir <dir>]
const fs = require('fs');
const path = require('path');

const DEFAULT_MUTEX = 'Global\\HASM-AgentSDK-BuildLock';
const NAME_KEYS = ['mutexname', 'mutex_name', 'buildlockname', 'build_lock_name', 'lockname', 'lock_name'];
const HELPER_KEYS = ['mutexhelper', 'mutex_helper', 'lockhelper', 'lock_helper', 'helperpath', 'helper_path'];
const SAMPLER_KEYS = ['samplerhelper', 'sampler_helper', 'sampler', 'resourcesampler', 'preflight', 'preflightscript', 'preflight_script'];
const MAX = 1024 * 1024;

function flatten(o, out = {}, depth = 0) {
  if (!o || typeof o !== 'object' || depth > 4) return out;
  for (const [k, v] of Object.entries(o)) {
    if (k === '__proto__' || k === 'constructor') continue;
    if (v && typeof v === 'object' && !Array.isArray(v)) flatten(v, out, depth + 1);
    else if (typeof v === 'string') out[k.toLowerCase()] = v;
  }
  return out;
}
// Reads top-level *.json files of the kit directory (read-only, size capped). Never executes anything from the kit.
function readKitConfig(kitDir) {
  const info = { found: false, mutex_name: DEFAULT_MUTEX, mutex_name_source: 'default', helper: null, sampler: null, files: [] };
  let names;
  try { names = fs.readdirSync(kitDir).filter((n) => n.toLowerCase().endsWith('.json')).sort(); } catch (e) { return info; }
  for (const n of names) {
    const f = path.join(kitDir, n);
    let st; try { st = fs.lstatSync(f); } catch (e) { continue; }
    if (!st.isFile() || st.size > MAX) continue;
    let j; try { j = JSON.parse(fs.readFileSync(f, 'utf8')); } catch (e) { continue; }
    const flat = flatten(j); info.files.push(n);
    const pick = (keys) => { for (const k of keys) if (typeof flat[k] === 'string' && flat[k].trim()) return flat[k].trim(); return null; };
    const m = pick(NAME_KEYS);
    if (m && /^Global\\[A-Za-z0-9._-]{1,100}$/.test(m) && info.mutex_name_source === 'default') { info.mutex_name = m; info.mutex_name_source = n; }
    info.helper = info.helper || pick(HELPER_KEYS); info.sampler = info.sampler || pick(SAMPLER_KEYS);
  }
  info.found = info.files.length > 0;
  return info;
}
const POWERSHELL = '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';
const psCmd = (script, extra = []) => [POWERSHELL, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', script, ...extra];

// New config. Policy values are the owner-approved defaults; workers are disabled.
function buildConfig({ kit, stateDir, adapterDirWin }) {
  const mutexAdapter = `${adapterDirWin}\\hasm-mutex-adapter.ps1`; const samplerAdapter = `${adapterDirWin}\\hasm-sampler-adapter.ps1`;
  return {
    schema: 'hasm-local-sdk-broker-config/1', state_dir: stateDir,
    lock: { provider: 'command', name: kit.mutex_name, command: psCmd(mutexAdapter), timeout_ms: 5000, heavy_timeout_ms: 600000, flock_path: null },
    sampler: { provider: 'command', command: psCmd(samplerAdapter, kit.sampler ? ['-KitSampler', kit.sampler] : []), max_age_s: 120, samples: 2, interval_s: 30 },
    policy: { local_workers_enabled: false, local_agent_limit: 2, owner_ceiling_approved: false, pg_workers_idle: 0, pg_workers_default: 2, pg_workers_max: 3, cpu_admit_below_pct: 65, cpu_stop_above_pct: 85, ram_min_gib: 4, host_cpu_below_pct: 85, host_ram_min_gib: 4, host_disk_min_gib: 20, heartbeat_interval_s: 60, stale_heartbeats: 3, resume_claim_window_min: 15 },
  };
}
// Merge rule: an existing file is NEVER replaced. Missing keys are reported (not injected); the new default is written next to it as <file>.new by the caller.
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
  if (argv[0] === 'kit-info') { console.log(JSON.stringify(readKitConfig(argv[1]))); return 0; }
  if (argv[0] === 'build-config') {
    const kit = readKitConfig(get('--kit')); const fresh = buildConfig({ kit, stateDir: get('--state-dir'), adapterDirWin: get('--adapter-dir-win') || 'C:\\HASM\\AgentSDK\\adapters' });
    let existing = null; const ex = get('--existing'); if (ex && fs.existsSync(ex)) existing = JSON.parse(fs.readFileSync(ex, 'utf8'));
    const d = mergeDecision(existing, fresh);
    console.log(JSON.stringify({ action: d.action, tuned: d.tuned, kit: { found: kit.found, mutex_name: kit.mutex_name, source: kit.mutex_name_source, helper: kit.helper, sampler: kit.sampler }, config: d.config, fresh }));
    return 0;
  }
  console.error('usage: install-logic.js kit-info <dir> | build-config --kit <dir> --state-dir <dir> [--existing <file>] [--adapter-dir-win <dir>]'); return 2;
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { readKitConfig, buildConfig, mergeDecision, winToWsl, DEFAULT_MUTEX, psCmd, POWERSHELL };
