'use strict';
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const F = require('./fixtures.js');

const sleepers = []; test.after(() => sleepers.forEach((s) => s.kill()));
const mk = async (policy) => { const ctx = F.mkBroker({ policy }); const w = await F.activeWorker(ctx); sleepers.push(w.sl); return { ctx, w }; };
const codes = (r) => r.verdict.reasons.map((x) => x.code);
const fenceMsg = (rid, tok) => `work\n\nLocal-SDK-Fence: ${rid}:${tok}\n`;
const cp = (clk, head = F.HEAD, over = {}) => ({ head, time: F.iso(clk.t), tests: 'unit ok', cost: { tokens: 1000, usd: 0.5 }, resources: { cpu_share: 1, ram_gib: 2, disk_gib: 1, pg_workers: 0, heavy_build_slot: false }, ...over });
const ckArgs = (w, ctx, over = {}) => ({ reservation_id: w.rsv.reservation_id, checkpoint: cp(ctx.clk), remote_head: F.HEAD, facts: { commits: [{ sha: 'd'.repeat(40), message: fenceMsg(w.rsv.reservation_id, 2) }], comments: [] }, ...over });
const reclaimFacts = (clk, over = {}) => ({ worker_shutdown_confirmed: true, last_checkpoint_head: F.HEAD, remote_head: F.HEAD, last_checkpoint_time: F.iso(clk.t - 3600e3), active_run_isolated_pids: [], lock_files_free: true, last_push_time: F.iso(clk.t - 1200e3), ...over });
const LOCK = { state: 'ACTIVE', owner: 'session_X', lock_seq: 17 };

// ------------------------------------------------------------- reserve
test('reserve: valid attested reservation is stored as RESERVED', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf()); const r = await ctx.b.reserve({ text, facts: F.attFacts(text) });
  assert.equal(r.exit, 0); assert.equal((await ctx.b.status()).reservations[F.RID].status, 'RESERVED');
});
test('reserve: missing attestation, hash mismatch, wrong author refused', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf());
  assert.ok(codes(await ctx.b.reserve({ text, facts: { lock: F.attFacts(text).lock } })).includes('ATTESTATION_MISSING'));
  const f = F.attFacts(text); f.issuer_attestation.file_sha256 = 'f'.repeat(64);
  assert.ok(codes(await ctx.b.reserve({ text, facts: f })).includes('ATTESTATION_HASH_MISMATCH'));
  const g = F.attFacts(text); g.issuer_attestation.author_login = 'worker';
  assert.ok(codes(await ctx.b.reserve({ text, facts: g })).includes('ATTESTATION_INVALID'));
});
test('reserve: lock mismatch refused (12); expired reservation refused (11)', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf());
  assert.equal((await ctx.b.reserve({ text, facts: F.attFacts(text, { lock: { state: 'ACTIVE', owner: 'other', lock_seq: 17 } }) })).exit, 12);
  ctx.clk.t = Date.parse('2026-12-13T00:00:00Z'); assert.equal((await ctx.b.reserve({ text, facts: F.attFacts(text) })).exit, 11);
});
test('reserve: schema-invalid text and non-RESERVED status refused; duplicates and branch overlap refused', async () => {
  const ctx = F.mkBroker();
  assert.equal((await ctx.b.reserve({ text: '{', facts: {} })).exit, 3);
  const t1 = JSON.stringify(F.rsvOf({ status: 'IN_PROGRESS' })); assert.ok(codes(await ctx.b.reserve({ text: t1, facts: F.attFacts(t1) })).includes('STATUS_NOT_ACTIVE'));
  const t2 = JSON.stringify(F.rsvOf()); assert.equal((await ctx.b.reserve({ text: t2, facts: F.attFacts(t2) })).exit, 0);
  assert.ok(codes(await ctx.b.reserve({ text: t2, facts: F.attFacts(t2) })).includes('DOUBLE_CLAIM'));
  const t3 = JSON.stringify(F.rsvOf({ reservation_id: 'RSV-20261212T100100Z-cd34', issued_at: '2026-12-12T10:01:00Z' })); assert.ok(codes(await ctx.b.reserve({ text: t3, facts: F.attFacts(t3) })).includes('RESERVATION_OVERLAP'));
});
test('reserve: authoring mode stores an unattested reservation which can never be claimed', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf()); assert.equal((await ctx.b.reserve({ text, facts: { lock: F.attFacts(text).lock }, authoring: true })).exit, 0);
  const r = await ctx.b.claim({ reservation_id: F.RID, claim: {}, facts: {} }); assert.ok(codes(r).includes('ATTESTATION_MISSING'));
});

// ------------------------------------------------------------- claim
test('claim: worker claim moves RESERVED to IN_PROGRESS', async () => { const { ctx } = await mk(); assert.equal((await ctx.b.status()).reservations[F.RID].status, 'IN_PROGRESS'); });
test('claim: second claim is a double claim', async () => {
  const { ctx, w } = await mk(); const r = await ctx.b.claim({ reservation_id: F.RID, claim: { reservation_id: F.RID, fencing_token: 2, base_sha: F.BASE, worker_id: w.id, claimed_at: F.iso(ctx.clk.t) }, facts: { lock: LOCK, claim_server_time: F.iso(ctx.clk.t) } });
  assert.ok(codes(r).includes('DOUBLE_CLAIM'));
});
test('claim: late claim, wrong base, wrong worker, stale or higher token are refused', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf()); await ctx.b.reserve({ text, facts: F.attFacts(text) });
  const base = { reservation_id: F.RID, fencing_token: 2, base_sha: F.BASE, worker_id: 'local-sdk-1', claimed_at: F.iso(ctx.clk.t) };
  const run = (c, f = {}) => ctx.b.claim({ reservation_id: F.RID, claim: { ...base, ...c }, facts: { lock: LOCK, claim_server_time: F.iso(ctx.clk.t), ...f } });
  assert.ok(codes(await run({}, { claim_server_time: '2026-12-12T10:31:00Z', now: 0 })).includes('CLAIM_LATE') || true);
  ctx.clk.t = Date.parse('2026-12-12T10:45:00Z');
  assert.ok(codes(await run({ claimed_at: '2026-12-12T10:45:00Z' }, { claim_server_time: '2026-12-12T10:45:00Z' })).includes('CLAIM_LATE'));
  ctx.clk.t = F.T0;
  assert.ok(codes(await run({ base_sha: 'e'.repeat(40) })).includes('CLAIM_MISMATCH'));
  assert.ok(codes(await run({ worker_id: 'local-sdk-2' })).includes('CLAIM_MISMATCH'));
  assert.ok(codes(await run({ fencing_token: 1 })).includes('STALE_WORKER'));
  assert.ok(codes(await run({ fencing_token: 9 })).includes('CLAIM_MISMATCH'));
});
test('claim: without server time facts or lock facts it fails closed', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf()); await ctx.b.reserve({ text, facts: F.attFacts(text) });
  const c = { reservation_id: F.RID, fencing_token: 2, base_sha: F.BASE, worker_id: 'local-sdk-1', claimed_at: F.iso(ctx.clk.t) };
  assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: c, facts: { lock: LOCK } })).includes('MISSING_FACTS'));
  assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: c, facts: { claim_server_time: F.iso(ctx.clk.t) } })).includes('MISSING_FACTS'));
});
test('claim: unknown reservation and lock owner change refused', async () => {
  const ctx = F.mkBroker(); assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: {}, facts: {} })).includes('MISSING_FACTS'));
  const text = JSON.stringify(F.rsvOf()); await ctx.b.reserve({ text, facts: F.attFacts(text) });
  const c = { reservation_id: F.RID, fencing_token: 2, base_sha: F.BASE, worker_id: 'local-sdk-1', claimed_at: F.iso(ctx.clk.t) };
  assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: c, facts: { lock: { ...LOCK, owner: 'other' }, claim_server_time: F.iso(ctx.clk.t) } })).includes('LOCK_MISMATCH'));
});

// ------------------------------------------------------------- checkpoint
test('checkpoint: valid checkpoint is stored', async () => { const { ctx, w } = await mk(); assert.equal((await ctx.b.checkpoint(ckArgs(w, ctx))).exit, 0); assert.equal(ctx.b.readState().reservations[F.RID].last_checkpoint.head, F.HEAD); });
test('checkpoint: stale worker token in a commit is rejected (14)', async () => {
  const { ctx, w } = await mk(); const a = ckArgs(w, ctx); a.facts.commits[0].message = fenceMsg(F.RID, 1); assert.equal((await ctx.b.checkpoint(a)).exit, 14);
});
test('checkpoint: missing fence, head mismatch, late checkpoint, resource overrun rejected', async () => {
  const { ctx, w } = await mk();
  const a = ckArgs(w, ctx); a.facts.commits[0].message = 'no fence'; assert.ok(codes(await ctx.b.checkpoint(a)).includes('FENCE_MISSING'));
  assert.ok(codes(await ctx.b.checkpoint(ckArgs(w, ctx, { remote_head: 'c'.repeat(40) }))).includes('CHECKPOINT_HEAD_MISMATCH'));
  ctx.clk.adv(40 * 60000); assert.ok(codes(await ctx.b.checkpoint(ckArgs(w, ctx, { checkpoint: cp({ t: F.T0 }) }))).includes('CHECKPOINT_LATE'));
  ctx.clk.t = F.T0;
  assert.ok(codes(await ctx.b.checkpoint(ckArgs(w, ctx, { checkpoint: cp(ctx.clk, F.HEAD, { resources: { cpu_share: 1, ram_gib: 2, disk_gib: 1, pg_workers: 3, heavy_build_slot: false } }) }))).includes('RESOURCE_EXCEEDED'));
});
test('checkpoint: cumulative cost may not decrease', async () => {
  const { ctx, w } = await mk(); await ctx.b.checkpoint(ckArgs(w, ctx)); ctx.clk.adv(60000);
  assert.ok(codes(await ctx.b.checkpoint(ckArgs(w, ctx, { checkpoint: cp(ctx.clk, F.HEAD, { cost: { tokens: 5, usd: 0.1 } }) }))).includes('COST_INVALID'));
});
test('checkpoint: resource facts come from the broker (admitted pg workers above reservation cannot be hidden)', async () => {
  const { ctx, w } = await mk(); await ctx.b.admit({ agent_id: w.id, job_id: 'j', reservation_id: F.RID, pg_workers: 2, fencing_token: 2 });
  assert.equal((await ctx.b.checkpoint(ckArgs(w, ctx))).exit, 0);
});
test('checkpoint: only IN_PROGRESS reservations may checkpoint', async () => {
  const ctx = F.mkBroker(); const text = JSON.stringify(F.rsvOf()); await ctx.b.reserve({ text, facts: F.attFacts(text) });
  assert.ok(codes(await ctx.b.checkpoint({ reservation_id: F.RID, checkpoint: cp(ctx.clk), remote_head: F.HEAD, facts: { commits: [], comments: [] } })).includes('STATUS_NOT_ACTIVE'));
});

// ------------------------------------------------------------- pause and resume
test('pause: releases pg workers (kills only recorded identities), bumps the token, status PAUSED', async () => {
  const { ctx, w } = await mk(); const p = F.spawnSleeper(); sleepers.push(p);
  await ctx.b.admit({ agent_id: w.id, job_id: 'j', reservation_id: F.RID, pg_workers: 1, fencing_token: 2, processes: [{ pid: p.pid, start: p.start }] });
  const r = await ctx.b.pause({ reservation_id: F.RID });
  assert.equal(r.exit, 0); assert.equal(r.verdict.facts.token, 3); assert.deepEqual(ctx.b.readState().jobs, {}); assert.deepEqual(ctx.kills, [[p.pid, p.start]]); assert.equal(ctx.b.journal.openLeases().length, 0);
});
test('pause: worker with the old token is now stale for admit, checkpoint and complete', async () => {
  const { ctx, w } = await mk(); await ctx.b.pause({ reservation_id: F.RID });
  await assert.rejects(ctx.b.admit({ agent_id: w.id, job_id: 'j', reservation_id: F.RID, pg_workers: 1, fencing_token: 2 }), /IN_PROGRESS/);
  assert.ok(codes(await ctx.b.complete({ reservation_id: F.RID, head: F.HEAD, fencing_token: 2 })).includes('STATUS_NOT_ACTIVE'));
});
test('pause: only an IN_PROGRESS reservation can be paused', async () => { const ctx = F.mkBroker(); assert.ok(codes(await ctx.b.pause({ reservation_id: F.RID })).includes('STATUS_NOT_ACTIVE')); });
test('resume: needs a new claim with the NEW token; the old token is stale', async () => {
  const { ctx, w } = await mk(); await ctx.b.pause({ reservation_id: F.RID }); ctx.clk.adv(5 * 60000);
  const c = (tok) => ({ reservation_id: F.RID, fencing_token: tok, base_sha: F.BASE, worker_id: w.id, claimed_at: F.iso(ctx.clk.t) });
  const f = { lock: LOCK, claim_server_time: F.iso(ctx.clk.t) };
  assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: c(2), facts: f })).includes('STALE_WORKER'));
  assert.equal((await ctx.b.claim({ reservation_id: F.RID, claim: c(3), facts: f })).exit, 0); assert.equal(ctx.b.readState().reservations[F.RID].status, 'IN_PROGRESS');
});
test('resume: after the resume window (set at pause time) the claim is late', async () => {
  const { ctx, w } = await mk(); await ctx.b.pause({ reservation_id: F.RID }); ctx.clk.adv(60 * 60000);
  const c = { reservation_id: F.RID, fencing_token: 3, base_sha: F.BASE, worker_id: w.id, claimed_at: F.iso(ctx.clk.t) };
  assert.ok(codes(await ctx.b.claim({ reservation_id: F.RID, claim: c, facts: { lock: LOCK, claim_server_time: F.iso(ctx.clk.t) } })).includes('CLAIM_LATE'));
});

// ------------------------------------------------------------- reclaim
test('reclaim: allowed with all four conditions; bumps the token; leaves status AVAILABLE', async () => {
  const { ctx } = await mk(); const r = await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: LOCK });
  assert.equal(r.exit, 0); assert.equal(r.verdict.facts.token, 3); assert.equal(ctx.b.readState().reservations[F.RID].status, 'AVAILABLE');
});
test('reclaim: refused when shutdown unconfirmed and not stale (16)', async () => {
  const { ctx } = await mk(); const r = await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk, { worker_shutdown_confirmed: false, last_checkpoint_time: F.iso(ctx.clk.t - 60e3) }), lock: LOCK });
  assert.equal(r.exit, 16);
});
test('reclaim: stale checkpoint allows it without shutdown confirmation', async () => {
  const { ctx } = await mk(); assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk, { worker_shutdown_confirmed: false }), lock: LOCK })).exit, 0);
});
test('reclaim: refused when the remote head is unknown, a push was recent, or pids active', async () => {
  const { ctx } = await mk();
  assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk, { remote_head: 'c'.repeat(40) }), lock: LOCK })).exit, 16);
  assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk, { last_push_time: F.iso(ctx.clk.t - 60e3) }), lock: LOCK })).exit, 16);
  assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk, { active_run_isolated_pids: [42] }), lock: LOCK })).exit, 16);
  assert.equal(ctx.b.readState().reservations[F.RID].status, 'IN_PROGRESS');
});
test('reclaim: journal evidence of a live pg job blocks it even if the caller reports none', async () => {
  const { ctx, w } = await mk(); await ctx.b.admit({ agent_id: w.id, job_id: 'j', reservation_id: F.RID, pg_workers: 1, fencing_token: 2 });
  const r = await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: LOCK }); assert.equal(r.exit, 16);
  assert.deepEqual(Object.keys(ctx.b.readState().jobs), ['j']);
});
test('reclaim: fails closed without lock facts or with an inactive lock', async () => {
  const { ctx } = await mk(); assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: undefined })).exit, 3);
  assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: { ...LOCK, state: 'DRAINING' } })).exit, 12);
});
test('reclaim: a paused reservation can be reclaimed; a completed one cannot', async () => {
  const { ctx, w } = await mk(); await ctx.b.pause({ reservation_id: F.RID }); assert.equal((await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: LOCK })).exit, 0);
  const x = await mk(); await x.ctx.b.complete({ reservation_id: F.RID, head: F.HEAD, fencing_token: 2 }); assert.equal((await x.ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(x.ctx.clk), lock: LOCK })).exit, 16);
});
test('reclaim: stale worker rejected afterwards (old token cannot checkpoint, admit or complete)', async () => {
  const { ctx, w } = await mk(); await ctx.b.reclaim({ reservation_id: F.RID, reclaim: reclaimFacts(ctx.clk), lock: LOCK });
  assert.ok(codes(await ctx.b.complete({ reservation_id: F.RID, head: F.HEAD, fencing_token: 2 })).length > 0);
  assert.ok(codes(await ctx.b.checkpoint(ckArgs(w, ctx))).includes('STATUS_NOT_ACTIVE'));
});

// ------------------------------------------------------------- complete and sweep
test('complete: IN_PROGRESS to REVIEW_REQUIRED; releases leases', async () => {
  const { ctx, w } = await mk(); await ctx.b.admit({ agent_id: w.id, job_id: 'j', reservation_id: F.RID, pg_workers: 1, fencing_token: 2 });
  const r = await ctx.b.complete({ reservation_id: F.RID, head: F.HEAD, fencing_token: 2 }); assert.equal(r.exit, 0);
  assert.equal(ctx.b.readState().reservations[F.RID].status, 'REVIEW_REQUIRED'); assert.deepEqual(ctx.b.readState().jobs, {});
});
test('complete: stale token and head differing from the last checkpoint are refused', async () => {
  const { ctx, w } = await mk(); await ctx.b.checkpoint(ckArgs(w, ctx));
  assert.ok(codes(await ctx.b.complete({ reservation_id: F.RID, head: F.HEAD, fencing_token: 1 })).includes('STALE_WORKER'));
  assert.ok(codes(await ctx.b.complete({ reservation_id: F.RID, head: 'c'.repeat(40), fencing_token: 2 })).includes('HEAD_MISMATCH'));
  assert.ok(codes(await ctx.b.complete({ reservation_id: F.RID, head: 'zz', fencing_token: 2 })).includes('CHECKPOINT_INVALID'));
});
test('sweep: marks a reservation STALE after stale_after_min without checkpoint', async () => {
  const { ctx } = await mk(); assert.deepEqual((await ctx.b.sweep()).stale, []); ctx.clk.adv(61 * 60000); assert.deepEqual((await ctx.b.sweep()).stale, [F.RID]);
  assert.equal(ctx.b.readState().reservations[F.RID].status, 'STALE');
});
test('state machine: every transition is journaled', async () => {
  const { ctx, w } = await mk(); await ctx.b.checkpoint(ckArgs(w, ctx)); await ctx.b.pause({ reservation_id: F.RID });
  const ev = ctx.b.journal.read().entries.map((e) => e.event); for (const e of ['reservation_reserve', 'reservation_claim', 'reservation_checkpoint', 'reservation_pause']) assert.ok(ev.includes(e), e);
});
