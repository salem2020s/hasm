'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const CLI = path.join(__dirname, '..', 'merge-only-check.js');
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'moc-'));
test.after(() => fs.rmSync(T, { recursive: true, force: true }));
const ENV = { ...process.env, GIT_AUTHOR_NAME: 't', GIT_AUTHOR_EMAIL: 't@t', GIT_COMMITTER_NAME: 't', GIT_COMMITTER_EMAIL: 't@t', GIT_CONFIG_GLOBAL: '/dev/null', GIT_CONFIG_SYSTEM: '/dev/null' };
let n = 0;
function repo() {
  const d = path.join(T, `r${n++}`); fs.mkdirSync(d);
  const g = (...a) => { const r = spawnSync('git', ['-C', d, ...a], { encoding: 'utf8', env: ENV }); assert.equal(r.status, 0, `${a.join(' ')}: ${r.stderr}`); return r.stdout.trim(); };
  const w = (f, t) => { fs.mkdirSync(path.dirname(path.join(d, f)), { recursive: true }); fs.writeFileSync(path.join(d, f), t); };
  g('init', '-q', '-b', 'main'); w('base.txt', 'base\n'); w('other.txt', 'other\n'); g('add', '-A'); g('commit', '-qm', 'base');
  return { d, g, w, commit: (m) => { g('add', '-A'); g('commit', '-qm', m); return g('rev-parse', 'HEAD'); } };
}
// Scenario: PR branch "pr" has one change (pr.txt) on top of base; main then advances (main.txt); the refresh merges main into pr.
function scenario() {
  const r = repo(); const base = r.g('rev-parse', 'HEAD');
  r.g('checkout', '-qb', 'pr'); r.w('pr.txt', 'pr work\n'); const prior = r.commit('pr work');
  r.g('checkout', '-q', 'main'); r.w('main.txt', 'main work\n'); const M = r.commit('main work'); r.g('update-ref', 'refs/remotes/origin/main', M);
  r.g('checkout', '-q', 'pr'); return { ...r, base, prior, M };
}
const run = (r, prior, nw, extra = []) => { const p = spawnSync(process.execPath, [CLI, '--repo', r.d, '--prior', prior, '--new', nw, ...extra], { encoding: 'utf8' }); return { code: p.status, out: p.stdout, err: p.stderr, json: p.stdout ? JSON.parse(p.stdout.split('\n')[0]) : null }; };
test('PASS: a clean merge of main into the PR branch, with the evidence hashes', () => {
  const s = scenario(); s.g('merge', '-q', '--no-ff', '-m', 'merge main', 'main'); const nw = s.g('rev-parse', 'HEAD');
  const v = run(s, s.prior, nw); assert.equal(v.code, 0, v.out); assert.equal(v.json.verdict, 'PASS'); assert.match(v.out, /^PASS merge-only refresh/m);
  assert.deepEqual(v.json.evidence.parents, [s.prior, s.M]); assert.equal(v.json.evidence.diff_prior_new_sha256, v.json.evidence.diff_oldmain_newmain_sha256); assert.equal(v.json.evidence.pr_diff_before_sha256, v.json.evidence.pr_diff_after_sha256);
  assert.match(v.json.evidence.diff_prior_new_sha256, /^[0-9a-f]{64}$/);
});
test('FAIL: a hand edit smuggled into the merge commit (extra file)', () => {
  const s = scenario(); s.g('merge', '-q', '--no-ff', '--no-commit', 'main'); s.w('smuggled.txt', 'evil\n'); s.g('add', '-A'); s.g('commit', '-qm', 'merge main'); const nw = s.g('rev-parse', 'HEAD');
  const v = run(s, s.prior, nw); assert.equal(v.code, 1); assert.ok(v.json.reasons.some((x) => x.startsWith('D:')));
});
test('FAIL: a hand edit to a file main did not touch, and an edit of the PR own file (diff changed)', () => {
  const s = scenario(); s.g('merge', '-q', '--no-ff', '--no-commit', 'main'); s.w('pr.txt', 'pr work\nsneaky\n'); s.g('add', '-A'); s.g('commit', '-qm', 'merge main'); const nw = s.g('rev-parse', 'HEAD');
  const v = run(s, s.prior, nw); assert.equal(v.code, 1); assert.ok(v.json.reasons.some((x) => x.startsWith('D:'))); assert.ok(v.json.reasons.some((x) => x.startsWith('S:')));
});
test('FAIL: a modification of main content inside the merge (changed main.txt)', () => {
  const s = scenario(); s.g('merge', '-q', '--no-ff', '--no-commit', 'main'); s.w('main.txt', 'main work CHANGED\n'); s.g('add', '-A'); s.g('commit', '-qm', 'merge main'); const nw = s.g('rev-parse', 'HEAD');
  assert.equal(run(s, s.prior, nw).code, 1);
});
test('FAIL: wrong parent order, a normal (non-merge) commit, and a merge of a non-main branch', () => {
  const s = scenario(); s.g('checkout', '-q', '-b', 'swap', s.M); s.g('merge', '-q', '--no-ff', '-m', 'swapped', 'pr'); const swapped = s.g('rev-parse', 'HEAD');
  let v = run(s, s.prior, swapped); assert.equal(v.code, 1); assert.ok(v.json.reasons[0].startsWith('P:'));
  s.g('checkout', '-q', 'pr'); s.w('x.txt', 'x\n'); const plain = s.commit('plain commit'); v = run(s, s.prior, plain); assert.equal(v.code, 1); assert.match(v.json.reasons[0], /1 parents/);
  s.g('checkout', '-q', '-b', 'side', s.base); s.w('side.txt', 's\n'); s.commit('side'); s.g('checkout', '-q', 'pr'); s.g('checkout', '-q', '-b', 'pr2', s.prior); s.g('merge', '-q', '--no-ff', '-m', 'merge side', 'side');
  v = run(s, s.prior, s.g('rev-parse', 'HEAD')); assert.equal(v.code, 1); assert.ok(v.json.reasons.some((x) => x.startsWith('P:') && x.includes('not reachable')));
});
test('usage and git errors exit 2, never PASS', () => {
  const s = scenario(); const p = (...a) => spawnSync(process.execPath, [CLI, ...a], { encoding: 'utf8' });
  assert.equal(p().status, 2); assert.equal(p('--prior', 'abc', '--new', 'def').status, 2); assert.equal(p('--bogus', 'x').status, 2);
  assert.equal(run(s, 'a'.repeat(40), s.prior).code, 2);
});
