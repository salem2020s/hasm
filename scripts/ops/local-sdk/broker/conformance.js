'use strict';
// Protocol conformance suite for an external helper (the owner's Windows kit): node conformance.js --lock-helper <exe> [--lock-arg X ...] [--sampler-helper <exe>] [--name Global\X]
// Used by the windows-wsl-kit profile. Each check prints PASS/FAIL; exit 0 only if every check passes. Proves protocol shape, contention, release and holder-death release.
const { CommandLockProvider } = require('./lock-provider');
const { CommandSampler, WslHostSampler, validateSample } = require('./sampler');
const { adapterCommand } = require('./adapter');
const { PROBE_MUTEX, DEFAULT_MUTEX } = require('./config');

async function lockChecks(command, name) {
  const out = []; const ck = (id, ok, d) => out.push({ id, ok: !!ok, detail: d || '' });
  const p = new CommandLockProvider({ command, name, env: process.env });
  const a = await p.acquire(2000, 'conf-1'); ck('lock.acquire_free', a.handle, JSON.stringify(a.busy ? 'busy' : ''));
  if (!a.handle) return out;
  const b = await p.acquire(300, 'conf-2'); ck('lock.second_acquire_is_busy', b.busy === true);
  if (b.handle) await p.release(b.handle);
  const pr = await p.probe().catch((e) => ({ state: e.message })); ck('lock.probe_reports_busy_while_held', pr.state === 'busy', pr.state);
  const r = await p.release(a.handle); ck('lock.release_acknowledged', r.released === true);
  const c = await p.acquire(2000, 'conf-3'); ck('lock.reacquire_after_release', c.handle);
  if (c.handle) {
    c.handle.conn.kill();   // holder death must auto-release
    await new Promise((r2) => setTimeout(r2, 500));
    const d = await p.acquire(3000, 'conf-4'); ck('lock.auto_release_on_holder_death', d.handle, d.busy ? 'still busy after holder death' : '');
    if (d.handle) await p.release(d.handle);
  }
  const f = await p.probe().catch((e) => ({ state: e.message })); ck('lock.probe_reports_free_when_free', f.state === 'free', f.state);
  const info = await p.holderInfo(); ck('lock.holder_info_marked_non_authoritative', info.authoritative === false);
  const pp = new CommandLockProvider({ command, name: PROBE_MUTEX, env: process.env });
  let refused = false; try { const x = await pp.acquire(500, 'conf-probe'); if (x.handle) await pp.release(x.handle); } catch (e) { refused = true; }
  ck('lock.probe_mutex_name_refused', refused, 'the production adapter must not lock the dry-run Probe mutex');
  return out;
}
async function samplerChecks(command, sampler) {
  const out = []; const ck = (id, ok, d) => out.push({ id, ok: !!ok, detail: d || '' });
  const s = sampler || new CommandSampler({ command });
  try { const x = await s.sample(); ck('sampler.valid_sample', validateSample(x).length === 0, validateSample(x).join(',')); ck('sampler.has_host_facts', !!x.host); }
  catch (e) { ck('sampler.valid_sample', false, e.message); }
  return out;
}
async function main(argv) {
  const get = (k) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : undefined; };
  const all = (k) => argv.reduce((acc, v, i) => (v === k ? acc.concat(argv[i + 1]) : acc), []);
  const checks = [];
  const cf = get('--config');
  if (cf) {   // the installed configuration: the hash-verified release adapters, exactly as the broker spawns them
    const cfg = JSON.parse(require('fs').readFileSync(cf, 'utf8')); const env = process.env;
    if (!cfg.lock || !cfg.lock.adapter || !cfg.sampler || !cfg.sampler.adapter) { process.stdout.write(JSON.stringify({ status: 'FAIL', checks: [{ id: 'config.adapters_present', ok: false }] }) + '\n'); return 1; }
    const only = get('--only');
    if (only !== 'sampler') checks.push(...await lockChecks(() => adapterCommand(cfg.lock.adapter, env), cfg.lock.name));
    if (only !== 'lock') checks.push(...await samplerChecks(null, new WslHostSampler({ command: () => adapterCommand(cfg.sampler.adapter, env) })));
    const ok0 = checks.every((c) => c.ok); process.stdout.write(JSON.stringify({ status: ok0 ? 'PASS' : 'FAIL', checks }) + '\n'); return ok0 ? 0 : 1;
  }
  const lh = get('--lock-helper'); const sh = get('--sampler-helper');
  if (!lh && !sh) { process.stdout.write(JSON.stringify({ status: 'NOT_VERIFIED', reason: 'no helper path supplied' }) + '\n'); return 3; }
  if (lh) checks.push(...await lockChecks([lh, ...all('--lock-arg')], get('--name') || DEFAULT_MUTEX));
  if (sh) checks.push(...await samplerChecks([sh, ...all('--sampler-arg')]));
  const ok = checks.every((c) => c.ok);
  process.stdout.write(JSON.stringify({ status: ok ? 'PASS' : 'FAIL', checks }) + '\n');
  return ok ? 0 : 1;
}
if (require.main === module) main(process.argv.slice(2)).then((c) => { process.exitCode = c; });
module.exports = { lockChecks, samplerChecks };
