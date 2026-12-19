'use strict';
// Self-test of scripts/ops/sql-quote-scan.js (D-669). No database, no network.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path');
const { scanText } = require('../sql-quote-scan.js');
const CLI = path.resolve(__dirname, '..', 'sql-quote-scan.js');

// The exact defective line of migration 0078 (r6): unescaped apostrophe in the RAISE EXCEPTION literal.
const BAD = "            RAISE EXCEPTION 'a resolution selects an ACTIVE reservation of its own position at its current revision, in the transaction that wrote its request (resolution_stale; the requested set is frozen at the request's commit)'; END IF;";
const FIXED = BAD.replace("the request's commit", 'the commit of its request');

test('the r6 0078 line is flagged', () => {
  const f = scanText(BAD, 'x.sql');
  assert.equal(f.length >= 1, true);
  assert.equal(f[0].kind, 'quote-then-identifier');
});
test('the r7 wording and an escaped apostrophe are clean', () => {
  assert.deepEqual(scanText(FIXED, 'x.sql'), []);
  assert.deepEqual(scanText("RAISE EXCEPTION 'the request''s commit';", 'x.sql'), []);
});
test('apostrophes in comments are ignored; unterminated RAISE string is flagged', () => {
  assert.deepEqual(scanText("-- the request's commit\nSELECT 1;", 'x.sql'), []);
  assert.equal(scanText("RAISE EXCEPTION 'abc;", 'x.sql')[0].kind, 'unterminated-raise-string');
});
test('CLI exits 1 on findings and 0 when clean', () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'sqs-'));
  try {
    fs.writeFileSync(path.join(d, 'bad.sql.candidate'), BAD + '\n');
    assert.equal(spawnSync(process.execPath, [CLI, d]).status, 1);
    fs.writeFileSync(path.join(d, 'bad.sql.candidate'), FIXED + '\n');
    assert.equal(spawnSync(process.execPath, [CLI, d]).status, 0);
  } finally { fs.rmSync(d, { recursive: true, force: true }); }
});
