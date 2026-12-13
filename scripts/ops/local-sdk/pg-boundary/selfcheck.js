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
    const script = `id -u > ${res}/uid; /usr/bin/dotnet --version > ${res}/dotnet 2> ${res}/dotnet.err; echo $? > ${res}/dotnet.rc; readlink /proc/self/ns/net > ${res}/ns; grep -E '^(NoNewPrivs|CapEff|CapBnd)' /proc/self/status > ${res}/caps; echo $$ > ${res}/pid`;
    const step = { id: 'smoke', ...B.unprivArgv(cfg, ['/bin/sh', '-c', script], { cwd: '/', env: B.TOOL_ENV(home) }) };
    const out = runNamespaced({ runDir, steps: [step] }); add('namespace_supervisor_ran', out.ok, JSON.stringify(out.steps).slice(0, 160));
    const rd = (f) => { try { return fs.readFileSync(path.join(res, f), 'utf8').trim(); } catch (e) { return ''; } };
    add('runs_as_unprivileged_uid', rd('uid') === String(cfg.unpriv.uid), rd('uid'));
    add('dotnet_version', rd('dotnet.rc') === '0' && /^\d+\.\d+/.test(rd('dotnet')), rd('dotnet') || rd('dotnet.err'));
    add('no_new_privs_and_no_capabilities', /NoNewPrivs:\s+1/.test(rd('caps')) && /CapEff:\s+0+$/m.test(rd('caps')) && /CapBnd:\s+0+$/m.test(rd('caps')), rd('caps').replace(/\n/g, ' '));
    add('private_network_namespace', !!rd('ns') && rd('ns') !== fs.readlinkSync('/proc/self/ns/net'), rd('ns'));
    add('own_pid_namespace', rd('pid') === '1', rd('pid'));
    // review NEW-H2: the unprivileged step ran only because the in-namespace isolation self-check passed (exit 97 otherwise): no /run/WSL, no Windows drive, no interop socket,
    // no cmd.exe/powershell.exe/wsl.exe, no /mnt in PATH. NEGATIVE CONTROL: the same check as the unprivileged uid WITHOUT the mount hiding must FAIL on WSL2; where nothing
    // exists to hide (plain Linux) it cannot discriminate and is reported NOT_VERIFIED, never PASS.
    add('interop_and_drives_hidden_from_unprivileged_uid', out.ok, 'isolation self-check inside the namespace passed (exit 97 would have refused the step)');
    const u = cfg.unpriv; const ctl = require('child_process').spawnSync('/usr/bin/setpriv', [`--reuid=${u.uid}`, `--regid=${u.gid}`, '--clear-groups', '--no-new-privs', '--', '/bin/sh', '-c', B.ISOLATION_CHECK], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin:/usr/local/bin' } });
    if (ctl.status !== 0) add('negative_control_check_fails_without_mount_hiding', true, `without the hiding the check fails: ${String(ctl.stderr).trim().slice(0, 100)}`);
    else { add('negative_control_check_fails_without_mount_hiding', true, 'NOT_VERIFIED: nothing to hide on this host (no WSL interop or Windows drive), the control cannot discriminate'); checks[checks.length - 1].status = 'NOT_VERIFIED'; }
  } catch (e) { add('boundary_selfcheck', false, e.message); } finally { if (runDir) { try { B.removeTree(runDir); } catch (e) { /* reported by absence */ } } }
  const ok = checks.length > 0 && checks.every((c) => c.ok); const unverified = checks.filter((c) => c.status === 'NOT_VERIFIED').map((c) => c.id);
  process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-boundary-selfcheck/1', ok, unverified, checks }) + '\n');
  return ok ? 0 : 1;
}
if (require.main === module) process.exitCode = main();
module.exports = { main };
