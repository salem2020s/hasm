'use strict';
// Windows launcher hardening (owner requirements 2026-12-13): (A) ext4 placement, (B) single-instance lock, (C) cancellation propagation and cleanup of ONLY the run's own residue,
// (D) live progress, (E) PR 778 lows. Everything here runs REAL processes under flock in scratch directories; the Windows PowerShell parts are checked statically (NOT VERIFIED on Windows).
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawn, spawnSync } = require('child_process');
const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const INST = path.join(REPO, 'scripts/ops/local-sdk/install');
const GUARD = path.join(INST, 'run-guard.sh');
const CL = require('./cleanup');
const PF = require(path.join(INST, 'preflight.js'));
const PROG = require('./progress');
const IS_ROOT = process.getuid && process.getuid() === 0;
const scratch = (p) => fs.mkdtempSync(path.join(os.tmpdir(), p));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const alive = (pid) => { try { process.kill(pid, 0); } catch (e) { return false; } try { return !/^Z/.test(fs.readFileSync(`/proc/${pid}/stat`, 'utf8').split(') ')[1]); } catch (e) { return false; } };
async function until(fn, ms = 40000) { const t0 = Date.now(); while (Date.now() - t0 < ms) { const v = fn(); if (v) return v; await sleep(50); } return fn(); }
const guardEnv = (runDir, extra = {}) => ({ PATH: process.env.PATH, HASM_SDK_RUN_DIR: runDir, ...extra });
const startGuard = (runDir, args, cmd, opts = {}) => spawn('/usr/bin/bash', [GUARD, '--run-dir', runDir, ...args, '--', ...cmd], { env: guardEnv(runDir, opts.env), stdio: opts.stdio || ['ignore', 'pipe', 'pipe'], detached: false });
const collect = (c) => { c.out = ''; c.err = ''; if (c.stdout) c.stdout.on('data', (d) => { c.out += d; }); if (c.stderr) c.stderr.on('data', (d) => { c.err += d; }); c.done = new Promise((r) => c.on('close', (code, sig) => r({ code, sig }))); return c; };
const readPids = (f) => (fs.existsSync(f) ? fs.readFileSync(f, 'utf8').split('\n').filter(Boolean).map(Number) : []);
// a run with a process tree: bash -> sleep, a setsid'd grandchild, a `timeout` child (own process group), a nested subshell; every pid is written to <pf>
const TREE = (pf) => ['/usr/bin/bash', '-c', `echo $$ >> ${pf}; sleep 120 & echo $! >> ${pf}; setsid sleep 121 & echo $! >> ${pf}; timeout 122 sleep 123 & echo $! >> ${pf}; ( sleep 124 & echo $! >> ${pf}; wait ) & echo $! >> ${pf}; wait`];

// ------------------------------------------------------------------------------------------------ (B) single instance
test('lock (B): a second instance refuses AT ONCE naming the running instance (pid, kind, who, start); two real processes under flock', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
  const g1 = collect(startGuard(rd, ['--kind', 'validate', '--who', 'tester@box windows-pid 4242'], ['/usr/bin/bash', '-c', `echo $$ > ${pf}; exec sleep 120`]));
  assert.ok(await until(() => readPids(pf).length === 1), 'run started');
  const t0 = Date.now(); const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'install', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' });
  assert.equal(r.status, 75, r.stderr); assert.ok(Date.now() - t0 < 15000, 'refusal is immediate (bounded; a loaded machine is slow)');
  assert.match(r.stderr, /REFUSED: another HASM Local SDK run is active/); assert.match(r.stderr, new RegExp(`pid=${g1.pid}\\b`)); assert.match(r.stderr, /kind=validate/); assert.match(r.stderr, /by=tester@box windows-pid 4242/); assert.match(r.stderr, /started=\d{4}-\d\d-\d\dT/); assert.match(r.stderr, /guard-alive=yes/);
  g1.kill('SIGTERM'); const e = await g1.done; assert.equal(e.code, 143);
  assert.ok(await until(() => !alive(readPids(pf)[0])), 'the run of the first instance is gone');
  const r3 = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'install', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' }); assert.equal(r3.status, 0, r3.stderr);
  assert.ok(!fs.existsSync(path.join(rd, 'run.info')), 'the info file of a finished run is removed');
});
test('lock (B): stale lock recovery: a SIGKILLed guard whose descendant still runs keeps the lock (named as guard-alive=no); once the run is really gone the lock is free again', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
  const g1 = collect(startGuard(rd, ['--kind', 'validate', '--who', 'a'], ['/usr/bin/bash', '-c', `echo $$ > ${pf}; exec sleep 120`]));
  assert.ok(await until(() => readPids(pf).length === 1)); const child = readPids(pf)[0];
  const ex = new Promise((r) => g1.on('exit', r)); g1.kill('SIGKILL'); await ex;   // 'close' would wait for the pipes the surviving run still holds
  assert.ok(alive(child), 'SIGKILL of the guard cannot stop the run (documented limit)');
  const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'install', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' });
  assert.equal(r.status, 75); assert.match(r.stderr, /guard-alive=no/); assert.match(r.stderr, new RegExp(`pid=${g1.pid}\\b`));
  process.kill(child, 'SIGKILL'); assert.ok(await until(() => !alive(child)));
  const r2 = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'install', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' });
  assert.equal(r2.status, 0, r2.stderr); assert.match(r2.stderr, /recovered a stale lock \(previous holder pid \d+ is gone\)/);
});
test('guard (A): the run sees no /mnt entry in PATH (nothing is looked up on a Windows drive)', () => {
  const rd = scratch('lsgrd-'); const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'x', '--', '/usr/bin/bash', '-c', 'echo "$PATH"'], { env: { ...guardEnv(rd), PATH: `/mnt/c/Windows/System32:${process.env.PATH}:/mnt/c/Users/x/bin` }, encoding: 'utf8' });
  assert.equal(r.status, 0, r.stderr); assert.ok(!/\/mnt\//.test(r.stdout), r.stdout); assert.ok(r.stdout.includes(process.env.PATH.split(':')[0]));
});
test('lock (B): a symlinked lock file or run directory is refused', () => {
  const rd = scratch('lsgrd-'); fs.symlinkSync('/tmp/hasm-nonexistent-lock', path.join(rd, 'run.lock'));
  const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'x', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' }); assert.equal(r.status, 2); assert.match(r.stderr, /symlink/);
});

// ------------------------------------------------------------------------------------------------ (C) cancellation
for (const [sig, rc] of [['SIGTERM', 143], ['SIGINT', 130], ['SIGHUP', 129]]) {
  test(`cancel (C): ${sig} of the guard stops the whole run (incl. a setsid'd grandchild, a timeout group, nested subshells), removes the lock info, exit ${rc}`, async () => {
    const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
    const g = collect(startGuard(rd, ['--kind', 'validate', '--grace', '10'], TREE(pf)));
    assert.ok(await until(() => readPids(pf).length === 6), 'tree started: ' + fs.readFileSync(pf, 'utf8')); const pids = readPids(pf); for (const p of pids) assert.ok(alive(p), 'alive ' + p);
    g.kill(sig); const e = await g.done; assert.equal(e.code, rc, g.err);
    assert.ok(await until(() => pids.every((p) => !alive(p)), 40000), 'every descendant is gone: ' + pids.filter(alive).join(','));
    assert.ok(!fs.existsSync(path.join(rd, 'run.info'))); assert.match(g.err, new RegExp(`${sig} received`));
    const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'install', '--', '/usr/bin/true'], { env: guardEnv(rd), encoding: 'utf8' }); assert.equal(r.status, 0, 'the lock is free: ' + r.stderr);
  });
}
test('cancel (C): a run that ignores TERM is KILLed after --grace; nothing is left', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
  const g = collect(startGuard(rd, ['--kind', 'validate', '--grace', '2'], ['/usr/bin/bash', '-c', `trap '' TERM; echo $$ >> ${pf}; sleep 125 & echo $! >> ${pf}; wait`]));
  assert.ok(await until(() => readPids(pf).length === 2)); const pids = readPids(pf);
  g.kill('SIGTERM'); const e = await g.done; assert.equal(e.code, 143); assert.match(g.err, /ignored TERM for 2s: sending KILL/); assert.ok(await until(() => pids.every((p) => !alive(p)), 40000));
});
test('cancel (C): a daemonised orphan that left the session and lost its parent is found through the run marker in its environment (and stopped on cancellation)', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pid');
  const g = collect(startGuard(rd, ['--kind', 'validate', '--grace', '10'], ['/usr/bin/bash', '-c', `( setsid sleep 129 </dev/null >/dev/null 2>&1 & echo $! > ${pf} ); sleep 120`]));
  assert.ok(await until(() => readPids(pf).length === 1)); const orphan = readPids(pf)[0]; await sleep(300); assert.ok(alive(orphan));
  g.kill('SIGTERM'); const e = await g.done; assert.equal(e.code, 143); assert.ok(await until(() => !alive(orphan), 40000), 'the orphan is gone');
});
test('cancel (C): an orphan WITHOUT the marker (env -i, new session) that the tracker saw while its parent lived is still stopped at the end of the run', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pid');
  const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'validate', '--grace', '3', '--', '/usr/bin/bash', '-c', `env -i /usr/bin/setsid /usr/bin/sleep 130 </dev/null >/dev/null 2>&1 & echo $! > ${pf}; sleep 2.6`], { env: guardEnv(rd), encoding: 'utf8' });
  assert.equal(r.status, 0, r.stderr); assert.match(r.stderr, /stopping leftover processes of the run/); const o = readPids(pf)[0]; assert.ok(await until(() => !alive(o), 40000), 'orphan stopped');
});
test('cancel (C): stdin EOF (the Windows launcher died or closed the pipe) stops the run when --stdin-eof-kills is set, and only then', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
  const g = collect(startGuard(rd, ['--kind', 'validate', '--grace', '10', '--stdin-eof-kills'], TREE(pf), { stdio: ['pipe', 'pipe', 'pipe'] }));
  assert.ok(await until(() => readPids(pf).length === 6)); const pids = readPids(pf); await sleep(2500); assert.ok(pids.every(alive), 'an open pipe keeps the run alive');
  g.stdin.end(); const e = await g.done; assert.equal(e.code, 143, g.err); assert.match(g.err, /SIGTERM received/); assert.ok(await until(() => pids.every((p) => !alive(p)), 40000));
  const rd2 = scratch('lsgrd-'); const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd2, '--kind', 'validate', '--', '/usr/bin/bash', '-c', 'sleep 3; echo finished'], { env: guardEnv(rd2), encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  assert.equal(r.status, 0, 'without --stdin-eof-kills an EOF on stdin is irrelevant'); assert.match(r.stdout, /finished/);
});
test('cancel (C): the exit code and stdout of a normal run pass through; leftover daemonised processes of the run session are stopped at the end', async () => {
  const rd = scratch('lsgrd-'); const pf = path.join(rd, 'pids');
  const r = spawnSync('/usr/bin/bash', [GUARD, '--run-dir', rd, '--kind', 'validate', '--grace', '3', '--', '/usr/bin/bash', '-c', `(sleep 126 </dev/null >/dev/null 2>&1 & echo $! > ${pf}); echo out; exit 4`], { env: guardEnv(rd), encoding: 'utf8' });
  assert.equal(r.status, 4); assert.match(r.stdout, /^out$/m); assert.match(r.stderr, /stopping leftover processes of the run/); const p = readPids(pf)[0]; assert.ok(await until(() => !alive(p), 40000), 'straggler stopped');
});
test('cleanup (C): the run-end scrub removes ONLY the entries of dead runs from their ledgers; live runs, unlisted and foreign directories and out-of-range processes are untouched', async () => {
  const tmpRoot = scratch('lsroot-'); const varLib = scratch('lsvar-'); const keep = [];
  const mkRun = (name, owner, dirs, procs = []) => { const b = path.join(tmpRoot, name); fs.mkdirSync(b); fs.writeFileSync(path.join(b, 'owner.json'), JSON.stringify({ pid: owner.pid, start: owner.start, run: name, pre_accounts: [] })); fs.writeFileSync(path.join(b, 'fixture-ledger.jsonl'), dirs.map((d) => JSON.stringify({ dir: d })).join('\n') + '\n'); fs.writeFileSync(path.join(b, 'process-ledger.jsonl'), procs.map((x) => JSON.stringify(x)).join('\n') + '\n'); return b; };
  const mkDir = (n) => { const d = path.join(varLib, n); fs.mkdirSync(d); fs.writeFileSync(path.join(d, 'f'), 'x'); return d; };
  const liveProc = spawn('/usr/bin/sleep', ['127'], { stdio: 'ignore' }); const deadProc = spawn('/usr/bin/sleep', ['0.1'], { stdio: 'ignore' }); await new Promise((r) => deadProc.on('close', r));
  const liveInfo = CL.__procInfo ? null : null; const st = (pid) => Number(fs.readFileSync(`/proc/${pid}/stat`, 'utf8').split(') ')[1].split(' ')[19]);
  const deadStart = 1; const liveStart = st(liveProc.pid);
  const deadDir = mkDir('hasm-lsdk-dead1'); const liveDir = mkDir('hasm-lsdk-live1'); const foreignDir = mkDir('hasm-lsdk-other1'); const notFixture = mkDir('production-data');
  const outside = scratch('lsother-'); fs.writeFileSync(path.join(outside, 'precious'), 'x');   // NEVER name a real system path here: a mutant of the scrub would delete it
  const deadBase = mkRun('lsrun-dead', { pid: deadProc.pid, start: deadStart }, [deadDir, notFixture, outside], [{ pid: liveProc.pid, start: liveStart }]);
  const liveBase = mkRun('lsrun-live', { pid: liveProc.pid, start: liveStart }, [liveDir]);
  const r = CL.scrubStale({ tmpRoot, varLib, accounts: false });
  assert.deepEqual(r.dead_runs, ['lsrun-dead']); assert.equal(r.live_runs, 1); assert.deepEqual(r.dirs, [deadDir]);
  assert.ok(!fs.existsSync(deadDir) && !fs.existsSync(deadBase), 'the dead run\'s own fixture directory and base are removed');
  for (const d of [liveDir, foreignDir, notFixture, liveBase, outside]) assert.ok(fs.existsSync(d), d + ' is untouched');
  assert.ok(alive(liveProc.pid), 'a process outside the reserved uid range is never killed, even when a dead ledger names it'); assert.deepEqual(r.processes, []);
  liveProc.kill('SIGKILL');
  // end to end through the guard: the post-cleanup scrub runs after a cancelled run
  const rd = scratch('lsgrd-'); const dead2 = mkDir('hasm-lsdk-dead2'); mkRun('lsrun-dead2', { pid: deadProc.pid, start: deadStart }, [dead2]);
  const g = collect(startGuard(rd, ['--kind', 'validate', '--grace', '3', '--post-cleanup-js', path.join(__dirname, 'cleanup.js')], ['/usr/bin/sleep', '128'], { env: { LSDK_TMP_ROOT: tmpRoot, LSDK_VARLIB: varLib, LSDK_SCRUB_ACCOUNTS: '0' } }));
  await until(() => fs.existsSync(path.join(rd, 'run.info'))); g.kill('SIGTERM'); const e = await g.done; assert.equal(e.code, 143);
  assert.ok(!fs.existsSync(dead2), 'scrubbed after the cancelled run: ' + g.err); assert.ok(fs.existsSync(foreignDir) && fs.existsSync(notFixture));
});
test('cleanup (C): tmpguard writes the owner file the scrub relies on; a fresh scrub never removes this live run', () => {
  const o = JSON.parse(fs.readFileSync(path.join(process.env.LSDK_TMPGUARD, 'owner.json'), 'utf8')); assert.ok(alive(o.pid), 'the owner is the run root (this process, or the validation driver that started it)'); assert.ok(o.start > 0);
  // NEVER scrub the real temporary root from a test (a mutant of the scrub would delete the live runs of this and other sessions): a scratch root with a copy of this run's owner file
  const root = scratch('lsroot-'); const b = path.join(root, 'lsrun-self'); fs.mkdirSync(b); fs.copyFileSync(path.join(process.env.LSDK_TMPGUARD, 'owner.json'), path.join(b, 'owner.json'));
  const r = CL.scrubStale({ tmpRoot: root, varLib: scratch('lsvar-'), accounts: false }); assert.equal(r.live_runs, 1); assert.deepEqual(r.dead_runs, []); assert.ok(fs.existsSync(b)); assert.ok(fs.existsSync(process.env.LSDK_TMPGUARD));
});

// ------------------------------------------------------------------------------------------------ (D) progress
test('progress (D): line format, per-suite START/PASS with counts, and a heartbeat every N seconds while the driver is blocked', () => {
  assert.match(PROG.line('START verifier_tests', Date.now()), /^\[\d\d:\d\d:\d\d \+\d+s\] START verifier_tests\n$/);
  assert.equal(PROG.fmtDur(65000), '1m05s'); assert.equal(PROG.fmtDur(3725000), '1h02m05s'); assert.equal(PROG.fmtDur(4000), '4s');
  const script = `const P=require(${JSON.stringify(path.join(__dirname, 'progress.js'))}); require(${JSON.stringify(path.join(__dirname, 'tmpguard.js'))}); P.startHeartbeat(); P.start('suite_a'); Atomics.wait(new Int32Array(new SharedArrayBuffer(4)),0,0,5300); P.finish('suite_a','PASS',{pass:3,fail:0,skipped:0}); P.start('suite_b'); P.finish('suite_b','NOT_VERIFIED',{pass:1,fail:0,skipped:2});`;
  const r = spawnSync(process.execPath, ['-e', script], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_PROGRESS_HEARTBEAT_S: '1' } });
  const lines = r.stderr.split('\n').filter(Boolean); assert.ok(lines.every((l) => /^\[\d\d:\d\d:\d\d \+\S+\] /.test(l)), r.stderr);
  assert.match(lines[0], /\] START suite_a$/); assert.ok(lines.filter((l) => /still running: suite_a, elapsed \d+ s$/.test(l)).length >= 1, 'heartbeat lines: ' + r.stderr);
  assert.ok(lines.some((l) => /\] PASS suite_a \(pass 3, fail 0, skipped 0, \d+s\)$/.test(l))); assert.ok(lines.some((l) => /\] NOT_VERIFIED suite_b \(pass 1, fail 0, skipped 2, \d+s\)$/.test(l)));
  assert.equal(r.stdout, '', 'stdout stays reserved for the machine-readable summary');
});
test('progress (D): the driver announces every long suite and its verdict; the final summary and exit codes are unchanged', () => {
  const d = fs.readFileSync(path.join(__dirname, 'validate-driver.js'), 'utf8');
  assert.match(d, /gates\[name\] = \{ status, \.\.\.detail \}; PROGRESS\.finish\(name, status, detail\)/);
  for (const n of ['function nodeTests(name, files) {\n  PROGRESS.start(name);', 'function pythonTests(name, dir, mod) {\n  PROGRESS.start(name);', "PROGRESS.start('e2e_dry_run')", "PROGRESS.start('mutation_spot_checks')", 'PROGRESS.startHeartbeat()']) assert.ok(d.includes(n), n);
  assert.match(d, /process\.exitCode = overall === 'PASS' \? 0 : \(overall === 'FAIL' \? 1 : 4\)/); assert.match(d, /process\.stdout\.write\(JSON\.stringify\(summary\)/);
  const p = fs.readFileSync(path.join(__dirname, 'progress.js'), 'utf8'); assert.ok(!/stdout/.test(p.replace(/\/\/.*$/gm, '')), 'progress never writes stdout');
});

// ------------------------------------------------------------------------------------------------ (A) ext4 placement
const fakeSys = (types, over = {}) => ({ env: over.env || {}, read: (f) => (over.files || {})[f] || null,
  exec: (c, a) => { if (c === '/usr/bin/stat' && a[0] === '-f') { const d = a[a.length - 1]; let best = null; for (const k of Object.keys(types)) if ((d === k || d.startsWith(k.endsWith('/') ? k : k + '/')) && (!best || k.length > best.length)) best = k; return best ? { status: 0, stdout: types[best] + '\n', stderr: '' } : { status: 1, stdout: '', stderr: 'no' }; } return { status: 1, stdout: '', stderr: '' }; } });
test('workload_on_ext4 (A): ext4/tmpfs everywhere passes and reports the Windows-by-design allow-list with its reason', () => {
  const [ok, detail] = PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3', '/tmp': 'tmpfs' }), { source: '/var/lib/hasm-sdk/src/' + 'a'.repeat(40) });
  assert.equal(ok, true, detail); assert.match(detail, /\/mnt\/c\/HASM\/transfer \(stays on Windows by design/); assert.match(detail, /\/mnt\/c\/HASM\/AgentSDK \(stays on Windows by design/);
});
for (const bad of ['9p', 'drvfs', 'fuseblk', 'ntfs', 'v9fs', 'virtiofs']) {
  test(`workload_on_ext4 (A): a workload directory on ${bad} FAILS and is named (worker work root, NuGet cache, TMPDIR, data dirs)`, () => {
    for (const dir of ['/var/lib/hasm-sdk/work', '/var/lib/hasm-sdk/pins', '/tmp', '/var/lib/hasm-sdk/src', '/opt/hasm-sdk']) {
      const [ok, detail, fix] = PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3', [dir]: bad }), {}); assert.equal(ok, false, dir); assert.ok(detail.includes(`${dir} (`) && detail.includes(`is on ${bad}`), detail); assert.ok(fix && !/\n/.test(fix));
    }
  });
}
test('workload_on_ext4 (A): the source tree that is EXECUTED, TMPDIR and the boundary-config roots are checked; the Windows-by-design directories are never accepted AS a workload dir', () => {
  assert.equal(PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3' }), { source: '/mnt/c/HASM/Repository' })[0], false, 'code on the Windows drive is refused even when the fs type is unreadable');
  assert.equal(PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3', '/mnt/c': '9p' }), { source: '/mnt/c/HASM/Repository' })[1].includes('Repository'), true);
  assert.equal(PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3' }, { env: { TMPDIR: '/mnt/c/Temp/x' } }), {})[0], false, 'TMPDIR on /mnt');
  const cfg = JSON.stringify({ pin_root: '/mnt/c/HASM/transfer/pins', work_root: '/var/lib/hasm-sdk/work' });
  const [ok, detail] = PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3' }, { files: { '/etc/hasm-sdk/pg-boundary.json': cfg } }), {}); assert.equal(ok, false); assert.match(detail, /\/mnt\/c\/HASM\/transfer\/pins \(boundary config pin_root\)/);
  // the allow-listed transfer/kit dirs on 9p do not fail the check
  assert.equal(PF.workloadOnExt4(fakeSys({ '/': 'ext2/ext3', '/mnt/c': '9p' }), {})[0], true);
});
test('workload_on_ext4 (A): is a required check of install, validate, pg and prefetch and runs inside runChecks', () => {
  for (const st of ['install', 'validate', 'pg', 'prefetch']) assert.ok(PF.STEP[st].includes('workload_on_ext4'), st);
  const real = PF.runChecks(PF.realSys, {}); assert.ok(real.find((c) => c.id === 'workload_on_ext4'));
});
test('make-root-clone (A): one git clone/fetch of the Windows repo, then a root-owned ext4 worktree of the EXACT commit; other commits do not disturb it; bad input refused', { skip: IS_ROOT ? false : 'NOT VERIFIED: needs root' }, () => {
  const d = scratch('lsmrc-'); const src = path.join(d, 'win'); const g = (cwd, ...a) => spawnSync('/usr/bin/git', ['-c', 'user.email=t@t', '-c', 'user.name=t', '-c', 'commit.gpgsign=false', ...a], { cwd, encoding: 'utf8' });
  fs.mkdirSync(src); g(src, 'init', '-q'); fs.writeFileSync(path.join(src, 'a.txt'), 'one'); g(src, 'add', '.'); g(src, 'commit', '-qm', 'one'); const c1 = g(src, 'rev-parse', 'HEAD').stdout.trim();
  fs.writeFileSync(path.join(src, 'a.txt'), 'two'); g(src, 'commit', '-qam', 'two'); const c2 = g(src, 'rev-parse', 'HEAD').stdout.trim();
  const mrc = (...a) => spawnSync('/usr/bin/bash', [path.join(INST, 'make-root-clone.sh'), '--from', src, '--to', path.join(d, 'clone'), '--src-root', path.join(d, 'src'), ...a], { encoding: 'utf8' });
  const r1 = mrc('--worktree', c1); assert.equal(r1.status, 0, r1.stderr); assert.match(r1.stdout, new RegExp(`WORKTREE=${path.join(d, 'src', c1)}$`, 'm'));
  assert.equal(fs.readFileSync(path.join(d, 'src', c1, 'a.txt'), 'utf8'), 'one'); const r2 = mrc('--worktree', c2); assert.equal(r2.status, 0, r2.stderr);
  assert.equal(fs.readFileSync(path.join(d, 'src', c2, 'a.txt'), 'utf8'), 'two'); assert.equal(fs.readFileSync(path.join(d, 'src', c1, 'a.txt'), 'utf8'), 'one', 'the first commit is undisturbed');
  assert.match(mrc('--worktree', c1).stdout, /reusing /); const st = fs.statSync(path.join(d, 'src', c1, 'a.txt')); assert.equal(st.uid, 0); assert.equal(st.mode & 0o022, 0, 'not group/world writable');
  assert.notEqual(mrc('--worktree', 'abc').status, 0); assert.notEqual(mrc('--worktree', 'f'.repeat(40)).status, 0); assert.notEqual(mrc('--worktree', c1.toUpperCase()).status, 0);
  assert.notEqual(spawnSync('/usr/bin/bash', [path.join(INST, 'make-root-clone.sh'), '--from', src, '--to', path.join(d, 'c2'), '--src-root', '/mnt/c/x', '--worktree', c1], { encoding: 'utf8' }).status, 0);
  assert.notEqual(spawnSync('/usr/bin/bash', [path.join(INST, 'make-root-clone.sh'), '--from', src, '--to', '/mnt/c/clone', '--worktree', c1], { encoding: 'utf8' }).status, 0);
});
test('launchers (A,B,C,D): Install/Validate run EVERYTHING in WSL through Invoke-HasmGuarded from the ext4 worktree of an explicit commit; no code path executes from the Windows checkout', () => {
  const rd = (f) => fs.readFileSync(path.join(INST, f), 'utf8'); const strip = (t) => t.replace(/<#[\s\S]*?#>/g, '').replace(/^\s*#.*$/gm, '');
  for (const f of ['Install-HasmLocalSdk.ps1', 'Validate-HasmLocalSdk.ps1']) {
    const t = strip(rd(f)); assert.match(t, /\[string\]\$Commit = ''/); assert.match(t, /Get-SourceCommit \$Source \$Commit/); assert.match(t, /Enter-HasmLauncherLock \$Target '(install|validate)'/); assert.match(t, /finally \{ Exit-HasmLauncherLock \$launcherLock \}/);
    assert.match(t, /Invoke-HasmGuarded \$Distro '(install|validate)' \$srcWsl \$commitSha/); assert.match(t, /@SRC@\/scripts\/ops\/local-sdk/); assert.match(t, /-eq 75/);
    assert.ok(!/\$srcWsl\/scripts|"\$srcWsl|Invoke-Wsl[A-Za-z]* \$Distro 'root' @\('\/usr\/bin\/env', 'bash', "\$srcWsl/.test(t), f + ': nothing is executed through the Windows path');
  }
  const c = strip(rd('HasmSdkCommon.ps1')); const fn = /function Invoke-HasmGuarded[\s\S]*?\n\}/.exec(c)[0];
  for (const x of ["'--stdin-eof-kills'", "'--clone-from'", "'--commit'", "'--kind'", '-HoldStdin', 'ToBase64String', "'run-guard.sh', 'make-root-clone.sh'", '--boot-dir', '-replace "`r`n"']) assert.ok(fn.includes(x), x);
  assert.ok(!/\$here[^\n]*\/mnt\/|Invoke-Expression|iex /.test(fn)); assert.match(fn, /\/usr\/bin\/bash/);
  const n = strip(rd('HasmSdkNative.ps1')); assert.match(n, /\[switch\]\$HoldStdin/); assert.match(n, /RedirectStandardInput = \$true/); assert.match(n, /\} finally \{[\s\S]*StandardInput\.Close\(\)[\s\S]*Kill\(\)/); assert.match(n, /Invoke-NativeCapture 'wsl\.exe' \$a -Live:\$Live -HoldStdin:\$HoldStdin/);
  const l = /function Enter-HasmLauncherLock[\s\S]*?\n\}/.exec(c)[0]; assert.match(l, /FileShare\]::Read/); assert.match(l, /REFUSED: another HASM Local SDK launcher is running/); assert.match(l, /return , \$fs/);
  // pure ASCII (Windows PowerShell 5.1 reads BOM-less files in the ANSI code page) and LF-only guard scripts
  for (const f of ['HasmSdkCommon.ps1', 'HasmSdkNative.ps1', 'Install-HasmLocalSdk.ps1', 'Validate-HasmLocalSdk.ps1', 'run-guard.sh', 'make-root-clone.sh']) { const b = fs.readFileSync(path.join(INST, f)); assert.ok(![...b].some((x) => x > 127), f + ' is not pure ASCII'); if (f.endsWith('.sh')) assert.ok(!b.includes(13), f + ' has CR'); }
  assert.ok(!/return @\(|return \$[A-Za-z]+\s*$/m.test(/function Get-SourceCommit[\s\S]*?\n\}/.exec(c)[0]), 'Get-SourceCommit returns one scalar string');
});
test('guard script is the only thing the launchers pass: its text has no network use, no eval and fixed absolute tool paths', () => {
  const t = fs.readFileSync(GUARD, 'utf8').replace(/^\s*#.*$/gm, ''); assert.ok(!/\beval\b|curl|wget|\bnc\b|pkill|killall|pgrep/.test(t), 'no process-name kills, no eval, no network'); assert.match(t, /\/usr\/bin\/flock -n 9/); assert.match(t, /setsid/);
});

// ------------------------------------------------------------------------------------------------ (E) PR 778 lows (dynamic part with pwsh when available)
const PWSH = process.env.HASM_PWSH || spawnSync('sh', ['-c', 'command -v pwsh']).stdout.toString().trim();
// dev/CI only (never registered in the kit profile, where a skip would be a FAIL)
if (process.env.HASM_SDK_PROFILE !== 'windows-wsl-kit') test('owner-only DACL (E, L1): Compare-OwnerOnlySddl flags every extra ACE (conditional, deny, read-only, duplicate), missing ACEs and a non-protected DACL', { skip: PWSH ? false : 'NOT VERIFIED: pwsh is not available here' }, () => {
  const r = spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', path.join(__dirname, 'ps', 'OwnerOnlySddl.ps1'), '-CommonPath', path.join(INST, 'HasmSdkCommon.ps1')], { encoding: 'utf8', timeout: 120000 });
  assert.equal(r.status, 0, r.stdout + r.stderr); const pass = r.stdout.split('\n').filter((x) => / PASS /.test(x)).length; assert.ok(pass >= 13, r.stdout);
});
if (process.env.HASM_SDK_PROFILE !== 'windows-wsl-kit') test('cancellation (C): a launcher that keeps the child stdin open (-HoldStdin) makes the death of the launcher visible to the child as EOF; a normal run is unaffected (pwsh 7 on Linux; wsl.exe relay NOT VERIFIED)', { skip: PWSH ? false : 'NOT VERIFIED: pwsh is not available here' }, async () => {
  const d = scratch('lshold-'); const mark = path.join(d, 'eof-seen'); const pidf = path.join(d, 'pid'); const NATIVE = path.join(INST, 'HasmSdkNative.ps1');
  const ok = spawnSync(PWSH, ['-NoProfile', '-NonInteractive', '-Command', `. '${NATIVE}'; $r = Invoke-NativeCapture '/usr/bin/bash' @('-c', 'echo line1; echo err1 >&2; exit 3') -Live -HoldStdin; Write-Output ('EXIT=' + $r.ExitCode + ' OUT=' + ($r.Out -join ',') + ' ERR=' + ($r.Err -join ','))`], { encoding: 'utf8', timeout: 60000 });
  assert.match(ok.stdout, /EXIT=3 OUT=line1 ERR=err1/, ok.stdout + ok.stderr);
  const p = spawn(PWSH, ['-NoProfile', '-NonInteractive', '-Command', `. '${NATIVE}'; Invoke-NativeCapture '/usr/bin/bash' @('-c', 'echo $$ > ${pidf}; cat > /dev/null; echo eof > ${mark}') -Live -HoldStdin | Out-Null`], { stdio: 'ignore' });
  assert.ok(await until(() => fs.existsSync(pidf), 30000), 'child started'); await sleep(500); assert.ok(!fs.existsSync(mark), 'an open stdin keeps the child waiting');
  p.kill('SIGKILL'); assert.ok(await until(() => fs.existsSync(mark), 15000), 'the child saw EOF after the launcher was killed');
});
