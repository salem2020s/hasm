#!/usr/bin/env node
'use strict';
// Root-side smoke of the privilege boundary (installed, root-owned): inside ONE private network+PID namespace, as the dedicated unprivileged uid, run a trivial
// `dotnet --version` and prove uid, no_new_privs, empty capabilities, a private network namespace and a closed host loopback. No reservation, no PostgreSQL, no network.
// Prints ONE JSON line {schema, ok, checks:[{id, ok, detail}]} and exits 0 only if every check passed.
const fs = require('fs');
const path = require('path');
const B = require('./boundary');
const { runNamespaced } = require('./supervisor');

function main(env = require('../broker/util').effectiveEnv(process.env, __dirname)) {
  const checks = []; const add = (id, ok, detail = '') => checks.push({ id, ok: !!ok, detail: String(detail).slice(0, 200) });
  let runDir = null;
  try {
    B.assertRoot();
    const cfgFile = env.HASM_SDK_ENV === 'test' && process.argv[2] ? process.argv[2] : B.installedConfigPath();
    if (!cfgFile) throw new Error('not an installed release');
    const cfg = B.loadBoundaryConfig(cfgFile, env);
    B.assertConfigPaths(cfg); add('config_and_paths_root_owned', true); B.verifyUnprivAccount(cfg); add('unprivileged_account_dedicated_nologin', true);
    runDir = fs.mkdtempSync(path.join(B.assertRootOwnedPath(cfg.work_root), 'selfcheck-')); fs.chmodSync(runDir, 0o711);
    const res = path.join(runDir, 'results'); const home = path.join(runDir, 'home');
    const mk = require('child_process').spawnSync('/usr/bin/install', ['-d', '-m', '0700', '-o', String(cfg.unpriv.uid), '-g', String(cfg.unpriv.gid), res, home]); if (mk.status !== 0) throw new Error('cannot create the run directories');
    const script = `id -u > ${res}/uid; /usr/bin/dotnet --version > ${res}/dotnet 2> ${res}/dotnet.err; echo $? > ${res}/dotnet.rc; readlink /proc/self/ns/net > ${res}/ns; grep -E '^(NoNewPrivs|CapEff|CapBnd)' /proc/self/status > ${res}/caps; cat /proc/1/comm > ${res}/pid`;
    const step = { id: 'smoke', ...B.unprivArgv(cfg, ['/bin/sh', '-c', script], { cwd: '/', env: B.TOOL_ENV(home), rw: [res, home] }) };
    const out = runNamespaced({ runDir, steps: [step] }); add('namespace_supervisor_ran', out.ok, JSON.stringify(out.steps).slice(0, 160));
    const rd = (f) => { try { return fs.readFileSync(path.join(res, f), 'utf8').trim(); } catch (e) { return ''; } };
    add('runs_as_unprivileged_uid', rd('uid') === String(cfg.unpriv.uid), rd('uid'));
    add('dotnet_version', rd('dotnet.rc') === '0' && /^\d+\.\d+/.test(rd('dotnet')), rd('dotnet') || rd('dotnet.err'));
    add('no_new_privs_and_no_capabilities', /NoNewPrivs:\s+1/.test(rd('caps')) && /CapEff:\s+0+$/m.test(rd('caps')) && /CapBnd:\s+0+$/m.test(rd('caps')), rd('caps').replace(/\n/g, ' '));
    add('private_network_namespace', !!rd('ns') && rd('ns') !== fs.readlinkSync('/proc/self/ns/net'), rd('ns'));
    add('own_pid_namespace', rd('pid') === 'timeout', `init of the namespace: ${rd('pid')}`);
    // review NEW2-M2: the step ran inside the MINIMAL ROOT only because the allow-list self-check passed as the unprivileged uid under the seccomp filter (mountinfo allow-list, no /init /run /mnt
    // /sys, /dev allow-list, no Windows executable, no WSL variable, socket(AF_VSOCK) = EPERM; exit 97 otherwise).
    add('minimal_root_allow_list_self_check_passed', out.ok, 'allow-list self-check inside the minimal root passed (exit 97 would have refused the step)');
    // functional probes AS the unprivileged uid inside the same sandbox: AF_VSOCK refused, ptrace/mount/unshare refused, a Windows executable path cannot be executed
    const probe = `python3 -I -c 'import socket,errno,ctypes,os\nr={}\ntry:\n socket.socket(40,1,0); r["vsock"]="OPEN"\nexcept OSError as e: r["vsock"]=errno.errorcode[e.errno]\nl=ctypes.CDLL(None,use_errno=True)\nr["ptrace"]=l.ptrace(0,0,0,0)\nr["unshare"]=l.unshare(0x20000)\nr["mount"]=l.mount(b"x",b"/tmp",b"tmpfs",0,None)\nfor p in ("/mnt/c/Windows/System32/cmd.exe","/init","/run/WSL"): r[p]=os.path.exists(p)\nopen("${res}/probe.json","w").write(__import__("json").dumps(r))'`;
    const step2 = { id: 'probe', ...B.unprivArgv(cfg, ['/bin/sh', '-c', probe], { cwd: '/', env: B.TOOL_ENV(home), rw: [res, home] }) }; const out2 = runNamespaced({ runDir, steps: [step2] });
    let pj = {}; try { pj = JSON.parse(fs.readFileSync(path.join(res, 'probe.json'), 'utf8')); } catch (e) { /* reported below */ }
    add('af_vsock_denied_by_seccomp', pj.vsock === 'EPERM', JSON.stringify(pj.vsock)); add('ptrace_mount_unshare_denied', pj.ptrace === -1 && pj.unshare === -1 && pj.mount === -1, `${pj.ptrace}/${pj.unshare}/${pj.mount}`);
    add('windows_executable_paths_absent', out2.ok && pj['/mnt/c/Windows/System32/cmd.exe'] === false && pj['/init'] === false && pj['/run/WSL'] === false, JSON.stringify(pj));
    // NEGATIVE CONTROL: the very same allow-list check run as the unprivileged uid on the HOST view (no minimal root) must FAIL (the host has mounts outside the allow-list; on WSL2 also /run/WSL, /mnt/c...)
    const u = cfg.unpriv; const ctl = require('child_process').spawnSync('/usr/bin/setpriv', [`--reuid=${u.uid}`, `--regid=${u.gid}`, '--clear-groups', '--no-new-privs', '--', '/bin/sh', '-c', B.ISOLATION_CHECK], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin:/usr/local/bin' } });
    add('negative_control_check_fails_on_the_host_view', ctl.status !== 0, ctl.status !== 0 ? `the same check fails without the minimal root: ${String(ctl.stderr).trim().split('\n')[0].slice(0, 100)}` : 'the check PASSED on the host view: it cannot discriminate here');
    // defence in depth: /etc/wsl.conf of the (dedicated worker) distribution
    const wc = (() => { try { return fs.readFileSync('/etc/wsl.conf', 'utf8'); } catch (e) { return null; } })();
    const want = { interop: { enabled: 'false' }, automount: { enabled: 'false' } }; const wantTop = { interop: ['enabled'], automount: ['enabled'] };
    const kv = {}; if (wc) { let sec = ''; for (const l of wc.split(/\r?\n/)) { const m = /^\s*\[([a-z]+)\]\s*$/i.exec(l); if (m) { sec = m[1].toLowerCase(); continue; } const q = /^\s*([A-Za-z]+)\s*=\s*(\S+)\s*$/.exec(l); if (q && sec) kv[`${sec}.${q[1].toLowerCase()}`] = q[2].toLowerCase(); } }
    const okc = kv['interop.enabled'] === 'false' && kv['interop.appendwindowspath'] === 'false' && kv['automount.enabled'] === 'false';
    add('wsl_conf_hardening', true, okc ? '[interop] enabled=false, appendWindowsPath=false, [automount] enabled=false' : (wc === null ? 'NOT_VERIFIED: no /etc/wsl.conf (not WSL, or default settings); recommended for the worker distro: [interop] enabled=false appendWindowsPath=false, [automount] enabled=false' : `NOT_VERIFIED: /etc/wsl.conf lacks the recommended hardening (${JSON.stringify(kv)})`)); if (!okc) checks[checks.length - 1].status = 'NOT_VERIFIED'; else checks[checks.length - 1].status = 'PASS';
  } catch (e) { add('boundary_selfcheck', false, e.message); } finally { if (runDir) { try { B.removeTree(runDir); } catch (e) { /* reported by absence */ } } }
  const ok = checks.length > 0 && checks.every((c) => c.ok); const unverified = checks.filter((c) => c.status === 'NOT_VERIFIED').map((c) => c.id);
  process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-boundary-selfcheck/1', ok, unverified, checks }) + '\n');
  return ok ? 0 : 1;
}
if (require.main === module) process.exitCode = main();
module.exports = { main };
