'use strict';
// Single-worker integration of the Broker: reservation derived from the kit, outbox hand-off through the real submit.sh, delivery to a fake bare origin,
// technical prohibitions (main, force, delete, other branch, out-of-scope), credential-helper plumbing and the App-token helper (fake transport).
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path'), crypto = require('crypto');
const { execFileSync, spawnSync } = require('child_process');
const B = require('./broker-run.js');
const R = require('./broker-reserve.js');
const A = require('./broker-app-credential.js');
const T = require('./broker-testenv.js');
const iso = T.makeGitIsolation().apply();   // empty real config files (Git for Windows rejects os.devNull); also isolates the git children of the broker
const BASH = T.findBash();                  // Git for Windows bash on Windows (fails loudly when absent), 'bash' elsewhere

const ID = { GIT_AUTHOR_NAME: 'Claude Local', GIT_AUTHOR_EMAIL: 'claude-local@hasm.invalid', GIT_COMMITTER_NAME: 'Claude Local', GIT_COMMITTER_EMAIL: 'claude-local@hasm.invalid', GIT_CONFIG_GLOBAL: iso.global, GIT_CONFIG_SYSTEM: iso.system, GIT_CONFIG_NOSYSTEM: '1' };
const env = Object.assign({}, process.env, ID);
const g = (cwd, ...a) => execFileSync('git', a, { cwd, env, encoding: 'utf8' }).trim();
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'broker-single-'));
process.on('exit', () => { try { fs.rmSync(root, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 }); } catch (_) {} iso.cleanup(); });
const origin = path.join(root, 'origin.git'), seed = path.join(root, 'seed');
fs.mkdirSync(origin); g(origin, 'init', '--bare', '-q', '-b', 'main');
fs.mkdirSync(seed); g(seed, 'init', '-q', '-b', 'main');
fs.mkdirSync(path.join(seed, 'docs/p03'), { recursive: true }); fs.writeFileSync(path.join(seed, 'docs/p03/keep.md'), 'k\n'); fs.writeFileSync(path.join(seed, 'README.md'), 'r\n');
g(seed, 'add', '-A'); g(seed, 'commit', '-qm', 'base'); g(seed, 'remote', 'add', 'origin', origin); g(seed, 'push', '-q', 'origin', 'main');
const BASE = g(seed, 'rev-parse', 'HEAD');
const ref = r => { try { return g(origin, 'rev-parse', '--verify', '-q', r); } catch (_) { return null; } };
const MAIN0 = ref('refs/heads/main');

// worker side: kit (what setup.sh --auto-delivery creates) + clone
const wroot = path.join(root, 'hasm-local'), kit = path.join(wroot, 'kit'), outbox = path.join(wroot, 'outbox');
fs.mkdirSync(path.join(kit, 'tasks'), { recursive: true });
for (const f of ['finish.sh', 'submit.sh', 'binary-policy.js']) fs.copyFileSync(path.join(__dirname, f), path.join(kit, f));
function prepare(task, allowed, exec) {
  const dir = path.join(wroot, task);
  g(root, 'clone', '-q', origin, dir); g(dir, 'checkout', '-q', '-b', 'local/' + task, BASE);
  fs.mkdirSync(path.join(dir, '.local-worker'), { recursive: true });
  fs.writeFileSync(path.join(dir, '.local-worker/BASE_SHA'), BASE + '\n'); fs.writeFileSync(path.join(dir, '.local-worker/allowed-paths.txt'), allowed.join('\n') + '\n');
  fs.appendFileSync(path.join(dir, '.git/info/exclude'), '.local-worker/\n');
  for (const [ext, txt] of [['base', BASE + '\n'], ['allowed', allowed.join('\n') + '\n'], ['executable', (exec || []).join('\n')]]) fs.writeFileSync(path.join(kit, 'tasks', task + '.' + ext), txt);
  return dir;
}
const commit = (dir, files, msg) => { for (const [rel, txt] of Object.entries(files)) { const f = path.join(dir, rel); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, txt); } g(dir, 'add', '-A'); g(dir, 'commit', '-qm', msg || 'work'); return g(dir, 'rev-parse', 'HEAD'); };
const submit = (dir) => {
  const r = spawnSync(BASH, [T.toBashPath(path.join(kit, 'submit.sh')), '--dir', T.toBashPath(dir)], { env, encoding: 'utf8' });
  if (r.error || r.status === null) throw new Error('submit.sh did not run to completion: error=' + (r.error && (r.error.code || r.error.message)) + ' signal=' + r.signal + ' bash=' + BASH);   // never an opaque "undefined status"
  return r;
};

const resDir = path.join(root, 'broker', 'reservations'), state = path.join(root, 'broker', 'state');
const cfgFile = path.join(root, 'broker', 'config.json');
fs.mkdirSync(path.dirname(cfgFile), { recursive: true });
const cfg = (over) => { fs.writeFileSync(cfgFile, JSON.stringify(Object.assign({ outbox, state, repo: path.join(root, 'broker', 'broker.git'), remote: origin, reservations: resDir, pushEnabled: true, credentialHelper: '!true', settleMs: 0 }, over || {}))); return B.loadConfig(cfgFile); };
const derive = (task, o) => R.derive(Object.assign({ kit, task, expectBase: BASE, out: resDir }, o || {}));
const lastReject = () => B.readAudit(cfg()).filter(e => e.event === 'rejected').pop();

test('globToAllowed: exact files and dir/* convert; every other form is refused (fail closed)', () => {
  assert.equal(R.globToAllowed('docs/p03/*'), 'docs/p03/'); assert.equal(R.globToAllowed('docs/p03/**'), 'docs/p03/'); assert.equal(R.globToAllowed('docs/a.md'), 'docs/a.md');
  for (const bad of ['docs/*.md', '*', 'docs/*/x', 'docs/p03/', '../x', '/abs', 'a b', 'docs/[a]', 'docs/?', '.github/*', 'CLAUDE.md', 'src/x/migrations/*', 'a/.claude/b', 'tools/verify/*']) assert.throws(() => R.globToAllowed(bad), undefined, bad);
});

test('derive: base must equal the Cloud-assigned base; scope is read from the kit; fencing handed to the kit; no silent overwrite; renew issues a new fencing', () => {
  prepare('P03-A', ['docs/p03/*', 'src/tool.js'], ['src/tool.js']);
  assert.throws(() => derive('P03-A', { expectBase: 'c'.repeat(40) }), /differs from the Cloud-assigned base/);
  assert.ok(!fs.existsSync(path.join(resDir, 'P03-A.json')));
  const r = derive('P03-A');
  assert.deepEqual(r.allowed, ['docs/p03/', 'src/tool.js']); assert.deepEqual(r.executable, ['src/tool.js']); assert.equal(r.branch, 'local/P03-A'); assert.equal(r.base_sha, BASE);
  assert.equal(fs.readFileSync(path.join(kit, 'tasks', 'P03-A.fencing'), 'utf8').trim(), r.fencing);
  assert.throws(() => derive('P03-A'), /already exists/);
  const r2 = derive('P03-A', { renew: true }); assert.notEqual(r2.fencing, r.fencing);
  assert.throws(() => derive('P03-A', { hours: 99999 }), /out of range/);
  R.revoke({ task: 'P03-A', out: resDir }); assert.ok(!fs.existsSync(path.join(resDir, 'P03-A.json')));
});
test('derive refuses a protected or unsupported kit scope and an executable outside the allow-list', () => {
  prepare('P03-B', ['.github/*']); assert.throws(() => derive('P03-B'), /protected/);
  prepare('P03-C', ['docs/*.md']); assert.throws(() => derive('P03-C'), /not supported/);
  prepare('P03-D', ['docs/p03/*'], ['src/x.sh']); assert.throws(() => derive('P03-D'), /executable path not inside/);
  assert.throws(() => derive('../evil'), /unsafe task/);
});

test('single worker end to end: submit.sh writes bundle + request into the outbox, the broker delivers ONLY refs/heads/local/<task>, main untouched, audit verifies', () => {
  const dir = prepare('P03-TEST', ['docs/p03/*']); derive('P03-TEST');
  const head = commit(dir, { 'docs/p03/result.md': 'done\n' });
  const s = submit(dir); assert.equal(s.status, 0, s.stderr + s.stdout); assert.match(s.stdout, /SUBMITTED/);
  assert.ok(fs.readdirSync(outbox).some(f => f.endsWith('.request.json')) && fs.readdirSync(outbox).some(f => f.endsWith('.bundle')));
  const res = B.runOnce(cfg()); assert.deepEqual(res.map(x => x.status), ['delivered']);
  assert.equal(ref('refs/heads/local/P03-TEST'), head); assert.equal(ref('refs/heads/main'), MAIN0);
  assert.deepEqual(execFileSync('git', ['-C', origin, 'for-each-ref', '--format=%(refname)']).toString().split('\n').filter(Boolean).sort(), ['refs/heads/local/P03-TEST', 'refs/heads/main']);
  assert.equal(B.verifyAudit(cfg()).ok, true);
  const rc = fs.readdirSync(path.join(state, 'receipts')).filter(f => /P03-TEST.*delivered/.test(f)); assert.equal(rc.length, 1);
  assert.equal(JSON.parse(fs.readFileSync(path.join(state, 'receipts', rc[0]), 'utf8')).mainUnchanged, true);
});

test('prohibition: replay of the consumed reservation, a follow-up needs a renewed reservation; follow-up fast-forward is delivered, a divergent (force-style) rewrite is refused', () => {
  const dir = path.join(wroot, 'P03-TEST');
  const h2 = commit(dir, { 'docs/p03/more.md': 'more\n' });
  assert.equal(submit(dir).status, 0);
  B.runOnce(cfg()); assert.match(JSON.stringify(lastReject().detail), /already consumed/);       // same fencing: replay
  assert.equal(ref('refs/heads/local/P03-TEST') === h2, false);
  derive('P03-TEST', { renew: true }); fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  assert.equal(submit(dir).status, 0); assert.deepEqual(B.runOnce(cfg()).map(x => x.status), ['delivered']); assert.equal(ref('refs/heads/local/P03-TEST'), h2);
  // history rewrite: new branch from base with different content, same task
  g(dir, 'checkout', '-q', '-B', 'local/P03-TEST', BASE); const h3 = commit(dir, { 'docs/p03/other.md': 'rewrite\n' });
  derive('P03-TEST', { renew: true }); fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  assert.equal(submit(dir).status, 0); B.runOnce(cfg());
  assert.match(JSON.stringify(lastReject().detail), /not a fast-forward/); assert.equal(ref('refs/heads/local/P03-TEST'), h2); assert.notEqual(h3, h2);
  assert.equal(ref('refs/heads/main'), MAIN0);
});

test('scope cannot be widened by the worker after derive: edited kit + clone copies pass submit.sh but the broker refuses (trusted reservation)', () => {
  const dir = prepare('P03-W', ['docs/p03/*']); derive('P03-W');
  fs.chmodSync(path.join(kit, 'tasks', 'P03-W.allowed'), 0o644);
  const wide = ['docs/p03/*', 'README.md']; fs.writeFileSync(path.join(kit, 'tasks', 'P03-W.allowed'), wide.join('\n') + '\n'); fs.writeFileSync(path.join(dir, '.local-worker/allowed-paths.txt'), wide.join('\n') + '\n');
  commit(dir, { 'README.md': 'changed by the worker\n' }); fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const s = submit(dir); assert.equal(s.status, 0, s.stderr);                                  // the worker-side check is satisfied by the tampered copies
  B.runOnce(cfg()); assert.match(JSON.stringify(lastReject().detail), /outside allow-list: README\.md/); assert.equal(ref('refs/heads/local/P03-W'), null);
});

test('M1: derive --renew keeps the trusted scope; a kit edit before renew does not widen allowed/executable/base', () => {
  prepare('P03-RN', ['docs/p03/*'], []); const r = derive('P03-RN');
  const kf = (x) => path.join(kit, 'tasks', 'P03-RN.' + x);
  for (const x of ['allowed', 'executable', 'base']) { try { fs.chmodSync(kf(x), 0o644); } catch (_) {} }
  fs.writeFileSync(kf('allowed'), 'docs/p03/*\nsrc/*\nREADME.md\n'); fs.writeFileSync(kf('executable'), 'src/run.sh\n'); fs.writeFileSync(kf('base'), 'd'.repeat(40) + '\n');
  const r2 = derive('P03-RN', { renew: true });
  assert.deepEqual(r2.allowed, r.allowed); assert.deepEqual(r2.executable, []); assert.equal(r2.base_sha, BASE); assert.notEqual(r2.fencing, r.fencing);
  const onDisk = JSON.parse(fs.readFileSync(path.join(resDir, 'P03-RN.json'), 'utf8')); assert.deepEqual(onDisk.allowed, ['docs/p03/']); assert.deepEqual(onDisk.executable, []);
  assert.throws(() => derive('P03-RN', { renew: true, expectBase: 'c'.repeat(40) }), /differs from the Cloud-assigned base/);
});

test('prohibition: task main / another name without a reservation, hand-made requests for other refs and a missing reservation are refused; origin refs unchanged', () => {
  const dir = path.join(wroot, 'P03-W'); const head = g(dir, 'rev-parse', 'HEAD');
  const before = execFileSync('git', ['-C', origin, 'for-each-ref']).toString();
  fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const bp = path.join(outbox, 'x.bundle'); g(dir, 'bundle', 'create', bp, 'local/P03-W', '^' + BASE);
  const sha = crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex');
  for (const [name, task] of [['m', 'main'], ['o', 'other-branch'], ['bad', '../main'], ['hd', 'HEAD']]) fs.writeFileSync(path.join(outbox, name + '.request.json'), JSON.stringify({ version: 1, task, fencing: 'x', base: BASE, head, bundle: 'x.bundle', bundleSha256: sha, bundleBytes: fs.statSync(bp).size }));
  const r = B.runOnce(cfg()); assert.ok(r.length >= 4 && r.every(x => x.status === 'rejected'), JSON.stringify(r));
  assert.equal(execFileSync('git', ['-C', origin, 'for-each-ref']).toString(), before);
});

test('prohibition (static): the broker has exactly one push call with the computed refspec, no force/delete/tag/PR-API path, no credential in the worker kit', () => {
  const src = fs.readFileSync(path.join(__dirname, 'broker-run.js'), 'utf8') + fs.readFileSync(path.join(__dirname, 'broker-core.js'), 'utf8');
  assert.equal((src.match(/\['push'/g) || []).length, 1);
  for (const bad of [/--force/, /--delete/, /--mirror/, /--tags/, /push\.default/, /api\.github\.com/, /\bgh\s+(pr|api)\b/, /pulls\/\d+\/merge/]) assert.ok(!bad.test(src), String(bad));
  assert.ok(src.split('\n').filter(l => l.includes("['push'")).every(l => !l.includes('+') && l.includes('spec')));
  assert.match(src, /core\.pushRefspec\(\{ branch: ctx\.branch, head: req\.head \}\)/);
  assert.throws(() => require('./broker-core.js').pushRefspec({ branch: 'main', head: 'a'.repeat(40) }), /unsafe push target/);
  assert.throws(() => require('./broker-core.js').pushRefspec({ branch: 'local/../main', head: 'a'.repeat(40) }), /unsafe push target/);
  for (const f of ['submit.sh', 'finish.sh', 'setup.sh']) { const t = fs.readFileSync(path.join(__dirname, f), 'utf8'); assert.ok(!/ghp_|github_pat_/.test(t), f + ' token'); assert.ok(!/^\s*git (-C \S+ )?push\b/m.test(t), f + ' push'); }
});

test('binary policy is authoritative in the broker (sanitised-SVG staged; NUL file with an unknown type refused)', () => {
  let dir = prepare('P03-S', ['docs/p03/*']); derive('P03-S');
  commit(dir, { 'docs/p03/evil.svg': '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"><script>alert(1)</script></svg>\n' });
  fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  // bypass finish.sh (which has the same policy) by crafting the delivery directly: the broker must refuse on its own
  const head = g(dir, 'rev-parse', 'HEAD'); const bp = path.join(outbox, 's.bundle'); g(dir, 'bundle', 'create', bp, 'local/P03-S', '^' + BASE);
  const fencing = fs.readFileSync(path.join(kit, 'tasks', 'P03-S.fencing'), 'utf8').trim();
  fs.writeFileSync(path.join(outbox, 's.request.json'), JSON.stringify({ version: 1, task: 'P03-S', fencing, base: BASE, head, bundle: 's.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex'), bundleBytes: fs.statSync(bp).size }));
  B.runOnce(cfg()); assert.match(JSON.stringify(lastReject().detail), /binary policy/); assert.equal(ref('refs/heads/local/P03-S'), null);
  dir = prepare('P03-N', ['docs/p03/*']); derive('P03-N'); commit(dir, { 'docs/p03/zero.bin': 'a\0b' });
  fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const h2 = g(dir, 'rev-parse', 'HEAD'); const bp2 = path.join(outbox, 'n.bundle'); g(dir, 'bundle', 'create', bp2, 'local/P03-N', '^' + BASE);
  fs.writeFileSync(path.join(outbox, 'n.request.json'), JSON.stringify({ version: 1, task: 'P03-N', fencing: fs.readFileSync(path.join(kit, 'tasks', 'P03-N.fencing'), 'utf8').trim(), base: BASE, head: h2, bundle: 'n.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp2)).digest('hex'), bundleBytes: fs.statSync(bp2).size }));
  B.runOnce(cfg()); assert.match(JSON.stringify(lastReject().detail), /binary policy/); assert.equal(ref('refs/heads/local/P03-N'), null);
});

// ---- owner correction 2026-12-14 (1): binary/text classification of every blob is delegated to binary-policy.js
const zl = require('zlib');
const crcT = (() => { const t = []; for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
const crc32 = b => { let c = 0xFFFFFFFF; for (const x of b) c = crcT[(c ^ x) & 0xFF] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; };
const u32 = n => { const b = Buffer.alloc(4); b.writeUInt32BE(n >>> 0); return b; };
const chunk = (type, body) => { const tb = Buffer.concat([Buffer.from(type, 'latin1'), body]); return Buffer.concat([u32(body.length), tb, u32(crc32(tb))]); };
const mkPng = (seed) => { const w = 8, h = 8; const raw = Buffer.alloc(h * (1 + w * 4)); for (let y = 0; y < h; y++) { raw[y * (1 + w * 4)] = 0; for (let x = 0; x < w * 4; x++) raw[y * (1 + w * 4) + 1 + x] = (seed * 31 + x * 7 + y) & 255; }
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), chunk('IHDR', Buffer.concat([u32(w), u32(h), Buffer.from([8, 6, 0, 0, 0])])), chunk('IDAT', zl.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]); };
const mkWoff = () => { const b = Buffer.alloc(44 + 20 + 8); b.write('wOFF'); b.writeUInt32BE(b.length, 8); b.writeUInt16BE(1, 12); b.writeUInt32BE(64, 44 + 4); b.writeUInt32BE(8, 44 + 8); return b; };
const ELF = Buffer.concat([Buffer.from([0x7f, 0x45, 0x4c, 0x46, 2, 1, 1, 0]), Buffer.alloc(56)]);
let seq = 0;
// craft the delivery directly (finish.sh/submit.sh apply the same policy, the broker must hold on its own); returns the last rejection detail or null when delivered
function sendRaw(files, { exec = [], reserved = [], allowed = ['docs/p03/*'] } = {}) {
  const task = 'P03-B' + (++seq); const dir = prepare(task, allowed, reserved); derive(task);
  for (const [rel, data] of Object.entries(files)) { const f = path.join(dir, rel); fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, data); }
  g(dir, 'add', '-A'); for (const e of exec) g(dir, 'update-index', '--chmod=+x', e); g(dir, 'commit', '-qm', 'work');
  fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const head = g(dir, 'rev-parse', 'HEAD'); const bp = path.join(outbox, 'b.bundle'); g(dir, 'bundle', 'create', bp, 'local/' + task, '^' + BASE);
  fs.writeFileSync(path.join(outbox, 'b.request.json'), JSON.stringify({ version: 1, task, fencing: fs.readFileSync(path.join(kit, 'tasks', task + '.fencing'), 'utf8').trim(), base: BASE, head, bundle: 'b.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex'), bundleBytes: fs.statSync(bp).size }));
  const n0 = B.readAudit(cfg()).filter(e => e.event === 'rejected').length; const rs = B.runOnce(cfg());
  const delivered = ref('refs/heads/local/' + task) === head;
  return { delivered, results: rs, reject: B.readAudit(cfg()).filter(e => e.event === 'rejected').length > n0 ? JSON.stringify(lastReject().detail) : null };
}
test('binary delivery: six PNGs and a font are delivered through the broker (fast-forward, only local/<task>)', () => {
  const files = {}; for (let i = 1; i <= 6; i++) files['docs/p03/shot' + i + '.png'] = mkPng(i); files['docs/p03/f.woff'] = mkWoff();
  const r = sendRaw(files); assert.equal(r.reject, null, r.reject); assert.ok(r.delivered); assert.equal(ref('refs/heads/main'), MAIN0);
});
test('binary refusals stay refused: polyglot PNG+ELF, 8000 A + ELF in .txt, PDF, SVG, unknown binary, NUL text, executable bit, protected and out-of-scope binary', () => {
  const refused = (files, re, o) => { const r = sendRaw(files, o); assert.ok(!r.delivered, JSON.stringify(files).slice(0, 40)); assert.match(r.reject || '', re); };
  refused({ 'docs/p03/p.png': Buffer.concat([mkPng(1), ELF]) }, /binary policy/);
  refused({ 'docs/p03/a.txt': Buffer.concat([Buffer.alloc(8000, 65), ELF]) }, /binary policy/);
  refused({ 'docs/p03/a.pdf': Buffer.from('%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n') }, /not yet hardened/);
  refused({ 'docs/p03/a.svg': Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 4"><rect width="4" height="4"/></svg>\n') }, /not yet hardened/);
  refused({ 'docs/p03/a.dat': Buffer.from([1, 2, 0, 3, 4, 0, 5]) }, /binary policy/);
  refused({ 'docs/p03/n.txt': 'a\0b' }, /binary policy/);
  refused({ 'docs/p03/tool.sh': '#!/bin/sh\n' }, /executable mode not reserved/, { exec: ['docs/p03/tool.sh'] });
  refused({ 'docs/p03/ok.png': mkPng(2), 'other/o.png': mkPng(3) }, /outside allow-list|binary policy/);
  refused({ '.github/x.png': mkPng(4) }, /protected|outside allow-list/, { allowed: ['docs/p03/*'] });
  refused({ 'docs/p03/c.txt': 'token ghp_' + 'a'.repeat(36) + '\n', 'docs/p03/c.png': Buffer.concat([mkPng(5).subarray(0, mkPng(5).length - 12), chunk('tEXt', Buffer.from('k\0ghp_' + 'b'.repeat(36))), chunk('IEND', Buffer.alloc(0))]) }, /binary policy|credential|secret/i);
});
test('binary policy authoritative: module missing fails closed (static) and covers every commit of the range', () => {
  const src = fs.readFileSync(path.join(__dirname, 'broker-run.js'), 'utf8');
  assert.match(src, /binaryPolicy\) return reject\(c, ctx, \['binary policy module unavailable \(fail closed\)/);
  assert.match(src, /delegateBinary: true/); assert.doesNotMatch(src, /in addition to the per-commit NUL/);
  // add in commit 1, remove in commit 2: the intermediate blob is still classified
  const task = 'P03-Z' + (++seq); const dir = prepare(task, ['docs/p03/*']); derive(task);
  commit(dir, { 'docs/p03/a.dat': Buffer.from([0, 1, 2]) }); g(dir, 'rm', '-q', 'docs/p03/a.dat'); g(dir, 'commit', '-qm', 'rm');
  fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const head = g(dir, 'rev-parse', 'HEAD'); const bp = path.join(outbox, 'z.bundle'); g(dir, 'bundle', 'create', bp, 'local/' + task, '^' + BASE);
  fs.writeFileSync(path.join(outbox, 'z.request.json'), JSON.stringify({ version: 1, task, fencing: fs.readFileSync(path.join(kit, 'tasks', task + '.fencing'), 'utf8').trim(), base: BASE, head, bundle: 'z.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex'), bundleBytes: fs.statSync(bp).size }));
  B.runOnce(cfg()); assert.equal(ref('refs/heads/local/' + task), null);
});

test('L1: a VALID PNG at a RESERVED executable path and a font+ZIP polyglot are refused by the binary policy (100644-only and ZIP checks are load-bearing)', () => {
  const r1 = sendRaw({ 'docs/p03/x.png': mkPng(7) }, { exec: ['docs/p03/x.png'], reserved: ['docs/p03/x.png'] });
  assert.ok(!r1.delivered); assert.match(r1.reject || '', /binary policy.*100644|only 100644/);
  const eocd = Buffer.concat([Buffer.from([0x50, 0x4b, 0x05, 0x06]), Buffer.alloc(18)]);
  const r2 = sendRaw({ 'docs/p03/z.woff': Buffer.concat([mkWoff(), eocd]) }); assert.ok(!r2.delivered); assert.match(r2.reject || '', /ZIP archive/);
});
test('round 3 M1: the receipt and the audit carry the brief hash the reservation was bound to', () => {
  const task = 'P03-BR' + (++seq); const dir = prepare(task, ['docs/p03/*']);
  R.deriveFromParams({ kit, task, base: BASE, briefSha256: 'b'.repeat(64), allowed: 'docs/p03/*', out: resDir, ensure: true });
  commit(dir, { 'docs/p03/r.md': 'x\n' }); fs.readdirSync(outbox).forEach(f => fs.rmSync(path.join(outbox, f)));
  const head = g(dir, 'rev-parse', 'HEAD'); const bp = path.join(outbox, 'r.bundle'); g(dir, 'bundle', 'create', bp, 'local/' + task, '^' + BASE);
  fs.writeFileSync(path.join(outbox, 'r.request.json'), JSON.stringify({ version: 1, task, fencing: fs.readFileSync(path.join(kit, 'tasks', task + '.fencing'), 'utf8').trim(), base: BASE, head, bundle: 'r.bundle', bundleSha256: crypto.createHash('sha256').update(fs.readFileSync(bp)).digest('hex'), bundleBytes: fs.statSync(bp).size }));
  const rs = B.runOnce(cfg()); assert.equal(ref('refs/heads/local/' + task), head);
  const rc = fs.readdirSync(path.join(state, 'receipts')).filter(f => f.startsWith('r.request') || f.startsWith('r.')).map(f => JSON.parse(fs.readFileSync(path.join(state, 'receipts', f), 'utf8'))).find(x => x.task === task);
  assert.equal(rc.briefSha256, 'b'.repeat(64)); assert.ok(rs.length >= 1);
  assert.ok(B.readAudit(cfg()).some(e => e.event === 'validated' && e.task === task && e.detail.briefSha256 === 'b'.repeat(64)));
});
test('L6: credential.namespace is set only with a credential helper; the quarantine keeps at most 200 copies (oldest removed first)', () => {
  const c = cfg({ credentialHelper: '!true' }); B.ensureRepo(c); assert.equal(g(c.repo, 'config', '--get', 'credential.namespace'), 'hasm-broker');
  const q = path.join(state, 'quarantine'); fs.mkdirSync(q, { recursive: true });
  for (const n of fs.readdirSync(q)) fs.rmSync(path.join(q, n), { recursive: true, force: true });
  const now = Date.now() / 1000; for (let i = 0; i < 230; i++) { const d = path.join(q, 'q' + String(i).padStart(3, '0')); fs.mkdirSync(d); fs.utimesSync(d, now - 1000 + i, now - 1000 + i); }
  B.pruneQuarantine(cfg()); const left = fs.readdirSync(q).sort(); assert.equal(left.length, 200); assert.equal(left[0], 'q030'); assert.equal(left[199], 'q229');
});

test('credentialHelper: configured only in the broker repository (reset first), secret-looking values refused', () => {
  const c = cfg({ credentialHelper: '!node "C:\\x\\broker-app-credential.js" --config C:\\HASM\\broker\\app.json' });
  B.ensureRepo(c);
  const vals = execFileSync('git', ['-C', c.repo, 'config', '--get-all', 'credential.helper'], { env, encoding: 'utf8' }).split('\n'); assert.equal(vals[0], ''); assert.match(vals[1], /broker-app-credential\.js/);
  assert.equal(g(c.repo, 'config', 'credential.useHttpPath'), 'false');
  assert.throws(() => cfg({ credentialHelper: 'store --file=x ghp_' + 'a'.repeat(30) }), /without an embedded secret/);
  assert.throws(() => cfg({ credentialHelper: 'x\ny' }), /without an embedded secret/);
  cfg();
});

test('App token helper: RS256 JWT verifies, narrow token request, git credential protocol only for https github.com, no secret in errors', async () => {
  const { publicKey, privateKey } = crypto.generateKeyPairSync('rsa', { modulusLength: 2048 });
  const pem = privateKey.export({ type: 'pkcs8', format: 'pem' }); const pf = path.join(root, 'app.pem'); fs.writeFileSync(pf, pem);
  const jwt = A.makeJwt(123, pem, 1_800_000_000_000); const [h, b, sg] = jwt.split('.');
  assert.ok(crypto.createVerify('RSA-SHA256').update(h + '.' + b).verify(publicKey, Buffer.from(sg.replace(/-/g, '+').replace(/_/g, '/'), 'base64')));
  const body = JSON.parse(Buffer.from(b, 'base64').toString()); assert.equal(body.iss, '123'); assert.ok(body.exp - body.iat <= 600);
  let seen; const transport = async (url, headers, req) => { seen = { url, headers, req }; return { status: 201, text: JSON.stringify({ token: 'ghs_' + 'T'.repeat(36) }) }; };
  const cfgA = { appId: 123, installationId: 456, privateKeyPath: pf, repository: 'hasm' };
  const out = await A.helper('get', 'protocol=https\nhost=github.com\n\n', cfgA, transport);
  assert.equal(out, 'username=x-access-token\npassword=ghs_' + 'T'.repeat(36) + '\n');
  assert.equal(seen.url, 'https://api.github.com/app/installations/456/access_tokens'); assert.deepEqual(seen.req, { repositories: ['hasm'], permissions: { contents: 'write' } });
  assert.equal(await A.helper('get', 'protocol=https\nhost=evil.example\n\n', cfgA, transport), ''); assert.equal(await A.helper('get', 'protocol=http\nhost=github.com\n', cfgA, transport), '');
  assert.equal(await A.helper('store', 'protocol=https\nhost=github.com\n', cfgA, transport), '');
  await assert.rejects(A.helper('get', 'protocol=https\nhost=github.com\n', cfgA, async () => ({ status: 401, text: 'Bad credentials' })), /HTTP 401/);
});

test('L2/L3: pushEnabled without a broker credential helper is refused; oversized request files are not picked up', () => {
  assert.throws(() => cfg({ credentialHelper: undefined }), /credentialHelper/);
  const big = path.join(outbox, 'big.request.json'); fs.writeFileSync(big, ' '.repeat(70 * 1024));
  assert.ok(!B.pending(cfg()).some(p => p.name === 'big')); fs.rmSync(big);
});
