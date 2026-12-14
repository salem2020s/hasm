'use strict';
// Bounded retry for TRANSIENT Windows file-replacement failures (EPERM/EACCES/EBUSY/ENOTEMPTY: the destination is briefly held open by Defender, the indexer or
// another handle). Used by the broker for atomic replacement and for overwrite/delete operations that are safe to repeat.
// Guarantees (never weakened): the operation itself is unchanged (rename stays an atomic rename; the destination is NEVER deleted, copied over or truncated as a
// workaround); after the bound the ORIGINAL error is thrown (fail closed); only the listed transient codes are retried, every other error (ENOENT, EEXIST, ...) at once.
// Not used for exclusive creates (wx) or appends: a repeated append could duplicate data.
const realFs = require('fs');
const TRANSIENT = new Set(['EPERM', 'EACCES', 'EBUSY', 'ENOTEMPTY']);
const ATTEMPTS = 8, BASE_MS = 20, CAP_MS = 400;               // sleeps 20,40,80,160,320,400,400 = 1.42 s in total before the last attempt's error is thrown
const sleepSync = ms => { Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms); };
let cur = { fs: realFs, sleep: sleepSync };
// test hook: inject a fs-like object (renameSync, unlinkSync, rmSync, writeFileSync) and a sleep function; returns the restore function
function inject(fsLike, sleep) { const old = cur; cur = { fs: fsLike || realFs, sleep: sleep || (() => {}) }; return () => { cur = old; }; }
function attempt(fn) {
  for (let i = 1; ; i++) {
    try { return fn(cur.fs); } catch (e) {
      if (!e || !TRANSIENT.has(e.code) || i >= ATTEMPTS) throw e;            // original error, not wrapped
      cur.sleep(Math.min(CAP_MS, BASE_MS * 2 ** (i - 1)));
    }
  }
}
const renameWithRetry = (from, to) => attempt(f => f.renameSync(from, to));
const unlinkWithRetry = p => attempt(f => f.unlinkSync(p));
const rmWithRetry = (p, o) => attempt(f => f.rmSync(p, o));
const writeFileWithRetry = (p, data, o) => attempt(f => f.writeFileSync(p, data, o));   // overwrite only (flag 'w'): repeating it is idempotent
module.exports = { renameWithRetry, unlinkWithRetry, rmWithRetry, writeFileWithRetry, inject, TRANSIENT, ATTEMPTS };
