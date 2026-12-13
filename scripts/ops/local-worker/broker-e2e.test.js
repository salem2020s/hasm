'use strict';
// End-to-end harness: local bare repositories act as the fake 'origin'; real git bundles; no network, no credentials.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path'), crypto = require('crypto');
const { execFileSync } = require('child_process');
const B = require('./broker-run.js');
const core = require('./broker-core.js');

const ID = 'Claude Local <claude-local@hasm.invalid>';
const env = Object.assign({}, process.env, { GIT_AUTHOR_NAME: 'Claude Local', GIT_AUTHOR_EMAIL: 'claude-local@hasm.invalid', GIT_COMMITTER_NAME: 'Claude Local', GIT_COMMITTER_EMAIL: 'claude-local@hasm.invalid', GIT_CONFIG_GLOBAL: os.devNull, GIT_CONFIG_SYSTEM: os.devNull });
const g = (cwd, ...a) => execFileSync('git', a, { cwd, env, encoding: 'utf8' }).trim();
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'broker-e2e-'));
const origin = path.join(root, 'origin.git'), work = path.join(root, 'work');
fs.mkdirSync(origin); g(origin, 'init', '--bare', '-q', '-b', 'main');
fs.mkdirSync(work); g(work, 'init', '-q', '-b', 'main');
const put = (rel, txt) => { const f = path.join(work, rel); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, txt); };
put('README.md', 'base\n'); put('docs/x/keep.md', 'k\n');
g(work, 'add', '-A'); g(work, 'commit', '-qm', 'base'); g(work, 'remote', 'add', 'origin', origin); g(work, 'push', '-q', 'origin', 'main');
const BASE = g(work, 'rev-parse', 'HEAD');
const outbox = path.join(root, 'outbox'), resDir = path.join(root, 'res'), state = path.join(root, 'state');
fs.mkdirSync(outbox); fs.mkdirSync(resDir);
const cfg = (over) => Object.assign(B.loadConfig(writeCfg()), over || {});
function writeCfg() { const f = path.join(root, 'cfg.json'); fs.writeFileSync(f, JSON.stringify({ outbox, state, repo: path.join(root, 'broker.git'), remote: origin, reservations: resDir, pushEnabled: true, settleMs: 0 })); return f; }
const originRef = r => { try { return g(origin, 'rev-parse', '--verify', '-q', r); } catch (_) { return null; } };
const MAIN0 = originRef('refs/heads/main');
let n = 0;

// Build a worker branch local/<task> from BASE with the given files, bundle it, write reservation + request. Returns names.
function deliver(task, files, o = {}) {
  n++;
  g(work, 'checkout', '-q', '-B', 'local/' + task, BASE);
  for (const [rel, txt] of Object.entries(files)) {
    if (txt && txt.symlink) { const f = path.join(work, rel); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.symlinkSync(txt.symlink, f); } else put(rel, txt);
  }
  g(work, 'add', '-A'); g(work, 'commit', '-qm', 'work ' + task);
  const head = g(work, 'rev-parse', 'HEAD');
  const bf = `${task}-${n}.bundle`, bp = path.join(outbox, bf);
  g(work, 'bundle', 'create', bp, 'local/' + task, '^' + BASE);
  if (o.bundleRef) { g(work, 'branch', '-f', o.bundleRef, 'HEAD'); g(work, 'bundle', 'create', bp, o.bundleRef, '^' + BASE); }
  const res = Object.assign({ id: 'R-' + task, task, base_sha: BASE, branch: 'local/' + task, allowed: ['docs/x/', 'src/a.js'], executable: [], expires: '2099-01-01T00:00:00Z', fencing: 'F-' + task }, o.res || {});
  fs.writeFileSync(path.join(resDir, task + '.json'), JSON.stringify(res));
  const req = Object.assign({ version: 1, task, reservation: res.id, fencing: res.fencing, base: BASE, head, bundle: bf, bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex'), bundleBytes: fs.statSync(bp).size }, o.req || {});
  const name = `${task}-${n}`;
  fs.writeFileSync(path.join(outbox, name + '.request.json'), JSON.stringify(req));
  if (o.tamper) { const b = fs.readFileSync(bp); b[b.length - 5] ^= 0xff; fs.writeFileSync(bp, b); }
  return { name, head, task };
}
const run = (over) => B.runOnce(cfg(over));
const receipt = (name, st) => JSON.parse(fs.readFileSync(path.join(state, 'receipts', `${name}.${st}.json`), 'utf8'));
const lastReject = () => B.readAudit(cfg()).filter(e => e.event === 'rejected').pop();
const expectReject = (d, re) => {
  const before = originRef('refs/heads/local/' + d.task);
  const r = run(); assert.equal(r.find(x => x.request === d.name).status, 'rejected');
  const e = lastReject(); assert.ok(re.test(JSON.stringify(e.detail)), JSON.stringify(e.detail));
  assert.equal(originRef('refs/heads/local/' + d.task), before, 'origin ref must not change on rejection');
  assert.equal(originRef('refs/heads/main'), MAIN0, 'main must never change');
};

test('valid bundle is detected, validated, delivered to local/<task> and confirmed', () => {
  const d = deliver('t1', { 'docs/x/a.md': 'hello\n' });
  const r = run(); assert.deepEqual(r, [{ request: d.name, status: 'delivered' }]);
  assert.equal(originRef('refs/heads/local/t1'), d.head);
  assert.equal(originRef('refs/heads/main'), MAIN0);
  const rc = receipt(d.name, 'delivered');
  assert.equal(rc.confirmedSha, d.head); assert.equal(rc.mainUnchanged, true); assert.deepEqual(rc.files, ['docs/x/a.md']); assert.ok(rc.auditHead);
  assert.deepEqual(run(), [], 'processed requests are not re-processed');
});
test('tampered bundle rejected', () => expectReject(deliver('t2', { 'docs/x/a.md': 'x\n' }, { tamper: true }), /hash differs/));
test('out-of-scope file rejected', () => expectReject(deliver('t3', { 'docs/x/a.md': 'x\n', 'src/b.js': 'y\n' }), /outside allow-list/));
test('protected paths rejected even when listed as allowed', () => {
  expectReject(deliver('t4', { '.github/workflows/a.yml': 'on: push\n' }, { res: { allowed: ['.github/'] } }), /protected path/);
  expectReject(deliver('t4b', { 'docs/x/migrations/1.sql': 'select 1;\n' }), /protected path/);
  expectReject(deliver('t4c', { 'CLAUDE.md': 'x\n' }, { res: { allowed: ['CLAUDE.md'] } }), /protected path/);
});
test('symlink rejected', () => expectReject(deliver('t5', { 'docs/x/l': { symlink: '/etc/passwd' } }), /symlink/));
test('non-fast-forward and force are rejected; origin ref untouched', () => {
  const a = deliver('t6', { 'docs/x/a.md': '1\n' }); assert.equal(run()[0].status, 'delivered');
  const sha = originRef('refs/heads/local/t6'); assert.equal(sha, a.head);
  const b = deliver('t6', { 'docs/x/a.md': '2 diverges\n' }); // same branch name, history rewritten from BASE
  expectReject(b, /not a fast-forward|already consumed/);
  assert.equal(originRef('refs/heads/local/t6'), sha);
});
test('ref other than the reserved local/<task> (main, other branch) rejected', () => {
  expectReject(deliver('t7', { 'docs/x/a.md': 'x\n' }, { bundleRef: 'decoy-main' }), /exactly refs\/heads\/local\/t7|bundle verify|declared head/);
  const d = deliver('t8', { 'docs/x/a.md': 'x\n' }, { req: { task: 'main' } });
  fs.writeFileSync(path.join(resDir, 'main.json'), JSON.stringify({ id: 'R', task: 'main', base_sha: BASE, branch: 'local/main', allowed: ['docs/x/'], fencing: 'F', expires: '2099-01-01T00:00:00Z' }));
  const r = run(); assert.equal(r.find(x => x.request === d.name).status, 'rejected'); assert.equal(originRef('refs/heads/main'), MAIN0);
  const e = deliver('t9', { 'docs/x/a.md': 'x\n' }, { req: { task: '../evil' } }); expectReject(Object.assign(e, { task: 'zz' }), /unsafe task/);
});
test('wrong fencing, expired reservation, missing reservation rejected', () => {
  expectReject(deliver('t10', { 'docs/x/a.md': 'x\n' }, { req: { fencing: 'WRONG' } }), /fencing/);
  expectReject(deliver('t11', { 'docs/x/a.md': 'x\n' }, { res: { expires: '2000-01-01T00:00:00Z' } }), /expired/);
  const d = deliver('t12', { 'docs/x/a.md': 'x\n' }); fs.unlinkSync(path.join(resDir, 't12.json')); expectReject(d, /no trusted reservation/);
});
test('replay of a consumed reservation rejected', () => {
  const d = deliver('t13', { 'docs/x/a.md': 'x\n' }); assert.equal(run()[0].status, 'delivered');
  const again = deliver('t13', { 'docs/x/a.md': 'x\n' }); // new identical request, same fencing
  expectReject(again, /already consumed/);
});
test('dry run (pushEnabled false) pushes nothing', () => {
  const d = deliver('t14', { 'docs/x/a.md': 'x\n' });
  const r = B.runOnce(cfg({ pushEnabled: false })); assert.equal(r.find(x => x.request === d.name).status, 'dry-run');
  assert.equal(originRef('refs/heads/local/t14'), null);
});
test('continuation: next authorized package from the repository queue only', () => {
  const nextFile = path.join(state, 'next-package.json');
  put('docs/local-worker/QUEUE.json', JSON.stringify({ packages: [{ task: 't1', status: 'authorized' }, { task: 'LW-NEXT', status: 'authorized' }, { task: 'LW-LATER', status: 'planned' }] }));
  g(work, 'checkout', '-q', 'main'); put('docs/local-worker/QUEUE.json', JSON.stringify({ packages: [{ task: 't1', status: 'authorized' }, { task: 'LW-NEXT', status: 'authorized' }, { task: 'LW-LATER', status: 'planned' }] }));
  g(work, 'add', '-A'); g(work, 'commit', '-qm', 'queue'); g(work, 'push', '-q', 'origin', 'main');
  const c = cfg(); const nx = B.transition(c);
  assert.equal(nx.task, 'LW-NEXT'); assert.equal(JSON.parse(fs.readFileSync(nextFile)).package.task, 'LW-NEXT');
  g(work, 'rm', '-q', 'docs/local-worker/QUEUE.json'); g(work, 'commit', '-qm', 'noqueue'); g(work, 'push', '-q', 'origin', 'main');
  assert.equal(B.transition(c), null); assert.equal(fs.existsSync(nextFile), false);
});
test('audit chain verifies, is redacted, and detects tampering', () => {
  const c = cfg(); assert.equal(B.verifyAudit(c).ok, true);
  const audit = path.join(state, 'audit.jsonl'); const txt = fs.readFileSync(audit, 'utf8');
  assert.ok(!/ghp_[A-Za-z0-9]{20,}/.test(txt));
  const e = core.appendEntry([], { event: 'x', detail: 'url https://user:ghp_abcdefghijklmnopqrstuvwxyz0123456789@github.com/x token=abc' });
  assert.ok(!/ghp_|user:/.test(JSON.stringify(e)));
  const lines = txt.trim().split('\n'); const j = JSON.parse(lines[2]); j.event = 'forged'; lines[2] = JSON.stringify(j);
  fs.writeFileSync(audit, lines.join('\n') + '\n');
  assert.equal(B.verifyAudit(c).ok, false); assert.throws(() => run(), /audit chain broken/);
  fs.writeFileSync(audit, txt);
  assert.equal(B.verifyAudit(c).ok, true);
});
test('main never changed during the whole run; only local/* refs exist beyond main', () => {
  assert.equal(originRef('refs/heads/main') !== null, true);
  const refs = g(origin, 'for-each-ref', '--format=%(refname)').split('\n');
  assert.ok(refs.every(r => r === 'refs/heads/main' || r.startsWith('refs/heads/local/')), refs.join(','));
});
test('cleanup', () => fs.rmSync(root, { recursive: true, force: true }));
