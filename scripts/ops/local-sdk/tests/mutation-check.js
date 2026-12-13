'use strict';
// Mutation spot checks of the three critical rules. Each mutation is applied to a COPY of the tree; the matching test file must then FAIL (the mutant is killed).
// Output: one JSON object; exit 0 only if every mutant was killed and the unmutated copy passes.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const SRC = path.resolve(__dirname, '..', '..', '..', '..');       // repository root
const MUTANTS = [
  { id: 'single-lock-admission-atomicity', file: 'scripts/ops/local-sdk/broker/broker.js', test: 'broker.test.js',
    from: "const a = await this.lock.acquire(timeoutMs === undefined ? this.cfg.lock.timeout_ms : timeoutMs, `broker-${process.pid}`);", to: 'const a = { handle: { lost: true } };' },
  { id: 'hash-pin', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (h !== pins.files[f])', to: 'if (false)' },
  { id: 'no-root-exec', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (!ROOT_BINARIES.has(bin) && !inPin) throw', to: 'if (false) throw' },
  // review H1: the cluster creation step gets its OWN network namespace (namespace split): the test step can no longer reach the cluster
  { id: 'namespace-split', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "{ id: 'create-cluster', who: 'root', argv: [`${base}/scripts/test-pg/new-test-cluster.sh`]", to: "{ id: 'create-cluster', who: 'root', argv: ['/usr/bin/unshare', '--net', '--', `${base}/scripts/test-pg/new-test-cluster.sh`]" },
  // review H2: a caller-selected boundary config is accepted in production
  { id: 'caller-config-accepted', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: "if (env.HASM_SDK_ENV !== 'test') { const inst = installedConfigPath();", to: "if (false) { const inst = installedConfigPath();" },
  // review M4: the root wrapper ignores local_workers_enabled
  { id: 'workers-flag-ignored', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: '    verifyUnprivAccount(cfg);\n    assertWorkersEnabled(cfg);', to: '    verifyUnprivAccount(cfg);' },
  // admission interface: the SO_PEERCRED uid allow-list check is removed
  { id: 'peer-uid-check-removed', file: 'scripts/ops/local-sdk/broker/admission-front.py', test: 'admission.test.js', from: '            if uid not in allowed:                                   # PEER-UID CHECK (mutation-checked)\n                return\n', to: '            pass\n' },
  // owner decision 2: the dry-run Probe mutex name is accepted as a lock name
  { id: 'probe-mutex-name-accepted', file: 'scripts/ops/local-sdk/broker/config.js', test: 'kit.test.js', from: "if (/probe/i.test(String(l.name))) errs.push(", to: "if (false && /probe/i.test(String(l.name))) errs.push(" },
  // review NEW-H1: git option/command pass-through for the worker (the console allows a git command again)
  { id: 'worker-git-passthrough', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'", to: "    if tool == 'Bash' and str(inp.get('command', '')).startswith('git '): return True, ''\n    return False, f'tool {tool} is not allowed for a worker (no shell, no git, no network, no MCP)'" },
  // review NEW-H1: the repository config allow-list check of the broker-side git is skipped (core.fsmonitor and friends would run)
  { id: 'repo-config-check-skipped', file: 'scripts/ops/local-sdk/task/local-sdk-task.js', test: 'kit.test.js', from: 'if (!checked.has(cwd)) { checkRepoConfig(cwd); checked.add(cwd); }', to: 'if (!checked.has(cwd)) { checked.add(cwd); }' },
  // review NEW2-M2: the mount allow-list of the self-check is not enforced (an unexpected mount, e.g. a relocated drive, no longer refuses the step)
  { id: 'mount-allow-list-not-enforced', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: 'print "unexpected mount " mp " (" ft ")"; bad = 1', to: 'print "unexpected mount " mp " (" ft ")"' },
  // review NEW2-M2: the seccomp filter (AF_VSOCK etc.) is not installed before the worker command
  { id: 'seccomp-removed', file: 'scripts/ops/local-sdk/pg-boundary/sandbox.js', test: 'boundary.test.js', from: '-- python3 -I /.seccomp.py -- "$@"', to: '-- "$@"' },
  // review NEW2-M1: the package cache is not compared with its manifest (a changed package would be restored)
  { id: 'cache-manifest-not-verified', file: 'scripts/ops/local-sdk/pg-boundary/boundary.js', test: 'boundary.test.js', from: 'if (m.files[f] !== h) throw refuse(`CACHE_CHANGED: ${f}`);', to: '' },
  // review NEW2-M3: the validation driver runs the boundary selfcheck from the checkout instead of the installed release
  { id: 'selfcheck-from-checkout', file: 'scripts/ops/local-sdk/tests/validate-driver.js', test: 'installed.test.js', from: "const sc = path.join(cur, 'scripts/ops/local-sdk/pg-boundary/selfcheck.js');", to: "const sc = path.join(REPO, 'scripts/ops/local-sdk/pg-boundary/selfcheck.js');" },
  // review NEW2-L2: a policy-decision timeout in the console hook ALLOWS the tool call (fail open)
  { id: 'hook-timeout-fails-open', file: 'scripts/ops/local-sdk/console/hasm_console_v07.py', test: 'console/test_console_v07.py', from: "    except Exception: return {'hookSpecificOutput': {'hookEventName': 'PreToolUse', 'permissionDecision': 'deny', 'permissionDecisionReason': 'the policy decision timed out (fail closed)'}}", to: "    except Exception: return {}" },
  // review NEW-M1: root writes the pg result into the broker-writable queue directory again (symlink follow)
  { id: 'root-write-through-broker-dir', file: 'scripts/ops/local-sdk/pg-boundary/drain.js', test: 'kit.test.js', from: "writeStatus(cfg.status_root, m[1], m[2], { exit: r.exit, summary: r.summary, at: new Date().toISOString() });", to: "fs.writeFileSync(path.join(dir, n.replace(/\\.req$/, '.done')), JSON.stringify({ exit: r.exit, summary: r.summary }));" },
  // review NEW-M5: a caller-supplied --summary is accepted in production
  { id: 'caller-summary-accepted', file: 'scripts/ops/local-sdk/broker/local-sdk-ctl.js', test: 'kit.test.js', from: "if (a.summary !== undefined && env.HASM_SDK_ENV !== 'test') throw", to: "if (false) throw" },
];
function copyTree(dst) {
  for (const rel of ['scripts/ops/local-sdk', 'docs/local-sdk']) fs.cpSync(path.join(SRC, rel), path.join(dst, rel), { recursive: true, filter: (s) => !s.includes('node_modules') });
}
function run(root, test) {
  if (test.endsWith('.py')) {
    const py = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x)); const dir = path.join(root, 'scripts/ops/local-sdk/tests', path.dirname(test));
    const r = spawnSync(py, ['-W', 'ignore', '-m', 'unittest', path.basename(test, '.py')], { cwd: dir, encoding: 'utf8', env: { ...process.env, HASM_SDK_ENV: 'test' }, timeout: 300000 }); const n = /Ran (\d+) tests?/.exec(r.stderr || ''); const f = /failures=(\d+)/.exec(r.stderr || ''); const e = /errors=(\d+)/.exec(r.stderr || '');
    const fail = (f ? Number(f[1]) : 0) + (e ? Number(e[1]) : 0); return { pass: Math.max(0, (n ? Number(n[1]) : 0) - fail), fail: r.status === 0 ? 0 : Math.max(1, fail), skipped: 0, status: r.status };
  }
  const r = spawnSync(process.execPath, ['--test', '--test-timeout=20000', path.join(root, 'scripts/ops/local-sdk/tests', test)], { encoding: 'utf8', env: { ...process.env, LSB_BROKER_DIR: '', LSB_BOUNDARY_DIR: '' }, timeout: 240000 });
  const m = (k) => Number((/^# (?:pass|fail) (\d+)/m.exec(r.stdout.replace(new RegExp(`^# (?!${k})\\w+ \\d+$`, 'gm'), '')) || [])[1] || 0);
  const num = (k) => { const x = new RegExp(`^# ${k} (\\d+)`, 'm').exec(r.stdout); return x ? Number(x[1]) : 0; };
  return { pass: num('pass'), fail: num('fail'), skipped: num('skipped'), status: r.status, _m: m };
}
const results = []; const baseCache = {};
for (const m of MUTANTS.filter((x) => !process.env.MUT_ONLY || x.id === process.env.MUT_ONLY)) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'lsmut-')); copyTree(tmp);
  const f = path.join(tmp, m.file); const src = fs.readFileSync(f, 'utf8');
  const base = baseCache[m.test] || (baseCache[m.test] = run(tmp, m.test));
  if (!src.includes(m.from)) { results.push({ id: m.id, status: 'ERROR', detail: 'mutation anchor not found' }); fs.rmSync(tmp, { recursive: true, force: true }); continue; }
  fs.writeFileSync(f, src.replace(m.from, m.to));
  const mut = run(tmp, m.test);
  const skippedAll = base.pass === 0;
  results.push({ id: m.id, test: m.test, baseline: { pass: base.pass, fail: base.fail, skipped: base.skipped }, mutant: { pass: mut.pass, fail: mut.fail }, killed: base.fail === 0 && mut.fail > 0, status: skippedAll ? 'NOT_VERIFIED' : (base.fail === 0 && mut.fail > 0 ? 'KILLED' : 'SURVIVED') });
  fs.rmSync(tmp, { recursive: true, force: true });
}
const ok = results.every((r) => r.status === 'KILLED');
process.stdout.write(JSON.stringify({ gate: 'mutation_spot_checks', status: ok ? 'PASS' : (results.some((r) => r.status === 'SURVIVED' || r.status === 'ERROR') ? 'FAIL' : 'NOT_VERIFIED'), results }) + '\n');
process.exitCode = ok ? 0 : 1;
