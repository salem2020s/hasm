'use strict';
// Boundary tests. Tests that need root (this machine runs them as root) print NOT VERIFIED and skip when not root.
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const F = require('./fixtures.js');
const BOUNDARY_DIR = process.env.LSB_BOUNDARY_DIR || path.join(__dirname, '..', 'pg-boundary');
const B = require(path.join(BOUNDARY_DIR, 'boundary.js'));
const { sha256 } = require(path.join(F.BROKER_DIR, 'util.js'));

const IS_ROOT = process.getuid && process.getuid() === 0;
const rt = IS_ROOT ? test : (name) => test(name, { skip: 'NOT VERIFIED: needs root' });
const UID = 59871; const GID = 59871;
// root-owned, non-writable-parent working area (cannot be under /tmp, which is world-writable)
const ROOT_AREA = IS_ROOT ? fs.mkdtempSync('/var/lib/hasm-lsdk-test-') : null;
if (IS_ROOT) fs.chmodSync(ROOT_AREA, 0o755);
const WORKER_ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'lsw-')); fs.chmodSync(WORKER_ROOT, 0o755);
test.after(() => { if (ROOT_AREA) fs.rmSync(ROOT_AREA, { recursive: true, force: true }); fs.rmSync(WORKER_ROOT, { recursive: true, force: true }); if (IS_ROOT) { spawnSync('/usr/sbin/userdel', ['lsdktest']); spawnSync('/usr/sbin/groupdel', ['lsdktest']); } });
const sleepers = []; test.after(() => sleepers.forEach((s) => s.kill()));

const sh = (...a) => spawnSync(a[0], a.slice(1), { encoding: 'utf8' });
const mkCfg = (over = {}) => ({
  schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: path.join(ROOT_AREA, 'pins'), work_root: path.join(ROOT_AREA, 'work'),
  worker_root: WORKER_ROOT, results_root: path.join(ROOT_AREA, 'results'), broker_state_dir: path.join(ROOT_AREA, 'broker', 'state'), dry_run: true, self_dir_check: false, ...over,
});
const writeCfg = (c) => { const f = path.join(ROOT_AREA, `cfg-${Math.random().toString(16).slice(2)}.json`); fs.writeFileSync(f, JSON.stringify(c)); return f; };

// A throwaway git repo that plays the role of "main at base_sha" with the pg harness scripts.
let REPO; let BASE_SHA;
function makeRepo() {
  REPO = fs.mkdtempSync(path.join(os.tmpdir(), 'lsrepo-'));
  const w = (f, t) => { fs.mkdirSync(path.dirname(path.join(REPO, f)), { recursive: true }); fs.writeFileSync(path.join(REPO, f), t); };
  for (const f of ['run-isolated.sh', 'new-test-cluster.sh', 'run-pg-tests.sh', 'destroy-test-cluster.sh', 'common.sh']) w(`scripts/test-pg/${f}`, `#!/usr/bin/env bash\necho ${f}\n`);
  w('tools/verify/pg-trx-check.js', '// x\n'); w('.github/workflows/backend.yml', 'name: x\n'); w('README.md', 'x');
  const g = (...a) => spawnSync('/usr/bin/git', ['-C', REPO, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { encoding: 'utf8' });
  g('init', '-q'); g('add', '-A'); g('commit', '-q', '-m', 'base'); BASE_SHA = g('rev-parse', 'HEAD').stdout.trim();
}
function freshPins() {
  fs.rmSync(path.join(ROOT_AREA, 'pins'), { recursive: true, force: true }); fs.mkdirSync(path.join(ROOT_AREA, 'pins'), { mode: 0o755 });
  return B.prepareBase({ repo: REPO, baseSha: BASE_SHA, pinRoot: path.join(ROOT_AREA, 'pins') });
}
if (IS_ROOT) { makeRepo(); test.after(() => fs.rmSync(REPO, { recursive: true, force: true })); }
const refused = (fn, re) => assert.throws(fn, (e) => { assert.equal(e.code, 17, e.message); if (re) assert.match(e.message, re); return true; });

// ------------------------------------------------------------- arguments
test('args: only "--reservation-id <id> --shard <name>" is accepted', () => {
  assert.deepEqual(B.validateArgs(['--reservation-id', F.RID, '--shard', 'pg-all']), { reservation_id: F.RID, shard: 'pg-all' });
});
test('args: every other form is refused', () => {
  const ok = ['--reservation-id', F.RID, '--shard', 'pg-all'];
  for (const bad of [[], ok.slice(0, 2), [...ok, '--build'], [...ok, 'extra'], ['--shard', 'pg-all', '--reservation-id', F.RID], ['--reservation-id', 'RSV-bad', '--shard', 'pg-all'], ['--reservation-id', F.RID, '--shard', '../x'],
    ['--reservation-id', F.RID, '--shard', 'a;rm -rf /'], ['--reservation-id', F.RID, '--shard', ''], ['--reservation-id', F.RID, '--shard', 'x'.repeat(65)], ['--reservation-id', F.RID, '--shard', '$(id)'], ['--worktree', '/tmp/x', '--shard', 'a'], 'str', null]) refused(() => B.validateArgs(bad));
});

// ------------------------------------------------------------- config
test('config: unprivileged identity must not be root or a system id; unknown keys refused', () => {
  const f = (c) => { const x = path.join(WORKER_ROOT, `c${Math.random()}.json`); fs.writeFileSync(x, JSON.stringify(c)); return B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'test' }); };
  const base = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: '/a', work_root: '/b', worker_root: '/c', results_root: '/d', broker_state_dir: '/e' };
  assert.ok(f(base));
  for (const u of [{ user: 'root', uid: 0, gid: 0 }, { user: 'sys', uid: 999, gid: 999 }, { user: 'x', uid: UID, gid: 0 }, { user: 'Bad User', uid: UID, gid: GID }]) assert.throws(() => f({ ...base, unpriv: u }), /unpriv/);
  assert.throws(() => f({ ...base, extra: 1 }), /unknown boundary config key/); assert.throws(() => f({ ...base, pin_root: 'rel' }), /absolute/);
});
test('config: dry_run and disabled self-check are refused outside HASM_SDK_ENV=test/non-production', () => {
  const x = path.join(WORKER_ROOT, 'p.json'); const base = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: '/a', work_root: '/b', worker_root: '/c', results_root: '/d', broker_state_dir: '/e' };
  fs.writeFileSync(x, JSON.stringify({ ...base, dry_run: true })); assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'production' }), /production/);
  fs.writeFileSync(x, JSON.stringify({ ...base, self_dir_check: false })); assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'production' }), /HASM_SDK_ENV=test/);
});

// ------------------------------------------------------------- root-owned path checks
rt('path: system directories pass; /tmp planted paths and a writable parent are refused', () => {
  assert.equal(B.assertRootOwnedPath('/usr/bin'), '/usr/bin');
  refused(() => B.assertRootOwnedPath(WORKER_ROOT), /writable/);
  const d = path.join(ROOT_AREA, 'gw'); fs.mkdirSync(d, { mode: 0o755 }); fs.chmodSync(d, 0o775); refused(() => B.assertRootOwnedPath(d), /writable/);
  fs.chmodSync(d, 0o755); assert.equal(B.assertRootOwnedPath(d), d);
});
rt('path: symlink components are refused (TOCTOU swap target)', () => {
  const real = path.join(ROOT_AREA, 'real'); fs.mkdirSync(real, { mode: 0o755 }); const link = path.join(ROOT_AREA, 'link'); fs.symlinkSync(real, link);
  refused(() => B.assertRootOwnedPath(link), /symlink|resolves/); refused(() => B.assertRootOwnedPath(path.join(link, 'x')));
});
rt('path: a directory owned by another user is refused', () => {
  const d = path.join(ROOT_AREA, 'owned'); fs.mkdirSync(d, { mode: 0o755 }); fs.chownSync(d, UID, GID); refused(() => B.assertRootOwnedPath(d), /not root-owned/);
});
rt('path: relative paths refused', () => { refused(() => B.assertRootOwnedPath('usr/bin'), /absolute/); });
rt('root: wrapper refuses to run as non-root', () => {
  const real = process.getuid; process.getuid = () => 1000;
  try { refused(() => B.assertRoot(), /non-root/); const r = B.execute('/nonexistent', []); assert.equal(r.exit, 17); } finally { process.getuid = real; }
});

// ------------------------------------------------------------- unprivileged user (created for real)
rt('user: the unprivileged user is created with a fixed uid/gid, no sudo/wheel, and is idempotent', () => {
  const r = B.ensureUnprivUser(mkCfg()); assert.deepEqual(r, { user: 'lsdktest', uid: UID, gid: GID }); B.ensureUnprivUser(mkCfg());
  const groups = sh('/usr/bin/id', '-Gn', 'lsdktest').stdout.trim().split(/\s+/); assert.deepEqual(groups, ['lsdktest']);
  assert.ok(!fs.existsSync('/etc/sudoers.d/lsdktest')); assert.ok(!/lsdktest/.test(fs.existsSync('/etc/sudoers') ? fs.readFileSync('/etc/sudoers', 'utf8') : ''));
  assert.match(sh('/usr/bin/getent', 'passwd', 'lsdktest').stdout, /nologin/);
});
rt('user: the primitive drops to the fixed uid/gid, clears groups, no_new_privs and all capabilities', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const st = B.unprivArgv(cfg, ['/bin/sh', '-c', 'id -u; id -g; id -G; grep -E "^(NoNewPrivs|CapEff|CapBnd|CapInh)" /proc/self/status']);
  const r = sh(st.argv[0], ...st.argv.slice(1)); assert.equal(r.status, 0, r.stderr);
  const l = r.stdout.trim().split('\n'); assert.equal(l[0], String(UID)); assert.equal(l[1], String(GID)); assert.equal(l[2], String(GID));
  assert.match(r.stdout, /NoNewPrivs:\s+1/); assert.match(r.stdout, /CapEff:\s+0+$/m); assert.match(r.stdout, /CapBnd:\s+0+$/m);
});
rt('user: the unprivileged user cannot become root (su/sudo/setuid file creation)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const run = (cmd) => { const st = B.unprivArgv(cfg, ['/bin/sh', '-c', cmd]); return sh(st.argv[0], ...st.argv.slice(1)); };
  assert.notEqual(run('/usr/bin/sudo -n true 2>/dev/null').status, 0);
  const f = path.join(WORKER_ROOT, 'suid'); fs.copyFileSync('/usr/bin/id', f); fs.chmodSync(f, 0o4755); fs.chownSync(f, 0, 0);   // even a root-owned setuid binary gains nothing under no_new_privs
  assert.equal(run(`${f} -u`).stdout.trim(), String(UID));
});

// ------------------------------------------------------------- planted worker scripts are never executed as root (critical rule 3)
function plantWorktree(name) {
  const wt = path.join(WORKER_ROOT, name); fs.mkdirSync(path.join(wt, 'scripts', 'test-pg'), { recursive: true });
  for (const f of ['run-isolated.sh', 'new-test-cluster.sh', 'run-pg-tests.sh', 'destroy-test-cluster.sh', 'common.sh']) fs.writeFileSync(path.join(wt, 'scripts', 'test-pg', f), `#!/bin/sh\nid -u > "$(dirname "$0")/../../marker-${f}.uid"\n`, { mode: 0o755 });
  fs.writeFileSync(path.join(wt, 'evil.sh'), '#!/bin/sh\nid -u > "$(dirname "$0")/evil.uid"\n', { mode: 0o755 });
  fs.symlinkSync('/etc/shadow', path.join(wt, 'shadow-link')); fs.writeFileSync(path.join(wt, 'data.txt'), 'hello');
  spawnSync('/usr/bin/chmod', ['-R', 'a+rX', wt]); return wt;
}
rt('no-root-exec: a planted worktree script runs as the unprivileged uid when executed through the plan primitive', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const wt = plantWorktree('wt-plant'); fs.chmodSync(wt, 0o777);
  const st = B.unprivArgv(cfg, ['/bin/sh', path.join(wt, 'evil.sh')]); const r = sh(st.argv[0], ...st.argv.slice(1)); assert.equal(r.status, 0, r.stderr);
  assert.equal(fs.readFileSync(path.join(wt, 'evil.uid'), 'utf8').trim(), String(UID)); assert.notEqual(fs.readFileSync(path.join(wt, 'evil.uid'), 'utf8').trim(), '0');
});
rt('no-root-exec: assertRootStep refuses a root step that executes anything from the worker tree or its copy', () => {
  const ctx = { pinBase: '/var/lib/pins/base', workerPaths: [WORKER_ROOT + '/wt', WORKER_ROOT], dataOnlyPaths: ['/run/x/src'] };
  refused(() => B.assertRootStep({ who: 'root', argv: [WORKER_ROOT + '/wt/evil.sh'] }, ctx), /NO_ROOT_EXEC/);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/bin/sh', WORKER_ROOT + '/wt/evil.sh'] }, ctx), /NO_ROOT_EXEC/);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/usr/bin/unshare', '--', WORKER_ROOT + '/wt/scripts/test-pg/new-test-cluster.sh'] }, ctx), /NO_ROOT_EXEC/);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/usr/bin/unshare', '--', '/run/x/src/scripts/run.sh'] }, ctx), /NO_ROOT_EXEC/);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/bin/bash', '-c', 'x'] }, ctx), /NO_ROOT_EXEC/);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/var/lib/pins/base-evil/x.sh'] }, ctx), /NO_ROOT_EXEC/);
  B.assertRootStep({ who: 'root', argv: ['/usr/bin/install', '-d', '/run/x/src'] }, ctx);
  refused(() => B.assertRootStep({ who: 'root', argv: ['/var/lib/pins/base/../../../tmp/x.sh'.replace('/../../../tmp', '/..')] }, { ...ctx, pinBase: '/var/lib/pins/base' }), /NO_ROOT_EXEC/);
  B.assertRootStep({ who: 'root', argv: ['/usr/bin/unshare', '--net', '--', '/var/lib/pins/base/scripts/test-pg/new-test-cluster.sh'] }, ctx);
  B.assertRootStep({ who: 'unpriv', argv: [WORKER_ROOT + '/wt/evil.sh'] }, ctx);
});

// ------------------------------------------------------------- pins (critical rule 2)
rt('pins: prepareBase exports the scripts of base_sha root-owned and verifyPins accepts them', () => {
  const r = freshPins(); assert.ok(Object.keys(r.files).includes('scripts/test-pg/run-isolated.sh'));
  const v = B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA); assert.equal(v.files.length, Object.keys(r.files).length);
  assert.equal(fs.statSync(path.join(r.dest, 'scripts/test-pg/run-isolated.sh')).uid, 0);
});
rt('pins: a modified pinned script is refused (hash mismatch)', () => {
  const r = freshPins(); fs.appendFileSync(path.join(r.dest, 'scripts/test-pg/new-test-cluster.sh'), 'echo pwned\n');
  refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /PIN_MISMATCH.*new-test-cluster/);
});
rt('pins: tampering with the pin file to match a modified script is caught by the base sha / schema checks only if inconsistent', () => {
  const r = freshPins(); const pf = JSON.parse(fs.readFileSync(r.pinFile, 'utf8')); pf.base_sha = 'e'.repeat(40); fs.writeFileSync(r.pinFile, JSON.stringify(pf));
  refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /another base_sha/);
});
rt('pins: an extra unpinned file in the pinned directory is refused', () => {
  const r = freshPins(); fs.writeFileSync(path.join(r.dest, 'scripts/test-pg/extra.sh'), '#!/bin/sh\n'); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /not pinned/);
});
rt('pins: a missing pinned file is refused', () => {
  const r = freshPins(); fs.rmSync(path.join(r.dest, 'scripts/test-pg/common.sh')); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /missing/);
});
rt('pins: a pin entry that is not a sha256, or run-isolated.sh not pinned, is refused', () => {
  const r = freshPins(); const pf = JSON.parse(fs.readFileSync(r.pinFile, 'utf8')); pf.files['scripts/test-pg/common.sh'] = 'abc'; fs.writeFileSync(r.pinFile, JSON.stringify(pf)); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /not a sha256/);
  const r2 = freshPins(); const p2 = JSON.parse(fs.readFileSync(r2.pinFile, 'utf8')); delete p2.files['scripts/test-pg/run-isolated.sh']; fs.writeFileSync(r2.pinFile, JSON.stringify(p2)); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /PIN_MISMATCH/);
});
rt('pins: a pinned script owned by the worker user or made group-writable is refused even if the bytes match', () => {
  const r = freshPins(); const f = path.join(r.dest, 'scripts/test-pg/common.sh'); fs.chownSync(f, UID, GID); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /root-owned/);
  const r2 = freshPins(); const g = path.join(r2.dest, 'scripts/test-pg/common.sh'); fs.chmodSync(g, 0o775); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /writable|root-owned/);
});
rt('pins: a symlink in place of a pinned script is refused (no follow)', () => {
  const r = freshPins(); const f = path.join(r.dest, 'scripts/test-pg/common.sh'); fs.rmSync(f); fs.symlinkSync(path.join(r.dest, 'scripts/test-pg/run-isolated.sh'), f);
  assert.throws(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA));
});
rt('pins: a base directory that is group-writable (swap risk) is refused', () => {
  const r = freshPins(); fs.chmodSync(r.dest, 0o775); refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), BASE_SHA), /writable/);
});
rt('pins: prepareBase never overwrites an existing pinned base and rejects a bad sha', () => {
  const r = freshPins(); refused(() => B.prepareBase({ repo: REPO, baseSha: BASE_SHA, pinRoot: path.join(ROOT_AREA, 'pins') }), /exists/); refused(() => B.prepareBase({ repo: REPO, baseSha: 'xyz', pinRoot: path.join(ROOT_AREA, 'pins') }));
  refused(() => B.verifyPins(path.join(ROOT_AREA, 'pins'), 'e'.repeat(40)));
});
rt('pins: the scripts come from the base commit, never from the working copy of the repo', () => {
  fs.appendFileSync(path.join(REPO, 'scripts/test-pg/common.sh'), '# dirty\n'); const r = freshPins();
  assert.ok(!fs.readFileSync(path.join(r.dest, 'scripts/test-pg/common.sh'), 'utf8').includes('dirty')); spawnSync('/usr/bin/git', ['-C', REPO, 'checkout', '--', '.']);
});

// ------------------------------------------------------------- authorize + plan + dry run
async function setupBroker(rsvOver = {}, { admit = true, status = 'IN_PROGRESS' } = {}) {
  fs.rmSync(path.join(ROOT_AREA, 'broker'), { recursive: true, force: true }); fs.mkdirSync(path.join(ROOT_AREA, 'broker'), { mode: 0o755 });
  const clk = { t: Date.now(), now: () => clk.t };
  const ctx = F.mkBroker({ dir: path.join(ROOT_AREA, 'broker'), clk });
  const wt = plantWorktree('wt-' + Math.random().toString(16).slice(2, 8)); const rsv = F.rsvAt(clk.t, { base_sha: BASE_SHA, worktree: wt, expected_tests: ['pg-all'], ...rsvOver });
  const text = JSON.stringify(rsv); const s = F.spawnSleeper(); sleepers.push(s);
  const r = await ctx.b.reserve({ text, facts: F.attFacts(text) }); assert.equal(r.exit, 0, JSON.stringify(r.verdict.reasons));
  await ctx.b.register('local-sdk-1', s.pid, s.start);
  const claim = { reservation_id: rsv.reservation_id, fencing_token: 2, base_sha: BASE_SHA, worker_id: 'local-sdk-1', claimed_at: F.iso(clk.t) };
  assert.equal((await ctx.b.claim({ reservation_id: rsv.reservation_id, claim, facts: { lock: F.attFacts(text).lock, claim_server_time: F.iso(clk.t) } })).exit, 0);
  if (admit) await ctx.b.admit({ agent_id: 'local-sdk-1', job_id: 'jb', reservation_id: rsv.reservation_id, pg_workers: 2, fencing_token: 2 });
  if (status !== 'IN_PROGRESS') await ctx.b.pause({ reservation_id: rsv.reservation_id });
  return { ctx, rsv, wt };
}
rt('authorize: valid admitted reservation is accepted', async () => {
  freshPins(); const { rsv } = await setupBroker(); const a = B.authorize(mkCfg(), { reservation_id: rsv.reservation_id, shard: 'pg-all' }); assert.equal(a.workers, 2);
});
rt('authorize: not admitted, wrong shard, paused, unknown reservation, expired are refused (17)', async () => {
  freshPins();
  let x = await setupBroker({}, { admit: false }); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }), /NOT_ADMITTED/);
  x = await setupBroker(); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'other' }), /SHARD_NOT_IN_RESERVATION/);
  refused(() => B.authorize(mkCfg(), { reservation_id: F.RID, shard: 'pg-all' }), /UNKNOWN/);
  refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }, Date.now() + 7 * 3600e3), /verifier/);
  x = await setupBroker({}, { status: 'PAUSED' }); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }), /verifier/);
});
rt('authorize: a reservation without pg workers is refused', async () => {
  freshPins(); const x = await setupBroker({ resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 0, heavy_build_slot: false } }, { admit: false });
  refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }), /no pg workers|NOT_ADMITTED/);
});
rt('authorize: the broker state file must itself be root-owned with safe parents', async () => {
  freshPins(); const x = await setupBroker(); const cfg = mkCfg({ broker_state_dir: path.join(WORKER_ROOT, 'state') }); fs.mkdirSync(cfg.broker_state_dir, { recursive: true });
  fs.copyFileSync(path.join(ROOT_AREA, 'broker', 'state', 'state.json'), path.join(cfg.broker_state_dir, 'state.json'));
  refused(() => B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }), /writable|not root-owned/);
});
rt('worktree: must resolve under worker_root; symlink escape and sibling-prefix tricks are refused', () => {
  const cfg = mkCfg(); const outside = fs.mkdtempSync(path.join(os.tmpdir(), 'lsout-')); const link = path.join(WORKER_ROOT, 'escape'); fs.symlinkSync(outside, link);
  refused(() => B.resolveWorktree(cfg, { worktree: link }), /OUTSIDE/); refused(() => B.resolveWorktree(cfg, { worktree: outside }), /OUTSIDE/);
  const sibling = WORKER_ROOT + '-evil'; fs.mkdirSync(sibling); try { refused(() => B.resolveWorktree(cfg, { worktree: sibling }), /OUTSIDE/); } finally { fs.rmSync(sibling, { recursive: true }); fs.rmSync(outside, { recursive: true }); }
  const ok = path.join(WORKER_ROOT, 'okwt'); fs.mkdirSync(ok); assert.equal(B.resolveWorktree(cfg, { worktree: ok }), ok);
  assert.throws(() => B.resolveWorktree(cfg, { worktree: path.join(WORKER_ROOT, 'missing') }));
});
rt('plan: root steps are only allow-listed binaries or pinned scripts; test and build run unprivileged; run-isolated.sh and run-pg-tests.sh are never executed', async () => {
  freshPins(); const x = await setupBroker(); const cfg = mkCfg(); const pins = B.verifyPins(cfg.pin_root, BASE_SHA);
  const auth = B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }); const plan = B.buildPlan(cfg, { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }, auth, pins, path.join(ROOT_AREA, 'work', 'run-x'));
  const root = plan.steps.filter((s) => s.who === 'root' && s.argv); assert.ok(root.length >= 3);
  for (const s of root) assert.ok(B.ROOT_BINARIES.has(s.argv[0]) || s.argv[0].startsWith(pins.base + '/'), s.id);
  for (const s of plan.steps.filter((q) => q.who === 'unpriv')) { assert.equal(s.argv[0], '/usr/bin/setpriv'); assert.ok(s.argv.includes(`--reuid=${UID}`) && s.argv.includes('--no-new-privs') && s.argv.includes('--clear-groups')); }
  const all = JSON.stringify(plan.steps.map((s) => s.argv)); assert.ok(!all.includes('run-isolated.sh') && !all.includes('run-pg-tests.sh'));
  assert.ok(all.includes('new-test-cluster.sh')); assert.ok(plan.steps.find((s) => s.id === 'namespace').argv.includes('--net'));
  for (const s of root) for (const a of s.argv) assert.ok(!String(a).startsWith(x.wt), 'root step names the worker tree');
});
rt('dry run (end to end through the wrapper): validated, planned, nothing executed, results dir untouched', async () => {
  freshPins(); const x = await setupBroker(); fs.mkdirSync(path.join(ROOT_AREA, 'work'), { mode: 0o755, recursive: true });
  const cf = writeCfg(mkCfg()); const r = B.execute(cf, ['--reservation-id', x.rsv.reservation_id, '--shard', 'pg-all'], { HASM_SDK_ENV: 'test' });
  assert.equal(r.exit, 0, JSON.stringify(r.summary)); assert.equal(r.summary.dry_run, true); assert.ok(r.summary.steps.length >= 6);
  assert.ok(!fs.existsSync(path.join(x.wt, 'marker-run-isolated.sh.uid')), 'no planted script executed');
  assert.ok(!fs.existsSync(path.join(ROOT_AREA, 'results')));
});
rt('dry run: every refusal maps to exit 17 and nothing runs (extra argument, tampered pin, unadmitted job)', async () => {
  freshPins(); const x = await setupBroker(); const cf = writeCfg(mkCfg()); const a = ['--reservation-id', x.rsv.reservation_id, '--shard', 'pg-all'];
  assert.equal(B.execute(cf, [...a, '--build'], { HASM_SDK_ENV: 'test' }).exit, 17);
  fs.appendFileSync(path.join(ROOT_AREA, 'pins', BASE_SHA, 'scripts/test-pg/common.sh'), 'x'); const r = B.execute(cf, a, { HASM_SDK_ENV: 'test' }); assert.equal(r.exit, 17); assert.match(r.summary.refused, /PIN_MISMATCH/);
  freshPins(); const y = await setupBroker({}, { admit: false }); assert.equal(B.execute(cf, ['--reservation-id', y.rsv.reservation_id, '--shard', 'pg-all'], { HASM_SDK_ENV: 'test' }).exit, 17);
  assert.equal(B.execute('/nonexistent.json', a, { HASM_SDK_ENV: 'test' }).exit, 3);
});
rt('real unprivileged steps: the tree is copied AS the unprivileged user, symlinks stay links, planted scripts run as uid != 0', async () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); freshPins(); const x = await setupBroker(); fs.mkdirSync(path.join(ROOT_AREA, 'work'), { mode: 0o755, recursive: true });
  const pins = B.verifyPins(cfg.pin_root, BASE_SHA); const auth = B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'pg-all' });
  const run = fs.mkdtempSync(path.join(ROOT_AREA, 'work', 'run-')); fs.chmodSync(run, 0o711);
  const plan = B.buildPlan(cfg, { reservation_id: x.rsv.reservation_id, shard: 'pg-all' }, auth, pins, run);
  for (const id of ['mkdirs', 'copy-tree-as-unpriv']) { const r = B.runStep(plan.steps.find((s) => s.id === id), {}); assert.equal(r.status, 0, id + (r.stderr || '')); }
  const copy = path.join(run, 'src'); assert.equal(fs.readFileSync(path.join(copy, 'data.txt'), 'utf8'), 'hello'); assert.equal(fs.statSync(path.join(copy, 'data.txt')).uid, UID);
  assert.ok(fs.lstatSync(path.join(copy, 'shadow-link')).isSymbolicLink()); assert.equal(fs.statSync(copy).uid, UID);
  const st = B.unprivArgv(cfg, ['/bin/sh', path.join(copy, 'evil.sh')], { cwd: copy }); const e = sh(st.argv[0], ...st.argv.slice(1)); assert.equal(e.status, 0, e.stderr);
  assert.equal(fs.readFileSync(path.join(copy, 'evil.uid'), 'utf8').trim(), String(UID));
  const st2 = B.unprivArgv(cfg, ['/bin/cat', path.join(copy, 'shadow-link')]); assert.notEqual(sh(st2.argv[0], ...st2.argv.slice(1)).status, 0, 'the unprivileged user cannot read /etc/shadow through the copied link');
});

// ------------------------------------------------------------- copy-out of results
const lim = { max_files: 50, max_result_files: 50, max_result_bytes: 1024 };
test('results: regular allow-listed files are copied by descriptor with hashes', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const d = path.join(F.tmp(), 'out'); fs.writeFileSync(path.join(s, 'a.trx'), 'trx'); fs.mkdirSync(path.join(s, 'trx')); fs.writeFileSync(path.join(s, 'trx', 'b.log'), 'log');
  const r = B.copyOutResults(s, d, lim); assert.deepEqual(r.copied.map((c) => c.name).sort(), ['a.trx', 'trx/b.log']); assert.equal(r.copied[0].sha256.length, 64); assert.ok(fs.existsSync(path.join(d, 'trx__b.log')));
});
test('results: symlinks, FIFOs, oversize files, disallowed extensions and odd names are refused', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const d = path.join(F.tmp(), 'out');
  fs.symlinkSync('/etc/passwd', path.join(s, 'link.log')); spawnSync('/usr/bin/mkfifo', [path.join(s, 'pipe.log')]); fs.writeFileSync(path.join(s, 'big.log'), 'x'.repeat(2000)); fs.writeFileSync(path.join(s, 'run.sh'), '#!/bin/sh'); fs.writeFileSync(path.join(s, 'we ird.log'), 'x'); fs.writeFileSync(path.join(s, 'ok.log'), 'fine');
  const r = B.copyOutResults(s, d, lim); assert.deepEqual(r.copied.map((c) => c.name), ['ok.log']);
  const why = Object.fromEntries(r.refused.map((x) => [x.name, x.why])); assert.match(why['link.log'], /open refused/); assert.match(why['pipe.log'], /not a regular file/); assert.match(why['big.log'], /too large/); assert.match(why['run.sh'], /extension/); assert.match(why['we ird.log'], /name/);
  assert.ok(!fs.existsSync(path.join(d, 'link.log')));
});
test('results: file count limit, depth limit, and no overwrite of an existing destination file', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); for (let i = 0; i < 5; i++) fs.writeFileSync(path.join(s, `f${i}.log`), 'x');
  const r = B.copyOutResults(s, path.join(F.tmp(), 'o'), { ...lim, max_result_files: 3 }); assert.equal(r.copied.length, 3); assert.equal(r.refused.length, 2);
  let deep = s; for (let i = 0; i < 5; i++) { deep = path.join(deep, `d${i}`); fs.mkdirSync(deep); } fs.writeFileSync(path.join(deep, 'deep.log'), 'x');
  const d2 = path.join(F.tmp(), 'o2'); const r2 = B.copyOutResults(s, d2, lim); assert.ok(r2.refused.some((x) => /too deep/.test(x.why)));
  assert.throws(() => B.copyOutResults(s, d2, lim), /EEXIST/);
});
test('results: a symlinked subdirectory is not followed', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const out = fs.mkdtempSync(path.join(WORKER_ROOT, 'o-')); fs.writeFileSync(path.join(out, 'secret.log'), 'secret'); fs.symlinkSync(out, path.join(s, 'sub'));
  const r = B.copyOutResults(s, path.join(F.tmp(), 'o'), lim); assert.equal(r.copied.length, 0);
});
