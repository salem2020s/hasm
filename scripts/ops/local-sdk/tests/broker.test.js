'use strict';
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { spawn } = require('child_process');
const F = require('./fixtures.js');
const { Journal } = require(path.join(F.BROKER_DIR, 'journal.js'));
const { atomicWriteJson, identityAlive } = require(path.join(F.BROKER_DIR, 'util.js'));

const sleepers = []; test.after(() => sleepers.forEach((s) => s.kill()));
const sl = () => { const s = F.spawnSleeper(); sleepers.push(s); return s; };
const rejectsCode = async (p, code, re) => { try { await p; assert.fail('expected rejection'); } catch (e) { if (e.code === 'ERR_ASSERTION') throw e; assert.equal(e.code, code, e.message); if (re) assert.match(e.message, re); } };

// ------------------------------------------------------------- disabled by default
test('workers disabled: register, admit, claim and heavy all refuse (exit 19)', async () => {
  const ctx = F.mkBroker({ policy: { local_workers_enabled: false } });
  const s = sl();
  await rejectsCode(ctx.b.register('local-sdk-1', s.pid, s.start), 19);
  await rejectsCode(ctx.b.admit({ agent_id: 'local-sdk-1', job_id: 'j', reservation_id: F.RID, fencing_token: 2 }), 19);
  await rejectsCode(ctx.b.claim({ reservation_id: F.RID, claim: {} }), 19);
  await rejectsCode(ctx.b.runHeavy({ agent_id: 'local-sdk-1', reservation_id: F.RID, fencing_token: 2, job_id: 'h' }, async () => 1), 19);
});
test('workers disabled by default config value', () => { assert.equal(F.normalizeConfig({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'test-flock', flock_path: '/tmp/l' }, sampler: { provider: 'static' } }).policy.local_workers_enabled, false); });

// ------------------------------------------------------------- agents
test('agents: register, heartbeat, deregister', async () => {
  const ctx = F.mkBroker(); const s = sl();
  const r = await ctx.b.register('local-sdk-1', s.pid, s.start); assert.equal(r.active_agents, 1);
  assert.equal((await ctx.b.heartbeat('local-sdk-1')).hb_seq, 1);
  await ctx.b.deregister('local-sdk-1'); assert.deepEqual((await ctx.b.status()).agents, []);
});
test('agents: count limit 2 is enforced at admission of the third', async () => {
  const ctx = F.mkBroker(); const a = sl(); const b = sl(); const c = sl();
  await ctx.b.register('local-sdk-1', a.pid, a.start); await ctx.b.register('local-sdk-2', b.pid, b.start);
  await rejectsCode(ctx.b.register('local-sdk-3', c.pid, c.start), 17, /AGENT_LIMIT/);
});
test('agents: limit 4 only with owner ceiling', async () => {
  const ctx = F.mkBroker({ policy: { local_agent_limit: 4, owner_ceiling_approved: true } });
  for (let i = 1; i <= 4; i++) { const s = sl(); await ctx.b.register(`local-sdk-${i}`, s.pid, s.start); }
  const s = sl(); await rejectsCode(ctx.b.register('local-sdk-5', s.pid, s.start), 17, /AGENT_LIMIT/);
});
test('agents: duplicate id, bad id, bad identity are refused', async () => {
  const ctx = F.mkBroker(); const s = sl(); await ctx.b.register('local-sdk-1', s.pid, s.start);
  await rejectsCode(ctx.b.register('local-sdk-1', s.pid, s.start), 17, /already/);
  await rejectsCode(ctx.b.register('evil', s.pid, s.start), 17);
  const t = sl(); await rejectsCode(ctx.b.register('local-sdk-2', t.pid, '1'), 17, /identity/);
});
test('agents: stale heartbeat is reaped and frees the slot', async () => {
  const ctx = F.mkBroker(); const a = sl(); const b = sl(); const c = sl();
  await ctx.b.register('local-sdk-1', a.pid, a.start); await ctx.b.register('local-sdk-2', b.pid, b.start);
  ctx.clk.adv(60 * 1000 * 3 + 1000);
  await ctx.b.heartbeat('local-sdk-2').catch(() => {});
  const r = await ctx.b.register('local-sdk-3', c.pid, c.start); assert.equal(r.active_agents, 1);
});
test('agents: heartbeats within the window keep the agent', async () => {
  const ctx = F.mkBroker(); const a = sl(); await ctx.b.register('local-sdk-1', a.pid, a.start);
  for (let i = 0; i < 5; i++) { ctx.clk.adv(100 * 1000); await ctx.b.heartbeat('local-sdk-1'); }
  assert.deepEqual((await ctx.b.status()).agents, ['local-sdk-1']);
});
test('agents: a dead process (PID+start) is reaped even with fresh heartbeat', async () => {
  const ctx = F.mkBroker(); const a = sl(); await ctx.b.register('local-sdk-1', a.pid, a.start);
  a.kill(); await new Promise((r) => setTimeout(r, 200));
  await rejectsCode(ctx.b.heartbeat('local-sdk-1'), 17, /AGENT_UNKNOWN/);
});
test('agents: heartbeat of an unknown agent is refused', async () => { await rejectsCode(F.mkBroker().b.heartbeat('local-sdk-9'), 17); });
test('agents: PID reuse (same pid, other start time) is not alive', () => { assert.equal(identityAlive(process.pid, '1'), false); });

// ------------------------------------------------------------- admission
const admitArgs = (w, over = {}) => ({ agent_id: w.id, job_id: 'job1', reservation_id: w.rsv.reservation_id, pg_workers: 1, fencing_token: w.rsv.fencing_token, ...over });
test('admit: healthy host admits and journals the lease', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  const r = await ctx.b.admit(admitArgs(w)); assert.equal(r.admitted, true); assert.equal(r.active_pg_workers, 1);
  assert.equal(ctx.b.journal.openLeases().length, 1);
});
test('admit: default pg workers is 2', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  assert.equal((await ctx.b.admit(admitArgs(w, { pg_workers: undefined }))).pg_workers, 2);
});
test('admit: above the reservation share is refused', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await rejectsCode(ctx.b.admit(admitArgs(w, { pg_workers: 3 })), 17, /RESOURCE_EXCEEDED/);
});
test('admit: global maximum of 3 across workers', async () => {
  const ctx = F.mkBroker();
  const w1 = await F.activeWorker(ctx, { resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: false } }, 1); sleepers.push(w1.sl);
  const w2 = await F.activeWorker(ctx, { reservation_id: 'RSV-20261212T100100Z-cd34', issued_at: '2026-12-12T10:01:00Z', branch: 'local/LS-002-x', allowed_files: ['docs/evidence/ls-002/**'], task_id: 'LS-002', resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: false } }, 2); sleepers.push(w2.sl);
  await ctx.b.admit(admitArgs(w1, { pg_workers: 2 }));
  await ctx.b.admit(admitArgs(w2, { job_id: 'job2', pg_workers: 1 }));
  await rejectsCode(ctx.b.admit(admitArgs(w2, { job_id: 'job3', pg_workers: 1 })), 17, /PG_WORKERS_MAX/);
});
test('admit: CPU at 70 percent is refused and nothing is written', async () => {
  const ctx = F.mkBroker({ samples: () => F.mkSample({ ts: F.iso(F.T0), cpu_pct: 70 }) }); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  const before = JSON.stringify((await ctx.b.status()).jobs);
  await rejectsCode(ctx.b.admit(admitArgs(w)), 17, /CPU_NOT_BELOW/); assert.equal(JSON.stringify((await ctx.b.status()).jobs), before);
});
test('admit: above 85 percent reports stop-admitting; running leases are untouched', async () => {
  let hot = false; const ctx = F.mkBroker({ samples: () => F.mkSample({ ts: F.iso(F.T0), cpu_pct: hot ? 95 : 10 }) }); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await ctx.b.admit(admitArgs(w)); hot = true;
  try { await ctx.b.admit(admitArgs(w, { job_id: 'job2' })); assert.fail('x'); } catch (e) { assert.equal(e.extra.stop, true); }
  assert.deepEqual((await ctx.b.status()).jobs, ['job1']); assert.equal(ctx.kills.length, 0, 'no running test is terminated');
});
test('admit: RAM below 4 GiB refused', async () => {
  const ctx = F.mkBroker({ samples: () => F.mkSample({ ts: F.iso(F.T0), ram_available_gib: 3 }) }); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await rejectsCode(ctx.b.admit(admitArgs(w)), 17, /RAM_BELOW/);
});
test('admit: stale fencing token is refused with 14', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await rejectsCode(ctx.b.admit(admitArgs(w, { fencing_token: 1 })), 14, /STALE_WORKER/);
});
test('admit: another worker cannot use a reservation it does not own', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl); const o = sl(); await ctx.b.register('local-sdk-2', o.pid, o.start);
  await rejectsCode(ctx.b.admit(admitArgs(w, { agent_id: 'local-sdk-2' })), 17, /another worker/);
});
test('admit: reservation must be IN_PROGRESS; unknown agent refused; duplicate job refused', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await rejectsCode(ctx.b.admit(admitArgs(w, { agent_id: 'local-sdk-7' })), 17, /AGENT_UNKNOWN/);
  await ctx.b.admit(admitArgs(w)); await rejectsCode(ctx.b.admit(admitArgs(w)), 17, /already admitted/);
  await rejectsCode(ctx.b.admit(admitArgs(w, { reservation_id: 'RSV-20261212T100000Z-ffff', job_id: 'x' })), 17, /IN_PROGRESS/);
});
test('admit: invalid job id refused', async () => { const ctx = F.mkBroker(); await rejectsCode(ctx.b.admit({ agent_id: 'local-sdk-1', job_id: '../x', reservation_id: F.RID, fencing_token: 2 }), 17); });
test('admit: release frees the worker share', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await ctx.b.admit(admitArgs(w, { pg_workers: 2 })); await rejectsCode(ctx.b.admit(admitArgs(w, { job_id: 'job2' })), 17);
  await ctx.b.release('job1'); await ctx.b.admit(admitArgs(w, { job_id: 'job2' }));
  assert.equal(ctx.b.journal.openLeases().length, 1);
});

// ------------------------------------------------------------- single-lock atomicity (critical rule 1)
class SpyLock { constructor(inner) { this.inner = inner; this.held = false; this.ev = []; } async acquire(t, h) { const r = await this.inner.acquire(t, h); this.ev.push(r.busy ? 'busy' : 'acquire'); if (r.handle) this.held = true; return r; } async release(h) { this.ev.push('release'); this.held = false; return this.inner.release(h); } }
test('atomicity: a busy lock refuses admission and leaves the state untouched', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  const holder = new F.TestFlockProvider({ path: ctx.cfg.lock.flock_path }); const h = await holder.acquire(1000);
  const epoch = (await ctx.b.status()).epoch;
  await rejectsCode(ctx.b.admit(admitArgs(w)), 18, /LOCK_BUSY/);
  assert.equal((await ctx.b.status()).epoch, epoch); assert.deepEqual((await ctx.b.status()).jobs, []);
  await holder.release(h.handle); await ctx.b.admit(admitArgs(w));
});
test('atomicity: the state file is written only while the lock is held (one acquire, one release)', async () => {
  const inner = new F.TestFlockProvider({ path: path.join(F.tmp(), 'l') }); const spy = new SpyLock(inner);
  const ctx = F.mkBroker({ lockOverride: spy }); const w = await F.activeWorker(ctx); sleepers.push(w.sl); spy.ev.length = 0;
  const realRename = fs.renameSync; const seen = [];
  fs.renameSync = (a, b) => { if (String(b).endsWith('state.json')) seen.push(spy.held); return realRename(a, b); };
  try { await ctx.b.admit(admitArgs(w)); } finally { fs.renameSync = realRename; }
  assert.deepEqual(spy.ev, ['acquire', 'release']); assert.deepEqual(seen, [true]);
});
function runProc(dir, lockPath, agent, job, rid, token) {
  return new Promise((res) => { const c = spawn(process.execPath, [path.join(__dirname, 'helpers', 'admit-proc.js'), dir, lockPath, agent, job, rid, token], { stdio: ['ignore', 'pipe', 'inherit'], env: { ...process.env, LSB_NOW: String(F.T0) } }); let o = ''; c.stdout.on('data', (d) => { o += d; }); c.on('close', () => res(JSON.parse(o.trim().split('\n').pop()))); });
}
test('atomicity: 8 concurrent processes admit at most 3 pg workers in total', async () => {
  const ctx = F.mkBroker({ policy: {} }); const dir = ctx.dir;
  const w = await F.activeWorker(ctx, { resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 3, heavy_build_slot: false } }); sleepers.push(w.sl);
  // the processes run with the real clock: the reservation window is far in the future of "now"? use the real clock for reservation checks by keeping admit independent of the clock
  const out = await Promise.all(Array.from({ length: 8 }, (_, i) => runProc(dir, ctx.cfg.lock.flock_path, w.id, `jp${i}`, w.rsv.reservation_id, String(w.rsv.fencing_token))));
  const ok = out.filter((o) => o.ok).length;
  assert.equal(ok, 3, JSON.stringify(out)); assert.equal((await ctx.b.status()).pg_workers_active, 3);
  assert.equal(ctx.b.journal.openLeases().length, 3);
});

// ------------------------------------------------------------- crash recovery
test('recovery: orphaned pg lease is detected, cleaned by identity and the fencing token is bumped', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  const worker = sl();    // a pg worker process recorded in the lease
  await ctx.b.admit(admitArgs(w, { processes: [{ pid: worker.pid, start: worker.start }] }));
  const tok = (await ctx.b.status()).fencing_token;
  w.sl.kill(); await new Promise((r) => setTimeout(r, 200));    // holder dies (broker mutex was released by the OS)
  await ctx.b.withLock(async () => {});
  const st = await ctx.b.status();
  assert.equal(st.fencing_token, tok + 1); assert.deepEqual(st.jobs, []); assert.equal(st.last_recovery.length, 1);
  assert.deepEqual(ctx.kills, [[worker.pid, worker.start]]);
  const ev = ctx.b.journal.read().entries.map((e) => e.event);
  assert.ok(['orphan_detected', 'cleanup', 'lease_end', 'fence_bump'].every((x) => ev.includes(x)));
});
test('recovery: a lease of a live holder is NOT an orphan', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await ctx.b.admit(admitArgs(w)); await ctx.b.withLock(async () => {});
  assert.deepEqual((await ctx.b.status()).jobs, ['job1']); assert.equal(ctx.kills.length, 0);
});
test('recovery: the default killer signals only a matching PID+start identity, never a reused PID', async () => {
  const { Broker } = require(path.join(F.BROKER_DIR, 'broker.js'));
  const victim = sl(); const ctx = F.mkBroker(); const k = new Broker(ctx.cfg, { lock: new F.TestFlockProvider({ path: ctx.cfg.lock.flock_path }), sampler: ctx.sampler });
  const r = k.killer(victim.pid, '1'); assert.equal(r.killed, false); assert.equal(identityAlive(victim.pid, victim.start), true);
  assert.equal(k.killer(victim.pid, victim.start).killed, true); await new Promise((r2) => setTimeout(r2, 100)); assert.equal(identityAlive(victim.pid, victim.start), false);
});
test('recovery: orphaned heavy lease (holder died, mutex released by the OS) is reported', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  ctx.b.journal.append({ event: 'lease_start', kind: 'heavy', job_id: 'h1', holder_id: w.id, pid: 999999, start: '1', resources: { heavy_build_slot: true }, reservation_id: w.rsv.reservation_id, fencing_token: 1 });
  await ctx.b.withLock(async () => {}); assert.equal((await ctx.b.status()).last_recovery[0].kind, 'heavy');
  assert.equal(ctx.b.journal.openLeases().length, 0);
});
test('recovery: without orphans the token is not bumped', async () => {
  const ctx = F.mkBroker(); await ctx.b.withLock(async () => {}); const t = (await ctx.b.status()).fencing_token; await ctx.b.withLock(async () => {}); assert.equal((await ctx.b.status()).fencing_token, t);
});

// ------------------------------------------------------------- heavy build slot
test('heavy: the slot is the mutex; a second admission during the build gets LOCK_BUSY', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  const second = F.mkBroker({ dir: ctx.dir, clk: ctx.clk });
  let inner;
  await ctx.b.runHeavy({ agent_id: w.id, reservation_id: w.rsv.reservation_id, fencing_token: 2, job_id: 'hb1' }, async () => {
    assert.equal(ctx.b.readState().heavy_holder.agent_id, w.id);
    inner = await second.b.admit(admitArgs(w)).then(() => 'admitted', (e) => e.code);
  });
  assert.equal(inner, 18); assert.equal(ctx.b.readState().heavy_holder, null); assert.equal(ctx.b.journal.openLeases().length, 0);
});
test('heavy: refused without the reserved slot, with a stale token or a foreign agent', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx, { resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: false } }); sleepers.push(w.sl);
  await rejectsCode(ctx.b.runHeavy({ agent_id: w.id, reservation_id: w.rsv.reservation_id, fencing_token: 2, job_id: 'x' }, async () => 1), 17, /not reserved/);
  const ctx2 = F.mkBroker(); const w2 = await F.activeWorker(ctx2); sleepers.push(w2.sl);
  await rejectsCode(ctx2.b.runHeavy({ agent_id: w2.id, reservation_id: w2.rsv.reservation_id, fencing_token: 1, job_id: 'x' }, async () => 1), 14);
});
test('heavy: slot is released when the build throws', async () => {
  const ctx = F.mkBroker(); const w = await F.activeWorker(ctx); sleepers.push(w.sl);
  await assert.rejects(ctx.b.runHeavy({ agent_id: w.id, reservation_id: w.rsv.reservation_id, fencing_token: 2, job_id: 'hb2' }, async () => { throw new Error('boom'); }), /boom/);
  assert.equal(ctx.b.readState().heavy_holder, null); await ctx.b.withLock(async () => {});
});

// ------------------------------------------------------------- state file
test('state: unreadable or wrong-schema state fails closed', async () => {
  const ctx = F.mkBroker(); await ctx.b.withLock(async () => {});
  fs.writeFileSync(path.join(ctx.cfg.state_dir, 'state.json'), '{bad'); await rejectsCode(ctx.b.withLock(async () => {}), 3);
  fs.writeFileSync(path.join(ctx.cfg.state_dir, 'state.json'), '{"schema":"x","epoch":0,"fencing_token":1}'); await rejectsCode(ctx.b.withLock(async () => {}), 3);
});
test('state: a concurrent writer that changed the epoch is detected (compare-and-swap)', async () => {
  const ctx = F.mkBroker(); await ctx.b.withLock(async () => {});
  await rejectsCode(ctx.b.withLock(async () => { const s = JSON.parse(fs.readFileSync(path.join(ctx.cfg.state_dir, 'state.json'), 'utf8')); s.epoch += 5; atomicWriteJson(path.join(ctx.cfg.state_dir, 'state.json'), s); }), 3, /epoch/);
});
test('state: epoch grows by one per mutation; no temp files are left behind', async () => {
  const ctx = F.mkBroker(); await ctx.b.withLock(async () => {}); const e = (await ctx.b.status()).epoch; await ctx.b.withLock(async () => {}); assert.equal((await ctx.b.status()).epoch, e + 1);
  assert.deepEqual(fs.readdirSync(ctx.cfg.state_dir).filter((f) => f.includes('.tmp.')), []);
});

// ------------------------------------------------------------- journal
test('journal: append-only hash chain, fsync file, torn tail tolerated, tamper detected', () => {
  const j = new Journal(path.join(F.tmp(), 'j.jsonl')); j.append({ event: 'lease_start', job_id: 'a' }); j.append({ event: 'lease_start', job_id: 'b' }); j.append({ event: 'lease_end', job_id: 'a' });
  assert.deepEqual(j.openLeases().map((e) => e.job_id), ['b']); assert.equal(j.read().corrupt.length, 0);
  fs.appendFileSync(j.file, '{"seq":4,"event":"lease_st'); const r = j.read(); assert.equal(r.torn_tail, true); assert.equal(r.corrupt.length, 0);
  j.append({ event: 'lease_end', job_id: 'b' }); assert.equal(j.openLeases().length, 0);
  const lines = fs.readFileSync(j.file, 'utf8').split('\n'); lines[1] = lines[1].replace('"b"', '"z"'); fs.writeFileSync(j.file, lines.join('\n'));
  assert.ok(j.read().corrupt.length > 0);
});
test('journal: seq numbers increase', () => { const j = new Journal(path.join(F.tmp(), 'j.jsonl')); const a = j.append({ event: 'x' }); const b = j.append({ event: 'y' }); assert.equal(b.seq, a.seq + 1); });
