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
];
function copyTree(dst) {
  for (const rel of ['scripts/ops/local-sdk', 'docs/local-sdk']) fs.cpSync(path.join(SRC, rel), path.join(dst, rel), { recursive: true, filter: (s) => !s.includes('node_modules') });
}
function run(root, test) {
  const r = spawnSync(process.execPath, ['--test', '--test-timeout=20000', path.join(root, 'scripts/ops/local-sdk/tests', test)], { encoding: 'utf8', env: { ...process.env, LSB_BROKER_DIR: '', LSB_BOUNDARY_DIR: '' }, timeout: 240000 });
  const m = (k) => Number((/^# (?:pass|fail) (\d+)/m.exec(r.stdout.replace(new RegExp(`^# (?!${k})\\w+ \\d+$`, 'gm'), '')) || [])[1] || 0);
  const num = (k) => { const x = new RegExp(`^# ${k} (\\d+)`, 'm').exec(r.stdout); return x ? Number(x[1]) : 0; };
  return { pass: num('pass'), fail: num('fail'), skipped: num('skipped'), status: r.status, _m: m };
}
const results = [];
for (const m of MUTANTS) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'lsmut-')); copyTree(tmp);
  const f = path.join(tmp, m.file); const src = fs.readFileSync(f, 'utf8');
  const base = run(tmp, m.test);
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
