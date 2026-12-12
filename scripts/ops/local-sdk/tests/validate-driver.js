'use strict';
// Driver of scripts/ops/local-sdk-validate.sh. No network. Runs: verifier tests, broker tests, install tests, boundary tests, end-to-end dry run, mutation spot checks and,
// for the windows-wsl-kit profile, the install check and the helper protocol conformance tests against the REAL helpers configured in the broker config.
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const T = path.join(REPO, 'scripts/ops/local-sdk/tests');
const args = process.argv.slice(2);
const get = (k, d) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1] : d; };
const profile = get('--profile', 'linux-ci');
if (!['linux-ci', 'windows-wsl-kit'].includes(profile)) { console.error('ERROR: --profile must be linux-ci or windows-wsl-kit'); process.exit(2); }
const KIT = profile === 'windows-wsl-kit';
const configPath = get('--config', '/etc/hasm-sdk/broker.json');
const skipMutation = args.includes('--skip-mutation');
const IS_ROOT = process.getuid && process.getuid() === 0;

const gates = {};
const set = (name, status, detail = {}) => { gates[name] = { status, ...detail }; };
const parseTap = (out) => { const n = (k) => { const m = new RegExp(`^# ${k} (\\d+)`, 'm').exec(out); return m ? Number(m[1]) : 0; }; return { pass: n('pass'), fail: n('fail'), skipped: n('skipped'), tests: n('tests') }; };
function nodeTests(name, files) {
  const r = spawnSync(process.execPath, ['--test', '--test-timeout=120000', ...files.map((f) => path.join(REPO, f))], { encoding: 'utf8', timeout: 900000, env: { ...process.env, HASM_SDK_ENV: 'test' } });
  const c = parseTap(r.stdout || '');
  const missing = files.filter((f) => !fs.existsSync(path.join(REPO, f)));
  if (missing.length) return set(name, 'FAIL', { detail: `missing: ${missing.join(',')}` });
  set(name, r.status === 0 && c.fail === 0 && c.pass > 0 ? (c.skipped > 0 && c.pass === 0 ? 'NOT_VERIFIED' : 'PASS') : 'FAIL', { ...c, skipped_note: c.skipped ? `${c.skipped} test(s) skipped (NOT VERIFIED: usually need root or a tool that is absent)` : undefined });
}

nodeTests('verifier_tests', ['scripts/ops/tests/local-sdk-verify.test.js']);
nodeTests('broker_tests', ['scripts/ops/local-sdk/tests/config-lock-sampler.test.js', 'scripts/ops/local-sdk/tests/broker.test.js', 'scripts/ops/local-sdk/tests/lifecycle.test.js']);
nodeTests('install_tests', ['scripts/ops/local-sdk/tests/install.test.js']);
if (IS_ROOT) nodeTests('boundary_tests', ['scripts/ops/local-sdk/tests/boundary.test.js']);
else { nodeTests('boundary_tests', ['scripts/ops/local-sdk/tests/boundary.test.js']); gates.boundary_tests.root_required_tests = 'NOT VERIFIED: not running as root; root-required boundary tests were skipped'; if (gates.boundary_tests.status === 'PASS') gates.boundary_tests.status = 'NOT_VERIFIED'; }

{
  const r = spawnSync(process.execPath, [path.join(T, 'e2e-dry-run.js')], { encoding: 'utf8', timeout: 600000 });
  let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
  if (!j) set('e2e_dry_run', 'FAIL', { detail: 'no summary' }); else set('e2e_dry_run', j.fail ? 'FAIL' : (j.skipped ? 'NOT_VERIFIED' : 'PASS'), { pass: j.pass, fail: j.fail, skipped: j.skipped });
}
if (skipMutation) set('mutation_spot_checks', 'SKIPPED', { detail: '--skip-mutation' });
else {
  const r = spawnSync(process.execPath, [path.join(T, 'mutation-check.js')], { encoding: 'utf8', timeout: 900000 });
  let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
  set('mutation_spot_checks', j ? j.status : 'FAIL', j ? { killed: j.results.map((x) => `${x.id}:${x.status}`) } : { detail: 'no summary' });
}

// ---- kit profile: the owner's real Windows side. Everything here runs against the configured helpers; without them it is NOT_VERIFIED, never PASS.
function kitGates() {
  let cfg = null;
  try { cfg = JSON.parse(fs.readFileSync(configPath, 'utf8')); } catch (e) { /* reported below */ }
  if (!cfg) { for (const g of ['kit_install', 'kit_lock_conformance', 'kit_sampler_conformance']) set(g, 'FAIL', { detail: `cannot read ${configPath} (run Install-HasmLocalSdk.ps1 first)` }); return; }
  const problems = [];
  if (cfg.policy && cfg.policy.local_workers_enabled !== false) problems.push('local_workers_enabled is not false');
  if (!cfg.lock || cfg.lock.provider !== 'command') problems.push('lock provider is not command');
  const cur = path.resolve(path.dirname(configPath), '..', '..', 'opt', 'hasm-sdk', 'current');
  const sums = [fs.existsSync(path.join(cur, 'SHA256SUMS')) ? path.join(cur, 'SHA256SUMS') : '/opt/hasm-sdk/current/SHA256SUMS'].find((f) => fs.existsSync(f));
  if (!sums) problems.push('release SHA256SUMS not found');
  else if (spawnSync('sha256sum', ['--quiet', '-c', 'SHA256SUMS'], { cwd: path.dirname(sums) }).status !== 0) problems.push('installed release hash check failed');
  if (!IS_ROOT) problems.push('not running as root (the wrapper and the root-owned release need root)');
  set('kit_install', problems.length ? 'FAIL' : 'PASS', { problems });
  const conf = (flag, cmd, id) => {
    if (!cmd || !cmd.length) return set(id, 'NOT_VERIFIED', { detail: 'no helper configured' });
    const a = [path.join(REPO, 'scripts/ops/local-sdk/broker/conformance.js'), flag, cmd[0]];
    for (const x of cmd.slice(1)) a.push(flag === '--lock-helper' ? '--lock-arg' : '--sampler-arg', x);
    if (flag === '--lock-helper') a.push('--name', cfg.lock.name);
    const r = spawnSync(process.execPath, a, { encoding: 'utf8', timeout: 300000 });
    let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
    set(id, j && j.status === 'PASS' ? 'PASS' : (j && j.status === 'NOT_VERIFIED' ? 'NOT_VERIFIED' : 'FAIL'), j ? { failed_checks: (j.checks || []).filter((c) => !c.ok).map((c) => c.id) } : { detail: (r.stderr || '').slice(0, 200) });
  };
  conf('--lock-helper', cfg.lock && cfg.lock.command, 'kit_lock_conformance');
  conf('--sampler-helper', cfg.sampler && cfg.sampler.command, 'kit_sampler_conformance');
}
if (KIT) kitGates();
else for (const g of ['kit_install', 'kit_lock_conformance', 'kit_sampler_conformance']) set(g, 'NOT_VERIFIED', { detail: 'needs the owner Windows kit; run with --profile windows-wsl-kit on the owner machine' });

// Activation gates: never true here. They are recorded by the owner (docs/LOCAL-SDK-QUEUE.md section 12), not derived from this run.
const nv = (what) => ({ verified: false, status: 'NOT_VERIFIED', needs: what });
const activation_gates = {
  windows_mutex_provider: nv('owner machine: conformance of the real Windows helper plus the owner record'),
  real_sampler: nv('owner machine: real Windows/WSL sampling through the configured sampler'),
  wrapper_on_owner_machine: nv('owner machine: pg boundary wrapper with real PostgreSQL and the dotnet SDK'),
  real_postgresql_through_wrapper: nv('owner machine: a filtered PostgreSQL run through the wrapper (not run here)'),
  owner_activation: nv('the owner records activation; local_workers_enabled stays false until then'),
};
// Non-activation gates that decide the exit code. In the CI profile NOT_VERIFIED kit gates are expected and do not fail; in the kit profile every gate must be PASS.
const failing = Object.entries(gates).filter(([n, g]) => g.status === 'FAIL' || (KIT && g.status !== 'PASS' && !(n === 'mutation_spot_checks' && g.status === 'SKIPPED')) || (!KIT && g.status === 'SKIPPED' && n !== 'mutation_spot_checks' && false));
const overall = failing.length === 0 ? 'PASS' : 'FAIL';
const summary = { schema: 'hasm-local-sdk-validation/1', profile, root: !!IS_ROOT, node: process.version, gates, activation_gates, overall, failing: failing.map(([n]) => n), note: 'Activation gates are never derived from this run. Windows PowerShell parts are NOT VERIFIED unless the windows-wsl-kit profile ran on the owner machine.' };
process.stderr.write(`\n${'GATE'.padEnd(26)} STATUS\n`);
for (const [n, g] of Object.entries(gates)) process.stderr.write(`${n.padEnd(26)} ${g.status}${g.pass !== undefined ? `  (pass ${g.pass}, fail ${g.fail}, skipped ${g.skipped})` : ''}\n`);
for (const [n, g] of Object.entries(activation_gates)) process.stderr.write(`${('activation: ' + n).padEnd(26)} ${g.status}\n`);
process.stderr.write(`OVERALL (non-activation gates): ${overall}\n`);
process.stdout.write(JSON.stringify(summary) + '\n');
process.exitCode = overall === 'PASS' ? 0 : 1;
