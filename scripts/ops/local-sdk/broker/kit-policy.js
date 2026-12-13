'use strict';
// Reads the owner's kit policy file (hasm_resource_policy.json, SNAKE_CASE keys, case-sensitive) and maps it to the broker policy/sampler settings.
// Fail closed: a missing or wrongly typed required key, a case/camel-case variant of a required key and the formerly GUESSED keys (mutexName, mutexHelper, preflight, ...)
// are refused with a clear message. Other keys of the owner's file are ignored (reported in `ignored_keys`), never interpreted. The file is only READ.
const fs = require('fs');
const { BrokerError } = require('./util');
const L = require('../lib.js');

const SPEC = {
  wsl_distribution: 'string', sample_interval_seconds: 'int', low_cpu_window_seconds: 'int', high_cpu_window_seconds: 'int',
  scale_out_cpu_below_percent: 'num', pause_cpu_above_percent: 'num', minimum_wsl_available_gib: 'num', minimum_windows_available_gib: 'num',
  minimum_windows_disk_free_gib: 'num', windows_workspace: 'string', default_pg_capacity: 'int', maximum_pg_capacity: 'int', idle_pg_workers: 'int',
  maximum_heavy_builds: 'int', maximum_local_agents: 'int',
};
const REQUIRED = Object.keys(SPEC);
const GUESSED = ['mutexname', 'mutex_name', 'mutexhelper', 'mutex_helper', 'preflight', 'preflightscript', 'preflight_script', 'lockhelper', 'lock_helper', 'buildlockname', 'samplerhelper', 'sampler_helper'];
const norm = (k) => k.toLowerCase().replace(/[^a-z0-9]/g, '');
const NORM_REQ = new Map(REQUIRED.map((k) => [norm(k), k]));

function parseKitPolicy(text) {
  let raw;
  try { raw = JSON.parse(L.stripBom(text)); } catch (e) { throw new BrokerError(3, `hasm_resource_policy.json is not valid JSON: ${e.message}`); }
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) throw new BrokerError(3, 'hasm_resource_policy.json must be a JSON object');
  const errs = []; const ignored = [];
  for (const k of Object.keys(raw)) {
    if (REQUIRED.includes(k)) continue;
    if (NORM_REQ.has(norm(k))) errs.push(`key "${k}" is a case/format variant of "${NORM_REQ.get(norm(k))}" (keys are snake_case and case-sensitive)`);
    else if (GUESSED.includes(norm(k)) || GUESSED.includes(k.toLowerCase())) errs.push(`key "${k}" is not part of the owner policy (mutex name, helpers and preflight are NOT read from the kit)`);
    else ignored.push(k);
  }
  for (const k of REQUIRED) {
    if (!(k in raw)) { errs.push(`required key "${k}" is missing`); continue; }
    const v = raw[k]; const t = SPEC[k];
    if (t === 'string' && !(typeof v === 'string' && v.trim())) errs.push(`"${k}" must be a non-empty string`);
    if (t === 'int' && !(Number.isInteger(v) && v >= 0)) errs.push(`"${k}" must be a non-negative integer`);
    if (t === 'num' && !(typeof v === 'number' && Number.isFinite(v) && v >= 0)) errs.push(`"${k}" must be a non-negative number`);
  }
  if (errs.length) throw new BrokerError(3, `invalid hasm_resource_policy.json: ${errs.join('; ')}`, { errors: errs });
  const p = raw;
  const more = [];
  if (p.maximum_heavy_builds !== 1) more.push('maximum_heavy_builds must be 1 (one authoritative heavy-build slot)');
  if (p.idle_pg_workers !== 0) more.push('idle_pg_workers must be 0');
  if (!(p.default_pg_capacity >= 1 && p.default_pg_capacity <= p.maximum_pg_capacity && p.maximum_pg_capacity <= 3)) more.push('pg capacity needs 1 <= default_pg_capacity <= maximum_pg_capacity <= 3');
  if (!(p.maximum_local_agents >= 1 && p.maximum_local_agents <= 2)) more.push('maximum_local_agents must be 1 or 2 (a higher ceiling needs the owner ceiling decision, not the kit file)');
  if (!(p.scale_out_cpu_below_percent >= 1 && p.pause_cpu_above_percent <= 100 && p.scale_out_cpu_below_percent < p.pause_cpu_above_percent)) more.push('scale_out_cpu_below_percent must be below pause_cpu_above_percent (1..100)');
  if (!(p.sample_interval_seconds >= 1 && p.sample_interval_seconds <= p.low_cpu_window_seconds && p.sample_interval_seconds <= p.high_cpu_window_seconds && p.low_cpu_window_seconds <= 600 && p.high_cpu_window_seconds <= 600)) more.push('sample_interval_seconds must be >= 1 and not above either CPU window (windows <= 600 s)');
  if (more.length) throw new BrokerError(3, `invalid hasm_resource_policy.json: ${more.join('; ')}`, { errors: more });
  return { policy: Object.fromEntries(REQUIRED.map((k) => [k, p[k]])), ignored_keys: ignored };
}
function readKitPolicy(file) {
  let st; try { st = fs.lstatSync(file); } catch (e) { throw new BrokerError(3, `cannot read ${file}: ${e.code}`); }
  if (!st.isFile() || st.size > 64 * 1024) throw new BrokerError(3, `${file} is not a regular file of at most 64 KiB`);
  return parseKitPolicy(L.readTextFileTolerant(file));
}
// Mapping to the broker configuration (workers stay DISABLED; the agent cap stays at the kit value, at most 2).
function mapToBroker(k) {
  return {
    policy: {
      local_workers_enabled: false, local_agent_limit: k.maximum_local_agents, owner_ceiling_approved: false,
      pg_workers_idle: k.idle_pg_workers, pg_workers_default: k.default_pg_capacity, pg_workers_max: k.maximum_pg_capacity,
      cpu_admit_below_pct: k.scale_out_cpu_below_percent, cpu_stop_above_pct: k.pause_cpu_above_percent,
      ram_min_gib: k.minimum_wsl_available_gib, host_cpu_below_pct: k.pause_cpu_above_percent, host_ram_min_gib: k.minimum_windows_available_gib, host_disk_min_gib: k.minimum_windows_disk_free_gib,
      heartbeat_interval_s: 60, stale_heartbeats: 3, resume_claim_window_min: 15,
    },
    sampler: { interval_s: k.sample_interval_seconds, low_window_s: k.low_cpu_window_seconds, high_window_s: k.high_cpu_window_seconds, max_age_s: 120 },
  };
}
module.exports = { REQUIRED, parseKitPolicy, readKitPolicy, mapToBroker };
