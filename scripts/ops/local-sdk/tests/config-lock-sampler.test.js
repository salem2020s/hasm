'use strict';
process.env.HASM_SDK_ENV = process.env.HASM_SDK_ENV || 'test';
const test = require('node:test');
const assert = require('node:assert');
const path = require('path');
const F = require('./fixtures.js');
const { normalizeConfig, DEFAULT_MUTEX } = require(path.join(F.BROKER_DIR, 'config.js'));
const { CommandLockProvider, createLockProvider, parseLine } = require(path.join(F.BROKER_DIR, 'lock-provider.js'));
const S = require(path.join(F.BROKER_DIR, 'sampler.js'));

const HELPER = path.join(__dirname, 'helpers', 'fake-mutex-helper.js');
const SAMPLER = path.join(__dirname, 'helpers', 'fake-sampler-helper.js');
const base = () => ({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'test-flock', flock_path: '/tmp/x.lock' }, sampler: { provider: 'static' } });
const bad = (over, re) => assert.throws(() => normalizeConfig({ ...base(), ...over }), re || /invalid broker config/);

// ------------------------------------------------------------- config
test('config: defaults are the owner policy and workers are disabled', () => {
  const c = normalizeConfig(base());
  assert.equal(c.policy.local_workers_enabled, false); assert.equal(c.policy.local_agent_limit, 2); assert.equal(c.policy.owner_ceiling_approved, false);
  assert.deepEqual([c.policy.pg_workers_idle, c.policy.pg_workers_default, c.policy.pg_workers_max], [0, 2, 3]);
  assert.deepEqual([c.policy.cpu_admit_below_pct, c.policy.cpu_stop_above_pct, c.policy.ram_min_gib], [65, 85, 4]);
  assert.equal(c.lock.name, DEFAULT_MUTEX); assert.equal(DEFAULT_MUTEX, 'Global\\HASM-BuildLock-v1');
  assert.equal(c.sampler.samples, 2); assert.equal(c.sampler.interval_s, 30);
});
test('config: agent limit above 2 needs owner_ceiling_approved', () => {
  bad({ policy: { local_agent_limit: 3 } }, /owner_ceiling_approved/);
  assert.equal(normalizeConfig({ ...base(), policy: { local_agent_limit: 4, owner_ceiling_approved: true } }).policy.local_agent_limit, 4);
  bad({ policy: { local_agent_limit: 5, owner_ceiling_approved: true } });
  bad({ policy: { local_agent_limit: 0 } });
});
test('config: pg worker policy bounds (idle 0, max 3)', () => {
  bad({ policy: { pg_workers_idle: 1 } }); bad({ policy: { pg_workers_max: 4 } }); bad({ policy: { pg_workers_default: 3, pg_workers_max: 2 } });
});
test('config: thresholds must be consistent', () => { bad({ policy: { cpu_admit_below_pct: 90 } }); bad({ policy: { ram_min_gib: -1 } }); });
test('config: unknown keys and wrong types are refused (fail closed)', () => {
  bad({ extra: 1 }, /unknown key/); bad({ policy: { nope: 1 } }, /unknown key/); bad({ policy: { local_workers_enabled: 'yes' } }, /wrong type/);
});
test('config: command provider needs a command; mutex name must be Global\\<name>', () => {
  bad({ lock: { provider: 'command' } }, /lock.command/);
  bad({ lock: { provider: 'command', command: ['x'], name: 'Local\\x' } }, /lock.name/);
  assert.ok(normalizeConfig({ ...base(), lock: { provider: 'command', command: ['powershell.exe', '-File', 'h.ps1'], name: 'Global\\Other' } }));
});
test('config: needs an absolute state_dir and sample count >= 2', () => { bad({ state_dir: 'rel' }); bad({ sampler: { provider: 'static', samples: 1 } }); });

// ------------------------------------------------------------- lock provider
test('lock: test-flock provider is refused unless HASM_SDK_ENV=test (production and unset)', () => {
  const c = normalizeConfig(base());
  assert.throws(() => createLockProvider(c, { HASM_SDK_ENV: 'production' }), /never allowed in production/);
  assert.throws(() => createLockProvider(c, {}), /refused/);
  assert.ok(createLockProvider(c, { HASM_SDK_ENV: 'test' }));
});
test('lock: command provider factory builds from config', () => {
  const c = normalizeConfig({ ...base(), lock: { provider: 'command', command: ['node', HELPER] } });
  assert.ok(createLockProvider(c, { HASM_SDK_ENV: 'test' }) instanceof CommandLockProvider);
});
const mk = (dir) => new CommandLockProvider({ command: ['node', HELPER], name: 'Global\\T-' + path.basename(dir), env: { PATH: process.env.PATH, FAKE_MUTEX_DIR: dir } });
test('lock: acquire, contention (busy), release, reacquire', async () => {
  const p = mk(F.tmp()); const a = await p.acquire(1000);
  assert.ok(a.handle); assert.equal((await p.acquire(200)).busy, true);
  assert.equal((await p.release(a.handle)).released, true);
  const b = await p.acquire(1000); assert.ok(b.handle); await p.release(b.handle);
});
test('lock: holder death auto-releases the mutex', async () => {
  const p = mk(F.tmp()); const a = await p.acquire(1000);
  a.handle.conn.kill(); await new Promise((r) => setTimeout(r, 400));
  const b = await p.acquire(2000); assert.ok(b.handle, 'must be free after holder death'); await p.release(b.handle);
});
test('lock: probe reports busy while held and free after release', async () => {
  const p = mk(F.tmp()); const a = await p.acquire(1000);
  assert.equal((await p.probe()).state, 'busy'); await p.release(a.handle); assert.equal((await p.probe()).state, 'free');
});
test('lock: holder info is non-authoritative', async () => { const i = await mk(F.tmp()).holderInfo(); assert.equal(i.authoritative, false); });
test('lock: release of a lost handle reports lost; release of nothing throws', async () => {
  const p = mk(F.tmp()); const a = await p.acquire(1000); a.handle.conn.kill(); await new Promise((r) => setTimeout(r, 300));
  assert.equal((await p.release(a.handle)).lost, true); await assert.rejects(() => p.release(null));
});
const inline = (js) => new CommandLockProvider({ command: [process.execPath, '-e', js], name: 'Global\\X', env: process.env, graceMs: 800 });
test('lock: garbage from the helper fails closed', async () => { await assert.rejects(() => inline("process.stdin.once('data',()=>console.log('hello'))").acquire(200), /invalid JSON/); });
test('lock: wrong protocol version fails closed', async () => { await assert.rejects(() => inline("process.stdin.once('data',()=>console.log(JSON.stringify({v:2,status:'acquired'})))").acquire(200), /protocol/); });
test('lock: unknown status fails closed', async () => { await assert.rejects(() => inline("process.stdin.once('data',()=>console.log(JSON.stringify({v:1,status:'maybe'})))").acquire(200), /protocol/); });
test('lock: helper exiting early fails closed', async () => { await assert.rejects(() => inline('process.exit(3)').acquire(200), /exited before answering/); });
test('lock: helper that never answers times out (fail closed)', async () => { await assert.rejects(() => inline('setTimeout(()=>{},5000)').acquire(100), /did not answer/); });
test('lock: missing helper executable fails closed', async () => { const p = new CommandLockProvider({ command: ['/nonexistent/helper'], name: 'Global\\X', env: {} }); await assert.rejects(() => p.acquire(100), /cannot start helper|exited/); });
test('lock: helper error status is surfaced', async () => { await assert.rejects(() => inline("process.stdin.once('data',()=>console.log(JSON.stringify({v:1,status:'error',error:'access denied'})))").acquire(200), /access denied/); });
test('lock: parseLine enforces size and shape', () => {
  assert.throws(() => parseLine('x'.repeat(5000))); assert.throws(() => parseLine('[]')); assert.deepEqual(parseLine('{"v":1,"status":"busy"}'), { v: 1, status: 'busy' });
});

// ------------------------------------------------------------- sampler
const pol = () => normalizeConfig(base()).policy; const sm = () => normalizeConfig(base()).sampler;
const assess = (list) => S.assess(new S.StaticSampler(list), pol(), sm(), { sleepFn: async () => {} });
test('sampler: two healthy samples admit', async () => { const r = await assess([S.mkSample()]); assert.equal(r.admit, true); assert.equal(r.samples.length, 2); });
test('sampler: samples are taken interval seconds apart (injected sleep)', async () => {
  const waits = []; await S.assess(new S.StaticSampler([S.mkSample()]), pol(), sm(), { sleepFn: async (ms) => waits.push(ms) }); assert.deepEqual(waits, [30000]);
});
test('sampler: CPU at 65 percent is not below the admit threshold', async () => { assert.equal((await assess([S.mkSample({ cpu_pct: 65 })])).admit, false); assert.equal((await assess([S.mkSample({ cpu_pct: 64.9 })])).admit, true); });
test('sampler: one high sample out of two blocks admission (sustained)', async () => { assert.equal((await assess([S.mkSample(), S.mkSample({ cpu_pct: 70 })])).admit, false); });
test('sampler: above 85 percent or pressure means stop admitting', async () => {
  assert.equal((await assess([S.mkSample({ cpu_pct: 90 })])).stop, true); assert.equal((await assess([S.mkSample({ pressure: true })])).stop, true);
});
test('sampler: RAM below 4 GiB blocks, exactly 4 admits', async () => { assert.equal((await assess([S.mkSample({ ram_available_gib: 3.99 })])).admit, false); assert.equal((await assess([S.mkSample({ ram_available_gib: 4 })])).admit, true); });
test('sampler: host facts are required and checked', async () => {
  assert.equal((await assess([S.mkSample({ host: undefined })])).admit, false);
  assert.equal((await assess([S.mkSample({ host: { cpu_pct: 10, ram_free_gib: 1, disk_free_gib: 200 } })])).admit, false);
  assert.equal((await assess([S.mkSample({ host: { cpu_pct: 10, ram_free_gib: 16, disk_free_gib: 5 } })])).admit, false);
  assert.equal((await assess([S.mkSample({ host: { cpu_pct: 90, ram_free_gib: 16, disk_free_gib: 100 } })])).admit, false);
});
test('sampler: invalid or out-of-range samples fail closed', async () => { assert.equal((await assess([S.mkSample({ cpu_pct: 'x' })])).admit, false); assert.equal((await assess([S.mkSample({ cpu_pct: -1 })])).admit, false); assert.equal((await assess([S.mkSample({ ts: 'nope' })])).admit, false); });
test('sampler: stale sample is refused', async () => { const r = await assess([S.mkSample({ ts: '2020-01-01T00:00:00Z' })]); assert.equal(r.admit, false); assert.ok(r.reasons.includes('STALE_SAMPLE')); });
const cs = (env) => new S.CommandSampler({ command: ['node', SAMPLER], env: { PATH: process.env.PATH, ...env }, timeoutMs: 3000 });
test('sampler: command provider reads a valid helper sample', async () => { const x = await cs({}).sample(); assert.equal(x.cpu_pct, 10); assert.ok(x.host); });
test('sampler: command provider applies helper overrides', async () => { assert.equal((await cs({ FAKE_SAMPLE: '{"cpu_pct":77}' }).sample()).cpu_pct, 77); });
test('sampler: command provider rejects garbage, helper errors and bad values', async () => {
  await assert.rejects(() => cs({ FAKE_SAMPLE_MODE: 'garbage' }).sample(), /invalid JSON/);
  await assert.rejects(() => cs({ FAKE_SAMPLE_MODE: 'error' }).sample(), /perf counter/);
  await assert.rejects(() => cs({ FAKE_SAMPLE: '{"cpu_pct":500}' }).sample(), /invalid/);
});
