'use strict';
// Append-only, fsync'd, hash-chained lease journal (JSON lines). It is NON-authoritative observability: after a crash the OS mutex is the truth;
// the journal is only read to find leases that were never closed (orphans) and the resources recorded for them.
const fs = require('fs');
const { appendLineSync, sha256 } = require('./util');

class Journal {
  constructor(file) { this.file = file; }
  read() {
    if (!fs.existsSync(this.file)) return { entries: [], corrupt: [], torn_tail: false };
    const lines = fs.readFileSync(this.file, 'utf8').split('\n');
    const entries = []; const corrupt = []; let prev = '0'.repeat(64); let torn = false;
    lines.forEach((l, i) => {
      if (!l) return;
      let o;
      try { o = JSON.parse(l); } catch (e) { if (i === lines.length - 1 || (i === lines.length - 2 && lines[lines.length - 1] === '')) torn = true; else corrupt.push(i + 1); return; }
      if (o.prev !== prev) corrupt.push(i + 1);
      prev = sha256(l);
      entries.push(o);
    });
    return { entries, corrupt, torn_tail: torn };
  }
  append(entry) {
    const { entries } = this.read();
    const last = fs.existsSync(this.file) ? fs.readFileSync(this.file, 'utf8').split('\n').filter(Boolean).pop() : null;
    // A torn last line must not be chained onto: start a new line (the torn fragment stays visible, flagged by read()).
    const prev = last && (() => { try { JSON.parse(last); return true; } catch (e) { return false; } })() ? sha256(last) : (last ? sha256(last) : '0'.repeat(64));
    const e = { seq: (entries.length ? entries[entries.length - 1].seq : 0) + 1, ts: new Date().toISOString(), ...entry, prev };
    const line = JSON.stringify(e);
    if (last && !fs.readFileSync(this.file, 'utf8').endsWith('\n')) appendLineSync(this.file, '');
    appendLineSync(this.file, line);
    return e;
  }
  // Leases with a lease_start and no lease_end.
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
