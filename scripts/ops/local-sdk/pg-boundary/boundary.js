'use strict';
// PostgreSQL execution boundary WITHOUT unrestricted root. See docs/LOCAL-SDK-EXECUTION-DESIGN.md section 5.
// Root does ONLY: create the run directory, ONE private network+PID namespace supervisor (supervisor.js) that creates the disposable cluster from the root-owned,
// sha256-pinned scripts of a root-owned checkout of reservation.base_sha, copy results out by descriptor and remove the run. Everything the worker influences (copying
// the tree, restore, build, test, any script of the tree) runs as the dedicated unprivileged uid via setpriv (no_new_privs, no groups, no capabilities), each step in its
// own PID namespace with rlimits. The dotnet RESTORE is the only step with network access (outside the private namespace, scrubbed environment, optional proxy); build and
// test run inside the private namespace together with the cluster (review H1).
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');
const L = require('../lib.js');
const { sha256, sha256File, BrokerError, assertRootOwnedPath } = require('../broker/util');

const RID_RE = /^RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}$/;
const SHARD_RE = /^[A-Za-z0-9._-]{1,64}$/;
const PY = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x)) || '/usr/bin/python3';
const ROOT_BINARIES = new Set(['/usr/bin/unshare', '/usr/bin/setpriv', '/usr/bin/prlimit', '/usr/bin/mkdir', '/usr/bin/chown', '/usr/bin/chmod', '/usr/bin/python3', '/usr/local/bin/python3', '/usr/bin/env', '/usr/bin/git', '/usr/bin/tar', '/usr/bin/install', '/bin/mkdir', '/bin/chown', '/bin/chmod']);
const PINNED_FILES_DIR = 'scripts/test-pg';
// The registry grading tool of the Cloud wrapper (docs/CLOUD-PG-VALIDATION.md): pinned with the base so a local shard uses EXACTLY the Cloud shard assignment and check-shard.
const SHARD_TOOL_FILES = ['tools/verify/pg-shard.js', 'tools/verify/ci-guard.js', 'tools/verify/workflow-triggers.js', 'tools/verify/pg-shard-weights.json'];
const REGISTRY_FILE = '.github/workflows/backend.yml';
const EXTRA_PINNED = ['tools/verify/pg-trx-check.js', REGISTRY_FILE, ...SHARD_TOOL_FILES];
const SUITE_PREFIX = 'Hasm.Database.IntegrationTests.';
const TRX_RESULT_NAME = 'trx__pg-integration.trx';      // name of <res>/trx/pg-integration.trx after the descriptor copy-out (first '/' becomes '__')
const RESULT_EXT = ['.trx', '.log', '.txt', '.json', '.xml'];
// reserved dedicated range of the unprivileged test account (review H2); the installer default is 59871
const UID_MIN = 59000; const UID_MAX = 59999;
const CONFIG_REL = 'etc/hasm-sdk/pg-boundary.json';

const DEFAULT_LIMITS = { max_files: 200000, max_bytes: 4 * 1024 ** 3, max_result_bytes: 64 * 1024 ** 2, max_result_files: 50, max_result_total_bytes: 256 * 1024 ** 2, nproc: 4096, nofile: 8192, fsize_bytes: 4 * 1024 ** 3, cpu_s: 14400, step_timeout_s: 7200, run_timeout_s: 14400, tmp_mb: 1024 };
const refuse = (msg) => new BrokerError(17, msg);

// The installed wrapper lives in <prefix>/opt/hasm-sdk/releases/<hash>/scripts/ops/local-sdk/pg-boundary; its config is ALWAYS <prefix>/etc/hasm-sdk/pg-boundary.json.
// There is no caller-selectable config path in production (review H2); a checkout (not installed) has none.
function installedConfigPath(dir = __dirname) {
  const m = /^(.*)\/opt\/hasm-sdk\/releases\/[0-9a-f]{16}\/scripts\/ops\/local-sdk\/pg-boundary$/.exec(dir);
  return m ? path.join(m[1] || '/', CONFIG_REL) : null;
}

function loadBoundaryConfig(file, env = process.env) {
  const test = env.HASM_SDK_ENV === 'test';
  let c;
  // the config itself must be root-owned with root-owned parents and no group/other write (outside the unit tests of the pure parser, which run as non-root)
  if (typeof process.getuid === 'function' && process.getuid() === 0 || !test) assertRootOwnedPath(file);
  try { c = JSON.parse(fs.readFileSync(file, 'utf8')); } catch (e) { throw new BrokerError(3, `boundary config unreadable: ${e.message}`); }
  const known = ['schema', 'unpriv', 'pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir', 'broker_config', 'broker_uid', 'status_root', 'prefetch_unpriv', 'limits', 'test_mode', 'dry_run', 'self_dir_check'];
  for (const k of Object.keys(c)) if (!known.includes(k)) throw new BrokerError(3, `unknown boundary config key ${k}`);
  if (c.schema !== 'hasm-local-sdk-pg-boundary-config/1') throw new BrokerError(3, 'boundary config schema invalid');
  const u = c.unpriv || {};
  if (!Number.isInteger(u.uid) || !Number.isInteger(u.gid) || u.uid < 1000 || u.gid < 1000 || typeof u.user !== 'string' || !/^[a-z_][a-z0-9_-]{0,31}$/.test(u.user)) throw new BrokerError(3, 'unpriv needs user, uid >= 1000 and gid >= 1000 (never root, never a system account)');
  if (u.uid < UID_MIN || u.uid > UID_MAX || u.gid < UID_MIN || u.gid > UID_MAX) throw new BrokerError(3, `unpriv uid/gid must lie in the reserved range ${UID_MIN}-${UID_MAX} (a real user account is never used)`);
  for (const k of ['pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir', 'broker_config']) if (typeof c[k] !== 'string' || !path.isAbsolute(c[k])) throw new BrokerError(3, `${k} must be an absolute path`);
  if (c.broker_uid !== undefined && !(Number.isInteger(c.broker_uid) && c.broker_uid >= 1000)) throw new BrokerError(3, 'broker_uid must be an integer >= 1000');
  if (c.status_root !== undefined && !(typeof c.status_root === 'string' && path.isAbsolute(c.status_root))) throw new BrokerError(3, 'status_root must be an absolute path');
  if (c.prefetch_unpriv !== undefined) { const q = c.prefetch_unpriv; if (!q || !Number.isInteger(q.uid) || !Number.isInteger(q.gid) || q.uid < UID_MIN || q.uid > UID_MAX || q.gid < UID_MIN || q.gid > UID_MAX || !/^[a-z_][a-z0-9_-]{0,31}$/.test(String(q.user)) || q.uid === u.uid || q.gid === u.gid) throw new BrokerError(3, 'prefetch_unpriv needs user, uid and gid in the reserved range and DISTINCT from the worker account'); }
  const lim = { ...DEFAULT_LIMITS, ...(c.limits || {}) };
  for (const [k, v] of Object.entries(lim)) if (!Number.isInteger(v) || v < 1) throw new BrokerError(3, `limits.${k} must be a positive integer`);
  // test switches need the root-owned flag AND the test environment; the environment alone never enables anything (review H2)
  const sw = c.dry_run === true || c.self_dir_check === false;
  if (c.test_mode !== undefined && typeof c.test_mode !== 'boolean') throw new BrokerError(3, 'test_mode must be boolean');
  if (c.test_mode === true && !test) throw refuse('test_mode is refused unless HASM_SDK_ENV=test');
  if (sw && c.test_mode !== true) throw refuse('dry_run / self_dir_check:false need the root-owned config flag test_mode: true');
  if (sw && env.HASM_SDK_ENV === 'production') throw refuse('dry_run and a disabled self check are refused when HASM_SDK_ENV=production');
  return { ...c, limits: lim };
}
function assertRoot() { if (typeof process.getuid !== 'function' || process.getuid() !== 0) throw refuse('the pg boundary wrapper must run as root (it refuses to run as a non-root user)'); }

// root-side checks of the configured account and directories (review H2)
function sh(a) { return spawnSync(a[0], a.slice(1), { encoding: 'utf8' }); }
function verifyUnprivAccount(cfg) { return verifyAccount(cfg.unpriv, 'unprivileged'); }
function verifyAccount(u, what) {
  const pw = sh(['/usr/bin/getent', 'passwd', String(u.uid)]);
  if (pw.status !== 0) throw refuse(`${what} account does not exist`);
  const f = pw.stdout.trim().split('\n');
  if (f.length !== 1) throw refuse('uid is not unique');
  const [name, , uid, gid, , home, shell] = f[0].split(':');
  if (name !== u.user || Number(uid) !== u.uid || Number(gid) !== u.gid) throw refuse('unprivileged account does not match the config (name/uid/gid)');
  if (!/(nologin|\/false)$/.test(shell)) throw refuse('unprivileged account must have a nologin shell');
  if (fs.existsSync(home)) throw refuse(`unprivileged account must have no home directory (${home} exists)`);
  const gr = sh(['/usr/bin/getent', 'group', String(u.gid)]);
  if (gr.status !== 0 || gr.stdout.trim().split(':')[0] !== u.user) throw refuse('the primary group must be the dedicated group of the account');
  if (gr.stdout.trim().split(':')[3]) throw refuse('the dedicated group has other members');
  const groups = sh(['/usr/bin/id', '-Gn', u.user]).stdout.trim().split(/\s+/);
  if (groups.length !== 1 || groups[0] !== u.user) throw refuse('the account must have no supplementary groups');
  if (sh(['/usr/bin/getent', 'passwd']).stdout.split('\n').filter((l) => l.split(':')[2] === String(u.uid)).length !== 1) throw refuse('uid shared with another account');
  return true;
}
function assertConfigPaths(cfg) {
  assertRootOwnedPath(cfg.pin_root); assertRootOwnedPath(cfg.work_root); assertRootOwnedPath(cfg.results_root);
  assertRootOwnedPath(path.dirname(cfg.worker_root));
  const w = fs.lstatSync(cfg.worker_root); if (w.isSymbolicLink() || !w.isDirectory()) throw refuse('worker_root is not a plain directory');
}
// M4: the root wrapper reads local_workers_enabled from the root-owned broker config on EVERY invocation
function assertWorkersEnabled(cfg) {
  const f = assertRootOwnedPath(cfg.broker_config);
  let b; try { b = JSON.parse(fs.readFileSync(f, 'utf8')); } catch (e) { throw refuse('broker config unreadable'); }
  if (!b || !b.policy || b.policy.local_workers_enabled !== true) throw new BrokerError(19, 'WORKERS_DISABLED: local_workers_enabled is not true in the root-owned broker config; every PostgreSQL run is refused');
  return true;
}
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
  // the pinned harness needs `git` to answer for its own directory (see prepareBase); a base without its root-owned repository would fail later inside the namespace
  let gst = null; try { gst = fs.lstatSync(path.join(base, '.git')); } catch (e) { gst = null; }
  if (!gst || !gst.isDirectory() || gst.uid !== 0 || (gst.mode & 0o022)) throw refuse(`PINNED_BASE_NOT_A_REPOSITORY: the pinned base has no root-owned .git directory (prepared by an older release); as root remove ${base} and ${pinFile}, then run admin.js prepare-base again and review the printed hashes`);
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
  const env = { PATH: '/usr/bin:/bin', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null' };
  // optional pinned files (the grading tool, the registry) are exported only when base_sha contains them (git archive fails on a missing pathspec); verifyPins and shardTool decide later
  const inBase = (f) => spawnSync('/usr/bin/git', ['-C', repo, '-c', 'core.fsmonitor=false', 'cat-file', '-e', `${baseSha}:${f}`], { env }).status === 0;
  const paths = [PINNED_FILES_DIR, ...EXTRA_PINNED.filter(inBase)];
  const ar = spawnSync('/usr/bin/git', ['-C', repo, '-c', 'core.fsmonitor=false', 'archive', '--format=tar', baseSha, ...paths], { env, maxBuffer: 256 * 1024 * 1024 });
  if (ar.status !== 0) { fs.rmSync(dest, { recursive: true, force: true }); throw refuse(`git archive failed: ${String(ar.stderr).slice(0, 200)}`); }
  const tar = spawnSync('/usr/bin/tar', ['-x', '--no-same-owner', '--no-same-permissions', '-C', dest], { input: ar.stdout, env });
  if (tar.status !== 0) throw refuse('tar extract failed');
  // The pinned harness (scripts/test-pg/common.sh, assert_safe_locations -> repo_checkouts) refuses to create a cluster unless `git` answers for the directory of the
  // script (it keeps the test root outside every checkout). A bare export is no repository, so the pinned base becomes a minimal root-owned repository of exactly the
  // exported files (no hooks, no template, fixed identity). The pins below still hash the files themselves; the repository only lets the pinned script answer.
  const g = (...a) => spawnSync('/usr/bin/git', ['-C', dest, '-c', 'core.hooksPath=/dev/null', '-c', 'core.fsmonitor=false', '-c', 'commit.gpgsign=false', '-c', 'user.name=hasm-pinned-base', '-c', 'user.email=hasm-pinned-base@localhost', ...a], { env, encoding: 'utf8' });
  for (const a of [['init', '-q', '--template=', '-b', 'pinned'], ['add', '-A'], ['commit', '-q', '--no-verify', '-m', `pinned base ${baseSha}`]]) {
    const r = g(...a); if (r.status !== 0) { fs.rmSync(dest, { recursive: true, force: true }); throw refuse(`git ${a[0]} of the pinned base failed: ${String(r.stderr).slice(0, 200)}`); }
  }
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

// ---- shard names (parity with the Cloud wrapper, docs/CLOUD-PG-VALIDATION.md) ----
// The shard name is NOT a free test filter. Exactly two forms are accepted:
//   pg-shard-<i>-of-<n>  (1 <= i <= n <= 32): the classes that the PINNED base's tools/verify/pg-shard.js assigns to shard i of n with the PINNED registry
//                        (.github/workflows/backend.yml of base_sha); the result must pass that tool's check-shard (exact per-class counts, all Passed).
//   class-<ClassName>    one class (focused smoke): FullyQualifiedName~Hasm.Database.IntegrationTests.<ClassName>. (the trailing dot ends the class name).
// Anything else is refused: a free substring filter that matches nothing would make `dotnet test` exit 0 with zero tests.
function shardSpec(shard) {
  let m = /^pg-shard-([1-9][0-9]?)-of-([1-9][0-9]?)$/.exec(String(shard));
  if (m) { const i = Number(m[1]); const n = Number(m[2]); if (n <= 32 && i <= n) return { kind: 'registry', i, n }; }
  m = /^class-([A-Za-z_][A-Za-z0-9_]{0,57})$/.exec(String(shard));
  if (m) return { kind: 'class', cls: m[1] };
  throw refuse(`SHARD_NAME_REFUSED: "${String(shard).slice(0, 64)}" is neither pg-shard-<i>-of-<n> (1 <= i <= n <= 32) nor class-<ClassName>`);
}
// Runs the pinned, hash-verified grading tool of the base (trusted base code, like the pinned new-test-cluster.sh) with the pinned registry; scrubbed environment, no shell.
function shardTool(base, args) {
  for (const f of [...SHARD_TOOL_FILES, REGISTRY_FILE]) if (!fs.existsSync(path.join(base, f))) throw refuse(`SHARD_TOOL_NOT_PINNED: ${f} is not part of the pinned base (prepare the base with a release that pins it)`);
  const r = spawnSync(process.execPath, [path.join(base, 'tools/verify/pg-shard.js'), ...args, '--registry', path.join(base, REGISTRY_FILE)], { cwd: base, encoding: 'utf8', env: { PATH: '/usr/bin:/bin' }, maxBuffer: 16 * 1024 * 1024, timeout: 120000 });
  return { status: r.status === null ? 1 : r.status, stdout: String(r.stdout || ''), stderr: String(r.stderr || '') };
}
// The VSTest filter of a shard. For the registry form the filter must equal EXACTLY the class list of the same tool (plus SafetyGateTests in shard 1), like the Cloud wrapper's
// validate_filter: an empty, compound or foreign filter is refused.
function filterForShard(spec, base) {
  if (spec.kind === 'class') return `FullyQualifiedName~${SUITE_PREFIX}${spec.cls}.`;
  const a = ['--shard', String(spec.i), '--of', String(spec.n)];
  const f = shardTool(base, ['filter', ...a]); const c = shardTool(base, ['classes', ...a]);
  if (f.status !== 0 || c.status !== 0) throw refuse(`SHARD_TOOL_FAILED: ${(f.stderr || c.stderr).trim().slice(-200)}`);
  const classes = c.stdout.split('\n').map((x) => x.trim()).filter(Boolean);
  if (!classes.length || !classes.every((x) => /^[A-Za-z_][A-Za-z0-9_]*$/.test(x))) throw refuse('SHARD_FILTER_REFUSED: the pinned tool returned no or invalid class names');
  const expect = classes.concat(spec.i === 1 ? ['SafetyGateTests'] : []).map((x) => `FullyQualifiedName~${SUITE_PREFIX}${x}.`).join('|');
  if (f.stdout.trim() !== expect) throw refuse('SHARD_FILTER_REFUSED: the filter is not exactly the class list of the shard');
  return expect;
}
// TRX counters (first <Counters .../> element). Worker-produced data: only digits are read.
function trxCounters(text) {
  const m = /<Counters\b[^>]*>/.exec(String(text)); if (!m) return null;
  const c = {}; for (const x of m[0].matchAll(/\b([A-Za-z]+)="([0-9]{1,9})"/g)) c[x[1]] = Number(x[2]);
  return c;
}
// Reads the copied TRX (root-created by the descriptor copy-out inside the root-owned results directory) without following links.
function readResultTrx(resultDir, maxBytes) {
  let fd; try { fd = fs.openSync(path.join(resultDir, TRX_RESULT_NAME), fs.constants.O_RDONLY | fs.constants.O_NOFOLLOW | fs.constants.O_NONBLOCK); } catch (e) { return null; }
  try { const st = fs.fstatSync(fd); if (!st.isFile() || st.size > maxBytes) return null; return fs.readFileSync(fd, 'utf8'); } finally { fs.closeSync(fd); }
}
// The verdict of one shard run (Cloud parity): the test step exited 0 AND the TRX exists with total > 0, executed = passed = total and nothing failed, errored, timed out,
// aborted or was not executed AND (registry form) the pinned check-shard passes, or (class form) every result belongs to that class. Local evidence only: hosted CI decides.
function judgeShard({ testOk, resultDir, spec, base, baseSha, workDir, maxBytes, now = Date.now() }) {
  const problems = [];
  if (!testOk) problems.push('the build or test step failed');
  const text = readResultTrx(resultDir, maxBytes || DEFAULT_LIMITS.max_result_bytes);
  const counters = text === null ? null : trxCounters(text);
  if (text === null) problems.push(`no TRX result (${TRX_RESULT_NAME}) was copied out`);
  else if (!counters) problems.push('the TRX has no <Counters> element');
  else {
    const n = (k) => counters[k] || 0;
    if (!(n('total') > 0)) problems.push('zero tests ran (the filter matched nothing)');
    if (n('executed') !== n('total') || n('passed') !== n('total')) problems.push(`executed ${n('executed')} and passed ${n('passed')} must equal total ${n('total')}`);
    for (const k of ['failed', 'error', 'timeout', 'aborted', 'notExecuted', 'notRunnable', 'inconclusive', 'disconnected']) if (n(k)) problems.push(`${k}=${n(k)}`);
  }
  let check = null;
  if (text !== null && spec.kind === 'class') {
    const names = [...text.matchAll(/<UnitTestResult\b[^>]*\btestName="([^"]*)"/g)].map((x) => x[1]);
    const foreign = names.filter((x) => !x.startsWith(`${SUITE_PREFIX}${spec.cls}.`));
    if (!names.length) problems.push('the TRX lists no test result');
    if (foreign.length) problems.push(`${foreign.length} result(s) outside ${spec.cls}, e.g. ${foreign[0].slice(0, 120)}`);
    if (counters && names.length !== (counters.total || 0)) problems.push(`the TRX lists ${names.length} results but counts ${counters.total || 0}`);
    check = { kind: 'class', class: spec.cls, results: names.length };
  } else if (text !== null && spec.kind === 'registry') {
    const out = path.join(workDir, 'check-shard.json');
    const r = shardTool(base, ['check-shard', '--shard', String(spec.i), '--of', String(spec.n), '--trx', path.join(resultDir, TRX_RESULT_NAME), '--out', out, '--run-id', String(Math.floor(now / 1000)), '--attempt', '1', '--sha', baseSha]);
    check = { kind: 'registry', shard: spec.i, of: spec.n, exit: r.status, output: (r.status === 0 ? r.stdout : r.stderr).trim().slice(-1500) };
    if (r.status !== 0) problems.push(`check-shard ${spec.i}/${spec.n} failed`);
  }
  const what = spec.kind === 'registry' ? `pg-shard ${spec.i}/${spec.n}` : `class ${spec.cls}`;
  const verdict = problems.length ? `FAIL: ${problems.join('; ')}`
    : `${spec.kind === 'registry' ? 'SHARD PASS' : 'CLASS SMOKE PASS'} (${what}: total=${counters.total} executed=${counters.executed} passed=${counters.passed} failed=0${spec.kind === 'registry' ? '; check-shard: registered per-class counts of the pinned registry, all Passed' : ''}; LOCAL EVIDENCE of base ${baseSha.slice(0, 12)}, hosted CI is authoritative)`;
  return { ok: !problems.length, verdict, counters, check, problems };
}


// Reads the broker state READ-ONLY and validates the request with the verifier library; the reservation must be IN_PROGRESS and hold an admitted pg job.
function authorize(cfg, { reservation_id, shard }, now = Date.now()) {
  const sf = assertRootOwnedPath(path.join(cfg.broker_state_dir, 'state.json'), cfg.broker_uid !== undefined ? { allowUid: cfg.broker_uid, allowFrom: cfg.broker_state_dir } : {});
  const s = JSON.parse(fs.readFileSync(sf, 'utf8'));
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
// Every unprivileged step: own PID namespace (everything dies with the step, so no build server survives), rlimits, setpriv to the fixed uid/gid. The environment is the
// spawn environment of the step (never argv, never inherited from root).
// Every unprivileged step runs in the MINIMAL ROOT sandbox of sandbox.js (reviews NEW-H2, NEW2-M2): own mount + PID (+ optional empty net) namespace, an allow-list root filesystem, a
// seccomp filter, a self-check as the unprivileged uid (exit 97), then prlimit + setpriv. Worker input only arrives as positional arguments of a constant script. `rw`/`ro` list
// the ONLY host paths visible inside the step.
const { ISOLATE_SH, ISOLATION_CHECK, SECCOMP_PY, sandboxArgv } = require('./sandbox');
const ISOLATE_SCRIPT = ISOLATE_SH;
function unprivArgv(cfg, argv, { cwd, env, net, dns, rw, ro, timeout_s } = {}) {
  const l = { ...DEFAULT_LIMITS, ...(cfg.limits || {}) };
  return {
    who: 'unpriv', cwd: '/', inner_cwd: cwd || '/', newroot: path.join(cfg.work_root, '.newroot'), timeout_s: timeout_s || l.step_timeout_s, timeout_ms: ((timeout_s || l.step_timeout_s) + 30) * 1000,   // host-side backstop only; the in-namespace `timeout` is the real limit
   
    env: { PATH: '/usr/bin:/bin', ...(env || {}) },
    // the step's working directory is entered inside the new root by a tiny wrapper (cd then exec): the sandbox script itself only knows absolute binds
    argv: sandboxArgv(cfg, cwd ? ['/bin/sh', '-c', 'cd "$1" && shift && exec "$@"', 'sh', cwd, ...argv] : argv, { net, dns: dns === true, rw: [...(rw || [])], ro: [...(ro || [])], limits: l, timeoutS: timeout_s || l.step_timeout_s }),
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

const TOOL_ENV = (home) => ({ HOME: home, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0', MSBUILDDISABLENODEREUSE: '1', NUGET_PACKAGES: `${home}/.nuget/packages`, PATH: '/usr/bin:/bin:/usr/local/bin' });

// Builds the ordered plan. Nothing is executed here. `outer` steps run in the host namespace (copy, stats, restore); `inner` steps run inside the ONE private namespace.
function buildPlan(cfg, req, auth, pins, runDir) {
  const src = resolveWorktree(cfg, auth.rsv);
  const copy = path.join(runDir, 'src'); const res = path.join(runDir, 'results'); const home = path.join(runDir, 'home');
  const base = pins.base; const cluster = path.join(runDir, 'cluster');
  const trxDir = path.join(res, 'trx');
  const spec = shardSpec(req.shard); const filter = filterForShard(spec, base);   // Cloud parity: only pg-shard-<i>-of-<n> (pinned registry tool) or class-<Name>
  const cache = path.join(cfg.pin_root, `${auth.rsv.base_sha}.nuget`);   // root-owned package cache prepared by `local-sdk-ctl prefetch` (trusted base code, the only step with network)
  const outer = [
    { id: 'mkdirs', who: 'root', argv: ['/usr/bin/install', '-d', '-m', '0700', '-o', String(cfg.unpriv.uid), '-g', String(cfg.unpriv.gid), copy, res, home] },
    // the worker tree is copied by the unprivileged uid in ONE step (bash pipefail); root never buffers or reads it
    { id: 'copy-tree-as-unpriv', ...unprivArgv(cfg, ['/bin/bash', '-c', 'set -o pipefail; tar -C "$1" --exclude=.git -cf - . | tar -C "$2" --no-same-owner --no-same-permissions -xf -', 'bash', src, copy], { env: { PATH: '/usr/bin:/bin' }, net: 'private', ro: [src], rw: [copy] }) },   // R4-L3: its own EMPTY network namespace: the copy never reaches host abstract unix sockets
    { id: 'limits-check', who: 'root', internal: 'treeStats', dir: copy },
    // NO NETWORK (review NEW-M2): the restore evaluates worker MSBuild code in its own EMPTY network namespace (nothing reachable, not even the host loopback) and takes its packages from the root-owned cache only
    { id: 'restore-as-unpriv', phase: 'restore', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'restore', 'src/backend/Hasm.slnx', '--source', cache, '--nologo', '-v', 'q'], { cwd: copy, env: TOOL_ENV(home), net: 'private', rw: [copy, home], ro: [cache] }) },
  ];
  const inner = [
    // root creates the cluster from the PINNED script inside the namespace; the supervisor brings lo up first and keeps the namespace alive until destroy
    { id: 'create-cluster', who: 'root', argv: [`${base}/scripts/test-pg/new-test-cluster.sh`], env: { HASM_TEST_ROOT: cluster } },
    { id: 'build-as-unpriv', phase: 'build', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'build', 'src/backend/Hasm.slnx', '-c', 'Release', '--no-restore', '--nologo', '-v', 'q'], { cwd: copy, env: TOOL_ENV(home), rw: [copy, home, res] }) },
    { id: 'test-as-unpriv', phase: 'test', secrets: true, ...unprivArgv(cfg, ['/usr/bin/dotnet', 'test', 'tests/integration/Hasm.Database.IntegrationTests', '--no-build', '-c', 'Release', '--nologo', '--filter', filter, '--logger', 'trx;LogFileName=pg-integration.trx', '--results-directory', trxDir],
      { cwd: copy, rw: [copy, home, res], env: { ...TOOL_ENV(home), HASM_TEST_RESULTS: trxDir, HASM_REQUIRE_PG_TESTS: '1', HASM_REQUIRE_PG_ROLE_TESTS: '1' } }) },
    { id: 'destroy-cluster', who: 'root', always: true, argv: [`${base}/scripts/test-pg/destroy-test-cluster.sh`], env: { HASM_TEST_ROOT: cluster } },
  ];
  const ctx = { pinBase: base, workerPaths: [src, cfg.worker_root], dataOnlyPaths: [copy, res, home] };
  for (const s of [...outer, ...inner]) assertRootStep(s, ctx);
  return { outer, inner, ctx, workers: auth.workers, cache, spec, filter, dirs: { copy, res, home, cluster } };
}

// ---- descriptor-based helper (python3): every directory is opened with O_NOFOLLOW|O_DIRECTORY relative to its parent descriptor, every file with O_NOFOLLOW and fstat on
// the descriptor; root never follows a link and never re-resolves a path (review M1). Modes: stats | copyout | rmtree.
const FDTOOL = `
import os, sys, json, stat, re, hashlib, shutil
NF = os.O_NOFOLLOW | getattr(os, 'O_CLOEXEC', 0)
def odir(name, dfd=None):
    return os.open(name, os.O_RDONLY | os.O_DIRECTORY | NF, dir_fd=dfd)
mode = sys.argv[1]
if mode == 'rmtree':
    assert shutil.rmtree.avoids_symlink_attacks
    shutil.rmtree(sys.argv[2], ignore_errors=False)
    print(json.dumps({'removed': True})); sys.exit(0)
if mode == 'stats':
    lim = json.loads(sys.argv[3]); st = {'files': 0, 'bytes': 0}
    def walk(fd, depth):
        if depth > 64: raise RuntimeError('too deep')
        for n in os.listdir(fd):
            s = os.stat(n, dir_fd=fd, follow_symlinks=False)
            st['files'] += 1
            if st['files'] > lim['max_files']: raise RuntimeError('max_files exceeded')
            if stat.S_ISDIR(s.st_mode):
                c = odir(n, fd)
                try: walk(c, depth + 1)
                finally: os.close(c)
            elif stat.S_ISREG(s.st_mode):
                st['bytes'] += s.st_size
                if st['bytes'] > lim['max_bytes']: raise RuntimeError('max_bytes exceeded')
    r = odir(sys.argv[2])
    try: walk(r, 0)
    finally: os.close(r)
    print(json.dumps(st)); sys.exit(0)
if mode == 'hashtree':
    out = {}
    def walk(fd, rel, depth):
        if depth > 32: raise RuntimeError('too deep')
        for n in sorted(os.listdir(fd)):
            r = rel + '/' + n if rel else n
            s = os.stat(n, dir_fd=fd, follow_symlinks=False)
            if s.st_uid != 0 or (s.st_mode & 0o022): raise RuntimeError('not root-owned or group/other writable: ' + r)
            if stat.S_ISDIR(s.st_mode):
                c = odir(n, fd)
                try: walk(c, r, depth + 1)
                finally: os.close(c)
            elif stat.S_ISREG(s.st_mode) and s.st_nlink == 1:
                f = os.open(n, os.O_RDONLY | NF, dir_fd=fd)
                try:
                    h = hashlib.sha256()
                    while True:
                        ch = os.read(f, 1 << 20)
                        if not ch: break
                        h.update(ch)
                    out[r] = h.hexdigest()
                finally: os.close(f)
            else: raise RuntimeError('refused entry (symlink, device, hard link): ' + r)
    r0 = odir(sys.argv[2])
    try: walk(r0, '', 0)
    finally: os.close(r0)
    print(json.dumps(out)); sys.exit(0)
if mode == 'copyout':
    src, root, rid, shard, lim, ext = sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5], json.loads(sys.argv[6]), set(json.loads(sys.argv[7]))
    NAME = re.compile(r'[A-Za-z0-9_.-]{1,64}'); RID = re.compile(r'RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}')
    if not RID.fullmatch(rid) or not NAME.fullmatch(shard) or shard in ('.', '..'): print(json.dumps({'error': 'rid or shard'})); sys.exit(17)
    pfd = odir(root); ps = os.fstat(pfd)
    if ps.st_uid != 0 or (ps.st_mode & 0o022): print(json.dumps({'error': 'results_root must be root-owned and not group/other writable'})); sys.exit(17)
    try: os.mkdir(rid, 0o700, dir_fd=pfd)                # one directory per reservation, one exclusive subdirectory per shard
    except FileExistsError: pass
    try: rfd = odir(rid, pfd)                              # O_NOFOLLOW|O_DIRECTORY: a planted symlink fails here
    except OSError: print(json.dumps({'error': 'results directory is not a plain directory'})); sys.exit(17)
    rs = os.fstat(rfd)
    if rs.st_uid != 0 or (rs.st_mode & 0o022): print(json.dumps({'error': 'results directory must be root-owned (planted entry)'})); sys.exit(17)
    try: os.mkdir(shard, 0o700, dir_fd=rfd)
    except FileExistsError: print(json.dumps({'error': 'results directory for this shard already exists (never reused)'})); sys.exit(17)
    dfd = odir(shard, rfd)
    rep = {'copied': [], 'refused': []}; total = [0]
    def walk(fd, rel, depth):
        for n in sorted(os.listdir(fd)):
            r = rel + '/' + n if rel else n
            if not NAME.fullmatch(n) or n in ('.', '..'): rep['refused'].append({'name': r, 'why': 'name not allowed'}); continue
            try: s = os.stat(n, dir_fd=fd, follow_symlinks=False)
            except OSError as e: rep['refused'].append({'name': r, 'why': 'stat failed'}); continue
            if stat.S_ISDIR(s.st_mode):
                if depth >= 3: rep['refused'].append({'name': r, 'why': 'too deep'}); continue
                try: c = odir(n, fd)
                except OSError: rep['refused'].append({'name': r, 'why': 'directory swapped or unreadable'}); continue
                try: walk(c, r, depth + 1)
                finally: os.close(c)
                continue
            if not stat.S_ISREG(s.st_mode) or s.st_nlink > 1: rep['refused'].append({'name': r, 'why': 'not a regular single-link file'}); continue
            if os.path.splitext(n)[1].lower() not in ext: rep['refused'].append({'name': r, 'why': 'extension not allowed'}); continue
            if len(rep['copied']) >= lim['max_result_files']: rep['refused'].append({'name': r, 'why': 'file count limit'}); continue
            try: f = os.open(n, os.O_RDONLY | NF | os.O_NONBLOCK, dir_fd=fd)
            except OSError: rep['refused'].append({'name': r, 'why': 'open refused'}); continue
            try:
                fs = os.fstat(f)
                if not stat.S_ISREG(fs.st_mode) or fs.st_nlink > 1: rep['refused'].append({'name': r, 'why': 'not a regular single-link file'}); continue
                if fs.st_size > lim['max_result_bytes'] or total[0] + fs.st_size > lim['max_result_total_bytes']: rep['refused'].append({'name': r, 'why': 'too large'}); continue
                buf = b''
                while len(buf) <= fs.st_size:
                    ch = os.read(f, 1 << 20)
                    if not ch: break
                    buf += ch
                if len(buf) > fs.st_size: rep['refused'].append({'name': r, 'why': 'grew while reading'}); continue
                out = os.open(r.replace('/', '__'), os.O_WRONLY | os.O_CREAT | os.O_EXCL | NF, 0o600, dir_fd=dfd)
                try: os.write(out, buf)
                finally: os.close(out)
                total[0] += len(buf)
                rep['copied'].append({'name': r, 'bytes': len(buf), 'sha256': hashlib.sha256(buf).hexdigest()})
            finally: os.close(f)
    s0 = odir(src)
    try: walk(s0, '', 0)
    finally: os.close(s0)
    print(json.dumps(rep)); sys.exit(0)
`;
function fdtool(args) {
  const r = spawnSync(PY, ['-I', '-c', FDTOOL, ...args], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin' }, maxBuffer: 64 * 1024 * 1024 });
  let o = null; try { o = JSON.parse((r.stdout || '').trim().split('\n').pop()); } catch (e) { o = null; }
  if (r.status === 17) throw refuse(`results copy-out refused: ${o && o.error}`);
  if (r.status !== 0) throw new BrokerError(3, `fd helper failed: ${(r.stderr || '').trim().split('\n').pop().slice(0, 200)}`);
  return o;
}
// Root copies results out by descriptor into results_root/<rid>, created exclusively (an existing or planted entry is refused).
function copyOutResults(src, resultsRoot, rid, shard, limits) { return fdtool(['copyout', src, resultsRoot, rid, shard, JSON.stringify(limits), JSON.stringify(RESULT_EXT)]); }
function treeStats(dir, limits) { try { return fdtool(['stats', dir, JSON.stringify(limits)]); } catch (e) { if (e.code === 3 && /exceeded/.test(e.message)) throw refuse(`LIMIT_EXCEEDED: ${e.message}`); throw e; } }
function removeTree(dir) { return fdtool(['rmtree', dir]); }

function runStep(step, io = {}) {
  if (step.internal === 'copyOutResults') return io.copyOut(step);
  if (step.internal === 'treeStats') return { status: 0, report: io.treeStats ? io.treeStats(step) : null };
  const env = step.who === 'unpriv' ? { ...(step.env || {}) } : { PATH: '/usr/bin:/bin', ...(step.env || {}) };
  if (step.pipe_to) {
    const a = spawnSync(step.argv[0], step.argv.slice(1), { cwd: step.cwd, env: step.env, maxBuffer: 1024 ** 3 });
    if (a.status !== 0) return { status: a.status };
    const b = spawnSync(step.pipe_to.argv[0], step.pipe_to.argv.slice(1), { input: a.stdout, env: step.pipe_to.env });
    return { status: b.status };
  }
  if (step.newroot) fs.mkdirSync(step.newroot, { recursive: true, mode: 0o755 });      // the (host side) mount point of the minimal root; each step mounts its own private tmpfs on it
  // wall-clock limit (review NEW2-L1): spawnSync kills the unshare process; --kill-child then kills the whole PID namespace, so a sleeping test cannot hold the drain or the cluster
  const t0 = Date.now();
  const r = spawnSync(step.argv[0], step.argv.slice(1), { cwd: step.cwd, env, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024, timeout: step.timeout_ms || undefined, killSignal: 'SIGKILL' });
  if (r.error && r.error.code === 'ETIMEDOUT') return { status: 124, stdout: r.stdout, stderr: `STEP_TIMEOUT: the host-side wall-clock backstop expired; the whole PID namespace was removed` };
  if (step.newroot && r.status === 137) {      // review R3-L5: 137 is a timeout ONLY when the in-namespace wall clock really expired; otherwise the step was killed (SIGKILL, OOM killer)
    const fired = step.timeout_s && (Date.now() - t0) >= step.timeout_s * 1000 - 250;
    return fired ? { status: 124, stdout: r.stdout, stderr: `STEP_TIMEOUT: the wall-clock limit of the step expired; the whole PID namespace was removed` } : { status: 137, stdout: r.stdout, stderr: `STEP_KILLED: the step was killed by SIGKILL (not a timeout)${r.stderr ? '\n' + r.stderr : ''}` };
  }
  return { status: r.status, stdout: r.stdout, stderr: r.stderr };
}

// Entry point used by the CLI. Returns {exit, summary}. Exit mapping (verifier contract section 5): refusal -> 17, workers disabled -> 19, internal error -> 3.
// In production cfgFile must be the INSTALLED root-owned config (no caller-selectable path); another file is possible only with HASM_SDK_ENV=test and test_mode in that file.
function execute(cfgFile, argv, env = process.env) {
  let runDir = null; let cfg = null;
  try {
    assertRoot();
    if (env.HASM_SDK_ENV !== 'test') { const inst = installedConfigPath(); if (!inst || path.resolve(cfgFile || '') !== inst) throw refuse('CONFIG_REFUSED: the boundary config is the installed root-owned file only (no caller-selected config)'); }
    cfg = loadBoundaryConfig(cfgFile, env);
    cfgGuard(cfg, env);
    assertConfigPaths(cfg);
    verifyUnprivAccount(cfg);
    assertWorkersEnabled(cfg);
    const req = validateArgs(argv);
    const auth = authorize(cfg, req);
    const pins = verifyPins(cfg.pin_root, auth.rsv.base_sha);
    runDir = fs.mkdtempSync(path.join(assertRootOwnedPath(cfg.work_root), 'run-'));
    fs.chmodSync(runDir, 0o711);
    const plan = buildPlan(cfg, req, auth, pins, runDir);
    const cleanup = () => { try { removeTree(runDir); } catch (e) { /* reported by the caller's next run */ } };
    if (cfg.dry_run) { const sum = { dry_run: true, run_dir: runDir, steps: [...plan.outer, ...plan.inner].map((s) => ({ id: s.id, who: s.who, argv: s.argv })) }; cleanup(); return { exit: 0, summary: sum }; }
    verifyCache(cfg, auth.rsv.base_sha);   // NEW-M2/NEW2-M1: the root-owned package cache must exist and match its root-owned manifest (unknown/changed package = refuse); the restore has no network
    const { runNamespaced } = require('./supervisor');
    const out = [];
    try {
      for (const s of plan.outer) {
        const r = runStep(s, { treeStats: (st) => treeStats(st.dir, cfg.limits) });
        out.push({ id: s.id, status: r.status });
        if (r.status !== 0) return { exit: 1, summary: { failed_step: s.id, steps: out } };
      }
      const ns = runNamespaced({ runDir, steps: plan.inner, runTimeoutS: cfg.limits.run_timeout_s });
      out.push(...ns.steps);
      const co = copyOutResults(plan.dirs.res, cfg.results_root, req.reservation_id, req.shard, cfg.limits);
      out.push({ id: 'copy-out-results', status: 0, copied: co.copied.length, refused: co.refused.length });
      // the exit code alone is never the verdict (a filter that matches nothing exits 0): TRX counters and, for a registry shard, the pinned check-shard decide
      const j = judgeShard({ testOk: ns.ok, resultDir: path.join(cfg.results_root, req.reservation_id, req.shard), spec: plan.spec, base: pins.base, baseSha: auth.rsv.base_sha, workDir: runDir, maxBytes: cfg.limits.max_result_bytes });
      return { exit: ns.ok && j.ok ? 0 : 1, summary: { verdict: j.verdict, counters: j.counters, check: j.check, results_dir: path.join(cfg.results_root, req.reservation_id, req.shard), steps: out, failed_step: ns.failed || undefined, NOT_VERIFIED: 'real PostgreSQL execution is verified only on the owner machine' } };
    } finally { cleanup(); }
  } catch (e) {
    if (runDir) { try { removeTree(runDir); } catch (x) { /* ignore */ } }
    if (e instanceof BrokerError) return { exit: e.code === 3 ? 3 : (e.code === 19 ? 19 : 17), summary: { refused: e.message } };
    return { exit: 3, summary: { error: e.message } };
  }
}
// The wrapper's own directory must be root-owned with no writable parents (it is deployed as an installed, pinned copy).
function cfgGuard(cfg, env) {
  if (cfg.self_dir_check === false) return;
  assertRootOwnedPath(__dirname);
}
// ADMIN step: creates the fixed-id unprivileged group and user (system-style, no login shell, no home, no sudo/wheel membership). Idempotent.
function ensureUnprivUser(cfg) {
  assertRoot();
  const u = cfg.unpriv; const sh = (a) => spawnSync(a[0], a.slice(1), { encoding: 'utf8' });
  if (sh(['/usr/bin/getent', 'group', String(u.gid)]).status !== 0) { const r = sh(['/usr/sbin/groupadd', '-g', String(u.gid), u.user]); if (r.status !== 0) throw refuse(`groupadd failed: ${r.stderr}`); }
  if (sh(['/usr/bin/getent', 'passwd', String(u.uid)]).status !== 0) { const r = sh(['/usr/sbin/useradd', '-u', String(u.uid), '-g', String(u.gid), '-M', '-N', '-s', '/usr/sbin/nologin', u.user]); if (r.status !== 0) throw refuse(`useradd failed: ${r.stderr}`); }
  return { user: u.user, uid: u.uid, gid: u.gid };
}

// ---- package cache of a pinned base (reviews NEW-M2, NEW2-M1) ----
// hashTree: sha256 of every file by descriptor walk (symlinks, devices and hard links refused). The cache `<pin_root>/<sha>.nuget` is root-owned (nobody else can write it) and has a
// root-owned manifest `<pin_root>/<sha>.nuget.manifest.json` written at prefetch time; EVERY worker restore first verifies the cache against it (unknown, changed or missing file = refuse).
function hashTree(dir) { return fdtool(['hashtree', dir]); }
function verifyCache(cfg, baseSha) {
  const root = assertRootOwnedPath(cfg.pin_root); const cache = assertRootOwnedPath(path.join(root, `${baseSha}.nuget`)); const mf = assertRootOwnedPath(path.join(root, `${baseSha}.nuget.manifest.json`));
  let m; try { m = JSON.parse(fs.readFileSync(mf, 'utf8')); } catch (e) { throw refuse('CACHE_MANIFEST_UNREADABLE'); }
  if (!m || m.schema !== 'hasm-local-sdk-cache-manifest/1' || m.base_sha !== baseSha || !m.files || typeof m.files !== 'object') throw refuse('CACHE_MANIFEST_INVALID');
  let now; try { now = hashTree(cache); } catch (e) { throw refuse(`CACHE_REFUSED: ${e.message}`); }
  for (const [f, h] of Object.entries(now)) { if (!(f in m.files)) throw refuse(`CACHE_UNKNOWN_FILE: ${f}`); if (m.files[f] !== h) throw refuse(`CACHE_CHANGED: ${f}`); }
  for (const f of Object.keys(m.files)) if (!(f in now)) throw refuse(`CACHE_MISSING_FILE: ${f}`);
  return { cache, files: Object.keys(now).length };
}
// ADMIN step: prepares the cache of a pinned base. It is the ONLY step with network access. The restore runs as its OWN dedicated uid (`prefetch_unpriv`) that never runs worker code and
// has no access to worker or run directories: root exports the base commit of a ROOT-OWNED clone into a root-owned READ-ONLY tree, the sandboxed step (prefetch uid, minimal root, seccomp)
// copies it into its own 0700 output directory and restores there (`--locked-mode` when the repo has lock files); then ROOT (the namespace is gone) hashes every package into the
// root-owned manifest and moves the packages to the root-owned cache. Hosts needed (NOT VERIFIED against the real hosts): api.nuget.org and its CDN.
function prefetchPlan(cfg, baseSha, tmp, cache, { locked = false, netPrivate = false } = {}) {
  const pu = cfg.prefetch_unpriv; const ro = path.join(tmp, 'base'); const out = path.join(tmp, 'out'); const home = path.join(out, 'home'); const pk = path.join(out, 'packages'); const src = path.join(out, 'src');
  const pcfg = { ...cfg, unpriv: pu };
  return { ro, out, home, packages: pk, src, cache, steps: [
    { id: 'restore-trusted-base', ...unprivArgv(pcfg, ['/bin/sh', '-c', 'cp -a "$1/." "$2/" && cd "$2" && exec dotnet restore src/backend/Hasm.slnx --nologo -v q "$3"', 'sh', ro, src, locked ? '--locked-mode' : '--force-evaluate'],
      { env: { ...TOOL_ENV(home), NUGET_PACKAGES: pk }, ro: [ro], rw: [out], net: netPrivate ? 'private' : undefined, dns: !netPrivate }) },
  ] };
}
// Builds the prefetch layout (also used by the tests to probe it as the worker uid): `base` = ROOT-OWNED read-only export of the base commit, `out` = 0700 owned by the DISTINCT prefetch uid.
function preparePrefetchTree(cfg, repo, baseSha, tmp, cache, { netPrivate = false } = {}) {
  const plan0 = prefetchPlan(cfg, baseSha, tmp, cache);
  fs.mkdirSync(plan0.ro, { mode: 0o755 });
  const ar = spawnSync('/usr/bin/git', ['-C', repo, '-c', 'core.fsmonitor=false', 'archive', '--format=tar', baseSha, 'src', 'tests'], { env: { PATH: '/usr/bin:/bin', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null' }, maxBuffer: 512 * 1024 * 1024 });
  if (ar.status !== 0) throw refuse(`git archive failed: ${String(ar.stderr).slice(0, 150)}`);
  const tx = spawnSync('/usr/bin/tar', ['-x', '--no-same-owner', '--no-same-permissions', '-C', plan0.ro], { input: ar.stdout, env: { PATH: '/usr/bin:/bin' } }); if (tx.status !== 0) throw new BrokerError(3, 'tar extract failed');
  spawnSync('/usr/bin/chown', ['-R', '0:0', plan0.ro]); spawnSync('/usr/bin/chmod', ['-R', 'go-w,a+rX', plan0.ro]);       // ROOT-OWNED, read-only for every other uid
  const locked = listFiles(plan0.ro).some((f) => /(^|\/)packages\.lock\.json$/.test(f));
  const plan = prefetchPlan(cfg, baseSha, tmp, cache, { locked, netPrivate }); plan.locked = locked;
  const mk = spawnSync('/usr/bin/install', ['-d', '-m', '0700', '-o', String(cfg.prefetch_unpriv.uid), '-g', String(cfg.prefetch_unpriv.gid), plan.out, plan.src, plan.home, plan.packages]); if (mk.status !== 0) throw new BrokerError(3, 'cannot create the prefetch directories');
  return plan;
}
function prefetch({ cfg, repo, baseSha, env = process.env, netPrivate = false }) {
  assertRoot(); if (!/^[0-9a-f]{40}$/.test(baseSha)) throw refuse('base_sha invalid');
  if (!cfg.prefetch_unpriv) throw refuse('prefetch_unpriv is not configured (a DISTINCT dedicated uid is required)');
  assertRootOwnedPath(repo); assertConfigPaths(cfg); verifyUnprivAccount(cfg); verifyAccount(cfg.prefetch_unpriv, 'prefetch'); 
  if (cfg.prefetch_unpriv.uid === cfg.unpriv.uid || cfg.prefetch_unpriv.gid === cfg.unpriv.gid) throw refuse('the prefetch uid/gid must differ from the worker uid/gid');
  const root = assertRootOwnedPath(cfg.pin_root); const cache = path.join(root, `${baseSha}.nuget`); const mf = path.join(root, `${baseSha}.nuget.manifest.json`);
  if (fs.existsSync(cache) || fs.existsSync(mf)) throw refuse(`${cache} exists; a prepared cache is never overwritten`);
  const tmp = fs.mkdtempSync(path.join(assertRootOwnedPath(cfg.work_root), 'prefetch-')); fs.chmodSync(tmp, 0o711);   // unlistable (0711) and its random name is unknown to anyone else
  try {
    const plan = preparePrefetchTree(cfg, repo, baseSha, tmp, cache, { netPrivate });
    for (const st of plan.steps) { const r = runStep(st, {}); if (r.status !== 0) throw new BrokerError(3, `${st.id} failed (exit ${r.status}): ${(String(r.stderr || '') + String(r.stdout || '')).slice(-300)}`); }
    // the namespace (and every process of the prefetch uid) is gone: root now fixes ownership, hashes EVERY file by descriptor walk and pins it in a root-owned manifest
    spawnSync('/usr/bin/chown', ['-R', '0:0', plan.packages]); spawnSync('/usr/bin/chmod', ['-R', 'go-w,a+rX', plan.packages]);
    const files = hashTree(plan.packages);
    fs.renameSync(plan.packages, cache);
    fs.writeFileSync(mf, JSON.stringify({ schema: 'hasm-local-sdk-cache-manifest/1', base_sha: baseSha, locked: plan.locked, created_at: new Date().toISOString(), files }), { mode: 0o644, flag: 'wx' });
    return { cache, manifest: mf, files: Object.keys(files).length, locked: plan.locked };
  } finally { try { removeTree(tmp); } catch (e) { /* ignore */ } }
}
module.exports = { shardSpec, filterForShard, shardTool, trxCounters, judgeShard, readResultTrx, SHARD_TOOL_FILES, TRX_RESULT_NAME, preparePrefetchTree, verifyAccount, verifyCache, hashTree, prefetchPlan, prefetch, ISOLATE_SCRIPT, ISOLATION_CHECK, DEFAULT_LIMITS, ensureUnprivUser, verifyUnprivAccount, assertConfigPaths, assertWorkersEnabled, installedConfigPath, runStep, loadBoundaryConfig, assertRootOwnedPath, assertRoot, hashRootFile, verifyPins, prepareBase, validateArgs, authorize, resolveWorktree, unprivArgv, assertRootStep, buildPlan, copyOutResults, treeStats, removeTree, execute, ROOT_BINARIES, UID_MIN, UID_MAX, TOOL_ENV };
