'use strict';
// Resource sampler interface. Helper protocol (JSON lines): -> {"v":1,"op":"sample"}  <- {"v":1,"status":"ok","ts":"UTC","cpu_pct":0-100,"ram_available_gib":N,"pressure":bool,
//   "host":{"cpu_pct":N,"ram_free_gib":N,"disk_free_gib":N}}   or {"v":1,"status":"error","error":"..."}.
// `cpu_pct`/`ram_available_gib` are the WSL VM facts, `host` the Windows host facts. A missing field fails closed.
const { Conn } = require('./lock-provider');
const { BrokerError, sleep } = require('./util');

const inR = (v, lo, hi) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi;
function validateSample(s) {
  const e = [];
  if (!s || typeof s !== 'object') return ['sample is not an object'];
  if (!inR(s.cpu_pct, 0, 100)) e.push('cpu_pct');
  if (!inR(s.ram_available_gib, 0, 4096)) e.push('ram_available_gib');
  if (typeof s.pressure !== 'boolean') e.push('pressure');
  if (typeof s.ts !== 'string' || Number.isNaN(Date.parse(s.ts))) e.push('ts');
  const h = s.host;
  if (!h || typeof h !== 'object' || !inR(h.cpu_pct, 0, 100) || !inR(h.ram_free_gib, 0, 1e5) || !inR(h.disk_free_gib, 0, 1e7)) e.push('host facts');
  return e;
}
class Sampler { async sample() { throw new Error('not implemented'); } }
class CommandSampler extends Sampler {
  constructor({ command, timeoutMs = 20000, env }) { super(); this.command = command; this.timeoutMs = timeoutMs; this.env = env; }
  async sample() {
    const c = new Conn(this.command, this.env);
    try {
      c.send({ v: 1, op: 'sample' });
      const m = await c.next(this.timeoutMs);
      if (!m.line) throw new BrokerError(3, 'sampler helper gave no answer');
      let o; try { o = JSON.parse(m.line); } catch (e) { throw new BrokerError(3, 'sampler helper sent invalid JSON'); }
      if (!o || o.v !== 1 || o.status !== 'ok') throw new BrokerError(3, `sampler helper error: ${o && o.error ? String(o.error).slice(0, 200) : 'bad status'}`);
      const bad = validateSample(o);
      if (bad.length) throw new BrokerError(3, `sampler sample invalid: ${bad.join(', ')}`);
      return o;
    } finally { c.kill(); await c.waitClosed(2000); }
  }
}
// Test double: returns the given samples in order (the last one repeats).
class StaticSampler extends Sampler {
  constructor(list) { super(); this.list = list; this.i = 0; }
  async sample() { const s = this.list[Math.min(this.i++, this.list.length - 1)]; return typeof s === 'function' ? s() : s; }
}
const mkSample = (o = {}) => ({ ts: new Date().toISOString(), cpu_pct: 10, ram_available_gib: 8, pressure: false, host: { cpu_pct: 20, ram_free_gib: 16, disk_free_gib: 200 }, ...o });

// Collect n samples interval seconds apart (injectable sleep) and judge them against the policy.
async function assess(sampler, policy, sampling, { sleepFn = sleep, now = Date.now } = {}) {
  const samples = [];
  for (let i = 0; i < sampling.samples; i++) {
    if (i > 0) await sleepFn(sampling.interval_s * 1000);
    const s = await sampler.sample();
    const bad = validateSample(s);
    if (bad.length) return { admit: false, stop: true, reasons: [`INVALID_SAMPLE:${bad.join(',')}`], samples };
    const age = (now() - Date.parse(s.ts)) / 1000;
    if (age > sampling.max_age_s + (i * sampling.interval_s) + 5) return { admit: false, stop: false, reasons: ['STALE_SAMPLE'], samples };
    samples.push(s);
  }
  const reasons = []; let stop = false;
  for (const s of samples) {
    if (s.cpu_pct > policy.cpu_stop_above_pct || s.host.cpu_pct > policy.cpu_stop_above_pct) { stop = true; reasons.push('CPU_ABOVE_STOP_THRESHOLD'); }
    if (s.pressure) { stop = true; reasons.push('PRESSURE'); }
    if (!(s.cpu_pct < policy.cpu_admit_below_pct)) reasons.push('CPU_NOT_BELOW_ADMIT_THRESHOLD');
    if (s.ram_available_gib < policy.ram_min_gib) reasons.push('RAM_BELOW_MINIMUM');
    if (!(s.host.cpu_pct < policy.host_cpu_below_pct)) reasons.push('HOST_CPU_HIGH');
    if (s.host.ram_free_gib < policy.host_ram_min_gib) reasons.push('HOST_RAM_LOW');
    if (s.host.disk_free_gib < policy.host_disk_min_gib) reasons.push('HOST_DISK_LOW');
  }
  return { admit: reasons.length === 0, stop, reasons: [...new Set(reasons)], samples };
}
module.exports = { validateSample, Sampler, CommandSampler, StaticSampler, mkSample, assess };
