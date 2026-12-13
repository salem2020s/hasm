'use strict';
// LS-001: the first bounded task. The template carries @PLACEHOLDERS@ for base_sha, times and the issuer session; filled with a fake SHA it must validate with the verifier CLI.
require('./tmpguard');
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const R = path.resolve(__dirname, '..', '..', '..', '..');
const EX = path.join(R, 'docs/local-sdk/examples');
const VERIFY = path.join(R, 'scripts/ops/local-sdk-verify.js');
const fill = (text, o = {}) => text.replace('@ISSUED_AT_COMPACT@', o.compact || '20261212T100000Z').replace('@4HEX@', 'ab12').replace('@CLOUD_SESSION@', 'session_X').replace('@BASE_SHA_40_HEX@', o.sha || 'a1'.repeat(20))
  .replace('@ISSUED_AT@', o.issued || '2026-12-12T10:00:00Z').replace('@CLAIM_DEADLINE@', '2026-12-12T10:30:00Z').replace('@EXPIRES_AT@', '2026-12-12T18:00:00Z');
const validate = (text, now = '2026-12-12T10:05:00Z') => { const f = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'lsex-')), 'r.json'); fs.writeFileSync(f, text); const r = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', f, '--now', now, '--authoring'], { encoding: 'utf8' }); return { code: r.status, out: JSON.parse(r.stdout.trim().split('\n').pop()) }; };
const tpl = fs.readFileSync(path.join(EX, 'LS-001.reservation.json'), 'utf8');
test('LS-001 template: clearly marked placeholders; unfilled it is refused, filled with a fake SHA it validates with the verifier', () => {
  for (const p of ['@BASE_SHA_40_HEX@', '@ISSUED_AT@', '@CLAIM_DEADLINE@', '@EXPIRES_AT@']) assert.ok(tpl.includes(p), p);
  assert.notEqual(validate(tpl).code, 0, 'an unfilled template never validates');
  const v = validate(fill(tpl)); assert.equal(v.code, 0, JSON.stringify(v.out)); assert.equal(v.out.verdict, 'OK');
});
test('LS-001 content: read-only on product code (only docs/evidence/ls-001/**), 2 pg workers, sharded, worker slot 1, no deletions, protected paths stay forbidden', () => {
  const r = JSON.parse(fill(tpl)); assert.deepEqual(r.allowed_files, ['docs/evidence/ls-001/**']); assert.equal(r.resources.pg_workers, 2); assert.equal(r.task_id, 'LS-001'); assert.equal(r.worker_id, 'local-sdk-1'); assert.ok(r.expected_tests.length >= 2); assert.equal(r.status, 'RESERVED'); assert.ok(!('allow_deletions' in r) || r.allow_deletions === false);
  const L = require('../lib.js'); const bad = L.checkDiff(r, { entries: [{ status: 'M', mode_old: '100644', mode_new: '100644', path: 'src/backend/Hasm.slnx' }], base_sha: r.base_sha, base_is_ancestor: true, head_sha: 'b'.repeat(40) }, r.branch); assert.ok(bad.some((x) => x.code === 'FILE_NOT_ALLOWED'));
  const ok = L.checkDiff(r, { entries: [{ status: 'A', mode_old: '000000', mode_new: '100644', path: 'docs/evidence/ls-001/RESULT.md' }], base_sha: r.base_sha, base_is_ancestor: true, head_sha: 'b'.repeat(40) }, r.branch); assert.deepEqual(ok, []);
});
test('LS-001 filled example: valid inside its window, refused after expiry, an all-zero or short SHA is refused', () => {
  const f = fs.readFileSync(path.join(EX, 'LS-001.reservation.filled-example.json'), 'utf8'); assert.equal(validate(f).code, 0); assert.notEqual(validate(f, '2026-12-12T19:00:00Z').code, 0);
  assert.notEqual(validate(fill(tpl, { sha: '0'.repeat(40) })).code, 0); assert.notEqual(validate(fill(tpl, { sha: 'abc' })).code, 0);
});

// ------------------------------------------------------------- F-05 / F-09: coordination facts generator and the example
const MAKE = path.join(R, 'docs/local-sdk/make-facts.js'); const FILLED = path.join(EX, 'LS-001.reservation.filled-example.json');
const mk = (...a) => spawnSync(process.execPath, [MAKE, ...a], { encoding: 'utf8' });
const base = ['--reservation', FILLED, '--cloud-login', 'cloud-lead-login', '--commit-sha', '1'.repeat(40), '--lock-owner', 'session_EXAMPLE', '--lock-seq', '1'];
test('F-05: make-facts.js output equals the committed example and is accepted by the verifier (validate, with --now for the dated example: F-09)', () => {
  const r = mk(...base); assert.equal(r.status, 0, r.stderr); assert.deepEqual(JSON.parse(r.stdout), JSON.parse(fs.readFileSync(path.join(EX, 'LS-001.facts.example.json'), 'utf8')));
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lsmf-')); const ff = path.join(d, 'f.json'); fs.writeFileSync(ff, r.stdout);
  const v = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', FILLED, '--facts', ff, '--now', '2026-12-12T10:05:00Z'], { encoding: 'utf8' }); assert.equal(v.status, 0, v.stdout); assert.equal(JSON.parse(v.stdout).facts.attested, true);
  const late = spawnSync(process.execPath, [VERIFY, 'validate', '--reservation', FILLED, '--facts', ff], { encoding: 'utf8' }); assert.equal(late.status, 11, 'without --now the dated example is EXPIRED (documented)');
});
test('F-05: make-facts.js is local-only and fail-closed: required arguments, no overwrite, server_enforced needs explicit confirmation, unknown flags refused', () => {
  assert.equal(mk(...base.slice(0, -2)).status, 2);                              // --lock-seq missing
  assert.equal(mk(...base, '--bogus').status, 2); assert.equal(mk('--help').status, 2);
  assert.equal(mk(...base.map((x) => (x === '1'.repeat(40) ? 'abc' : x))).status, 2);
  assert.equal(mk(...base, '--enforcement', 'server_enforced').status, 2);      // no --worker-login / --ruleset-verified
  const ok = mk(...base, '--enforcement', 'server_enforced', '--worker-login', 'hasm-local-worker', '--ruleset-verified'); assert.equal(ok.status, 0, ok.stderr); assert.equal(JSON.parse(ok.stdout).enforcement.mode, 'server_enforced');
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'lsmf-')); const o = path.join(d, 'x.json'); assert.equal(mk(...base, '--out', o).status, 0); assert.equal(mk(...base, '--out', o).status, 2, 'never overwrites');
  const src = fs.readFileSync(MAKE, 'utf8'); assert.ok(!/child_process|https?:|fetch\(|require\('net'\)|git /.test(src.replace(/\/\/.*$/gm, '')), 'no process, network or git access');
});

// ------------------------------------------------------------- LS-000: first non-PostgreSQL task (tests-only)
const tpl0 = fs.readFileSync(path.join(EX, 'LS-000.reservation.json'), 'utf8');
test('LS-000 template: placeholders, refused unfilled, valid when filled; no PostgreSQL, no heavy build, only the new test file and its evidence', () => {
  for (const p of ['@BASE_SHA_40_HEX@', '@ISSUED_AT@', '@CLAIM_DEADLINE@', '@EXPIRES_AT@']) assert.ok(tpl0.includes(p), p);
  assert.notEqual(validate(tpl0).code, 0);
  const v = validate(fill(tpl0)); assert.equal(v.code, 0, JSON.stringify(v.out));
  const r = JSON.parse(fill(tpl0)); assert.equal(r.task_id, 'LS-000'); assert.equal(r.resources.pg_workers, 0); assert.equal(r.resources.heavy_build_slot, false);
  assert.deepEqual(r.allowed_files, ['tests/ops/classify-changes.test.js', 'docs/evidence/ls-000/**']); assert.ok(!('allow_deletions' in r) || r.allow_deletions === false);
  const L = require('../lib.js'); const d = (entries) => L.checkDiff(r, { entries, base_sha: r.base_sha, base_is_ancestor: true, head_sha: 'b'.repeat(40) }, r.branch);
  assert.deepEqual(d([{ status: 'A', mode_old: '000000', mode_new: '100644', path: 'tests/ops/classify-changes.test.js' }]), []);
  for (const p of ['scripts/ops/classify-changes.sh', 'tests/ops/other.test.js', 'CLAUDE.md', '.github/workflows/backend.yml', 'tools/verify/check-docs.js', 'docs/SESSION-ROTATION.md', 'src/backend/Hasm.slnx']) assert.ok(d([{ status: 'M', mode_old: '100644', mode_new: '100644', path: p }]).some((x) => x.code === 'FILE_NOT_ALLOWED' || x.code === 'FILE_FORBIDDEN'), p);
});
test('LS-000 filled example: valid inside its window, refused after expiry', () => {
  const f = fs.readFileSync(path.join(EX, 'LS-000.reservation.filled-example.json'), 'utf8'); assert.equal(validate(f).code, 0); assert.notEqual(validate(f, '2026-12-12T19:00:00Z').code, 0);
});
