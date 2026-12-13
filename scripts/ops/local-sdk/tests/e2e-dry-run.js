'use strict';
// Authorized END-TO-END DRY RUN with a fake reservation in a throwaway git repo (no real PostgreSQL, no network, no Windows).
// reserve -> claim -> admission -> pg boundary (dry) -> diff scope check -> checkpoint -> pause -> resume -> stale-worker rejection -> orphaned-lease crash recovery -> reclaim -> complete.
// Prints one JSON object {gate:'e2e_dry_run', status, steps:[{name,status,detail}]}; exit 0 only when every executed step passed (a skipped step is reported SKIPPED/NOT_VERIFIED).
process.env.HASM_SDK_ENV = 'test';
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const F = require('./fixtures.js');
const L = F.L;
const B = require('../pg-boundary/boundary.js');

const steps = [];
const rec = (name, ok, detail = '', status) => { steps.push({ name, status: status || (ok ? 'PASS' : 'FAIL'), detail: String(detail).slice(0, 300) }); return ok; };
const git = (repo, ...a) => spawnSync('/usr/bin/git', ['-C', repo, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'core.hooksPath=/dev/null', ...a], { encoding: 'utf8' });
const codes = (r) => r.verdict.reasons.map((x) => x.code).join(',');

let CREATED_USER = false;
async function main() {
  const IS_ROOT = process.getuid && process.getuid() === 0;
  const work = fs.mkdtempSync(path.join(os.tmpdir(), 'lse2e-')); fs.chmodSync(work, 0o755);
  const repo = path.join(work, 'repo'); fs.mkdirSync(path.join(repo, 'scripts', 'test-pg'), { recursive: true }); fs.mkdirSync(path.join(repo, 'tools', 'verify'), { recursive: true }); fs.mkdirSync(path.join(repo, '.github', 'workflows'), { recursive: true });
  for (const f of ['run-isolated.sh', 'new-test-cluster.sh', 'run-pg-tests.sh', 'destroy-test-cluster.sh', 'common.sh']) fs.writeFileSync(path.join(repo, 'scripts/test-pg', f), `#!/bin/sh\necho ${f}\n`);
  fs.writeFileSync(path.join(repo, 'tools/verify/pg-trx-check.js'), '//\n'); fs.writeFileSync(path.join(repo, '.github/workflows/backend.yml'), 'name: x\n');
  git(repo, 'init', '-q'); git(repo, 'add', '-A'); git(repo, 'commit', '-q', '-m', 'base'); const BASE = git(repo, 'rev-parse', 'HEAD').stdout.trim();
  rec('throwaway repo created', /^[0-9a-f]{40}$/.test(BASE), BASE);

  const clk = F.clock(Date.now());
  const area = IS_ROOT ? fs.mkdtempSync('/var/lib/hasm-lsdk-e2e-') : null;
  if (area) fs.chmodSync(area, 0o755);
  const bdir = area ? path.join(area, 'broker') : path.join(work, 'broker'); fs.mkdirSync(bdir, { recursive: true, mode: 0o755 });
  const ctx = F.mkBroker({ dir: bdir, clk });
  const worker = F.spawnSleeper();
  const wbase = area ? path.join(area, 'workers') : work; fs.mkdirSync(wbase, { recursive: true, mode: 0o755 });
  const wt = path.join(wbase, 'wt'); git(work, 'clone', '-q', repo, wt);
  const mkRsv = (n, over) => { const r = F.rsvAt(clk.t + n * 1000, { base_sha: BASE, worktree: wt, expected_tests: ['pg-all'], ...over }); return { r, text: JSON.stringify(r) }; };
  const LOCK = { state: 'ACTIVE', owner: 'session_X', lock_seq: 17 };
  try {
    // 1 reserve
    const R1 = mkRsv(0, {}); const rid = R1.r.reservation_id;
    let v = await ctx.b.reserve({ text: R1.text, facts: F.attFacts(R1.text) }); rec('reserve (attested, lock matches)', v.exit === 0, codes(v));
    v = await ctx.b.claim({ reservation_id: rid, claim: { reservation_id: rid, fencing_token: 2, base_sha: BASE, worker_id: 'local-sdk-1', claimed_at: F.iso(clk.t) }, facts: { lock: LOCK, claim_server_time: F.iso(clk.t) } });
    rec('claim refused for an unregistered worker is not required; claim after workers enabled', v.exit === 0, codes(v));
    await ctx.b.register('local-sdk-1', worker.pid, worker.start); rec('register agent with PID+start identity', true);
    // 2 admission
    const adm = await ctx.b.admit({ agent_id: 'local-sdk-1', job_id: 'e2e-job', reservation_id: rid, pg_workers: 2, fencing_token: 2 }); rec('admission (2 pg workers, healthy sample)', adm.admitted === true, JSON.stringify(adm));
    // 3 pg boundary dry
    if (IS_ROOT) {
      const cfgU = { user: 'lsdktest', uid: 59901, gid: 59901 };
      const pins = path.join(area, 'pins'); fs.mkdirSync(pins, { mode: 0o755 }); fs.mkdirSync(path.join(area, 'work'), { mode: 0o755 });
      B.prepareBase({ repo, baseSha: BASE, pinRoot: pins });
      fs.mkdirSync(path.join(area, 'results'), { mode: 0o755 }); fs.writeFileSync(path.join(area, 'broker.json'), JSON.stringify({ policy: { local_workers_enabled: true } })); CREATED_USER = spawnSync('/usr/bin/getent', ['passwd', 'lsdktest']).status !== 0; B.ensureUnprivUser({ unpriv: cfgU });
      const cfg = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: cfgU, pin_root: pins, work_root: path.join(area, 'work'), worker_root: wbase, results_root: path.join(area, 'results'), broker_state_dir: path.join(bdir, 'state'), broker_config: path.join(area, 'broker.json'), test_mode: true, dry_run: true, self_dir_check: false };
      const cf = path.join(area, 'b.json'); fs.writeFileSync(cf, JSON.stringify(cfg));
      const r = B.execute(cf, ['--reservation-id', rid, '--shard', 'pg-all'], { HASM_SDK_ENV: 'test' });
      rec('pg boundary dry run (pins verified, plan built, nothing executed)', r.exit === 0 && r.summary.dry_run === true, JSON.stringify(r.summary).slice(0, 200));
      const bad = B.execute(cf, ['--reservation-id', rid, '--shard', 'pg-all', '--extra'], { HASM_SDK_ENV: 'test' }); rec('pg boundary refuses an extra argument (exit 17)', bad.exit === 17);
    } else { rec('pg boundary dry run', false, 'NOT VERIFIED: needs root', 'SKIPPED'); }
    // 4 worker commit and scope check with the verifier library
    fs.mkdirSync(path.join(wt, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(wt, 'docs/evidence/ls-001/result.md'), 'ok\n');
    git(wt, 'add', '-A'); git(wt, 'commit', '-q', '-m', `evidence\n\nLocal-SDK-Fence: ${rid}:2`); const head = git(wt, 'rev-parse', 'HEAD').stdout.trim();
    const entries = L.parseRawDiffZ(git(wt, 'diff-tree', '-r', '--no-renames', '--raw', '-z', '--root', '--no-abbrev', BASE, head).stdout);
    const d = L.checkDiff({ ...R1.r, status: 'IN_PROGRESS' }, { base_sha: BASE, head_sha: head, base_is_ancestor: true, entries }, R1.r.branch);
    rec('verifier library: diff within allowed files', d.length === 0, d.map((x) => x.code).join(','));
    fs.writeFileSync(path.join(wt, 'CLAUDE.md'), 'x'); git(wt, 'add', '-A'); git(wt, 'commit', '-q', '-m', `bad\n\nLocal-SDK-Fence: ${rid}:2`); const bad = git(wt, 'rev-parse', 'HEAD').stdout.trim();
    const e2 = L.parseRawDiffZ(git(wt, 'diff-tree', '-r', '--no-renames', '--raw', '-z', '--root', '--no-abbrev', BASE, bad).stdout);
    rec('verifier library: protected file outside scope rejected', L.checkDiff({ ...R1.r, status: 'IN_PROGRESS' }, { base_sha: BASE, head_sha: bad, base_is_ancestor: true, entries: e2 }, R1.r.branch).length > 0);
    git(wt, 'reset', '-q', '--hard', head);
    // 5 checkpoint
    const cp = (tok = 2) => ({ reservation_id: rid, checkpoint: { head, time: F.iso(clk.t), tests: 'dry run', cost: { tokens: 10, usd: 0.01 }, resources: { cpu_share: 1, ram_gib: 1, disk_gib: 1, pg_workers: 2, heavy_build_slot: false } }, remote_head: head, facts: { commits: [{ sha: head, message: `x\n\nLocal-SDK-Fence: ${rid}:${tok}` }], comments: [] } });
    v = await ctx.b.checkpoint(cp()); rec('checkpoint accepted (fence + resources from the broker)', v.exit === 0, codes(v));
    // 6 pause / resume
    v = await ctx.b.pause({ reservation_id: rid }); rec('pause releases pg workers and bumps the token to 3', v.exit === 0 && v.verdict.facts.token === 3 && Object.keys(ctx.b.readState().jobs).length === 0, codes(v));
    clk.adv(120000);
    v = await ctx.b.claim({ reservation_id: rid, claim: { reservation_id: rid, fencing_token: 3, base_sha: BASE, worker_id: 'local-sdk-1', claimed_at: F.iso(clk.t) }, facts: { lock: LOCK, claim_server_time: F.iso(clk.t) } }); rec('resume claim with the new token', v.exit === 0, codes(v));
    // 7 stale worker
    v = await ctx.b.checkpoint(cp(2)); rec('stale worker (old fence token 2) rejected with exit 14', v.exit === 14, codes(v));
    let st = null; try { await ctx.b.admit({ agent_id: 'local-sdk-1', job_id: 'stale', reservation_id: rid, pg_workers: 1, fencing_token: 2 }); } catch (e) { st = e.code; } rec('stale worker admission rejected with 14', st === 14);
    // 8 crash recovery of an orphaned lease
    const pgw = F.spawnSleeper();
    await ctx.b.admit({ agent_id: 'local-sdk-1', job_id: 'orphan-job', reservation_id: rid, pg_workers: 1, fencing_token: 3, processes: [{ pid: pgw.pid, start: pgw.start }] });
    const tokBefore = ctx.b.readState().fencing_token;
    worker.kill(); await new Promise((r) => setTimeout(r, 300));   // holder crash; the OS released the mutex
    await ctx.b.withLock(async () => {});
    const stt = await ctx.b.status();
    rec('orphaned lease detected, cleaned by PID+start identity, fencing token bumped', stt.jobs.length === 0 && stt.fencing_token === tokBefore + 1 && ctx.kills.some((k) => k[0] === pgw.pid) && stt.last_recovery.length === 1, JSON.stringify(stt.last_recovery));
    pgw.kill();
    // 9 reclaim
    v = await ctx.b.reclaim({ reservation_id: rid, lock: LOCK, reclaim: { worker_shutdown_confirmed: true, last_checkpoint_head: head, remote_head: head, last_checkpoint_time: F.iso(clk.t - 3600e3), active_run_isolated_pids: [], lock_files_free: true, last_push_time: F.iso(clk.t - 1200e3) } });
    rec('reclaim per verifier rules with journal evidence', v.exit === 0 && ctx.b.readState().reservations[rid].status === 'AVAILABLE', codes(v));
    // 10 second reservation completes
    const w2 = F.spawnSleeper(); const R2 = mkRsv(5, { reservation_id: undefined });
    const r2 = F.rsvAt(clk.t + 5000, { base_sha: BASE, worktree: wt, branch: 'local/LS-002-second', allowed_files: ['docs/evidence/ls-002/**'], task_id: 'LS-002', worker_id: 'local-sdk-2' }); const t2 = JSON.stringify(r2);
    v = await ctx.b.reserve({ text: t2, facts: F.attFacts(t2) }); rec('re-issue as a new reservation', v.exit === 0, codes(v));
    await ctx.b.register('local-sdk-2', w2.pid, w2.start);
    v = await ctx.b.claim({ reservation_id: r2.reservation_id, claim: { reservation_id: r2.reservation_id, fencing_token: 2, base_sha: BASE, worker_id: 'local-sdk-2', claimed_at: F.iso(clk.t) }, facts: { lock: LOCK, claim_server_time: F.iso(clk.t) } });
    rec('claim of the re-issued reservation', v.exit === 0, codes(v));
    v = await ctx.b.complete({ reservation_id: r2.reservation_id, head: 'f'.repeat(40), fencing_token: 2 }); rec('complete -> REVIEW_REQUIRED', v.exit === 0 && ctx.b.readState().reservations[r2.reservation_id].status === 'REVIEW_REQUIRED', codes(v));
    w2.kill(); void R2;
  } catch (e) { rec('unexpected error', false, e.stack || e.message); } finally {
    worker.kill();
    fs.rmSync(work, { recursive: true, force: true }); if (area) fs.rmSync(area, { recursive: true, force: true });
    if (IS_ROOT && CREATED_USER) { spawnSync('/usr/sbin/userdel', ['lsdktest']); spawnSync('/usr/sbin/groupdel', ['lsdktest']); }
  }
  const fail = steps.filter((s) => s.status === 'FAIL').length; const skipped = steps.filter((s) => s.status === 'SKIPPED').length;
  process.stdout.write(JSON.stringify({ gate: 'e2e_dry_run', status: fail ? 'FAIL' : (skipped ? 'PASS_WITH_SKIPPED' : 'PASS'), pass: steps.filter((s) => s.status === 'PASS').length, fail, skipped, steps }) + '\n');
  return fail ? 1 : 0;
}
main().then((c) => { process.exitCode = c; });
