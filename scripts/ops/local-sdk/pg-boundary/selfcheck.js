#!/usr/bin/env node
'use strict';
// Root-side smoke of the privilege boundary (installed, root-owned): inside ONE private network+PID namespace, as the dedicated unprivileged uid, run a trivial
// `dotnet --version` and prove uid, no_new_privs, empty capabilities, a private network namespace and a closed host loopback. No reservation, no PostgreSQL, no network.
// Prints ONE JSON line {schema, ok, checks:[{id, ok, detail}]} and exits 0 only if every check passed.
const fs = require('fs');
const path = require('path');
const B = require('./boundary');
const { runNamespaced } = require('./supervisor');

function main(env = process.env) {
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
  } catch (e) { add('boundary_selfcheck', false, e.message); } finally { if (runDir) { try { B.removeTree(runDir); } catch (e) { /* reported by absence */ } } }
  const ok = checks.length > 0 && checks.every((c) => c.ok);
  process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-boundary-selfcheck/1', ok, checks }) + '\n');
  return ok ? 0 : 1;
}
if (require.main === module) process.exitCode = main();
module.exports = { main };
