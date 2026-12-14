'use strict';
// Linux-runnable unit tests of the Windows-compatibility helpers (the Windows behaviour itself is NOT VERIFIED here) and static checks of Test-HasmBroker.ps1.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path');
const { execFileSync, spawnSync } = require('child_process');
const T = require('./broker-testenv.js');

test('isolation: existing EMPTY real files (never os.devNull), NOSYSTEM, env applied and restored, cleaned up', () => {
  const before = { g: process.env.GIT_CONFIG_GLOBAL, s: process.env.GIT_CONFIG_SYSTEM, n: process.env.GIT_CONFIG_NOSYSTEM };
  const iso = T.makeGitIsolation();
  try {
    for (const f of [iso.global, iso.system]) { assert.ok(fs.statSync(f).isFile()); assert.equal(fs.statSync(f).size, 0); assert.notEqual(f, os.devNull); assert.ok(path.resolve(f).startsWith(path.resolve(os.tmpdir()))); }
    assert.equal(iso.env.GIT_CONFIG_NOSYSTEM, '1');
    iso.apply(); assert.equal(process.env.GIT_CONFIG_GLOBAL, iso.global); assert.equal(process.env.GIT_CONFIG_SYSTEM, iso.system); assert.equal(process.env.GIT_CONFIG_NOSYSTEM, '1');
    iso.apply();   // idempotent: a second apply must not overwrite the saved originals
    iso.restore(); assert.equal(process.env.GIT_CONFIG_GLOBAL, before.g); assert.equal(process.env.GIT_CONFIG_SYSTEM, before.s); assert.equal(process.env.GIT_CONFIG_NOSYSTEM, before.n);
  } finally { iso.cleanup(); }
  assert.ok(!fs.existsSync(iso.dir)); iso.cleanup();   // idempotent
});
test('isolation really isolates: a hostile user/system config does not reach git, the empty files are accepted by git as config files', () => {
  const iso = T.makeGitIsolation(); const hostile = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-hostile-'));
  try {
    const hg = path.join(hostile, 'g'); fs.writeFileSync(hg, '[user]\n\tname = LEAK\n[core]\n\tautocrlf = true\n');
    const env = Object.assign({}, process.env, { HOME: hostile, XDG_CONFIG_HOME: hostile, GIT_CONFIG_GLOBAL: hg });
    assert.equal(execFileSync('git', ['config', '--global', 'user.name'], { env, encoding: 'utf8' }).trim(), 'LEAK');   // control: without isolation it leaks
    const iso_env = Object.assign({}, env, iso.env);
    const r = spawnSync('git', ['config', '--global', '--get', 'user.name'], { env: iso_env, encoding: 'utf8' });
    assert.equal(r.status, 1); assert.equal(r.stdout, ''); assert.equal(r.stderr, '');          // exit 1 = key absent, no 'unable to access' error
    assert.equal(execFileSync('git', ['config', '--list', '--show-origin'], { env: iso_env, encoding: 'utf8', cwd: hostile }).split('\n').filter(l => /LEAK|autocrlf/.test(l)).length, 0);
    const d = path.join(hostile, 'r.git'); fs.mkdirSync(d); execFileSync('git', ['init', '--bare', '-q', '-b', 'main'], { cwd: d, env: iso_env });   // the failing Windows step
  } finally { iso.cleanup(); fs.rmSync(hostile, { recursive: true, force: true }); }
});
test('findBash/toBashPath', () => {
  if (process.platform !== 'win32') assert.equal(T.findBash(), 'bash');
  assert.equal(T.toBashPath(path.join('a', 'b')), process.platform === 'win32' ? 'a/b' : path.join('a', 'b'));
});
test('symlinkOrFail error path (injected fs.symlinkSync failure, needs no privilege): EPERM/EACCES give the actionable message, other errors pass through', () => {
  const real = fs.symlinkSync;
  try {
    for (const code of ['EPERM', 'EACCES']) {
      fs.symlinkSync = () => { const e = new Error('simulated'); e.code = code; throw e; };
      assert.throws(() => T.symlinkOrFail('t', path.join(os.tmpdir(), 'never')), (e) => /Developer Mode/.test(e.message) && e.message.includes(code) && /must not be skipped/.test(e.message));
    }
    fs.symlinkSync = () => { const e = new Error('exists'); e.code = 'EEXIST'; throw e; };
    assert.throws(() => T.symlinkOrFail('t', path.join(os.tmpdir(), 'never')), (e) => e.code === 'EEXIST');
  } finally { fs.symlinkSync = real; }
});
test('REAL symlink creation works (Windows: requires Developer Mode or an elevated shell; this test is never skipped)', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-sl-'));
  try { T.symlinkOrFail('target', path.join(d, 'l')); assert.ok(fs.lstatSync(path.join(d, 'l')).isSymbolicLink()); assert.throws(() => T.symlinkOrFail('t', path.join(d, 'l')), /EEXIST/); }
  finally { fs.rmSync(d, { recursive: true, force: true }); }
});
test('no fixture file name in the broker tests is a reserved Windows device name or ends with a dot/space', () => {
  const RES = /(^|[\/])(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.[^\/'"\s]*)?(?=['"\s,)\]}:]|$)/i;
  for (const f of ['broker-e2e.test.js', 'broker-single.test.js']) {
    const t = fs.readFileSync(path.join(__dirname, f), 'utf8');
    for (const m of t.matchAll(/'((?:docs|src|other|\.github)\/[^'\n]*)'/g)) assert.ok(!RES.test(m[1]), f + ': ' + m[1]);
  }
});
test('no test or production broker file assigns os.devNull to a git config variable (Git for Windows rejects it)', () => {
  for (const f of fs.readdirSync(__dirname).filter(x => /^broker.*\.js$/.test(x) && x !== 'broker-testenv.test.js')) {
    const t = fs.readFileSync(path.join(__dirname, f), 'utf8'); assert.ok(!/GIT_CONFIG_(GLOBAL|SYSTEM)\s*:\s*os\.devNull/.test(t), f);
  }
});
test('Test-HasmBroker.ps1 (static): PS 5.1 syntax only, machine-readable reporter, per-test and total counts, exit codes', () => {
  const t = fs.readFileSync(path.join(__dirname, 'Test-HasmBroker.ps1'), 'utf8').replace(/\r\n/g, '\n');
  for (const m of ['--test-reporter=tap', 'broker-testenv.test.js', 'tests ', 'pass ', 'fail ', 'skipped', 'todo', 'REASON:', '$nodeExe', 'node exit code', 'BROKER VALIDATION PASS', 'BROKER VALIDATION FAIL', 'exit 1', 'exit 0', '.ExitCode', '-Encoding UTF8', 'symlink']) assert.ok(t.includes(m), m);
  assert.ok(!/\?\?|\?\.|&&|\|\||ForEach-Object -Parallel|-Parallel\b/.test(t.replace(/'[^']*'/g, "''")), 'pwsh-only operators are not allowed (Windows PowerShell 5.1)');
  assert.ok(/PASS only when/i.test(t));
  assert.ok(!/[^\x00-\x7F]/.test(t), 'the script must stay pure ASCII (Windows PowerShell 5.1 reads a BOM-less file as the ANSI code page)');
});
test('TAP reporter output of this node matches the patterns Test-HasmBroker.ps1 parses (counts and "not ok" lines)', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'hasm-tap-'));
  try {
    const f = path.join(d, 'x.test.js'); fs.writeFileSync(f, "const t=require('node:test');t('good',()=>{});t('bad one',()=>{throw new Error('boom message')});t('skipme',{skip:true},()=>{});");
    const cenv = Object.assign({}, process.env); delete cenv.NODE_TEST_CONTEXT;   // a child must not join the outer test run
    const r = spawnSync(process.execPath, ['--test', '--test-reporter=tap', f], { encoding: 'utf8', env: cenv });
    assert.notEqual(r.status, 0);
    const ps = fs.readFileSync(path.join(__dirname, 'Test-HasmBroker.ps1'), 'utf8');
    assert.ok(ps.includes("'^\\s*(?:#|\\u2139)\\s*(tests|pass|fail|skipped|cancelled|todo)\\s+(\\d+)\\s*$'") && ps.includes("'^(\\s*)not ok \\d+ - (.*)$'"), 'patterns changed: update this test');
    const n = {}; for (const l of r.stdout.split('\n')) { const m = /^\s*(?:#|ℹ)\s*(tests|pass|fail|skipped|cancelled|todo)\s+(\d+)\s*$/.exec(l); if (m) n[m[1]] = +m[2]; }
    assert.deepEqual([n.tests, n.pass, n.fail, n.skipped], [3, 1, 1, 1]);
    const nok = r.stdout.split('\n').map(l => /^(\s*)not ok \d+ - (.*)$/.exec(l)).filter(Boolean);
    assert.ok(nok.some(m => m[2].trim() === 'bad one')); assert.ok(/boom message/.test(r.stdout));
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});

test('isolation removes GIT_CONFIG_COUNT/KEY_n/VALUE_n/PARAMETERS from the environment and restores them; git no longer sees the injected value', () => {
  const inj = { GIT_CONFIG_COUNT: '1', GIT_CONFIG_KEY_0: 'user.name', GIT_CONFIG_VALUE_0: 'INJECTED', GIT_CONFIG_PARAMETERS: "'user.email=inj@x'" };
  const old = {}; for (const k of Object.keys(inj)) { old[k] = process.env[k]; process.env[k] = inj[k]; }
  const iso = T.makeGitIsolation();
  try {
    assert.equal(execFileSync('git', ['config', '--get', 'user.name'], { encoding: 'utf8' }).trim(), 'INJECTED');   // control
    iso.apply();
    for (const k of Object.keys(inj)) assert.equal(process.env[k], undefined, k);
    const r = spawnSync('git', ['config', '--get-regexp', '^user\\.'], { encoding: 'utf8' }); assert.equal(r.stdout, ''); assert.equal(r.status, 1);
    iso.restore(); for (const k of Object.keys(inj)) assert.equal(process.env[k], inj[k], k);
  } finally { iso.cleanup(); for (const k of Object.keys(inj)) { if (old[k] === undefined) delete process.env[k]; else process.env[k] = old[k]; } }
});
test('EXPECTED_TESTS is identical in validate-broker.sh and Test-HasmBroker.ps1', () => {
  const sh = /^EXPECTED_TESTS=(\d+)$/m.exec(fs.readFileSync(path.join(__dirname, 'validate-broker.sh'), 'utf8'));
  const ps = /\$ExpectedTests = (\d+) \}/.exec(fs.readFileSync(path.join(__dirname, 'Test-HasmBroker.ps1'), 'utf8'));
  assert.ok(sh && ps); assert.equal(sh[1], ps[1]);
});
