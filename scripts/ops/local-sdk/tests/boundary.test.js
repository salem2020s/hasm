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
// Review NEW-M4: tests never touch production names or uids. Test accounts live in the reserved TEST range 59900-59999 (production: 59870 broker, 59871 unprivileged test user), and
// only accounts THIS run created are deleted. If a test uid is held by an account that is not ours, the root-requiring tests are skipped (NOT VERIFIED), never forced.
const getent = (...a) => spawnSync('/usr/bin/getent', a, { encoding: 'utf8' });
const NAME_BUSY = IS_ROOT && getent('passwd', 'lsdktest').status === 0; const UID_BUSY = IS_ROOT && getent('passwd', '59901').status === 0 && !/^lsdktest:/.test(getent('passwd', '59901').stdout);
const SAFE_ROOT = IS_ROOT && !NAME_BUSY && !UID_BUSY;
const rt = SAFE_ROOT ? test : (name) => test(name, { skip: IS_ROOT ? 'NOT VERIFIED: the test account name/uid is held by an account this run did not create' : 'NOT VERIFIED: needs root' });
const UID = 59901; const GID = 59901;
// root-owned, non-writable-parent working area (cannot be under /tmp, which is world-writable)
const ROOT_AREA = SAFE_ROOT ? fs.mkdtempSync('/var/lib/hasm-lsdk-test-') : null;
if (SAFE_ROOT) fs.chmodSync(ROOT_AREA, 0o755);
// the worker root lives under root-owned parents (review H2); WRITABLE is a deliberately unsafe (world-writable parent) area for the refusal tests
const WORKER_ROOT = SAFE_ROOT ? path.join(ROOT_AREA, 'workers') : fs.mkdtempSync(path.join(os.tmpdir(), 'lsw-')); fs.mkdirSync(WORKER_ROOT, { recursive: true }); fs.chmodSync(WORKER_ROOT, 0o755);
const WRITABLE = fs.mkdtempSync(path.join(os.tmpdir(), 'lswr-')); fs.chmodSync(WRITABLE, 0o755);
test.after(() => { if (ROOT_AREA) fs.rmSync(ROOT_AREA, { recursive: true, force: true }); fs.rmSync(WORKER_ROOT, { recursive: true, force: true }); fs.rmSync(WRITABLE, { recursive: true, force: true }); if (SAFE_ROOT) { spawnSync('/usr/sbin/userdel', ['lsdktest']); spawnSync('/usr/sbin/groupdel', ['lsdktest']); } });
const CL = require('./cleanup'); CL.onExit(() => { if (SAFE_ROOT) { if (ROOT_AREA) fs.rmSync(ROOT_AREA, { recursive: true, force: true }); spawnSync('/usr/sbin/userdel', ['lsdktest']); spawnSync('/usr/sbin/groupdel', ['lsdktest']); } if (typeof pfMade !== 'undefined' && pfMade) { spawnSync('/usr/sbin/userdel', ['lsdkpf']); spawnSync('/usr/sbin/groupdel', ['lsdkpf']); } });
const sleepers = []; test.after(() => sleepers.forEach((s) => s.kill()));

const sh = (...a) => spawnSync(a[0], a.slice(1), { encoding: 'utf8' });
const mkCfg = (over = {}) => ({
  schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: path.join(ROOT_AREA, 'pins'), work_root: path.join(ROOT_AREA, 'work'),
  worker_root: WORKER_ROOT, results_root: path.join(ROOT_AREA, 'results'), broker_state_dir: path.join(ROOT_AREA, 'broker', 'state'), broker_config: path.join(ROOT_AREA, 'broker.json'),
  test_mode: true, dry_run: true, self_dir_check: false, ...over,
});
const setWorkers = (on) => fs.writeFileSync(path.join(ROOT_AREA, 'broker.json'), JSON.stringify({ policy: { local_workers_enabled: on } }));
if (SAFE_ROOT) { setWorkers(true); fs.mkdirSync(path.join(ROOT_AREA, 'results'), { mode: 0o755 }); fs.mkdirSync(path.join(ROOT_AREA, 'work'), { mode: 0o755 }); }
const runU = (st, extra = {}) => spawnSync(st.argv[0], st.argv.slice(1), { encoding: 'utf8', env: st.env, cwd: st.cwd, ...extra });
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
if (SAFE_ROOT) { makeRepo(); test.after(() => fs.rmSync(REPO, { recursive: true, force: true })); }
const refused = (fn, re) => assert.throws(fn, (e) => { assert.equal(e.code, 17, e.message); if (re) assert.match(e.message, re); return true; });

// ------------------------------------------------------------- arguments
test('args: only "--reservation-id <id> --shard <name>" is accepted', () => {
  assert.deepEqual(B.validateArgs(['--reservation-id', F.RID, '--shard', 'class-SmokeTests']), { reservation_id: F.RID, shard: 'class-SmokeTests' });
});
test('args: every other form is refused', () => {
  const ok = ['--reservation-id', F.RID, '--shard', 'class-SmokeTests'];
  for (const bad of [[], ok.slice(0, 2), [...ok, '--build'], [...ok, 'extra'], ['--shard', 'class-SmokeTests', '--reservation-id', F.RID], ['--reservation-id', 'RSV-bad', '--shard', 'class-SmokeTests'], ['--reservation-id', F.RID, '--shard', '../x'],
    ['--reservation-id', F.RID, '--shard', 'a;rm -rf /'], ['--reservation-id', F.RID, '--shard', ''], ['--reservation-id', F.RID, '--shard', 'x'.repeat(65)], ['--reservation-id', F.RID, '--shard', '$(id)'], ['--worktree', '/tmp/x', '--shard', 'a'], 'str', null]) refused(() => B.validateArgs(bad));
});

// ------------------------------------------------------------- config
rt('config: unprivileged identity must not be root or a system id; unknown keys refused', () => {
  const f = (c) => { const x = path.join(ROOT_AREA, `c${Math.random()}.json`); fs.writeFileSync(x, JSON.stringify(c)); return B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'test' }); };
  const base = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: '/a', work_root: '/b', worker_root: '/c', results_root: '/d', broker_config: '/f', broker_state_dir: '/e', broker_config: '/f' };
  assert.ok(f(base));
  for (const u of [{ user: 'root', uid: 0, gid: 0 }, { user: 'sys', uid: 999, gid: 999 }, { user: 'human', uid: 1000, gid: 1000 }, { user: 'x', uid: 60000, gid: 60000 }, { user: 'x', uid: UID, gid: 0 }, { user: 'Bad User', uid: UID, gid: GID }]) assert.throws(() => f({ ...base, unpriv: u }), /unpriv/);
  assert.throws(() => f({ ...base, extra: 1 }), /unknown boundary config key/); assert.throws(() => f({ ...base, pin_root: 'rel' }), /absolute/);
});
rt('config: dry_run and disabled self-check are refused outside HASM_SDK_ENV=test/non-production', () => {
  const x = path.join(ROOT_AREA, 'p.json'); const base = { schema: 'hasm-local-sdk-pg-boundary-config/1', unpriv: { user: 'lsdktest', uid: UID, gid: GID }, pin_root: '/a', work_root: '/b', worker_root: '/c', results_root: '/d', broker_config: '/f', broker_state_dir: '/e' };
  fs.writeFileSync(x, JSON.stringify({ ...base, dry_run: true })); assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'test' }), /test_mode/);   // the env alone never enables it (H2)
  assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'production' }), /test_mode/);
  fs.writeFileSync(x, JSON.stringify({ ...base, dry_run: true, test_mode: true })); assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'production' }), /HASM_SDK_ENV=test/); assert.ok(B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'test' }));
  fs.writeFileSync(x, JSON.stringify({ ...base, self_dir_check: false })); assert.throws(() => B.loadBoundaryConfig(x, { HASM_SDK_ENV: 'production' }), /test_mode/);
});

// ------------------------------------------------------------- root-owned path checks
rt('path: system directories pass; /tmp planted paths and a writable parent are refused', () => {
  assert.equal(B.assertRootOwnedPath('/usr/bin'), '/usr/bin');
  refused(() => B.assertRootOwnedPath(WRITABLE), /writable/);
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
  const r = runU(st); assert.equal(r.status, 0, r.stderr);
  const l = r.stdout.trim().split('\n'); assert.equal(l[0], String(UID)); assert.equal(l[1], String(GID)); assert.equal(l[2], String(GID));
  assert.match(r.stdout, /NoNewPrivs:\s+1/); assert.match(r.stdout, /CapEff:\s+0+$/m); assert.match(r.stdout, /CapBnd:\s+0+$/m);
});
rt('user: the unprivileged user cannot become root (su/sudo/setuid file creation)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const run = (cmd) => { const st = B.unprivArgv(cfg, ['/bin/sh', '-c', cmd], { ro: [WORKER_ROOT] }); return runU(st); };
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
  const st = B.unprivArgv(cfg, ['/bin/sh', path.join(wt, 'evil.sh')], { rw: [wt] }); const r = runU(st); assert.equal(r.status, 0, r.stderr);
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
  const wt = plantWorktree('wt-' + Math.random().toString(16).slice(2, 8)); const rsv = F.rsvAt(clk.t, { base_sha: BASE_SHA, worktree: wt, expected_tests: ['class-SmokeTests'], ...rsvOver });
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
  freshPins(); const { rsv } = await setupBroker(); const a = B.authorize(mkCfg(), { reservation_id: rsv.reservation_id, shard: 'class-SmokeTests' }); assert.equal(a.workers, 2);
});
rt('authorize: not admitted, wrong shard, paused, unknown reservation, expired are refused (17)', async () => {
  freshPins();
  let x = await setupBroker({}, { admit: false }); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }), /NOT_ADMITTED/);
  x = await setupBroker(); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'other' }), /SHARD_NOT_IN_RESERVATION/);
  refused(() => B.authorize(mkCfg(), { reservation_id: F.RID, shard: 'class-SmokeTests' }), /UNKNOWN/);
  refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }, Date.now() + 7 * 3600e3), /verifier/);
  x = await setupBroker({}, { status: 'PAUSED' }); refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }), /verifier/);
});
rt('authorize: a reservation without pg workers is refused', async () => {
  freshPins(); const x = await setupBroker({ resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 0, heavy_build_slot: false } }, { admit: false });
  refused(() => B.authorize(mkCfg(), { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }), /no pg workers|NOT_ADMITTED/);
});
rt('authorize: the broker state file must itself be root-owned with safe parents', async () => {
  freshPins(); const x = await setupBroker(); const cfg = mkCfg({ broker_state_dir: path.join(WRITABLE, 'state') }); fs.mkdirSync(cfg.broker_state_dir, { recursive: true });
  fs.copyFileSync(path.join(ROOT_AREA, 'broker', 'state', 'state.json'), path.join(cfg.broker_state_dir, 'state.json'));
  refused(() => B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }), /writable|not root-owned/);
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
  const auth = B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }); const plan = B.buildPlan(cfg, { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }, auth, pins, path.join(ROOT_AREA, 'work', 'run-x'));
  const steps = [...plan.outer, ...plan.inner];
  const root = steps.filter((s) => s.who === 'root' && s.argv); assert.ok(root.length >= 3);
  for (const s of root) assert.ok(B.ROOT_BINARIES.has(s.argv[0]) || s.argv[0].startsWith(pins.base + '/'), s.id);
  for (const s of steps.filter((q) => q.who === 'unpriv')) { assert.ok(s.argv.includes(String(UID)) && B.ISOLATE_SCRIPT.includes('--no-new-privs') && B.ISOLATE_SCRIPT.includes('--clear-groups') && B.ISOLATE_SCRIPT.includes('setpriv')); assert.ok(s.argv.includes('--pid') && s.argv.includes('--mount') && B.ISOLATE_SCRIPT.includes('prlimit'), 'own mount+pid namespace and rlimits (M2)'); assert.ok(!s.argv.includes('env'), 'environment is the spawn env, never argv'); }
  const all = JSON.stringify(steps.map((s) => s.argv)); assert.ok(!all.includes('run-isolated.sh') && !all.includes('run-pg-tests.sh'));
  assert.ok(all.includes('new-test-cluster.sh'));
  // H1: build and test and the cluster are INNER steps (one namespace); restore is the only outer step with the network and runs before the cluster exists
  assert.deepEqual(plan.inner.map((s) => s.id), ['create-cluster', 'build-as-unpriv', 'test-as-unpriv', 'destroy-cluster']);
  assert.ok(plan.outer.some((s) => s.id === 'restore-as-unpriv') && !plan.inner.some((s) => /restore/.test(s.id)));
  assert.ok(plan.inner.find((s) => s.id === 'build-as-unpriv').argv.includes('--no-restore'));
  assert.ok(!plan.inner.find((s) => s.id === 'create-cluster').argv.includes('--kill-child'), 'the cluster must outlive the creation script');
  assert.equal(plan.inner.find((s) => s.id === 'test-as-unpriv').secrets, true); assert.ok(!JSON.stringify(plan.outer).includes('HASM_TEST_PG'), 'no connection secret outside the test step');
  for (const s of root) for (const a of s.argv) assert.ok(!String(a).startsWith(x.wt), 'root step names the worker tree');
});
rt('dry run (end to end through the wrapper): validated, planned, nothing executed, results dir untouched', async () => {
  freshPins(); const x = await setupBroker(); B.ensureUnprivUser(mkCfg());
  const cf = writeCfg(mkCfg()); const r = B.execute(cf, ['--reservation-id', x.rsv.reservation_id, '--shard', 'class-SmokeTests'], { HASM_SDK_ENV: 'test' });
  assert.equal(r.exit, 0, JSON.stringify(r.summary)); assert.equal(r.summary.dry_run, true); assert.ok(r.summary.steps.length >= 8);
  assert.ok(!fs.existsSync(path.join(x.wt, 'marker-run-isolated.sh.uid')), 'no planted script executed');
  assert.deepEqual(fs.readdirSync(path.join(ROOT_AREA, 'results')), []); assert.deepEqual(fs.readdirSync(path.join(ROOT_AREA, 'work')).filter((n) => n !== '.newroot'), [], 'the run directory is removed');
});
rt('dry run: every refusal maps to exit 17 and nothing runs (extra argument, tampered pin, unadmitted job)', async () => {
  freshPins(); const x = await setupBroker(); B.ensureUnprivUser(mkCfg()); const cf = writeCfg(mkCfg()); const a = ['--reservation-id', x.rsv.reservation_id, '--shard', 'class-SmokeTests'];
  assert.equal(B.execute(cf, [...a, '--build'], { HASM_SDK_ENV: 'test' }).exit, 17);
  fs.appendFileSync(path.join(ROOT_AREA, 'pins', BASE_SHA, 'scripts/test-pg/common.sh'), 'x'); const r = B.execute(cf, a, { HASM_SDK_ENV: 'test' }); assert.equal(r.exit, 17); assert.match(r.summary.refused, /PIN_MISMATCH/);
  freshPins(); const y = await setupBroker({}, { admit: false }); assert.equal(B.execute(cf, ['--reservation-id', y.rsv.reservation_id, '--shard', 'class-SmokeTests'], { HASM_SDK_ENV: 'test' }).exit, 17);
  assert.equal(B.execute('/nonexistent.json', a, { HASM_SDK_ENV: 'test' }).exit, 17);
});
rt('real unprivileged steps: the tree is copied AS the unprivileged user, symlinks stay links, planted scripts run as uid != 0', async () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); freshPins(); const x = await setupBroker();
  const pins = B.verifyPins(cfg.pin_root, BASE_SHA); const auth = B.authorize(cfg, { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' });
  const run = fs.mkdtempSync(path.join(ROOT_AREA, 'work', 'run-')); fs.chmodSync(run, 0o711);
  const plan = B.buildPlan(cfg, { reservation_id: x.rsv.reservation_id, shard: 'class-SmokeTests' }, auth, pins, run);
  for (const id of ['mkdirs', 'copy-tree-as-unpriv']) { const r = B.runStep(plan.outer.find((s) => s.id === id), {}); assert.equal(r.status, 0, id + (r.stderr || '')); }
  const copy = path.join(run, 'src'); assert.equal(fs.readFileSync(path.join(copy, 'data.txt'), 'utf8'), 'hello'); assert.equal(fs.statSync(path.join(copy, 'data.txt')).uid, UID);
  const sl = fs.lstatSync(path.join(copy, 'shadow-link')); assert.ok(sl.isSymbolicLink() || (sl.isFile() && fs.readFileSync(path.join(copy, 'shadow-link'), 'utf8') === '/etc/shadow'), 'an absolute link out of the tree is a link or (hardened tar) a plain file holding its target text, never a followed copy of the target'); assert.equal(fs.statSync(copy).uid, UID);
  const st = B.unprivArgv(cfg, ['/bin/sh', path.join(copy, 'evil.sh')], { cwd: copy, rw: [copy] }); const e = runU(st); assert.equal(e.status, 0, e.stderr);
  assert.equal(fs.readFileSync(path.join(copy, 'evil.uid'), 'utf8').trim(), String(UID));
  const st2 = B.unprivArgv(cfg, ['/bin/cat', path.join(copy, 'shadow-link')], { ro: [copy] }); const cat = runU(st2); assert.ok(!/^[a-z_-]+:[^:\n]*:[0-9]*:/m.test(cat.stdout), 'the unprivileged user never obtains /etc/shadow content through the copied link (dangling link or plain file with the target text)');
});

// ------------------------------------------------------------- copy-out of results (descriptor walk, exclusive destination; review M1)
const lim = { max_files: 50, max_result_files: 50, max_result_bytes: 1024, max_result_total_bytes: 1 << 20 };
let ridN = 0; const nextRid = () => `RSV-20261212T1000${String(ridN++ % 100).padStart(2, '0')}Z-ab12`;
const resRoot = () => { const d = fs.mkdtempSync(path.join(ROOT_AREA, 'res-')); fs.chmodSync(d, 0o755); return d; };
rt('results: regular allow-listed files are copied by descriptor with hashes into an exclusively created directory', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const R = resRoot(); const rid = nextRid(); fs.writeFileSync(path.join(s, 'a.trx'), 'trx'); fs.mkdirSync(path.join(s, 'trx')); fs.writeFileSync(path.join(s, 'trx', 'b.log'), 'log');
  const r = B.copyOutResults(s, R, rid, 'class-SmokeTests', lim); assert.deepEqual(r.copied.map((c) => c.name).sort(), ['a.trx', 'trx/b.log']); assert.equal(r.copied[0].sha256.length, 64); assert.ok(fs.existsSync(path.join(R, rid, 'class-SmokeTests', 'trx__b.log')));
  assert.equal(fs.statSync(path.join(R, rid, 'class-SmokeTests')).mode & 0o777, 0o700);
});
rt('results: symlinks, FIFOs, oversize files, disallowed extensions and odd names are refused', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const R = resRoot(); const rid = nextRid();
  fs.symlinkSync('/etc/passwd', path.join(s, 'link.log')); spawnSync('/usr/bin/mkfifo', [path.join(s, 'pipe.log')]); fs.writeFileSync(path.join(s, 'big.log'), 'x'.repeat(2000)); fs.writeFileSync(path.join(s, 'run.sh'), '#!/bin/sh'); fs.writeFileSync(path.join(s, 'we ird.log'), 'x'); fs.writeFileSync(path.join(s, 'ok.log'), 'fine');
  const r = B.copyOutResults(s, R, rid, 'class-SmokeTests', lim); assert.deepEqual(r.copied.map((c) => c.name), ['ok.log']);
  const why = Object.fromEntries(r.refused.map((x) => [x.name, x.why])); assert.match(why['link.log'], /not a regular/); assert.match(why['pipe.log'], /not a regular/); assert.match(why['big.log'], /too large/); assert.match(why['run.sh'], /extension/); assert.match(why['we ird.log'], /name/);
  assert.ok(Object.keys(why).some((k) => /d\n/.test(k) || /\n/.test(k)) === false);
  assert.ok(!fs.existsSync(path.join(R, rid, 'class-SmokeTests', 'link.log')));
});
rt('results: file count limit, depth limit; an existing destination (also a planted symlink) is refused, never followed (M1/P2)', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); for (let i = 0; i < 5; i++) fs.writeFileSync(path.join(s, `f${i}.log`), 'x');
  const R = resRoot(); const r = B.copyOutResults(s, R, nextRid(), 'class-SmokeTests', { ...lim, max_result_files: 3 }); assert.equal(r.copied.length, 3); assert.equal(r.refused.length, 2);
  let deep = s; for (let i = 0; i < 5; i++) { deep = path.join(deep, `d${i}`); fs.mkdirSync(deep); } fs.writeFileSync(path.join(deep, 'deep.log'), 'x');
  const rid = nextRid(); const r2 = B.copyOutResults(s, R, rid, 'class-SmokeTests', lim); assert.ok(r2.refused.some((x) => /too deep/.test(x.why)));
  refused(() => B.copyOutResults(s, R, rid, 'class-SmokeTests', lim), /already exists/); assert.ok(B.copyOutResults(s, R, rid, 'pg-shard-2', lim).copied.length >= 0, 'a second shard of the same reservation gets its own directory');
  const planted = nextRid(); const target = fs.mkdtempSync(path.join(WORKER_ROOT, 'victim-')); fs.symlinkSync(target, path.join(R, planted));
  refused(() => B.copyOutResults(s, R, planted, 'class-SmokeTests', lim), /not a plain directory/); assert.deepEqual(fs.readdirSync(target), [], 'nothing written through the planted symlink');
});
rt('results: a symlinked subdirectory is not followed', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); const out = fs.mkdtempSync(path.join(WORKER_ROOT, 'o-')); fs.writeFileSync(path.join(out, 'secret.log'), 'secret'); fs.symlinkSync(out, path.join(s, 'sub'));
  const r = B.copyOutResults(s, resRoot(), nextRid(), 'class-SmokeTests', lim); assert.equal(r.copied.length, 0);
});
rt('results: results_root must be root-owned and not group/other writable (M1)', () => {
  const s = fs.mkdtempSync(path.join(WORKER_ROOT, 'r-')); fs.writeFileSync(path.join(s, 'a.log'), 'x'); const R = resRoot(); fs.chmodSync(R, 0o777); refused(() => B.copyOutResults(s, R, nextRid(), 'class-SmokeTests', lim), /root-owned/);
});

// ------------------------------------------------------------- review H1: ONE namespace for cluster and test step (real unshare, fake pinned scripts, real build plan)
const { runNamespaced, runInner } = require(path.join(BOUNDARY_DIR, 'supervisor.js'));
const net = require('net');
const PYB = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x));
function fakeBase() {
  const base = path.join(ROOT_AREA, 'fakebase'); fs.rmSync(base, { recursive: true, force: true }); fs.mkdirSync(path.join(base, 'scripts/test-pg'), { recursive: true }); spawnSync('/usr/bin/chmod', ['-R', '755', base]);
  const w = (f, t) => { fs.writeFileSync(path.join(base, 'scripts/test-pg', f), t, { mode: 0o755 }); };
  w('new-test-cluster.sh', `#!/bin/sh
mkdir -p "$HASM_TEST_ROOT/secrets" && readlink /proc/self/ns/net > "$HASM_TEST_ROOT/cluster.ns"
printf "export HASM_TEST_PG_ADMIN_CONNECTION='Host=127.0.0.1;Port=5433;Password=NSSECRET'\\n" > "$HASM_TEST_ROOT/secrets/test-env.sh"
setsid ${PYB} -I -c 'import socket,os
s=socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind(("127.0.0.1",5433)); s.listen(8)
open(os.environ["HASM_TEST_ROOT"]+"/pg.pid","w").write(str(os.getpid()))
while True:
    c,_=s.accept(); c.close()' </dev/null >/dev/null 2>&1 &
i=0; while [ ! -s "$HASM_TEST_ROOT/pg.pid" ] && [ $i -lt 50 ]; do sleep 0.1; i=$((i+1)); done
`);
  w('destroy-test-cluster.sh', `#!/bin/sh\nkill $(cat "$HASM_TEST_ROOT/pg.pid") 2>/dev/null; echo destroyed > "$HASM_TEST_ROOT/destroyed.flag"\n`);
  w('run-isolated.sh', '#!/bin/sh\n'); w('run-pg-tests.sh', '#!/bin/sh\n');
  return base;
}
const PROBE_PY = `import socket, json, os, sys
def conn(p):
    s = socket.socket(); s.settimeout(2)
    try: s.connect(("127.0.0.1", p)); return True
    except OSError: return False
    finally: s.close()
json.dump({"ns": os.readlink("/proc/self/ns/net"), "uid": os.getuid(), "cluster_port": conn(5433), "host_port": conn(int(sys.argv[2])), "secret": os.environ.get("HASM_TEST_PG_ADMIN_CONNECTION"), "root_env": os.environ.get("ROOTSECRET")}, open(sys.argv[1], "w"))
`;
rt('H1: cluster creation, build/test step and destroy share ONE private namespace; the cluster outlives its creation script; the host loopback is unreachable; secrets only reach the test step', async () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const base = fakeBase(); fs.mkdirSync(path.join(WORKER_ROOT, 'wt-h1'), { recursive: true });
  const run = fs.mkdtempSync(path.join(ROOT_AREA, 'work', 'run-ns-')); fs.chmodSync(run, 0o711);
  const probeDir = path.join(ROOT_AREA, 'probes'); fs.mkdirSync(probeDir, { recursive: true, mode: 0o755 }); const probeScript = path.join(probeDir, 'probe.py'); fs.writeFileSync(probeScript, PROBE_PY, { mode: 0o644 });
  const res = path.join(run, 'results'); const home = path.join(run, 'home'); const cluster = path.join(run, 'cluster');
  assert.equal(spawnSync('/usr/bin/install', ['-d', '-m', '0700', '-o', String(UID), '-g', String(GID), res, home]).status, 0);
  const hostSrv = net.createServer((c) => c.end()); await new Promise((r) => hostSrv.listen(0, '127.0.0.1', r)); const hostPort = hostSrv.address().port;
  process.env.ROOTSECRET = 'root-env-secret';
  // the REAL plan builder supplies the create/destroy steps; only the dotnet steps are replaced by a probe
  const plan = B.buildPlan(cfg, { reservation_id: F.RID, shard: 'class-SmokeTests' }, { rsv: { worktree: path.join(WORKER_ROOT, 'wt-h1') }, workers: 1 }, { base }, run);
  const probe = { id: 'test-as-unpriv', secrets: true, ...B.unprivArgv(cfg, [PYB, probeScript, path.join(res, 'probe.json'), String(hostPort)], { env: {}, ro: [probeDir], rw: [res] }) };
  const steps = [plan.inner.find((s) => s.id === 'create-cluster'), probe, plan.inner.find((s) => s.id === 'destroy-cluster')];
  let out; try { out = runNamespaced({ runDir: run, steps }); } finally { hostSrv.close(); delete process.env.ROOTSECRET; }
  assert.equal(out.ok, true, JSON.stringify(out));
  const pr = JSON.parse(fs.readFileSync(path.join(res, 'probe.json'), 'utf8')); const clusterNs = fs.readFileSync(path.join(cluster, 'cluster.ns'), 'utf8').trim();
  assert.equal(pr.ns, clusterNs, 'the test step is in the SAME network namespace as the cluster'); assert.equal(out.ns, clusterNs); assert.ok(out.steps.every((s) => s.ns === clusterNs));
  assert.notEqual(clusterNs, fs.readlinkSync('/proc/self/ns/net'), 'and that namespace is not the host one');
  assert.equal(pr.cluster_port, true, 'the cluster listens on 127.0.0.1:5433 of the private namespace and survived the end of its creation script');
  assert.equal(pr.host_port, false, 'a listener on the HOST loopback is unreachable from the test step');
  assert.equal(pr.uid, UID); assert.equal(pr.secret, 'Host=127.0.0.1;Port=5433;Password=NSSECRET'); assert.equal(pr.root_env, null, 'no root environment variable is visible to the unprivileged step');
  assert.ok(out.steps[0].listening_after_create.includes(5433)); assert.ok(fs.existsSync(path.join(cluster, 'destroyed.flag')));
  const s0 = net.connect(5433, '127.0.0.1'); await new Promise((r) => { s0.on('error', r); s0.on('connect', () => { s0.destroy(); assert.fail('the cluster port leaked to the host namespace'); r(); }); });
});
rt('H1: a failing step skips the rest but the destroy step still runs; a supervisor outside a private namespace refuses', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const base = fakeBase(); fs.mkdirSync(path.join(WORKER_ROOT, 'wt-h1'), { recursive: true }); const run = fs.mkdtempSync(path.join(ROOT_AREA, 'work', 'run-f-')); fs.chmodSync(run, 0o711);
  const plan = B.buildPlan(cfg, { reservation_id: F.RID, shard: 'class-SmokeTests' }, { rsv: { worktree: path.join(WORKER_ROOT, 'wt-h1') }, workers: 1 }, { base }, run);
  const bad = { id: 'build-as-unpriv', ...B.unprivArgv(cfg, ['/bin/false'], {}) };
  const out = runNamespaced({ runDir: run, steps: [plan.inner[0], bad, { id: 'never', who: 'root', argv: ['/usr/bin/install', '-d', path.join(run, 'x')] }, plan.inner[3]] });
  assert.equal(out.ok, false); assert.equal(out.failed, 'build-as-unpriv'); assert.ok(!out.steps.some((s) => s.id === 'never')); assert.ok(out.steps.some((s) => s.id === 'destroy-cluster' && s.status === 0)); assert.ok(fs.existsSync(path.join(run, 'cluster', 'destroyed.flag')));
  const pf = path.join(run, 'plan2.json'); fs.writeFileSync(pf, '{"steps":[]}', { mode: 0o600 });
  refused(() => runInner(pf, fs.readlinkSync('/proc/self/ns/net'), B.runStep), /not in a private network namespace/);
});
rt('M2/restore: the unprivileged environment is scrubbed (no root variable, no credentials) and each unprivileged step runs in its own PID namespace with rlimits', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); process.env.ROOTSECRET = 'root-env-secret'; process.env.NUGET_API_KEY = 'k'; process.env.SUDO_USER = 'x';
  try {
    const st = B.unprivArgv(cfg, ['/usr/bin/env'], { env: B.TOOL_ENV('/nonexistent-home') }); const r = B.runStep(st, {}); assert.equal(r.status, 0, r.stderr);
    for (const k of ['ROOTSECRET', 'NUGET_API_KEY', 'SUDO_USER', 'HASM_SDK_ENV']) assert.ok(!new RegExp(`^${k}=`, 'm').test(r.stdout), k);
    assert.ok(/^PATH=/m.test(r.stdout) && /^DOTNET_CLI_TELEMETRY_OPTOUT=1/m.test(r.stdout));
    const p = B.runStep(B.unprivArgv(cfg, ['/bin/sh', '-c', 'echo init=$(cat /proc/1/comm); grep -E "^Max (processes|open files)" /proc/self/limits'], {}), {}); assert.equal(p.status, 0, p.stderr);
    assert.match(p.stdout, /init=timeout/, 'own PID namespace whose init is the wall-clock supervisor'); assert.match(p.stdout, /Max processes\s+4096\s+4096/); assert.match(p.stdout, /Max open files\s+8192\s+8192/);
  } finally { delete process.env.ROOTSECRET; delete process.env.NUGET_API_KEY; delete process.env.SUDO_USER; }
});
rt('M2: leftover unprivileged processes die with the step (no build server survives)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const sig = String(7000 + Math.floor(Math.random() * 1000));
  const r = B.runStep(B.unprivArgv(cfg, ['/bin/sh', '-c', `(sleep ${sig} </dev/null >/dev/null 2>&1 &); exit 0`], {}), {}); assert.equal(r.status, 0, r.stderr);
  const t0 = Date.now(); while (Date.now() - t0 < 1500) { /* allow teardown */ }
  const alive = fs.readdirSync('/proc').filter((d) => /^\d+$/.test(d)).some((d) => { try { return fs.readFileSync(`/proc/${d}/cmdline`, 'utf8').split('\0')[1] === sig && !/^Z/.test(fs.readFileSync(`/proc/${d}/stat`, 'utf8').split(') ')[1]); } catch (e) { return false; } });
  assert.equal(alive, false);
});
rt('M2: max_files / max_bytes are enforced (the run fails) and the run directory removal never follows symlinks', () => {
  const d = fs.mkdtempSync(path.join(WORKER_ROOT, 'lim-')); for (let i = 0; i < 6; i++) fs.writeFileSync(path.join(d, `f${i}`), 'x'.repeat(10));
  assert.deepEqual(B.treeStats(d, { max_files: 100, max_bytes: 1000 }), { files: 6, bytes: 60 });
  refused(() => B.treeStats(d, { max_files: 3, max_bytes: 1000 }), /LIMIT_EXCEEDED/); refused(() => B.treeStats(d, { max_files: 100, max_bytes: 30 }), /LIMIT_EXCEEDED/);
  const victim = fs.mkdtempSync(path.join(WORKER_ROOT, 'victim-')); fs.writeFileSync(path.join(victim, 'keep'), 'k'); fs.symlinkSync(victim, path.join(d, 'lnk')); B.removeTree(d);
  assert.ok(!fs.existsSync(d)); assert.equal(fs.readFileSync(path.join(victim, 'keep'), 'utf8'), 'k');
});

// ------------------------------------------------------------- review H2 / M4
test('H2: the installed config path is derived from the installed release location only', () => {
  assert.equal(B.installedConfigPath('/p/opt/hasm-sdk/releases/0123456789abcdef/scripts/ops/local-sdk/pg-boundary'), '/p/etc/hasm-sdk/pg-boundary.json');
  assert.equal(B.installedConfigPath('/opt/hasm-sdk/releases/0123456789abcdef/scripts/ops/local-sdk/pg-boundary'), '/etc/hasm-sdk/pg-boundary.json');
  assert.equal(B.installedConfigPath('/home/x/checkout/scripts/ops/local-sdk/pg-boundary'), null);
});
rt('H2: in production no caller-selected config is accepted (execute and CLI); a config that is not root-owned is refused (P3)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const cf = writeCfg(cfg);
  const r = B.execute(cf, ['--reservation-id', F.RID, '--shard', 'class-SmokeTests'], { HASM_SDK_ENV: 'production' }); assert.equal(r.exit, 17); assert.match(r.summary.refused, /CONFIG_REFUSED/);
  const r2 = B.execute(cf, ['--reservation-id', F.RID, '--shard', 'class-SmokeTests'], {}); assert.equal(r2.exit, 17); assert.match(r2.summary.refused, /CONFIG_REFUSED/);
  const cli = spawnSync(process.execPath, [path.join(BOUNDARY_DIR, 'local-sdk-pg-boundary.js'), '--config', cf, '--reservation-id', F.RID, '--shard', 'class-SmokeTests'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'production' } });
  assert.equal(cli.status, 17); assert.match(cli.stdout, /CONFIG_REFUSED/);
  const cli2 = spawnSync(process.execPath, [path.join(BOUNDARY_DIR, 'local-sdk-pg-boundary.js'), '--reservation-id', F.RID, '--shard', 'class-SmokeTests'], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'production' } });
  assert.equal(cli2.status, 17); assert.match(cli2.stdout, /not an installed release/);
  const owned = writeCfg(cfg); fs.chownSync(owned, UID, GID); refused(() => B.loadBoundaryConfig(owned, { HASM_SDK_ENV: 'test' }), /not root-owned/);
  const gw = writeCfg(cfg); fs.chmodSync(gw, 0o666); refused(() => B.loadBoundaryConfig(gw, { HASM_SDK_ENV: 'test' }), /writable/);
});
rt('H2: the unprivileged account must be the dedicated nologin account (no login shell, no home, no other group members, no shared uid)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); assert.equal(B.verifyUnprivAccount(cfg), true);
  const bad = { ...cfg, unpriv: { user: 'lsdkbad', uid: 59902, gid: 59902 } };
  try {
    sh('/usr/sbin/groupadd', '-g', '59902', 'lsdkbad'); sh('/usr/sbin/useradd', '-u', '59902', '-g', '59902', '-M', '-N', '-s', '/bin/bash', 'lsdkbad');
    refused(() => B.verifyUnprivAccount(bad), /nologin/);
    sh('/usr/sbin/usermod', '-s', '/usr/sbin/nologin', 'lsdkbad'); assert.equal(B.verifyUnprivAccount(bad), true);
    sh('/usr/sbin/usermod', '-aG', 'lsdktest', 'lsdkbad'); refused(() => B.verifyUnprivAccount(cfg), /other members/); refused(() => B.verifyUnprivAccount(bad), /supplementary/);
    sh('/usr/sbin/gpasswd', '-d', 'lsdkbad', 'lsdktest');
    refused(() => B.verifyUnprivAccount({ ...cfg, unpriv: { user: 'lsdktest', uid: 59903, gid: 59903 } }), /does not exist/);
    refused(() => B.verifyUnprivAccount({ ...cfg, unpriv: { user: 'someoneelse', uid: UID, gid: GID } }), /does not match/);
  } finally { sh('/usr/sbin/userdel', 'lsdkbad'); sh('/usr/sbin/groupdel', 'lsdkbad'); }
});
rt('H2: worker_root and results_root must sit under root-owned parents', () => {
  B.assertConfigPaths(mkCfg());
  refused(() => B.assertConfigPaths(mkCfg({ worker_root: path.join(WRITABLE, 'w') })), /not usable|writable/);
  fs.mkdirSync(path.join(WRITABLE, 'w'), { mode: 0o755 }); refused(() => B.assertConfigPaths(mkCfg({ worker_root: path.join(WRITABLE, 'w') })), /writable/);
  const R = resRoot(); fs.chmodSync(R, 0o777); refused(() => B.assertConfigPaths(mkCfg({ results_root: R })), /writable/);
  refused(() => B.assertConfigPaths(mkCfg({ work_root: WRITABLE })), /writable/);
});
rt('M4: the root wrapper reads local_workers_enabled from the root-owned broker config on every invocation (exit 19 when false)', async () => {
  freshPins(); const x = await setupBroker(); B.ensureUnprivUser(mkCfg()); const cf = writeCfg(mkCfg()); const a = ['--reservation-id', x.rsv.reservation_id, '--shard', 'class-SmokeTests'];
  setWorkers(true); assert.equal(B.execute(cf, a, { HASM_SDK_ENV: 'test' }).exit, 0);
  setWorkers(false);
  try {
    const r = B.execute(cf, a, { HASM_SDK_ENV: 'test' }); assert.equal(r.exit, 19, JSON.stringify(r.summary)); assert.match(r.summary.refused, /WORKERS_DISABLED/);
    fs.writeFileSync(path.join(ROOT_AREA, 'broker.json'), '{}'); assert.equal(B.execute(cf, a, { HASM_SDK_ENV: 'test' }).exit, 19);
    fs.writeFileSync(path.join(ROOT_AREA, 'broker.json'), JSON.stringify({ policy: { local_workers_enabled: 'true' } })); assert.equal(B.execute(cf, a, { HASM_SDK_ENV: 'test' }).exit, 19, 'only boolean true counts');
    const cfgBad = writeCfg(mkCfg({ broker_config: path.join(WRITABLE, 'b.json') })); fs.writeFileSync(path.join(WRITABLE, 'b.json'), JSON.stringify({ policy: { local_workers_enabled: true } })); assert.equal(B.execute(cfgBad, a, { HASM_SDK_ENV: 'test' }).exit, 17, 'a broker config in a writable place is refused');
  } finally { setWorkers(true); }
});

// ------------------------------------------------------------- owner self-check of the boundary (trivial dotnet --version as the unprivileged uid inside the namespace)
rt('selfcheck: dotnet --version runs as the dedicated uid inside the private namespace with no_new_privs and no capabilities; refuses outside an installed release', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const cf = writeCfg(cfg); const SC = path.join(BOUNDARY_DIR, 'selfcheck.js');
  const r = spawnSync(process.execPath, [SC, cf], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' } }); const j = JSON.parse(r.stdout.trim().split('\n').pop());
  const dotnet = fs.existsSync('/usr/bin/dotnet'); if (!dotnet) assert.equal(j.checks.find((c) => c.id === 'dotnet_version').ok, false, 'a missing dotnet is reported, not hidden');
  else { assert.equal(j.ok, true, JSON.stringify(j)); assert.equal(r.status, 0); }
  for (const id of ['runs_as_unprivileged_uid', 'no_new_privs_and_no_capabilities', 'private_network_namespace', 'own_pid_namespace', 'namespace_supervisor_ran']) assert.ok(j.checks.find((c) => c.id === id && c.ok), id);
  assert.deepEqual(fs.readdirSync(path.join(ROOT_AREA, 'work')).filter((n) => n.startsWith('selfcheck-')), [], 'the run directory is removed');
  const r2 = spawnSync(process.execPath, [SC], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'production' } }); assert.equal(r2.status, 1); assert.match(r2.stdout, /not an installed release/);
});

// ------------------------------------------------------------- reviews NEW-H2 / NEW2-M2: MINIMAL ROOT (allow-list), seccomp, allow-list self-check with negative controls
const SB = require(path.join(BOUNDARY_DIR, 'sandbox.js'));
const stepRun = (cfg, script, o = {}) => { const st = B.unprivArgv(cfg, ['/bin/sh', '-c', script], o); fs.mkdirSync(st.newroot, { recursive: true }); return runU(st); };
// run a VARIANT of the isolation script (negative controls): same argv, the script text replaced
const variantRun = (cfg, replacer, o = {}) => { const st = B.unprivArgv(cfg, ['/bin/true'], o); fs.mkdirSync(st.newroot, { recursive: true }); const argv = st.argv.map((x) => (x === SB.ISOLATE_SH ? replacer(x) : x)); return spawnSync(argv[0], argv.slice(1), { encoding: 'utf8', env: st.env }); };
function withHostFakes(fn) {   // fake WSL layout on this VM: /run/WSL socket, /mnt/c (also a RELOCATED automount root /srv/c), created only if absent, removed afterwards
  const made = []; const mk = (d, f, body) => { if (!fs.existsSync(d)) { fs.mkdirSync(d, { recursive: true, mode: 0o755 }); made.push(d); } fs.writeFileSync(path.join(d, f), body); made.push(path.join(d, f)); };
  try { mk('/run/WSL', '1_interop', 'sock'); mk('/mnt/c', 'secret.txt', 'owner file'); mk('/srv/c', 'Users.txt', 'relocated drive'); return fn(); }
  finally { for (const m of made.reverse()) fs.rmSync(m, { recursive: true, force: true }); for (const d of ['/mnt/c', '/srv/c']) try { fs.rmdirSync(d); } catch (e) { /* not ours */ } try { fs.rmdirSync('/run/WSL'); } catch (e) { /* ignore */ } }
}
rt('NEW2-M2: inside the minimal root NOTHING of the host exists: no /mnt /run /init /sys /home /var, no relocated drive, only the allow-listed mounts and /dev nodes', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  withHostFakes(() => {
    const r = stepRun(cfg, 'echo MOUNTS; awk \'{print $5}\' /proc/self/mountinfo | sort | tr "\\n" " "; echo; echo TOP; ls -A /; echo DEV; ls -A /dev; echo PROBES; for p in /mnt /mnt/c /srv /srv/c /run /run/WSL /init /sys /home /root /var /boot /opt /usr/lib/wsl; do [ -e $p ] && echo "EXISTS $p"; done; echo END');
    assert.equal(r.status, 0, r.stderr + r.stdout); const out = r.stdout;
    assert.ok(!/EXISTS/.test(out), out); assert.ok(!/secret\.txt|Users\.txt|1_interop/.test(out));
    const dev = out.split('DEV\n')[1].split('PROBES')[0].trim().split('\n').sort(); assert.deepEqual(dev, ['fd', 'full', 'null', 'random', 'stderr', 'stdin', 'stdout', 'tty', 'urandom', 'zero'].sort());
    const mounts = out.split('MOUNTS\n')[1].split('\n')[0].trim().split(/\s+/).sort(); for (const m of mounts) assert.ok(['/', '/usr', '/etc/ssl/certs', '/etc/alternatives', '/dev', '/dev/null', '/dev/zero', '/dev/full', '/dev/random', '/dev/urandom', '/dev/tty', '/proc', '/tmp'].includes(m), `unexpected mount ${m}`);
    assert.ok(fs.existsSync('/mnt/c/secret.txt') && fs.existsSync('/srv/c/Users.txt'), 'the host view is untouched');
  });
});
rt('NEW2-M2: seccomp as the unprivileged uid: socket(AF_VSOCK) = EPERM (control without the filter succeeds), unusual families, ptrace, mount, unshare refused, normal sockets work', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const probe = `python3 -I -c 'import socket,errno,ctypes\nl=ctypes.CDLL(None,use_errno=True)\ndef t(f):\n try: f(); return "ok"\n except OSError as e: return errno.errorcode[e.errno]\nprint(t(lambda: socket.socket(40,1,0)), t(lambda: socket.socket(17,3,0)), t(lambda: socket.socket(1,1,0)), t(lambda: socket.socket(2,1,0)), l.ptrace(0,0,0,0), l.unshare(0x20000), l.mount(b"x",b"/tmp",b"tmpfs",0,None))'`;
  const r = stepRun(cfg, probe); assert.equal(r.status, 0, r.stderr); const [vs, pk, un, inet, pt, us, mo] = r.stdout.trim().split(/\s+/); assert.equal(vs, 'EPERM'); assert.equal(pk, 'EPERM'); assert.equal(un, 'ok'); assert.equal(inet, 'ok'); assert.equal(pt, '-1'); assert.equal(us, '-1'); assert.equal(mo, '-1');
  const noFilter = spawnSync('/usr/bin/setpriv', [`--reuid=${UID}`, `--regid=${GID}`, '--clear-groups', '--', '/bin/sh', '-c', probe], { encoding: 'utf8', env: { PATH: '/usr/local/bin:/usr/bin:/bin' } }); assert.notEqual(noFilter.stdout.trim().split(/\s+/)[0], 'EPERM', 'negative control: without the filter AF_VSOCK is not refused with EPERM');
});
rt('NEW2-M2 negative controls: the allow-list self-check REFUSES (exit 97) a fake extra mount, a relocated drive mount, a binfmt_misc mount, a /dev node, a stray path, a WSL variable, a Windows executable or a working AF_VSOCK', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  assert.equal(variantRun(cfg, (x) => x).status, 0, 'the unmodified script passes');
  const ins = (extra) => (x) => x.replace('printf \'%s\' "$SECCOMP"', `${extra}\nprintf '%s' "$SECCOMP"`);
  withHostFakes(() => {
    const cases = {
      'an extra mount hidden inside /tmp (only the mountinfo allow-list can see it)': ins('mkdir -p "$NR/tmp/x"; mount -t tmpfs tmpfs "$NR/tmp/x"'),
      'extra mount at /mnt/c': ins('mkdir -p "$NR/mnt/c"; mount -t tmpfs tmpfs "$NR/mnt/c"'),
      'relocated drive (bind of /srv/c) at a new path': ins('mkdir -p "$NR/srv/c"; mount --bind /srv/c "$NR/srv/c"'),
      'binfmt_misc mount': ins('mkdir -p "$NR/proc/sys/fs/binfmt_misc" 2>/dev/null; mkdir -p "$NR/bm"; mount -t binfmt_misc binfmt_misc "$NR/bm"'),
      'a /dev node beyond the allow-list': ins(': > "$NR/dev/dxg"; mount --bind /dev/null "$NR/dev/dxg"'),
      'a stray directory': ins('mkdir -p "$NR/mnt/wsl"'),
      'a WSL environment variable': (x) => x.replace('export PATH=/usr/local/bin:/usr/bin:/bin', 'export PATH=/usr/local/bin:/usr/bin:/bin; export WSL_INTEROP=/run/WSL/1_interop'),
      'a Windows executable on PATH': (x) => x.replace('export PATH=/usr/local/bin:/usr/bin:/bin', 'mkdir -p "/tmp/winbin"; : > /tmp/winbin/cmd.exe; chmod 755 /tmp/winbin/cmd.exe; export PATH=/tmp/winbin:/usr/local/bin:/usr/bin:/bin'),
      'AF_VSOCK not filtered (seccomp helper replaced by a plain exec)': (x) => x.split('python3 -I /.seccomp.py -- ').join(''),
    };
    for (const [name, fn] of Object.entries(cases)) { const r = variantRun(cfg, fn); assert.equal(r.status, 97, `${name}: expected the self-check to refuse (exit 97), got ${r.status}: ${r.stderr.slice(-200)}`); }
  });
});
// ------------------------------------------------------------- round 3 review: R3-M1 (io_uring, clone(CLONE_NEW*), clone3, x32), R3-M2 (/usr/lib/wsl), R3-L1 (inherited fds), R3-L2, R3-L5
// run a VARIANT in which one ARGUMENT (e.g. the seccomp helper text) is replaced
const argvVariant = (cfg, replacerFor, o = {}, spawnOpts = {}) => { const st = B.unprivArgv(cfg, ['/bin/true'], o); fs.mkdirSync(st.newroot, { recursive: true }); const argv = st.argv.map((x) => replacerFor(x)); return spawnSync(argv[0], argv.slice(1), { encoding: 'utf8', env: st.env, ...spawnOpts }); };
rt('R3-M1: as the unprivileged uid inside the real sandbox io_uring, clone(CLONE_NEWUSER), clone3, x32 numbers, AF_VSOCK, setns/unshare/pidfd/kcmp/bpf/... are all refused (probe.py); the same probe WITHOUT the filter finds them open', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const r = stepRun(cfg, 'python3 -I /.probe.py'); assert.equal(r.status, 0, r.stderr + r.stdout);
  const j = JSON.parse(r.stdout.trim()); for (const k of ['socket_af_vsock', 'io_uring_setup', 'io_uring_enter', 'io_uring_register', 'clone_newuser', 'setns', 'unshare', 'pidfd_open', 'kcmp', 'bpf', 'process_vm_readv']) assert.equal(j[k], 'EPERM', k);
  assert.equal(j.clone3, 'ENOSYS'); assert.deepEqual(j.inherited_fds_above_2, []); if (process.arch === 'x64') assert.equal(j.x32_socket, 'EPERM');
  const nof = spawnSync('/usr/bin/setpriv', [`--reuid=${UID}`, `--regid=${GID}`, '--clear-groups', '--no-new-privs', '--', 'python3', '-I', '-c', SB.PROBE_PY], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin' } });
  assert.notEqual(nof.status, 0, 'negative control: without the filter the probe FAILS'); const bad = JSON.parse(nof.stdout.trim()); assert.notEqual(bad.io_uring_setup, 'EPERM'); assert.notEqual(bad.clone3, 'ENOSYS'); assert.equal(bad.clone_newuser === 'EPERM' || bad.pidfd_open === 'EPERM', bad.clone_newuser === 'EPERM' && bad.pidfd_open === 'EPERM', 'unfiltered pidfd_open is not refused');
});
rt('R3-M1 negative controls: a filter LACKING one rule (io_uring, clone(CLONE_NEW*), clone3 ENOSYS, x32 guard, AF_VSOCK, arch check) makes the allow-list self-check refuse the step (exit 97)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  assert.equal(variantRun(cfg, (x) => x).status, 0);
  const cut = (from, to = '') => { assert.ok(SB.SECCOMP_PY.includes(from), `anchor ${from}`); return (x) => (x === SB.SECCOMP_PY ? x.replace(from, to) : x); };
  const cases = {
    'io_uring allowed': cut('io_uring_setup=425, io_uring_enter=426, io_uring_register=427, '),
    'clone(CLONE_NEW*) allowed': cut('prog += [ins(0x15, 0, len(clone_blk), NR_CLONE)] + clone_blk'),
    'clone3 allowed': cut('prog += [ins(0x15, 0, 1, NR_CLONE3), ins(0x06, 0, 0, RET_ENOSYS)]'),
    'x32 guard missing': cut('prog += [ins(0x35, 0, 1, 0x40000000), ins(0x06, 0, 0, RET_ERRNO)]'),
    'AF_VSOCK allowed (socket rule missing)': cut('prog += family_block(NR_SOCKET)'),
    'AF_VSOCK allowed through socketpair (rule missing)': cut('prog += family_block(NR_SOCKETPAIR)'),
    'open_tree_attr/listmount/statmount/lsm_* allowed': cut('open_tree_attr=467, listmount=458, statmount=457, lsm_get_self_attr=459, lsm_set_self_attr=460, lsm_list_modules=461, '),
    'setns/pidfd allowed': cut('setns=308,', 'setns=9999,'),
  };
  for (const [name, fn] of Object.entries(cases)) { if (name.startsWith('x32') && process.arch !== 'x64') continue; const r = argvVariant(cfg, fn); assert.equal(r.status, 97, `${name}: expected exit 97, got ${r.status}: ${r.stderr.slice(-200)}`); }
});
rt('R3-M2: a plain /usr/lib/wsl directory (as on every WSL2 distribution) does NOT refuse the steps; a host mount beneath it is invisible (non-recursive /usr bind); a recursive bind that exposes a mount => exit 97', (t) => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  if (fs.existsSync('/usr/lib/wsl')) return t.skip('NOT VERIFIED: a real /usr/lib/wsl exists on this host (never touched); this is Linux-only evidence from a plain Linux layout');      // never touch a real WSL layout
  const mounted = []; let ok = false;
  try {
    fs.mkdirSync('/usr/lib/wsl/lib', { recursive: true }); fs.mkdirSync('/usr/lib/wsl/drivers', { recursive: true });
    const plain = stepRun(cfg, 'ls -A /usr/lib/wsl/drivers | wc -l; [ -d /usr/lib/wsl/lib ] && echo DIR'); assert.equal(plain.status, 0, plain.stderr); assert.match(plain.stdout, /^0\nDIR/);
    assert.equal(sh('/usr/bin/mount', '-t', 'tmpfs', 'tmpfs', '/usr/lib/wsl/drivers').status, 0); mounted.push('/usr/lib/wsl/drivers'); fs.writeFileSync('/usr/lib/wsl/drivers/gpu.sys', 'host');
    const hidden = stepRun(cfg, 'ls -A /usr/lib/wsl/drivers | wc -l'); assert.equal(hidden.status, 0, hidden.stderr); assert.equal(hidden.stdout.trim(), '0', 'the host mount beneath /usr is not visible');
    const rec = variantRun(cfg, (x) => x.replace('mount --bind "$1" "$NR$1"; mount -o remount,bind,ro', 'mount --rbind "$1" "$NR$1"; mount -o remount,bind,ro')); assert.equal(rec.status, 97, `a visible mount below /usr must be refused: ${rec.stderr.slice(-200)}`);
    ok = true;
  } finally { for (const m of mounted.reverse()) sh('/usr/bin/umount', '-l', m); fs.rmSync('/usr/lib/wsl', { recursive: true, force: true }); }
  assert.ok(ok);
});
rt('R3-M2: the check refuses non-empty WSL mountpoint directories (content) but not their existence', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  assert.ok(SB.ISOLATION_CHECK.includes('/usr/lib/wsl/lib /usr/lib/wsl/drivers') && !/for p in [^;]*\/usr\/lib\/wsl[^;]*; do if \[ -e/.test(SB.ISOLATION_CHECK), 'existence of /usr/lib/wsl is not a refusal');
  const r = argvVariant(cfg, (x) => (x === SB.ISOLATION_CHECK ? `mkdir -p /tmp/w; ${x.replace(/\/usr\/lib\/wsl\/lib \/usr\/lib\/wsl\/drivers/, '/tmp/w')}` : x));   // the same rule on a directory the test controls, filled
  assert.equal(r.status, 0, 'empty directory is fine');
  const r2 = argvVariant(cfg, (x) => (x === SB.ISOLATION_CHECK ? `mkdir -p /tmp/w; : > /tmp/w/f; ${x.replace(/\/usr\/lib\/wsl\/lib \/usr\/lib\/wsl\/drivers/, '/tmp/w')}` : x)); assert.equal(r2.status, 97, 'a non-empty WSL mountpoint directory is refused');
});
rt('R3-L1: a directory descriptor inherited from the caller is CLOSED before the sandbox starts (the PoC read the host / through /proc/self/fd/N); without the closer the self-check refuses (exit 97)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const dirFd = fs.openSync('/', fs.constants.O_RDONLY | fs.constants.O_DIRECTORY);
  try {
    const st = B.unprivArgv(cfg, ['/bin/sh', '-c', 'ls /proc/self/fd/ | tr "\\n" " "; ls /proc/self/fd/3/ 2>&1 | head -1; cat /proc/self/fd/3/etc/hostname 2>&1 | head -1'], {}); fs.mkdirSync(st.newroot, { recursive: true });
    const r = spawnSync(st.argv[0], st.argv.slice(1), { encoding: 'utf8', env: st.env, stdio: ['ignore', 'pipe', 'pipe', dirFd] });
    assert.equal(r.status, 0, r.stderr); assert.ok(!/\b3\b.*->/.test(r.stdout) && /No such file|cannot access/.test(r.stdout), r.stdout); assert.ok(!/\bbin\b|\bboot\b|\bvar\b/.test(r.stdout.split('\n').slice(1).join(' ')), 'the host root is not listable');
    const ctl = spawnSync('/bin/sh', ['-c', 'ls /proc/self/fd/3/ | head -3'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe', dirFd] }); assert.match(ctl.stdout, /bin|boot|etc/, 'control: without the closer the descriptor lists the host root');
    const noClose = B.unprivArgv(cfg, ['/bin/true'], {}).argv; const i = noClose.indexOf('-c'); const stripped = [...noClose.slice(0, noClose.indexOf('--') + 1), ...noClose.slice(noClose.indexOf('--') + 1 + 4)];
    assert.equal(stripped[stripped.indexOf('--') + 1], '/bin/sh'); assert.ok(i > 0);
    const v = spawnSync(stripped[0], stripped.slice(1), { encoding: 'utf8', env: st.env, stdio: ['ignore', 'pipe', 'pipe', dirFd] }); assert.equal(v.status, 97, `the self-check must notice an inherited descriptor: ${v.stderr.slice(-200)}`);
  } finally { fs.closeSync(dirFd); }
});
rt('R3-L2: the sandbox root is READ-ONLY (EROFS) and a stray path outside every fixed list (e.g. /srv/x) is refused by the allow-list walk', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const r = stepRun(cfg, 'touch /x 2>&1; echo rc=$?; touch /etc/x 2>&1; touch /usr/x 2>&1'); assert.match(r.stdout, /'\/x': Read-only file system/, `the root itself is read-only: ${r.stdout}`); assert.match(r.stdout, /'\/etc\/x': Read-only file system/, r.stdout);
  assert.equal(variantRun(cfg, (x) => x.replace('printf \'%s\' "$SECCOMP"', 'mkdir -p "$NR/srv/x"\nprintf \'%s\' "$SECCOMP"')).status, 97, 'a stray path that is NOT in the fixed path list');
  assert.equal(variantRun(cfg, (x) => x.replace('umount -l /.old\nmount -o remount,rw /; rmdir /.old; mount -o remount,ro /', 'umount -l /.old\nmount -o remount,rw /; rmdir /.old')).status, 0, 'control: the variant itself runs');
});
rt('R3-L5: exit 137 is a TIMEOUT only when the wall clock fired; a step that kills itself with SIGKILL is reported as killed (137), a sleeping step as STEP_TIMEOUT (124)', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg);
  const k = B.runStep(B.unprivArgv(cfg, ['/bin/sh', '-c', 'kill -9 $$'], { timeout_s: 30 }), {}); assert.equal(k.status, 137); assert.match(k.stderr, /STEP_KILLED/); assert.ok(!/STEP_TIMEOUT/.test(k.stderr));
  const t = B.runStep(B.unprivArgv(cfg, ['/bin/sh', '-c', 'sleep 60'], { timeout_s: 2 }), {}); assert.equal(t.status, 124); assert.match(t.stderr, /STEP_TIMEOUT/);
});
rt('R3-L5: the drain has an overall time limit per pass (requests beyond it stay queued, never dropped)', () => {
  const D = require(path.join(BOUNDARY_DIR, 'drain.js')); const dir = fs.mkdtempSync(path.join(ROOT_AREA, 'dr-')); fs.chmodSync(dir, 0o755); const q = path.join(dir, 'pg-queue'); fs.mkdirSync(q, { mode: 0o755 }); fs.mkdirSync(path.join(dir, 'st'), { mode: 0o755 });
  const cfgFile = writeCfg({ test_mode: true, ...mkCfg({ broker_state_dir: dir, status_root: path.join(dir, 'st'), limits: { ...B.DEFAULT_LIMITS, drain_timeout_s: 10 } }) });
  for (const n of ['RSV-20260101T000000Z-aaaa__a', 'RSV-20260101T000000Z-bbbb__b']) fs.writeFileSync(path.join(q, `${n}.req`), '');
  let t = 0; const calls = [];
  const out = D.drainOnce(cfgFile, { HASM_SDK_ENV: 'test' }, () => { calls.push(1); t += 11000; return { exit: 0, summary: {} }; }, () => t);
  assert.equal(calls.length, 1, 'only the first request was started'); assert.ok(out.some((x) => x.deferred), JSON.stringify(out)); assert.equal(fs.readdirSync(q).length, 1, 'the deferred request stays queued');
});
rt('R3-L4: the teardown kills leftover processes of the reserved test uids by pid + start time (also those in their own session/namespace) and the residue scan sees none afterwards', () => {
  const { spawn } = require('child_process'); const C = require('./cleanup');
  const p = spawn('/usr/bin/setpriv', ['--reuid=59998', '--regid=59998', '--clear-groups', '--', '/bin/sh', '-c', 'setsid sleep 300 & sleep 300'], { stdio: 'ignore', detached: true }); p.unref();
  const until = Date.now() + 3000; while (Date.now() < until && C.testProcesses(0).length < 2) spawnSync('/bin/sleep', ['0.1']);
  const seen = C.testProcesses(0); assert.ok(seen.length >= 2, `leftover processes visible: ${seen.length}`);
  assert.equal(C.killTestProcesses(Number.MAX_SAFE_INTEGER).length, 0, 'processes older than `since` are never touched');
  const since = Math.min(...seen.map((i) => i.start)); assert.ok(C.killTestProcesses(since).length >= 2); const u2 = Date.now() + 3000; while (Date.now() < u2 && C.testProcesses(since).length) spawnSync('/bin/sleep', ['0.1']);
  assert.deepEqual(C.testProcesses(since).map((i) => i.pid), [], 'nothing of uids 59900-59999 remains');
});
rt('R3-L4: fixtures left by a SIGKILLed run (test-named account in the reserved range, hasm-ls*-* directory) are detected and scrubbed; names outside the fixture patterns are never touched', (t) => {
  const C = require('./cleanup'); if (getent('passwd', '59990').status === 0 || getent('passwd', 'lsdkscrub').status === 0) return t.skip('NOT VERIFIED: the scrub fixture account already exists on this host');
  const keep = fs.mkdtempSync('/var/lib/hasm-keepme-'); const fx = fs.mkdtempSync('/var/lib/hasm-lsdr-');
  try {
    assert.equal(sh('/usr/sbin/useradd', '-M', '-N', '-u', '59990', '-s', '/usr/sbin/nologin', 'lsdkscrub').status, 0);
    const before = C.fixtureResidue(); assert.ok(before.accounts.includes('lsdkscrub') && before.dirs.includes(fx) && !before.dirs.includes(keep));
    C.scrubFixtures({ accounts: ['lsdkscrub'], dirs: [fx] }); const after = C.fixtureResidue(); assert.ok(!after.accounts.includes('lsdkscrub') && !after.dirs.includes(fx)); assert.ok(fs.existsSync(keep), 'a non-fixture name is never removed');
    assert.notEqual(getent('passwd', 'lsdkscrub').status, 0);
  } finally { fs.rmSync(keep, { recursive: true, force: true }); fs.rmSync(fx, { recursive: true, force: true }); sh('/usr/sbin/userdel', 'lsdkscrub'); sh('/usr/sbin/groupdel', 'lsdkscrub'); }
});
rt('NEW2-M2: /tmp is a private size-limited tmpfs, /proc is the namespace proc, restore has an EMPTY network namespace (host loopback unreachable) and the control reaches it', async () => {
  const cfg = mkCfg({ limits: { ...B.DEFAULT_LIMITS, tmp_mb: 8 } }); B.ensureUnprivUser(cfg);
  const marker = path.join('/tmp', `lsprivate-${process.pid}`); const r0 = stepRun(cfg, `echo x > ${marker}; df -k /tmp | tail -1`); assert.equal(r0.status, 0, r0.stderr); assert.ok(!fs.existsSync(marker), 'the write went to the private /tmp'); assert.match(r0.stdout, /\b[0-9]{4}\b/);
  const big = stepRun(cfg, 'dd if=/dev/zero of=/tmp/big bs=1M count=64 2>&1 | grep -c "No space"'); assert.ok(Number(big.stdout.trim()) >= 1, 'the private /tmp is size limited');
  const srv = net.createServer((c) => c.end()); await new Promise((r) => srv.listen(0, '127.0.0.1', r)); const port = srv.address().port;
  const probe = `import socket\ns=socket.socket();s.settimeout(2)\ntry:\n s.connect(("127.0.0.1",${port}));print("REACHED")\nexcept OSError as e:\n print("UNREACHABLE")`;
  const run = (net2) => { const st = B.unprivArgv(cfg, ['python3', '-c', probe], { net: net2 }); fs.mkdirSync(st.newroot, { recursive: true }); return spawnSync(st.argv[0], st.argv.slice(1), { encoding: 'utf8', env: st.env, cwd: '/' }); };
  const ctl = run(undefined); const restore = run('private'); srv.close();
  assert.match(ctl.stdout, /REACHED/, 'control: without the private network namespace the host loopback IS reachable'); assert.match(restore.stdout, /UNREACHABLE/, 'the restore phase cannot reach 127.0.0.1');
});
test('NEW2-M2/M2: plan facts (restore: private netns + cache source + no proxy; copy in ONE step; every unprivileged step is sandboxed with explicit binds and a timeout); the scripts are constants', () => {
  const cfg = mkCfg(); const auth = { rsv: { worktree: path.join(WORKER_ROOT, 'wt'), base_sha: 'a'.repeat(40) }, workers: 1 };
  fs.mkdirSync(path.join(WORKER_ROOT, 'wt'), { recursive: true }); const plan = B.buildPlan(cfg, { reservation_id: F.RID, shard: 'class-SmokeTests' }, auth, { base: '/var/lib/x/base' }, '/var/lib/x/run');
  const rs = plan.outer.find((x) => x.id === 'restore-as-unpriv'); assert.ok(rs.argv.includes('--net')); assert.ok(rs.argv.includes('--source') && rs.argv.includes(path.join(cfg.pin_root, `${'a'.repeat(40)}.nuget`)));
  assert.ok(!JSON.stringify(rs.env).match(/PROXY|TOKEN|KEY|SECRET/i)); assert.ok(!plan.outer.some((x) => x.pipe_to)); assert.ok(plan.outer.find((x) => x.id === 'copy-tree-as-unpriv').argv.includes('/bin/bash')); assert.ok(plan.outer.find((x) => x.id === 'copy-tree-as-unpriv').argv.includes('--net'), 'R4-L3: the copy-tree step runs in its own empty network namespace');
  for (const st of [...plan.outer, ...plan.inner].filter((x) => x.who === 'unpriv')) { assert.ok(st.argv.includes('--mount') && st.argv.includes('--pid') && st.argv.includes(SB.ISOLATE_SH) && st.argv.includes(SB.SECCOMP_PY), st.id); assert.ok(st.timeout_ms >= 1000, 'wall-clock timeout'); assert.ok(!st.argv.some((x) => /^--net$/.test(x)) || st.id === 'restore-as-unpriv' || st.id === 'copy-tree-as-unpriv'); }
  for (const must of ['pivot_root', 'umount -l /.old', 'mount --make-rprivate /', 'mount -t tmpfs', 'ISOLATION_SELFCHECK_FAILED', '--no-new-privs', 'prlimit', 'seccomp.py', 'bind_ro "$d"']) assert.ok(SB.ISOLATE_SH.includes(must), must);
  for (const must of ['/proc/self/mountinfo', '9p', 'drvfs', 'virtiofs', 'binfmt_misc', 'AF_VSOCK', 'WSL', 'cmd.exe', '/dev/']) assert.ok(SB.ISOLATION_CHECK.includes(must), must);
  const pcfg = { ...cfg, prefetch_unpriv: { user: 'lsdkpf', uid: 59904, gid: 59904 } }; const pf = B.prefetchPlan(pcfg, 'a'.repeat(40), '/var/lib/x/pf', '/c'); assert.ok(!pf.steps[0].argv.includes('--net'), 'prefetch is the ONLY step with network'); assert.ok(pf.steps[0].argv.includes('59904'), 'a DISTINCT uid'); assert.ok(!pf.steps[0].argv.includes(String(UID)));
});

// ------------------------------------------------------------- review NEW2-M1: prefetch by a DISTINCT uid, root-owned read-only base, pinned package manifest; NEW2-L1 wall-clock timeout
const PF = { user: 'lsdkpf', uid: 59904, gid: 59904 };
const PF_BUSY = SAFE_ROOT && (getent('passwd', 'lsdkpf').status === 0 || getent('passwd', String(PF.uid)).status === 0 || getent('group', 'lsdkpf').status === 0);
let pfMade = false;
if (SAFE_ROOT && !PF_BUSY) { pfMade = sh('/usr/sbin/groupadd', '-g', String(PF.gid), PF.user).status === 0 && sh('/usr/sbin/useradd', '-u', String(PF.uid), '-g', String(PF.gid), '-M', '-N', '-s', '/usr/sbin/nologin', PF.user).status === 0; }
test.after(() => { if (pfMade) { sh('/usr/sbin/userdel', PF.user); sh('/usr/sbin/groupdel', PF.user); } });
const rtp = pfMade ? test : (name) => test(name, { skip: 'NOT VERIFIED: the prefetch test account is held by an account this run did not create (or not root)' });
function mkCache(sha, files = { 'a/1.0/a.1.0.nupkg': 'PKG-A', 'b/2.0/b.2.0.nupkg': 'PKG-B' }) {
  const pins = path.join(ROOT_AREA, 'pins'); fs.mkdirSync(pins, { recursive: true, mode: 0o755 }); const c = path.join(pins, `${sha}.nuget`); fs.rmSync(c, { recursive: true, force: true });
  for (const [f, t] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(c, f)), { recursive: true, mode: 0o755 }); fs.writeFileSync(path.join(c, f), t, { mode: 0o644 }); }
  spawnSync('/usr/bin/chmod', ['-R', 'go-w', c]); const m = B.hashTree(c); fs.writeFileSync(path.join(pins, `${sha}.nuget.manifest.json`), JSON.stringify({ schema: 'hasm-local-sdk-cache-manifest/1', base_sha: sha, files: m }), { mode: 0o644 }); return c;
}
rt('NEW2-M1: the cache is verified against its root-owned manifest before every restore: unknown, changed, missing, linked or foreign-owned files refuse; the worker uid can never write it', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const sha = 'c'.repeat(40); const c = mkCache(sha);
  assert.equal(B.verifyCache(cfg, sha).files, 2);
  fs.appendFileSync(path.join(c, 'a/1.0/a.1.0.nupkg'), 'POISON'); refused(() => B.verifyCache(cfg, sha), /CACHE_CHANGED/); fs.writeFileSync(path.join(c, 'a/1.0/a.1.0.nupkg'), 'PKG-A'); assert.equal(B.verifyCache(cfg, sha).files, 2);
  fs.writeFileSync(path.join(c, 'evil.nupkg'), 'x'); refused(() => B.verifyCache(cfg, sha), /CACHE_UNKNOWN_FILE/); fs.rmSync(path.join(c, 'evil.nupkg'));
  fs.rmSync(path.join(c, 'b/2.0/b.2.0.nupkg')); refused(() => B.verifyCache(cfg, sha), /CACHE_MISSING_FILE/); fs.writeFileSync(path.join(c, 'b/2.0/b.2.0.nupkg'), 'PKG-B');
  fs.symlinkSync('/etc/passwd', path.join(c, 'link.nupkg')); refused(() => B.verifyCache(cfg, sha), /CACHE_REFUSED/); fs.rmSync(path.join(c, 'link.nupkg'));
  fs.chownSync(path.join(c, 'a/1.0/a.1.0.nupkg'), UID, GID); refused(() => B.verifyCache(cfg, sha), /not root-owned/); fs.chownSync(path.join(c, 'a/1.0/a.1.0.nupkg'), 0, 0);
  const mf = path.join(ROOT_AREA, 'pins', `${sha}.nuget.manifest.json`); const orig = fs.readFileSync(mf); fs.writeFileSync(mf, '{"schema":"x"}'); refused(() => B.verifyCache(cfg, sha), /CACHE_MANIFEST_INVALID/); fs.writeFileSync(mf, orig);
  // the worker uid cannot write the cache: neither on the host view nor inside its sandbox (read-only bind)
  const host = spawnSync('/usr/bin/setpriv', [`--reuid=${UID}`, `--regid=${GID}`, '--clear-groups', '--', '/bin/sh', '-c', `echo poison > ${c}/a/1.0/new.nupkg`], { encoding: 'utf8' }); assert.notEqual(host.status, 0);
  const inbox = stepRun(cfg, `echo poison > ${c}/a/1.0/new.nupkg; echo poison >> ${c}/a/1.0/a.1.0.nupkg`, { ro: [c] }); assert.ok(!fs.existsSync(path.join(c, 'a/1.0/new.nupkg'))); assert.equal(fs.readFileSync(path.join(c, 'a/1.0/a.1.0.nupkg'), 'utf8'), 'PKG-A');
  assert.equal(B.verifyCache(cfg, sha).files, 2);
});
rtp('NEW2-M1: the prefetch layout: the base copy is ROOT-OWNED read-only, the output directory belongs to a DISTINCT uid and is unreachable for the worker uid (Directory.Build.targets probe), the account is distinct', () => {
  const cfg = { ...mkCfg(), prefetch_unpriv: PF }; B.ensureUnprivUser(cfg); const repo = path.join(ROOT_AREA, 'repo-pf'); fs.mkdirSync(path.join(repo, 'src/backend'), { recursive: true }); fs.mkdirSync(path.join(repo, 'tests'), { recursive: true });
  fs.writeFileSync(path.join(repo, 'src/backend/Hasm.slnx'), '<Solution/>'); fs.writeFileSync(path.join(repo, 'tests/x.txt'), 'x'); const g = (...a) => spawnSync('/usr/bin/git', ['-C', repo, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { encoding: 'utf8' }); g('init', '-q'); g('add', '-A'); g('commit', '-q', '-m', 'b'); const sha = g('rev-parse', 'HEAD').stdout.trim();
  const tmp = fs.mkdtempSync(path.join(ROOT_AREA, 'work', 'prefetch-')); fs.chmodSync(tmp, 0o711); const plan = B.preparePrefetchTree(cfg, repo, sha, tmp, path.join(ROOT_AREA, 'pins', `${sha}.nuget`));
  assert.equal(fs.statSync(path.join(plan.ro, 'src/backend/Hasm.slnx')).uid, 0); assert.equal(fs.statSync(plan.out).uid, PF.uid); assert.equal(fs.statSync(plan.out).mode & 0o777, 0o700); assert.notEqual(PF.uid, UID);
  const asWorker = (cmd) => spawnSync('/usr/bin/setpriv', [`--reuid=${UID}`, `--regid=${GID}`, '--clear-groups', '--', '/bin/sh', '-c', cmd], { encoding: 'utf8' });
  assert.notEqual(asWorker(`echo '<Project><Target Name="x"/></Project>' > ${plan.ro}/src/backend/Directory.Build.targets`).status, 0, 'the worker uid cannot write into the base copy');
  assert.notEqual(asWorker(`echo x > ${plan.out}/src/Directory.Build.targets`).status, 0, 'nor into the prefetch output'); assert.notEqual(asWorker(`ls ${plan.out}`).status, 0); assert.notEqual(asWorker(`ls ${tmp}`).status, 0, 'the run directory is not listable');
  assert.ok(!fs.existsSync(path.join(plan.ro, 'src/backend/Directory.Build.targets')) && !fs.existsSync(path.join(plan.src, 'Directory.Build.targets')));
  refused(() => B.prefetch({ cfg: { ...cfg, prefetch_unpriv: { ...PF, uid: UID, gid: GID } }, repo, baseSha: sha }), /DISTINCT|differ|does not match/); fs.rmSync(tmp, { recursive: true, force: true });
  refused(() => B.prefetch({ cfg: mkCfg(), repo, baseSha: sha }), /prefetch_unpriv is not configured/);
});
rtp('NEW2-M1: a real prefetch (offline, empty classlib) restores as the prefetch uid, root pins every package in the manifest and moves it to a root-owned cache that verifies', (t) => {
  if (!fs.existsSync('/usr/bin/dotnet')) return t.skip('NOT VERIFIED: /usr/bin/dotnet is not installed');
  const cfg = { ...mkCfg(), prefetch_unpriv: PF }; B.ensureUnprivUser(cfg); const repo = path.join(ROOT_AREA, 'repo-pf2'); fs.mkdirSync(path.join(repo, 'src/backend/P'), { recursive: true }); fs.mkdirSync(path.join(repo, 'tests'), { recursive: true });
  fs.writeFileSync(path.join(repo, 'src/backend/Hasm.slnx'), '<Solution><Project Path="P/P.csproj" /></Solution>'); fs.writeFileSync(path.join(repo, 'src/backend/P/P.csproj'), '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>'); fs.writeFileSync(path.join(repo, 'tests/x.txt'), 'x');
  const g = (...a) => spawnSync('/usr/bin/git', ['-C', repo, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { encoding: 'utf8' }); g('init', '-q'); g('add', '-A'); g('commit', '-q', '-m', 'b'); const sha = g('rev-parse', 'HEAD').stdout.trim();
  let res; try { res = B.prefetch({ cfg, repo, baseSha: sha, netPrivate: true }); } catch (e) { assert.fail(`prefetch failed: ${e.message}`); }
  assert.ok(fs.existsSync(res.manifest)); assert.equal(fs.statSync(res.cache).uid, 0); assert.equal(B.verifyCache(cfg, sha).cache, res.cache);
  assert.deepEqual(fs.readdirSync(path.join(ROOT_AREA, 'work')).filter((n) => n.startsWith('prefetch-')), [], 'the temporary tree is removed');
  refused(() => B.prefetch({ cfg, repo, baseSha: sha, netPrivate: true }), /never overwritten/);
});
test('locked mode: the prefetch plan restores with --locked-mode when told (lock file in the trusted base copy), otherwise --force-evaluate', () => {
  const cfg = { ...mkCfg(), prefetch_unpriv: { user: 'lsdkpf', uid: 59904, gid: 59904 } };
  assert.ok(B.prefetchPlan(cfg, 'a'.repeat(40), '/var/lib/x/pf', '/c', { locked: true }).steps[0].argv.includes('--locked-mode'));
  const un = B.prefetchPlan(cfg, 'a'.repeat(40), '/var/lib/x/pf', '/c').steps[0].argv; assert.ok(un.includes('--force-evaluate') && !un.includes('--locked-mode'));
});
rtp('locked mode: a packages.lock.json that does not match the project makes the prefetch FAIL CLOSED (nothing is cached)', (t) => {
  if (!fs.existsSync('/usr/bin/dotnet')) return t.skip('NOT VERIFIED: /usr/bin/dotnet is not installed');
  const cfg = { ...mkCfg(), prefetch_unpriv: PF }; B.ensureUnprivUser(cfg); const repo = path.join(ROOT_AREA, 'repo-pf3'); fs.mkdirSync(path.join(repo, 'src/backend/P'), { recursive: true }); fs.mkdirSync(path.join(repo, 'tests'), { recursive: true }); fs.writeFileSync(path.join(repo, 'tests/k.txt'), 'k');
  fs.writeFileSync(path.join(repo, 'src/backend/Hasm.slnx'), '<Solution><Project Path="P/P.csproj" /></Solution>'); fs.writeFileSync(path.join(repo, 'src/backend/P/P.csproj'), '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><RestorePackagesWithLockFile>true</RestorePackagesWithLockFile></PropertyGroup></Project>');
  fs.writeFileSync(path.join(repo, 'src/backend/P/packages.lock.json'), JSON.stringify({ version: 1, dependencies: { 'net10.0': { Bogus: { type: 'Direct', requested: '[1.0.0, )', resolved: '1.0.0', contentHash: 'AAAA' } } } }));
  const g = (...a) => spawnSync('/usr/bin/git', ['-C', repo, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { encoding: 'utf8' }); g('init', '-q'); g('add', '-A'); g('commit', '-q', '-m', 'b'); const sha = g('rev-parse', 'HEAD').stdout.trim();
  fs.mkdirSync(cfg.pin_root, { recursive: true, mode: 0o755 }); let msg = ''; try { B.prefetch({ cfg, repo, baseSha: sha, netPrivate: true }); } catch (e) { msg = e.message; } console.log('# locked-mode refusal:', msg.slice(0, 200).replace(/\n/g, ' '));
  assert.match(msg, /restore-trusted-base failed/); assert.match(msg, /NU1004|locked|lock file/i, 'refused BECAUSE of the lock file mismatch'); assert.ok(!fs.existsSync(path.join(cfg.pin_root, `${sha}.nuget`)), 'no cache is created');
});
rt('NEW2-L1: every unprivileged step has a wall-clock limit; the whole PID namespace is killed so a sleeping step cannot hold the drain', () => {
  const cfg = mkCfg(); B.ensureUnprivUser(cfg); const sig = String(8000 + Math.floor(Math.random() * 900));
  const st = B.unprivArgv(cfg, ['/bin/sh', '-c', `sleep ${sig} & sleep ${sig}`], { timeout_s: 2 }); const t0 = Date.now(); const r = B.runStep(st, {}); const dt = Date.now() - t0;
  assert.equal(r.status, 124); assert.match(r.stderr, /STEP_TIMEOUT/); assert.ok(dt < 6000, `killed after ${dt} ms`);
  const t1 = Date.now(); while (Date.now() - t1 < 800) { /* teardown */ }
  const alive = fs.readdirSync('/proc').filter((d) => /^\d+$/.test(d)).some((d) => { try { return fs.readFileSync(`/proc/${d}/cmdline`, 'utf8').split('\0')[1] === sig; } catch (e) { return false; } }); assert.equal(alive, false, 'no process of the step survived');
  assert.ok(B.DEFAULT_LIMITS.step_timeout_s >= 3600 && B.DEFAULT_LIMITS.run_timeout_s >= B.DEFAULT_LIMITS.step_timeout_s);
});

// ------------------------------------------------------------- follow-ups R4-L2 / R4-L3: the architecture check, socketpair and the newer mount/LSM calls of the seccomp filter
const bpfCases = (cases) => { const r = spawnSync('python3', ['-I', path.join(__dirname, 'helpers', 'bpf_eval.py'), path.join(BOUNDARY_DIR, 'seccomp-exec.py')], { input: JSON.stringify(cases), encoding: 'utf8' }); assert.equal(r.status, 0, r.stderr); return JSON.parse(r.stdout); };
const NATIVE = ['x64', 'arm64'].includes(process.arch);
(NATIVE ? test : (n) => test(n, { skip: 'NOT VERIFIED: seccomp filter is defined for x86_64 and aarch64 only' }))('R4-L2: the filter KILLS any non-native architecture (i386/x32-style entry), whatever the number; native calls are still decided by number', () => {
  const probe = bpfCases([[0, 0, 0]]); const A = probe.audit; const NR = probe.nr; const nr = probe.names;
  const foreign = [0x40000003 /* AUDIT_ARCH_I386 */, ((A ^ 0x40000000) >>> 0) /* the other word size / ABI flag */, 0x40000028 /* ARM */, 0];
  const cases = []; for (const arch of foreign) for (const n of [0, 1, 359, NR.NR_SOCKET, nr.mount]) cases.push([arch, n, 40]);
  const out = bpfCases(cases).out; out.forEach((o, i) => assert.equal(o, 'KILL', `foreign arch ${cases[i]} must be killed, got ${o}`));
  const nat = bpfCases([[A, NR.NR_SOCKET, 40], [A, NR.NR_SOCKET, 1], [A, NR.NR_SOCKETPAIR, 40], [A, NR.NR_SOCKETPAIR, 1], [A, NR.NR_SOCKETPAIR, 2], [A, NR.NR_SOCKETPAIR, 0], [A, NR.NR_SOCKET, 17],
    [A, nr.open_tree_attr, 0], [A, nr.listmount, 0], [A, nr.statmount, 0], [A, nr.lsm_get_self_attr, 0], [A, nr.lsm_set_self_attr, 0], [A, nr.lsm_list_modules, 0], [A, 0x40000000 + NR.NR_SOCKET, 1], [A, 100000, 0]]).out;
  assert.deepEqual(nat, ['ERRNO1', 'ALLOW', 'ERRNO1', 'ALLOW', 'ALLOW', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ERRNO1', 'ALLOW']);
});
(process.arch === 'x64' ? test : (n) => test(n, { skip: 'NOT VERIFIED: int 0x80 compat entry exists on x86_64 only' }))('R4-L2 live: an i386 socket(AF_VSOCK) through `int 0x80` is killed by SIGSYS under the filter (unfiltered control: the call is not refused by the kernel with ENOSYS)', (t) => {
  const helper = path.join(__dirname, 'helpers', 'int80_socket.py'); const filt = path.join(BOUNDARY_DIR, 'seccomp-exec.py');
  const ctl = spawnSync('python3', ['-I', helper], { encoding: 'utf8' });
  if (ctl.status !== 0 || !/^-?\d+$/.test(ctl.stdout.trim()) || Number(ctl.stdout.trim()) === -38) return t.skip('NOT VERIFIED: this kernel has no 32-bit compat entry (control int 0x80 returned ENOSYS/failed); the BPF-program test above still covers the arch check');
  const r = spawnSync('python3', ['-I', filt, '--', 'python3', '-I', helper], { encoding: 'utf8' });
  assert.equal(r.signal, 'SIGSYS', `expected SIGSYS, got status ${r.status} signal ${r.signal} stdout ${r.stdout}`); assert.equal(r.stdout.trim(), '');
});
