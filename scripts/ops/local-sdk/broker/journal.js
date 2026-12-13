'use strict';
// Append-only, fsync'd, hash-chained lease journal (JSON lines). It is NON-authoritative observability: after a crash the OS mutex is the truth;
// the journal is only read to find leases that were never closed (orphans) and the resources recorded for them.
// Chain rules: every entry carries prev = sha256 of the previous line. A torn (unparsable) line is never chained onto: the next entry starts a NEW SEGMENT with
// prev = "torn:" + sha256(torn line), which read() accepts. Any other mismatch is a BREAK: only the first break is reported in `corrupt`, and every entry from the
// break onwards is `untrusted`; recovery acts on `entries` (trusted, before the first break) only (review L1: a forged line must never drive a cleanup).
const fs = require('fs');
const { appendLineSync, sha256 } = require('./util');

const ZERO = '0'.repeat(64);
class Journal {
  constructor(file) { this.file = file; }
  read() {
    if (!fs.existsSync(this.file)) return { entries: [], untrusted: [], corrupt: [], torn_tail: false, last_hash: ZERO, seq: 0 };
    const lines = fs.readFileSync(this.file, 'utf8').split('\n');
    const idx = []; lines.forEach((l, i) => { if (l) idx.push(i); });
    const entries = []; const untrusted = []; const corrupt = []; let prev = ZERO; let torn = false; let broken = false; let seq = 0;
    for (let n = 0; n < idx.length; n++) {
      const l = lines[idx[n]]; let o = null;
      try { o = JSON.parse(l); } catch (e) { o = null; }
      if (o === null || typeof o !== 'object' || Array.isArray(o)) {
        const isLast = n === idx.length - 1;
        if (isLast) { torn = true; prev = `torn:${sha256(l)}`; continue; }
        const nextPrev = (() => { try { return JSON.parse(lines[idx[n + 1]]).prev; } catch (e) { return null; } })();
        if (nextPrev === `torn:${sha256(l)}`) { prev = nextPrev; continue; }       // a recognised torn line followed by a new segment
        if (!broken) { broken = true; corrupt.push(idx[n] + 1); }
        continue;
      }
      if (!broken && o.prev !== prev) { broken = true; corrupt.push(idx[n] + 1); }
      if (broken) untrusted.push(o); else { entries.push(o); if (Number.isInteger(o.seq)) seq = Math.max(seq, o.seq); }
      prev = sha256(l);
    }
    return { entries, untrusted, corrupt, torn_tail: torn, last_hash: prev, seq };
  }
  append(entry) {
    const r = this.read();
    const e = { seq: r.seq + 1, ts: new Date().toISOString(), ...entry, prev: r.last_hash };
    if (fs.existsSync(this.file) && fs.statSync(this.file).size > 0 && !fs.readFileSync(this.file, 'utf8').endsWith('\n')) appendLineSync(this.file, '');   // terminate a torn fragment
    appendLineSync(this.file, JSON.stringify(e));
    return e;
  }
  // Leases with a lease_start and no lease_end, from TRUSTED entries only.
  openLeases() {
    const { entries } = this.read();
    const open = new Map();
    for (const e of entries) {
      if (e.event === 'lease_start') open.set(e.job_id, e);
      else if (e.event === 'lease_end') open.delete(e.job_id);
    }
    return [...open.values()];
  }
}
module.exports = { Journal };
