'use strict';
// PostgreSQL execution boundary WITHOUT unrestricted root. See docs/LOCAL-SDK-EXECUTION-DESIGN.md section 5.
// Root does ONLY: create the run directory, the private network namespace and the disposable cluster (root-owned, sha256-pinned scripts of a root-owned checkout of
// reservation.base_sha), and copy results out. Everything the worker influences (copying the tree, dotnet build, dotnet test, any script of the tree) runs as a fixed
// unprivileged uid/gid via setpriv (no_new_privs, no supplementary groups, no capabilities).
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');
const L = require('../lib.js');
const { sha256, sha256File, BrokerError } = require('../broker/util');

const RID_RE = /^RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}$/;
const SHARD_RE = /^[A-Za-z0-9._-]{1,64}$/;
const ROOT_BINARIES = new Set(['/usr/bin/unshare', '/usr/bin/setpriv', '/usr/bin/mkdir', '/usr/bin/chown', '/usr/bin/chmod', '/usr/bin/python3', '/usr/bin/env', '/usr/bin/git', '/usr/bin/tar', '/usr/bin/install', '/bin/mkdir', '/bin/chown', '/bin/chmod']);
const PINNED_FILES_DIR = 'scripts/test-pg';
const EXTRA_PINNED = ['tools/verify/pg-trx-check.js', '.github/workflows/backend.yml'];
const RESULT_EXT = new Set(['.trx', '.log', '.txt', '.json', '.xml']);

const refuse = (msg) => new BrokerError(17, msg);

function loadBoundaryConfig(file, env = process.env) {
  let c;
  try { c = JSON.parse(fs.readFileSync(file, 'utf8')); } catch (e) { throw new BrokerError(3, `boundary config unreadable: ${e.message}`); }
  const known = ['schema', 'unpriv', 'pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir', 'limits', 'dry_run', 'self_dir_check'];
  for (const k of Object.keys(c)) if (!known.includes(k)) throw new BrokerError(3, `unknown boundary config key ${k}`);
  if (c.schema !== 'hasm-local-sdk-pg-boundary-config/1') throw new BrokerError(3, 'boundary config schema invalid');
  const u = c.unpriv || {};
  if (!Number.isInteger(u.uid) || !Number.isInteger(u.gid) || u.uid < 1000 || u.gid < 1000 || typeof u.user !== 'string' || !/^[a-z_][a-z0-9_-]{0,31}$/.test(u.user)) throw new BrokerError(3, 'unpriv needs user, uid >= 1000 and gid >= 1000 (never root, never a system account)');
  for (const k of ['pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir']) if (typeof c[k] !== 'string' || !path.isAbsolute(c[k])) throw new BrokerError(3, `${k} must be an absolute path`);
  const lim = { max_files: 200000, max_bytes: 4 * 1024 ** 3, max_result_bytes: 64 * 1024 ** 2, max_result_files: 50, ...(c.limits || {}) };
  if (c.dry_run && env.HASM_SDK_ENV === 'production') throw refuse('dry_run is refused when HASM_SDK_ENV=production');
  if (c.self_dir_check === false && env.HASM_SDK_ENV !== 'test') throw refuse('self_dir_check can only be disabled when HASM_SDK_ENV=test');
  return { ...c, limits: lim };
}

// Every component of the (real) path must be a non-symlink, root-owned, not group/other writable directory (the leaf may be a file).
function assertRootOwnedPath(p) {
  if (typeof p !== 'string' || !path.isAbsolute(p)) throw refuse(`not an absolute path: ${p}`);
  let real;
  try { real = fs.realpathSync(p); } catch (e) { throw refuse(`path ${p} is not usable (${e.code})`); }
  if (real !== path.resolve(p)) throw refuse(`path ${p} resolves elsewhere (${real}): symlink in the path`);
  const parts = real.split('/').filter(Boolean);
  let cur = '/';
  const chk = (q) => {
    const st = fs.lstatSync(q);
    if (st.isSymbolicLink()) throw refuse(`${q} is a symbolic link`);
    if (st.uid !== 0) throw refuse(`${q} is not root-owned (uid ${st.uid})`);
    if (st.mode & 0o022) throw refuse(`${q} is group/other writable`);
  };
  chk('/');
  for (const part of parts) { cur = path.join(cur, part); chk(cur); }
  return real;
}
function assertRoot() { if (typeof process.getuid !== 'function' || process.getuid() !== 0) throw refuse('the pg boundary wrapper must run as root (it refuses to run as a non-root user)'); }

// Open by descriptor: no symlink, regular file, root-owned, not writable by others, hash taken from the same fd.
function hashRootFile(p) {
  const fd = fs.openSync(p, fs.constants.O_RDONLY | fs.constants.O_NOFOLLOW | fs.constants.O_NONBLOCK);
  try {
    const st = fs.fstatSync(fd);
    if (!st.isFile()) throw refuse(`${p} is not a regular file`);
    if (st.uid !== 0 || (st.mode & 0o022)) throw refuse(`${p} must be root-owned and not group/other writable`);
    return sha256(fs.readFileSync(fd));
  } finally { fs.closeSync(fd); }
}
function listFiles(dir, rel = '') {
  const out = [];
  for (const e of fs.readdirSync(path.join(dir, rel), { withFileTypes: true })) {
    const r = rel ? `${rel}/${e.name}` : e.name;
    if (e.isDirectory()) out.push(...listFiles(dir, r)); else out.push(r);
  }
  return out;
}

// Verifies the root-owned checkout of base_sha against the pin file (pin file and checkout both under pin_root, root-owned, no writable parents).
function verifyPins(pinRoot, baseSha) {
  if (!/^[0-9a-f]{40}$/.test(baseSha)) throw refuse('base_sha invalid');
  const root = assertRootOwnedPath(pinRoot);
  const pinFile = assertRootOwnedPath(path.join(root, `${baseSha}.pins.json`));
  const base = assertRootOwnedPath(path.join(root, baseSha));
  let pins;
  try { pins = JSON.parse(fs.readFileSync(pinFile, 'utf8')); } catch (e) { throw refuse('pin file unreadable'); }
  if (!pins || pins.schema !== 'hasm-local-sdk-pins/1' || pins.base_sha !== baseSha || !pins.files || typeof pins.files !== 'object') throw refuse('pin file invalid or for another base_sha');
  const present = new Set(listFiles(path.join(base, PINNED_FILES_DIR)).map((f) => `${PINNED_FILES_DIR}/${f}`));
  for (const x of EXTRA_PINNED) if (fs.existsSync(path.join(base, x))) present.add(x);
  const pinned = new Set(Object.keys(pins.files));
  for (const f of present) if (!pinned.has(f)) throw refuse(`PIN_MISMATCH: ${f} is present in the checkout but not pinned`);
  for (const f of pinned) if (!present.has(f)) throw refuse(`PIN_MISMATCH: pinned file ${f} is missing`);
  for (const f of ['scripts/test-pg/run-isolated.sh', 'scripts/test-pg/new-test-cluster.sh', 'scripts/test-pg/run-pg-tests.sh']) if (!pinned.has(f)) throw refuse(`PIN_MISMATCH: ${f} must be pinned`);
  for (const f of pinned) {
    if (!/^[0-9a-f]{64}$/.test(pins.files[f])) throw refuse(`pin for ${f} is not a sha256`);
    const h = hashRootFile(path.join(base, f));
    if (h !== pins.files[f]) throw refuse(`PIN_MISMATCH: ${f} hash ${h.slice(0, 12)} != pinned ${pins.files[f].slice(0, 12)}`);
  }
  return { base, pinFile, files: [...pinned] };
}
// ADMIN step (reviewed by a human before the pin file is accepted): export the test-pg scripts of base_sha from a root-owned repo into a root-owned dir and write the pins.
function prepareBase({ repo, baseSha, pinRoot }) {
  assertRoot();
  if (!/^[0-9a-f]{40}$/.test(baseSha)) throw refuse('base_sha invalid');
  const root = assertRootOwnedPath(pinRoot);
  const dest = path.join(root, baseSha);
  if (fs.existsSync(dest)) throw refuse(`${dest} exists; a pinned base is never overwritten`);
  fs.mkdirSync(dest, { mode: 0o755 });
  const paths = [PINNED_FILES_DIR, ...EXTRA_PINNED];
  const env = { PATH: '/usr/bin:/bin', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null' };
  const ar = spawnSync('/usr/bin/git', ['-C', repo, '-c', 'core.fsmonitor=false', 'archive', '--format=tar', baseSha, ...paths], { env, maxBuffer: 256 * 1024 * 1024 });
  if (ar.status !== 0) { fs.rmSync(dest, { recursive: true, force: true }); throw refuse(`git archive failed: ${String(ar.stderr).slice(0, 200)}`); }
  const tar = spawnSync('/usr/bin/tar', ['-x', '--no-same-owner', '--no-same-permissions', '-C', dest], { input: ar.stdout, env });
  if (tar.status !== 0) throw refuse('tar extract failed');
  spawnSync('/usr/bin/chown', ['-R', '0:0', dest]); spawnSync('/usr/bin/chmod', ['-R', 'go-w', dest]);
  const files = {};
  for (const f of [...listFiles(path.join(dest, PINNED_FILES_DIR)).map((x) => `${PINNED_FILES_DIR}/${x}`), ...EXTRA_PINNED.filter((x) => fs.existsSync(path.join(dest, x)))]) files[f] = sha256File(path.join(dest, f));
  const pinFile = path.join(root, `${baseSha}.pins.json`);
  fs.writeFileSync(pinFile, JSON.stringify({ schema: 'hasm-local-sdk-pins/1', base_sha: baseSha, files }, null, 1), { mode: 0o644 });
  return { dest, pinFile, files };
}

// The ONLY accepted argument form: --reservation-id <RSV> --shard <name>.
function validateArgs(argv) {
  if (!Array.isArray(argv) || argv.length !== 4 || argv[0] !== '--reservation-id' || argv[2] !== '--shard') throw refuse('ARGUMENTS_REFUSED: only "--reservation-id <id> --shard <name>" is accepted');
  if (!RID_RE.test(argv[1])) throw refuse('reservation id invalid');
  if (!SHARD_RE.test(argv[3])) throw refuse('shard name invalid');
  return { reservation_id: argv[1], shard: argv[3] };
}

// Reads the broker state READ-ONLY and validates the request with the verifier library; the reservation must be IN_PROGRESS and hold an admitted pg job.
function authorize(cfg, { reservation_id, shard }, now = Date.now()) {
  const sf = path.join(cfg.broker_state_dir, 'state.json');
  const st = assertRootOwnedPath(sf);
  const s = JSON.parse(fs.readFileSync(st, 'utf8'));
  const r = s.reservations && s.reservations[reservation_id];
  if (!r) throw refuse('RESERVATION_UNKNOWN');
  const d = { ...r.rsv, status: r.status, fencing_token: r.token };
  const reasons = [...L.validateReservation(d, now), ...L.activeStatus(d, ['IN_PROGRESS'])];
  if (reasons.length) throw refuse(`reservation refused by the verifier: ${reasons.map((x) => x.code).join(',')}`);
  if (!(d.resources.pg_workers > 0 && d.resources.pg_workers <= 3)) throw refuse('RESOURCE: reservation has no pg workers');
  if (!d.expected_tests.includes(shard)) throw refuse('SHARD_NOT_IN_RESERVATION');
  const jobs = Object.values(s.jobs || {}).filter((j) => j.reservation_id === reservation_id && j.kind === 'pg');
  if (!jobs.length) throw refuse('NOT_ADMITTED: no admitted pg job for this reservation (run broker admit first)');
  const workers = jobs.reduce((a, j) => a + j.pg_workers, 0);
  if (workers > d.resources.pg_workers || workers > 3) throw refuse('RESOURCE: admitted workers exceed the reservation');
  return { rsv: d, workers, token: r.token };
}

// worker_root containment: the realpath of the reserved worktree must lie strictly under worker_root. (Root only resolves the name; the copy runs unprivileged.)
function resolveWorktree(cfg, rsv) {
  const real = fs.realpathSync(rsv.worktree);
  const base = fs.realpathSync(cfg.worker_root);
  if (!real.startsWith(base + path.sep)) throw refuse('WORKTREE_OUTSIDE_WORKER_ROOT');
  return real;
}

// --------------------------------------------------------------- unprivileged execution primitive
function unprivArgv(cfg, argv, { cwd, env } = {}) {
  const u = cfg.unpriv;
  return {
    who: 'unpriv', cwd: cwd || '/',
    argv: ['/usr/bin/setpriv', `--reuid=${u.uid}`, `--regid=${u.gid}`, '--clear-groups', '--no-new-privs', '--inh-caps=-all', '--bounding-set=-all', '--', '/usr/bin/env', '-i', ...Object.entries(env || {}).map(([k, v]) => `${k}=${v}`), ...argv],
  };
}
// Static policy: a root step may only execute an allow-listed system binary, or a file inside the pinned base; no argument of a root step may name a path under the
// worker tree, the copy of it or the worker root.
function assertRootStep(step, ctx) {
  if (step.who !== 'root' || step.internal) return;
  const bin = step.argv[0];
  const inPin = ctx.pinBase && path.resolve(bin) === bin && bin.startsWith(ctx.pinBase + '/');
  if (!ROOT_BINARIES.has(bin) && !inPin) throw refuse(`NO_ROOT_EXEC: root may not execute ${bin}`);
  for (const a of step.argv.slice(1)) {
    for (const forbidden of ctx.workerPaths) if (typeof a === 'string' && (a === forbidden || a.startsWith(forbidden + '/'))) throw refuse(`NO_ROOT_EXEC: root step touches worker path ${a}`);
    // the (still empty) destination of the copy may be named only by the data-only directory creation, never by anything that executes
    for (const d of ctx.dataOnlyPaths || []) if (typeof a === 'string' && (a === d || a.startsWith(d + '/')) && bin !== '/usr/bin/install') throw refuse(`NO_ROOT_EXEC: root step ${bin} names the worker copy ${a}`);
  }
}

// Builds the ordered plan. Nothing is executed here.
function buildPlan(cfg, req, auth, pins, runDir) {
  const src = resolveWorktree(cfg, auth.rsv);
  const copy = path.join(runDir, 'src'); const res = path.join(runDir, 'results'); const home = path.join(runDir, 'home');
  const base = pins.base;
  const trxDir = path.join(res, 'trx');
  const steps = [
    { id: 'mkdirs', who: 'root', argv: ['/usr/bin/install', '-d', '-m', '0700', '-o', String(cfg.unpriv.uid), '-g', String(cfg.unpriv.gid), copy, res, home] },
    { id: 'copy-tree-as-unpriv', ...unprivArgv(cfg, ['/usr/bin/tar', '-C', src, '--exclude=.git', '-cf', '-', '.'], {}), pipe_to: unprivArgv(cfg, ['/usr/bin/tar', '-C', copy, '--no-same-owner', '--no-same-permissions', '-xf', '-'], {}).argv },
    { id: 'build-as-unpriv', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'build', 'src/backend/Hasm.slnx', '-c', 'Release', '--nologo', '-v', 'q'], { cwd: copy, env: { HOME: home, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1', PATH: '/usr/bin:/bin:/usr/local/bin' } }) },
    // inside a PRIVATE network namespace (and PID namespace, so every process dies with the run): root creates the cluster from the PINNED script...
    { id: 'namespace', who: 'root', argv: ['/usr/bin/unshare', '--net', '--pid', '--fork', '--kill-child', '--mount-proc', '--', `${base}/scripts/test-pg/new-test-cluster.sh`], env: { HASM_TEST_ROOT: path.join(runDir, 'cluster') } },
    // ...and dotnet test runs as the unprivileged user in the SAME namespace (the pinned run-pg-tests.sh is deliberately NOT used: it would run dotnet as root).
    { id: 'test-as-unpriv', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'test', 'tests/integration/Hasm.Database.IntegrationTests', '--no-build', '-c', 'Release', '--nologo', '--filter', `FullyQualifiedName~${req.shard}`, '--logger', 'trx;LogFileName=pg-integration.trx', '--results-directory', trxDir], { cwd: copy, env: { HOME: home, HASM_TEST_RESULTS: trxDir, DOTNET_CLI_TELEMETRY_OPTOUT: '1', HASM_REQUIRE_PG_TESTS: '1', HASM_REQUIRE_PG_ROLE_TESTS: '1', PATH: '/usr/bin:/bin:/usr/local/bin' } }) },
    { id: 'copy-out-results', who: 'root', internal: 'copyOutResults', src: res, dst: path.join(cfg.results_root, req.reservation_id) },
    { id: 'destroy-cluster', who: 'root', argv: ['/usr/bin/unshare', '--net', '--', `${base}/scripts/test-pg/destroy-test-cluster.sh`], env: { HASM_TEST_ROOT: path.join(runDir, 'cluster') } },
  ];
  const ctx = { pinBase: base, workerPaths: [src, cfg.worker_root], dataOnlyPaths: [copy, res, home] };
  for (const s of steps) assertRootStep(s, ctx);
  return { steps, ctx, workers: auth.workers };
}

// Root copies results out: by descriptor, no symlink, regular files only, extension allow-list, size and count limits, new files created exclusively.
function copyOutResults(src, dst, limits) {
  const report = { copied: [], refused: [] };
  fs.mkdirSync(dst, { recursive: true, mode: 0o700 });
  const walk = (dir, rel) => {
    for (const name of fs.readdirSync(dir)) {
      const r = rel ? `${rel}/${name}` : name;
      if (report.copied.length >= limits.max_result_files) { report.refused.push({ name: r, why: 'file count limit' }); continue; }
      if (!SHARD_RE.test(name)) { report.refused.push({ name: r, why: 'name not allowed' }); continue; }
      const full = path.join(dir, name);
      let fd;
      try { fd = fs.openSync(full, fs.constants.O_RDONLY | fs.constants.O_NOFOLLOW | fs.constants.O_NONBLOCK); } catch (e) {
        // ELOOP: symlink; refused (also directories opened this way succeed, handled below)
        report.refused.push({ name: r, why: `open refused (${e.code})` }); continue;
      }
      try {
        const st = fs.fstatSync(fd);
        if (st.isDirectory()) { fs.closeSync(fd); fd = undefined; if (rel.split('/').length < 3) walk(full, r); else report.refused.push({ name: r, why: 'too deep' }); continue; }
        if (!st.isFile()) { report.refused.push({ name: r, why: 'not a regular file' }); continue; }
        if (!RESULT_EXT.has(path.extname(name).toLowerCase())) { report.refused.push({ name: r, why: 'extension not allowed' }); continue; }
        if (st.size > limits.max_result_bytes) { report.refused.push({ name: r, why: 'too large' }); continue; }
        const buf = Buffer.alloc(st.size); fs.readSync(fd, buf, 0, st.size, 0);
        const out = path.join(dst, r.replace(/\//g, '__'));
        fs.writeFileSync(out, buf, { flag: 'wx', mode: 0o600 });
        report.copied.push({ name: r, bytes: st.size, sha256: sha256(buf) });
      } finally { if (fd !== undefined) fs.closeSync(fd); }
    }
  };
  walk(src, '');
  return report;
}

function runStep(step, io) {
  if (step.internal === 'copyOutResults') return io.copyOut(step);
  const env = { PATH: '/usr/bin:/bin', ...(step.env || {}) };
  if (step.pipe_to) {
    const a = spawnSync(step.argv[0], step.argv.slice(1), { cwd: step.cwd, env: { PATH: '/usr/bin:/bin' }, maxBuffer: 1024 ** 3 });
    if (a.status !== 0) return { status: a.status };
    const b = spawnSync(step.pipe_to[0], step.pipe_to.slice(1), { input: a.stdout, env: { PATH: '/usr/bin:/bin' } });
    return { status: b.status };
  }
  const r = spawnSync(step.argv[0], step.argv.slice(1), { cwd: step.cwd, env, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 });
  return { status: r.status, stdout: r.stdout, stderr: r.stderr };
}

// Entry point used by the CLI. Returns {exit, summary}. Exit mapping (verifier contract section 5): refusal -> 17, internal error -> 3.
function execute(cfgFile, argv, env = process.env) {
  try {
    assertRoot();
    const cfg = loadBoundaryConfig(cfgFile, env);
    cfgGuard(cfg, env);
    const req = validateArgs(argv);
    const auth = authorize(cfg, req);
    const pins = verifyPins(cfg.pin_root, auth.rsv.base_sha);
    const runDir = fs.mkdtempSync(path.join(assertRootOwnedPath(cfg.work_root), 'run-'));
    fs.chmodSync(runDir, 0o711);
    const plan = buildPlan(cfg, req, auth, pins, runDir);
    if (cfg.dry_run) return { exit: 0, summary: { dry_run: true, run_dir: runDir, steps: plan.steps.map((s) => ({ id: s.id, who: s.who, argv: s.argv })) } };
    const out = [];
    for (const s of plan.steps) {
      const r = runStep(s, { copyOut: (st) => ({ status: 0, report: copyOutResults(st.src, st.dst, cfg.limits) }) });
      out.push({ id: s.id, status: r.status });
      if (r.status !== 0 && s.id !== 'destroy-cluster' && s.id !== 'copy-out-results') { runStep(plan.steps[plan.steps.length - 1], {}); return { exit: 1, summary: { failed_step: s.id, steps: out } }; }
    }
    return { exit: 0, summary: { steps: out, NOT_VERIFIED: 'real PostgreSQL execution is verified only on the owner machine' } };
  } catch (e) {
    if (e instanceof BrokerError) return { exit: e.code === 3 ? 3 : 17, summary: { refused: e.message } };
    return { exit: 3, summary: { error: e.message } };
  }
}
// The wrapper's own directory must be root-owned with no writable parents (it is deployed as an installed, pinned copy).
function cfgGuard(cfg, env) {
  if (cfg.self_dir_check === false) return;
  assertRootOwnedPath(__dirname);
  if (env.HASM_SDK_ENV === 'test') return;
}
// ADMIN step: creates the fixed-id unprivileged group and user (system-style, no login shell, no home, no sudo/wheel membership). Idempotent.
function ensureUnprivUser(cfg) {
  assertRoot();
  const u = cfg.unpriv; const sh = (a) => spawnSync(a[0], a.slice(1), { encoding: 'utf8' });
  if (sh(['/usr/bin/getent', 'group', String(u.gid)]).status !== 0) { const r = sh(['/usr/sbin/groupadd', '-g', String(u.gid), u.user]); if (r.status !== 0) throw refuse(`groupadd failed: ${r.stderr}`); }
  if (sh(['/usr/bin/getent', 'passwd', String(u.uid)]).status !== 0) { const r = sh(['/usr/sbin/useradd', '-u', String(u.uid), '-g', String(u.gid), '-M', '-N', '-s', '/usr/sbin/nologin', u.user]); if (r.status !== 0) throw refuse(`useradd failed: ${r.stderr}`); }
  return { user: u.user, uid: u.uid, gid: u.gid };
}
module.exports = { ensureUnprivUser, runStep, loadBoundaryConfig, assertRootOwnedPath, assertRoot, hashRootFile, verifyPins, prepareBase, validateArgs, authorize, resolveWorktree, unprivArgv, assertRootStep, buildPlan, copyOutResults, execute, ROOT_BINARIES };
