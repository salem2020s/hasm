'use strict';
// Broker configuration: strict allow-list, defaults from section 10 of the Local SDK queue document (branch origin/docs/local-sdk-operating-model, not on main yet), fail closed on anything unknown.
const fs = require('fs');
const path = require('path');
const { BrokerError, assertRootOwnedPath } = require('./util');

// ONE authoritative production mutex (distinct from the dry-run Probe of the owner's kit, which is never a lock).
const DEFAULT_MUTEX = 'Global\\HASM-BuildLock-v1';
const PROBE_MUTEX = 'Global\\HASM-BuildLock-v1-Probe';
const DEFAULTS = {
  schema: 'hasm-local-sdk-broker-config/1',
  state_dir: null,
  admission: { socket_path: null, allowed_uids: [], max_request_bytes: 4096, rate_per_minute: 60, handler_timeout_s: 120, max_concurrent: 4, socket_group: null, pg_status_dir: null },
  task: { repo: null, cloud_login: null, coordination_branch: 'local-sdk-coordination', brief_dir: null },
  test_mode: false,   // root-owned flag that alone allows the test-flock provider (together with HASM_SDK_ENV=test); never true in production
  lock: { provider: 'command', name: DEFAULT_MUTEX, command: [], timeout_ms: 5000, heavy_timeout_ms: 600000, flock_path: null, adapter: null },
  sampler: { provider: 'command', command: [], max_age_s: 120, samples: 2, interval_s: 30, low_window_s: null, high_window_s: null, adapter: null },
  policy: {
    local_workers_enabled: false,
    local_agent_limit: 2, owner_ceiling_approved: false,
    pg_workers_idle: 0, pg_workers_default: 2, pg_workers_max: 3,
    cpu_admit_below_pct: 65, cpu_stop_above_pct: 85, ram_min_gib: 4,
    host_cpu_below_pct: 85, host_ram_min_gib: 4, host_disk_min_gib: 20,
    heartbeat_interval_s: 60, stale_heartbeats: 3, resume_claim_window_min: 15,
  },
};
const num = (v, lo, hi) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi;
const int = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;

function merge(def, over, at, errs) {
  const out = {};
  for (const k of Object.keys(over || {})) if (!(k in def)) errs.push(`unknown key ${at}.${k}`);
  for (const k of Object.keys(def)) {
    if (over && k in over) {
      if (def[k] && typeof def[k] === 'object' && !Array.isArray(def[k])) out[k] = merge(def[k], over[k], `${at}.${k}`, errs);
      else if (typeof over[k] !== typeof def[k] && def[k] !== null && !(Array.isArray(def[k]) && Array.isArray(over[k]))) { errs.push(`${at}.${k} has the wrong type`); out[k] = def[k]; }
      else out[k] = over[k];
    } else out[k] = def[k];
  }
  return out;
}

function normalizeConfig(raw) {
  const errs = [];
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) throw new BrokerError(3, 'config must be a JSON object');
  const c = merge(DEFAULTS, raw, '$', errs);
  if (c.schema !== DEFAULTS.schema) errs.push('schema must be hasm-local-sdk-broker-config/1');
  if (typeof c.state_dir !== 'string' || !path.isAbsolute(c.state_dir)) errs.push('state_dir must be an absolute path');
  const p = c.policy;
  if (typeof p.local_workers_enabled !== 'boolean') errs.push('policy.local_workers_enabled must be boolean');
  if (!int(p.local_agent_limit, 1, 4)) errs.push('policy.local_agent_limit must be 1..4');
  else if (p.local_agent_limit > 2 && p.owner_ceiling_approved !== true) errs.push('policy.local_agent_limit above 2 needs owner_ceiling_approved: true');
  if (typeof p.owner_ceiling_approved !== 'boolean') errs.push('policy.owner_ceiling_approved must be boolean');
  if (p.pg_workers_idle !== 0) errs.push('policy.pg_workers_idle must be 0 (no idle workers)');
  if (!int(p.pg_workers_max, 1, 3)) errs.push('policy.pg_workers_max must be 1..3');
  if (!int(p.pg_workers_default, 1, 3) || p.pg_workers_default > p.pg_workers_max) errs.push('policy.pg_workers_default must be 1..pg_workers_max');
  if (!num(p.cpu_admit_below_pct, 1, 100) || !num(p.cpu_stop_above_pct, 1, 100) || p.cpu_admit_below_pct >= p.cpu_stop_above_pct) errs.push('cpu thresholds invalid (admit below < stop above)');
  if (!num(p.ram_min_gib, 0, 1024) || !num(p.host_ram_min_gib, 0, 1024) || !num(p.host_disk_min_gib, 0, 1e6) || !num(p.host_cpu_below_pct, 1, 100)) errs.push('resource thresholds invalid');
  if (!int(p.heartbeat_interval_s, 1, 3600) || !int(p.stale_heartbeats, 1, 100) || !int(p.resume_claim_window_min, 1, 120)) errs.push('heartbeat or resume settings invalid');
  const a = c.admission;
  if (a.socket_path !== null && (typeof a.socket_path !== 'string' || !path.isAbsolute(a.socket_path) || Buffer.byteLength(a.socket_path) > 100)) errs.push('admission.socket_path must be an absolute path of at most 100 bytes');
  if (!Array.isArray(a.allowed_uids) || !a.allowed_uids.every((u) => Number.isInteger(u) && u >= 1000)) errs.push('admission.allowed_uids must be a list of uids >= 1000 (never root)');
  if (!int(a.max_request_bytes, 256, 65536) || !int(a.rate_per_minute, 1, 6000) || !int(a.handler_timeout_s, 1, 600) || !int(a.max_concurrent, 1, 16)) errs.push('admission limits invalid');
  if (a.pg_status_dir !== null && !(typeof a.pg_status_dir === 'string' && path.isAbsolute(a.pg_status_dir))) errs.push('admission.pg_status_dir must be absolute');
  if (a.socket_group !== null && !(typeof a.socket_group === 'string' && /^[a-z_][a-z0-9_-]{0,31}$/.test(a.socket_group))) errs.push('admission.socket_group invalid');
  const tk = c.task;
  if (tk.repo !== null && !(typeof tk.repo === 'string' && path.isAbsolute(tk.repo))) errs.push('task.repo must be absolute');
  if (tk.cloud_login !== null && !/^[A-Za-z0-9-]{1,39}$/.test(String(tk.cloud_login))) errs.push('task.cloud_login invalid');
  if (!/^[A-Za-z0-9._\/-]{1,100}$/.test(tk.coordination_branch)) errs.push('task.coordination_branch invalid');
  const l = c.lock;
  if (typeof c.test_mode !== 'boolean') errs.push('test_mode must be boolean');
  if (l.provider === 'test-flock' && c.test_mode !== true) errs.push('lock.provider test-flock needs the root-owned flag test_mode: true');
  if (/probe/i.test(String(l.name))) errs.push('lock.name must not be the Probe mutex (the probe is a dry-run, never a lock)');
  if (!['command', 'test-flock'].includes(l.provider)) errs.push('lock.provider must be command or test-flock');
  if (typeof l.name !== 'string' || !/^Global\\[A-Za-z0-9._-]{1,100}$/.test(l.name)) errs.push('lock.name must look like Global\\<name>');
  const adOk = (a, at) => { if (a === null) return false; if (!a || typeof a !== 'object' || Array.isArray(a) || Object.keys(a).some((k) => !['file', 'sha256', 'interpreter'].includes(k)) || typeof a.file !== 'string' || !path.isAbsolute(a.file) || !/^[0-9a-f]{64}$/.test(String(a.sha256)) || (a.interpreter !== undefined && !(c.test_mode === true && Array.isArray(a.interpreter) && a.interpreter.every((x) => typeof x === 'string')))) errs.push(`${at}.adapter needs {file (absolute), sha256 (64 hex)}; interpreter only with test_mode`); return true; };
  const lockAd = adOk(l.adapter, 'lock');
  if (l.provider === 'command' && !lockAd && !(Array.isArray(l.command) && l.command.length >= 1 && l.command.every((x) => typeof x === 'string' && x.length > 0))) errs.push('lock.command (test) or lock.adapter must be set for the command provider');
  if (l.provider === 'command' && lockAd && l.command.length) errs.push('lock.command must be empty when lock.adapter is set');
  if (l.provider === 'test-flock' && (typeof l.flock_path !== 'string' || !path.isAbsolute(l.flock_path))) errs.push('lock.flock_path must be absolute for test-flock');
  if (!int(l.timeout_ms, 0, 600000) || !int(l.heavy_timeout_ms, 0, 7200000)) errs.push('lock timeouts invalid');
  const s = c.sampler;
  if (!['command', 'wsl-host', 'static'].includes(s.provider)) errs.push('sampler.provider must be command, wsl-host or static');
  const smpAd = adOk(s.adapter, 'sampler');
  if (['command', 'wsl-host'].includes(s.provider) && !smpAd && !(Array.isArray(s.command) && s.command.length >= 1)) errs.push('sampler.command (test) or sampler.adapter must be set');
  if (smpAd && s.command.length) errs.push('sampler.command must be empty when sampler.adapter is set');
  if (s.low_window_s !== null || s.high_window_s !== null) {
    // window semantics (owner kit): samples every interval_s; admit only if CPU stayed below the admit threshold for the whole low window; stop admitting when CPU stayed above the stop threshold for the whole high window
    if (!int(s.low_window_s, 1, 600) || !int(s.high_window_s, 1, 600) || !int(s.interval_s, 1, 600) || s.interval_s > s.high_window_s || s.interval_s > s.low_window_s) errs.push('sampler windows invalid (need integer interval_s, low_window_s, high_window_s with interval_s <= both windows)');
    else { s.samples = Math.floor(Math.max(s.low_window_s, s.high_window_s) / s.interval_s) + 1; if (s.samples > 50) errs.push('sampler windows need more than 50 samples'); }
  }
  if (!int(s.samples, 2, 50) || !int(s.interval_s, 0, 600) || !int(s.max_age_s, 1, 3600)) errs.push('sampler settings invalid (samples >= 2)');
  if (errs.length) throw new BrokerError(3, `invalid broker config: ${errs.join('; ')}`, { errors: errs });
  return c;
}
function loadConfig(file, env = process.env) {
  // Outside the test environment the config must be root-owned with root-owned parents and no group/other write (the broker policy is root's, not a worker's).
  if (env.HASM_SDK_ENV !== 'test') assertRootOwnedPath(file);
  let raw;
  try { raw = JSON.parse(fs.readFileSync(file, 'utf8')); } catch (e) { throw new BrokerError(3, `cannot read config ${file}: ${e.message}`); }
  const c = normalizeConfig(raw);
  if (c.test_mode && env.HASM_SDK_ENV !== 'test') throw new BrokerError(17, 'test_mode is refused outside HASM_SDK_ENV=test');
  return c;
}
module.exports = { DEFAULTS, DEFAULT_MUTEX, PROBE_MUTEX, normalizeConfig, loadConfig };
