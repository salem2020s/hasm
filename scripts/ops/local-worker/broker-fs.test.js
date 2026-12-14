'use strict';
// broker-fs.js (bounded retry of transient Windows replace/delete failures): deterministic fault injection through the injectable fs layer and sleep (no timing, no real Windows).
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs'), os = require('os'), path = require('path');
const bfs = require('./broker-fs.js');
const R = require('./broker-reserve.js');

// fake fs: rules = [{ op, re (matches the path argument), fail: number of failures, code }]; every call is logged
function faultFs(rules, log) {
  const mk = (op) => function (...a) {
    log.push(op + ' ' + a.slice(0, 2).map(String).join(' -> '));
    for (const r of rules) if (r.op === op && r.re.test(String(a[op === 'renameSync' ? 1 : 0])) && (r.fail === Infinity || r.fail-- > 0)) { const e = new Error(r.code + ': simulated ' + op); e.code = r.code; throw e; }
    return fs[op](...a);
  };
  return Object.assign({}, fs, { renameSync: mk('renameSync'), unlinkSync: mk('unlinkSync'), rmSync: mk('rmSync'), writeFileSync: mk('writeFileSync') });
}
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'bfs-'));

test('retry: transient code N times then success, exponential capped backoff, bounded attempts', () => {
  const sl = []; const log = []; const d = tmp(); fs.writeFileSync(path.join(d, 'a'), 'new'); fs.writeFileSync(path.join(d, 'b'), 'old');
  const restore = bfs.inject(faultFs([{ op: 'renameSync', re: /b$/, fail: 3, code: 'EPERM' }], log), ms => sl.push(ms));
  try { bfs.renameWithRetry(path.join(d, 'a'), path.join(d, 'b')); } finally { restore(); }
  assert.equal(fs.readFileSync(path.join(d, 'b'), 'utf8'), 'new'); assert.deepEqual(sl, [20, 40, 80]); assert.equal(log.length, 4);
  assert.ok(!log.some(l => /^unlinkSync|^rmSync/.test(l)), 'the destination is never deleted as a workaround');
  const sl2 = []; fs.writeFileSync(path.join(d, 'c'), 'x'); const r2 = bfs.inject(faultFs([{ op: 'renameSync', re: /b$/, fail: Infinity, code: 'EBUSY' }], []), ms => sl2.push(ms));
  try { assert.throws(() => bfs.renameWithRetry(path.join(d, 'c'), path.join(d, 'b')), (e) => e.code === 'EBUSY' && /simulated renameSync/.test(e.message)); } finally { r2(); }   // the ORIGINAL error
  assert.equal(sl2.length, bfs.ATTEMPTS - 1); assert.deepEqual(sl2, [20, 40, 80, 160, 320, 400, 400]); assert.equal(fs.readFileSync(path.join(d, 'b'), 'utf8'), 'new', 'destination intact byte for byte');
  const log3 = []; const r3 = bfs.inject(faultFs([{ op: 'renameSync', re: /nope$/, fail: Infinity, code: 'ENOENT' }], log3), () => assert.fail('no sleep for a non-transient error'));
  try { assert.throws(() => bfs.renameWithRetry(path.join(d, 'c'), path.join(d, 'nope')), { code: 'ENOENT' }); } finally { r3(); }
  assert.equal(log3.length, 1); fs.rmSync(d, { recursive: true, force: true });
});
test('retry sites: unlink, rm, overwrite write all retry the transient codes only', () => {
  const d = tmp(); const f = path.join(d, 'f'); fs.writeFileSync(f, '1');
  for (const code of ['EPERM', 'EACCES', 'EBUSY', 'ENOTEMPTY']) {
    const r = bfs.inject(faultFs([{ op: 'writeFileSync', re: /f$/, fail: 2, code }, { op: 'unlinkSync', re: /f$/, fail: 2, code }, { op: 'rmSync', re: /g$/, fail: 2, code }], []), () => {});
    try { bfs.writeFileWithRetry(f, code); assert.equal(fs.readFileSync(f, 'utf8'), code); bfs.unlinkWithRetry(f); assert.ok(!fs.existsSync(f)); fs.mkdirSync(path.join(d, 'g')); bfs.rmWithRetry(path.join(d, 'g'), { recursive: true, force: true }); assert.ok(!fs.existsSync(path.join(d, 'g'))); fs.writeFileSync(f, '1'); } finally { r(); }
  }
  fs.rmSync(d, { recursive: true, force: true });
});
test('reservation sites (broker-reserve.js): revoke retries a transient rm failure', () => {
  const d = tmp(); fs.writeFileSync(path.join(d, 'T9.json'), '{}');
  const r = bfs.inject(faultFs([{ op: 'rmSync', re: /T9\.json$/, fail: 2, code: 'EBUSY' }], []), () => {});
  try { R.revoke({ task: 'T9', out: d }); } finally { r(); }
  assert.ok(!fs.existsSync(path.join(d, 'T9.json'))); fs.rmSync(d, { recursive: true, force: true });
});
test('every operational fs.renameSync/unlinkSync/rmSync/overwrite in broker-run.js and broker-reserve.js goes through broker-fs (static)', () => {
  for (const f of ['broker-run.js', 'broker-reserve.js']) {
    const t = fs.readFileSync(path.join(__dirname, f), 'utf8');
    assert.ok(!/[^a-zA-Z.]fs\.(renameSync|unlinkSync|rmSync)\(/.test(t), f + ': direct rename/unlink/rm');
    for (const m of t.matchAll(/[^a-zA-Z.]fs\.writeFileSync\(([^;]*)/g)) assert.ok(/flag|alternates/.test(m[0]) || /alternates/.test(m[1]), f + ': direct overwrite ' + m[0].slice(0, 60));
  }
});
