'use strict';
// Broker configuration: strict allow-list, defaults from docs/LOCAL-SDK-QUEUE.md section 10, fail closed on anything unknown.
const fs = require('fs');
const path = require('path');
const { BrokerError } = require('./util');

const DEFAULT_MUTEX = 'Global\\HASM-AgentSDK-BuildLock';
const DEFAULTS = {
  schema: 'hasm-local-sdk-broker-config/1',
  state_dir: null,
  lock: { provider: 'command', name: DEFAULT_MUTEX, command: [], timeout_ms: 5000, heavy_timeout_ms: 600000, flock_path: null },
  sampler: { provider: 'command', command: [], max_age_s: 120, samples: 2, interval_s: 30 },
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
  const l = c.lock;
  if (!['command', 'test-flock'].includes(l.provider)) errs.push('lock.provider must be command or test-flock');
  if (typeof l.name !== 'string' || !/^Global\\[A-Za-z0-9._-]{1,100}$/.test(l.name)) errs.push('lock.name must look like Global\\<name>');
  if (l.provider === 'command' && !(Array.isArray(l.command) && l.command.length >= 1 && l.command.every((x) => typeof x === 'string' && x.length > 0))) errs.push('lock.command must be a non-empty string array for the command provider');
  if (l.provider === 'test-flock' && (typeof l.flock_path !== 'string' || !path.isAbsolute(l.flock_path))) errs.push('lock.flock_path must be absolute for test-flock');
  if (!int(l.timeout_ms, 0, 600000) || !int(l.heavy_timeout_ms, 0, 7200000)) errs.push('lock timeouts invalid');
  const s = c.sampler;
  if (!['command', 'static'].includes(s.provider)) errs.push('sampler.provider must be command or static');
  if (s.provider === 'command' && !(Array.isArray(s.command) && s.command.length >= 1)) errs.push('sampler.command must be a non-empty array');
  if (!int(s.samples, 2, 10) || !int(s.interval_s, 0, 600) || !int(s.max_age_s, 1, 3600)) errs.push('sampler settings invalid (samples >= 2)');
  if (errs.length) throw new BrokerError(3, `invalid broker config: ${errs.join('; ')}`, { errors: errs });
  return c;
}
function loadConfig(file) {
  let raw;
  try { raw = JSON.parse(fs.readFileSync(file, 'utf8')); } catch (e) { throw new BrokerError(3, `cannot read config ${file}: ${e.message}`); }
  return normalizeConfig(raw);
}
module.exports = { DEFAULTS, DEFAULT_MUTEX, normalizeConfig, loadConfig };
