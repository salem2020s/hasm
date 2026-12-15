#!/usr/bin/env node
// Recomputes every SHA-256 and byte count listed in the machine-checkable blocks of an owner
// authorization package and compares. Default document: revision 2
// (docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r2.md), blocks ```hashes (valid
// entries) and ```void-hashes (superseded bytes kept verifiable so nobody authorizes them by
// mistake). The first-revision document is still accepted: node verify-owner-auth-hashes.js <path>.
// Read-only. Location is a repo path (working tree) or <40-hex commit>:<path> (git show).
'use strict';
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFileSync } = require('child_process');

const root = path.resolve(__dirname, '..', '..');
const doc = process.argv[2] || path.join(root, 'docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r2.md');
const text = fs.readFileSync(doc, 'utf8');

function block(name) {
  const m = new RegExp('```' + name + '\\n([\\s\\S]*?)\\n```').exec(text);
  return m ? m[1].split('\n').filter(l => l.trim()) : null;
}

const valid = block('hashes');
if (!valid) { console.error('no hashes block'); process.exit(2); }
const voided = block('void-hashes') || [];

let bad = 0, n = 0, nv = 0;
const seen = new Set();
function check(line, label) {
  const [hash, bytes, loc] = line.trim().split(/\s+/);
  if (!/^[0-9a-f]{64}$/.test(hash || '') || !/^\d+$/.test(bytes || '') || !loc) {
    console.log(`MALFORMED ${label}: ${line}`); bad++; return false;
  }
  if (seen.has(label + loc)) { console.log(`DUPLICATE ${label} ${loc}`); bad++; return false; }
  seen.add(label + loc);
  let buf;
  try {
    if (/^[0-9a-f]{40}:/.test(loc)) buf = execFileSync('git', ['-C', root, 'show', loc], { maxBuffer: 1 << 28, stdio: ['ignore', 'pipe', 'ignore'] });
    else buf = fs.readFileSync(path.join(root, loc));
  } catch (e) { console.log(`MISSING  ${loc}`); bad++; return false; }
  const h = crypto.createHash('sha256').update(buf).digest('hex');
  if (h !== hash || String(buf.length) !== bytes) {
    console.log(`MISMATCH ${loc}: expected ${hash} ${bytes}, got ${h} ${buf.length}`); bad++; return false;
  }
  return true;
}
for (const l of valid) if (check(l, 'valid')) n++;
for (const l of voided) if (check(l, 'void')) nv++;

// A hash must never be both valid and void.
const vs = new Set(valid.map(l => l.trim().split(/\s+/)[0]));
for (const l of voided) {
  const h = l.trim().split(/\s+/)[0];
  if (vs.has(h)) { console.log(`CONFLICT hash is both valid and void: ${h}`); bad++; }
}
console.log(bad === 0
  ? `OK: ${n} valid entries and ${nv} void entries match (${n + nv} total)`
  : `FAILED: ${bad} problem(s) (${n} valid and ${nv} void entries matched)`);
process.exit(bad === 0 ? 0 : 1);
