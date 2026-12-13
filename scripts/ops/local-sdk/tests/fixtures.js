'use strict';
require('./tmpguard');
// Shared test fixtures (no network, temp dirs only).
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawn } = require('child_process');
const L = require('../lib.js');
const BROKER_DIR = process.env.LSB_BROKER_DIR || path.join(__dirname, '..', 'broker');
const { Broker } = require(path.join(BROKER_DIR, 'broker.js'));
const { normalizeConfig } = require(path.join(BROKER_DIR, 'config.js'));
const { TestFlockProvider } = require(path.join(BROKER_DIR, 'lock-provider.js'));
const { StaticSampler, mkSample } = require(path.join(BROKER_DIR, 'sampler.js'));
const { iso, procStart } = require(path.join(BROKER_DIR, 'util.js'));

const T0 = Date.parse('2026-12-12T10:10:00Z');
const BASE = 'a'.repeat(40); const HEAD = 'b'.repeat(40);
const RID = 'RSV-20261212T100000Z-ab12';
const tmp = (p = 'lsb-') => fs.mkdtempSync(path.join(os.tmpdir(), p));
const rsvOf = (over = {}) => ({
  schema: 'hasm-local-sdk-reservation/1', reservation_id: RID, task_id: 'LS-001', issued_by: 'cloud-lead:session_X', lock_seq: 17,
  worker_id: 'local-sdk-1', fencing_token: 2, base_sha: BASE, branch: 'local/LS-001-pg-validation', worktree: '/work/ls-001',
  allowed_files: ['docs/evidence/ls-001/**'], forbidden: [], expected_tests: ['pg-all'],
  resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: true },
  issued_at: '2026-12-12T10:00:00Z', claim_deadline: '2026-12-12T10:30:00Z', expires_at: '2026-12-12T18:00:00Z',
  checkpoint_interval_min: 30, stale_after_min: 60, acceptance: ['registry equality'], status: 'RESERVED', ...over,
});
const attFacts = (text, over = {}) => ({
  expected_cloud_login: 'cloud-bot',
  issuer_attestation: { author_login: 'cloud-bot', commit_sha: 'c'.repeat(40), branch: 'local-sdk-coordination', file_sha256: L.sha256(Buffer.from(text, 'utf8')), signature_verified: true },
  enforcement: { mode: 'server_enforced', worker_login: 'hasm-local-worker', ruleset_branch_prefix: 'local/', worker_can_push_protected: false, workflow_scope: false, required_status: true },
  lock: { state: 'ACTIVE', owner: 'session_X', lock_seq: 17 }, ...over,
});
function clock(t = T0) { const c = { t, now: () => c.t, adv: (ms) => { c.t += ms; } }; return c; }
function spawnSleeper() {
  const c = spawn('/bin/sleep', ['300'], { stdio: 'ignore' });
  return { child: c, pid: c.pid, start: procStart(c.pid), kill: () => { try { c.kill('SIGKILL'); } catch (e) { /* gone */ } } };
}
const cfgOf = (dir, policy = {}, extra = {}) => normalizeConfig({
  test_mode: true,
  state_dir: path.join(dir, 'state'),
  lock: { provider: 'test-flock', flock_path: path.join(dir, 'build.lock'), timeout_ms: 1500, heavy_timeout_ms: 1500 },
  sampler: { provider: 'static', samples: 2, interval_s: 30, max_age_s: 120 },
  policy: { local_workers_enabled: true, ...policy }, ...extra,
});
// deriveFacts: unit tests of the lifecycle supply the facts through the request (pass-through); `realDerive: true` uses the broker's real worktree derivation.
function mkBroker({ dir = tmp(), policy = {}, clk = clock(), samples, killer, lockOverride, deriveFacts, realDerive = false } = {}) {
  const cfg = cfgOf(dir, policy);
  const sampler = new StaticSampler([samples || (() => mkSample({ ts: iso(clk.t) }))]);
  const kills = [];
  const b = new Broker(cfg, { lock: lockOverride || new TestFlockProvider({ path: cfg.lock.flock_path }), sampler, now: clk.now, sleep: async () => {}, ...(realDerive ? {} : { deriveFacts: deriveFacts || ((d, hint) => hint) }), killer: killer || ((pid, start) => { kills.push([pid, start]); return { killed: true }; }) });
  return { b, cfg, dir, clk, kills, sampler };
}
// Reserve + claim one reservation for local-sdk-1 and register the agent; returns the pieces.
async function activeWorker(ctx, over = {}, agent = 1) {
  const sl = spawnSleeper();
  const id = `local-sdk-${agent}`;
  const rsv = rsvOf({ worker_id: id, reservation_id: over.reservation_id || RID, ...over });
  const text = JSON.stringify(rsv);
  const r1 = await ctx.b.reserve({ text, facts: attFacts(text) });
  if (r1.exit !== 0) throw new Error('reserve failed ' + JSON.stringify(r1.verdict.reasons));
  await ctx.b.register(id, sl.pid, sl.start);
  const claim = { reservation_id: rsv.reservation_id, fencing_token: rsv.fencing_token, base_sha: BASE, worker_id: id, claimed_at: iso(ctx.clk.t) };
  const r2 = await ctx.b.claim({ reservation_id: rsv.reservation_id, claim, facts: { lock: attFacts(text).lock, claim_server_time: iso(ctx.clk.t) } });
  if (r2.exit !== 0) throw new Error('claim failed ' + JSON.stringify(r2.verdict.reasons));
  return { sl, rsv, text, id };
}
// A reservation valid at the given instant (id timestamp equals issued_at; 6 hours of life).
function rsvAt(ms, over = {}) {
  const f = (m) => new Date(m).toISOString().slice(0, 19) + 'Z';
  const issued = f(ms - 60000);
  return rsvOf({ reservation_id: `RSV-${issued.replace(/[-:]/g, '')}-ab12`, issued_at: issued, claim_deadline: f(ms + 1800e3), expires_at: f(ms + 6 * 3600e3), ...over });
}
module.exports = { rsvAt, L, T0, BASE, HEAD, RID, tmp, rsvOf, attFacts, clock, spawnSleeper, cfgOf, mkBroker, activeWorker, BROKER_DIR, iso, mkSample, StaticSampler, Broker, TestFlockProvider, normalizeConfig };
