#!/usr/bin/env node
// Recomputes every SHA-256 and byte count listed in the ```hashes block of
// docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15.md and compares.
// Read-only. Location is a repo path (working tree) or <40-hex commit>:<path> (git show).
'use strict';
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFileSync } = require('child_process');

const root = path.resolve(__dirname, '..', '..');
const doc = process.argv[2] || path.join(root, 'docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15.md');
const text = fs.readFileSync(doc, 'utf8');
const m = /```hashes\n([\s\S]*?)\n```/.exec(text);
if (!m) { console.error('no hashes block'); process.exit(2); }
let bad = 0, n = 0;
for (const line of m[1].split('\n').filter(l => l.trim())) {
  const [hash, bytes, loc] = line.trim().split(/\s+/);
  let buf;
  try {
    if (/^[0-9a-f]{40}:/.test(loc)) buf = execFileSync('git', ['-C', root, 'show', loc], { maxBuffer: 1 << 28 });
    else buf = fs.readFileSync(path.join(root, loc));
  } catch (e) { console.log(`MISSING  ${loc}`); bad++; continue; }
  const h = crypto.createHash('sha256').update(buf).digest('hex');
  const ok = h === hash && String(buf.length) === bytes;
  n++;
  if (!ok) { bad++; console.log(`MISMATCH ${loc}: expected ${hash} ${bytes}, got ${h} ${buf.length}`); }
}
console.log(bad === 0 ? `OK: ${n} entries match` : `FAILED: ${bad} of ${n + 0} problem(s)`);
process.exit(bad === 0 ? 0 : 1);
