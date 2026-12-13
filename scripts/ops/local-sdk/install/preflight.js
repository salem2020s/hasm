#!/usr/bin/env node
'use strict';
// WSL-side PREFLIGHT of the Local SDK (read-only: it only inspects, never installs or changes anything).
//   node preflight.js [--source <checkout>] [--clone <root-owned clone>] [--distro Ubuntu-24.04] [--json] [--for install|validate|pg|prefetch]
// Every failing check names the missing item and prints ONE exact bash line that fixes it. Exit 0 = nothing required is missing, 1 = a required item is missing.
// Severity: `required` (blocks the step named in `for`), `advice` (never fails; informational). Native WSL2 facts are NOT VERIFIED unless the owner runs it there.
// The checks are pure functions of an injectable `sys` object so the tests can fake a whole machine (no account, package or file of this host is touched by the tests).
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

// Minimum versions DERIVED from the code: node:test with test.after/describe hooks and `node --test <files>` (Node >= 18.8), fs.cpSync (>= 16.7), `fetch` is not used.
// Ubuntu 24.04 ships Node 18.19. The .NET target is net10.0 (Directory.Build / backend.yml `10.0.x`). python3 >= 3.8 (ctypes seccomp helper, os.closerange). git >= 2.32 (hardening flags).
const MIN = { node: [18, 8], python3: [3, 8], git: [2, 32], dotnet: 10, postgres: 16 };
const PG_BIN = process.env.HASM_PG_BIN || '/usr/lib/postgresql/16/bin';
const APT = 'sudo apt-get update && sudo apt-get install -y';
const DOTNET_FIX = 'sudo add-apt-repository -y ppa:dotnet/backports && sudo apt-get update && sudo apt-get install -y dotnet-sdk-10.0 && sudo ln -sf "$(dirname "$(readlink -f "$(command -v dotnet)")")/dotnet" /usr/bin/dotnet';
// NOT VERIFIED natively: Ubuntu 24.04 own archive has .NET 8 and 9 only; .NET 10 availability through ppa:dotnet/backports (Canonical) must be confirmed with: apt-cache policy dotnet-sdk-10.0
const DOTNET_VERIFY = 'apt-cache policy dotnet-sdk-10.0 | head -3; /usr/bin/dotnet --list-sdks';

const realSys = {
  exists: (p) => { try { fs.accessSync(p); return true; } catch (e) { return false; } },
  executable: (p) => { try { fs.accessSync(p, fs.constants.X_OK); return fs.statSync(p).isFile(); } catch (e) { return false; } },
  read: (p) => { try { return fs.readFileSync(p, 'utf8'); } catch (e) { return null; } },
  exec: (cmd, args) => { const r = spawnSync(cmd, args, { encoding: 'utf8', timeout: 20000, env: { PATH: '/usr/sbin:/usr/bin:/sbin:/bin', LC_ALL: 'C' } }); return { status: r.error ? 127 : r.status, stdout: r.stdout || '', stderr: r.stderr || '' }; },
  uid: () => (process.getuid ? process.getuid() : -1),
  env: process.env,
};
const ver = (s) => { const m = /(\d+)\.(\d+)(?:\.(\d+))?/.exec(String(s)); return m ? [Number(m[1]), Number(m[2]), Number(m[3] || 0)] : null; };
const ge = (a, b) => a && (a[0] > b[0] || (a[0] === b[0] && a[1] >= b[1]));

function parseIni(text) {   // wsl.conf: [section] key=value; keys are matched case-insensitively
  const kv = {}; let sec = '';
  for (const l of String(text || '').split(/\r?\n/)) {
    const m = /^\s*\[([^\]]+)\]\s*$/.exec(l); if (m) { sec = m[1].trim().toLowerCase(); continue; }
    const q = /^\s*([A-Za-z]+)\s*=\s*([^#;\s]+)/.exec(l); if (q && sec) kv[`${sec}.${q[1].toLowerCase()}`] = q[2].toLowerCase();
  }
  return kv;
}

function runChecks(sys = realSys, opts = {}) {
  const out = []; const add = (id, ok, detail, fix = '', severity = 'required', verify = '') => out.push({ id, ok: !!ok, severity, detail: String(detail), fix: ok ? '' : fix, verify });
  const first = (...ps) => ps.find((p) => sys.executable(p));
  // root
  add('root', sys.uid() === 0, sys.uid() === 0 ? 'running as root' : 'not running as root (the installer, validate and the boundary need root)', 'sudo -i  # or: wsl -d Ubuntu-24.04 -u root', 'required', 'id -u');
  // node: the SYSTEM node (root's non-login PATH via `wsl --exec /usr/bin/env node` never sees nvm or ~/.local)
  const nodeBin = first('/usr/bin/node', '/usr/local/bin/node');
  if (!nodeBin) add('node', false, 'MISSING: /usr/bin/node (system node; nvm or ~/.local installs are invisible to `wsl --exec`)', `${APT} nodejs`, 'required', '/usr/bin/env node -v');
  else { const r = sys.exec(nodeBin, ['-v']); const v = ver(r.stdout); add('node', ge(v, MIN.node), `${nodeBin} ${r.stdout.trim() || 'version unreadable'} (need >= ${MIN.node.join('.')}; Ubuntu 24.04 apt gives 18.19)`, `${APT} nodejs`, 'required', '/usr/bin/env node -v'); }
  // dotnet 10 at the fixed path /usr/bin/dotnet (inside the sandbox only /usr /bin /lib exist: a $HOME or /opt install is invisible)
  if (!sys.executable('/usr/bin/dotnet')) {
    const alt = first('/usr/lib/dotnet/dotnet', '/usr/share/dotnet/dotnet');
    add('dotnet', false, `MISSING: /usr/bin/dotnet${alt ? ` (a dotnet exists at ${alt}: link it)` : ' (no .NET SDK found; the repository targets net10.0)'}`, alt ? `sudo ln -s ${alt} /usr/bin/dotnet` : DOTNET_FIX, 'required', DOTNET_VERIFY);
  } else {
    const r = sys.exec('/usr/bin/dotnet', ['--list-sdks']); const major = r.stdout.split('\n').map((l) => ver(l)).filter(Boolean).map((v) => v[0]);
    add('dotnet', major.includes(MIN.dotnet), major.length ? `/usr/bin/dotnet SDKs: ${r.stdout.trim().replace(/\s*\[[^\]]*\]/g, '').split('\n').join(', ')} (need a ${MIN.dotnet}.x SDK)` : `/usr/bin/dotnet lists no SDK (a runtime only?) ${r.stderr.trim().slice(0, 80)}`, DOTNET_FIX, 'required', DOTNET_VERIFY);
  }
  // PostgreSQL 16 server binaries, the `postgres` account, runuser (needed by the first real pg shard, LS-001; not by install)
  const pgMissing = ['initdb', 'pg_ctl', 'postgres'].filter((b) => !sys.executable(`${PG_BIN}/${b}`));
  add('postgres_binaries', !pgMissing.length, pgMissing.length ? `MISSING in ${PG_BIN}: ${pgMissing.join(', ')}` : `${PG_BIN}/{initdb,pg_ctl,postgres} present`, `${APT} postgresql-16`, 'required', `ls ${PG_BIN}/initdb ${PG_BIN}/pg_ctl ${PG_BIN}/postgres`);
  const pgu = sys.exec('/usr/bin/getent', ['passwd', 'postgres']);
  add('postgres_account', pgu.status === 0 && pgu.stdout.trim() !== '', pgu.status === 0 ? 'account `postgres` exists' : 'MISSING: account `postgres` (created by the postgresql-16 package; the cluster runs through `runuser -u postgres`)', `${APT} postgresql-16`, 'required', 'id postgres');
  add('runuser', !!first('/usr/sbin/runuser', '/usr/bin/runuser', '/sbin/runuser'), first('/usr/sbin/runuser', '/usr/bin/runuser', '/sbin/runuser') || 'MISSING: runuser (util-linux)', `${APT} util-linux`, 'required', 'command -v runuser');
  // namespace and sandbox tools (fixed absolute paths in the code)
  for (const [bin, pkg, paths] of [['unshare', 'util-linux', ['/usr/bin/unshare']], ['nsenter', 'util-linux', ['/usr/bin/nsenter']], ['setpriv', 'util-linux', ['/usr/bin/setpriv']], ['prlimit', 'util-linux', ['/usr/bin/prlimit']], ['timeout', 'coreutils', ['/usr/bin/timeout']], ['tar', 'tar', ['/usr/bin/tar']], ['ip', 'iproute2', ['/usr/sbin/ip', '/usr/bin/ip', '/sbin/ip', '/bin/ip']]]) {
    const f = first(...paths); add(`tool_${bin}`, !!f, f || `MISSING: ${paths[0]}`, `${APT} ${pkg}`, bin === 'ip' ? 'advice' : 'required', `ls ${paths[0]}`);
  }
  // user namespaces (the boundary itself is created by root and does not need them; they are denied to workers by seccomp: advice only)
  const un = sys.read('/proc/sys/user/max_user_namespaces');
  add('user_namespaces', un === null ? true : Number(String(un).trim()) > 0, un === null ? 'not readable (kernel without the sysctl)' : `max_user_namespaces=${String(un).trim()}`, "echo 'user.max_user_namespaces=15000' | sudo tee /etc/sysctl.d/99-hasm-userns.conf && sudo sysctl --system", 'advice', 'cat /proc/sys/user/max_user_namespaces');
  // python3 (admission listener, seccomp helper, descriptor-walk copy-out): fixed /usr/bin/python3
  if (!sys.executable('/usr/bin/python3')) add('python3', false, 'MISSING: /usr/bin/python3', `${APT} python3`, 'required', '/usr/bin/python3 -V');
  else { const r = sys.exec('/usr/bin/python3', ['-V']); const v = ver(r.stdout + r.stderr); add('python3', ge(v, MIN.python3), `${(r.stdout + r.stderr).trim()} (need >= ${MIN.python3.join('.')})`, `${APT} python3`, 'required', '/usr/bin/python3 -V'); }
  if (!sys.executable('/usr/bin/git')) add('git', false, 'MISSING: /usr/bin/git', `${APT} git`, 'required', '/usr/bin/git --version');
  else { const r = sys.exec('/usr/bin/git', ['--version']); add('git', ge(ver(r.stdout), MIN.git), `${r.stdout.trim()} (need >= ${MIN.git.join('.')})`, `${APT} git`, 'required', '/usr/bin/git --version'); }
  // WSL2 kernel and distro (F-16): osrelease of a WSL2 kernel contains `microsoft-standard-WSL2`; WSL1 reports `Microsoft`
  const osr = (sys.read('/proc/sys/kernel/osrelease') || '').trim(); const dn = sys.env.WSL_DISTRO_NAME || '';
  const wsl2 = /WSL2/i.test(osr); const wsl1 = /microsoft/i.test(osr) && !wsl2;
  add('wsl2', wsl2 || (!wsl1 && !osr.toLowerCase().includes('microsoft')), wsl2 ? `WSL2 kernel ${osr}${dn ? `, distro ${dn}` : ''}` : (wsl1 ? `WSL1 kernel ${osr}: namespaces and seccomp need WSL2` : `not WSL (kernel ${osr || 'unknown'}): the owner machine runs WSL2; fine for the Linux CI profile`),
    `powershell.exe -NoProfile -Command "wsl --set-version ${opts.distro || 'Ubuntu-24.04'} 2"`, wsl1 ? 'required' : 'advice', 'uname -r; echo "$WSL_DISTRO_NAME"');
  if (opts.distro && dn) add('distro_name', dn === opts.distro, `running in distro ${dn}, expected ${opts.distro}`, `wsl -l -v   # PowerShell: pick the right name for -Distro / wsl_distribution`, 'required', 'echo "$WSL_DISTRO_NAME"');
  // wsl.conf: the kit profile REQUIRES interop and automount ON on this single distro (the broker starts powershell.exe adapters via interop; the kit and repo live under /mnt/c).
  // The containment of the unprivileged uid does NOT rely on wsl.conf (minimal root + seccomp); `interop/automount enabled=false` is advice for a SEPARATE worker distro only.
  const wc = sys.read('/etc/wsl.conf'); const kv = parseIni(wc); const sysd = kv['boot.systemd'];
  const offs = ['interop.enabled', 'automount.enabled'].filter((k) => kv[k] === 'false');
  add('wsl_conf_interop_automount', !offs.length, offs.length ? `/etc/wsl.conf disables ${offs.join(', ')}; this single distro needs both enabled (the Windows mutex/sampler adapters run through interop; the kit lives under /mnt/c)` : (wc === null ? 'no /etc/wsl.conf: interop and automount are at their defaults (enabled), as required' : 'interop and automount are not disabled, as required'),
    "sudo sed -i -E '/^\\[(interop|automount)\\]/,/^\\[/ s/^([[:space:]]*enabled[[:space:]]*=[[:space:]]*)false/\\1true/' /etc/wsl.conf && echo 'now run in PowerShell: wsl --terminate " + (opts.distro || 'Ubuntu-24.04') + "'", 'required', 'cat /etc/wsl.conf');
  add('systemd', true, `systemd=${sysd || 'not set'} (not required: the service is a plain process started by Start-HasmLocalSdk.ps1)`, '', 'advice', 'ps -p 1 -o comm=');
  const ps = '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';
  if (wsl2 || wsl1) add('interop_powershell', sys.executable(ps), sys.executable(ps) ? `${ps} reachable (interop works)` : `${ps} not reachable: interop or the C: automount is off (install_tests in the kit profile and the Windows adapters need it)`, "sudo sed -i -E '/^\\[(interop|automount)\\]/,/^\\[/ s/^([[:space:]]*enabled[[:space:]]*=[[:space:]]*)false/\\1true/' /etc/wsl.conf", 'required', `ls -l ${ps}`);
  // source checkout: CRLF (F-01) in the scripts the installer and validate run
  if (opts.source) {
    const bad = []; const walk = (d, depth = 0) => { let es; try { es = fs.readdirSync(d, { withFileTypes: true }); } catch (e) { return; } for (const e of es) { const p = path.join(d, e.name); if (e.isDirectory()) { if (depth < 6 && !['node_modules', '.git'].includes(e.name)) walk(p, depth + 1); } else if (/\.(sh|py|js)$/.test(e.name) && (realSys.read(p) || '').includes('\r')) bad.push(p); } };
    for (const sub of ['scripts/ops/local-sdk', 'scripts/test-pg']) walk(path.join(opts.source, sub));
    for (const f of ['scripts/ops/local-sdk-validate.sh']) if ((realSys.read(path.join(opts.source, f)) || '').includes('\r')) bad.push(path.join(opts.source, f));
    add('line_endings', !bad.length, bad.length ? `CRLF line endings in ${bad.length} script(s), e.g. ${path.relative(opts.source, bad[0])} (bash fails with "pipefail: invalid option name")` : 'no CRLF in the scripts', `cd '${opts.source}' && find scripts/ops scripts/test-pg -type f \\( -name '*.sh' -o -name '*.py' -o -name '*.js' \\) -exec sed -i 's/\\r$//' {} +   # then on Windows: git config core.autocrlf false`, 'required', "for f in scripts/ops/local-sdk-validate.sh scripts/test-pg/new-test-cluster.sh; do echo $f $(tr -cd '\\r' < $f | wc -c); done");
  }
  // root-owned clone for prepare-base / prefetch (F-06): the repo given to those commands must be root-owned and on the Linux file system (not drvfs /mnt/c)
  if (opts.clone) {
    const st = sys.exec('/usr/bin/stat', ['-c', '%U %a', opts.clone]); const fst = sys.exec('/usr/bin/stat', ['-f', '-c', '%T', opts.clone]); const own = st.stdout.trim().split(' ');
    const drv = /^(9p|drvfs|v9fs|fuseblk|fuse)/.test(fst.stdout.trim()) || opts.clone.startsWith('/mnt/');
    add('root_owned_clone', st.status === 0 && own[0] === 'root' && !drv && !/[2367]$/.test(own[1] || '0'), st.status !== 0 ? `MISSING: ${opts.clone}` : `${opts.clone}: owner ${own[0]}, mode ${own[1]}, fs ${fst.stdout.trim()}${drv ? ' (drvfs cannot be the clone)' : ''}`,
      `sudo bash ${opts.source ? path.join(opts.source, 'scripts/ops/local-sdk/install/make-root-clone.sh') : 'scripts/ops/local-sdk/install/make-root-clone.sh'} --from /mnt/c/HASM/Repository --to ${opts.clone}`, 'required', `stat -c '%U %a %n' ${opts.clone}`);
  }
  // ext4 placement (owner requirement 2026-12-13): every directory a workload reads code from or writes heavily to must be on the Linux file system (ext4) or tmpfs, never on a Windows-mounted drive
  // (9p/drvfs/fuseblk/ntfs: slow, and Windows warns about I/O-intensive operations there). Read-only: only `stat -f` and a read of the boundary config.
  add('workload_on_ext4', ...workloadOnExt4(sys, opts));
  return out;
}
// Fixed directories of the installed SDK + what the boundary config names + the code that is executed (source/clone) + TMPDIR. The transfer directory and the kit directory stay on Windows BY DESIGN
// (small files exchanged with the Windows side) and are only reported; they are NOT workload directories and are never accepted as one.
const BAD_FS = /^(9p|v9fs|drvfs|fuseblk|fuse|ntfs|ntfs3|cifs|smb|smb2|smbfs|vboxsf|virtiofs|plan9)/i;
const WINDOWS_BY_DESIGN = [['/mnt/c/HASM/transfer', 'bundle transfer directory: a few small files exchanged with the Windows side'], ['/mnt/c/HASM/AgentSDK', 'kit directory: owner policy, adapters and console that the Windows side needs']];
function workloadDirs(sys, opts = {}) {
  const state = opts.stateDir || '/var/lib/hasm-sdk'; const list = [];
  const add = (dir, what) => { if (dir && typeof dir === 'string' && !list.some((x) => x.dir === dir)) list.push({ dir, what }); };
  add(`${state}/work`, 'worker worktrees and PostgreSQL data directories (work_root)'); add(`${state}/workers`, 'worker home directories'); add(`${state}/pins`, 'pinned base trees and the NuGet package caches (<sha>.nuget)');
  add(`${state}/results`, 'build/test results and output'); add(`${state}/clone`, 'root-owned clone of the repository'); add(`${state}/src`, 'per-commit source checkouts (what install/validate execute)');
  add('/opt/hasm-sdk', 'the installed release'); add('/var/lib', 'test fixture directories (hasm-ls*)');
  add(sys.env.TMPDIR || '/tmp', 'TMPDIR (per-run private test directory)'); add('/tmp', 'temporary files');
  try { const c = JSON.parse(sys.read('/etc/hasm-sdk/pg-boundary.json') || 'null'); if (c) for (const k of ['pin_root', 'work_root', 'worker_root', 'results_root']) add(c[k], `boundary config ${k}`); } catch (e) { /* unreadable config: the fixed directories above still apply */ }
  if (opts.source) add(opts.source, 'source tree the installer/validator EXECUTES (must not be a Windows drive)'); if (opts.clone) add(opts.clone, 'root-owned clone');
  return list;
}
function fsTypeOf(sys, dir) {   // nearest existing ancestor; null when unreadable
  for (let d = dir; ; d = path.dirname(d)) { const r = sys.exec('/usr/bin/stat', ['-f', '-c', '%T', d]); if (r.status === 0 && r.stdout.trim()) return { type: r.stdout.trim(), at: d }; if (d === '/' || d === '.') return null; }
}
function workloadOnExt4(sys, opts = {}) {
  const bad = []; const seen = [];
  for (const w of workloadDirs(sys, opts)) {
    const f = fsTypeOf(sys, w.dir); const onMnt = /^\/mnt\/[a-z]\//i.test(w.dir) || /^\/mnt\/wsl\//i.test(w.dir);
    if ((f && BAD_FS.test(f.type)) || onMnt) bad.push(`${w.dir} (${w.what}) is on ${f ? f.type : 'a /mnt drive'}`); else seen.push(`${w.dir}=${f ? f.type : 'unknown'}`);
  }
  const allowed = WINDOWS_BY_DESIGN.map(([d, why]) => `${d} (stays on Windows by design: ${why})`).join('; ');
  const ok = !bad.length;
  return [ok, ok ? `all workload directories are on ext4/tmpfs (${seen.join(', ')}); allowed on Windows: ${allowed}` : `${bad.join('; ')}; allowed on Windows only: ${allowed}`,
    'move the directory to the Linux file system (for example under /var/lib/hasm-sdk); sources: sudo bash scripts/ops/local-sdk/install/make-root-clone.sh --from <windows checkout> --worktree <commit>', 'required', 'stat -f -c "%T %n" /var/lib/hasm-sdk /opt/hasm-sdk /tmp'];
}

// which checks block which step: install needs only the installer prerequisites; validate also dotnet; the first pg shard (pg) and the prefetch need the rest.
const STEP = { install: ['workload_on_ext4', 'root', 'node', 'wsl2', 'distro_name', 'line_endings', 'tool_unshare', 'tool_setpriv', 'tool_prlimit', 'tool_timeout', 'tool_tar', 'python3', 'git', 'wsl_conf_interop_automount'],
  validate: ['workload_on_ext4', 'root', 'node', 'dotnet', 'python3', 'git', 'wsl2', 'distro_name', 'line_endings', 'tool_unshare', 'tool_setpriv', 'tool_prlimit', 'tool_timeout', 'tool_tar', 'wsl_conf_interop_automount', 'interop_powershell'],
  pg: ['workload_on_ext4', 'root', 'node', 'dotnet', 'postgres_binaries', 'postgres_account', 'runuser', 'tool_nsenter', 'python3'],
  prefetch: ['workload_on_ext4', 'root', 'node', 'dotnet', 'git', 'root_owned_clone'] };
function evaluate(checks, step) { const ids = STEP[step]; const sel = ids ? checks.filter((c) => ids.includes(c.id)) : checks; return { blocking: sel.filter((c) => !c.ok && c.severity === 'required'), all: checks }; }
function format(checks, step) {
  const lines = []; const { blocking } = evaluate(checks, step);
  for (const c of checks) lines.push(`${c.ok ? 'ok     ' : (c.severity === 'required' ? 'MISSING' : 'advice ')} ${c.id}: ${c.detail}${!c.ok && c.fix ? `\n        fix: ${c.fix}` : ''}`);
  lines.push(blocking.length ? `PREFLIGHT FAILED for "${step || 'all'}": ${blocking.map((c) => c.id).join(', ')}` : `PREFLIGHT OK for "${step || 'all'}"`);
  return lines.join('\n');
}
function main(argv = process.argv.slice(2), sys = realSys) {
  const a = (k) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : undefined; };
  const step = a('--for') || 'validate'; if (!STEP[step]) { process.stderr.write(`unknown --for ${step}\n`); return 2; }
  const checks = runChecks(sys, { source: a('--source'), clone: a('--clone') || (step === 'prefetch' ? '/var/lib/hasm-sdk/clone' : undefined), distro: a('--distro') });
  const { blocking } = evaluate(checks, step);
  if (argv.includes('--json')) process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-preflight/1', for: step, ok: !blocking.length, blocking: blocking.map((c) => c.id), checks }) + '\n');
  else process.stderr.write(format(checks, step) + '\n');
  return blocking.length ? 1 : 0;
}
if (require.main === module) process.exitCode = main();
module.exports = { workloadOnExt4, workloadDirs, BAD_FS, realSys, runChecks, evaluate, format, main, parseIni, MIN, STEP };
