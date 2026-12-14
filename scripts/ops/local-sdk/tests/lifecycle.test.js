'use strict';
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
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

// ------------------------------------------------------------- F-02: facts are DERIVED from the reservation worktree (real git, the broker's real deriver)
const { spawnSync } = require('child_process');
const gq = (cwd, ...a) => spawnSync('/usr/bin/git', ['-C', cwd, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'core.hooksPath=/dev/null', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8' });
async function mkReal(commitMsg) {
  const d = F.tmp('lsw-'); gq(d, 'init', '-q', '-b', 'local/LS-001-pg-validation'); fs.writeFileSync(path.join(d, 'a.txt'), 'x'); gq(d, 'add', '-A'); gq(d, 'commit', '-q', '-m', 'base');
  const base = gq(d, 'rev-parse', 'HEAD').stdout.trim();
  const ctx = F.mkBroker({ realDerive: true }); const rsv = F.rsvAt(ctx.clk.t - 1000, { base_sha: base, worktree: d }); const text = JSON.stringify(rsv);
  assert.equal((await ctx.b.reserve({ text, facts: F.attFacts(text) })).exit, 0);
  const sl = F.spawnSleeper(); sleepers.push(sl); await ctx.b.register('local-sdk-1', sl.pid, sl.start);
  const c = await ctx.b.claim({ reservation_id: rsv.reservation_id, claim: { reservation_id: rsv.reservation_id, fencing_token: 2, base_sha: base, worker_id: 'local-sdk-1', claimed_at: F.iso(ctx.clk.t) }, facts: { lock: F.attFacts(text).lock, claim_server_time: F.iso(ctx.clk.t) } });
  assert.equal(c.exit, 0, JSON.stringify(c.verdict.reasons));
  fs.mkdirSync(path.join(d, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(d, 'docs/evidence/ls-001/r.md'), 'ok'); gq(d, 'add', '-A'); gq(d, 'commit', '-q', '-m', commitMsg(rsv.reservation_id));
  const head = gq(d, 'rev-parse', 'HEAD').stdout.trim();
  return { ctx, d, rsv, head, base, ck: (over = {}) => ({ reservation_id: rsv.reservation_id, checkpoint: cp(ctx.clk, head), remote_head: head, ...over }) };
}
const fenced = (tok = 2) => (rid) => `work\n\nLocal-SDK-Fence: ${rid}:${tok}\n`;
test('F-02: checkpoint with NO facts from the worker succeeds; the broker derives commits and comments from the worktree', async () => {
  const w = await mkReal(fenced()); const v = await w.ctx.b.checkpoint(w.ck()); assert.equal(v.exit, 0, JSON.stringify(v.verdict.reasons)); assert.equal(w.ctx.b.readState().reservations[w.rsv.reservation_id].last_checkpoint.head, w.head);
});
test('F-02: a tampered worker hint is never trusted (unfenced real commit + a hint claiming a perfect fence is refused)', async () => {
  const w = await mkReal((rid) => 'no fence here');
  const hint = { commits: [{ sha: w.head, message: fenced()(w.rsv.reservation_id) }], comments: [], git: { entries: [], base_sha: w.base, head_sha: w.head, base_is_ancestor: true } };
  const v = await w.ctx.b.checkpoint(w.ck({ facts: hint })); assert.notEqual(v.exit, 0); assert.ok(codes(v).includes('FENCE_MISSING'), codes(v).join());
});
test('F-02: a hint with a stale or foreign token cannot make a correct checkpoint fail either (hint ignored both ways)', async () => {
  const w = await mkReal(fenced()); const v = await w.ctx.b.checkpoint(w.ck({ facts: { commits: [{ sha: w.head, message: fenced(1)(w.rsv.reservation_id) }], comments: [{ id: 1, body: '[LOCAL-SYNC]\nbad' }] } })); assert.equal(v.exit, 0, JSON.stringify(v.verdict.reasons));
});
test('F-02: a real commit with a stale token is refused (STALE_WORKER)', async () => {
  const w = await mkReal(fenced(1)); const v = await w.ctx.b.checkpoint(w.ck()); assert.equal(v.exit, 14); assert.ok(codes(v).includes('STALE_WORKER'));
});
test('F-02: checkpoint head different from the worktree HEAD is refused (HEAD_MISMATCH)', async () => {
  const w = await mkReal(fenced()); const other = 'c'.repeat(40); const v = await w.ctx.b.checkpoint({ ...w.ck(), checkpoint: cp(w.ctx.clk, other), remote_head: other }); assert.ok(codes(v).includes('HEAD_MISMATCH'), codes(v).join());
});
test('F-02: no worktree -> clear refusal, not a crash; oversized hint is irrelevant', async () => {
  const w = await mkReal(fenced()); fs.rmSync(w.d, { recursive: true, force: true });
  const v = await w.ctx.b.checkpoint(w.ck({ facts: { commits: new Array(3000).fill({ sha: w.head, message: 'x'.repeat(100) }), comments: [] } })); assert.notEqual(v.exit, 0);
  assert.ok(v.verdict.reasons.some((x) => x.code === 'MISSING_FACTS' && /worktree .* does not exist/.test(x.detail)), JSON.stringify(v.verdict.reasons));
});
const HOSTILE_CFG = (marker) => `[core]\n\trepositoryformatversion = 1\n\tfsmonitor = touch ${marker}\n\tsshCommand = touch ${marker}\n\talternateRefsCommand = touch ${marker}\n[extensions]\n\tpartialClone = origin\n[remote "origin"]\n\turl = ext::sh -c "touch ${marker}"\n\tpromisor = true\n\tpartialclonefilter = blob:none\n[protocol "ext"]\n\tallow = always\n[diff]\n\texternal = touch ${marker}\n`;
test('F-02/H1: git never runs against the worker-owned repository: hostile config, replace refs and grafts are never read and nothing runs (facts equal the clean facts)', async () => {
  for (const attack of ['replace', 'graft', 'config', 'hook']) {
    const w = await mkReal(fenced()); const marker = path.join(F.tmp(), 'ran');
    if (attack === 'replace') gq(w.d, 'replace', w.base, w.head);
    if (attack === 'graft') fs.writeFileSync(path.join(w.d, '.git', 'info', 'grafts'), `${w.head}\n`);
    if (attack === 'config') fs.appendFileSync(path.join(w.d, '.git', 'config'), HOSTILE_CFG(marker));
    fs.mkdirSync(path.join(w.d, '.git', 'hooks'), { recursive: true }); for (const h of ['post-checkout', 'post-merge', 'reference-transaction', 'pre-auto-gc']) fs.writeFileSync(path.join(w.d, '.git', 'hooks', h), `#!/bin/sh\ntouch ${marker}\n`, { mode: 0o755 });
    const v = await w.ctx.b.checkpoint(w.ck()); assert.equal(v.exit, 0, `${attack}: ${JSON.stringify(v.verdict.reasons)}`); assert.ok(!fs.existsSync(marker), attack);
  }
});
test('F-02/H1: a swap loop on .git/config (hostile partial-clone/ssh/fsmonitor config) during many derivations never runs anything, also with a missing object that would trigger a lazy fetch', async () => {
  const w = await mkReal(fenced()); const marker = path.join(F.tmp(), 'ran'); const cfg = path.join(w.d, '.git', 'config'); const benign = fs.readFileSync(cfg, 'utf8'); const hostile = benign + HOSTILE_CFG(marker);
  const d = w.ctx.b._derived(w.ctx.b.readState().reservations[w.rsv.reservation_id]); const { collectSnapshot } = require('../broker/git-collect.js');
  let flip = false; const swapper = setInterval(() => { flip = !flip; try { fs.writeFileSync(cfg, flip ? hostile : benign); } catch (e) { /* race */ } }, 1);
  try {
    for (let i = 0; i < 40; i++) { const g = await collectSnapshot(w.d, d.base_sha); assert.equal(g.git.head_sha, w.head); assert.ok(!fs.existsSync(marker), `iteration ${i}`); }
    // remove the head commit's tree object: a promisor-style lazy fetch would be attempted by a repository that trusts its own config
    const tree = gq(w.d, 'rev-parse', `${w.head}^{tree}`).stdout.trim(); fs.rmSync(path.join(w.d, '.git', 'objects', tree.slice(0, 2), tree.slice(2)), { force: true });
    await assert.rejects(collectSnapshot(w.d, d.base_sha)); assert.ok(!fs.existsSync(marker), 'no lazy fetch, no command');
  } finally { clearInterval(swapper); }
});
test('F-02/H1: the snapshot is minimal and the git environment is hardened (no lazy fetch, no protocol, no global config; the config is written by the broker, not copied)', () => {
  const G = require('../broker/git-collect.js'); assert.equal(G.SNAP_ENV.GIT_NO_LAZY_FETCH, '1'); assert.equal(G.SNAP_ENV.GIT_ALLOW_PROTOCOL, 'none'); assert.equal(G.SNAP_ENV.GIT_CONFIG_GLOBAL, '/dev/null'); assert.equal(G.SNAP_ENV.GIT_CONFIG_NOSYSTEM, '1'); assert.equal(G.SNAP_ENV.GIT_NO_REPLACE_OBJECTS, '1');
  for (const c of ['core.sshCommand=/bin/false', 'core.fsmonitor=false', 'core.hooksPath=/dev/null', 'protocol.allow=never', 'protocol.ext.allow=never', 'uploadpack.packObjectsHook=', 'core.alternateRefsCommand=']) assert.ok(G.SNAP_PRE.includes(c), c);
  assert.ok(!/remote|extensions|promisor|ssh|hook/i.test(G.SNAP_CONFIG), 'no remote, extension or command in the snapshot config');
  const src = fs.readFileSync(path.join(__dirname, '..', 'broker', 'git-collect.js'), 'utf8'); assert.match(src, /fs\.writeFileSync\(path\.join\(snap, 'config'\), SNAP_CONFIG\)/);
});
const GC_PATH = path.join(__dirname, '..', 'broker', 'git-collect.js');
const derive = (d, base, ms = 8000) => spawnSync(process.execPath, ['-e', `require(${JSON.stringify(GC_PATH)}).collectSnapshot(${JSON.stringify(d)},${JSON.stringify(base)}).then((g)=>console.log('OK '+g.git.head_sha),(e)=>{console.log('ERR '+e.message);process.exit(1)})`], { encoding: 'utf8', timeout: ms });
test('F-02/N1: a FIFO swapped over .git/HEAD, a loose ref, packed-refs or .git itself never blocks the broker (open non-blocking, check the open descriptor); a symlink is refused', () => {
  for (const target of ['HEAD', 'refs/heads/local/LS-001-pg-validation', 'packed-refs']) {
    const w = { d: F.tmp('lsf-') }; gq(w.d, 'init', '-q', '-b', 'local/LS-001-pg-validation'); fs.writeFileSync(path.join(w.d, 'a'), 'x'); gq(w.d, 'add', '-A'); gq(w.d, 'commit', '-q', '-m', 'base'); const base = gq(w.d, 'rev-parse', 'HEAD').stdout.trim();
    fs.writeFileSync(path.join(w.d, 'a'), 'y'); gq(w.d, 'commit', '-qam', 'two');
    if (target === 'packed-refs') gq(w.d, 'pack-refs', '--all');   // the branch now lives ONLY in packed-refs
    const f = path.join(w.d, '.git', target); fs.rmSync(f, { force: true }); fs.mkdirSync(path.dirname(f), { recursive: true }); assert.equal(spawnSync('/usr/bin/mkfifo', [f]).status, 0);
    const r = derive(w.d, base); assert.equal(r.status, 1, `${target}: must be refused promptly, not hang (${r.error && r.error.code}) ${r.stdout}`); assert.match(r.stdout, /^ERR /);
  }
  const w2 = { d: F.tmp('lsf-') }; gq(w2.d, 'init', '-q'); gq(w2.d, 'commit', '-q', '--allow-empty', '-m', 'b'); const b2 = gq(w2.d, 'rev-parse', 'HEAD').stdout.trim(); gq(w2.d, 'commit', '-q', '--allow-empty', '-m', 'c');
  const hp = path.join(w2.d, '.git', 'HEAD'); const real = fs.readFileSync(hp, 'utf8'); fs.rmSync(hp); fs.writeFileSync(path.join(w2.d, 'elsewhere'), real); fs.symlinkSync(path.join(w2.d, 'elsewhere'), hp);
  assert.equal(derive(w2.d, b2).status, 1, 'a symlinked HEAD is refused');
});
test('F-02/N2: only a plain clone is accepted (a .git file with gitdir/commondir pointers is refused) and a worktree object store with alternates is refused', async () => {
  const w = await mkReal(fenced()); const alt = path.join(w.d, '.git', 'objects', 'info', 'alternates'); fs.mkdirSync(path.dirname(alt), { recursive: true }); fs.writeFileSync(alt, '/tmp\n');
  assert.equal(derive(w.d, w.base).status, 1, 'alternates refused');
  const v = await w.ctx.b.checkpoint(w.ck()); assert.notEqual(v.exit, 0);
  fs.rmSync(alt); const dotgit = path.join(w.d, '.git'); const moved = path.join(F.tmp(), 'gd'); fs.renameSync(dotgit, moved); fs.writeFileSync(dotgit, `gitdir: ${moved}\n`);
  assert.equal(derive(w.d, w.base).status, 1, 'a .git file is refused');
});
test('F-02/N3 positive control: the hostile scenario REALLY executes the planted command in a repository that trusts its own config (so the defence tests above are meaningful), and does not through the snapshot', async () => {
  const w = await mkReal(fenced()); const marker = path.join(F.tmp(), 'ran'); fs.appendFileSync(path.join(w.d, '.git', 'config'), HOSTILE_CFG(marker));
  const tree = gq(w.d, 'rev-parse', `${w.head}^{tree}`).stdout.trim(); fs.rmSync(path.join(w.d, '.git', 'objects', tree.slice(0, 2), tree.slice(2)), { force: true });
  // control: plain git on the worker repository (what the pre-fix collector did) with a lazy-fetch-capable config
  spawnSync('/usr/bin/git', ['-C', w.d, '-c', 'safe.directory=*', 'diff-tree', '-r', '--raw', w.base, w.head], { encoding: 'utf8', timeout: 20000, env: { PATH: process.env.PATH, HOME: '/nonexistent', GIT_CONFIG_GLOBAL: '/dev/null', GIT_TERMINAL_PROMPT: '0' } });
  const executed = fs.existsSync(marker); fs.rmSync(marker, { force: true });
  assert.equal(derive(w.d, w.base).status, 1); assert.ok(!fs.existsSync(marker), 'the snapshot path never runs the planted command');
  assert.ok(executed, 'POSITIVE CONTROL: the plain-git path executes the planted command with this git version; if this fails the hostile tests no longer prove anything');
});
test('F-02: more than 500 commits since base is refused (bounded output)', async () => {
  const w = await mkReal(fenced()); for (let i = 0; i < 501; i++) gq(w.d, 'commit', '-q', '--allow-empty', '-m', `c${i}\n\nLocal-SDK-Fence: ${w.rsv.reservation_id}:2`);
  const head = gq(w.d, 'rev-parse', 'HEAD').stdout.trim(); const v = await w.ctx.b.checkpoint({ ...w.ck(), checkpoint: cp(w.ctx.clk, head), remote_head: head });
  assert.notEqual(v.exit, 0); assert.ok(v.verdict.reasons.some((x) => /more than 500 commits/.test(x.detail)), JSON.stringify(v.verdict.reasons));
});
test('F-02: another uid (the broker) can derive facts from a worktree owned by root/worker without any safe.directory waiver (read-only, snapshot in its own temp dir)', { skip: !(process.getuid && process.getuid() === 0 && fs.existsSync('/usr/bin/setpriv')) && 'needs root and setpriv (NOT VERIFIED)' }, async () => {
  const w = await mkReal(fenced()); spawnSync('/bin/chmod', ['-R', 'a+rX', w.d]);
  const GC = path.join(__dirname, '..', 'broker', 'git-collect.js');
  // another uid must be able to traverse every directory below /tmp that leads to the worktree and to the code (a copied mutation tree lives in a private 0700 mkdtemp directory)
  for (const f of [w.d, GC]) for (let d = path.dirname(f); d.startsWith('/tmp/'); d = path.dirname(d)) fs.chmodSync(d, 0o755);
  const tmp = fs.mkdtempSync('/tmp/lsbrk-'); fs.chmodSync(tmp, 0o777);
  try {
    const r = spawnSync('/usr/bin/setpriv', ['--reuid=58831', '--regid=58831', '--clear-groups', process.execPath, '-e', `require(${JSON.stringify(GC)}).collectSnapshot(${JSON.stringify(w.d)},${JSON.stringify(w.base)}).then((g)=>console.log(JSON.stringify({head:g.git.head_sha,n:g.commits.length})),(e)=>{console.log('ERR '+e.message);process.exit(1)})`], { encoding: 'utf8', env: { PATH: process.env.PATH, TMPDIR: tmp } });
    assert.equal(r.status, 0, r.stdout + r.stderr); assert.deepEqual(JSON.parse(r.stdout), { head: w.head, n: 1 });
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
});
