'use strict';
// Kit reconciliation + review-fix tests: owner policy mapping, production mutex rules, hash-verified adapters, windows sampler, lock loss, journal, ctl, drain, task CLI.
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const crypto = require('crypto');
const { spawn, spawnSync } = require('child_process');
const F = require('./fixtures.js');
const KP = require('../broker/kit-policy.js');
const CFG = require('../broker/config.js');
const { createLockProvider } = require('../broker/lock-provider.js');
const { adapterCommand } = require('../broker/adapter.js');
const S = require('../broker/sampler.js');
const { Journal } = require('../broker/journal.js');
const CTL = require('../broker/local-sdk-ctl.js');
const IL = require('../install/install-logic.js');
const IS_ROOT = process.getuid && process.getuid() === 0;
const rt = IS_ROOT ? test : (n) => test(n, { skip: 'NOT VERIFIED: needs root' });
const OWNER = { wsl_distribution: 'Ubuntu-24.04', sample_interval_seconds: 5, low_cpu_window_seconds: 30, high_cpu_window_seconds: 15, scale_out_cpu_below_percent: 65, pause_cpu_above_percent: 85, minimum_wsl_available_gib: 4,
  minimum_windows_available_gib: 4, minimum_windows_disk_free_gib: 20, windows_workspace: 'C:\\HASM\\Repository', default_pg_capacity: 2, maximum_pg_capacity: 3, idle_pg_workers: 0, maximum_heavy_builds: 1, maximum_local_agents: 2, owner_extra_key: 'ignored' };
const bad = (over, re) => assert.throws(() => KP.parseKitPolicy(JSON.stringify({ ...OWNER, ...over })), re);

// ------------------------------------------------------------- (1) owner policy: exact snake_case keys, fail closed, mapping
test('kit policy: the owner file is accepted, extra keys are ignored (reported), the mapping is exact', () => {
  const k = KP.parseKitPolicy(JSON.stringify(OWNER)); assert.deepEqual(k.ignored_keys, ['owner_extra_key']);
  const m = KP.mapToBroker(k.policy);
  assert.deepEqual(m.policy, { local_workers_enabled: false, local_agent_limit: 2, owner_ceiling_approved: false, pg_workers_idle: 0, pg_workers_default: 2, pg_workers_max: 3, cpu_admit_below_pct: 65, cpu_stop_above_pct: 85, ram_min_gib: 4,
    host_cpu_below_pct: 85, host_ram_min_gib: 4, host_disk_min_gib: 20, heartbeat_interval_s: 60, stale_heartbeats: 3, resume_claim_window_min: 15 });
  assert.deepEqual(m.sampler, { interval_s: 5, low_window_s: 30, high_window_s: 15, max_age_s: 120 });
  const cfg = IL.buildConfig({ kitPolicy: k.policy, stateDir: '/s', releaseAdapterDir: '/a', manifest: { files: { 'hasm-mutex-adapter.ps1': 'a'.repeat(64), 'hasm-sampler-adapter.ps1': 'b'.repeat(64) } }, socketPath: '/sock/a.sock' });
  const n = CFG.normalizeConfig(cfg); assert.equal(n.policy.local_workers_enabled, false); assert.equal(n.sampler.samples, 7); assert.equal(n.lock.name, 'Global\\HASM-BuildLock-v1'); assert.equal(n.test_mode, false);
});
test('kit policy: missing, mistyped, case-variant and the formerly guessed keys fail closed with a clear message', () => {
  for (const k of Object.keys(OWNER).filter((x) => x !== 'owner_extra_key')) { const o = { ...OWNER }; delete o[k]; assert.throws(() => KP.parseKitPolicy(JSON.stringify(o)), new RegExp(`"${k}" is missing`)); }
  bad({ Default_Pg_Capacity: 2 }, /variant/); bad({ defaultPgCapacity: 2 }, /variant/); bad({ SampleIntervalSeconds: 5 }, /variant/);
  for (const g of ['mutexName', 'mutexHelper', 'preflight', 'mutex_name', 'lockHelper']) bad({ [g]: 'x' }, /not part of the owner policy/);
  bad({ sample_interval_seconds: '5' }, /integer/); bad({ wsl_distribution: '' }, /string/); bad({ minimum_wsl_available_gib: -1 }, /number/);
  bad({ maximum_heavy_builds: 2 }, /maximum_heavy_builds must be 1/); bad({ idle_pg_workers: 1 }, /idle_pg_workers/); bad({ maximum_pg_capacity: 4 }, /capacity/); bad({ default_pg_capacity: 3, maximum_pg_capacity: 2 }, /capacity/);
  bad({ maximum_local_agents: 3 }, /maximum_local_agents/); bad({ scale_out_cpu_below_percent: 90 }, /below pause/); bad({ sample_interval_seconds: 60 }, /sample_interval/);
  assert.throws(() => KP.parseKitPolicy('{'), /not valid JSON/); assert.throws(() => KP.parseKitPolicy('[]'), /JSON object/);
});
test('kit policy: no mutexName/mutexHelper/preflight guesses remain anywhere in the installer code or docs', () => {
  const R = path.resolve(__dirname, '..', '..', '..', '..');
  for (const f of ['scripts/ops/local-sdk/install/install-logic.js', 'scripts/ops/local-sdk/install/install-wsl.sh', 'scripts/ops/local-sdk/install/Install-HasmLocalSdk.ps1', 'scripts/ops/local-sdk/install/adapters/hasm-sampler-adapter.ps1', 'docs/LOCAL-SDK-INSTALL.md', 'docs/LOCAL-SDK-EXECUTION-DESIGN.md']) {
    if (!fs.existsSync(path.join(R, f))) continue; const t = fs.readFileSync(path.join(R, f), 'utf8').replace(/mutexName\/mutexHelper\/preflight/g, ''); assert.ok(!/mutexName|mutexHelper|KitSampler|AgentSDK-BuildLock/.test(t), `${f} still mentions a guessed key`);
  }
});
test('kit policy: install-logic reads the file read-only and the real file shape installs through the CLI', () => {
  const d = F.tmp(); fs.writeFileSync(path.join(d, 'hasm_resource_policy.json'), JSON.stringify(OWNER)); const before = fs.readFileSync(path.join(d, 'hasm_resource_policy.json'));
  const r = spawnSync(process.execPath, [path.join(__dirname, '..', 'install', 'install-logic.js'), 'kit-info', d], { encoding: 'utf8' }); assert.equal(r.status, 0, r.stderr); assert.equal(JSON.parse(r.stdout).mapped.policy.pg_workers_max, 3);
  assert.ok(fs.readFileSync(path.join(d, 'hasm_resource_policy.json')).equals(before));
  fs.writeFileSync(path.join(d, 'hasm_resource_policy.json'), JSON.stringify({ ...OWNER, mutexName: 'Global\\X' })); const r2 = spawnSync(process.execPath, [path.join(__dirname, '..', 'install', 'install-logic.js'), 'kit-info', d], { encoding: 'utf8' }); assert.notEqual(r2.status, 0); assert.match(r2.stderr, /not part of the owner policy/);
});

// ------------------------------------------------------------- window semantics (5 s samples, 30 s low window, 15 s high window)
const polW = () => CFG.normalizeConfig({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'test-flock', flock_path: '/tmp/l' }, sampler: { provider: 'static', interval_s: 5, low_window_s: 30, high_window_s: 15 } });
const seq = (cpus, over = {}) => new S.StaticSampler(cpus.map((c) => () => S.mkSample({ cpu_pct: c, ts: new Date().toISOString(), ...over })));
test('sampler windows: 7 samples; admit only if the WHOLE 30 s window stayed below 65 %; one high sample blocks', async () => {
  const c = polW(); assert.equal(c.sampler.samples, 7);
  const ok = await S.assess(seq([60, 60, 60, 60, 60, 60, 60]), c.policy, c.sampler, { sleepFn: async () => {} }); assert.equal(ok.admit, true); assert.equal(ok.samples.length, 7);
  const spike = await S.assess(seq([60, 70, 60, 60, 60, 60, 60]), c.policy, c.sampler, { sleepFn: async () => {} }); assert.equal(spike.admit, false); assert.ok(spike.reasons.includes('CPU_NOT_BELOW_ADMIT_THRESHOLD')); assert.equal(spike.stop, false, 'one spike does not stop admission, it only denies');
});
test('sampler windows: stop admitting only when CPU stayed above 85 % for the whole 15 s window (4 samples)', async () => {
  const c = polW(); const sl = { sleepFn: async () => {} };
  const stop = await S.assess(seq([40, 40, 40, 90, 90, 90, 90]), c.policy, c.sampler, sl); assert.equal(stop.stop, true); assert.ok(stop.reasons.includes('CPU_ABOVE_STOP_THRESHOLD'));
  const brief = await S.assess(seq([40, 40, 40, 40, 90, 90, 90]), c.policy, c.sampler, sl); assert.equal(brief.stop, false);
  const ram = await S.assess(seq([10, 10, 10, 10, 10, 10, 10], { ram_available_gib: 3.9 }), c.policy, c.sampler, sl); assert.ok(ram.reasons.includes('RAM_BELOW_MINIMUM'));
  const dsk = await S.assess(seq([10, 10, 10, 10, 10, 10, 10], { host: { cpu_pct: 10, ram_free_gib: 8, disk_free_gib: 19.9 } }), c.policy, c.sampler, sl); assert.ok(dsk.reasons.includes('HOST_DISK_LOW'));
});
test('sampler windows: invalid window settings are refused', () => {
  const mk = (s) => () => CFG.normalizeConfig({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'test-flock', flock_path: '/tmp/l' }, sampler: { provider: 'static', ...s } });
  assert.throws(mk({ interval_s: 5, low_window_s: 30 }), /windows/); assert.throws(mk({ interval_s: 40, low_window_s: 30, high_window_s: 15 }), /windows/); assert.throws(mk({ interval_s: 1, low_window_s: 600, high_window_s: 15 }), /more than 50/);
});

// ------------------------------------------------------------- (2) ONE production mutex; Probe and test-flock refused
const prodCfg = (lock) => CFG.normalizeConfig({ state_dir: '/tmp/x', lock: { provider: 'command', adapter: { file: '/x/a.ps1', sha256: 'a'.repeat(64) }, ...lock }, sampler: { provider: 'static' } });
test('mutex: production name is Global\\HASM-BuildLock-v1; the Probe name is refused everywhere; production refuses any other name and a raw lock.command', () => {
  assert.equal(CFG.DEFAULT_MUTEX, 'Global\\HASM-BuildLock-v1'); assert.notEqual(CFG.PROBE_MUTEX, CFG.DEFAULT_MUTEX);
  assert.throws(() => prodCfg({ name: CFG.PROBE_MUTEX }), /Probe/); assert.throws(() => prodCfg({ name: 'Global\\hasm-buildlock-v1-probe' }), /Probe/);
  const ok = prodCfg({}); assert.ok(createLockProvider(ok, { HASM_SDK_ENV: 'production' }));
  assert.throws(() => createLockProvider(prodCfg({ name: 'Global\\Other' }), { HASM_SDK_ENV: 'production' }), /requires the mutex/); assert.throws(() => createLockProvider(prodCfg({ name: 'Global\\Other' }), {}), /requires the mutex/);
  const raw = CFG.normalizeConfig({ state_dir: '/tmp/x', lock: { provider: 'command', command: ['node', 'h.js'] }, sampler: { provider: 'static' } }); assert.throws(() => createLockProvider(raw, { HASM_SDK_ENV: 'production' }), /requires lock.adapter/);
  assert.throws(() => createLockProvider({ ...ok, lock: { ...ok.lock, name: CFG.PROBE_MUTEX } }, { HASM_SDK_ENV: 'test' }), /Probe/);
});
test('test-flock: needs BOTH HASM_SDK_ENV=test and the root-owned test_mode flag (L7); config without the flag is invalid', () => {
  const mk = (tm) => ({ state_dir: '/tmp/x', test_mode: tm, lock: { provider: 'test-flock', flock_path: '/tmp/l' }, sampler: { provider: 'static' } });
  assert.throws(() => CFG.normalizeConfig(mk(false)), /test_mode: true/);
  const c = CFG.normalizeConfig(mk(true)); assert.ok(createLockProvider(c, { HASM_SDK_ENV: 'test' }));
  for (const env of [{}, { HASM_SDK_ENV: 'production' }, { HASM_SDK_ENV: 'Test' }]) assert.throws(() => createLockProvider(c, env), /refused/);
  assert.throws(() => createLockProvider({ ...c, test_mode: false }, { HASM_SDK_ENV: 'test' }), /test_mode/);
  const d = F.tmp(); const f = path.join(d, 'b.json'); fs.writeFileSync(f, JSON.stringify(mk(true))); assert.throws(() => CFG.loadConfig(f, { HASM_SDK_ENV: 'production' }), /not root-owned|writable|not usable/);
});
rt('config: outside the test environment the broker config must be root-owned with safe parents', () => {
  const d = fs.mkdtempSync('/var/lib/hasm-lskit-'); fs.chmodSync(d, 0o755); try {
    const f = path.join(d, 'b.json'); const raw = { state_dir: '/var/lib/x', lock: { provider: 'command', adapter: { file: '/x/a.ps1', sha256: 'a'.repeat(64) } }, sampler: { provider: 'static' } }; fs.writeFileSync(f, JSON.stringify(raw));
    assert.ok(CFG.loadConfig(f, { HASM_SDK_ENV: 'production' })); fs.chmodSync(f, 0o666); assert.throws(() => CFG.loadConfig(f, { HASM_SDK_ENV: 'production' }), /writable/);
    fs.chmodSync(f, 0o644); fs.chownSync(f, 1234, 1234); assert.throws(() => CFG.loadConfig(f, { HASM_SDK_ENV: 'production' }), /not root-owned/);
    fs.chownSync(f, 0, 0); fs.writeFileSync(f, JSON.stringify({ ...raw, test_mode: true, lock: { provider: 'test-flock', flock_path: '/tmp/l' } })); assert.throws(() => CFG.loadConfig(f, { HASM_SDK_ENV: 'production' }), /test_mode/);
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});

// ------------------------------------------------------------- H3: adapters are hash-verified before EVERY use and executed from bytes, never from a writable folder
const adapterOf = (text, hash) => { const d = F.tmp(); const f = path.join(d, 'a.ps1'); fs.writeFileSync(f, text); return { f, ad: { file: f, sha256: hash || crypto.createHash('sha256').update(text).digest('hex'), interpreter: ['node', '-e'] } }; };
test('adapter: the verified bytes are what runs (-EncodedCommand for PowerShell); a changed file is refused on the very next use', () => {
  const { f, ad } = adapterOf('console.log(1)'); const argv = adapterCommand(ad, { HASM_SDK_ENV: 'test' }); assert.deepEqual(argv, ['node', '-e', 'console.log(1)']);
  const ps = adapterCommand({ file: f, sha256: ad.sha256 }, { HASM_SDK_ENV: 'test' }); assert.equal(ps[0], '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe'); assert.ok(ps.includes('-EncodedCommand')); assert.equal(Buffer.from(ps[ps.length - 1], 'base64').toString('utf16le'), 'console.log(1)'); assert.ok(!ps.includes('-File'));
  fs.writeFileSync(f, 'console.log(2)'); assert.throws(() => adapterCommand(ad, { HASM_SDK_ENV: 'test' }), /ADAPTER_HASH_MISMATCH/);
  assert.throws(() => adapterCommand({ ...ad, sha256: '0'.repeat(64) }, { HASM_SDK_ENV: 'test' }), /HASM_SDK_ENV|MISMATCH/);
  assert.throws(() => adapterCommand({ file: path.join(path.dirname(f), 'nope.ps1'), sha256: ad.sha256 }, { HASM_SDK_ENV: 'test' }), /ADAPTER_UNREADABLE/);
  fs.symlinkSync(f, f + '.lnk'); assert.throws(() => adapterCommand({ file: f + '.lnk', sha256: ad.sha256 }, { HASM_SDK_ENV: 'test' }), /UNREADABLE/);
  assert.throws(() => adapterCommand(ad, { HASM_SDK_ENV: 'production' }), /not usable|root-owned|writable|not an absolute/);   // production also requires the release copy to be root-owned
  assert.throws(() => adapterCommand({ ...ad, interpreter: ['node', '-e'] }, {}), /root|usable|writable/);
});
test('adapter: the lock provider re-verifies the adapter before every spawn (replacing it later defeats nothing: acquire is refused)', async () => {
  const { f, ad } = adapterOf(fs.readFileSync(path.join(__dirname, 'helpers', 'fake-mutex-helper.js'), 'utf8'));
  const c = CFG.normalizeConfig({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'command', name: 'Global\\T-adapter', adapter: ad }, sampler: { provider: 'static' } });
  const { CommandLockProvider } = require('../broker/lock-provider.js');
  const p = new CommandLockProvider({ command: () => adapterCommand(c.lock.adapter, { HASM_SDK_ENV: 'test' }), name: c.lock.name, env: { PATH: process.env.PATH, FAKE_MUTEX_DIR: F.tmp() } });
  const a = await p.acquire(1000); assert.ok(a.handle); await p.release(a.handle);
  fs.writeFileSync(f, 'process.stdout.write(JSON.stringify({v:1,status:"acquired",owner_pid:1})+"\\n");setInterval(()=>{},1000)');
  await assert.rejects(() => p.acquire(1000), /ADAPTER_HASH_MISMATCH/);
});
test('adapters shipped: production mutex adapter pins the name, refuses Probe/other names, reports abandoned, has holder info; no -KitSampler / kit path execution', () => {
  const dir = path.join(__dirname, '..', 'install', 'adapters'); const m = fs.readFileSync(path.join(dir, 'hasm-mutex-adapter.ps1'), 'utf8'); const s = fs.readFileSync(path.join(dir, 'hasm-sampler-adapter.ps1'), 'utf8');
  assert.match(m, /\$ProductionName = 'Global\\HASM-BuildLock-v1'/); assert.match(m, /-ceq \$ProductionName/); assert.match(m, /abandoned = \[bool\]\$r\.abandoned/); assert.match(m, /AbandonedMutexException/); assert.match(m, /buildlock-holder\.json/);
  assert.ok(!/-Probe|Probe'/.test(m.replace(/^<#[\s\S]*?#>/, '')), 'the probe name is not accepted');
  assert.ok(!/KitSampler|powershell\.exe|& \$|Invoke-Expression|Start-Process/i.test(s), 'the sampler adapter executes nothing'); assert.ok(!/param\(/.test(s));
  const man = IL.adapterManifest(dir); assert.deepEqual(Object.keys(man.files).sort(), ['hasm-mutex-adapter.ps1', 'hasm-sampler-adapter.ps1']);
});
test('windows sampler: WSL facts come from /proc, host facts from the adapter; a missing counter fails closed', async () => {
  const d = F.tmp(); fs.mkdirSync(path.join(d, 'pressure')); let n = 0;
  fs.writeFileSync(path.join(d, 'meminfo'), 'MemTotal: 16000000 kB\nMemAvailable: 8388608 kB\n'); fs.writeFileSync(path.join(d, 'pressure', 'memory'), 'some avg10=0.00 avg60=0.00 avg300=0.00 total=0\n');
  const stat = () => { n += 1; fs.writeFileSync(path.join(d, 'stat'), `cpu ${100 * n} 0 ${100 * n} ${800 * n} 0 0 0 0 0 0\n`); };
  stat(); const w = await S.wslFacts(d, async () => stat(), 1);
  const w2 = await (async () => { stat(); return S.wslFacts(d, async () => stat(), 1); })(); assert.equal(w2.ram_available_gib, 8); assert.equal(w2.pressure, false); assert.ok(w2.cpu_pct > 0 && w2.cpu_pct < 50); assert.equal(typeof w.cpu_pct, 'number');
  fs.writeFileSync(path.join(d, 'pressure', 'memory'), 'some avg10=40.00 avg60=0 avg300=0 total=0\n'); assert.equal((await S.wslFacts(d, async () => stat(), 1)).pressure, true);
  fs.writeFileSync(path.join(d, 'meminfo'), 'MemTotal: 1 kB\n'); await assert.rejects(() => S.wslFacts(d, async () => stat(), 1), /MemAvailable/);
  const helper = path.join(d, 'h.js'); fs.writeFileSync(helper, 'process.stdin.once("data",()=>process.stdout.write(JSON.stringify({v:1,status:"ok",ts:new Date().toISOString(),host:{cpu_pct:10,ram_free_gib:9,disk_free_gib:99}})+"\\n"))');
  fs.writeFileSync(path.join(d, 'meminfo'), 'MemAvailable: 8388608 kB\n'); stat(); const smp = new S.WslHostSampler({ command: [process.execPath, helper], procRoot: d, sleepFn: async () => stat(), windowMs: 1 });
  const s = await smp.sample(); assert.equal(s.host.disk_free_gib, 99); assert.equal(s.ram_available_gib, 8);
  fs.writeFileSync(helper, 'process.stdin.once("data",()=>process.stdout.write(JSON.stringify({v:1,status:"ok",ts:new Date().toISOString(),host:{cpu_pct:10}})+"\\n"))'); await assert.rejects(() => smp.sample(), /invalid/);
});

// ------------------------------------------------------------- M3 lock loss, abandoned mutex, pause/shutdown, L1 journal, L6 identity
const { TestFlockProvider } = F;
const loseLock = (h) => { h.child.kill('SIGKILL'); h.lost = true; };   // the lock holder died: the OS released the lock and the provider reports it lost
test('M3: a lost lock aborts before any state write (withLock) and a heavy build is aborted and reported', async () => {
  const ctx = F.mkBroker(); const real = ctx.b.lock; let lostHandle;
  ctx.b.lock = { acquire: async (...a) => { const r = await real.acquire(...a); lostHandle = r.handle; return r; }, release: (h) => real.release(h), probe: () => real.probe() };
  await assert.rejects(() => ctx.b.withLock(async (s) => { s.fencing_token = 999; loseLock(lostHandle); }), /LOCK_LOST/);
  assert.notEqual(ctx.b.readState().fencing_token, 999, 'nothing was written');
  const w = await F.activeWorker(ctx);
  let aborted = false;
  await assert.rejects(() => ctx.b.runHeavy({ agent_id: w.id, reservation_id: w.rsv.reservation_id, fencing_token: 2, job_id: 'hv' }, async ({ signal }) => { signal.addEventListener('abort', () => { aborted = true; }); loseLock(lostHandle); await new Promise((r) => setTimeout(r, 400)); }), /LOCK_LOST/);
  assert.equal(aborted, true); w.sl.kill();
});
test('abandoned mutex: reported as a recovery event, fencing token bumped, journaled', async () => {
  const ctx = F.mkBroker(); const real = ctx.b.lock;
  ctx.b.lock = { acquire: async (...a) => { const r = await real.acquire(...a); if (r.handle) r.handle.abandoned = true; return r; }, release: (h) => real.release(h), probe: () => real.probe() };
  const before = ctx.b.readState().fencing_token; await ctx.b.withLock(async () => 1);
  const s = ctx.b.readState(); assert.equal(s.fencing_token, before + 1); assert.ok(s.last_recovery.some((r) => r.kind === 'mutex_abandoned'));
  const ev = ctx.b.journal.read().entries.map((e) => e.event); assert.ok(ev.includes('mutex_abandoned') && ev.includes('fence_bump'));
});
test('pause/resume/shutdown: pause stops admitting only; shutdown never kills a running job and is idempotent', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx);
  await ctx.b.admit({ agent_id: w.id, job_id: 'j1', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: 2 });
  assert.equal((await ctx.b.setAdmissionPaused(true)).running_jobs, 1); await assert.rejects(() => ctx.b.admit({ agent_id: w.id, job_id: 'j2', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: 2 }), /ADMISSION_PAUSED/);
  assert.equal((await ctx.b.setAdmissionPaused(true)).changed, false);
  const sd = await ctx.b.shutdown({ waitMs: 0 }); assert.equal(sd.shutdown, false); assert.deepEqual(sd.pending_jobs, ['j1']); assert.equal(ctx.kills.length, 0, 'no process was killed'); assert.ok(ctx.b.readState().jobs.j1);
  await ctx.b.release('j1'); const sd2 = await ctx.b.shutdown({ waitMs: 0 }); assert.equal(sd2.shutdown, true); assert.deepEqual(sd2.deregistered, [w.id]); assert.equal((await ctx.b.shutdown({ waitMs: 0 })).shutdown, true, 'idempotent');
  await ctx.b.setAdmissionPaused(false); assert.equal(ctx.b.readState().admission_paused, false); w.sl.kill();
});
test('L1: recovery never acts on entries after a broken chain; a torn tail is tolerated and only the break is reported', () => {
  const d = F.tmp(); const j = new Journal(path.join(d, 'j.jsonl'));
  j.append({ event: 'lease_start', job_id: 'a', pid: 1, start: '1', kind: 'pg' }); j.append({ event: 'lease_start', job_id: 'b', pid: 2, start: '2', kind: 'pg' });
  fs.appendFileSync(j.file, '{"seq":3,"event":"lease_st'); let r = j.read(); assert.equal(r.torn_tail, true); assert.deepEqual(r.corrupt, []);
  j.append({ event: 'lease_end', job_id: 'a' }); r = j.read(); assert.deepEqual(r.corrupt, [], 'after a torn tail the NEW segment is recognised; no later line is reported corrupt'); assert.deepEqual(j.openLeases().map((e) => e.job_id), ['b']);
  const lines = fs.readFileSync(j.file, 'utf8').split('\n'); lines.splice(1, 0, JSON.stringify({ seq: 99, ts: 'x', event: 'lease_start', job_id: 'FORGED', pid: 3, start: '3', kind: 'pg', prev: 'f'.repeat(64) })); fs.writeFileSync(j.file, lines.join('\n'));
  r = j.read(); assert.equal(r.corrupt.length, 1, 'only the first break is reported'); assert.ok(!j.openLeases().some((e) => e.job_id === 'FORGED'), 'a forged entry never drives recovery'); assert.ok(r.untrusted.length >= 1);
});
test('L1: broker recovery skips untrusted journal entries (no killer call) and reports journal_corrupt', async () => {
  const ctx = F.mkBroker(); const sl = F.spawnSleeper(); const j = ctx.b.journal; j.append({ event: 'fence_bump' });
  fs.appendFileSync(j.file, JSON.stringify({ seq: 50, event: 'lease_start', job_id: 'FORGED', kind: 'pg', pid: sl.pid, start: '1', holder_id: 'x', resources: { processes: [{ pid: sl.pid, start: sl.start }] }, prev: '1'.repeat(64) }) + '\n');
  await ctx.b.withLock(async () => 1); assert.equal(ctx.kills.length, 0); assert.ok(ctx.b.readState().last_recovery.some((x) => x.kind === 'journal_corrupt')); sl.kill();
});
test('L6: a caller-supplied process list must be live processes of the agent uid; the kill goes through the pidfd identity check', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); const other = F.spawnSleeper();
  await assert.rejects(() => ctx.b.admit({ agent_id: w.id, job_id: 'p1', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: 2, processes: [{ pid: 1, start: '1' }] }), /processes must be live/);
  await assert.rejects(() => ctx.b.admit({ agent_id: w.id, job_id: 'p2', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: 2, processes: [{ pid: other.pid, start: 'wrong' }] }), /processes must be live/);
  await ctx.b.admit({ agent_id: w.id, job_id: 'p3', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: 2, processes: [{ pid: other.pid, start: other.start }] });
  const U = require('../broker/util.js'); assert.equal(U.signalIdentity(other.pid, 'wrong-start', 15), false); assert.equal(U.identityAlive(other.pid, other.start), true, 'a wrong identity does not signal');
  assert.equal(U.signalIdentity(other.pid, other.start, 9), true); other.child.kill('SIGKILL'); w.sl.kill();
  const cli = fs.readFileSync(path.join(__dirname, '..', 'broker', 'local-sdk-broker.js'), 'utf8'); assert.ok(!/processes/.test(cli), 'the CLI never accepts a process list');
});

// ------------------------------------------------------------- ctl: activate (only from the summary Validate stored, bound to the release), deactivate, rollback, pin (review NEW-M5)
const goodSummary = (over = {}) => ({ schema: 'hasm-local-sdk-validation/1', profile: 'windows-wsl-kit', overall: 'PASS', release: 'rel1', generated_at: new Date().toISOString(), gates: Object.fromEntries(CTL.NON_ACTIVATION_REQUIRED.map((g) => [g, { status: 'PASS' }])), ...over });
function ctlEnv() {
  const d = F.tmp(); const cfg = path.join(d, 'broker.json'); const state = path.join(d, 'state'); fs.mkdirSync(state);
  const c = { state_dir: state, policy: { local_workers_enabled: false } }; fs.writeFileSync(cfg, JSON.stringify(c)); const sum = path.join(d, 'sum.json');
  return { d, cfg, state, sum, c, store: (s) => CTL.storeSummary(s, sum, c), run: (args, extra = {}) => CTL.main(['--config', cfg, '--backups', path.join(d, 'bk'), ...args], { HASM_SDK_ENV: 'test', ...extra }) };
}
const capture = async (fn) => { const w = process.stdout.write.bind(process.stdout); let o = ''; process.stdout.write = (c) => { o += c; return true; }; try { const code = await fn(); return { code, json: JSON.parse(o.trim().split('\n').pop()) }; } finally { process.stdout.write = w; } };
test('activate: refused without the flag, without a stored summary, with any non-PASS gate, an old/foreign/unrecorded/writable summary or another release; accepted only on a full recorded PASS (journaled, backed up)', async () => {
  const e = ctlEnv(); const run = (a) => capture(() => e.run(a));
  let r = await run(['activate', '--summary', e.sum, '--release', 'rel1']); assert.equal(r.code, 17); assert.match(r.json.error, /--confirm-activation/);
  r = await run(['activate', '--confirm-activation', '--summary', e.sum, '--release', 'rel1']); assert.equal(r.code, 17); assert.match(r.json.error, /no validation summary/);
  const refuse = async (why, sum, re, mutate) => { e.store(sum); if (mutate) mutate(); const q = await run(['activate', '--confirm-activation', '--summary', e.sum, '--release', 'rel1']); assert.equal(q.code, 17, why); assert.match(q.json.error, re, why); assert.equal(JSON.parse(fs.readFileSync(e.cfg, 'utf8')).policy.local_workers_enabled, false, why); };
  await refuse('skipped gate', (() => { const s = goodSummary(); s.gates.mutation_spot_checks = { status: 'SKIPPED' }; return s; })(), /mutation_spot_checks is SKIPPED/);
  await refuse('not verified', (() => { const s = goodSummary(); s.gates.boundary_tests = { status: 'NOT_VERIFIED' }; return s; })(), /boundary_tests is NOT_VERIFIED/);
  await refuse('windows gate failed', (() => { const s = goodSummary(); s.gates.windows_adapter_acl = { status: 'FAIL' }; return s; })(), /windows_adapter_acl is FAIL/);
  await refuse('interop containment unverified', (() => { const s = goodSummary(); s.gates.wsl_interop_containment = { status: 'NOT_VERIFIED' }; return s; })(), /wsl_interop_containment is NOT_VERIFIED/);
  await refuse('fail', goodSummary({ overall: 'FAIL' }), /overall is FAIL/); await refuse('old', goodSummary({ generated_at: new Date(Date.now() - 48 * 3600e3).toISOString() }), /older than 24 hours/);
  await refuse('ci profile', goodSummary({ profile: 'linux-ci' }), /windows-wsl-kit/); await refuse('absent gate', (() => { const s = goodSummary(); delete s.gates.kit_lock_conformance; return s; })(), /absent/);
  await refuse('other release', goodSummary({ release: 'rel0' }), /not bound to the current release/);
  await refuse('forged: not recorded by Validate', goodSummary(), /not recorded by Validate/, () => fs.writeFileSync(e.sum, JSON.stringify({ ...goodSummary(), note: 'edited after Validate' })));
  await refuse('broker-planted journal record without the root-owned record file (NEW2-L3)', goodSummary(), /no summary record/, () => { const t = fs.readFileSync(e.sum, 'utf8'); fs.rmSync(`${e.sum}.record.json`); new Journal(path.join(e.state, 'lease-journal.jsonl')).append({ event: 'validation_summary', summary_sha256: crypto.createHash('sha256').update(t).digest('hex'), release: 'rel1' }); });
  e.store(goodSummary({ test_facts: ['kit_tests'] })); assert.ok(CTL.verifySummaryFile(e.sum, e.c, 'rel1', { HASM_SDK_ENV: 'production' }).some((w) => /test facts/.test(w)), 'test facts are never accepted in production'); assert.ok(!CTL.verifySummaryFile(e.sum, e.c, 'rel1', { HASM_SDK_ENV: 'test' }).some((w) => /test facts/.test(w)));
  await refuse('group/other writable', goodSummary(), /writable/, () => fs.chmodSync(e.sum, 0o666));
  e.store(goodSummary()); fs.chmodSync(e.sum, 0o644); r = await run(['activate', '--confirm-activation', '--summary', e.sum, '--release', 'rel1']); assert.equal(r.code, 0, JSON.stringify(r.json)); assert.equal(r.json.changed, true);
  assert.equal(JSON.parse(fs.readFileSync(e.cfg, 'utf8')).policy.local_workers_enabled, true); assert.ok(fs.existsSync(r.json.backup));
  const ev = new Journal(path.join(e.state, 'lease-journal.jsonl')).read().entries.map((x) => x.event); assert.ok(ev.includes('validation_summary') && ev.includes('activation'));
  r = await run(['activate', '--confirm-activation', '--summary', e.sum, '--release', 'rel1']); assert.equal(r.json.changed, false);
});
test('activate: in production no --summary, no --config, no --release and no test environment can force it; an installed release ignores HASM_SDK_ENV=test', async () => {
  const e = ctlEnv(); e.store(goodSummary());
  for (const args of [['activate', '--confirm-activation', '--summary', e.sum], ['activate', '--confirm-activation', '--config', e.cfg], ['activate', '--confirm-activation', 'extra']]) { const r = await capture(() => CTL.main(args, { HASM_SDK_ENV: 'production' })); assert.equal(r.code, 17, args.join(' ')); assert.match(r.json.error, /CONFIG_REFUSED|ACTIVATION_REFUSED/); }
  assert.equal(JSON.parse(fs.readFileSync(e.cfg, 'utf8')).policy.local_workers_enabled, false);
  const U = require('../broker/util.js'); assert.equal(U.effectiveEnv({ HASM_SDK_ENV: 'test' }, '/opt/hasm-sdk/releases/0123456789abcdef/scripts/ops/local-sdk/broker').HASM_SDK_ENV, 'production'); assert.equal(U.effectiveEnv({ HASM_SDK_ENV: 'test' }, '/home/x/checkout/scripts/ops/local-sdk/broker').HASM_SDK_ENV, 'test');
  const R = path.resolve(__dirname, '..', '..', '..', '..'); const inst = F.tmp('lsinst2-'); const rel = path.join(inst, 'opt/hasm-sdk/releases/0123456789abcdef'); fs.mkdirSync(path.dirname(rel), { recursive: true }); fs.cpSync(path.join(R, 'scripts/ops/local-sdk'), path.join(rel, 'scripts/ops/local-sdk'), { recursive: true });
  const r = spawnSync(process.execPath, [path.join(rel, 'scripts/ops/local-sdk/broker/local-sdk-ctl.js'), 'activate', '--confirm-activation', '--config', e.cfg, '--summary', e.sum], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } });
  assert.equal(r.status, 17); assert.match(r.stdout, /CONFIG_REFUSED/); assert.equal(JSON.parse(fs.readFileSync(e.cfg, 'utf8')).policy.local_workers_enabled, false);
  const b = spawnSync(process.execPath, [path.join(rel, 'scripts/ops/local-sdk/broker/local-sdk-broker.js'), '--config', e.cfg, 'status'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); assert.notEqual(b.status, 0, 'an installed broker applies the root-ownership check even when HASM_SDK_ENV=test is inherited'); assert.match(b.stdout, /root-owned|not usable|writable|refused/);
});
test('deactivate and rollback: workers go back to false (idempotent); rollback restores the backup but never leaves workers enabled', async () => {
  const e = ctlEnv(); const run = (a) => capture(() => e.run(a)); e.store(goodSummary()); await run(['activate', '--confirm-activation', '--summary', e.sum, '--release', 'rel1']);
  let r = await run(['deactivate']); assert.equal(r.json.changed, true); assert.equal(JSON.parse(fs.readFileSync(e.cfg, 'utf8')).policy.local_workers_enabled, false); r = await run(['deactivate']); assert.equal(r.json.changed, false);
  const bdir = path.join(e.d, 'bk'); const t = '20260101T000000Z-owner'; fs.mkdirSync(path.join(bdir, t)); fs.writeFileSync(path.join(bdir, t, 'broker.json'), JSON.stringify({ state_dir: e.state, policy: { local_workers_enabled: true, pg_workers_default: 1 } }));
  r = await run(['rollback', '--timestamp', t]); assert.equal(r.code, 0, JSON.stringify(r.json)); const c = JSON.parse(fs.readFileSync(e.cfg, 'utf8')); assert.equal(c.policy.pg_workers_default, 1); assert.equal(c.policy.local_workers_enabled, false);
  r = await run(['rollback', '--timestamp', 'nope']); assert.equal(r.code, 17);
});
test('ctl: --config is refused in production and outside an installed release', async () => {
  const e = ctlEnv(); const r = await capture(() => CTL.main(['--config', e.cfg, 'deactivate'], { HASM_SDK_ENV: 'production' })); assert.equal(r.code, 17); assert.match(r.json.error, /CONFIG_REFUSED/);
});

// ------------------------------------------------------------- drain (root side) takes only the validated names
rt('drain: only <rid>__<shard>.req names are used, content is never read, the result is written root-owned, the request removed', () => {
  const { drainOnce, NAME_RE } = require('../pg-boundary/drain.js'); const area = fs.mkdtempSync('/var/lib/hasm-lsdr-'); fs.chmodSync(area, 0o755);
  try {
    const state = path.join(area, 'state'); fs.mkdirSync(path.join(state, 'pg-queue'), { recursive: true }); fs.chmodSync(state, 0o750); fs.chmodSync(path.join(state, 'pg-queue'), 0o750);
    const cfg = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: 59871, gid: 59871 }, pin_root: '/a', work_root: '/b', worker_root: '/c', results_root: '/d', broker_state_dir: state, broker_config: '/e', status_root: path.join(area, 'pg-status'), test_mode: true };
    const cf = path.join(area, 'c.json'); fs.writeFileSync(cf, JSON.stringify(cfg)); const q = path.join(state, 'pg-queue');
    const rid = 'RSV-20261212T100000Z-ab12'; fs.writeFileSync(path.join(q, `${rid}__pg-all.req`), '{"shard":"../../etc/passwd"}'); fs.writeFileSync(path.join(q, 'evil;rm.req'), 'x'); fs.writeFileSync(path.join(q, `${rid}__a b.req`), 'x');
    fs.mkdirSync(path.join(area, 'pg-status'), { mode: 0o755 }); const victim = path.join(area, 'victim.txt'); fs.writeFileSync(victim, 'root-owned data'); fs.symlinkSync(victim, path.join(q, `${rid}__pg-all.done`));   // a planted link in the broker-writable queue
    const calls = []; const out = drainOnce(cf, { HASM_SDK_ENV: 'test' }, (c, argv) => { calls.push(argv); return { exit: 17, summary: { refused: 'x' } }; });
    assert.deepEqual(calls, [['--reservation-id', rid, '--shard', 'pg-all']]); assert.equal(out.length, 1); assert.ok(!fs.existsSync(path.join(q, `${rid}__pg-all.req`))); const done = JSON.parse(fs.readFileSync(path.join(area, 'pg-status', rid, 'pg-all.done'), 'utf8')); assert.equal(done.exit, 17); assert.equal(fs.readFileSync(victim, 'utf8'), 'root-owned data', 'root never wrote through the planted symlink'); assert.equal(fs.statSync(path.join(area, 'pg-status', rid, 'pg-all.done')).uid, 0);
    const fifo = path.join(q, `${rid}__fifo.req`); spawnSync('/usr/bin/mkfifo', [fifo]); const out2 = drainOnce(cf, { HASM_SDK_ENV: 'test' }, () => { throw new Error('must not run'); }); assert.ok(out2.some((o) => o.refused), 'a FIFO request is refused and removed, never opened');
    assert.ok(NAME_RE.test(`${rid}__pg-all.req`) && !NAME_RE.test(`${rid}__../x.req`));
  } finally { fs.rmSync(area, { recursive: true, force: true }); }
});

// ------------------------------------------------------------- task CLI: verifier path check, brief with the fence trailer, validation
const TASK = path.join(__dirname, '..', 'task', 'local-sdk-task.js');
const task = (...a) => { const r = spawnSync(process.execPath, [TASK, ...a], { encoding: 'utf8' }); return { code: r.status, j: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
test('task: validate / path-check use the verifier (allowed_files, forbidden, built-in protected paths, traversal, outside worktree)', () => {
  const d = F.tmp(); const rsv = F.rsvAt(Date.now(), { worktree: '/work/ls-001' }); const f = path.join(d, 'r.json'); fs.writeFileSync(f, JSON.stringify(rsv));
  assert.equal(task('validate', '--reservation', f).code, 0);   // validate needs no broker
  const ok = (p) => task('path-check', '--reservation', f, '--path', p, '--trust-supplied').code === 0;
  assert.ok(ok('docs/evidence/ls-001/a.md')); assert.ok(ok('/work/ls-001/docs/evidence/ls-001/a.md'));
  for (const p of ['src/a.cs', '.github/workflows/x.yml', 'CLAUDE.md', 'tools/verify/a.js', 'scripts/ops/local-sdk/lib.js', '../etc/passwd', '/etc/passwd', 'docs/evidence/ls-001/../../x', '.git/config', 'docs/evidence/ls-001/a.md::$DATA']) assert.equal(ok(p), false, p);
  const b64 = Buffer.from(JSON.stringify(rsv)).toString('base64'); assert.equal(task('path-check', '--reservation-b64', b64, '--path', 'docs/evidence/ls-001/x', '--trust-supplied').code, 0);
  fs.writeFileSync(f, JSON.stringify({ ...rsv, allowed_files: ['**'] })); assert.equal(task('validate', '--reservation', f).code, 16);
});
test('task: the CLI has no GitHub write path (fetch is a read-only git fetch; no gh, no API call, no push other than the reservation branch)', () => {
  const t = fs.readFileSync(TASK, 'utf8'); assert.ok(!/api\.github|\bgh\b|curl|fetch\(|https?:\/\//.test(t)); assert.ok(!/'push', '--force|\+refs|--delete/.test(t));
  assert.match(t, /'push', 'origin', `\$\{head\}:refs\/heads\/\$\{rsv\.branch\}`/);
});
test('task fetch --file stages a reservation file; brief and checkpoint need the broker (fail closed without a socket)', () => {
  const d = F.tmp(); const f = path.join(d, 'r.json'); fs.writeFileSync(f, JSON.stringify(F.rsvAt(Date.now()))); const r = task('fetch', '--file', f, '--out', path.join(d, 'in')); assert.equal(r.code, 0); assert.equal(r.j.staged.length, 1);
  const cfg = path.join(d, 'b.json'); fs.writeFileSync(cfg, JSON.stringify({ admission: { socket_path: path.join(d, 'none.sock') } }));
  const b = task('brief', '--config', cfg, '--reservation', f, '--out', path.join(d, 'b.md')); assert.equal(b.code, 3); assert.match(b.j.error, /cannot reach the broker/);
});

// ------------------------------------------------------------- review NEW-H1: the worker never runs git; the broker-side `commit` stages ONLY verifier-allowed paths with fixed argv
const gitq = (cwd, ...a) => spawnSync('/usr/bin/git', ['-C', cwd, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'core.hooksPath=/dev/null', ...a], { encoding: 'utf8' });
function mkWt() {
  const d = F.tmp('lswt-'); gitq(d, 'init', '-q', '-b', 'local/LS-001-pg-validation'); fs.mkdirSync(path.join(d, 'src')); fs.writeFileSync(path.join(d, 'src/a.cs'), 'x'); gitq(d, 'add', '-A'); gitq(d, 'commit', '-q', '-m', 'base');
  const base = gitq(d, 'rev-parse', 'HEAD').stdout.trim(); const rsv = F.rsvAt(Date.now(), { base_sha: base, worktree: d, branch: 'local/LS-001-pg-validation' });
  const f = path.join(F.tmp(), 'r.json'); fs.writeFileSync(f, JSON.stringify(rsv)); return { d, rsv, f, base };
}
const commitCli = (f, extra = []) => { const r = spawnSync(process.execPath, [TASK, 'commit', '--reservation', f, '--trust-supplied', ...extra], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); return { code: r.status, j: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
test('task commit: stages only verifier-allowed paths, adds the fencing trailer itself, refuses everything else without staging anything', () => {
  const w = mkWt(); fs.mkdirSync(path.join(w.d, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(w.d, 'docs/evidence/ls-001/x.md'), 'ok');
  let r = commitCli(w.f); assert.equal(r.code, 0, JSON.stringify(r.j)); assert.equal(r.j.committed, true); assert.match(gitq(w.d, 'log', '-1', '--format=%B').stdout, new RegExp(`Local-SDK-Fence: ${w.rsv.reservation_id}:2`));
  const head = gitq(w.d, 'rev-parse', 'HEAD').stdout.trim();
  fs.writeFileSync(path.join(w.d, 'docs/evidence/ls-001/y.md'), 'ok'); fs.writeFileSync(path.join(w.d, 'src/b.cs'), 'evil');
  r = commitCli(w.f); assert.equal(r.code, 16); assert.ok(r.j.refused.some((x) => x.code === 'FILE_NOT_ALLOWED' && x.path === 'src/b.cs')); assert.equal(gitq(w.d, 'rev-parse', 'HEAD').stdout.trim(), head); assert.equal(gitq(w.d, 'diff', '--cached', '--name-only').stdout.trim(), '', 'nothing was staged');
  fs.rmSync(path.join(w.d, 'src/b.cs')); fs.symlinkSync('/etc/passwd', path.join(w.d, 'docs/evidence/ls-001/link.md'));
  r = commitCli(w.f); assert.equal(r.code, 16, JSON.stringify(r.j)); assert.equal(gitq(w.d, 'diff', '--cached', '--name-only').stdout.trim(), '', 'a symlink is unstaged again'); assert.equal(gitq(w.d, 'rev-parse', 'HEAD').stdout.trim(), head);
  fs.rmSync(path.join(w.d, 'docs/evidence/ls-001/link.md'));
  for (const m of ['bad\nmsg', '$(id)', 'x'.repeat(300)]) { const q = commitCli(w.f, ['--message', m]); assert.notEqual(q.code, 0, m); }
});
test('task commit/checkpoint refuse a malicious repo config (core.fsmonitor, hooks, aliases, include) and never run planted hooks; the verifier allow-list is reused', () => {
  const marker = path.join(F.tmp(), 'pwned'); const w = mkWt(); fs.mkdirSync(path.join(w.d, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(w.d, 'docs/evidence/ls-001/x.md'), 'ok');
  fs.writeFileSync(path.join(w.d, '.git/hooks/pre-commit'), `#!/bin/sh\ntouch ${marker}\n`, { mode: 0o755 }); fs.writeFileSync(path.join(w.d, '.git/hooks/commit-msg'), `#!/bin/sh\ntouch ${marker}\n`, { mode: 0o755 });
  let r = commitCli(w.f); assert.equal(r.code, 0, JSON.stringify(r.j)); assert.ok(!fs.existsSync(marker), 'planted hooks never ran');
  for (const bad of [`[core]\n\tfsmonitor = touch ${marker}`, `[alias]\n\tx = !touch ${marker}`, `[include]\n\tpath = /etc/passwd`, `[core]\n\thooksPath = /tmp`, '[diff]\n\texternal = /bin/true']) {
    const cfg = fs.readFileSync(path.join(w.d, '.git/config'), 'utf8'); fs.writeFileSync(path.join(w.d, 'docs/evidence/ls-001/z.md'), String(Math.random()));
    fs.appendFileSync(path.join(w.d, '.git/config'), `\n${bad}\n`); r = commitCli(w.f); assert.notEqual(r.code, 0, bad); assert.match(r.j.error || '', /allow-list|include|unparsable/, bad); assert.ok(!fs.existsSync(marker), bad);
    fs.writeFileSync(path.join(w.d, '.git/config'), cfg);
  }
  const ck = spawnSync(process.execPath, [TASK, 'checkpoint', '--reservation', w.f, '--trust-supplied'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); assert.ok(!fs.existsSync(marker));
});
test('task: --trust-supplied and the test environment are refused in an installed release; the console never passes them', () => {
  const t = fs.readFileSync(TASK, 'utf8'); assert.match(t, /--trust-supplied is refused outside the test environment/);
  assert.ok(!/trust-supplied/.test(fs.readFileSync(path.join(__dirname, '..', 'console', 'hasm_console_v07.py'), 'utf8')));
});
rt('NEW-M5: in an INSTALLED release (production) a caller --summary is refused outright and a missing stored summary refuses; nothing changes', () => {
  const R = path.resolve(__dirname, '..', '..', '..', '..'); const pfx = fs.mkdtempSync('/var/lib/hasm-lskit-pfx-'); fs.chmodSync(pfx, 0o755);
  try {
    const rel = path.join(pfx, 'opt/hasm-sdk/releases/0123456789abcdef'); fs.mkdirSync(rel, { recursive: true }); fs.cpSync(path.join(R, 'scripts/ops/local-sdk'), path.join(rel, 'scripts/ops/local-sdk'), { recursive: true });
    fs.mkdirSync(path.join(pfx, 'etc/hasm-sdk'), { recursive: true }); const st = path.join(pfx, 'var/lib/hasm-sdk/state'); fs.mkdirSync(st, { recursive: true });
    const cfg = path.join(pfx, 'etc/hasm-sdk/broker.json'); fs.writeFileSync(cfg, JSON.stringify({ state_dir: st, policy: { local_workers_enabled: false } })); spawnSync('/usr/bin/chmod', ['-R', 'go-w', pfx]);
    const forged = path.join(pfx, 'forged.json'); fs.writeFileSync(forged, JSON.stringify(goodSummary({ release: '0123456789abcdef' })));
    const ctl = path.join(rel, 'scripts/ops/local-sdk/broker/local-sdk-ctl.js'); const run = (args, env) => { const r = spawnSync(process.execPath, [ctl, ...args], { encoding: 'utf8', env: { PATH: process.env.PATH, ...env } }); return { code: r.status, j: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
    for (const env of [{}, { HASM_SDK_ENV: 'production' }, { HASM_SDK_ENV: 'test' }]) {
      let r = run(['activate', '--confirm-activation', '--summary', forged], env); assert.equal(r.code, 17); assert.match(r.j.error, /--summary is not accepted in production/, JSON.stringify(env));
      r = run(['activate', '--confirm-activation'], env); assert.equal(r.code, 17); assert.match(r.j.error, /no validation summary/, JSON.stringify(env));
    }
    assert.equal(JSON.parse(fs.readFileSync(cfg, 'utf8')).policy.local_workers_enabled, false);
    // END TO END in the installed layout: the driver's storeSummary (root-owned file at the FIXED path + journal record) makes the SAME command succeed
    fs.mkdirSync(path.join(pfx, 'opt/hasm-sdk'), { recursive: true }); fs.symlinkSync(rel, path.join(pfx, 'opt/hasm-sdk/current'));
    const fixed = path.join(pfx, 'var/lib/hasm-sdk/validation-summary.json'); CTL.storeSummary(goodSummary({ release: '0123456789abcdef' }), fixed, { state_dir: st });
    spawnSync('/usr/bin/chmod', ['-R', 'go-w', pfx]);
    const r = run(['activate', '--confirm-activation'], { HASM_SDK_ENV: 'test' }); assert.equal(r.code, 0, JSON.stringify(r.j)); assert.equal(r.j.changed, true); assert.equal(JSON.parse(fs.readFileSync(cfg, 'utf8')).policy.local_workers_enabled, true);
  } finally { fs.rmSync(pfx, { recursive: true, force: true }); }
});

// V-23: the checkpoint [LOCAL-SYNC] text round-trips through the verifier's fence check (right token passes, a stale token is rejected).
test('V-23: checkpoint sync text carries the Local-SDK-Fence line and passes the verifier fence check; a stale token is rejected', () => {
  const T = require('../task/local-sdk-task.js'); const L = require('../lib.js');
  const rsv = F.rsvAt(Date.now(), { branch: 'local/LS-001-pg-validation' }); const tok = rsv.fencing_token;
  const mk = (t) => T.syncText(rsv, t, 'a'.repeat(40), rsv.branch, { time: '2026-12-13T00:00:00Z', tests: 'unit' }, { tokens: 1, usd: 0 }, true);
  assert.match(mk(tok), new RegExp(`^Local-SDK-Fence: ${rsv.reservation_id}:${tok}$`, 'm'));
  const facts = (body) => ({ commits: [], comments: [{ id: 1, body }] });
  assert.deepEqual(L.checkFence(rsv, facts(mk(tok)), tok), [], 'right token passes');
  assert.ok(L.checkFence(rsv, facts(mk(tok - 1)), tok).some((r) => r.code === 'STALE_WORKER'), 'stale fence token rejected');
  assert.ok(L.checkFence(rsv, facts(mk(tok)), tok + 1).some((r) => r.code === 'STALE_WORKER'), 'superseded reservation rejected');
  assert.ok(L.checkFence(rsv, facts(mk(tok).replace(/Local-SDK-Fence:.*\n/, '')), tok).some((r) => r.code === 'FENCE_MISSING'), 'a text without the fence line is rejected');
});

// ---- Windows encodings (F-01): a policy/reservation written by Windows PowerShell 5.1 carries a UTF-8 BOM or is UTF-16 with BOM. Tolerated: those three; everything else stays fail closed.
const LIB = require('../lib.js');
const ENC_DIR = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-enc-'));
const encFile = (name, buf) => { const f = path.join(ENC_DIR, name); fs.writeFileSync(f, buf); return f; };
const u16le = (s) => Buffer.concat([Buffer.from([0xff, 0xfe]), Buffer.from(s, 'utf16le')]);
const u16be = (s) => { const b = Buffer.from(s, 'utf16le'); b.swap16(); return Buffer.concat([Buffer.from([0xfe, 0xff]), b]); };
const POL = JSON.stringify(OWNER, null, 1).replace(/\n/g, '\r\n');
test('encoding: readKitPolicy accepts plain UTF-8, UTF-8 BOM, UTF-16 LE BOM and UTF-16 BE BOM (identical result)', () => {
  const plain = KP.readKitPolicy(encFile('p.json', Buffer.from(POL, 'utf8')));
  for (const [n, b] of [['bom.json', Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), Buffer.from(POL, 'utf8')])], ['le.json', u16le(POL)], ['be.json', u16be(POL)]]) assert.deepEqual(KP.readKitPolicy(encFile(n, b)), plain, n);
  assert.equal(plain.ignored_keys[0], 'owner_extra_key');
});
test('encoding: empty, BOM-only, truncated UTF-16, wrong content and non-BOM UTF-16 still fail closed with the same BrokerError code 3', () => {
  for (const [n, b] of [['empty', Buffer.alloc(0)], ['bomonly', Buffer.from([0xef, 0xbb, 0xbf])], ['le-bom-only', Buffer.from([0xff, 0xfe])], ['le-odd', Buffer.concat([u16le(POL), Buffer.from([0x41])]).subarray(0, 7)], ['nobom-utf16', Buffer.from(POL, 'utf16le')], ['garbage', Buffer.from([0xff, 0xfe, 0x00, 0xd8])], ['bad', Buffer.from('{', 'utf8')]]) {
    assert.throws(() => KP.readKitPolicy(encFile(n + '.json', b)), (e) => e.name === 'BrokerError' && e.code === 3 && /not valid JSON/.test(e.message), n);
  }
});
test('encoding: size cap of the kit policy file is kept (64 KiB)', () => { assert.throws(() => KP.readKitPolicy(encFile('big.json', Buffer.alloc(64 * 1024 + 1, 0x20))), (e) => e.code === 3 && /64 KiB/.test(e.message)); });
test('encoding: lib helper decodes the four forms and parseJsonText tolerates a leading BOM but keeps every other check', () => {
  assert.equal(LIB.decodeTextTolerant(Buffer.from('{"a":1}')), '{"a":1}'); assert.equal(LIB.decodeTextTolerant(Buffer.from('﻿{"a":1}')), '{"a":1}');
  assert.equal(LIB.decodeTextTolerant(u16le('{"a":"ا"}')), '{"a":"ا"}'); assert.equal(LIB.decodeTextTolerant(u16be('{"a":"ا"}')), '{"a":"ا"}'); assert.equal(LIB.decodeTextTolerant(Buffer.alloc(0)), '');
  assert.deepEqual(LIB.parseJsonText('﻿{"a":1}', 'x'), { a: 1 });
  assert.throws(() => LIB.parseJsonText('﻿{"a":1,"a":2}', 'x'), /duplicate/i); assert.throws(() => LIB.parseJsonText('﻿', 'x'), /invalid JSON/); assert.throws(() => LIB.parseJsonText('﻿[]', 'x'), /top level/);
  assert.throws(() => LIB.parseJsonText('﻿﻿{}', 'x'), /invalid JSON/, 'only ONE BOM is tolerated');
});
test('encoding: the task CLI reads a BOM or UTF-16 reservation file and the b64 hand-off with a BOM identically', () => {
  const T = path.join(__dirname, '..', 'task', 'local-sdk-task.js');
  const run = (a) => spawnSync(process.execPath, [T, ...a], { encoding: 'utf8', env: { ...process.env, HASM_SDK_ENV: 'test' } });
  const txt = '{"schema":"hasm-local-sdk-reservation/1"}';
  const base = run(['validate', '--reservation', encFile('r0.json', Buffer.from(txt))]);
  assert.ok(base.stdout.length > 0, base.stderr);
  for (const [n, b] of [['r1.json', Buffer.from('﻿' + txt)], ['r2.json', u16le(txt)]]) assert.equal(run(['validate', '--reservation', encFile(n, b)]).stdout, base.stdout, n);
  assert.equal(run(['validate', '--reservation-b64', Buffer.from('﻿' + txt).toString('base64')]).stdout, base.stdout);
});

// ------------------------------------------------------------- lifecycle fixes (F-01, F-06)
test('F-01: lib.js exports fenceCheck (the task checkpoint command depends on it)', () => {
  assert.equal(typeof F.L.fenceCheck, 'function'); assert.deepEqual(F.L.fenceCheck({ reservation_id: F.RID, fencing_token: 2 }, 'c', `x\n\nLocal-SDK-Fence: ${F.RID}:2`), []);
  assert.equal(F.L.fenceCheck({ reservation_id: F.RID, fencing_token: 2 }, 'c', 'x')[0].code, 'FENCE_MISSING');
});
test('F-06: commit and checkpoint on a missing or non-git worktree give a clear error, not "HEAD is on , not on the reservation branch"', () => {
  const d = F.tmp(); const missing = path.join(d, 'nope'); const f = path.join(d, 'r.json'); fs.writeFileSync(f, JSON.stringify(F.rsvAt(Date.now(), { worktree: missing })));
  for (const cmd of ['commit', 'checkpoint']) { const r = spawnSync(process.execPath, [TASK, cmd, '--reservation', f, '--trust-supplied'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); const j = JSON.parse(r.stdout); assert.equal(r.status, 17, cmd); assert.match(j.error, /does not exist: the owner must prepare it first/); assert.doesNotMatch(r.stdout, /HEAD is on/); }
  fs.mkdirSync(missing); const r = spawnSync(process.execPath, [TASK, 'commit', '--reservation', f, '--trust-supplied'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); assert.match(JSON.parse(r.stdout).error, /is not a git repository/);
});

// ------------------------------------------------------------- F-03: verify-push takes the live status as a FACT; the attested bytes stay untouched
const VERIFY_CLI = path.resolve(__dirname, '..', '..', 'local-sdk-verify.js');
function verifyPush(extraArgs, over = {}) {
  const d = F.tmp(); let orig = fs.readFileSync(path.resolve(__dirname, '..', '..', '..', '..', 'docs/local-sdk/examples/LS-001.reservation.filled-example.json'));
  const rsv = JSON.parse(orig.toString('utf8')); if (over.fileStatus) { rsv.status = over.fileStatus; orig = Buffer.from(JSON.stringify(rsv)); } const rf = path.join(d, 'r.json'); fs.writeFileSync(rf, orig);
  const head = 'b'.repeat(40);
  const facts = { expected_cloud_login: 'cloud-bot', issuer_attestation: { author_login: 'cloud-bot', commit_sha: 'c'.repeat(40), branch: 'local-sdk-coordination', file_sha256: crypto.createHash('sha256').update(over.hashOf || orig).digest('hex'), signature_verified: true },
    enforcement: { mode: 'detection_only' }, lock: { state: 'ACTIVE', owner: 'session_EXAMPLE', lock_seq: 1 }, branch: rsv.branch,
    git: { base_sha: rsv.base_sha, head_sha: head, base_is_ancestor: true, entries: [{ status: 'A', mode_old: '000000', mode_new: '100644', path: 'docs/evidence/ls-001/RESULT.md' }] },
    commits: [{ sha: head, message: `x\n\nLocal-SDK-Fence: ${rsv.reservation_id}:1` }], comments: [] };
  const ff = path.join(d, 'f.json'); fs.writeFileSync(ff, JSON.stringify(facts));
  const r = spawnSync(process.execPath, [VERIFY_CLI, 'verify-push', '--reservation', rf, '--facts', ff, '--now', '2026-12-12T10:05:00Z', '--current-token', '1', ...extraArgs], { encoding: 'utf8' });
  return { code: r.status, v: JSON.parse(r.stdout), after: fs.readFileSync(rf), orig };
}
test('F-03: verify-push on the ORIGINAL attested bytes (status RESERVED) passes with --live-status IN_PROGRESS, and fails closed without it or with another live status; the bytes are never changed', () => {
  const ok = verifyPush(['--live-status', 'IN_PROGRESS']); assert.equal(ok.code, 0, JSON.stringify(ok.v.reasons)); assert.equal(ok.v.facts.attested, true); assert.ok(ok.after.equals(ok.orig));
  assert.equal(verifyPush([]).code, 12, 'no live status fact: fail closed (a RESERVED file is not IN_PROGRESS)');
  for (const s of ['RESERVED', 'PAUSED', 'STALE', 'DONE']) { const x = verifyPush(['--live-status', s]); assert.equal(x.code, 12, s); assert.ok(x.v.reasons.some((r) => r.code === 'STATUS_NOT_ACTIVE'), s); }
});
test('F-03: attestation strength is unchanged: a hash computed over different bytes is still refused (ATTESTATION_HASH_MISMATCH), also with the live status supplied', () => {
  const x = verifyPush(['--live-status', 'IN_PROGRESS'], { hashOf: Buffer.from('some edited copy') }); assert.equal(x.code, 12); assert.ok(x.v.reasons.some((r) => r.code === 'ATTESTATION_HASH_MISMATCH'));
});

// ------------------------------------------------------------- F-08: usage handling and run-scoped cleanup of the reserved test uid range
const DRIVER = path.join(__dirname, 'validate-driver.js');
test('F-08: validate driver and validate.sh handle --help and unknown flags with usage and exit 2 without starting any validation', () => {
  const t0 = Date.now();
  for (const args of [['--help'], ['-h'], ['--bogus'], ['--profile'], ['stray'], ['--profile', 'linux-ci', '--nope']]) {
    for (const cmd of [[process.execPath, DRIVER], ['/usr/bin/env', 'bash', path.resolve(__dirname, '..', '..', 'local-sdk-validate.sh')]]) {
      const r = spawnSync(cmd[0], [...cmd.slice(1), ...args], { encoding: 'utf8', timeout: 20000, env: { PATH: process.env.PATH } });
      assert.equal(r.status, 2, `${args.join(' ')}: ${r.stdout}${r.stderr}`); assert.match(r.stderr, /usage: local-sdk-validate\.sh/); assert.equal(r.stdout, '', 'no summary: nothing was validated');
    }
  }
  assert.ok(Date.now() - t0 < 30000, 'usage handling is immediate');
});
const SETPRIV = '/usr/bin/setpriv'; const ROOT = process.getuid && process.getuid() === 0 && fs.existsSync(SETPRIV);
test('F-08: cleanup of uids 59900-59999 kills only processes of THIS run; a process of another run in that range survives', { skip: !ROOT && 'needs root and setpriv (NOT VERIFIED)' }, async () => {
  const C = require('./cleanup.js'); const procs = [];
  spawnSync('/bin/sh', ['-c', `setsid ${SETPRIV} --reuid=59981 --regid=59981 --clear-groups /usr/bin/env -i /bin/sleep 311 >/dev/null 2>&1 &`]);   // FOREIGN: no run id in its environment, reparented away from us
  const mine = spawn(SETPRIV, ['--reuid=59982', '--regid=59982', '--clear-groups', '/bin/sleep', '312'], { stdio: 'ignore', detached: true }); mine.unref();   // OURS: child with the inherited run id
  const until = Date.now() + 5000; let foreign = [];
  while (Date.now() < until) { foreign = C.foreignProcesses(0).filter((i) => i.uid === 59981 && /sleep 311/.test(i.cmd)); if (foreign.length && C.testProcesses(0).some((i) => i.uid === 59982)) break; await new Promise((r) => setTimeout(r, 100)); }
  try {
    assert.equal(foreign.length, 1, 'the foreign process is visible and classified as foreign'); assert.ok(C.testProcesses(0).some((i) => i.uid === 59982 && /sleep 312/.test(i.cmd)), 'ours is classified as ours');
    const killed = C.killTestProcesses(0); assert.ok(killed.includes(mine.pid), 'our own process of the range is killed');
    await new Promise((r) => setTimeout(r, 300)); assert.ok(fs.existsSync(`/proc/${foreign[0].pid}`), 'the foreign process (another run, scrubbed environment) survived the cleanup');
    assert.ok(!C.testProcesses(0).some((i) => i.uid === 59982));
  } finally { for (const f of foreign) { const i = C.foreignProcesses(0).find((x) => x.pid === f.pid && x.start === f.start); if (i) { try { process.kill(i.pid, 'SIGKILL'); } catch (e) { /* gone */ } } } try { process.kill(mine.pid, 'SIGKILL'); } catch (e) { /* gone */ } void procs; }
});
test('F-08: the default fixture scrub removes only directories THIS run created (ledger); a look-alike directory of another run survives', { skip: !ROOT && 'needs root (NOT VERIFIED)' }, () => {
  const C = require('./cleanup.js'); const mineDir = fs.mkdtempSync('/var/lib/hasm-lsdr-'); const other = spawnSync('/usr/bin/mktemp', ['-d', '/var/lib/hasm-lsdr-XXXXXX'], { encoding: 'utf8' }).stdout.trim();
  try { const r = C.scrubFixtures(); assert.ok(r.dirs.includes(mineDir) && !r.dirs.includes(other)); assert.ok(!fs.existsSync(mineDir)); assert.ok(fs.existsSync(other), 'the other run\'s directory is left alone'); }
  finally { fs.rmSync(other, { recursive: true, force: true }); fs.rmSync(mineDir, { recursive: true, force: true }); }
});
test('F-03: with a live status the ATTESTED FILE must still say RESERVED: a re-attested copy edited to IN_PROGRESS is refused (the old workaround no longer passes)', () => {
  const x = verifyPush(['--live-status', 'IN_PROGRESS'], { fileStatus: 'IN_PROGRESS' }); assert.equal(x.code, 12, JSON.stringify(x.v.reasons));
  assert.ok(x.v.reasons.some((r) => r.code === 'STATUS_NOT_ACTIVE' && /attested file status/.test(r.detail)), JSON.stringify(x.v.reasons)); assert.equal(x.v.facts.attested, true, 'the hash itself matched: only the status rule refuses');
});
test('F-08/M2: a leaked process of THIS run with a scrubbed environment whose parent died is recognised through the process ledger, reported as residue and killed', { skip: !ROOT && 'needs root and setpriv (NOT VERIFIED)' }, async () => {
  const C = require('./cleanup.js'); assert.ok(process.env.HASM_LS_TRACK_ROOT, 'the tracker of the run is active');
  const parent = spawn('/bin/sh', ['-c', `${SETPRIV} --reuid=59983 --regid=59983 --clear-groups /usr/bin/env -i /bin/sleep 314 & sleep 1.5`], { stdio: 'ignore' });   // the sandboxed step: no run id in its environment
  await new Promise((r) => parent.on('close', r));                                  // the parent is gone: the step is now reparented
  const find = () => C.testProcesses(0).filter((i) => i.uid === 59983 && /sleep 314/.test(i.cmd));
  try {
    const left = find(); assert.equal(left.length, 1, 'the leaked process is classed as OURS (residue), not foreign'); assert.ok(!C.foreignProcesses(0).some((i) => i.uid === 59983));
    assert.ok(C.killTestProcesses(0).includes(left[0].pid)); await new Promise((r) => setTimeout(r, 300)); assert.equal(find().length, 0);
  } finally { for (const i of C.testProcesses(0).concat(C.foreignProcesses(0)).filter((x) => x.uid === 59983)) { try { process.kill(i.pid, 'SIGKILL'); } catch (e) { /* gone */ } } }
});
test('broker accepts the additive stale_holder_info field of the acquired reply (hint only: no fencing bump, no state change)', async () => {
  const { CommandLockProvider } = require('../broker/lock-provider.js');
  const p = new CommandLockProvider({ command: [process.execPath, path.join(__dirname, 'helpers', 'fake-mutex-helper.js')], name: 'Global\\HASM-BuildLock-v1', env: { PATH: process.env.PATH, FAKE_MUTEX_DIR: F.tmp(), FAKE_MUTEX_STALE_HINT: '1' } });
  const a = await p.acquire(1000); assert.ok(a.handle); assert.equal(a.handle.stale_holder_info, true); assert.equal(a.handle.abandoned, false); await p.release(a.handle);
});
