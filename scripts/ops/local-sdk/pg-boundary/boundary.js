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
const EXTRA_PINNED = ['tools/verify/pg-trx-check.js', '.github/workflows/backend.yml'];
const RESULT_EXT = ['.trx', '.log', '.txt', '.json', '.xml'];
// reserved dedicated range of the unprivileged test account (review H2); the installer default is 59871
const UID_MIN = 59000; const UID_MAX = 59999;
const CONFIG_REL = 'etc/hasm-sdk/pg-boundary.json';

const DEFAULT_LIMITS = { max_files: 200000, max_bytes: 4 * 1024 ** 3, max_result_bytes: 64 * 1024 ** 2, max_result_files: 50, max_result_total_bytes: 256 * 1024 ** 2, nproc: 4096, nofile: 8192, fsize_bytes: 4 * 1024 ** 3, cpu_s: 14400 };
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
  const known = ['schema', 'unpriv', 'pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir', 'broker_config', 'broker_uid', 'status_root', 'limits', 'test_mode', 'dry_run', 'self_dir_check'];
  for (const k of Object.keys(c)) if (!known.includes(k)) throw new BrokerError(3, `unknown boundary config key ${k}`);
  if (c.schema !== 'hasm-local-sdk-pg-boundary-config/1') throw new BrokerError(3, 'boundary config schema invalid');
  const u = c.unpriv || {};
  if (!Number.isInteger(u.uid) || !Number.isInteger(u.gid) || u.uid < 1000 || u.gid < 1000 || typeof u.user !== 'string' || !/^[a-z_][a-z0-9_-]{0,31}$/.test(u.user)) throw new BrokerError(3, 'unpriv needs user, uid >= 1000 and gid >= 1000 (never root, never a system account)');
  if (u.uid < UID_MIN || u.uid > UID_MAX || u.gid < UID_MIN || u.gid > UID_MAX) throw new BrokerError(3, `unpriv uid/gid must lie in the reserved range ${UID_MIN}-${UID_MAX} (a real user account is never used)`);
  for (const k of ['pin_root', 'work_root', 'worker_root', 'results_root', 'broker_state_dir', 'broker_config']) if (typeof c[k] !== 'string' || !path.isAbsolute(c[k])) throw new BrokerError(3, `${k} must be an absolute path`);
  if (c.broker_uid !== undefined && !(Number.isInteger(c.broker_uid) && c.broker_uid >= 1000)) throw new BrokerError(3, 'broker_uid must be an integer >= 1000');
  if (c.status_root !== undefined && !(typeof c.status_root === 'string' && path.isAbsolute(c.status_root))) throw new BrokerError(3, 'status_root must be an absolute path');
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
function verifyUnprivAccount(cfg) {
  const u = cfg.unpriv;
  const pw = sh(['/usr/bin/getent', 'passwd', String(u.uid)]);
  if (pw.status !== 0) throw refuse('unprivileged account does not exist');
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
// Review NEW-H2 (WSL2): every unprivileged step gets its OWN mount namespace in which, before any worker code runs, the WSL interop and Windows-drive paths are hidden
// (tmpfs over /run/WSL, /var/run/WSL, /mnt, /run/user, /media; an empty tmpfs over binfmt_misc so Windows executables cannot be started; private size-limited /tmp and
// /dev/shm; a fresh /proc for the PID namespace) and then a SELF-CHECK runs as the unprivileged uid: the step is refused (exit 97) if any interop path, Windows drive,
// interop socket, Windows executable (cmd.exe, powershell.exe, wsl.exe...) or a /mnt entry in PATH is still reachable. This script is a CONSTANT of the root-owned
// release; nothing in it is worker-controlled (the worker command only arrives as positional arguments after the limits).
const ISOLATE_SH = `set -eu
uid="$1"; gid="$2"; nproc="$3"; nofile="$4"; fsize="$5"; cpu="$6"; tmpmb="$7"; shift 7
mount --make-rprivate /
mount -t proc -o nosuid,nodev,noexec proc /proc
for d in /run/WSL /var/run/WSL /mnt /run/user /media; do
  if [ -d "$d" ] && [ ! -L "$d" ]; then mount -t tmpfs -o size=4k,mode=0555,nosuid,nodev,noexec tmpfs "$d"; fi
done
if [ -d /proc/sys/fs/binfmt_misc ]; then mount -t tmpfs -o size=4k,mode=0555,nosuid,nodev,noexec tmpfs /proc/sys/fs/binfmt_misc; fi
mount -t tmpfs -o "size=\${tmpmb}m,mode=1777,nosuid,nodev" tmpfs /tmp
if [ -d /dev/shm ]; then mount -t tmpfs -o "size=256m,mode=1777,nosuid,nodev" tmpfs /dev/shm; fi
PATH=/usr/bin:/bin:/usr/local/bin setpriv --reuid="$uid" --regid="$gid" --clear-groups --no-new-privs --inh-caps=-all --bounding-set=-all -- /bin/sh -c '@@CHECK@@' sh || { echo "ISOLATION_SELFCHECK_FAILED" >&2; exit 97; }
exec prlimit --nproc="$nproc" --nofile="$nofile" --fsize="$fsize" --cpu="$cpu" --core=0 -- setpriv --reuid="$uid" --regid="$gid" --clear-groups --no-new-privs --inh-caps=-all --bounding-set=-all -- "$@"`;
const ISOLATION_CHECK = `fail() { echo "isolation check failed: $1" >&2; exit 1; }
for d in /run/WSL /var/run/WSL /mnt/c /mnt/d /mnt/wsl /mnt/wslg /run/user /media; do
  if [ -e "$d" ]; then n=$(ls -A "$d" 2>/dev/null | wc -l); [ "$n" = 0 ] || fail "$d is visible"; fi
done
for s in /run/WSL/* /var/run/WSL/* /run/*_interop /tmp/*_interop; do [ -e "$s" ] && fail "interop socket $s reachable"; done
for c in cmd.exe powershell.exe wsl.exe pwsh.exe explorer.exe; do if command -v "$c" >/dev/null 2>&1; then fail "$c resolves"; fi; done
case ":$PATH:" in *:/mnt/*) fail "PATH contains /mnt";; esac
for b in WSLInterop WSLInterop-late; do [ ! -e "/proc/sys/fs/binfmt_misc/$b" ] || fail "binfmt $b visible"; done
exit 0`;
const ISOLATE_SCRIPT = ISOLATE_SH.split('@@CHECK@@').join(ISOLATION_CHECK.replace(/'/g, "'\\''"));
// The same self-check WITHOUT the hiding (negative control used by the owner self-check: on a WSL machine it must FAIL, proving the check can detect interop).
function unprivArgv(cfg, argv, { cwd, env, net } = {}) {
  const u = cfg.unpriv; const l = cfg.limits || DEFAULT_LIMITS;
  return {
    who: 'unpriv', cwd: cwd || '/', env: { PATH: '/usr/bin:/bin:/usr/local/bin', ...(env || {}) },
    argv: ['/usr/bin/unshare', '--mount', '--pid', '--fork', '--kill-child', ...(net === 'private' ? ['--net'] : []), '--', '/bin/sh', '-c', ISOLATE_SCRIPT, 'sh',
      String(u.uid), String(u.gid), String(l.nproc), String(l.nofile), String(l.fsize_bytes), String(l.cpu_s), String(l.tmp_mb || 1024), ...argv],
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
  const cache = path.join(cfg.pin_root, `${auth.rsv.base_sha}.nuget`);   // root-owned package cache prepared by `local-sdk-ctl prefetch` (trusted base code, the only step with network)
  const outer = [
    { id: 'mkdirs', who: 'root', argv: ['/usr/bin/install', '-d', '-m', '0700', '-o', String(cfg.unpriv.uid), '-g', String(cfg.unpriv.gid), copy, res, home] },
    // the worker tree is copied by the unprivileged uid in ONE step (bash pipefail); root never buffers or reads it
    { id: 'copy-tree-as-unpriv', ...unprivArgv(cfg, ['/bin/bash', '-c', 'set -o pipefail; tar -C "$1" --exclude=.git -cf - . | tar -C "$2" --no-same-owner --no-same-permissions -xf -', 'bash', src, copy], { env: { PATH: '/usr/bin:/bin' } }) },
    { id: 'limits-check', who: 'root', internal: 'treeStats', dir: copy },
    // NO NETWORK (review NEW-M2): the restore evaluates worker MSBuild code in its own EMPTY network namespace (nothing reachable, not even the host loopback) and takes its packages from the root-owned cache only
    { id: 'restore-as-unpriv', phase: 'restore', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'restore', 'src/backend/Hasm.slnx', '--source', cache, '--nologo', '-v', 'q'], { cwd: copy, env: TOOL_ENV(home), net: 'private' }) },
  ];
  const inner = [
    // root creates the cluster from the PINNED script inside the namespace; the supervisor brings lo up first and keeps the namespace alive until destroy
    { id: 'create-cluster', who: 'root', argv: [`${base}/scripts/test-pg/new-test-cluster.sh`], env: { HASM_TEST_ROOT: cluster } },
    { id: 'build-as-unpriv', phase: 'build', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'build', 'src/backend/Hasm.slnx', '-c', 'Release', '--no-restore', '--nologo', '-v', 'q'], { cwd: copy, env: TOOL_ENV(home) }) },
    { id: 'test-as-unpriv', phase: 'test', secrets: true, ...unprivArgv(cfg, ['/usr/bin/dotnet', 'test', 'tests/integration/Hasm.Database.IntegrationTests', '--no-build', '-c', 'Release', '--nologo', '--filter', `FullyQualifiedName~${req.shard}`, '--logger', 'trx;LogFileName=pg-integration.trx', '--results-directory', trxDir],
      { cwd: copy, env: { ...TOOL_ENV(home), HASM_TEST_RESULTS: trxDir, HASM_REQUIRE_PG_TESTS: '1', HASM_REQUIRE_PG_ROLE_TESTS: '1' } }) },
    { id: 'destroy-cluster', who: 'root', always: true, argv: [`${base}/scripts/test-pg/destroy-test-cluster.sh`], env: { HASM_TEST_ROOT: cluster } },
  ];
  const ctx = { pinBase: base, workerPaths: [src, cfg.worker_root], dataOnlyPaths: [copy, res, home] };
  for (const s of [...outer, ...inner]) assertRootStep(s, ctx);
  return { outer, inner, ctx, workers: auth.workers, cache, dirs: { copy, res, home, cluster } };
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
  const r = spawnSync(step.argv[0], step.argv.slice(1), { cwd: step.cwd, env, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 });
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
    assertRootOwnedPath(plan.cache);   // NEW-M2: the root-owned package cache must exist (prepared by `local-sdk-ctl prefetch`); the restore has no network
    const { runNamespaced } = require('./supervisor');
    const out = [];
    try {
      for (const s of plan.outer) {
        const r = runStep(s, { treeStats: (st) => treeStats(st.dir, cfg.limits) });
        out.push({ id: s.id, status: r.status });
        if (r.status !== 0) return { exit: 1, summary: { failed_step: s.id, steps: out } };
      }
      const ns = runNamespaced({ runDir, steps: plan.inner, cfg });
      out.push(...ns.steps);
      const co = copyOutResults(plan.dirs.res, cfg.results_root, req.reservation_id, req.shard, cfg.limits);
      out.push({ id: 'copy-out-results', status: 0, copied: co.copied.length, refused: co.refused.length });
      return { exit: ns.ok ? 0 : 1, summary: { steps: out, failed_step: ns.failed || undefined, NOT_VERIFIED: 'real PostgreSQL execution is verified only on the owner machine' } };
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

// ADMIN step (review NEW-M2): prepares the root-owned NuGet package cache of a pinned base. This is the ONLY step that has network access, and it runs TRUSTED code only: the
// base commit exported from a root-owned clone (never a worker tree), restored by the unprivileged uid in its isolated mount/PID namespace; afterwards the cache is made root-owned.
// Run by a human with `local-sdk-ctl prefetch --base-sha <sha> --repo <root-owned clone>`; hosts needed: api.nuget.org (+ its CDN) only. NOT VERIFIED against the real hosts.
function prefetchPlan(cfg, baseSha, tmp, cache) {
  const home = path.join(tmp, 'home'); const src = path.join(tmp, 'src'); const pk = path.join(tmp, 'packages');
  return { src, home, packages: pk, cache, steps: [
    { id: 'restore-trusted-base', ...unprivArgv(cfg, ['/usr/bin/dotnet', 'restore', 'src/backend/Hasm.slnx', '--nologo', '-v', 'q'], { cwd: src, env: { ...TOOL_ENV(home), NUGET_PACKAGES: pk } }) },   // network allowed: trusted code
  ] };
}
function prefetch({ cfg, repo, baseSha, env = process.env }) {
  assertRoot(); if (!/^[0-9a-f]{40}$/.test(baseSha)) throw refuse('base_sha invalid');
  assertRootOwnedPath(repo); assertConfigPaths(cfg); verifyUnprivAccount(cfg);
  const cache = path.join(assertRootOwnedPath(cfg.pin_root), `${baseSha}.nuget`); if (fs.existsSync(cache)) throw refuse(`${cache} exists; a prepared cache is never overwritten`);
  const tmp = fs.mkdtempSync(path.join(assertRootOwnedPath(cfg.work_root), 'prefetch-')); fs.chmodSync(tmp, 0o711);
  try {
    const plan = prefetchPlan(cfg, baseSha, tmp, cache);
    const mk = spawnSync('/usr/bin/install', ['-d', '-m', '0700', '-o', String(cfg.unpriv.uid), '-g', String(cfg.unpriv.gid), plan.src, plan.home, plan.packages]); if (mk.status !== 0) throw new BrokerError(3, 'cannot create the prefetch directories');
    const ar = spawnSync('/usr/bin/git', ['-C', repo, '-c', 'core.fsmonitor=false', 'archive', '--format=tar', baseSha, 'src', 'tests'], { env: { PATH: '/usr/bin:/bin', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null' }, maxBuffer: 512 * 1024 * 1024 });
    if (ar.status !== 0) throw refuse(`git archive failed: ${String(ar.stderr).slice(0, 150)}`);
    const tx = spawnSync('/usr/bin/tar', ['-x', '--no-same-owner', '--no-same-permissions', '-C', plan.src], { input: ar.stdout, env: { PATH: '/usr/bin:/bin' } }); if (tx.status !== 0) throw new BrokerError(3, 'tar extract failed');
    spawnSync('/usr/bin/chown', ['-R', `${cfg.unpriv.uid}:${cfg.unpriv.gid}`, plan.src]);
    for (const st of plan.steps) { const r = runStep(st, {}); if (r.status !== 0) throw new BrokerError(3, `${st.id} failed (exit ${r.status}): ${String(r.stderr || '').slice(-200)}`); }
    fs.renameSync(plan.packages, cache); spawnSync('/usr/bin/chown', ['-R', '0:0', cache]); spawnSync('/usr/bin/chmod', ['-R', 'go-w,a+rX', cache]);
    return { cache };
  } finally { try { removeTree(tmp); } catch (e) { /* ignore */ } }
}
module.exports = { prefetchPlan, prefetch, ISOLATE_SCRIPT, ISOLATION_CHECK, DEFAULT_LIMITS, ensureUnprivUser, verifyUnprivAccount, assertConfigPaths, assertWorkersEnabled, installedConfigPath, runStep, loadBoundaryConfig, assertRootOwnedPath, assertRoot, hashRootFile, verifyPins, prepareBase, validateArgs, authorize, resolveWorktree, unprivArgv, assertRootStep, buildPlan, copyOutResults, treeStats, removeTree, execute, ROOT_BINARIES, UID_MIN, UID_MAX, TOOL_ENV };
