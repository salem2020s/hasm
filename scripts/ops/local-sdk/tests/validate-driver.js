'use strict';
// Driver of scripts/ops/local-sdk-validate.sh. No network. Runs: verifier tests, broker tests, install tests, boundary tests, end-to-end dry run, mutation spot checks and,
// for the windows-wsl-kit profile, the install check and the helper protocol conformance tests against the REAL helpers configured in the broker config.
// F-08: arguments are checked BEFORE anything else runs (before any require of the test helpers, before any process is spawned or any account/directory is touched):
// --help or an unknown option prints the usage and exits 2 without starting any validation.
const USAGE = 'usage: local-sdk-validate.sh [--profile linux-ci|windows-wsl-kit] [--config <file>] [--kit-dir <dir>] [--summary-out <file>] [--windows-gates <base64 json>] [--skip-mutation]\n'
  + '  Runs the full Local SDK validation (about 5 to 17 minutes; it creates test uids in 59900-59999 and kills only its own processes and removes only directories it created and test accounts that did not exist at start). Exit 0 PASS, 1 FAIL, 4 NOT_VERIFIED, 2 usage.\n'
  + '  Serialise concurrent runs on one machine with: flock /tmp/hasm-local-sdk-validate.lock bash scripts/ops/local-sdk-validate.sh --profile linux-ci\n';
{
  const VALUE_FLAGS = ['--profile', '--config', '--kit-dir', '--summary-out', '--windows-gates', '--test-facts']; const BOOL_FLAGS = ['--skip-mutation', '--skip-suites'];
  const argv = process.argv.slice(2); let bad = null;
  for (let i = 0; i < argv.length && !bad; i++) { const t = argv[i]; if (VALUE_FLAGS.includes(t)) { if (i + 1 >= argv.length || argv[i + 1].startsWith('--')) bad = `${t} needs a value`; else i++; } else if (!BOOL_FLAGS.includes(t)) bad = (t === '--help' || t === '-h') ? 'help requested' : `unknown argument ${JSON.stringify(String(t).slice(0, 60))}`; }
  if (bad) { process.stderr.write(`${bad === 'help requested' ? '' : 'ERROR: ' + bad + '\n'}${USAGE}`); process.exit(2); }
}
require('./tmpguard');   // one private TMPDIR and the per-run fixture ledger shared (through the environment) with every suite this driver starts
const PROGRESS = require('./progress');
require('./cleanup').scrubStale();   // a previous run that was cancelled or killed (SIGKILL cannot run handlers) left its ledger: remove ONLY the entries of runs whose owner is gone
PROGRESS.startHeartbeat();
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const T = path.join(REPO, 'scripts/ops/local-sdk/tests');
const args = process.argv.slice(2);
const get = (k, d) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1] : d; };
const profile = get('--profile', 'linux-ci');
if (!['linux-ci', 'windows-wsl-kit'].includes(profile)) { console.error('ERROR: --profile must be linux-ci or windows-wsl-kit'); process.exit(2); }
const KIT = profile === 'windows-wsl-kit';
const KIT_DEFAULT_PLACEHOLDER = KIT ? '/var/lib/hasm-sdk/validation-summary.json' : null;
const configPath = get('--config', '/etc/hasm-sdk/broker.json');
const kitDir = get('--kit-dir', '/mnt/c/HASM/AgentSDK');
const summaryOut = get('--summary-out', KIT_DEFAULT_PLACEHOLDER);
const skipMutation = args.includes('--skip-mutation');
// TEST-ONLY (HASM_SDK_ENV=test, never in an installed release or production): --skip-suites skips the long suites (their gates are NOT_VERIFIED) and --test-facts <json> sets named gates; every such gate is
// listed in summary.test_facts and the activation command REFUSES a summary that has any outside the test environment.
const TESTENV = process.env.HASM_SDK_ENV === 'test'; const skipSuites = TESTENV && args.includes('--skip-suites');
let testFacts = {}; if (TESTENV && get('--test-facts', null)) { try { testFacts = JSON.parse(get('--test-facts')); } catch (e) { testFacts = {}; } }
const IS_ROOT = process.getuid && process.getuid() === 0;

const gates = {};
const set = (name, status, detail = {}) => { gates[name] = { status, ...detail }; PROGRESS.finish(name, status, detail); };
const parseTap = (out) => { const n = (k) => { const m = new RegExp(`^# ${k} (\\d+)`, 'm').exec(out); return m ? Number(m[1]) : 0; }; return { pass: n('pass'), fail: n('fail'), skipped: n('skipped'), tests: n('tests') }; };
// Review M5: a suite with ANY skipped test is never PASS. Skipped = NOT_VERIFIED (FAIL in the kit profile, where nothing may be skipped); no pass at all = FAIL.
function verdict(c, exitOk) {
  if (!exitOk || c.fail > 0 || c.pass === 0) return 'FAIL';
  if (c.skipped > 0) return KIT ? 'FAIL' : 'NOT_VERIFIED';
  return 'PASS';
}
function nodeTests(name, files) {
  PROGRESS.start(name);
  const missing = files.filter((f) => !fs.existsSync(path.join(REPO, f)));
  if (missing.length) return set(name, 'FAIL', { detail: `missing: ${missing.join(',')}` });
  // `timeout` puts itself in its own process group and signals the WHOLE group on expiry: node --test alone would die and leave its test subprocess (and the unprivileged processes) running (review R3-L4)
  const r = spawnSync('/usr/bin/timeout', ['-k', '20', '-s', 'TERM', '900', process.execPath, '--test', '--test-timeout=120000', ...files.map((f) => path.join(REPO, f))], { encoding: 'utf8', timeout: 960000, env: { ...process.env, HASM_SDK_ENV: 'test', HASM_SDK_PROFILE: profile } });
  const c = parseTap(r.stdout || '');
  set(name, verdict(c, r.status === 0), { ...c, skipped_note: c.skipped ? `${c.skipped} test(s) SKIPPED (NOT VERIFIED: usually need root, pwsh or a tool that is absent)` : undefined });
}
function pythonTests(name, dir, mod) {
  PROGRESS.start(name);
  const py = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x));
  if (!py) return set(name, 'NOT_VERIFIED', { detail: 'python3 not found' });
  const r = spawnSync(py, ['-W', 'ignore', '-m', 'unittest', mod], { cwd: dir, encoding: 'utf8', timeout: 600000, env: { ...process.env, HASM_SDK_ENV: 'test' } });
  const m = /Ran (\d+) tests?/.exec(r.stderr || ''); const n = m ? Number(m[1]) : 0; const sk = /skipped=(\d+)/.exec(r.stderr || '');
  const c = { pass: /^OK/m.test(r.stderr || '') ? n - (sk ? Number(sk[1]) : 0) : 0, fail: /FAILED/.test(r.stderr || '') ? 1 : 0, skipped: sk ? Number(sk[1]) : 0, tests: n };
  set(name, verdict(c, r.status === 0), c);
}

if (skipSuites) { for (const g of ['verifier_tests', 'broker_tests', 'kit_tests', 'install_tests', 'boundary_tests', 'admission_tests', 'console_tests', 'e2e_dry_run']) set(g, 'NOT_VERIFIED', { detail: '--skip-suites (test environment only)' }); }
else {
nodeTests('verifier_tests', ['scripts/ops/tests/local-sdk-verify.test.js']);
nodeTests('broker_tests', ['scripts/ops/local-sdk/tests/config-lock-sampler.test.js', 'scripts/ops/local-sdk/tests/broker.test.js', 'scripts/ops/local-sdk/tests/lifecycle.test.js']);
nodeTests('kit_tests', ['scripts/ops/local-sdk/tests/kit.test.js']);
nodeTests('install_tests', ['scripts/ops/local-sdk/tests/install.test.js', 'scripts/ops/local-sdk/tests/preflight.test.js', 'scripts/ops/local-sdk/tests/examples.test.js', 'scripts/ops/local-sdk/tests/installed.test.js', 'scripts/ops/local-sdk/tests/ps-return-contract.test.js', 'scripts/ops/local-sdk/tests/launcher.test.js', ...(KIT ? [] : ['scripts/ops/local-sdk/tests/ps-return-contract-dynamic.test.js', 'scripts/ops/local-sdk/tests/ps-native-helpers.test.js'])]);   // the dynamic PowerShell tests are dev/CI only: never part of the kit validation (a skip would be a FAIL there)
nodeTests('boundary_tests', ['scripts/ops/local-sdk/tests/boundary.test.js']);
nodeTests('admission_tests', ['scripts/ops/local-sdk/tests/admission.test.js']);
pythonTests('console_tests', path.join(T, 'console'), 'test_console_v07');
if (!IS_ROOT) { for (const g of ['boundary_tests', 'admission_tests']) { gates[g].root_required_tests = 'NOT VERIFIED: not running as root; the root-required tests were skipped'; if (gates[g].status === 'PASS') gates[g].status = 'NOT_VERIFIED'; } }

{
  PROGRESS.start('e2e_dry_run');
  const r = spawnSync(process.execPath, [path.join(T, 'e2e-dry-run.js')], { encoding: 'utf8', timeout: 600000 });
  let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
  if (!j) set('e2e_dry_run', 'FAIL', { detail: 'no summary' }); else set('e2e_dry_run', j.fail ? 'FAIL' : (j.skipped ? 'NOT_VERIFIED' : 'PASS'), { pass: j.pass, fail: j.fail, skipped: j.skipped });
}
}
if (skipSuites) set('mutation_spot_checks', 'NOT_VERIFIED', { detail: '--skip-suites (test environment only)' });
else if (skipMutation) set('mutation_spot_checks', 'SKIPPED', { detail: '--skip-mutation' });
else {
  PROGRESS.start('mutation_spot_checks');
  const r = spawnSync('/usr/bin/timeout', ['-k', '20', '-s', 'TERM', '6000', process.execPath, path.join(T, 'mutation-check.js')], { encoding: 'utf8', timeout: 6100000 });
  let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
  set('mutation_spot_checks', j ? j.status : 'FAIL', j ? { killed: j.results.map((x) => `${x.id}:${x.status}`) } : { detail: 'no summary' });
}

// ---- kit profile: the owner's real machine. Everything runs against the INSTALLED configuration and release; without it the gate is FAIL (kit) or NOT_VERIFIED (CI), never PASS.
const KIT_GATES = ['kit_install', 'kit_policy', 'kit_lock_conformance', 'kit_sampler_conformance'];
let installedCfg = null;
function kitGates() {
  const { readKitPolicy, mapToBroker } = require(path.join(REPO, 'scripts/ops/local-sdk/broker/kit-policy.js'));
  try { installedCfg = JSON.parse(fs.readFileSync(configPath, 'utf8')); } catch (e) { /* reported below */ }
  if (!installedCfg) { for (const g of KIT_GATES) set(g, 'FAIL', { detail: `cannot read ${configPath} (run Install-HasmLocalSdk.ps1 first)` }); return; }
  const cfg = installedCfg; const problems = [];
  if (!cfg.policy || cfg.policy.local_workers_enabled !== false) problems.push('local_workers_enabled is not false at validation time (deactivate, validate, then activate)');
  if (!cfg.lock || cfg.lock.provider !== 'command' || !cfg.lock.adapter || cfg.lock.name !== 'Global\\HASM-BuildLock-v1') problems.push('the lock is not the production mutex through a pinned adapter');
  if (cfg.test_mode) problems.push('test_mode is set');
  const cur = path.resolve(path.dirname(configPath), '..', '..', 'opt', 'hasm-sdk', 'current');
  const sums = [path.join(cur, 'SHA256SUMS'), '/opt/hasm-sdk/current/SHA256SUMS'].find((f) => fs.existsSync(f));
  if (!sums) problems.push('release SHA256SUMS not found');
  else if (spawnSync('sha256sum', ['--quiet', '-c', 'SHA256SUMS'], { cwd: path.dirname(sums) }).status !== 0) problems.push('installed release hash check failed');
  if (!IS_ROOT) problems.push('not running as root (the wrapper and the root-owned release need root)');
  set('kit_install', problems.length ? 'FAIL' : 'PASS', { problems });
  // the owner's real policy file must be valid and agree with the installed configuration
  try {
    const k = readKitPolicy(path.join(kitDir, 'hasm_resource_policy.json')); const m = mapToBroker(k.policy); const diff = [];
    for (const [key, v] of Object.entries(m.policy)) if (key !== 'local_workers_enabled' && JSON.stringify(cfg.policy[key]) !== JSON.stringify(v)) diff.push(`policy.${key}: config ${JSON.stringify(cfg.policy[key])} != kit ${JSON.stringify(v)}`);
    for (const [key, v] of Object.entries(m.sampler)) if (key !== 'max_age_s' && cfg.sampler[key] !== v) diff.push(`sampler.${key}: config ${cfg.sampler[key]} != kit ${v}`);
    set('kit_policy', diff.length ? 'FAIL' : 'PASS', { ignored_keys: k.ignored_keys, differences: diff });
  } catch (e) { set('kit_policy', 'FAIL', { detail: e.message }); }
  const conf = (only, id) => {
    const r = spawnSync(process.execPath, [path.join(REPO, 'scripts/ops/local-sdk/broker/conformance.js'), '--config', configPath, '--only', only], { encoding: 'utf8', timeout: 300000, env: { ...process.env, HASM_SDK_ENV: 'production' } });
    let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
    set(id, j && j.status === 'PASS' ? 'PASS' : (j && j.status === 'NOT_VERIFIED' ? 'NOT_VERIFIED' : 'FAIL'), j ? { failed_checks: (j.checks || []).filter((c) => !c.ok).map((c) => c.id) } : { detail: (r.stderr || '').slice(0, 200) });
  };
  conf('lock', 'kit_lock_conformance'); conf('sampler', 'kit_sampler_conformance');
}
function windowsAndBoundaryGates() {
  // Windows-side checks computed by Validate-HasmLocalSdk.ps1 (adapter hashes, adapter ACL) arrive as base64 JSON; ABSENT = not verified (activation then refuses)
  let w = {}; const b64 = get('--windows-gates', null);
  if (b64) { try { w = JSON.parse(Buffer.from(b64, 'base64').toString('utf8')); } catch (e) { w = {}; } }
  for (const g of ['windows_adapter_hashes', 'windows_adapter_acl']) set(g, w[g] === 'PASS' ? 'PASS' : (w[g] ? 'FAIL' : 'NOT_VERIFIED'), { detail: w[g] || 'not supplied (run Validate-HasmLocalSdk.ps1)' });
  // review NEW2-M3: the INSTALLED release's selfcheck (a checkout copy always answers "not an installed release"); without an installed release the gate is FAIL, never PASS
  const cur = path.resolve(path.dirname(configPath), '..', '..', 'opt', 'hasm-sdk', 'current'); const sc = path.join(cur, 'scripts/ops/local-sdk/pg-boundary/selfcheck.js');
  set('release_installed', fs.existsSync(sc) ? 'PASS' : 'FAIL', { selfcheck: sc });
  const r = fs.existsSync(sc) ? spawnSync(process.execPath, [sc], { encoding: 'utf8', timeout: 300000, env: { PATH: process.env.PATH } }) : { stdout: '' };
  let j; try { j = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { j = null; }
  set('boundary_selfcheck', j && j.ok ? 'PASS' : 'FAIL', { failed_checks: j ? j.checks.filter((c) => !c.ok).map((c) => c.id) : ['no output (not an installed release?)'] });
  const inter = j ? j.checks.filter((c) => /minimal_root|negative_control|af_vsock|windows_executable|ptrace_mount/.test(c.id)) : [];
  const wc = j && j.checks.find((c) => c.id === 'wsl_conf_hardening'); set('wsl_conf_hardening', wc && wc.status === 'PASS' ? 'PASS' : 'NOT_VERIFIED', { detail: wc ? wc.detail : 'not run' });   // defence in depth, informational
  const inconclusive = !inter.length || inter.some((c) => c.status === 'NOT_VERIFIED' || !c.ok);
  set('wsl_interop_containment', inter.length && inter.every((c) => c.ok) && !inconclusive ? 'PASS' : (inter.some((c) => !c.ok) ? 'FAIL' : 'NOT_VERIFIED'), { detail: 'WSL2 interop/DrvFs containment of the unprivileged uid is proven only where the negative control can discriminate (the owner machine)' });
}
// WSL prerequisites (read-only preflight, install/preflight.js): every missing item is named with ONE exact bash fix line. The PostgreSQL toolchain (needed only by the first real pg shard) is reported in the detail, not as a gate.
function preflightGate() {
  const PF = require(path.join(REPO, 'scripts/ops/local-sdk/install/preflight.js')); const checks = PF.runChecks(PF.realSys || undefined, { source: REPO, distro: process.env.WSL_DISTRO_NAME });
  const v = PF.evaluate(checks, 'validate').blocking; const pg = PF.evaluate(checks, 'pg').blocking;
  set('wsl_preflight', v.length ? 'FAIL' : 'PASS', { missing: v.map((c) => ({ id: c.id, detail: c.detail, fix: c.fix })), pg_toolchain_missing_for_LS001: pg.map((c) => ({ id: c.id, fix: c.fix })) });
}
if (KIT) { preflightGate(); kitGates(); windowsAndBoundaryGates(); }
else for (const g of ['wsl_preflight', 'windows_adapter_hashes', 'windows_adapter_acl', 'boundary_selfcheck', 'wsl_interop_containment']) set(g, 'NOT_VERIFIED', { detail: 'owner machine only' });
if (!KIT) for (const g of KIT_GATES) set(g, 'NOT_VERIFIED', { detail: 'needs the owner Windows kit; run with --profile windows-wsl-kit on the owner machine' });
for (const [g, st] of Object.entries(testFacts)) { set(g, st, { detail: 'TEST FACT (HASM_SDK_ENV=test only)' }); }
// The v06 console is the owner's file; v07 is a minimal copy. Parity with v06 behaviour is verified only by the tests against the baseline fixture and by the owner on Windows.
set('console_v06_parity_on_windows', 'NOT_VERIFIED', { detail: 'the console runs on the owner Windows machine; only the fake-SDK tests and the diff against the baseline fixture were run (docs/LOCAL-SDK-CONSOLE-CHANGES.md)' });
// Evidence step (never a gate): the kit's own preflight, only if present, only run and recorded.
const evidence = {};
{
  const pf = path.join(kitDir, 'hasm_local_validate.py'); const py = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x));
  if (!fs.existsSync(pf)) evidence.kit_hasm_local_validate = { status: 'ABSENT' };
  else if (!KIT || !py) evidence.kit_hasm_local_validate = { status: 'NOT_RUN', detail: KIT ? 'python3 not found' : 'only in the kit profile' };
  else { const r = spawnSync(py, ['-I', pf], { cwd: os.tmpdir(), encoding: 'utf8', timeout: 120000, env: { PATH: process.env.PATH } }); evidence.kit_hasm_local_validate = { status: 'EVIDENCE_ONLY', exit: r.status, stdout_tail: String(r.stdout || '').slice(-400), note: 'recorded, never a gate: it cannot make anything pass' }; }
}

// Activation gates: never true here. They are recorded by the owner (section 12 of the Local SDK queue document, docs/LOCAL-SDK-QUEUE.md), not derived from this run.
const nv = (what) => ({ verified: false, status: 'NOT_VERIFIED', needs: what });
const activation_gates = {
  windows_mutex_provider: nv('owner machine: conformance of the real Windows helper plus the owner record'),
  real_sampler: nv('owner machine: real Windows/WSL sampling through the configured sampler'),
  wrapper_on_owner_machine: nv('owner machine: pg boundary wrapper with real PostgreSQL and the dotnet SDK'),
  real_postgresql_through_wrapper: nv('owner machine: a filtered PostgreSQL run through the wrapper (not run here)'),
  owner_activation: nv('the owner records activation; local_workers_enabled stays false until then'),
};
// review R3-L4: no process of the reserved test uids (59900-59999) may remain after the suites (a leftover is killed by pid + start time, and the gate FAILS)
if (skipSuites) { if (!('test_process_residue' in testFacts)) set('test_process_residue', 'NOT_VERIFIED', { detail: '--skip-suites (test environment only): no suites ran' }); }
else { const CL = require('./cleanup'); const left = CL.testProcesses(0); if (left.length) CL.killTestProcesses(0); const fx = CL.scrubFixtures(); const bad = left.length || fx.accounts.length || fx.dirs.length;   // F-08: only what THIS run created (see cleanup.js)
  set('test_process_residue', bad ? 'FAIL' : 'PASS', bad ? { detail: `leftover test processes (killed): ${left.map((i) => `${i.pid}:${i.cmd}`).join('; ').slice(0, 200)}; fixture accounts (removed): ${fx.accounts.join(',')}; fixture dirs (removed): ${fx.dirs.join(',')}` } : { detail: 'no process of THIS run in uids 59900-59999, no test account and no test directory created by this run remains', foreign_processes_left_alone: CL.foreignProcesses().length }); }
// Overall: FAIL if any gate failed; PASS only if EVERY required gate is PASS; otherwise NOT_VERIFIED (a skipped or unverified required gate is never PASS).
const OWNER_ONLY = [...KIT_GATES, 'windows_adapter_hashes', 'windows_adapter_acl', 'boundary_selfcheck', 'wsl_interop_containment', 'release_installed', 'wsl_preflight'];
const REQUIRED = KIT ? Object.keys(gates).filter((n) => !['console_v06_parity_on_windows', 'wsl_conf_hardening'].includes(n)) : Object.keys(gates).filter((n) => !OWNER_ONLY.includes(n) && n !== 'console_v06_parity_on_windows');
const failing = Object.entries(gates).filter(([n, g]) => g.status === 'FAIL' && (KIT || !OWNER_ONLY.includes(n))).map(([n]) => n);
const unverified = REQUIRED.filter((n) => gates[n].status !== 'PASS' && gates[n].status !== 'FAIL');
const overall = failing.length ? 'FAIL' : (unverified.length ? 'NOT_VERIFIED' : 'PASS');
let release = null; try { release = path.basename(fs.readlinkSync(path.resolve(path.dirname(configPath), '..', '..', 'opt', 'hasm-sdk', 'current'))); } catch (e) { try { release = path.basename(fs.readlinkSync('/opt/hasm-sdk/current')); } catch (e2) { /* not installed */ } }
const summary = { schema: 'hasm-local-sdk-validation/1', profile, generated_at: new Date().toISOString(), root: !!IS_ROOT, node: process.version, release, local_workers_enabled_at_validation: installedCfg ? !!(installedCfg.policy && installedCfg.policy.local_workers_enabled) : null,
  test_facts: Object.keys(testFacts), gates, evidence, activation_gates, overall, failing, unverified, note: 'Activation gates are never derived from this run. Windows PowerShell parts and the v06 console parity are NOT VERIFIED unless the owner ran the Windows self-check and the parity review.' };
process.stderr.write(`\n${'GATE'.padEnd(30)} STATUS\n`);
for (const [n, g] of Object.entries(gates)) process.stderr.write(`${n.padEnd(30)} ${g.status}${g.pass !== undefined ? `  (pass ${g.pass}, fail ${g.fail}, skipped ${g.skipped})` : ''}\n`);
for (const [n, g] of Object.entries(activation_gates)) process.stderr.write(`${('activation: ' + n).padEnd(30)} ${g.status}\n`);
process.stderr.write(`OVERALL: ${overall}${unverified.length ? ` (not PASS: ${unverified.join(', ')})` : ''}\n`);
if (summaryOut && KIT && IS_ROOT && installedCfg) { try { require(path.join(REPO, 'scripts/ops/local-sdk/broker/local-sdk-ctl.js')).storeSummary(summary, summaryOut, installedCfg); process.stderr.write(`summary stored (and recorded in the journal): ${summaryOut}\n`); } catch (e) { process.stderr.write(`could not store the summary: ${e.message}\n`); } }
process.stdout.write(JSON.stringify(summary) + '\n');
process.exitCode = overall === 'PASS' ? 0 : (overall === 'FAIL' ? 1 : 4);
