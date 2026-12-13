'use strict';
// End to end in an INSTALLED layout with TEST names and uids only (reserved range 59900-59999, a throwaway prefix under /var/lib): install-wsl.sh -> the validation driver in the kit profile
// (real kit gates, the INSTALLED release's selfcheck, Windows/WSL-only gates supplied as TEST FACTS) -> activate. Review NEW2-M3.
process.env.HASM_SDK_ENV = 'test';
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');
const IS_ROOT = process.getuid && process.getuid() === 0;
const R = path.resolve(__dirname, '..', '..', '..', '..');
const T = { worker: 'lsdkiw', wuid: 59921, group: 'lsdkig', broker: 'lsdkib', buid: 59922, unpriv: 'lsdkiu', uuid: 59923, pf: 'lsdkip', pfuid: 59924 };
const has = (...a) => spawnSync('/usr/bin/getent', a, { encoding: 'utf8' }).status === 0;
const names = [['passwd', T.worker], ['group', T.worker], ['group', T.group], ['passwd', T.broker], ['group', T.broker], ['passwd', T.unpriv], ['group', T.unpriv], ['passwd', T.pf], ['group', T.pf], ...[T.wuid, T.buid, T.uuid, T.pfuid].flatMap((u) => [['passwd', String(u)], ['group', String(u)]])];
const FOREIGN = IS_ROOT && names.some((x) => has(...x));
const rt = IS_ROOT && !FOREIGN ? test : (n) => test(n, { skip: IS_ROOT ? 'NOT VERIFIED: a test account is held by an account this run did not create' : 'NOT VERIFIED: needs root' });
let pfx = null; const made = [];
function cleanup() {
  for (const u of [T.broker, T.unpriv, T.pf, T.worker]) if (has('passwd', u)) spawnSync('/usr/sbin/userdel', [u]);
  for (const g of [T.group, T.broker, T.unpriv, T.pf, T.worker]) if (has('group', g)) spawnSync('/usr/sbin/groupdel', [g]);
  if (pfx) fs.rmSync(pfx, { recursive: true, force: true }); pfx = null;
}
if (IS_ROOT && !FOREIGN) { spawnSync('/usr/sbin/groupadd', ['-g', String(T.wuid), T.worker]); spawnSync('/usr/sbin/useradd', ['-u', String(T.wuid), '-g', String(T.wuid), '-M', '-N', '-s', '/usr/sbin/nologin', T.worker]); }
test.after(() => { if (IS_ROOT && !FOREIGN) cleanup(); });
require('./cleanup').onExit(() => { if (IS_ROOT && !FOREIGN) cleanup(); });
const OWNER = { wsl_distribution: 'Ubuntu-24.04', sample_interval_seconds: 5, low_cpu_window_seconds: 30, high_cpu_window_seconds: 15, scale_out_cpu_below_percent: 65, pause_cpu_above_percent: 85, minimum_wsl_available_gib: 4,
  minimum_windows_available_gib: 4, minimum_windows_disk_free_gib: 20, windows_workspace: 'C:\\HASM\\Repository', default_pg_capacity: 2, maximum_pg_capacity: 3, idle_pg_workers: 0, maximum_heavy_builds: 1, maximum_local_agents: 2 };
const FACTS = Object.fromEntries(['verifier_tests', 'broker_tests', 'kit_tests', 'install_tests', 'boundary_tests', 'admission_tests', 'console_tests', 'e2e_dry_run', 'mutation_spot_checks', 'test_process_residue', 'kit_lock_conformance', 'kit_sampler_conformance'].map((g) => [g, 'PASS']));
const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64');
rt('INSTALLED layout: install -> validate (real kit gates + installed selfcheck, Windows gates as test facts) -> activate succeeds; any NOT_VERIFIED gate or a test-facts summary in production refuses', () => {
  pfx = fs.mkdtempSync('/var/lib/hasm-lsin-'); fs.chmodSync(pfx, 0o755); const kit = path.join(pfx, 'kit'); fs.mkdirSync(kit); fs.writeFileSync(path.join(kit, 'hasm_resource_policy.json'), JSON.stringify(OWNER));
  const inst = spawnSync('bash', [path.join(R, 'scripts/ops/local-sdk/install/install-wsl.sh'), '--source', R, '--kit-dir', kit, '--prefix', pfx, '--worker-user', T.worker, '--group', T.group, '--broker-user', T.broker, '--broker-uid', String(T.buid), '--user', T.unpriv, '--uid', String(T.uuid), '--prefetch-user', T.pf, '--prefetch-uid', String(T.pfuid)], { encoding: 'utf8' });
  assert.equal(inst.status, 0, inst.stderr + inst.stdout); const rel = JSON.parse(inst.stdout.trim().split('\n').pop()).release;
  const cfgFile = path.join(pfx, 'etc/hasm-sdk/broker.json'); const summary = path.join(pfx, 'var/lib/hasm-sdk/validation-summary.json'); const wg = b64({ windows_adapter_hashes: 'PASS', windows_adapter_acl: 'PASS' });
  assert.equal(JSON.parse(fs.readFileSync(cfgFile, 'utf8')).policy.local_workers_enabled, false, 'disabled after install');
  const driver = (facts) => spawnSync(process.execPath, [path.join(R, 'scripts/ops/local-sdk/tests/validate-driver.js'), '--profile', 'windows-wsl-kit', '--config', cfgFile, '--kit-dir', kit, '--summary-out', summary, '--windows-gates', wg, '--skip-suites', '--test-facts', JSON.stringify(facts)], { encoding: 'utf8', env: { PATH: process.env.PATH, HASM_SDK_ENV: 'test' }, timeout: 300000 });
  const ctl = (args, env, script) => { const r = spawnSync(process.execPath, [script || path.join(R, 'scripts/ops/local-sdk/broker/local-sdk-ctl.js'), ...args], { encoding: 'utf8', env: { PATH: process.env.PATH, ...env } }); return { code: r.status, j: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
  const act = () => ctl(['activate', '--confirm-activation', '--config', cfgFile, '--summary', summary, '--release', rel, '--backups', path.join(pfx, 'var/backups/hasm-sdk')], { HASM_SDK_ENV: 'test' });
  // variant: ONE gate NOT_VERIFIED -> overall NOT_VERIFIED (exit 4) -> activate refused, nothing changes
  let d = driver({ ...FACTS, kit_tests: 'NOT_VERIFIED' }); assert.equal(d.status, 4, d.stderr); let s = JSON.parse(d.stdout.trim().split('\n').pop()); assert.equal(s.overall, 'NOT_VERIFIED'); assert.deepEqual(s.unverified, ['kit_tests']);
  assert.equal(s.release, rel); assert.equal(s.gates.kit_install.status, 'PASS', JSON.stringify(s.gates.kit_install)); assert.equal(s.gates.kit_policy.status, 'PASS', JSON.stringify(s.gates.kit_policy)); assert.equal(s.gates.release_installed.status, 'PASS'); assert.equal(s.gates.boundary_selfcheck.status, 'PASS', JSON.stringify(s.gates.boundary_selfcheck));
  assert.equal(s.gates.wsl_interop_containment.status, 'PASS', JSON.stringify(s.gates.wsl_interop_containment)); assert.ok(s.gates.wsl_conf_hardening.status === 'NOT_VERIFIED', 'no /etc/wsl.conf hardening on this host');
  let a = act(); assert.equal(a.code, 17); assert.match(a.j.error, /kit_tests is NOT_VERIFIED/); assert.equal(JSON.parse(fs.readFileSync(cfgFile, 'utf8')).policy.local_workers_enabled, false);
  // the full PASS summary: stored root-owned with its record; the installed (production) command refuses test facts; the test-environment command activates
  d = driver(FACTS); assert.equal(d.status, 0, d.stderr + d.stdout.slice(-300)); s = JSON.parse(d.stdout.trim().split('\n').pop()); assert.equal(s.overall, 'PASS'); assert.ok(s.test_facts.includes('kit_tests'));
  assert.equal(fs.statSync(summary).uid, 0); assert.ok(fs.existsSync(`${summary}.record.json`));
  const instCtl = path.join(pfx, 'opt/hasm-sdk/releases', rel, 'scripts/ops/local-sdk/broker/local-sdk-ctl.js'); const prod = ctl(['activate', '--confirm-activation'], {}, instCtl); assert.equal(prod.code, 17); assert.match(prod.j.error, /test facts/);
  assert.equal(JSON.parse(fs.readFileSync(cfgFile, 'utf8')).policy.local_workers_enabled, false);
  a = act(); assert.equal(a.code, 0, JSON.stringify(a.j)); assert.equal(a.j.changed, true); assert.equal(JSON.parse(fs.readFileSync(cfgFile, 'utf8')).policy.local_workers_enabled, true);
});
