'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path');
const { execFileSync } = require('child_process');
const B = require('./broker-core.js');
const iso = require('./broker-testenv.js').makeGitIsolation().apply();   // empty real git config files: no user/system config (autocrlf etc.) can leak into the real-repo tests

const base = 'a'.repeat(40), head = 'b'.repeat(40);
const res = { base_sha: base, branch: 'local/t1', allowed: ['docs/x/', 'src/a.js'], executable: ['docs/x/run.sh'], expires: '2099-01-01T00:00:00Z', fencing: 'f1' };
const mk = (over = {}, ch) => Object.assign({ branch: 'local/t1', base, head, merges: 0, authors: [B.IDENTITY], commits: 2, bundleBytes: 1000, refs: ['refs/heads/local/t1'], fencing: 'f1',
  changes: ch || [{ status: 'A', path: 'docs/x/a.md', oldMode: '000000', newMode: '100644', size: 10 }] }, over);
const bad = (d, re) => { const r = B.validateDelivery(res, d); assert.equal(r.ok, false); assert.ok(r.errors.some(e => re.test(e)), r.errors.join('|')); };
const chg = (path, extra) => mk({}, [Object.assign({ status: 'A', path, oldMode: '000000', newMode: '100644', size: 1 }, extra)]);

test('valid delivery', () => assert.deepEqual(B.validateDelivery(res, mk()), { ok: true, errors: [] }));
test('executable only when reserved', () => {
  assert.ok(B.validateDelivery(res, chg('docs/x/run.sh', { newMode: '100755' })).ok);
  bad(chg('docs/x/other.sh', { newMode: '100755' }), /executable/);
});
test('scope and protected paths', () => {
  bad(chg('src/b.js'), /outside allow-list/);
  bad(chg('.github/workflows/a.yml'), /protected/);
  bad(chg('CLAUDE.md'), /protected/);
  bad(chg('docs/x/migrations/1.sql'), /protected/);
  bad(chg('Tools/Verify/a.js'), /protected/);
});
test('path tricks', () => {
  bad(chg('docs/x/../../CLAUDE.md'), /traversal/);
  bad(chg('/etc/passwd'), /traversal|unsafe/);
  bad(chg('docs/x/a\\b'), /unsafe/);
  bad(chg('docs/x/.git/config'), /git metadata/);
});
test('symlink, submodule, binary, lfs, delete, mode change, size', () => {
  bad(chg('docs/x/l', { newMode: '120000' }), /symlink/);
  bad(chg('docs/x/s', { newMode: '160000' }), /submodule/);
  bad(chg('docs/x/b', { binary: true }), /binary/);
  bad(chg('docs/x/l2', { lfs: true }), /LFS/);
  bad(chg('docs/x/d', { status: 'D' }), /add\/modify/);
  bad(chg('docs/x/m', { status: 'M', oldMode: '100755' }), /mode change/);
  bad(chg('docs/x/big', { size: 3 * 1024 * 1024 }), /too large/);
});
test('delivery-level checks', () => {
  bad(mk({ merges: 1 }), /merge/);
  bad(mk({ authors: ['x <y@z>'] }), /identity/);
  bad(mk({ base: 'c'.repeat(40) }), /base/);
  bad(mk({ branch: 'main' }), /branch/);
  bad(mk({ fencing: 'zz' }), /fencing/);
  bad(mk({ bundleBytes: 99 * 1024 * 1024 }), /bundle size/);
  bad(mk({ refs: ['refs/heads/local/t1', 'refs/tags/v1'] }), /exactly/);
  bad(mk({}, []), /no changes/);
  assert.ok(B.validateDelivery(Object.assign({}, res, { expires: '2000-01-01T00:00:00Z' }), mk()).errors.some(e => /expired/.test(e)));
  assert.equal(B.validateDelivery(null, null).ok, false);
});
test('refspec has no force and rejects unsafe targets', () => {
  assert.equal(B.pushRefspec(mk()), `${head}:refs/heads/local/t1`);
  assert.throws(() => B.pushRefspec(mk({ branch: 'main' })));
  assert.throws(() => B.pushRefspec(mk({ head: 'zz' })));
});
test('audit chain, redaction, tamper detection', () => {
  const log = [];
  log.push(B.appendEntry(log, { event: 'request', task: 't1', detail: { url: 'https://user:ghp_abcdefghijklmnopqrstuvwx1234@github.com/x', note: 'Authorization: Bearer abc123' }, ts: '2026-01-01T00:00:00Z' }));
  log.push(B.appendEntry(log, { event: 'pushed', task: 't1', detail: 'ok', ts: '2026-01-01T00:00:01Z' }));
  const s = JSON.stringify(log);
  assert.ok(!/ghp_|abc123|user:/.test(s), s);
  assert.deepEqual(B.verifyChain(log), { ok: true, head: log[1].hash });
  const t = JSON.parse(JSON.stringify(log)); t[0].detail = 'edited';
  assert.deepEqual(B.verifyChain(t), { ok: false, brokenAt: 0 });
  assert.equal(B.verifyChain([log[1]]).ok, false);
  assert.equal(B.verifyChain([log[1], log[0]]).ok, false);
});
test('describeRange on a real temp repo + validation', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'brk-'));
  const g = (...a) => execFileSync('git', ['-C', d, '-c', 'user.name=Claude Local', '-c', 'user.email=claude-local@hasm.invalid', ...a], { encoding: 'utf8' }).trim();
  g('init', '-q'); fs.writeFileSync(path.join(d, 'r'), 'x'); g('add', '.'); g('commit', '-qm', 'base');
  const b = g('rev-parse', 'HEAD');
  fs.mkdirSync(path.join(d, 'docs/x'), { recursive: true });
  fs.writeFileSync(path.join(d, 'docs/x/a.md'), 'hello'); fs.writeFileSync(path.join(d, 'docs/x/bin'), Buffer.from([1, 0, 2]));
  g('add', '.'); g('commit', '-qm', 'w'); const h = g('rev-parse', 'HEAD');
  const dr = B.describeRange(d, b, h);
  assert.equal(dr.commits, 1); assert.equal(dr.merges, 0); assert.equal(dr.changes.length, 2);
  assert.ok(dr.changes.find(c => c.path === 'docs/x/bin').binary);
  const r = B.validateDelivery({ ...res, base_sha: b }, Object.assign(dr, { branch: 'local/t1', bundleBytes: 500, refs: ['refs/heads/local/t1'], fencing: 'f1' }));
  assert.deepEqual(r.errors, ['binary file: docs/x/bin']);
  fs.rmSync(d, { recursive: true, force: true });
});

test('CODEOWNERS (any location), .gitattributes, .gitmodules are always protected', () => {
  const r2 = Object.assign({}, res, { allowed: ['CODEOWNERS', 'docs/', 'x/'] });
  for (const p of ['CODEOWNERS', 'docs/CODEOWNERS', '.github/CODEOWNERS', 'docs/x/.gitattributes', 'x/y/CODEOWNERS', '.gitattributes', 'x/.gitmodules']) {
    const r = B.validateDelivery(r2, chg(p)); assert.equal(r.ok, false, p); assert.ok(r.errors.some(e => /protected/.test(e)), p);
  }
});
test('expiry fails closed', () => {
  for (const ex of [undefined, '', 'not-a-date', null, 123]) assert.equal(B.validateDelivery(Object.assign({}, res, { expires: ex }), mk()).ok, false, String(ex));
  assert.equal(B.validateDelivery(Object.assign({}, res, { expires: '2000-01-01T00:00:00Z' }), mk()).ok, false);
});
test('redaction: ssh url credentials, bare Bearer, JSON token fields, key=value', () => {
  const out = JSON.stringify(B.redact(['ssh://git:pw@host/x', 'Bearer abc.def-123', '{"token":"s3cr3t"}', '{"password": "p4ss"}', 'api_key=zzz', 'https://u:t@h/x']));
  for (const leak of ['pw@', 'abc.def', 's3cr3t', 'p4ss', 'zzz', 'u:t@']) assert.ok(!out.includes(leak), leak + ' leaked: ' + out);
});

test('PROTECTED covers agent-instruction files at any depth', () => {
  const r2 = Object.assign({}, res, { allowed: ['docs/', 'x/', 'CLAUDE.md'] });
  for (const p of ['CLAUDE.md', 'docs/x/CLAUDE.md', 'x/CLAUDE.local.md', 'docs/x/AGENTS.md', 'x/y/.claude/settings.json', 'docs/x/.Claude/a', 'x/agents.MD'])
    { const r = B.validateDelivery(r2, chg(p)); assert.equal(r.ok, false, p); assert.ok(r.errors.some(e => /protected/.test(e)), p); }
});
test('PROTECTED is byte-identical in broker-core.js, finish.sh and hasm_console_v07.py', () => {
  const dir = __dirname; const js = B.PROTECTED.source.replace(/\\\//g, '/');
  const sh = /^PROTECTED='(.*)'$/m.exec(fs.readFileSync(path.join(dir, 'finish.sh'), 'utf8'))[1];
  const py = /^PROTECTED_RE = re\.compile\(r'(.*)', re\.I\)$/m.exec(fs.readFileSync(path.join(dir, '..', 'local-sdk', 'console', 'hasm_console_v07.py'), 'utf8'))[1];
  assert.equal(B.PROTECTED.flags, 'i'); assert.equal(sh, js); assert.equal(py, js);
});
test('Windows aliases and trailing dot/space components are refused', () => {
  const r2 = Object.assign({}, res, { allowed: ['docs/', 'x/', '.github./', 'tools/', 'GITHUB~1/'] });
  for (const p of ['.github./workflows/a.yml', 'tools/verify./x.js', 'docs/CODEOWNERS.', 'docs/x./a', 'GITHUB~1/a', 'docs/a:stream', 'docs/a::$DATA', 'docs\\x', 'docs/a ', 'docs/ b /c'])
    assert.equal(B.validateDelivery(r2, chg(p)).ok, false, p);
});
test('describeRange applies commit and file caps before inspecting everything', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'brk-cap-'));
  const g = (...a) => execFileSync('git', ['-C', d, '-c', 'user.name=Claude Local', '-c', 'user.email=claude-local@hasm.invalid', ...a], { encoding: 'utf8' }).trim();
  g('init', '-q'); fs.writeFileSync(path.join(d, 'r'), 'x'); g('add', '.'); g('commit', '-qm', 'base'); const b = g('rev-parse', 'HEAD');
  for (let i = 0; i < 3; i++) { fs.writeFileSync(path.join(d, 'f' + i), 'a' + i); g('add', '.'); g('commit', '-qm', 'c' + i); }
  const h = g('rev-parse', 'HEAD');
  assert.throws(() => B.describeRange(d, b, h, { commits: 2 }), /too many commits/);
  assert.throws(() => B.describeRange(d, b, h, { files: 2 }), /too many files/);
  assert.equal(B.describeRange(d, b, h, { commits: 3, files: 3 }).changes.length, 3);
  fs.rmSync(d, { recursive: true, force: true });
});
