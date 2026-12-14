'use strict';
// Local PG runner tooling: class-exact filter, source discovery, strict TRX gate (scripts/test-pg/local-pg-gate.js) and the fixed wrapper (local-pg-test.sh) with a stub harness.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path');
const TP = path.resolve(__dirname, '..', '..', 'test-pg');
const G = require(path.join(TP, 'local-pg-gate.js'));
const P = 'Hasm.Database.IntegrationTests.';

const SRC = `namespace Hasm.Database.IntegrationTests;
public class AlphaTests : B {
    [PostgresFact] public async Task A1() {}
    [PostgresRoleFact] public async Task A2() {}
    [PostgresTheory]
    [InlineData(1)] [InlineData(2)]
    [InlineData(3)]
    public async Task A3(int x) {}
    internal sealed class FakeHelper { [Fact] public void H() {} }
}
public class AlphaAccessTests : B {
    [PostgresFact] public async Task B1() {}
}
public class NewDynTests : B {
    [PostgresTheory]
    [MemberData(nameof(Rows))]
    public async Task D1(int x) {}
}
`;
const REG = 'EXPECTED = {\n  "AlphaTests": 5,\n  "AlphaAccessTests": 1,\n}\n';
function trx(rows, counters) {
  const c = counters || { total: rows.length, executed: rows.filter(r => r[1] !== 'NotExecuted').length, passed: rows.filter(r => r[1] === 'Passed').length, failed: rows.filter(r => r[1] === 'Failed').length, notExecuted: rows.filter(r => r[1] === 'NotExecuted').length };
  const attr = Object.entries(c).map(([k, v]) => `${k}="${v}"`).join(' ');
  return `<TestRun><Results>${rows.map(([n, o, msg]) => `<UnitTestResult testName="${P}${n}" outcome="${o}">${msg ? `<Output><ErrorInfo><Message>${msg}</Message></ErrorInfo></Output>` : ''}</UnitTestResult>`).join('')}</Results><ResultSummary><Counters ${attr} /></ResultSummary></TestRun>`;
}
function tree() {
  const t = fs.mkdtempSync(path.join(os.tmpdir(), 'lpg-')); fs.chmodSync(t, 0o755);
  const src = path.join(t, 'src'); fs.mkdirSync(src); fs.writeFileSync(path.join(src, 'T.cs'), SRC); fs.writeFileSync(path.join(t, 'backend.yml'), REG);
  return { t, src, reg: path.join(t, 'backend.yml'), disc: () => G.discover(src, path.join(t, 'backend.yml')) };
}
const five = ['AlphaTests.A1', 'AlphaTests.A2', 'AlphaTests.A3(x: 1)', 'AlphaTests.A3(x: 2)', 'AlphaTests.A3(x: 3)'].map(n => [n, 'Passed']);

test('filter is class-exact: trailing dot, never a substring of another class, invalid names refused', () => {
  assert.equal(G.filterFor(['AlphaTests', 'NewDynTests']), `FullyQualifiedName~${P}AlphaTests.|FullyQualifiedName~${P}NewDynTests.`);
  assert.ok(!`${P}AlphaAccessTests.B1`.includes(`${P}AlphaTests.`), 'AlphaTests. does not select AlphaAccessTests');
  for (const bad of ['', 'A B', 'A|B', 'A.B', '../x', 'A~']) assert.throws(() => G.filterFor([bad]), /invalid class name/);
  assert.throws(() => G.filterFor([]), /at least one/);
});

test('discovery from source: facts, InlineData rows (also several per line), nested helper classes ignored, MemberData not derivable, registry numbers attached', () => {
  const d = tree().disc().classes;
  assert.deepEqual(d.AlphaTests, { registry: 5, source: 5, in_source: true, methods: 3 });
  assert.equal(d.AlphaAccessTests.source, 1); assert.equal(d.NewDynTests.registry, null); assert.equal(d.NewDynTests.source, null); assert.ok(!d.FakeHelper);
});

test('discovery against the real source agrees with the Cloud registry for every derivable class', () => {
  const d = G.discover(path.resolve(__dirname, '..', '..', '..', 'tests/integration/Hasm.Database.IntegrationTests'), path.resolve(__dirname, '..', '..', '..', '.github/workflows/backend.yml')).classes;
  const reg = Object.entries(d).filter(([, v]) => v.registry != null); assert.ok(reg.length > 400);
  const off = reg.filter(([, v]) => v.in_source && v.source != null && v.source !== v.registry); assert.deepEqual(off, []);
});

test('gate PASS: exact counts from registry; a newly authored class uses explicit expected-count evidence', () => {
  const t = tree();
  const r = G.check(trx(five), ['AlphaTests'], {}, t.disc()); assert.equal(r.verdict, 'PASS', JSON.stringify(r)); assert.equal(r.classes.AlphaTests.expected_from, 'registry');
  const n = G.check(trx([['NewDynTests.D1(x: 1)', 'Passed'], ['NewDynTests.D1(x: 2)', 'Passed']]), ['NewDynTests'], { NewDynTests: 2 }, t.disc()); assert.equal(n.verdict, 'PASS'); assert.equal(n.classes.NewDynTests.expected_from, 'explicit');
  assert.equal(G.check(trx([['NewDynTests.D1(x: 1)', 'Passed']]), ['NewDynTests'], { NewDynTests: 2 }, t.disc()).verdict, 'FAIL', 'executed != explicit expected');
});

test('gate refuses: unknown class, new class without derivable count or --expect, --expect contradicting the registry', () => {
  const t = tree();
  assert.match(G.check(trx(five), ['Nope'], {}, t.disc()).problems.join(), /not a test class/);
  assert.match(G.check(trx([]), ['NewDynTests'], {}, t.disc()).problems.join(), /pass --expect NewDynTests=<N>/);
  assert.match(G.check(trx(five), ['AlphaTests'], { AlphaTests: 4 }, t.disc()).problems.join(), /contradicts the registry/);
});

test('gate FAIL: skipped / not executed, failed (reported with message), count mismatch, foreign class, missing or unclean counters', () => {
  const t = tree();
  const skipped = five.slice(); skipped[1] = ['AlphaTests.A2', 'NotExecuted'];
  const a = G.check(trx(skipped), ['AlphaTests'], {}, t.disc()); assert.equal(a.verdict, 'FAIL'); assert.match(a.problems.join(), /NotExecuted/);
  const failed = five.slice(); failed[0] = ['AlphaTests.A1', 'Failed', 'Assert.Equal() Failure&#xD;&#xA;x'];
  const b = G.check(trx(failed), ['AlphaTests'], {}, t.disc()); assert.equal(b.verdict, 'FAIL'); assert.equal(b.failures[0].test, `${P}AlphaTests.A1`); assert.match(b.failures[0].message, /Assert\.Equal/);
  assert.match(G.check(trx(five.slice(0, 4)), ['AlphaTests'], {}, t.disc()).problems.join(), /expected 5 \(registry\), executed 4/);
  assert.match(G.check(trx([...five, ['AlphaAccessTests.B1', 'Passed']]), ['AlphaTests'], {}, t.disc()).problems.join(), /AlphaAccessTests: 1 result\(s\) outside/);
  assert.match(G.check(trx(five, { total: 5, executed: 5, passed: 5, failed: 0, notExecuted: 1 }), ['AlphaTests'], {}, t.disc()).problems.join(), /counters not clean/);
  assert.match(G.check('<TestRun/>', ['AlphaTests'], {}, t.disc()).problems.join(), /no test result/);
});


// ---- recursive discovery (subdirectories such as Lw13/)
const SUB = 'namespace Hasm.Database.IntegrationTests;\npublic class LwTests : B {\n    [PostgresFact] public async Task L1() {}\n    [PostgresFact] public async Task L2() {}\n}\n';
const oldFlat = (dir) => fs.readdirSync(dir).filter(n => n.endsWith('.cs')).length;   // the previous behaviour: top-level files only
test('recursive discovery: top-level and subdirectory classes are both found; registry reconciliation and the gate treat a subdirectory class like a top-level one', () => {
  const t = tree(); fs.mkdirSync(path.join(t.src, 'Lw13', 'Deep'), { recursive: true });
  fs.writeFileSync(path.join(t.src, 'Lw13', 'L.cs'), SUB); fs.writeFileSync(path.join(t.src, 'Lw13', 'Deep', 'D.cs'), SUB.replace('LwTests', 'DeepTests'));
  const d = t.disc().classes;
  assert.deepEqual(d.LwTests, { registry: null, source: 2, in_source: true, methods: 2 }); assert.equal(d.DeepTests.source, 2); assert.equal(d.AlphaTests.source, 5);
  assert.deepEqual(Object.keys(G.discoverSource(t.src)).sort(), ['AlphaAccessTests', 'AlphaTests', 'DeepTests', 'LwTests', 'NewDynTests']);
  assert.deepEqual(G.listSources(t.src), ['Lw13/Deep/D.cs', 'Lw13/L.cs', 'T.cs']);
  // missing from the registry fails closed exactly like a top-level class: a TRX with a wrong count fails, a right count passes only by source/explicit evidence
  const ok = G.check(trx([['LwTests.L1', 'Passed'], ['LwTests.L2', 'Passed']]), ['LwTests'], {}, t.disc()); assert.equal(ok.verdict, 'PASS'); assert.equal(ok.classes.LwTests.expected_from, 'source');
  assert.equal(G.check(trx([['LwTests.L1', 'Passed']]), ['LwTests'], {}, t.disc()).verdict, 'FAIL');
  assert.match(G.check(trx([['LwTests.L1', 'Passed']]), ['LwTests'], { LwTests: 3 }, t.disc()).problems.join(), /differs from the 2 cases derived/);
  // a dynamic theory in a subdirectory without registry/--expect is refused exactly like a top-level one
  fs.writeFileSync(path.join(t.src, 'Lw13', 'M.cs'), 'namespace Hasm.Database.IntegrationTests;\n' + SRC.slice(SRC.indexOf('public class NewDynTests')).replace('NewDynTests', 'SubDynTests'));
  assert.match(G.check(trx([]), ['SubDynTests'], {}, t.disc()).problems.join(), /pass --expect SubDynTests=<N>/);
  // negative control: the old non-recursive scan would have seen only the top-level file
  assert.equal(oldFlat(t.src), 1); assert.ok(G.listSources(t.src).length > oldFlat(t.src));
});
test('recursive discovery golden: the real repository yields the same classes and counts as the top-level-only scan, and its registry reconciliation is unchanged', () => {
  const src = path.resolve(__dirname, '..', '..', '..', 'tests/integration/Hasm.Database.IntegrationTests');
  const files = G.listSources(src); const top = files.filter(f => !f.includes('/'));
  assert.deepEqual(top, fs.readdirSync(src).filter(n => n.endsWith('.cs')).sort(), 'every top-level file is still listed, in the same order');
  // reference: scan only the top-level files through a copy that has no subdirectories
  const flat = fs.mkdtempSync(path.join(os.tmpdir(), 'lpg-flat-')); for (const f of top) fs.copyFileSync(path.join(src, f), path.join(flat, f));
  const before = G.discoverSource(flat), after = G.discoverSource(src);
  for (const [k, v] of Object.entries(before)) { const { file: _a, ...x } = v; const { file: _b, ...y } = after[k] || {}; assert.deepEqual(y, x, k); }
  assert.ok(Object.keys(after).length >= Object.keys(before).length, 'superset');
  const reg = path.resolve(__dirname, '..', '..', '..', '.github/workflows/backend.yml');
  assert.deepEqual(Object.entries(G.discover(src, reg).classes).filter(([k, v]) => k in before && v.registry != null && v.source != null && v.source !== v.registry), []);
});
test('recursive discovery fails closed: symlinked file or directory, duplicate class across directories, depth bound; bin/obj/node_modules are skipped; same-directory partial classes still merge', () => {
  const t = tree(); const sub = path.join(t.src, 'Lw13'); fs.mkdirSync(sub);
  fs.writeFileSync(path.join(sub, 'L.cs'), SUB);
  for (const n of ['bin', 'obj', 'node_modules']) { fs.mkdirSync(path.join(t.src, n)); fs.writeFileSync(path.join(t.src, n, 'Gen.cs'), SUB.replace('LwTests', 'GenTests')); }
  assert.ok(!('GenTests' in G.discoverSource(t.src)), 'bin/obj/node_modules are not scanned');
  fs.writeFileSync(path.join(sub, 'L2.cs'), SUB.replace('L1', 'M1').replace('L2', 'M2'));   // same directory, same class: merges (partial)
  assert.equal(G.discoverSource(t.src).LwTests.methods, 4);
  fs.writeFileSync(path.join(t.src, 'Dup.cs'), SUB);   // same class name, different directory
  assert.throws(() => G.discoverSource(t.src), e => e.refusal && /declared in two directories/.test(e.message)); fs.rmSync(path.join(t.src, 'Dup.cs'));
  fs.symlinkSync(path.join(sub, 'L.cs'), path.join(t.src, 'Link.cs'));
  assert.throws(() => G.discoverSource(t.src), e => e.refusal && /symlink/.test(e.message)); fs.rmSync(path.join(t.src, 'Link.cs'));
  fs.symlinkSync(sub, path.join(t.src, 'LinkDir'));
  assert.throws(() => G.discoverSource(t.src), e => e.refusal && /symlink/.test(e.message)); fs.rmSync(path.join(t.src, 'LinkDir'));
  const root = path.join(t.t, 'rootlink'); fs.symlinkSync(t.src, root);
  assert.throws(() => G.discoverSource(root), e => e.refusal && /symlink/.test(e.message));
  let deep = t.src; for (let i = 0; i < 10; i++) { deep = path.join(deep, 'd' + i); fs.mkdirSync(deep); }
  assert.throws(() => G.listSources(t.src), e => e.refusal && /deeper than/.test(e.message));
  // the CLI turns a refusal into exit 2
  const r = spawnSync('node', [path.join(TP, 'local-pg-gate.js'), 'discover', '--src', t.src, '--registry', t.reg], { encoding: 'utf8' }); assert.equal(r.status, 2); assert.match(r.stderr, /deeper than/);
});

// ---- namespace rule, block-scoped namespaces, bounds, helper-class duplicates
const FLAT = 'Hasm.Database.IntegrationTests';
const gateCli = (t, ...a) => spawnSync('node', [path.join(TP, 'local-pg-gate.js'), ...a, '--src', t.src, '--registry', t.reg], { encoding: 'utf8' });
test('namespace rule: a test class in a folder-derived or missing namespace is refused early (exit 2, before any build) by discover, plan and check; flat file-scoped and block-scoped namespaces work', () => {
  const t = tree(); fs.mkdirSync(path.join(t.src, 'Lw13')); fs.writeFileSync(path.join(t.t, 'x.trx'), trx(five));
  fs.writeFileSync(path.join(t.src, 'Lw13', 'L.cs'), SUB.replace('namespace ' + FLAT + ';', 'namespace ' + FLAT + '.Lw13;'));
  assert.throws(() => G.discoverSource(t.src), e => e.refusal && /LwTests.*namespace Hasm\.Database\.IntegrationTests\.Lw13.*flat namespace/.test(e.message));
  for (const a of [['discover'], ['plan', '--class', 'AlphaTests'], ['check', '--class', 'AlphaTests', '--trx', path.join(t.t, 'x.trx')]]) { const r = gateCli(t, ...a); assert.equal(r.status, 2, a[0] + r.stderr); assert.match(r.stderr, /flat namespace/); assert.equal(r.stdout, ''); }
  // block-scoped folder-derived namespace is refused too (not silently invisible)
  fs.writeFileSync(path.join(t.src, 'Lw13', 'L.cs'), 'namespace ' + FLAT + '.Lw13\n{\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n    }\n}\n');
  assert.throws(() => G.discoverSource(t.src), /flat namespace/);
  // no namespace at all
  fs.writeFileSync(path.join(t.src, 'Lw13', 'L.cs'), 'public class LwTests : B {\n    [PostgresFact] public async Task L1() {}\n}\n');
  assert.throws(() => G.discoverSource(t.src), /\(none\)/);
  // block-scoped flat namespace is discovered (nested helper class at deeper indentation ignored), also in a subdirectory
  fs.writeFileSync(path.join(t.src, 'Lw13', 'L.cs'), 'namespace ' + FLAT + '\n{\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n        [PostgresTheory]\n        [InlineData(1)] [InlineData(2)]\n        public async Task L2(int x) {}\n        internal class Hidden { [Fact] public void H() {} }\n    }\n    public class LwMoreTests : B {\n        [PostgresFact] public async Task M1() {}\n    }\n}\n');
  const d = G.discoverSource(t.src); assert.equal(d.LwTests.cases, 3); assert.equal(d.LwTests.methods, 2); assert.ok(!d.Hidden); assert.equal(d.LwMoreTests.cases, 1); assert.equal(gateCli(t, 'discover').status, 0);
  // a class merged from two files of one directory with different namespaces is refused (one flat, one not)
  fs.writeFileSync(path.join(t.src, 'Lw13', 'P.cs'), 'namespace Other.Ns;\npublic partial class LwTests : B {\n    [PostgresFact] public async Task P1() {}\n}\n');
  assert.throws(() => G.discoverSource(t.src), /Other\.Ns/); fs.rmSync(path.join(t.src, 'Lw13', 'P.cs'));
  // helper classes (no tests) in a wrong namespace never block
  fs.writeFileSync(path.join(t.src, 'Lw13', 'H.cs'), 'namespace Other.Ns;\npublic class Helper { public void X() {} }\n');
  assert.ok(G.discoverSource(t.src).LwTests);
});
test('same-named helper classes without tests in different directories do not block discovery; two TEST classes of one name still do', () => {
  const t = tree(); for (const d of ['A', 'B']) { fs.mkdirSync(path.join(t.src, d)); fs.writeFileSync(path.join(t.src, d, 'H.cs'), 'namespace ' + FLAT + ';\npublic class Fixture { public void X() {} }\n'); }
  assert.ok(G.discoverSource(t.src).AlphaTests); assert.equal(gateCli(t, 'discover').status, 0);
  fs.writeFileSync(path.join(t.src, 'A', 'H.cs'), SUB.replace('LwTests', 'Fixture')); fs.writeFileSync(path.join(t.src, 'B', 'H.cs'), SUB.replace('LwTests', 'Fixture'));
  assert.throws(() => G.discoverSource(t.src), /declared in two directories/);
  fs.writeFileSync(path.join(t.src, 'B', 'H.cs'), 'namespace ' + FLAT + ';\npublic class Fixture { public void X() {} }\n');   // one with tests, one helper: not ambiguous
  assert.equal(G.discoverSource(t.src).Fixture.file, 'A/H.cs');
});
test('bounds: more than 2000 directories and more than 5000 .cs files are refused', () => {
  const t = tree(); for (let i = 0; i < 2001; i++) fs.mkdirSync(path.join(t.src, 'd' + i));
  assert.throws(() => G.listSources(t.src), e => e.refusal && /more than 2000 directories/.test(e.message));
  const u = tree(); for (let i = 0; i < 4999; i++) fs.writeFileSync(path.join(u.src, 'f' + i + '.cs'), '');
  assert.equal(G.listSources(u.src).length, 5000, 'exactly 5000 files (T.cs + 4999) is allowed');
  fs.writeFileSync(path.join(u.src, 'one-more.cs'), '');
  assert.throws(() => G.listSources(u.src), e => e.refusal && /more than 5000 .cs files/.test(e.message));
});

test('namespace parser: UTF-8 BOM (also with CRLF) is stripped; trailing comments allowed; unrecognised namespace lines and the block indentation rule are fail-closed', () => {
  const t = tree(); const sub = path.join(t.src, 'Lw13'); fs.mkdirSync(sub); const f = path.join(sub, 'L.cs');
  const body = '    [PostgresFact] public async Task L1() {}\n}\n';
  const ok = (text) => { fs.writeFileSync(f, text); const d = G.discoverSource(t.src); assert.equal(d.LwTests.cases, 1, JSON.stringify(text.slice(0, 60))); };
  ok('\uFEFFnamespace ' + FLAT + ';\npublic class LwTests : B {\n' + body);                                  // BOM, file-scoped
  ok('\uFEFFnamespace ' + FLAT + ';\r\npublic class LwTests : B {\r\n' + body.replace(/\n/g, '\r\n'));    // BOM + CRLF
  ok('\uFEFFnamespace ' + FLAT + '\r\n{\r\n    public class LwTests : B {\r\n        [PostgresFact] public async Task L1() {}\r\n    }\r\n}\r\n');   // BOM, block-scoped
  ok('namespace ' + FLAT + '; // tests\npublic class LwTests : B {\n' + body);
  ok('namespace ' + FLAT + '; /* tests */\npublic class LwTests : B {\n' + body);
  ok('namespace ' + FLAT + ' { // block\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n    }\n}\n');
  ok('namespace ' + FLAT + ' // c\n{\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n    }\n}\n');
  // the BOM must not hide a wrong namespace either
  fs.writeFileSync(f, '\uFEFFnamespace ' + FLAT + '.Lw13;\npublic class LwTests : B {\n' + body); assert.throws(() => G.discoverSource(t.src), /flat namespace/);
  // unknown forms are refused, never silently skipped
  for (const bad of ['namespace ' + FLAT + ' { namespace Inner {', 'namespace Hasm.Database\n{ // split\n', 'namespace ' + FLAT + ' garbage;', 'namespace ' + FLAT, 'namespace ' + FLAT + '; int x;', '  namespace Foo.Bar; ']) {
    if (bad === 'namespace ' + FLAT || bad === 'namespace Hasm.Database\n{ // split\n') continue;   // valid block-scoped heads (brace on the next line)
    fs.writeFileSync(f, bad + '\npublic class LwTests : B {\n' + body); assert.throws(() => G.discoverSource(t.src), /unrecognised namespace declaration/, bad);
  }
  // block-scoped indentation rule: a class at a deeper indentation than the first class of the block is not a top-level class and is ignored
  fs.writeFileSync(f, 'namespace ' + FLAT + '\n{\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n        public class Inner : B {\n            [PostgresFact] public async Task I1() {}\n        }\n    }\n}\n');
  assert.deepEqual(Object.keys(G.discoverSource(t.src)).filter(k => k.startsWith('Inner') || k.startsWith('Lw')), ['LwTests']);
  // and a second class at the same indentation is found
  fs.writeFileSync(f, 'namespace ' + FLAT + '\n{\n    public class LwTests : B {\n        [PostgresFact] public async Task L1() {}\n    }\n    public class LwTwoTests : B {\n        [PostgresFact] public async Task T1() {}\n    }\n}\n');
  assert.ok(G.discoverSource(t.src).LwTwoTests);
});

// ---- the wrapper with a stub harness (needs a non-root user: the wrapper refuses root, like the real runner)
function wrapperTree(stubBody, dotnetBody = 'exit 0') {
  const w = fs.mkdtempSync(path.join(os.tmpdir(), 'lpgw-')); fs.chmodSync(w, 0o777);
  const sp = path.join(w, 'scripts/test-pg'); fs.mkdirSync(sp, { recursive: true }); fs.mkdirSync(path.join(w, 'tests/integration/Hasm.Database.IntegrationTests'), { recursive: true }); fs.mkdirSync(path.join(w, '.github/workflows'), { recursive: true });
  for (const f of ['local-pg-test.sh', 'local-pg-gate.js']) fs.copyFileSync(path.join(TP, f), path.join(sp, f));
  fs.chmodSync(path.join(sp, 'local-pg-test.sh'), 0o755);
  fs.writeFileSync(path.join(w, 'tests/integration/Hasm.Database.IntegrationTests/T.cs'), SRC); fs.writeFileSync(path.join(w, '.github/workflows/backend.yml'), REG);
  fs.mkdirSync(path.join(w, 'bin')); fs.writeFileSync(path.join(w, 'bin/dotnet'), `#!/usr/bin/env bash\necho "$@" >> "${w}/dotnet.args"\n${dotnetBody}\n`, { mode: 0o755 });
  fs.writeFileSync(path.join(sp, 'run-oneshot.sh'), `#!/usr/bin/env bash\necho "$@" > "${w}/stub.args"; echo "W=$HASM_ISO_WORKERS" >> "${w}/stub.args"\n${stubBody}\n`, { mode: 0o755 });
  const rec = (dir) => { fs.chmodSync(dir, 0o777); for (const e of fs.readdirSync(dir, { withFileTypes: true })) { const p = path.join(dir, e.name); if (e.isDirectory()) rec(p); else fs.chmodSync(p, 0o755); } }; rec(w);
  return w;
}
function runWrapper(w, args, extraEnv = {}) {
  const cmd = ['bash', path.join(w, 'scripts/test-pg/local-pg-test.sh'), ...args];
  const argv = process.getuid() === 0 ? ['setpriv', '--reuid=65534', '--regid=65534', '--clear-groups', ...cmd] : cmd;
  return spawnSync(argv[0], argv.slice(1), { encoding: 'utf8', env: { PATH: `${path.join(w, 'bin')}:${process.env.PATH}`, HOME: w, TMPDIR: os.tmpdir(), ...extraEnv } });
}
const writeTrx = (rows, rc = 4) => `d="$HASM_ONESHOT_RESULTS/hasm-pg1-ABC123"; mkdir -p "$d"; cat > "$d/pg-integration.trx" <<'EOT'\n${trx(rows)}\nEOT\nexit ${rc}`;
const canSetpriv = process.getuid() !== 0 || spawnSync('setpriv', ['--reuid=65534', '--regid=65534', '--clear-groups', 'true']).status === 0;

test('wrapper: runs the one-shot harness with the class-exact filter, workers and build, then passes the strict gate', { skip: !canSetpriv && 'no non-root user available' }, () => {
  const w = wrapperTree(writeTrx(five)); const r = runWrapper(w, ['--class', 'AlphaTests', '--workers', '3']);
  assert.equal(r.status, 0, r.stdout + r.stderr); assert.match(r.stdout, /LOCAL PG GATE: PASS/);
  const args = fs.readFileSync(path.join(w, 'stub.args'), 'utf8'); assert.match(args, new RegExp(`^--filter FullyQualifiedName~${P.replace(/\./g, '\\.')}AlphaTests\\.\\nW=3`));
  assert.ok(!/AlphaAccessTests/.test(args)); assert.ok(!/--build/.test(args), 'the harness is never asked to build (that would restore online)');
  assert.equal(fs.readFileSync(path.join(w, 'dotnet.args'), 'utf8').trim(), 'build src/backend/Hasm.slnx -c Release --no-restore --nologo -v q', 'the wrapper builds itself offline');
  assert.deepEqual(fs.readdirSync(os.tmpdir()).filter(n => n.startsWith('hasm-localpg-') && fs.statSync(path.join(os.tmpdir(), n)).uid === 65534), [], 'results directory removed');
});

test('wrapper: a skipped test and failed tests fail the run with an analysis; exit 1 from the harness still gets analysed', { skip: !canSetpriv && 'no non-root user available' }, () => {
  const sk = five.slice(); sk[2] = ['AlphaTests.A3(x: 1)', 'NotExecuted'];
  let r = runWrapper(wrapperTree(writeTrx(sk, 1)), ['--class', 'AlphaTests', '--no-build']); assert.equal(r.status, 1); assert.match(r.stdout, /NotExecuted/); assert.match(r.stderr, /LOCAL PG GATE: FAIL/);
  const f = five.slice(); f[0] = ['AlphaTests.A1', 'Failed', 'boom']; r = runWrapper(wrapperTree(writeTrx(f, 1)), ['--class', 'AlphaTests']); assert.equal(r.status, 1); assert.match(r.stdout, /boom/);
  r = runWrapper(wrapperTree(writeTrx(five, 4)), ['--class', 'AlphaTests']); assert.equal(r.status, 0);
  r = runWrapper(wrapperTree('exit 2'), ['--class', 'AlphaTests']); assert.equal(r.status, 2, 'a harness safety refusal stays a refusal');
});

test('wrapper refuses before anything starts: root, unknown class, new class without count, bad arguments; --list works; new class with --expect passes', { skip: !canSetpriv && 'no non-root user available' }, () => {
  const w = wrapperTree(writeTrx([['NewDynTests.D1(x: 1)', 'Passed'], ['NewDynTests.D1(x: 2)', 'Passed']], 4));
  for (const a of [['--class', 'Nope'], ['--class', 'NewDynTests'], ['--class', 'A;B'], ['--class', 'AlphaTests', '--workers', '9'], ['--bogus'], [], ['--list', '--class', 'AlphaTests'], ['--class', 'AlphaTests', '--expect', 'AlphaTests=0']]) {
    fs.rmSync(path.join(w, 'stub.args'), { force: true }); const r = runWrapper(w, a); assert.equal(r.status, 2, a.join(' ') + r.stderr); assert.ok(!fs.existsSync(path.join(w, 'stub.args')), 'harness never started for ' + a.join(' '));
  }
  { const k = path.join(w, 'kept'); const r = runWrapper(w, ['--class', 'NewDynTests', '--expect', 'NewDynTests=2', '--keep-results', k]); assert.equal(r.status, 0, r.stderr); assert.ok(fs.existsSync(path.join(k, 'hasm-pg1-ABC123/pg-integration.trx')), '--keep-results keeps the TRX for the benchmark'); assert.equal(runWrapper(w, ['--class', 'NewDynTests', '--expect', 'NewDynTests=2', '--keep-results', k]).status, 2, 'an existing directory is refused'); assert.equal(runWrapper(w, ['--class', 'NewDynTests', '--keep-results', 'rel']).status, 2); }
  assert.ok(JSON.parse(runWrapper(w, ['--list']).stdout).classes.AlphaTests);
  const ok = runWrapper(w, ['--class', 'NewDynTests', '--expect', 'NewDynTests=2']); assert.equal(ok.status, 0, ok.stdout + ok.stderr);
  if (process.getuid() === 0) { const r = spawnSync('bash', [path.join(w, 'scripts/test-pg/local-pg-test.sh'), '--list'], { encoding: 'utf8' }); assert.equal(r.status, 2); assert.match(r.stderr, /refusing to run as root/); }
});

test('wrapper: M1 build is offline (--no-restore); missing restore is refused with the prefetch instruction and nothing starts; --no-build skips the build', { skip: !canSetpriv && 'no non-root user available' }, () => {
  let w = wrapperTree(writeTrx(five), 'echo "error NETSDK1004: Assets file project.assets.json not found. Run a NuGet package restore"; exit 1');
  let r = runWrapper(w, ['--class', 'AlphaTests']); assert.equal(r.status, 1); assert.match(r.stderr, /BUILD REFUSED/); assert.match(r.stderr, /prefetch/); assert.ok(!fs.existsSync(path.join(w, 'stub.args')), 'no cluster/harness after a failed build');
  w = wrapperTree(writeTrx(five), 'echo "error CS1002: ; expected"; exit 1'); r = runWrapper(w, ['--class', 'AlphaTests']); assert.equal(r.status, 1); assert.match(r.stderr, /BUILD FAILED/); assert.ok(!fs.existsSync(path.join(w, 'stub.args')));
  w = wrapperTree(writeTrx(five)); r = runWrapper(w, ['--class', 'AlphaTests', '--no-build']); assert.equal(r.status, 0, r.stderr); assert.ok(!fs.existsSync(path.join(w, 'dotnet.args')), '--no-build never calls dotnet');
});

test('wrapper: L2 a failed gate fails the wrapper even when the harness exits 4 (subset passed)', { skip: !canSetpriv && 'no non-root user available' }, () => {
  const bad = five.slice(); bad[1] = ['AlphaTests.A2', 'Failed', 'x']; bad.pop();   // fewer results AND a failure, harness still reports 4
  const r = runWrapper(wrapperTree(writeTrx(bad, 4)), ['--class', 'AlphaTests']); assert.equal(r.status, 1, r.stdout + r.stderr); assert.match(r.stderr, /LOCAL PG GATE: FAIL \(run-oneshot exit 4, gate exit [1-9]/); assert.doesNotMatch(r.stdout, /LOCAL PG GATE: PASS/);
});

test('wrapper: L3 unreadable or low RAM information fails closed with exit 3 before anything starts', { skip: !canSetpriv && 'no non-root user available' }, () => {
  const w = wrapperTree(writeTrx(five)); const low = path.join(w, 'meminfo-low'), none = path.join(w, 'meminfo-none');
  fs.writeFileSync(low, 'MemAvailable:     1048576 kB\n', { mode: 0o644 }); fs.writeFileSync(none, 'Nothing: 1 kB\n', { mode: 0o644 });
  for (const f of [low, none, path.join(w, 'does-not-exist')]) { const r = runWrapper(w, ['--class', 'AlphaTests'], { HASM_LOCALPG_MEMINFO: f }); assert.equal(r.status, 3, f + r.stderr); assert.ok(!fs.existsSync(path.join(w, 'stub.args'))); }
});
