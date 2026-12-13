'use strict';
// Tests of the WSL preflight (install/preflight.js), the DNS rule of the prefetch sandbox (F-05), the --prefix account guard (F-14) and the root-clone helper (F-06).
// The preflight is tested against FAKE machines only (an injected `sys`): no account, package or file of this host is created or changed.
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const INST = path.join(REPO, 'scripts/ops/local-sdk/install');
const PF = require(path.join(INST, 'preflight.js'));
const SB = require('../pg-boundary/sandbox');
const B = require('../pg-boundary/boundary');
const IS_ROOT = process.getuid && process.getuid() === 0;

// a fake healthy WSL2 machine; `over` removes or replaces parts
const healthy = (over = {}) => {
  const files = { '/usr/bin/node': 1, '/usr/bin/dotnet': 1, '/usr/lib/postgresql/16/bin/initdb': 1, '/usr/lib/postgresql/16/bin/pg_ctl': 1, '/usr/lib/postgresql/16/bin/postgres': 1, '/usr/sbin/runuser': 1, '/usr/bin/unshare': 1, '/usr/bin/nsenter': 1, '/usr/bin/setpriv': 1, '/usr/bin/prlimit': 1,
    '/usr/bin/timeout': 1, '/usr/bin/tar': 1, '/usr/sbin/ip': 1, '/usr/bin/python3': 1, '/usr/bin/git': 1, '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe': 1, ...(over.files || {}) };
  for (const k of over.remove || []) delete files[k];
  const texts = { '/proc/sys/kernel/osrelease': '5.15.153.1-microsoft-standard-WSL2\n', '/proc/sys/user/max_user_namespaces': '15000\n', ...(over.texts || {}) };
  const out = { '/usr/bin/node -v': 'v18.19.1\n', '/usr/bin/dotnet --list-sdks': '10.0.100 [/usr/lib/dotnet/sdk]\n', '/usr/bin/python3 -V': 'Python 3.12.3\n', '/usr/bin/git --version': 'git version 2.43.0\n', '/usr/bin/getent passwd postgres': 'postgres:x:110:110::/var/lib/postgresql:/bin/bash\n', ...(over.out || {}) };
  return { exists: (p) => p in files, executable: (p) => p in files, read: (p) => (p in texts ? texts[p] : null), uid: () => (over.uid === undefined ? 0 : over.uid), env: over.env || { WSL_DISTRO_NAME: 'Ubuntu-24.04' },
    exec: (c, a) => { const k = [c, ...a].join(' '); return k in out ? { status: 0, stdout: out[k], stderr: '' } : { status: 1, stdout: '', stderr: 'no such' }; } };
};
const run = (sys, opts = {}) => PF.runChecks(sys, opts);
const by = (cs, id) => cs.find((c) => c.id === id);
const blockingIds = (cs, step) => PF.evaluate(cs, step).blocking.map((c) => c.id);

test('preflight: a healthy fake WSL2 machine passes every step', () => {
  const cs = run(healthy(), { distro: 'Ubuntu-24.04' });
  for (const st of Object.keys(PF.STEP)) if (st !== 'prefetch') assert.deepEqual(blockingIds(cs, st), [], st);
  assert.match(by(cs, 'wsl2').detail, /WSL2/); assert.ok(cs.every((c) => c.ok || c.severity !== 'required'));
});
test('preflight: every failing required check names the item and prints ONE exact single-line fix', () => {
  const cs = run(healthy({ remove: ['/usr/bin/node', '/usr/bin/dotnet', '/usr/lib/postgresql/16/bin/initdb', '/usr/sbin/runuser', '/usr/bin/unshare', '/usr/bin/python3', '/usr/bin/git', '/usr/bin/nsenter'], out: { '/usr/bin/getent passwd postgres': '' }, uid: 1000 }));
  const failed = cs.filter((c) => !c.ok && c.severity === 'required');
  for (const id of ['root', 'node', 'dotnet', 'postgres_binaries', 'postgres_account', 'runuser', 'tool_unshare', 'tool_nsenter', 'python3', 'git']) { const c = by(cs, id); assert.equal(c.ok, false, id); assert.ok(c.fix && !/\n/.test(c.fix), `${id}: one-line fix`); assert.ok(c.detail.length > 8, id); assert.ok(c.verify, `${id}: verify command`); }
  assert.match(by(cs, 'postgres_binaries').detail, /initdb/); assert.ok(failed.length >= 10);
  assert.ok(blockingIds(cs, 'validate').includes('dotnet')); assert.ok(blockingIds(cs, 'pg').includes('postgres_binaries'));
  assert.ok(!blockingIds(cs, 'install').includes('dotnet'), 'install does not need dotnet');
});
test('preflight: node older than the derived minimum, .NET 9 only and a dotnet outside /usr/bin are refused with the exact route', () => {
  let cs = run(healthy({ out: { '/usr/bin/node -v': 'v16.20.2\n' } })); assert.equal(by(cs, 'node').ok, false); assert.match(by(cs, 'node').fix, /apt-get install -y nodejs/);
  cs = run(healthy({ out: { '/usr/bin/node -v': 'v18.7.0\n' } })); assert.equal(by(cs, 'node').ok, false, '18.7 lacks test.after');
  cs = run(healthy({ out: { '/usr/bin/node -v': 'v22.1.0\n' } })); assert.equal(by(cs, 'node').ok, true);
  cs = run(healthy({ out: { '/usr/bin/dotnet --list-sdks': '9.0.100 [/usr/lib/dotnet/sdk]\n8.0.404 [/usr/lib/dotnet/sdk]\n' } })); assert.equal(by(cs, 'dotnet').ok, false); assert.match(by(cs, 'dotnet').fix, /dotnet-sdk-10\.0/); assert.match(by(cs, 'dotnet').fix, /ppa:dotnet\/backports/); assert.match(by(cs, 'dotnet').verify, /apt-cache policy dotnet-sdk-10\.0/);
  cs = run(healthy({ remove: ['/usr/bin/dotnet'], files: { '/usr/share/dotnet/dotnet': 1 } })); assert.equal(by(cs, 'dotnet').ok, false); assert.equal(by(cs, 'dotnet').fix, 'sudo ln -s /usr/share/dotnet/dotnet /usr/bin/dotnet');
});
test('preflight: WSL1 is refused, a non-WSL kernel is only advice, a wrong distro name is refused', () => {
  let cs = run(healthy({ texts: { '/proc/sys/kernel/osrelease': '4.4.0-19041-Microsoft\n' } })); assert.equal(by(cs, 'wsl2').ok, false); assert.equal(by(cs, 'wsl2').severity, 'required'); assert.match(by(cs, 'wsl2').fix, /wsl --set-version Ubuntu-24\.04 2/);
  cs = run(healthy({ texts: { '/proc/sys/kernel/osrelease': '6.8.0-45-generic\n' } })); assert.equal(by(cs, 'wsl2').ok, true);
  cs = run(healthy({ env: { WSL_DISTRO_NAME: 'Debian' } }), { distro: 'Ubuntu-24.04' }); assert.equal(by(cs, 'distro_name').ok, false);
});
test('preflight: the single kit distro REQUIRES interop and automount (F-07/F-08); a disabled setting fails with a fix that re-enables it', () => {
  const cs = run(healthy({ texts: { '/etc/wsl.conf': '[boot]\nsystemd=true\n[interop]\nenabled=false\nappendWindowsPath=false\n[automount]\nenabled = false\n' }, remove: ['/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe'] }));
  const c = by(cs, 'wsl_conf_interop_automount'); assert.equal(c.ok, false); assert.match(c.detail, /interop\.enabled/); assert.match(c.fix, /true/); assert.match(c.fix, /wsl --terminate/); assert.ok(!/\n/.test(c.fix));
  assert.equal(by(cs, 'interop_powershell').ok, false);
  const ok = run(healthy({ texts: { '/etc/wsl.conf': '[boot]\nsystemd=true\n[interop]\nappendWindowsPath=false\n' } })); assert.equal(by(ok, 'wsl_conf_interop_automount').ok, true); assert.equal(by(ok, 'systemd').ok, true);
  assert.deepEqual(PF.parseIni('[Interop]\nEnabled = False # x\n[automount]\nenabled=true'), { 'interop.enabled': 'false', 'automount.enabled': 'true' });
});
test('preflight: CRLF scripts of the source are found, a clean checkout passes (F-01)', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lspf-')); try {
    fs.mkdirSync(path.join(d, 'scripts/ops/local-sdk/install'), { recursive: true }); fs.mkdirSync(path.join(d, 'scripts/test-pg'), { recursive: true });
    fs.writeFileSync(path.join(d, 'scripts/ops/local-sdk/install/a.sh'), 'set -e\n');
    assert.equal(by(run(healthy(), { source: d }), 'line_endings').ok, true);
    fs.writeFileSync(path.join(d, 'scripts/test-pg/x.sh'), 'set -euo pipefail\r\n'); const c = by(run(healthy(), { source: d }), 'line_endings'); assert.equal(c.ok, false); assert.match(c.detail, /CRLF/); assert.ok(!/\n/.test(c.fix));
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});
test('preflight: the CLI exits 1 and prints fix lines when something blocks, JSON mode is parseable, unknown --for is refused', () => {
  const r = spawnSync(process.execPath, [path.join(INST, 'preflight.js'), '--for', 'prefetch', '--json', '--clone', '/nonexistent-clone-xyz'], { encoding: 'utf8' });
  const j = JSON.parse(r.stdout.trim()); assert.equal(j.schema, 'hasm-local-sdk-preflight/1'); assert.equal(r.status, j.ok ? 0 : 1); assert.ok(j.checks.find((c) => c.id === 'root_owned_clone' && !c.ok));
  assert.equal(r.status, 1);
  assert.equal(spawnSync(process.execPath, [path.join(INST, 'preflight.js'), '--for', 'bogus'], { encoding: 'utf8' }).status, 2);
  const h = PF.format(run(healthy({ remove: ['/usr/bin/node'] })), 'validate'); assert.match(h, /MISSING node:/); assert.match(h, /fix: sudo apt-get update && sudo apt-get install -y nodejs/); assert.match(h, /PREFLIGHT FAILED/);
});

// ------------------------------------------------------------- F-05: DNS only for the networked prefetch step
const cfg = () => ({ work_root: '/var/lib/hasm-sdk/work', unpriv: { uid: 59871, gid: 59871 }, prefetch_unpriv: { user: 'hasm-prefetch', uid: 59872, gid: 59872 } });
const dnsArg = (argv) => argv[argv.indexOf(SB.PROBE_PY) + 1];
test('F-05: a worker step never gets DNS; the prefetch step (host network) does; a private network namespace and DNS are mutually exclusive', () => {
  const w = B.unprivArgv(cfg(), ['/bin/true'], {}); assert.equal(dnsArg(w.argv), 'no');
  assert.equal(dnsArg(B.unprivArgv(cfg(), ['/bin/true'], { net: 'private', dns: false }).argv), 'no');
  const plan = B.prefetchPlan(cfg(), 'a'.repeat(40), '/tmp/x', '/tmp/c'); assert.equal(dnsArg(plan.steps[0].argv), 'yes');
  const priv = B.prefetchPlan(cfg(), 'a'.repeat(40), '/tmp/x', '/tmp/c', { netPrivate: true }); assert.equal(dnsArg(priv.steps[0].argv), 'no');
  assert.throws(() => SB.sandboxArgv(cfg(), ['/bin/true'], { net: 'private', dns: true, limits: { nproc: 1, nofile: 1, fsize_bytes: 1, cpu_s: 1 } }), /dns needs the host network/);
});
test('F-05: the isolation script writes `hosts: files dns` and copies resolv.conf ONLY when DNS=yes; resolv.conf is a copy (no bind of the host file)', () => {
  assert.match(SB.ISOLATE_SH, /DNS="\$\{15\}"; shift 15/);
  assert.match(SB.ISOLATE_SH, /if \[ "\$DNS" = yes \]; then[^\n]*hosts: files dns[^\n]*cat \/etc\/resolv\.conf > "\$NR\/etc\/resolv\.conf"/);
  assert.match(SB.ISOLATE_SH, /hosts: files\\n' > "\$NR\/etc\/nsswitch\.conf"/);   // the default stays files-only
  assert.ok(!/mount[^\n]*resolv\.conf/.test(SB.ISOLATE_SH), 'resolv.conf is never bind-mounted');
  assert.match(SB.ISOLATION_CHECK, /resolv\[\.\]conf/);
});

// ------------------------------------------------------------- F-14: --prefix must not create the production accounts
const rt = IS_ROOT ? test : (n) => test(n, { skip: 'NOT VERIFIED: needs root' });
const has = (db, k) => spawnSync('/usr/bin/getent', [db, k], { encoding: 'utf8' }).status === 0;
test('F-14: install-wsl.sh --prefix with the production account names is refused before anything is created, the explicit flag is the only way (fake account tools: runs everywhere, never touches a real account)', () => {
  const P = fs.mkdtempSync(path.join(os.tmpdir(), 'lspfx-')); try {
    // stub account tools first on PATH: `getent` finds nothing, every creating tool only logs. With the guard removed the script would call groupadd/useradd (logged here, NOT executed).
    const bin = path.join(P, 'bin'); fs.mkdirSync(bin); const log = path.join(P, 'calls.log');
    for (const t of ['groupadd', 'useradd', 'usermod', 'groupmod', 'userdel', 'groupdel', 'chown']) fs.writeFileSync(path.join(bin, t), `#!/bin/sh\necho "${t} $*" >> ${log}\nexit 0\n`, { mode: 0o755 });
    fs.writeFileSync(path.join(bin, 'getent'), '#!/bin/sh\nexit 2\n', { mode: 0o755 });
    fs.mkdirSync(path.join(P, 'kit')); fs.writeFileSync(path.join(P, 'kit', 'hasm_resource_policy.json'), '{}');
    const r = spawnSync('bash', [path.join(INST, 'install-wsl.sh'), '--source', REPO, '--kit-dir', path.join(P, 'kit'), '--prefix', path.join(P, 'root'), '--skip-user', '--no-preflight'], { encoding: 'utf8', env: { PATH: `${bin}:${process.env.PATH}`, HOME: P } });
    assert.notEqual(r.status, 0); assert.match(r.stderr, /--prefix does NOT relocate accounts/); assert.match(r.stderr, /allow-real-accounts-with-prefix/);
    assert.ok(!fs.existsSync(log), `no account tool was called: ${fs.existsSync(log) ? fs.readFileSync(log, 'utf8') : ''}`); assert.ok(!fs.existsSync(path.join(P, 'root')), 'nothing was created');
  } finally { fs.rmSync(P, { recursive: true, force: true }); }
});
test('preflight: a symlinked /usr/bin/dotnet style executable is accepted (real fs), node 24 passes (owner machine facts)', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lspl-')); try { fs.writeFileSync(path.join(d, 'real'), '#!/bin/sh\n', { mode: 0o755 }); fs.symlinkSync(path.join(d, 'real'), path.join(d, 'dotnet')); assert.equal(PF.realSys.executable(path.join(d, 'dotnet')), true); } finally { fs.rmSync(d, { recursive: true, force: true }); }
  const cs = run(healthy({ out: { '/usr/bin/node -v': 'v24.24.0\n', '/usr/bin/dotnet --list-sdks': '10.0.116 [/usr/lib/dotnet/sdk]\n' } })); assert.equal(by(cs, 'node').ok, true); assert.equal(by(cs, 'dotnet').ok, true);
});
test('F-14/F-15/F-12: the installer validates the policy before any change, runs the preflight first, refuses to reuse a foreign uid and prints the wsl --terminate line', () => {
  const s = fs.readFileSync(path.join(INST, 'install-wsl.sh'), 'utf8');
  assert.ok(s.indexOf('POLICY_ERR=') < s.indexOf('install -d -m 0755 -o root -g root "${P}/opt"'), 'policy validated before the first change');
  assert.ok(s.indexOf('preflight.js --for install') < s.indexOf('install -d -m 0755 -o root -g root "${P}/opt"'), 'preflight before the first change');
  assert.match(s, /refusing to reuse a foreign account as the broker/); assert.match(s, /wsl --terminate \$\{WSL_DISTRO_NAME:-Ubuntu-24\.04\}/);
  assert.ok(!/grep -qx "\$\{GROUP_N\}" \|\| STALE=yes/.test(s), 'the hint only for running sessions that lack the group (already a member: no hint)');
  assert.equal(spawnSync('bash', ['-n', path.join(INST, 'install-wsl.sh')]).status, 0);
});

// ------------------------------------------------------------- F-06: the root-clone helper
test('F-06: make-root-clone.sh has valid syntax, refuses non-root, drvfs targets and relative paths', () => {
  const f = path.join(INST, 'make-root-clone.sh'); assert.equal(spawnSync('bash', ['-n', f]).status, 0);
  assert.equal(spawnSync('bash', [f, '--bogus'], { encoding: 'utf8' }).status, 2);
  if (!IS_ROOT) assert.match(spawnSync('bash', [f], { encoding: 'utf8' }).stderr, /must run as root/);
  else { assert.match(spawnSync('bash', [f, '--to', '/mnt/c/x'], { encoding: 'utf8' }).stderr, /Linux file system/); assert.equal(spawnSync('bash', [f, '--to', 'rel'], { encoding: 'utf8' }).status, 2); }
});
rt('F-06: make-root-clone.sh creates a root-owned full clone of a (foreign-owned) repository and updates it again', () => {
  const D = fs.mkdtempSync(path.join(os.tmpdir(), 'lsclone-')); try {
    const src = path.join(D, 'src'); const g = (...a) => spawnSync('/usr/bin/git', ['-c', 'safe.directory=*', '-C', src, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { encoding: 'utf8' });
    fs.mkdirSync(src); g('init', '-q'); fs.writeFileSync(path.join(src, 'a.txt'), '1'); g('add', '.'); g('commit', '-q', '-m', 'one');
    spawnSync('/usr/bin/chown', ['-R', '1234:1234', src]);   // foreign owner: plain git as root would say "dubious ownership"
    const to = path.join(D, 'clone'); const f = path.join(INST, 'make-root-clone.sh');
    const r = spawnSync('bash', [f, '--from', src, '--to', to], { encoding: 'utf8' }); assert.equal(r.status, 0, r.stderr); assert.match(r.stdout, /OK: root \d+/);
    assert.equal(fs.statSync(to).uid, 0); const sha = spawnSync('/usr/bin/git', ['-C', to, '-c', 'safe.directory=' + to, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).stdout.trim(); assert.match(sha, /^[0-9a-f]{40}$/);
    fs.writeFileSync(path.join(src, 'b.txt'), '2'); g('add', '.'); g('commit', '-q', '-m', 'two');
    const r2 = spawnSync('bash', [f, '--from', src, '--to', to], { encoding: 'utf8' }); assert.equal(r2.status, 0, r2.stderr); assert.match(r2.stdout, /updated/);
  } finally { spawnSync('/usr/bin/chown', ['-R', '0:0', D]); fs.rmSync(D, { recursive: true, force: true }); }
});
