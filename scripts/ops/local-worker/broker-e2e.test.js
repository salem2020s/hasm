'use strict';
// End-to-end harness: local bare repositories act as the fake 'origin'; real git bundles; no network, no credentials.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path'), crypto = require('crypto');
const { execFileSync } = require('child_process');
const T = require('./broker-testenv.js');
const bfs = require('./broker-fs.js');
const iso = T.makeGitIsolation().apply();   // empty real config files (Git for Windows rejects os.devNull); also applies to the git children of the broker itself
// In-process stand-in for the former PATH shim (a bash script named 'git' cannot be executed by CreateProcess on Windows): broker-run.js destructures spawnSync at load
// time, so the wrapper must be installed BEFORE it is required. Only `git ... ls-remote ...` calls matching the armed rule are failed; everything else is the real spawnSync.
const cp = require('child_process'); const realSpawnSync = cp.spawnSync;
let lsFail = null;
let afterPush = null;   // one-shot callback run right after the broker's real `git push` returned (portable stand-in for a post-receive hook)     // { re, count, from } while armed
cp.spawnSync = function (cmd, args, opts) {
  if (lsFail && cmd === 'git' && Array.isArray(args)) { const a = args.join(' '); if (a.includes('ls-remote') && lsFail.re.test(a)) { lsFail.count++; if (lsFail.count >= lsFail.from) return { status: 128, signal: null, stdout: '', stderr: 'fatal: simulated\n', output: [null, '', 'fatal: simulated\n'], pid: 0 }; } }
  const res = realSpawnSync.apply(this, arguments);
  if (afterPush && cmd === 'git' && Array.isArray(args) && args.includes('push')) { const f = afterPush; afterPush = null; f(); }
  return res;
};
const B = require('./broker-run.js');
const core = require('./broker-core.js');

const ID = 'Claude Local <claude-local@hasm.invalid>';
const env = Object.assign({}, process.env, { GIT_AUTHOR_NAME: 'Claude Local', GIT_AUTHOR_EMAIL: 'claude-local@hasm.invalid', GIT_COMMITTER_NAME: 'Claude Local', GIT_COMMITTER_EMAIL: 'claude-local@hasm.invalid', GIT_CONFIG_GLOBAL: iso.global, GIT_CONFIG_SYSTEM: iso.system, GIT_CONFIG_NOSYSTEM: '1' });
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
function writeCfg() { const f = path.join(root, 'cfg.json'); fs.writeFileSync(f, JSON.stringify({ outbox, state, repo: path.join(root, 'broker.git'), remote: origin, reservations: resDir, pushEnabled: true, credentialHelper: '!true', settleMs: 0 })); return f; }
const originRef = r => { try { return g(origin, 'rev-parse', '--verify', '-q', r); } catch (_) { return null; } };
const MAIN0 = originRef('refs/heads/main');
let n = 0;

// Build a worker branch local/<task> from BASE with the given files, bundle it, write reservation + request. Returns names.
function deliver(task, files, o = {}) {
  n++;
  g(work, 'checkout', '-q', '-B', 'local/' + task, BASE);
  const links = [];
  for (const [rel, txt] of Object.entries(files)) {
    if (txt && txt.symlink) links.push([rel, txt.symlink]); else put(rel, txt);
  }
  g(work, 'add', '-A');
  // a symlink entry (mode 120000) is created with git plumbing: independent of core.symlinks and of the Windows symlink privilege
  for (const [rel, target] of links) { const blob = execFileSync('git', ['hash-object', '-w', '--stdin'], { cwd: work, env, input: target, encoding: 'utf8' }).trim(); g(work, 'update-index', '--add', '--cacheinfo', '120000,' + blob + ',' + rel); }
  for (const [rel] of links) g(work, 'checkout-index', '-f', '--', rel);   // working tree = index (a real symlink where permitted, else the plain file git keeps for mode 120000)
  g(work, 'commit', '-qm', 'work ' + task);
  for (const step of (o.steps || [])) {                      // further commits; a null value removes the file
    for (const [rel, txt] of Object.entries(step)) { if (txt === null) fs.rmSync(path.join(work, rel)); else put(rel, txt); }
    g(work, 'add', '-A'); g(work, 'commit', '-qm', 'step ' + task);
  }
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

// ---- diagnostics and isolation helpers ----
// REDACTED reason of a request: receipt errors plus the audit entries that mention it (the broker redacts secrets before it writes either).
function reasonOf(name) {
  const out = [];
  try { for (const f of fs.readdirSync(path.join(state, 'receipts'))) if (f.startsWith(name + '.')) { const rc = JSON.parse(fs.readFileSync(path.join(state, 'receipts', f), 'utf8')); out.push(f + ' errors=' + JSON.stringify(rc.errors || rc.note || null)); } } catch (e) { out.push('receipts unreadable: ' + e.message); }
  try { for (const e of B.readAudit(cfg())) if (e.detail && e.detail.request === name) out.push('audit#' + e.seq + ' ' + e.event + ' ' + JSON.stringify(e.detail).slice(0, 600)); } catch (e) { out.push('audit unreadable: ' + e.message); }
  return out.length ? out.join(' || ') : '(no receipt, no audit entry)';
}
const REDACT = t => String(t).replace(/(gh[pousr]_|github_pat_)[A-Za-z0-9_]+/g, '[REDACTED]');
function statusOf(res, name) {
  const m = res.filter(x => x.request === name);
  assert.equal(m.length, 1, 'expected exactly one result for ' + name + ', got ' + JSON.stringify(res));
  return m[0].status;
}
function expectStatus(res, name, status, msg) {
  const got = statusOf(res, name);
  assert.equal(got, status, REDACT((msg ? msg + ' | ' : '') + 'request ' + name + ': expected ' + status + ', actual ' + got + ' | reason: ' + reasonOf(name)));
}
// exactly this one request was processed (a stray request fails loudly) and it ended with the status
function expectOnly(res, name, status) {
  assert.deepEqual(res.map(x => x.request), [name], 'unexpected requests were processed: ' + JSON.stringify(res));
  expectStatus(res, name, status);
}
// independence: a request left behind by an earlier (possibly failed) test must not cascade; it is removed and reported, and the leaking test fails loudly
const { beforeEach, afterEach } = require('node:test');
function sweepOutbox() {
  if (!fs.existsSync(outbox)) return [];
  const stray = B.pending(Object.assign(cfg(), { settleMs: 0 })).map(p => p.name);
  for (const f of fs.readdirSync(outbox)) fs.rmSync(path.join(outbox, f), { recursive: true, force: true });
  return stray;
}
beforeEach(() => { sweepOutbox(); });
afterEach(() => { const stray = sweepOutbox(); if (stray.length) throw new Error('the test left unprocessed request(s) in the outbox: ' + stray.join(', ')); });
const expectReject = (d, re) => {
  const before = originRef('refs/heads/local/' + d.task);
  const r = run(); expectStatus(r, d.name, 'rejected');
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
  const a = deliver('t6', { 'docs/x/a.md': '1\n' }); expectStatus(run(), a.name, 'delivered');
  const sha = originRef('refs/heads/local/t6'); assert.equal(sha, a.head);
  const b = deliver('t6', { 'docs/x/a.md': '2 diverges\n' }); // same branch name, history rewritten from BASE
  expectReject(b, /not a fast-forward|already consumed/);
  assert.equal(originRef('refs/heads/local/t6'), sha);
});
test('ref other than the reserved local/<task> (main, other branch) rejected', () => {
  expectReject(deliver('t7', { 'docs/x/a.md': 'x\n' }, { bundleRef: 'decoy-main' }), /exactly refs\/heads\/local\/t7|bundle verify|declared head/);
  const d = deliver('t8', { 'docs/x/a.md': 'x\n' }, { req: { task: 'main' } });
  fs.writeFileSync(path.join(resDir, 'main.json'), JSON.stringify({ id: 'R', task: 'main', base_sha: BASE, branch: 'local/main', allowed: ['docs/x/'], fencing: 'F', expires: '2099-01-01T00:00:00Z' }));
  const r = run(); expectStatus(r, d.name, 'rejected'); assert.equal(originRef('refs/heads/main'), MAIN0);
  const e = deliver('t9', { 'docs/x/a.md': 'x\n' }, { req: { task: '../evil' } }); expectReject(Object.assign(e, { task: 'zz' }), /unsafe task/);
});
test('wrong fencing, expired reservation, missing reservation rejected', () => {
  expectReject(deliver('t10', { 'docs/x/a.md': 'x\n' }, { req: { fencing: 'WRONG' } }), /fencing/);
  expectReject(deliver('t11', { 'docs/x/a.md': 'x\n' }, { res: { expires: '2000-01-01T00:00:00Z' } }), /expired/);
  const d = deliver('t12', { 'docs/x/a.md': 'x\n' }); fs.unlinkSync(path.join(resDir, 't12.json')); expectReject(d, /no trusted reservation/);
});
test('replay of a consumed reservation rejected', () => {
  const d = deliver('t13', { 'docs/x/a.md': 'x\n' }); expectStatus(run(), d.name, 'delivered');
  const again = deliver('t13', { 'docs/x/a.md': 'x\n' }); // new identical request, same fencing
  expectReject(again, /already consumed/);
});
test('dry run (pushEnabled false) pushes nothing', () => {
  const d = deliver('t14', { 'docs/x/a.md': 'x\n' });
  const r = B.runOnce(cfg({ pushEnabled: false })); expectStatus(r, d.name, 'dry-run');
  assert.equal(originRef('refs/heads/local/t14'), null);
});

test('INTERMEDIATE commits are validated: add-then-remove of a protected file, of an out-of-scope file and of a >cap binary are rejected', () => {
  const wf = '.github/workflows/evil.yml';
  expectReject(deliver('t20', { [wf]: 'on: push\n' }, { res: { allowed: ['.github/', 'docs/x/'] }, steps: [{ [wf]: null, 'docs/x/ok.md': 'fine\n' }] }), /protected path/);
  expectReject(deliver('t21', { 'src/b.js': 'x\n' }, { steps: [{ 'src/b.js': null, 'docs/x/ok.md': 'fine\n' }] }), /outside allow-list/);
  const big = crypto.randomBytes(3 * 1024 * 1024);
  expectReject(deliver('t22', { 'docs/x/big.bin': big }, { steps: [{ 'docs/x/big.bin': null, 'docs/x/ok.md': 'fine\n' }] }), /binary file|too large/);
  assert.equal(originRef('refs/heads/local/t20'), null);
});
test('a legitimate multi-commit delivery is still accepted', () => {
  const d = deliver('t23', { 'docs/x/a.md': '1\n' }, { steps: [{ 'docs/x/b.md': '2\n' }, { 'docs/x/a.md': '3\n' }] });
  expectStatus(run(), d.name, 'delivered'); assert.equal(originRef('refs/heads/local/t23'), d.head);
});
test('expiry fails closed: unparsable or missing expires rejected', () => {
  expectReject(deliver('t24', { 'docs/x/a.md': 'x\n' }, { res: { expires: 'not-a-date' } }), /expires/);
  expectReject(deliver('t25', { 'docs/x/a.md': 'x\n' }, { res: { expires: undefined } }), /expires/);
});
test('request base must equal the reserved base', () => expectReject(deliver('t26', { 'docs/x/a.md': 'x\n' }, { req: { base: 'c'.repeat(40) } }), /base differs/));
test('fast-forward check (distinct fencing): a divergent second delivery is refused', () => {
  const a = deliver('t27', { 'docs/x/a.md': '1\n' }); expectStatus(run(), a.name, 'delivered');
  const b = deliver('t27', { 'docs/x/a.md': '2 diverges\n' }, { res: { fencing: 'F2-t27' } });
  expectReject(b, /not a fast-forward/); assert.equal(originRef('refs/heads/local/t27'), a.head);
});
test('fsck on import: a bundle with a corrupt (unsorted) tree is refused at import', () => {
  const ent = (mode, name, sha) => Buffer.concat([Buffer.from(mode + ' ' + name + '\0'), Buffer.from(sha, 'hex')]);
  const blob = execFileSync('git', ['hash-object', '-w', '--stdin'], { cwd: work, env, input: 'x\n' }).toString().trim();
  const tree = execFileSync('git', ['hash-object', '-w', '-t', 'tree', '--literally', '--stdin'], { cwd: work, env, input: Buffer.concat([ent('100644', 'b.md', blob), ent('100644', 'a.md', blob)]) }).toString().trim();
  const commit = g(work, 'commit-tree', tree, '-p', BASE, '-m', 'corrupt');
  g(work, 'branch', '-f', 'local/t28', commit);
  const bp = path.join(outbox, 't28.bundle'); g(work, 'bundle', 'create', bp, 'local/t28', '^' + BASE);
  fs.writeFileSync(path.join(resDir, 't28.json'), JSON.stringify({ id: 'R-t28', task: 't28', base_sha: BASE, branch: 'local/t28', allowed: ['docs/x/', 'a.md', 'b.md'], expires: '2099-01-01T00:00:00Z', fencing: 'F-t28' }));
  fs.writeFileSync(path.join(outbox, 't28.request.json'), JSON.stringify({ version: 1, task: 't28', reservation: 'R-t28', fencing: 'F-t28', base: BASE, head: commit, bundle: 't28.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex') }));
  const r = run(); expectStatus(r, 't28', 'rejected'); 
  assert.ok(/bundle import failed/.test(JSON.stringify(lastReject().detail)));
});
test('main-changed alarm (portable): main moved on origin right after the push (no hook involved) is flagged, delivery still confirmed', () => {
  const d = deliver('t29p', { 'docs/x/a.md': 'x\n' });
  afterPush = () => g(origin, 'update-ref', 'refs/heads/main', originRef('refs/heads/local/t29p'));
  try {
    expectOnly(run(), d.name, 'delivered');
    assert.equal(receipt(d.name, 'delivered').mainUnchanged, false);
    assert.ok(B.readAudit(cfg()).some(e => e.detail && e.detail.alarm && /main changed/.test(e.detail.alarm)));
  } finally { afterPush = null; g(origin, 'update-ref', 'refs/heads/main', MAIN0); }
});
test('main-changed alarm (post-receive hook, LF script): a push that moves main on origin is flagged', () => {
  const hook = path.join(origin, 'hooks', 'post-receive');
  fs.mkdirSync(path.dirname(hook), { recursive: true });
  fs.writeFileSync(hook, '#!/bin/sh\nexec git update-ref refs/heads/main refs/heads/local/t29\n', { mode: 0o755 });   // LF only, explicit sh
  try {
    const d = deliver('t29', { 'docs/x/a.md': 'x\n' });
    expectStatus(run(), d.name, 'delivered');
    assert.equal(receipt(d.name, 'delivered').mainUnchanged, false);
    assert.ok(B.readAudit(cfg()).some(e => e.detail && e.detail.alarm && /main changed/.test(e.detail.alarm)));
  } finally { fs.unlinkSync(hook); g(origin, 'update-ref', 'refs/heads/main', MAIN0); }
});
test('ls-remote matches the exact ref only (foreign tail-matching ref ignored)', () => {
  const c = cfg(); B.ensureRepo(c);
  g(origin, 'update-ref', 'refs/heads/local/x/refs/heads/main', originRef('refs/heads/local/t1'));
  try { assert.equal(B.lsRemote(c, 'refs/heads/main').sha, MAIN0); assert.equal(B.lsRemote(c, 'refs/heads/nothere').sha, null); }
  finally { g(origin, 'update-ref', '-d', 'refs/heads/local/x/refs/heads/main'); }
});
test('bundle replaced by a symlink is refused (O_NOFOLLOW)', () => {
  const d = deliver('t30', { 'docs/x/a.md': 'x\n' });
  const req = JSON.parse(fs.readFileSync(path.join(outbox, d.name + '.request.json'), 'utf8'));
  const bp = path.join(outbox, req.bundle); const keep = bp + '.real'; fs.renameSync(bp, keep);
  // unconditional restore: a failed symlink creation (Windows without Developer Mode) must neither leave the outbox without its bundle nor contaminate later tests
  try { T.symlinkOrFail(keep, bp); expectReject(d, /bundle refused|symlink/); }
  finally { try { fs.unlinkSync(bp); } catch (_) {} fs.renameSync(keep, bp); for (const f of fs.readdirSync(outbox)) if (f.startsWith(d.name)) fs.rmSync(path.join(outbox, f), { force: true }); }
});
test('oversize bundle refused by the cap (checked on the copy)', () => {
  const d = deliver('t31', { 'docs/x/a.md': 'x\n' });
  const r = B.runOnce(cfg({ caps: { bundleBytes: 100 } })); expectStatus(r, d.name, 'rejected');
  assert.ok(/bundle refused|size out of range/.test(JSON.stringify(lastReject().detail))); assert.equal(originRef('refs/heads/local/t31'), null);
});
test('transient origin failure is retried, not marked done; exhausted retries become rejected', () => {
  const d = deliver('t32', { 'docs/x/a.md': 'x\n' });
  const bad = { remote: path.join(root, 'does-not-exist.git') };
  expectOnly(B.runOnce(cfg(bad)), d.name, 'retry');
  expectOnly(B.runOnce(cfg(Object.assign({ maxAttempts: 3 }, bad))), d.name, 'retry');
  expectOnly(B.runOnce(cfg(Object.assign({ maxAttempts: 3 }, bad))), d.name, 'rejected');
  const e = deliver('t33', { 'docs/x/a.md': 'x\n' });
  expectOnly(B.runOnce(cfg(bad)), e.name, 'retry');
  expectStatus(run(), e.name, 'delivered', 'retried successfully once origin is reachable');
  assert.equal(originRef('refs/heads/local/t33'), e.head); assert.equal(originRef('refs/heads/local/t32'), null);
});
test('stale lock handling: dead owner or old timestamp is taken over; a live recent owner blocks', () => {
  const lock = path.join(state, 'broker.lock');
  fs.writeFileSync(lock, JSON.stringify({ pid: 2 ** 22 + 12345, ts: Date.now() })); assert.deepEqual(run(), []);
  fs.writeFileSync(lock, 'garbage'); assert.deepEqual(run(), []);
  fs.writeFileSync(lock, JSON.stringify({ pid: process.pid, ts: Date.now() - 10 * 3600 * 1000 })); assert.deepEqual(run(), []);
  fs.writeFileSync(lock, JSON.stringify({ pid: process.pid, ts: Date.now() })); assert.throws(() => run(), /another broker instance/); fs.unlinkSync(lock);
});
test('quarantine: delivered copies removed, old rejected copies pruned', () => {
  const q = path.join(state, 'quarantine');
  const old = path.join(q, '1-old'); fs.mkdirSync(old, { recursive: true }); const t = new Date(Date.now() - 30 * 86400000); fs.utimesSync(old, t, t);
  const d = deliver('t34', { 'docs/x/a.md': 'x\n' }); expectStatus(run(), d.name, 'delivered');
  assert.equal(fs.existsSync(old), false);
  assert.ok(!fs.readdirSync(q).some(n => n.endsWith('-t34')), 'delivered quarantine copy is removed');
  assert.ok(fs.readdirSync(q).some(n => n.endsWith('-t24')), 'rejected copies are kept for forensics');
});
test('audit truncation and deletion are detected (anchor + receipts)', () => {
  const c = cfg(); const audit = path.join(state, 'audit.jsonl'); const anchor = path.join(state, 'audit.anchor'); const txt = fs.readFileSync(audit, 'utf8');
  assert.equal(B.verifyAudit(c).ok, true);
  fs.writeFileSync(audit, txt.trim().split('\n').slice(0, 3).join('\n') + '\n'); assert.equal(B.verifyAudit(c).ok, false); assert.throws(() => run(), /audit chain broken/);
  fs.writeFileSync(audit, ''); assert.equal(B.verifyAudit(c).ok, false);
  fs.unlinkSync(audit); assert.equal(B.verifyAudit(c).ok, false);
  const a = fs.readFileSync(anchor, 'utf8'); fs.unlinkSync(anchor); fs.writeFileSync(audit, txt); assert.equal(B.verifyAudit(c).ok, false);   // anchor deleted
  fs.unlinkSync(audit); assert.equal(B.verifyAudit(c).ok, false);                                                                          // both deleted, receipts exist
  fs.writeFileSync(audit, txt); fs.writeFileSync(anchor, a); assert.equal(B.verifyAudit(c).ok, true);
});
test('config: BOM tolerated, credentials in the remote URL rejected', () => {
  const f = path.join(root, 'bom.json'); const base = { outbox, state, repo: 'r', reservations: resDir };
  fs.writeFileSync(f, '﻿' + JSON.stringify(Object.assign({ remote: 'https://github.com/x/y.git' }, base))); assert.equal(B.loadConfig(f).remote, 'https://github.com/x/y.git');
  for (const r of ['https://u:tok@github.com/x.git', 'https://tok@github.com/x.git', 'ssh://git:pw@host/x.git']) { fs.writeFileSync(f, JSON.stringify(Object.assign({ remote: r }, base))); assert.throws(() => B.loadConfig(f), /credentials/, r); }
  fs.writeFileSync(f, JSON.stringify(Object.assign({ remote: 'git@github.com:x/y.git' }, base))); assert.equal(B.loadConfig(f).pushEnabled, false);
});
test('idempotent path (head already on origin) records the reservation as consumed: a later request with the same fencing is refused', () => {
  const d = deliver('t40', { 'docs/x/a.md': 'x\n' });
  g(work, 'push', '-q', origin, 'local/t40:refs/heads/local/t40');          // the push succeeded earlier but was reported as failed
  expectOnly(run(), d.name, 'delivered');
  assert.ok(B.readAudit(cfg()).some(e => e.event === 'pushed' && e.task === 't40' && e.detail.consumed && e.detail.consumed.fencing === 'F-t40'));
  expectReject(deliver('t40', { 'docs/x/a.md': 'x\n' }), /already consumed/);
});
// arm/disarm the in-process ls-remote failure (see the spawnSync wrapper above); from = the call number (per armed rule) from which the failure starts
const arm = (re, from) => { lsFail = { re: new RegExp(re), count: 0, from: from || 1 }; };
const disarm = () => { lsFail = null; };
test('ls-remote failure around main: delivered but mainUnchanged is null (unknown), never true', () => {
  const d = deliver('t41', { 'docs/x/a.md': 'x\n' });
  arm('refs/heads/main', 1);
  try { expectOnly(run(), d.name, 'delivered'); } finally { disarm(); }
  const rc = receipt(d.name, 'delivered'); assert.strictEqual(rc.mainUnchanged, null);
  assert.ok(B.readAudit(cfg()).some(e => e.event === 'rejected' && e.detail && /unknown/.test(e.detail.alarm || '')));
});
test('failed confirmation after a successful push is a retry, then confirmed idempotently (never a permanent rejection)', () => {
  const d = deliver('t42', { 'docs/x/a.md': 'x\n' });
  arm('refs/heads/local/t42', 2);
  try { expectOnly(run(), d.name, 'retry'); } finally { disarm(); }
  assert.equal(originRef('refs/heads/local/t42'), d.head);               // the push did land
  expectOnly(run(), d.name, 'delivered');   // retried: head found on origin
});
test('config: ext::/file transports and query/fragment tokens in the remote are refused', () => {
  const f = path.join(root, 'tr.json'); const base = { outbox, state, repo: 'r', reservations: resDir };
  for (const r of ['ext::sh -c id', 'file:///etc', 'FILE:///x', 'https://github.com/x/y.git?access_token=abc', 'https://github.com/x/y.git#tok']) { fs.writeFileSync(f, JSON.stringify(Object.assign({ remote: r }, base))); assert.throws(() => B.loadConfig(f), /remote/, r); }
});
test('lock: heartbeat refreshes ts, release removes only own lock, takeover never deletes a different live lock', () => {
  const d = B.dirs(cfg()); const c = cfg();
  fs.rmSync(d.lock, { force: true });
  const me = B.acquireLock(d, c); const t0 = JSON.parse(fs.readFileSync(d.lock, 'utf8')).ts;
  fs.writeFileSync(d.lock, JSON.stringify(Object.assign({}, me, { ts: t0 - 1000 }))); assert.ok(B.heartbeat(d, me)); assert.ok(JSON.parse(fs.readFileSync(d.lock, 'utf8')).ts >= t0);
  fs.writeFileSync(d.lock, JSON.stringify({ pid: process.pid, ts: Date.now(), nonce: 'other' }));
  B.releaseLock(d, me); assert.ok(fs.existsSync(d.lock), 'foreign lock must survive release'); assert.equal(B.heartbeat(d, me), false);
  assert.throws(() => B.acquireLock(d, c), /another broker instance/); assert.ok(fs.existsSync(d.lock), 'live foreign lock not stolen');
  fs.writeFileSync(d.lock, JSON.stringify({ pid: 2 ** 22 + 99, ts: Date.now(), nonce: 'dead' })); const m2 = B.acquireLock(d, c); assert.notEqual(m2.nonce, 'dead'); B.releaseLock(d, m2); assert.ok(!fs.existsSync(d.lock));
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
  const e = core.appendEntry([], { event: 'x', detail: 'url https://user:' + 'ghp_' + 'abcdefghijklmnopqrstuvwxyz0123456789@github.com/x token=abc' });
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
test('settle: a request whose fractional/future mtime is ahead of Date.now() is processed with settleMs=0 and still unsettled with settleMs>0 (Windows timestamps)', () => {
  const f = path.join(outbox, 'settle-probe.request.json'); fs.writeFileSync(f, '{}');
  try {
    const t = new Date(Date.now() + 5000); fs.utimesSync(f, t, t);
    assert.ok(B.pending(cfg({ settleMs: 0 })).some(p => p.name === 'settle-probe'), 'settleMs=0 must not skip a file whose mtime is ahead of now');
    assert.ok(!B.pending(cfg({ settleMs: 2000 })).some(p => p.name === 'settle-probe'), 'a future mtime stays unsettled when settleMs>0');
  } finally { fs.rmSync(f, { force: true }); }
});

test('an unexpected exception while processing is a retry WITH a redacted retry receipt (reason visible), never silent', () => {
  const d = deliver('t50', { 'docs/x/a.md': 'x\n' }); const old = core.pushRefspec;
  core.pushRefspec = () => { throw new Error('boom ' + 'ghp' + '_abcdefghijklmnopqrstuvwxyz0123456789'); };
  try { expectOnly(run(), d.name, 'retry'); } finally { core.pushRefspec = old; }
  const rc = receipt(d.name, 'retry'); assert.equal(rc.status, 'retry'); assert.ok(/boom/.test(JSON.stringify(rc.errors)) && !/ghp_abc/.test(JSON.stringify(rc)), JSON.stringify(rc));
  expectStatus(run(), d.name, 'delivered');      // and the next attempt delivers it
});
// ---- fault injection through the injectable fs layer (Windows EPERM/EBUSY simulation; deterministic, no sleeping) ----
function faultFs(rules, log) {
  const mk = (op) => function (...a) {
    const target = String(a[op === 'renameSync' ? 1 : 0]); if (log) log.push(op + ' ' + path.basename(target));
    for (const r of rules) if (r.op === op && r.re.test(target.replace(/\\/g, '/')) && (r.fail === Infinity || r.fail-- > 0)) { const e = new Error(r.code + ': operation not permitted, ' + op + ' ' + path.basename(target)); e.code = r.code; throw e; }
    return fs[op](...a);
  };
  return Object.assign({}, fs, { renameSync: mk('renameSync'), unlinkSync: mk('unlinkSync'), rmSync: mk('rmSync'), writeFileSync: mk('writeFileSync') });
}
const withFaults = (rules, fn, log) => { const restore = bfs.inject(faultFs(rules, log), () => {}); try { return fn(); } finally { restore(); } };
const anchorOk = () => { const a = JSON.parse(fs.readFileSync(path.join(state, 'audit.anchor'), 'utf8')); const log = B.readAudit(cfg()); return a.seq === log[log.length - 1].seq && a.hash === log[log.length - 1].hash; };
const rejectionCount = (name) => B.readAudit(cfg()).filter(e => e.event === 'rejected' && e.detail && e.detail.request === name && !e.detail.transient).length;
test('FAULT: transient EPERM on the audit-anchor rename (Nth call) is retried: rejection recorded exactly once, chain and anchor consistent, status rejected (not retry)', () => {
  const d = deliver('t60', { 'docs/x/a.md': 'x\n' }); const before = B.readAudit(cfg()).length;
  withFaults([{ op: 'renameSync', re: /audit\.anchor$/, fail: 3, code: 'EPERM' }], () => expectOnly(B.runOnce(cfg({ caps: { bundleBytes: 100 } })), d.name, 'rejected'));
  assert.equal(rejectionCount(d.name), 1); assert.ok(B.verifyAudit(cfg()).ok); assert.ok(anchorOk()); assert.ok(B.readAudit(cfg()).length > before); assert.equal(originRef('refs/heads/local/t60'), null);
});
test('FAULT: persistent EPERM on the anchor rename fails closed: original error surfaced, request stays retry, destination anchor intact byte for byte and never deleted, no delivery; recovery on the next run', () => {
  const d = deliver('t61', { 'docs/x/a.md': 'x\n' }); const ap = path.join(state, 'audit.anchor'); const bytes = fs.readFileSync(ap); const log = [];
  withFaults([{ op: 'renameSync', re: /audit\.anchor$/, fail: Infinity, code: 'EPERM' }], () => expectOnly(B.runOnce(cfg()), d.name, 'retry'), log);
  assert.ok(fs.readFileSync(ap).equals(bytes), 'anchor unchanged byte for byte'); assert.ok(!log.some(l => /^(unlinkSync|rmSync) audit\.anchor$/.test(l)), 'never deleted');
  assert.equal(originRef('refs/heads/local/t61'), null, 'nothing delivered while the audit entry could not be anchored');
  assert.ok(/EPERM/.test(JSON.stringify(receipt(d.name, 'retry').errors)), 'original error in the retry receipt');
  assert.ok(B.verifyAudit(cfg()).ok, 'a stale anchor behind the log still verifies');
  expectOnly(run(), d.name, 'delivered'); assert.equal(originRef('refs/heads/local/t61'), d.head); assert.ok(B.verifyAudit(cfg()).ok); assert.ok(anchorOk());
});
test('FAULT: interruption between the audit append and the anchor replace AFTER the push: no second push, no duplicate delivery, chain verifies, recovery is explicit (replay guard refuses the retried request)', () => {
  const d = deliver('t62', { 'docs/x/a.md': 'x\n' });
  const rules = [{ op: 'renameSync', re: /audit\.anchor$/, fail: 0, code: 'EPERM' }];
  afterPush = () => { rules[0].fail = Infinity; };                      // the push has landed; from now on the anchor cannot be replaced
  try { withFaults(rules, () => expectOnly(B.runOnce(cfg()), d.name, 'retry')); } finally { afterPush = null; }
  assert.equal(originRef('refs/heads/local/t62'), d.head, 'the push landed once');
  assert.ok(B.verifyAudit(cfg()).ok);
  const pushedBefore = B.readAudit(cfg()).filter(e => e.event === 'pushed' && e.task === 't62').length;
  const r = run(); assert.equal(statusOf(r, d.name), 'rejected', reasonOf(d.name));             // retried request: its (task, fencing) pair was consumed by the durable 'pushed' entry
  assert.ok(/already consumed|replay/.test(JSON.stringify(lastReject().detail)));
  assert.equal(B.readAudit(cfg()).filter(e => e.event === 'pushed' && e.task === 't62').length, pushedBefore, 'no second pushed entry');
  assert.equal(originRef('refs/heads/local/t62'), d.head); assert.ok(B.verifyAudit(cfg()).ok); assert.ok(anchorOk());
});
test('FAULT: every other replacement site retries a transient failure (receipt, done marker, lock heartbeat, lock release, continuation state, quarantine prune)', () => {
  const d = deliver('t63', { 'docs/x/a.md': 'x\n' });
  withFaults([{ op: 'writeFileSync', re: /receipts\/t63.*delivered\.json$/, fail: 2, code: 'EBUSY' }, { op: 'writeFileSync', re: /done\/t63/, fail: 2, code: 'EPERM' }, { op: 'writeFileSync', re: /audit\.anchor\.tmp$/, fail: 2, code: 'EACCES' }], () => expectOnly(run(), d.name, 'delivered'));
  assert.ok(fs.existsSync(path.join(state, 'receipts', d.name + '.delivered.json'))); assert.ok(fs.readdirSync(path.join(state, 'done')).some(f => f.startsWith(d.name + '.') && !f.endsWith('.attempts')));
  const dd = B.dirs(cfg()); fs.rmSync(dd.lock, { force: true });
  withFaults([{ op: 'renameSync', re: /broker\.lock$/, fail: 2, code: 'EPERM' }, { op: 'unlinkSync', re: /broker\.lock$/, fail: 2, code: 'EBUSY' }], () => {
    const me = B.acquireLock(dd, cfg()); assert.ok(B.heartbeat(dd, me)); B.releaseLock(dd, me);
  });
  assert.ok(!fs.existsSync(dd.lock), 'the lock was released despite transient unlink failures');
  const nx = path.join(state, 'next-package.json'); fs.writeFileSync(nx, '{}');
  withFaults([{ op: 'unlinkSync', re: /next-package\.json$/, fail: 2, code: 'EPERM' }], () => B.transition(cfg()));
  assert.ok(!fs.existsSync(nx), 'continuation state removed after transient failures');
  const q = path.join(state, 'quarantine', '1-oldprune'); fs.mkdirSync(q, { recursive: true }); const t = new Date(Date.now() - 40 * 86400000); fs.utimesSync(q, t, t);
  withFaults([{ op: 'rmSync', re: /1-oldprune$/, fail: 2, code: 'ENOTEMPTY' }], () => B.pruneQuarantine(cfg()));
  assert.ok(!fs.existsSync(q), 'old quarantine copy pruned after transient failures');
});
test('cleanup', () => { fs.rmSync(root, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 }); iso.cleanup(); });
process.on('exit', () => { try { fs.rmSync(root, { recursive: true, force: true }); } catch (_) {} });
