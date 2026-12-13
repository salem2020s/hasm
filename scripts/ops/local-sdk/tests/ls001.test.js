'use strict';
// LS-001 readiness: shard names with Cloud parity (pinned tools/verify/pg-shard.js), the result verdict (TRX counters + check-shard), the pinned base as a git repository
// (so the pinned scripts/test-pg/common.sh can answer `repo_checkouts`), plus in-file mutants. No PostgreSQL, no dotnet: the TRX files are synthetic.
// LSB_BOUNDARY_DIR points the suite at a mutated copy (used by the mutant test below); LSB_NO_MUTANTS=1 skips the mutant test inside a mutant run.
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const REPO = path.resolve(__dirname, '..', '..', '..', '..');
const BOUNDARY_DIR = process.env.LSB_BOUNDARY_DIR || path.join(__dirname, '..', 'pg-boundary');
const B = require(path.join(BOUNDARY_DIR, 'boundary.js'));
const S = require(path.join(REPO, 'tools', 'verify', 'pg-shard.js'));
const IS_ROOT = process.getuid && process.getuid() === 0;
const rt = IS_ROOT ? test : (name) => test(name, { skip: 'NOT VERIFIED: needs root' });
const SHA = 'c0ffee'.padEnd(40, '0');
const tmp = (p) => fs.mkdtempSync(path.join(os.tmpdir(), p));
const made = []; test.after(() => { for (const d of made) fs.rmSync(d, { recursive: true, force: true }); });
const refused = (fn, re) => assert.throws(fn, (e) => { assert.equal(e.code, 17, e.message); if (re) assert.match(e.message, re); return true; });

// a "pinned base" with the REAL grading tool and the REAL registry of this checkout (what prepare-base exports for a base that contains them)
function toolBase({ omit } = {}) {
  const d = tmp('lspin-'); made.push(d);
  for (const f of [...B.SHARD_TOOL_FILES, '.github/workflows/backend.yml']) { if (f === omit) continue; fs.mkdirSync(path.dirname(path.join(d, f)), { recursive: true }); fs.copyFileSync(path.join(REPO, f), path.join(d, f)); }
  return d;
}
const registry = () => S.loadRegistry(path.join(REPO, '.github/workflows/backend.yml'));
function trx(names, { failed = 0, counters } = {}) {
  const rows = names.map((n, k) => `<UnitTestResult executionId="e${k}" testId="t${k}" testName="${n}" outcome="${k < failed ? 'Failed' : 'Passed'}" />`).join('\n');
  const c = counters || { total: names.length, executed: names.length, passed: names.length - failed, failed, error: 0, timeout: 0, aborted: 0, notExecuted: 0 };
  return `<?xml version="1.0"?><TestRun><Results>\n${rows}\n</Results><ResultSummary outcome="Completed"><Counters ${Object.entries(c).map(([k, v]) => `${k}="${v}"`).join(' ')} /></ResultSummary></TestRun>`;
}
function shardNames(i, n, drop = 0) {
  S.setWeights(S.loadWeights(S.WEIGHTS_FILE)); const reg = registry(); const out = [];
  for (const c of S.shardClasses(reg, i, n)) for (let k = 0; k < reg[c]; k++) out.push(`${S.PREFIX}${c}.M${k}`);
  if (i === 1) out.push(`${S.PREFIX}SafetyGateTests.M0`);
  return out.slice(drop);
}
function resultDir(text) { const d = tmp('lsres-'); made.push(d); if (text !== null) fs.writeFileSync(path.join(d, B.TRX_RESULT_NAME), text); return d; }
const judge = (over) => { const w = tmp('lswork-'); made.push(w); return B.judgeShard({ testOk: true, spec: B.shardSpec('pg-shard-8-of-8'), base: toolBase(), baseSha: SHA, workDir: w, ...over }); };

test('shard names: only pg-shard-<i>-of-<n> (1 <= i <= n <= 32) and class-<Name>; a free substring filter is refused', () => {
  assert.deepEqual(B.shardSpec('pg-shard-8-of-8'), { kind: 'registry', i: 8, n: 8 });
  assert.deepEqual(B.shardSpec('pg-shard-1-of-32'), { kind: 'registry', i: 1, n: 32 });
  assert.deepEqual(B.shardSpec('class-AccessMigrationTests'), { kind: 'class', cls: 'AccessMigrationTests' });
  for (const bad of ['pg-all', 'pg-shard-1', 'pg-shard-9-of-8', 'pg-shard-0-of-8', 'pg-shard-1-of-33', 'pg-shard-01-of-8', 'class-', 'class-A.B', 'class-1Abc', 'AccessMigrationTests', 'class-A|B', '']) refused(() => B.shardSpec(bad), /SHARD_NAME_REFUSED/);
});
test('filter: the registry form equals the Cloud wrapper filter (pinned pg-shard.js with the pinned registry); the class form is class-exact', () => {
  const base = toolBase();
  const cloud = spawnSync(process.execPath, [path.join(REPO, 'tools/verify/pg-shard.js'), 'filter', '--shard', '8', '--of', '8', '--registry', path.join(REPO, '.github/workflows/backend.yml')], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin' } });
  assert.equal(cloud.status, 0, cloud.stderr);
  assert.equal(B.filterForShard(B.shardSpec('pg-shard-8-of-8'), base), cloud.stdout.trim());
  assert.match(B.filterForShard(B.shardSpec('pg-shard-1-of-8'), base), /\|FullyQualifiedName~Hasm\.Database\.IntegrationTests\.SafetyGateTests\.$/);
  assert.equal(B.filterForShard(B.shardSpec('class-AccessMigrationTests'), base), 'FullyQualifiedName~Hasm.Database.IntegrationTests.AccessMigrationTests.');
});
test('filter: a base without the pinned tool is refused; a tool whose filter is not exactly the class list is refused', () => {
  refused(() => B.filterForShard(B.shardSpec('pg-shard-2-of-8'), toolBase({ omit: 'tools/verify/pg-shard-weights.json' })), /SHARD_TOOL_NOT_PINNED/);
  const base = toolBase(); const tool = path.join(base, 'tools/verify/pg-shard.js');
  fs.writeFileSync(tool, fs.readFileSync(tool, 'utf8').replace('if (cmd === "filter") process.stdout.write(filterFor(registry, i, n));', 'if (cmd === "filter") process.stdout.write(filterFor(registry, i, n) + "|FullyQualifiedName~Hasm");'));
  refused(() => B.filterForShard(B.shardSpec('pg-shard-2-of-8'), base), /SHARD_FILTER_REFUSED/);
});
test('verdict: a complete shard with the registered per-class counts passes; the verdict is labelled LOCAL EVIDENCE', () => {
  const j = judge({ resultDir: resultDir(trx(shardNames(8, 8))) });
  assert.equal(j.ok, true, j.verdict); assert.match(j.verdict, /^SHARD PASS \(pg-shard 8\/8: total=\d+ executed=\d+ passed=\d+ failed=0; check-shard/); assert.match(j.verdict, /LOCAL EVIDENCE/);
  assert.equal(j.check.exit, 0); assert.match(j.check.output, /shard 8\/8: \d+ classes executed with the registered counts, all Passed/);
  const j1 = B.judgeShard({ testOk: true, spec: B.shardSpec('pg-shard-1-of-8'), base: toolBase(), baseSha: SHA, workDir: resultDir(null), resultDir: resultDir(trx(shardNames(1, 8))) }); assert.equal(j1.ok, true, j1.verdict);
});
test('verdict: zero tests, a missing test, a failure, a non-zero test step, a missing or linked TRX all FAIL', () => {
  const zero = judge({ resultDir: resultDir(trx([])) }); assert.equal(zero.ok, false); assert.match(zero.verdict, /zero tests ran/);
  const short = judge({ resultDir: resultDir(trx(shardNames(8, 8, 1))) }); assert.equal(short.ok, false); assert.match(short.verdict, /check-shard 8\/8 failed/); assert.match(short.check.output, /expected \d+, found \d+/);
  const failed = judge({ resultDir: resultDir(trx(shardNames(8, 8), { failed: 1 })) }); assert.equal(failed.ok, false); assert.match(failed.verdict, /failed=1/);
  const notrun = judge({ resultDir: resultDir(trx(shardNames(8, 8), { counters: { total: 5, executed: 4, passed: 4, failed: 0, notExecuted: 1 } })) }); assert.equal(notrun.ok, false); assert.match(notrun.verdict, /notExecuted=1/);
  const step = judge({ testOk: false, resultDir: resultDir(trx(shardNames(8, 8))) }); assert.equal(step.ok, false); assert.match(step.verdict, /build or test step failed/);
  const none = judge({ resultDir: resultDir(null) }); assert.equal(none.ok, false); assert.match(none.verdict, /no TRX result/);
  const d = resultDir(null); const real = path.join(d, 'real.trx'); fs.writeFileSync(real, trx(shardNames(8, 8))); fs.symlinkSync(real, path.join(d, B.TRX_RESULT_NAME));
  const linked = judge({ resultDir: d }); assert.equal(linked.ok, false); assert.match(linked.verdict, /no TRX result/);
  const foreignShard = judge({ resultDir: resultDir(trx(shardNames(7, 8))) }); assert.equal(foreignShard.ok, false, 'the results of another shard never pass as shard 8');
});
test('verdict: the class smoke passes only for results of exactly that class', () => {
  const four = [0, 1, 2, 3].map((k) => `${S.PREFIX}AccessMigrationTests.M${k}`); const spec = B.shardSpec('class-AccessMigrationTests');
  const ok = judge({ spec, resultDir: resultDir(trx(four)) }); assert.equal(ok.ok, true, ok.verdict); assert.match(ok.verdict, /^CLASS SMOKE PASS \(class AccessMigrationTests: total=4 executed=4 passed=4 failed=0;/);
  const foreign = judge({ spec, resultDir: resultDir(trx([...four, `${S.PREFIX}AccessMigrationTestsX.M0`])) }); assert.equal(foreign.ok, false); assert.match(foreign.verdict, /outside AccessMigrationTests/);
  const zero = judge({ spec, resultDir: resultDir(trx([])) }); assert.equal(zero.ok, false);
});
test('counters: only the first <Counters> element, digits only', () => {
  assert.deepEqual(B.trxCounters('<Counters total="3" executed="3" passed="2" failed="1" /><Counters total="9" />'), { total: 3, executed: 3, passed: 2, failed: 1 });
  assert.equal(B.trxCounters('<TestRun/>'), null); assert.deepEqual(B.trxCounters('<Counters total="x" passed="-1" />'), {});
});

// ---- the pinned base is a root-owned git repository; the REAL pinned common.sh then answers (no cluster is created: only assert_safe_locations runs)
let PIN_AREA = null;
if (IS_ROOT) { PIN_AREA = fs.mkdtempSync('/var/lib/hasm-ls001-test-'); fs.chmodSync(PIN_AREA, 0o755); made.push(PIN_AREA); }
const head = () => spawnSync('/usr/bin/git', ['-C', REPO, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).stdout.trim();
function safeLocations(base) {
  const root = tmp('lsclu-'); made.push(root);
  return spawnSync('/bin/bash', ['-c', '. "$1/scripts/test-pg/common.sh"; assert_safe_locations; echo SAFE_LOCATIONS_OK', 'sh', base], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin', HASM_TEST_ROOT: path.join(root, 'cluster') } });
}
rt('pinned base: prepare-base makes it a root-owned git repository; the pinned harness answers repo_checkouts; the grading tool and registry are pinned', () => {
  const pinRoot = path.join(PIN_AREA, 'pins'); fs.mkdirSync(pinRoot, { mode: 0o755 }); const sha = head();
  const r = B.prepareBase({ repo: REPO, baseSha: sha, pinRoot });
  for (const f of [...B.SHARD_TOOL_FILES, '.github/workflows/backend.yml', 'scripts/test-pg/common.sh']) assert.ok(r.files[f], `${f} is pinned`);
  const g = fs.lstatSync(path.join(r.dest, '.git')); assert.ok(g.isDirectory() && g.uid === 0);
  const hooks = path.join(r.dest, '.git', 'hooks'); assert.ok(!fs.existsSync(hooks) || fs.readdirSync(hooks).length === 0, 'no hooks are installed (empty template)');
  const v = B.verifyPins(pinRoot, sha); assert.equal(v.base, r.dest);
  const s = safeLocations(r.dest); assert.equal(s.status, 0, s.stderr); assert.match(s.stdout, /SAFE_LOCATIONS_OK/);
  assert.equal(B.filterForShard(B.shardSpec('pg-shard-3-of-8'), r.dest).split('|').length, S.shardClasses(registry(), 3, 8).length);
  // a base WITHOUT the repository (older release) is refused up front, and the pinned harness itself would refuse it
  const bare = path.join(PIN_AREA, 'bare'); fs.mkdirSync(bare); spawnSync('/usr/bin/cp', ['-a', path.join(r.dest, 'scripts'), bare]);
  const sb = safeLocations(bare); assert.notEqual(sb.status, 0); assert.match(sb.stderr, /Cannot determine the checkouts/);
  fs.rmSync(path.join(r.dest, '.git'), { recursive: true, force: true }); refused(() => B.verifyPins(pinRoot, sha), /PINNED_BASE_NOT_A_REPOSITORY/);
});
// ---- the PostgreSQL client tools some suite classes start (pg_dump/pg_restore through PATH, e.g. OldSchemaRestore0051DrillTests of pg-shard-8-of-8) resolve INSIDE the minimal root
// as the unprivileged uid: /usr/bin/pg_dump is the Debian pg_wrapper (perl), which must work without the host /etc/postgresql*. No server is started.
const PGW = ['/usr/bin/pg_dump', '/usr/bin/pg_restore'].every((p) => fs.existsSync(p));
const rtpg = IS_ROOT && PGW && spawnSync('/usr/bin/getent', ['passwd', '59911'], { encoding: 'utf8' }).status !== 0 ? test : (name) => test(name, { skip: !IS_ROOT ? 'NOT VERIFIED: needs root' : (!PGW ? 'NOT VERIFIED: /usr/bin/pg_dump or pg_restore not installed here' : 'NOT VERIFIED: test uid 59911 is held by another account') });
rtpg('sandbox: pg_dump and pg_restore (pg_wrapper) run as the unprivileged uid inside the minimal root and report PostgreSQL 16', () => {
  const cfg = { unpriv: { user: 'lsdkls01', uid: 59911, gid: 59911 }, work_root: path.join(PIN_AREA, 'work'), limits: B.DEFAULT_LIMITS }; fs.mkdirSync(cfg.work_root, { mode: 0o755, recursive: true });
  B.ensureUnprivUser(cfg);
  try {
    for (const tool of ['/usr/bin/pg_dump', '/usr/bin/pg_restore']) {
      const r = B.runStep(B.unprivArgv(cfg, [tool, '--version'], { net: 'private', timeout_s: 120 }), {});
      assert.equal(r.status, 0, `${tool}: ${r.stderr}`); assert.match(r.stdout, /\(PostgreSQL\) 16\./, `${tool} resolves to PostgreSQL 16 inside the sandbox`);
    }
  } finally { spawnSync('/usr/sbin/userdel', ['lsdkls01']); spawnSync('/usr/sbin/groupdel', ['lsdkls01']); }
});

// ---- issue-ls001.js: the LS-001 reservation is minted at issue time from the reviewed template and validated by the verifier
const ISSUE = path.join(__dirname, '..', 'task', 'issue-ls001.js'); const VERIFY = path.join(REPO, 'scripts', 'ops', 'local-sdk-verify.js');
const TPL = path.join(REPO, 'docs', 'local-sdk', 'ls-001', 'LS-001.reservation.json');
const PINNED_BASE = /"base_sha":\s*"([0-9a-f]{40})"/.exec(fs.readFileSync(TPL, 'utf8'))[1];
const issue = (...a) => { const r = spawnSync(process.execPath, [ISSUE, ...a], { encoding: 'utf8' }); return { code: r.status, out: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
const args = (out, over = {}) => Object.entries({ '--base-sha': PINNED_BASE, '--issued-at': '2026-12-13T15:00:00Z', '--cloud-session': 'session_TEST', '--lock-seq': '7', '--suffix': 'ab12', '--out': out, ...over }).flat();
test('LS-001 template: pins one base_sha, read-only scope, the smoke class and the representative shard, and only issue-time placeholders', () => {
  const t = fs.readFileSync(TPL, 'utf8'); const r = JSON.parse(t);
  assert.deepEqual([...new Set(t.match(/@[A-Z0-9_]+@/g))].sort(), ['@4HEX@', '@CLAIM_DEADLINE@', '@CLOUD_SESSION@', '@EXPIRES_AT@', '@ISSUED_AT@', '@ISSUED_AT_COMPACT@', '@LOCK_SEQ@']);
  assert.deepEqual(r.allowed_files, ['docs/evidence/ls-001/**']); assert.equal(r.resources.pg_workers, 2); assert.equal(r.branch, 'local/LS-001-pg-validation'); assert.equal(r.status, 'RESERVED');
  assert.deepEqual(r.expected_tests, ['class-AccessMigrationTests', 'pg-shard-8-of-8']); for (const s of r.expected_tests) assert.ok(B.shardSpec(s));
});
test('issue-ls001: mints a reservation the verifier accepts (claim 24 h, expiry 48 h) and writes the attestation text; refuses overwrite', () => {
  const d = tmp('lsiss-'); made.push(d); const out = path.join(d, 'r.json');
  const r = issue(...args(out)); assert.equal(r.code, 0, JSON.stringify(r.out)); assert.equal(r.out.reservation_id, 'RSV-20261213T150000Z-ab12');
  assert.equal(r.out.claim_deadline, '2026-12-14T15:00:00Z'); assert.equal(r.out.expires_at, '2026-12-15T15:00:00Z');
  const bytes = fs.readFileSync(out, 'utf8'); const rsv = JSON.parse(bytes); assert.equal(rsv.lock_seq, 7); assert.equal(rsv.issued_by, 'cloud-lead:session_TEST'); assert.equal(rsv.base_sha, PINNED_BASE);
  const v = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', out, '--authoring', '--now', '2026-12-15T14:59:00Z'], { encoding: 'utf8' }); assert.equal(v.status, 0, v.stdout);
  const late = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', out, '--authoring', '--now', '2026-12-15T15:00:01Z'], { encoding: 'utf8' }); assert.equal(late.status, 11, 'expired after 48 h');
  const att = fs.readFileSync(`${out}.attestation.txt`, 'utf8'); assert.ok(att.includes(r.out.sha256) && att.includes('make-facts.js') && att.includes('--lock-seq 7') && att.includes('local-sdk-coordination'));
  const again = issue(...args(out, { '--suffix': 'cd34' })); assert.notEqual(again.code, 0); assert.equal(fs.readFileSync(out, 'utf8'), bytes, 'an existing reservation file is never overwritten');
});
test('issue-ls001: refuses another base_sha than the reviewed template, malformed times, sessions, lock_seq and unknown arguments (exit 2, nothing written)', () => {
  const d = tmp('lsiss-'); made.push(d); const out = path.join(d, 'r.json');
  for (const over of [{ '--base-sha': 'a'.repeat(40) }, { '--issued-at': '2026-02-30T10:00:00Z' }, { '--issued-at': '2026-12-13T15:00:00.000Z' }, { '--cloud-session': 'x y' }, { '--lock-seq': '0' }, { '--suffix': 'XYZ1' }, { '--claim-hours': '48' }, { '--extra': '1' }]) {
    const r = issue(...args(out, over)); assert.equal(r.code, 2, JSON.stringify([over, r.out])); assert.ok(!fs.existsSync(out));
  }
});

// ---- mutants: each mutation of a copy of the boundary must make this suite FAIL
const MUTANTS = [
  { id: 'zero-tests-accepted', from: "if (!(n('total') > 0)) problems.push(", to: "if (false) problems.push(" },
  { id: 'check-shard-ignored', from: 'if (r.status !== 0) problems.push(`check-shard', to: 'if (false) problems.push(`check-shard' },
  { id: 'free-shard-filter', from: 'throw refuse(`SHARD_NAME_REFUSED:', to: 'return { kind: \'class\', cls: String(shard) }; throw refuse(`SHARD_NAME_REFUSED:' },
  { id: 'filter-not-cross-checked', from: "if (f.stdout.trim() !== expect) throw", to: "if (false) throw" },
  { id: 'pinned-base-not-a-repo', from: "[['init', '-q', '--template=', '-b', 'pinned'], ['add', '-A'], ['commit', '-q', '--no-verify', '-m', `pinned base ${baseSha}`]]", to: '[]', root: true },
];
const mt = process.env.LSB_NO_MUTANTS ? (name) => test(name, { skip: 'inside a mutant run' }) : test;
mt('mutants: every mutation of the boundary is killed by this suite', { timeout: 600000 }, () => {
  const src = path.join(__dirname, '..'); const killed = [];
  for (const m of MUTANTS) {
    if (m.root && !IS_ROOT) continue;
    const copy = tmp(`lsmut-${m.id}-`); made.push(copy); fs.cpSync(src, copy, { recursive: true, filter: (p) => !/\/(tests|console)(\/|$)/.test(p.slice(src.length)) });
    const f = path.join(copy, 'pg-boundary', 'boundary.js'); const t = fs.readFileSync(f, 'utf8'); assert.equal(t.split(m.from).length, 2, `mutant ${m.id}: anchor must occur exactly once`);
    fs.writeFileSync(f, t.replace(m.from, m.to));
    const r = spawnSync(process.execPath, ['--test', __filename], { encoding: 'utf8', env: { ...Object.fromEntries(Object.entries(process.env).filter(([k]) => k !== 'NODE_TEST_CONTEXT')), LSB_BOUNDARY_DIR: path.join(copy, 'pg-boundary'), LSB_NO_MUTANTS: '1' }, timeout: 300000 });
    assert.notEqual(r.status, 0, `mutant ${m.id} survived:\n${(r.stdout || '').slice(-800)}`); killed.push(m.id);
  }
  assert.ok(killed.length >= (IS_ROOT ? MUTANTS.length : MUTANTS.length - 1));
});
