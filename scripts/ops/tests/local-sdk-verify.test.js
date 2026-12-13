'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');
const { run, collectGit } = require('../local-sdk-verify.js');
const L = require('../local-sdk/lib.js');

const CLI = path.join(__dirname, '..', 'local-sdk-verify.js');
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'lsv-'));
test.after(() => fs.rmSync(TMP, { recursive: true, force: true }));
let n = 0;
const wf = (text) => { const f = path.join(TMP, `f${n++}.json`); fs.writeFileSync(f, typeof text === 'string' ? text : JSON.stringify(text)); return f; };

const NOW = '2026-12-12T11:00:00Z';
const BASE = 'a'.repeat(40); const HEAD = 'b'.repeat(40);
const RID = 'RSV-20261212T100000Z-ab12';
const baseRsv = () => ({
  schema: 'hasm-local-sdk-reservation/1', reservation_id: RID, task_id: 'LS-001', issued_by: 'cloud-lead:session_X', lock_seq: 17,
  worker_id: 'local-sdk-1', fencing_token: 2, base_sha: BASE, branch: 'local/LS-001-pg-validation', worktree: '/work/ls-001',
  allowed_files: ['docs/evidence/ls-001/**'], forbidden: ['docs/evidence/ls-001/secret/**'], expected_tests: ['pg-all'],
  resources: { cpu_share: 2, ram_gib: 6, disk_gib: 10, pg_workers: 2, heavy_build_slot: false },
  issued_at: '2026-12-12T10:00:00Z', claim_deadline: '2026-12-12T10:30:00Z', expires_at: '2026-12-12T18:00:00Z',
  checkpoint_interval_min: 30, stale_after_min: 60, acceptance: ['registry equality'], status: 'IN_PROGRESS',
});
const ent = (p, o = {}) => ({ status: 'M', mode_old: '100644', mode_new: '100644', path: p, ...o });
const baseFacts = (rsv, over = {}) => ({
  expected_cloud_login: 'cloud-bot', branch: rsv.branch,
  issuer_attestation: { author_login: 'cloud-bot', commit_sha: 'c'.repeat(40), branch: 'local-sdk-coordination', file_sha256: L.sha256(Buffer.from(JSON.stringify(rsv), 'utf8')), signature_verified: true },
  enforcement: { mode: 'server_enforced', worker_login: 'hasm-local-worker', ruleset_branch_prefix: 'local/', worker_can_push_protected: false, workflow_scope: false, required_status: true },
  lock: { state: 'ACTIVE', owner: 'session_X', lock_seq: 17 },
  git: { base_sha: BASE, head_sha: HEAD, base_is_ancestor: true, entries: [ent('docs/evidence/ls-001/a.md')] },
  commits: [{ sha: 'd'.repeat(40), message: `evidence\n\nLocal-SDK-Fence: ${RID}:2\n` }],
  comments: [], existing_claims: [], active_reservations: [],
  ...over,
  ...(over.claim && over.claim_server_time === undefined ? { claim_server_time: over.claim.claimed_at } : {}),
});
// V: run a command in-process. rsv may be overridden; facts built from the final rsv unless given.
function V(command, { rsv, facts, args = [], now = NOW, raw, noToken } = {}) {
  const r = rsv || baseRsv();
  const text = raw !== undefined ? raw : JSON.stringify(r);
  const f = facts === undefined ? baseFacts(r) : facts;
  const argv = [command, '--reservation', wf(text), '--now', now, ...args];
  if (['check-fence', 'verify-push'].includes(command) && !noToken && !args.includes('--current-token')) argv.push('--current-token', String(r.fencing_token));
  if (f !== null) argv.push('--facts', wf(f));
  const res = run(argv);
  return { v: res.verdict, exit: res.exit, codes: res.verdict.reasons.map((x) => x.code) };
}
const mk = (over) => ({ ...baseRsv(), ...over });
const diffWith = (rsv, entries, extra = {}) => V('check-diff', { rsv, facts: baseFacts(rsv, { git: { base_sha: rsv.base_sha, head_sha: HEAD, base_is_ancestor: true, entries, ...extra } }) });

// ------------------------------------------------------------------ validate
test('validate: good reservation OK', () => { const r = V('validate'); assert.equal(r.exit, 0); assert.equal(r.v.verdict, 'OK'); assert.equal(r.v.facts.attested, true); assert.equal(r.v.schema, 'hasm-local-sdk-verdict/1'); });
test('validate: schema file required fields are all enforced', () => {
  const schema = L.loadSchema();
  for (const k of schema.required) { const r = baseRsv(); delete r[k]; const x = V('validate', { rsv: r, facts: baseFacts(baseRsv()) }); assert.equal(x.exit, 10, `missing ${k}`); assert.ok(x.codes.includes('SCHEMA_INVALID')); }
});
test('validate: schema id const and property list match the contract', () => {
  const s = L.loadSchema(); assert.equal(s.$id, 'hasm-local-sdk-reservation/1'); assert.equal(s.properties.schema.const, 'hasm-local-sdk-reservation/1'); assert.equal(s.additionalProperties, false);
  assert.deepEqual(Object.keys(s.properties).filter((k) => !s.required.includes(k)), ['allow_deletions']);
});
test('validate: schema patterns are enforced (each rejects a bad value)', () => {
  const bad = { reservation_id: 'RSV-1', task_id: 'LS-1', issued_by: 'someone', worker_id: 'worker1', base_sha: 'A'.repeat(40), branch: 'feature/x', issued_at: '2026-12-12 10:00:00', status: 'DONE' };
  for (const [k, v] of Object.entries(bad)) assert.equal(V('validate', { rsv: mk({ [k]: v }), facts: baseFacts(baseRsv()) }).exit, 10, k);
});
test('validate: base_sha 39 and 41 hex rejected, uppercase rejected', () => { for (const s of ['a'.repeat(39), 'a'.repeat(41), 'A'.repeat(40), 'g'.repeat(40)]) assert.equal(V('validate', { rsv: mk({ base_sha: s }) }).exit, 10); });
test('validate: all-zero base sha rejected', () => assert.equal(V('validate', { rsv: mk({ base_sha: '0'.repeat(40) }) }).exit, 10));
test('validate: unknown property rejected', () => assert.equal(V('validate', { rsv: { ...baseRsv(), extra: 1 } }).exit, 10));
test('validate: wrong schema id rejected', () => assert.equal(V('validate', { rsv: mk({ schema: 'hasm-local-sdk-reservation/2' }) }).exit, 10));
test('validate: fencing token 0 and string rejected', () => { assert.equal(V('validate', { rsv: mk({ fencing_token: 0 }) }).exit, 10); assert.equal(V('validate', { rsv: mk({ fencing_token: '2' }) }).exit, 10); });
test('validate: impossible calendar date rejected', () => assert.equal(V('validate', { rsv: mk({ expires_at: '2026-02-30T10:00:00Z' }) }).exit, 10));
test('validate: claim_deadline before issued_at rejected', () => assert.equal(V('validate', { rsv: mk({ claim_deadline: '2026-12-12T09:00:00Z' }) }).exit, 10));
test('validate: expires before claim deadline rejected', () => assert.equal(V('validate', { rsv: mk({ expires_at: '2026-12-12T10:20:00Z' }) }).exit, 10));
test('validate: longer than 7 days rejected', () => assert.equal(V('validate', { rsv: mk({ expires_at: '2026-12-25T10:00:00Z' }) }).exit, 10));
test('validate: stale_after_min must exceed interval', () => assert.equal(V('validate', { rsv: mk({ stale_after_min: 30 }) }).exit, 10));
test('validate: reservation_id timestamp must match issued_at', () => assert.equal(V('validate', { rsv: mk({ reservation_id: 'RSV-20261201T100000Z-ab12' }) }).exit, 10));
test('validate: glob list safety (traversal, absolute, wildcard-only, backslash, class)', () => {
  for (const g of ['../x/**', '/etc/**', '**', '*', '*/x', 'a\\b', 'a/[b]', 'a//b', 'a/./b', 'a/***']) assert.equal(V('validate', { rsv: mk({ allowed_files: [g] }) }).exit, 10, g);
  assert.equal(V('validate', { rsv: mk({ forbidden: ['../x'] }) }).exit, 10);
});
test('validate: resources out of bounds (pg_workers 4, ram 17, pg without ram)', () => {
  const r = (o) => mk({ resources: { ...baseRsv().resources, ...o } });
  assert.equal(V('validate', { rsv: r({ pg_workers: 4 }) }).exit, 10); assert.equal(V('validate', { rsv: r({ ram_gib: 17 }) }).exit, 10); assert.equal(V('validate', { rsv: r({ ram_gib: 2, pg_workers: 1 }) }).exit, 10);
  assert.equal(V('validate', { rsv: r({ cpu_share: -1 }) }).exit, 10); assert.equal(V('validate', { rsv: r({ heavy_build_slot: 'yes' }) }).exit, 10);
});
test('validate: expired reservation -> 11', () => { const r = V('validate', { now: '2026-12-12T18:00:01Z' }); assert.equal(r.exit, 11); assert.ok(r.codes.includes('EXPIRED')); });
test('validate: expiry boundary: exactly expires_at is still valid, +1s expired', () => {
  assert.equal(V('validate', { now: '2026-12-12T18:00:00Z' }).exit, 0); assert.equal(V('validate', { now: '2026-12-12T18:00:01Z' }).exit, 11);
});
test('validate: --authoring skips attestation but marks attested:false', () => { const r = V('validate', { facts: null, args: ['--authoring'] }); assert.equal(r.exit, 0); assert.equal(r.v.facts.attested, false); });
test('validate: no facts at all fails closed (3), never OK', () => { const r = V('validate', { facts: null }); assert.equal(r.exit, 3); assert.ok(r.codes.includes('ATTESTATION_MISSING')); });

// ------------------------------------------------------------------ attestation / forgery
test('forgery: trailer-only authorization (no attestation block) rejected', () => {
  const r = baseRsv(); const f = baseFacts(r); delete f.issuer_attestation;
  const x = V('verify-push', { rsv: r, facts: f }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('ATTESTATION_MISSING')); assert.equal(x.v.verdict, 'REJECT');
});
test('forgery: attestation by a non-Cloud login rejected', () => { const r = baseRsv(); const f = baseFacts(r); f.issuer_attestation.author_login = 'local-worker'; assert.ok(V('validate', { rsv: r, facts: f }).codes.includes('ATTESTATION_INVALID')); });
test('forgery: attestation file hash mismatch (reservation edited after attestation)', () => { const r = baseRsv(); const f = baseFacts(r); r.allowed_files = ['docs/**']; const x = V('validate', { rsv: r, facts: f }); assert.ok(x.codes.includes('ATTESTATION_HASH_MISMATCH')); assert.equal(x.exit, 12); });
test('forgery: attestation on the wrong branch rejected', () => { const r = baseRsv(); const f = baseFacts(r); f.issuer_attestation.branch = 'main'; assert.equal(V('validate', { rsv: r, facts: f }).exit, 12); });
test('forgery: unsigned attestation rejected unless detection_only declared', () => {
  const r = baseRsv(); const f = baseFacts(r); f.issuer_attestation.signature_verified = false;
  assert.ok(V('validate', { rsv: r, facts: f }).codes.includes('ATTESTATION_UNSIGNED'));
  f.enforcement = { mode: 'detection_only' }; const ok = V('validate', { rsv: r, facts: f }); assert.equal(ok.exit, 0); assert.equal(ok.v.facts.enforcement_effective, 'B_detection_only');
});
test('forgery: missing expected Cloud login fails closed', () => { const r = baseRsv(); const f = baseFacts(r); delete f.expected_cloud_login; assert.equal(V('validate', { rsv: r, facts: f }).exit, 12); });
test('forgery: --cloud-login argument overrides facts (cannot be spoofed by facts file)', () => { const r = baseRsv(); assert.equal(V('validate', { rsv: r, facts: baseFacts(r), args: ['--cloud-login', 'someone-else'] }).exit, 12); });
test('enforcement: shared account declared as server_enforced rejected', () => { const r = baseRsv(); const f = baseFacts(r); f.enforcement.worker_login = 'cloud-bot'; const x = V('validate', { rsv: r, facts: f }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('ENFORCEMENT_INVALID')); });
test('enforcement: each required declaration is checked', () => {
  for (const [k, v] of [['ruleset_branch_prefix', 'feature/'], ['worker_can_push_protected', true], ['workflow_scope', true], ['required_status', false]]) { const r = baseRsv(); const f = baseFacts(r); f.enforcement[k] = v; assert.equal(V('validate', { rsv: r, facts: f }).exit, 12, k); }
});
test('enforcement: server_enforced is only "declared_unverified", never proven', () => assert.equal(V('validate').v.facts.enforcement_effective, 'A_declared_unverified'));
test('enforcement: missing enforcement block fails closed (3)', () => { const r = baseRsv(); const f = baseFacts(r); delete f.enforcement; assert.equal(V('validate', { rsv: r, facts: f }).exit, 3); });
test('enforcement: unknown mode rejected', () => { const r = baseRsv(); const f = baseFacts(r); f.enforcement = { mode: 'trust_me' }; assert.equal(V('validate', { rsv: r, facts: f }).exit, 12); });

// ------------------------------------------------------------------ claim
const claimDoc = (o = {}) => ({ reservation_id: RID, fencing_token: 2, base_sha: BASE, worker_id: 'local-sdk-1', claimed_at: '2026-12-12T10:10:00Z', ...o });
const CL = (o, rsvOver = { status: 'RESERVED' }, f = {}) => { const r = mk(rsvOver); return V('claim', { rsv: r, facts: baseFacts(r, { claim: claimDoc(o), ...f }) }); };
test('claim: valid claim OK', () => assert.equal(CL({}).exit, 0));
test('claim: boundary exactly at claim_deadline OK, +1s late (11)', () => { assert.equal(CL({ claimed_at: '2026-12-12T10:30:00Z' }).exit, 0); const x = CL({ claimed_at: '2026-12-12T10:30:01Z' }); assert.equal(x.exit, 11); assert.ok(x.codes.includes('CLAIM_LATE')); });
test('claim: wrong reservation id / base / worker each rejected (12)', () => {
  assert.equal(CL({ reservation_id: 'RSV-20261212T100000Z-ffff' }).exit, 12); assert.equal(CL({ base_sha: 'c'.repeat(40) }).exit, 12); assert.equal(CL({ worker_id: 'local-sdk-2' }).exit, 12);
});
test('claim: lower token is STALE_WORKER (14), higher is mismatch (12)', () => { assert.equal(CL({ fencing_token: 1 }).exit, 14); assert.equal(CL({ fencing_token: 3 }).exit, 12); assert.equal(CL({ fencing_token: '2' }).exit, 12); });
test('claim: double claim (status IN_PROGRESS) rejected', () => { const x = CL({}, { status: 'IN_PROGRESS' }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('DOUBLE_CLAIM')); });
test('claim: double claim (existing claim fact) rejected', () => { const x = CL({}, { status: 'RESERVED' }, { existing_claims: [{ reservation_id: RID }] }); assert.ok(x.codes.includes('DOUBLE_CLAIM')); });
test('claim: missing existing_claims fact fails closed', () => { const r = mk({ status: 'RESERVED' }); const f = baseFacts(r, { claim: claimDoc() }); delete f.existing_claims; assert.equal(V('claim', { rsv: r, facts: f }).exit, 3); });
test('claim: claimed_at 60s after issue within skew OK', () => {
  assert.equal(CL({ claimed_at: '2026-12-12T10:11:00Z' }).exit, 0);
});
test('claim: claimed_at skew boundary (now+120s ok, +121s rejected)', () => {
  const r = mk({ status: 'RESERVED' });
  const f1 = baseFacts(r, { claim: claimDoc({ claimed_at: '2026-12-12T10:12:00Z' }) });
  assert.equal(V('claim', { rsv: r, facts: f1, now: '2026-12-12T10:10:00Z' }).exit, 0);
  const f2 = baseFacts(r, { claim: claimDoc({ claimed_at: '2026-12-12T10:12:01Z' }) });
  assert.equal(V('claim', { rsv: r, facts: f2, now: '2026-12-12T10:10:00Z' }).exit, 11);
});
test('claim: missing claim fields fail closed', () => { const c = claimDoc(); delete c.base_sha; const r = mk({ status: 'RESERVED' }); assert.equal(V('claim', { rsv: r, facts: baseFacts(r, { claim: c }) }).exit, 3); });
test('claim: claim against an IN_PROGRESS-only command path with PAUSED status rejected', () => assert.equal(CL({}, { status: 'PAUSED' }).exit, 12));

// ------------------------------------------------------------------ check-diff
test('diff: allowed file OK', () => assert.equal(diffWith(baseRsv(), [ent('docs/evidence/ls-001/x/y.md')]).exit, 0));
test('diff: file outside allowed -> 13', () => { const x = diffWith(baseRsv(), [ent('src/app.ts')]); assert.equal(x.exit, 13); assert.ok(x.codes.includes('FILE_NOT_ALLOWED')); });
test('diff: forbidden wins even when allowed glob matches', () => {
  const r = mk({ allowed_files: ['docs/**'] });
  for (const p of ['docs/COORDINATION.md', 'docs/INTEGRATION-STATUS.md', 'docs/SESSION-ROTATION.md', 'docs/CLAUDE-OPERATIONS-REFERENCE.md', 'docs/local-sdk/reservation.schema.json', 'docs/LOCAL-SDK-QUEUE.md', 'docs/evidence/ls-001/secret/k.md']) {
    const rr = mk({ allowed_files: ['docs/**'] }); const x = diffWith(rr, [ent(p)]); assert.equal(x.exit, 13, p); assert.ok(x.codes.includes('FILE_FORBIDDEN'), p);
  }
  assert.ok(r);
});
test('diff: protected files (CLAUDE.md, .github, tools/verify) rejected even if allowed globs name them', () => {
  const r = mk({ allowed_files: ['.github/**', 'tools/verify/**', 'CLAUDE.md'] });
  for (const p of ['.github/workflows/verification.yml', 'tools/verify/check-qa.js', 'CLAUDE.md']) assert.ok(diffWith(r, [ent(p)]).codes.includes('FILE_FORBIDDEN'), p);
});
test('diff: migration paths rejected', () => {
  const r = mk({ allowed_files: ['src/**'] });
  for (const p of ['src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0100_x.sql', 'src/x/migrations/a.cs', 'src/backend/Hasm.Infrastructure/DataMigration/a.cs', 'src/q/create.sql']) assert.ok(diffWith(r, [ent(p, { status: 'A', mode_old: '000000' })]).codes.includes('FILE_FORBIDDEN'), p);
});
test('diff: uppercase/lowercase tricks on forbidden paths rejected', () => {
  const r = mk({ allowed_files: ['docs/**', '.GITHUB/**'] });
  for (const p of ['docs/claude.md'.replace('docs/', ''), 'Claude.MD', '.GitHub/workflows/x.yml', 'TOOLS/Verify/a.js', 'DOCS/coordination.MD', 'docs/Coordination.md']) assert.ok(diffWith(r, [ent(p, { status: 'A', mode_old: '000000' })]).codes.includes('FILE_FORBIDDEN'), p);
});
test('diff: allowed glob is case-sensitive (Docs/evidence is not allowed)', () => assert.equal(diffWith(baseRsv(), [ent('Docs/evidence/ls-001/a.md')]).exit, 13));
test('diff: case-folding collision inside one change rejected', () => { const x = diffWith(baseRsv(), [ent('docs/evidence/ls-001/A.md', { status: 'A', mode_old: '000000' }), ent('docs/evidence/ls-001/a.md', { status: 'A', mode_old: '000000' })]); assert.ok(x.codes.includes('PATH_UNSAFE')); });
test('diff: path traversal and unsafe paths -> PATH_UNSAFE', () => {
  for (const p of ['docs/evidence/ls-001/../../../CLAUDE.md', '../x', '/etc/passwd', 'docs/evidence/ls-001/./a', 'docs//a', 'docs\\evidence\\ls-001\\a', 'C:/x', 'docs/evidence/ls-001/a.md.', 'docs/evidence/ls-001/a:stream', 'docs/evidence/ls-001/CLAUDE~1', 'docs/evidence/ls-001/.git/config', 'docs/evidence/ls-001/\u00e9.md', 'docs/evidence/ls-001/a\u0000.md', 'docs/evidence/ls-001/\u212a.md', '']) assert.ok(diffWith(baseRsv(), [ent(p)]).codes.includes('PATH_UNSAFE'), JSON.stringify(p));
});
test('diff: symlink (120000) and submodule (160000) rejected', () => {
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/l', { status: 'A', mode_old: '000000', mode_new: '120000' })]).codes.includes('SYMLINK_OR_SUBMODULE'));
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/s', { status: 'A', mode_old: '000000', mode_new: '160000' })]).codes.includes('SYMLINK_OR_SUBMODULE'));
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/s', { mode_old: '160000', mode_new: '160000' })]).codes.includes('SYMLINK_OR_SUBMODULE'));
});
test('diff: mode change (644->755) and new executable rejected; type change rejected', () => {
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/a', { mode_new: '100755' })]).codes.includes('MODE_VIOLATION'));
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/a', { status: 'A', mode_old: '000000', mode_new: '100755' })]).codes.includes('MODE_VIOLATION'));
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/a', { status: 'T' })]).codes.includes('TYPE_CHANGE'));
});
test('diff: deletion rejected unless allow_deletions; forbidden deletion rejected regardless', () => {
  assert.ok(diffWith(baseRsv(), [ent('docs/evidence/ls-001/a', { status: 'D', mode_new: '000000' })]).codes.includes('DELETION_NOT_ALLOWED'));
  const r = mk({ allow_deletions: true }); assert.equal(diffWith(r, [ent('docs/evidence/ls-001/a', { status: 'D', mode_new: '000000' })]).exit, 0);
  assert.ok(diffWith(mk({ allow_deletions: true, allowed_files: ['docs/**'] }), [ent('CLAUDE.md', { status: 'D', mode_new: '000000' })]).exit === 13);
});
test('diff: rename INTO forbidden path rejected', () => assert.ok(diffWith(baseRsv(), [{ status: 'R', mode_old: '100644', mode_new: '100644', old_path: 'docs/evidence/ls-001/a.md', path: 'CLAUDE.md' }]).codes.includes('FILE_FORBIDDEN')));
test('diff: rename OUT of forbidden path rejected (source checked)', () => {
  const r = mk({ allow_deletions: true }); assert.ok(diffWith(r, [{ status: 'R', mode_old: '100644', mode_new: '100644', old_path: '.github/workflows/a.yml', path: 'docs/evidence/ls-001/a.md' }]).codes.includes('FILE_FORBIDDEN'));
});
test('diff: rename within allowed needs allow_deletions; copy from forbidden source rejected', () => {
  const rn = { status: 'R', mode_old: '100644', mode_new: '100644', old_path: 'docs/evidence/ls-001/a.md', path: 'docs/evidence/ls-001/b.md' };
  assert.ok(diffWith(baseRsv(), [rn]).codes.includes('DELETION_NOT_ALLOWED')); assert.equal(diffWith(mk({ allow_deletions: true }), [rn]).exit, 0);
  assert.ok(diffWith(baseRsv(), [{ status: 'C', mode_old: '100644', mode_new: '100644', old_path: 'CLAUDE.md', path: 'docs/evidence/ls-001/c.md' }]).codes.includes('FILE_FORBIDDEN'));
});
test('diff: base mismatch / not ancestor / missing head fail', () => {
  assert.ok(V('check-diff', { facts: baseFacts(baseRsv(), { git: { base_sha: 'c'.repeat(40), head_sha: HEAD, base_is_ancestor: true, entries: [] } }) }).codes.includes('BASE_MISMATCH'));
  assert.ok(diffWith(baseRsv(), [], { base_is_ancestor: false }).codes.includes('BASE_NOT_ANCESTOR'));
  assert.ok(diffWith(baseRsv(), [], { head_sha: 'zz' }).exit === 3);
});
test('diff: missing git facts fail closed (3)', () => { const r = baseRsv(); const f = baseFacts(r); delete f.git; const x = V('check-diff', { rsv: r, facts: f }); assert.equal(x.exit, 3); assert.equal(x.v.verdict, 'ERROR'); });
test('diff: malformed entry fails closed', () => assert.equal(diffWith(baseRsv(), [{ foo: 1 }]).exit, 3));
test('diff: pre-push violation is REJECT, post-push (--pushed) is QUARANTINE with same exit code', () => {
  const r = baseRsv(); const f = baseFacts(r, { git: { base_sha: BASE, head_sha: HEAD, base_is_ancestor: true, entries: [ent('src/x.ts')] } });
  const a = V('check-diff', { rsv: r, facts: f }); const b = V('check-diff', { rsv: r, facts: f, args: ['--pushed'] });
  assert.equal(a.v.verdict, 'REJECT'); assert.equal(b.v.verdict, 'QUARANTINE'); assert.equal(a.exit, 13); assert.equal(b.exit, 13);
});
test('diff: push after expires_at (push_time fact) is quarantined with code 11', () => {
  const r = baseRsv(); const f = baseFacts(r, { push_time: '2026-12-12T18:00:05Z' }); const x = V('check-diff', { rsv: r, facts: f, args: ['--pushed'], now: '2026-12-12T17:00:00Z' }); assert.equal(x.v.verdict, 'QUARANTINE'); assert.equal(x.exit, 11);
});
test('diff: forbidden glob list in reservation cannot weaken builtins (empty forbidden still blocks CLAUDE.md)', () => {
  const r = mk({ forbidden: [], allowed_files: ['CLAUDE.md', 'docs/**'] }); assert.ok(diffWith(r, [ent('CLAUDE.md')]).codes.includes('FILE_FORBIDDEN'));
});
test('diff: parseRawDiffZ parses modify, add, rename, copy and rejects garbage', () => {
  const z = `:100644 100644 ${'1'.repeat(40)} ${'2'.repeat(40)} M\0a.md\0:000000 100644 ${'0'.repeat(40)} ${'3'.repeat(40)} A\0b.md\0:100644 100644 ${'1'.repeat(40)} ${'1'.repeat(40)} R100\0c.md\0d.md\0`;
  const e = L.parseRawDiffZ(z); assert.equal(e.length, 3); assert.deepEqual([e[2].status, e[2].old_path, e[2].path], ['R', 'c.md', 'd.md']);
  assert.throws(() => L.parseRawDiffZ('garbage\0x\0'));
});
test('diff: real git repository facts via --repo (add allowed file, then add CLAUDE.md)', () => {
  const g = (...a) => require('child_process').execFileSync('git', ['-C', repoDir, '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8' }).trim();
  const repoDir = fs.mkdtempSync(path.join(TMP, 'repo-')); g('init', '-q'); g('config', 'user.email', 'a@b.c'); g('config', 'user.name', 'x');
  fs.writeFileSync(path.join(repoDir, 'README'), 'x'); g('add', '.'); g('commit', '-qm', 'base'); const base = g('rev-parse', 'HEAD');
  fs.mkdirSync(path.join(repoDir, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(repoDir, 'docs/evidence/ls-001/a.md'), 'ok'); g('add', '.'); g('commit', '-qm', `e\n\nLocal-SDK-Fence: ${RID}:2`);
  const head1 = g('rev-parse', 'HEAD'); const r = mk({ base_sha: base }); const f = baseFacts(r); delete f.git; delete f.commits;
  let x = V('verify-push', { rsv: r, facts: f, args: ['--repo', repoDir, '--head', head1] }); assert.equal(x.exit, 0, JSON.stringify(x.v.reasons));
  fs.writeFileSync(path.join(repoDir, 'CLAUDE.md'), 'evil'); g('add', '.'); g('commit', '-qm', 'bad'); const head2 = g('rev-parse', 'HEAD');
  x = V('verify-push', { rsv: r, facts: f, args: ['--repo', repoDir, '--head', head2] }); assert.equal(x.exit, 14); assert.ok(x.codes.includes('FILE_FORBIDDEN')); assert.ok(x.codes.includes('FENCE_MISSING'));
});

// ------------------------------------------------------------------ fence
const FN = (commits, comments = [], args = [], rsvOver = {}) => { const r = mk(rsvOver); return V('check-fence', { rsv: r, facts: baseFacts(r, { commits, comments }), args }); };
const cm = (tok, rid = RID) => ({ sha: 'e'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${rid}:${tok}\n` });
test('fence: current token OK', () => assert.equal(FN([cm(2)]).exit, 0));
test('fence: lower token is STALE_WORKER (14)', () => { const x = FN([cm(1)]); assert.equal(x.exit, 14); assert.ok(x.codes.includes('STALE_WORKER')); });
test('fence: one stale commit among good ones rejects', () => assert.equal(FN([cm(2), cm(1), cm(2)]).exit, 14));
test('fence: higher-than-issued token (forged) rejected', () => assert.ok(FN([cm(3)]).codes.includes('FENCE_FUTURE')));
test('fence: live --current-token higher than reservation token supersedes it', () => { const x = FN([cm(2)], [], ['--current-token', '3']); assert.equal(x.exit, 14); assert.ok(x.codes.includes('STALE_WORKER')); });
test('fence: token >= current accepted up to max issued', () => assert.equal(FN([cm(3)], [], ['--current-token', '3'], { fencing_token: 3 }).exit, 0));
test('fence: missing trailer rejected', () => assert.ok(FN([{ sha: 'e'.repeat(40), message: 'no trailer' }]).codes.includes('FENCE_MISSING')));
test('fence: trailer for another reservation rejected', () => assert.ok(FN([cm(2, 'RSV-20261212T100000Z-ffff')]).codes.includes('FENCE_RESERVATION_MISMATCH')));
test('fence: two different fence lines (smuggled stale+good) rejected as ambiguous', () => assert.ok(FN([{ sha: 'e'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${RID}:1\nLocal-SDK-Fence: ${RID}:2\n` }]).codes.includes('FENCE_AMBIGUOUS')));
test('fence: malformed / case-variant fence line rejected', () => {
  assert.ok(FN([{ sha: 'e'.repeat(40), message: `x\n\nlocal-sdk-fence: ${RID}:2x\n` }]).codes.includes('FENCE_AMBIGUOUS'));
  assert.ok(FN([{ sha: 'e'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${RID}:-1\n` }]).codes.includes('FENCE_AMBIGUOUS'));
});
test('fence: LOCAL-SYNC checkpoint comment without token rejected, stale token rejected, good accepted', () => {
  assert.ok(FN([cm(2)], [{ id: 1, body: '[LOCAL-SYNC] checkpoint head=abc' }]).codes.includes('FENCE_MISSING'));
  assert.ok(FN([cm(2)], [{ id: 2, body: `[LOCAL-SYNC] checkpoint\nLocal-SDK-Fence: ${RID}:1` }]).codes.includes('STALE_WORKER'));
  assert.equal(FN([cm(2)], [{ id: 3, body: `[LOCAL-SYNC] checkpoint\nLocal-SDK-Fence: ${RID}:2` }, { id: 4, body: 'unrelated chatter' }]).exit, 0);
});
test('fence: missing commits/comments facts fail closed', () => { const r = baseRsv(); const f = baseFacts(r); delete f.comments; assert.equal(V('check-fence', { rsv: r, facts: f }).exit, 3); });
test('fence: stale worker post-push is quarantined', () => assert.equal(FN([cm(1)], [], ['--pushed']).v.verdict, 'QUARANTINE'));
test('fence: bad --current-token is a usage error (2)', () => { const r = baseRsv(); const res = (() => { try { return run(['check-fence', '--reservation', wf(r), '--facts', wf(baseFacts(r)), '--current-token', 'x', '--now', NOW]); } catch (e) { return { err: e }; } })(); assert.ok(res.err); });

// ------------------------------------------------------------------ lock
const LK = (lock, over) => { const r = mk(over); return V('check-lock', { rsv: r, facts: baseFacts(r, { lock }) }); };
test('lock: matching owner and seq OK', () => assert.equal(LK({ state: 'ACTIVE', owner: 'session_X', lock_seq: 17 }).exit, 0));
test('lock: wrong lock_seq rejected (12)', () => { const x = LK({ state: 'ACTIVE', owner: 'session_X', lock_seq: 18 }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('LOCK_MISMATCH')); });
test('lock: wrong owner rejected', () => assert.equal(LK({ state: 'ACTIVE', owner: 'session_Y', lock_seq: 17 }).exit, 12));
test('lock: non-ACTIVE (DRAINING) rejected', () => assert.ok(LK({ state: 'DRAINING', owner: 'session_X', lock_seq: 17 }).codes.includes('LOCK_NOT_ACTIVE')));
test('lock: missing / malformed lock fails closed', () => { assert.equal(LK(undefined).exit, 3); assert.equal(LK({ state: 'ACTIVE', owner: 'session_X', lock_seq: '17' }).exit, 3); });
test('lock: owner string trick "session_X:evil" does not match', () => assert.equal(LK({ state: 'ACTIVE', owner: 'session_X:evil', lock_seq: 17 }).exit, 12));
test('lock: expired reservation still reports lock identity only (allowExpired)', () => { const r = baseRsv(); const x = V('check-lock', { rsv: r, facts: baseFacts(r), now: '2026-12-13T00:00:00Z' }); assert.equal(x.exit, 0); });

// ------------------------------------------------------------------ checkpoint
const cpDoc = (o = {}) => ({ head: HEAD, time: '2026-12-12T10:50:00Z', tests: '12/12 passed', cost: { tokens: 1000, usd: 0.5 }, resources: { cpu_share: 2, ram_gib: 5, disk_gib: 3, pg_workers: 2, heavy_build_slot: false }, ...o });
const CP = (o, { remote = HEAD, now = '2026-12-12T11:00:00Z', extra = {}, args = [] } = {}) => { const r = mk(extra.rsv || {}); const f = baseFacts(r, { checkpoint: cpDoc(o), remote_head: remote, ...(extra.facts || {}) }); return V('check-checkpoint', { rsv: r, facts: f, now, args }); };
test('checkpoint: good checkpoint OK', () => assert.equal(CP({}).exit, 0));
test('checkpoint: head differs from remote head -> 15', () => { const x = CP({}, { remote: 'c'.repeat(40) }); assert.equal(x.exit, 15); assert.ok(x.codes.includes('CHECKPOINT_HEAD_MISMATCH')); });
test('checkpoint: missing remote head fails closed', () => { const r = baseRsv(); const f = baseFacts(r, { checkpoint: cpDoc() }); assert.equal(V('check-checkpoint', { rsv: r, facts: f }).exit, 3); });
test('checkpoint: remote head via --remote-head argument', () => { const r = baseRsv(); assert.equal(V('check-checkpoint', { rsv: r, facts: baseFacts(r, { checkpoint: cpDoc() }), args: ['--remote-head', HEAD] }).exit, 0); });
test('checkpoint: interval boundary (30m+60s grace OK, +1s late)', () => {
  assert.equal(CP({ time: '2026-12-12T10:29:00Z' }, { now: '2026-12-12T10:59:00Z' }).exit, 0);
  assert.ok(CP({ time: '2026-12-12T10:29:00Z' }, { now: '2026-12-12T11:00:01Z' }).codes.includes('CHECKPOINT_LATE'));
});
test('checkpoint: stale after stale_after_min (60m) -> CHECKPOINT_STALE', () => assert.ok(CP({ time: '2026-12-12T10:00:00Z' }, { now: '2026-12-12T11:00:01Z' }).codes.includes('CHECKPOINT_STALE')));
test('checkpoint: clock skew: time 120s in future OK, 121s rejected', () => {
  assert.equal(CP({ time: '2026-12-12T11:02:00Z' }).exit, 0); assert.ok(CP({ time: '2026-12-12T11:02:01Z' }).codes.includes('CHECKPOINT_TIME_INVALID'));
});
test('checkpoint: gap from previous checkpoint exceeding interval rejected', () => assert.ok(CP({}, { args: ['--previous-checkpoint-time', '2026-12-12T09:00:00Z'] }).codes.includes('CHECKPOINT_LATE')));
test('checkpoint: previous time later than this one rejected', () => assert.ok(CP({}, { args: ['--previous-checkpoint-time', '2026-12-12T10:55:00Z'] }).codes.includes('CHECKPOINT_TIME_INVALID')));
test('checkpoint: cost fields mandatory and sane', () => {
  assert.ok(CP({ cost: undefined }).codes.includes('COST_INVALID')); assert.ok(CP({ cost: { tokens: -1, usd: 0 } }).codes.includes('COST_INVALID')); assert.ok(CP({ cost: { tokens: 1.5, usd: 0 } }).codes.includes('COST_INVALID'));
  assert.ok(CP({ cost: { tokens: 1, usd: 'x' } }).codes.includes('COST_INVALID'));
});
test('checkpoint: resources over reservation -> 17', () => {
  for (const k of ['cpu_share', 'ram_gib', 'disk_gib', 'pg_workers']) { const u = { cpu_share: 2, ram_gib: 5, disk_gib: 3, pg_workers: 2, heavy_build_slot: false }; u[k] = 99; const x = CP({ resources: u }); assert.equal(x.exit, 17, k); }
  assert.equal(CP({ resources: { cpu_share: 2, ram_gib: 5, disk_gib: 3, pg_workers: 2, heavy_build_slot: true } }).exit, 17);
});
test('checkpoint: missing resources block rejected', () => assert.ok(CP({ resources: undefined }).codes.includes('CHECKPOINT_INVALID')));
test('checkpoint: resource manager facts: pg workers above reservation / heavy lock without slot', () => {
  const rm = (o) => ({ worker_id: 'local-sdk-1', pg_workers_active: 1, heavy_build_lock_holder: null, ...o });
  assert.equal(CP({}, { extra: { facts: { resource_manager: rm({}) } } }).exit, 0);
  assert.equal(CP({}, { extra: { facts: { resource_manager: rm({ pg_workers_active: 3 }) } } }).exit, 17);
  assert.equal(CP({}, { extra: { facts: { resource_manager: rm({ heavy_build_lock_holder: 'local-sdk-1' }) } } }).exit, 17);
  assert.equal(CP({}, { extra: { facts: { resource_manager: rm({ worker_id: 'local-sdk-2' }) } } }).exit, 3);
});
test('checkpoint: facts head must equal diffed head', () => assert.ok(CP({}, { extra: { facts: { git: { base_sha: BASE, head_sha: 'c'.repeat(40), base_is_ancestor: true, entries: [] } } } }).codes.includes('HEAD_MISMATCH')));
test('checkpoint: after expiry rejected (11)', () => assert.equal(CP({ time: '2026-12-12T18:00:01Z' }, { now: '2026-12-12T18:00:30Z' }).exit, 11));

// ------------------------------------------------------------------ reclaim
const rcFacts = (o = {}) => ({ worker_shutdown_confirmed: true, last_checkpoint_head: HEAD, remote_head: HEAD, last_checkpoint_time: '2026-12-12T10:50:00Z', active_run_isolated_pids: [], lock_files_free: true, last_push_time: '2026-12-12T10:40:00Z', ...o });
const RC = (o, now = '2026-12-12T11:00:00Z', over = {}) => { const r = mk(over); return V('check-reclaim', { rsv: r, facts: baseFacts(r, { reclaim: rcFacts(o) }), now }); };
test('reclaim: all four conditions satisfied OK', () => assert.equal(RC({}).exit, 0));
test('reclaim: active run-isolated PID blocks reclaim (16)', () => { const x = RC({ active_run_isolated_pids: [4242] }); assert.equal(x.exit, 16); assert.ok(x.codes.includes('RECLAIM_NOT_ALLOWED')); });
test('reclaim: lock files not free blocks', () => assert.equal(RC({ lock_files_free: false }).exit, 16));
test('reclaim: push within 10 minutes blocks; exactly 600s allowed', () => { assert.equal(RC({ last_push_time: '2026-12-12T10:50:01Z' }).exit, 16); assert.equal(RC({ last_push_time: '2026-12-12T10:50:00Z' }).exit, 0); });
test('reclaim: neither shutdown confirmed nor stale blocks; stale (>=60m) allows', () => {
  assert.equal(RC({ worker_shutdown_confirmed: false }).exit, 16);
  assert.equal(RC({ worker_shutdown_confirmed: false, last_checkpoint_time: '2026-12-12T10:00:00Z' }, '2026-12-12T11:00:00Z').exit, 0);
  assert.equal(RC({ worker_shutdown_confirmed: false, last_checkpoint_time: '2026-12-12T10:00:01Z' }, '2026-12-12T11:00:00Z').exit, 16);
});
test('reclaim: remote head != last checkpoint head blocks unless Cloud fetched it', () => {
  assert.equal(RC({ remote_head: 'c'.repeat(40) }).exit, 16); assert.equal(RC({ remote_head: 'c'.repeat(40), cloud_fetched_head: 'c'.repeat(40) }).exit, 0); assert.equal(RC({ remote_head: 'c'.repeat(40), cloud_fetched_head: 'd'.repeat(40) }).exit, 16);
});
test('reclaim: missing or malformed facts fail closed (3)', () => {
  for (const k of ['active_run_isolated_pids', 'lock_files_free', 'last_push_time', 'remote_head', 'worker_shutdown_confirmed']) { const o = rcFacts(); delete o[k]; const r = baseRsv(); assert.equal(V('check-reclaim', { rsv: r, facts: baseFacts(r, { reclaim: o }) }).exit, 3, k); }
  assert.equal(RC({ active_run_isolated_pids: 'none' }).exit, 3); assert.equal(RC({ last_push_time: 'yesterday' }).exit, 3);
});
test('reclaim: allowed on an expired reservation (history preserved, token bump follows)', () => assert.equal(RC({}, '2026-12-13T00:00:00Z').exit, 0));
test('reclaim: multiple unmet conditions are all reported', () => { const x = RC({ active_run_isolated_pids: [1], lock_files_free: false }); assert.ok(x.v.reasons.length >= 2); });

// ------------------------------------------------------------------ verify-push, CLI, robustness
test('verify-push: fully valid push OK, verdict JSON shape', () => { const x = V('verify-push'); assert.equal(x.exit, 0); assert.equal(x.v.verdict, 'OK'); assert.equal(x.v.code, 'OK'); assert.deepEqual(x.v.reasons, []); assert.equal(x.v.command, 'verify-push'); });
test('verify-push: valid trailers do not substitute for attestation (forgery by a worker-authored reservation)', () => {
  const r = baseRsv(); const f = baseFacts(r); f.issuer_attestation.author_login = 'hasm-local-worker'; const x = V('verify-push', { rsv: r, facts: f, args: ['--pushed'] }); assert.equal(x.v.verdict, 'QUARANTINE'); assert.equal(x.exit, 12);
});
test('verify-push: lock facts are mandatory', () => { const r = baseRsv(); const f = baseFacts(r); delete f.lock; assert.equal(V('verify-push', { rsv: r, facts: f }).exit, 3); });
test('verify-push: priority: expiry (11) outranks file scope (13) and fence (14)', () => {
  const r = baseRsv(); const f = baseFacts(r, { commits: [cm(1)], git: { base_sha: BASE, head_sha: HEAD, base_is_ancestor: true, entries: [ent('CLAUDE.md')] } }); assert.equal(V('verify-push', { rsv: r, facts: f, now: '2026-12-12T19:00:00Z' }).exit, 11);
});
test('verify-push: fence (14) outranks scope (13) when not expired', () => {
  const r = baseRsv(); const f = baseFacts(r, { commits: [cm(1)], git: { base_sha: BASE, head_sha: HEAD, base_is_ancestor: true, entries: [ent('CLAUDE.md')] } }); assert.equal(V('verify-push', { rsv: r, facts: f }).exit, 14);
});
test('verify-push: status PAUSED rejected', () => assert.equal(V('verify-push', { rsv: mk({ status: 'PAUSED' }) }).exit, 12));
test('verify-push: --require-checkpoint without checkpoint fails closed', () => assert.equal(V('verify-push', { args: ['--require-checkpoint'] }).exit, 3));
test('verify-push: checkpoint included when present', () => { const r = baseRsv(); const f = baseFacts(r, { checkpoint: cpDoc({ resources: { cpu_share: 9, ram_gib: 5, disk_gib: 3, pg_workers: 2, heavy_build_slot: false } }), remote_head: HEAD }); assert.equal(V('verify-push', { rsv: r, facts: f }).exit, 17); });
test('robust: garbled JSON reservation -> ERROR exit 3', () => { const res = (() => { try { return run(['validate', '--reservation', wf('{not json'), '--now', NOW]); } catch (e) { return { thrown: e }; } })(); assert.ok(res.thrown instanceof L.InputError); });
function cli(args, input) { const r = spawnSync(process.execPath, [CLI, ...args], { input, encoding: 'utf8' }); return { status: r.status, out: r.stdout.trim() ? JSON.parse(r.stdout) : null, raw: r.stdout }; }
test('cli: garbled JSON -> exit 3 + ERROR verdict', () => { const x = cli(['validate', '--reservation', wf('{garbage'), '--now', NOW]); assert.equal(x.status, 3); assert.equal(x.out.verdict, 'ERROR'); });
test('cli: oversized input (>1 MiB) -> exit 3', () => { const x = cli(['validate', '--reservation', wf('{"a":"' + 'x'.repeat(1100000) + '"}'), '--now', NOW]); assert.equal(x.status, 3); });
test('cli: top-level array / null / scalar -> exit 3', () => { for (const t of ['[]', 'null', '42', '"s"', '']) assert.equal(cli(['validate', '--reservation', wf(t), '--now', NOW]).status, 3, t); });
test('cli: unreadable file and directory -> exit 3', () => { assert.equal(cli(['validate', '--reservation', path.join(TMP, 'nope.json')]).status, 3); assert.equal(cli(['validate', '--reservation', TMP]).status, 3); });
test('cli: usage errors exit 2 (no command, unknown command, unknown flag, missing value, bad --now, no reservation)', () => {
  for (const a of [[], ['frobnicate', '--reservation', 'x'], ['validate', '--reservation', 'x', '--nope'], ['validate', '--reservation'], ['validate', '--reservation', wf(baseRsv()), '--now', '2026-12-12'], ['validate'], ['validate', 'extra', '--reservation', 'x']]) { const x = cli(a); assert.equal(x.status, 2, JSON.stringify(a)); assert.equal(x.out.verdict, 'ERROR'); }
});
test('cli: reservation from stdin (-) works', () => { const r = baseRsv(); const x = cli(['validate', '--reservation', '-', '--facts', wf(baseFacts(r)), '--now', NOW], JSON.stringify(r)); assert.equal(x.status, 0); assert.equal(x.out.verdict, 'OK'); });
test('cli: stdout is exactly one JSON line', () => { const r = baseRsv(); const x = cli(['validate', '--reservation', wf(r), '--facts', wf(baseFacts(r)), '--now', NOW]); assert.equal(x.raw.trim().split('\n').length, 1); });
test('cli: --github is refused (offline contract, never silently skipped), exit 2', () => { const r = baseRsv(); assert.equal(cli(['validate', '--reservation', wf(r), '--facts', wf(baseFacts(r)), '--github', '--now', NOW]).status, 2); });
test('cli: never exits 0 unless verdict is OK (sweep over error inputs)', () => {
  for (const t of ['{}', '{"schema":1}', '[]', '']) { const x = cli(['verify-push', '--reservation', wf(t), '--now', NOW]); assert.notEqual(x.status, 0); assert.notEqual(x.out && x.out.verdict, 'OK'); }
});
test('cli: exit-code table matches contract', () => {
  const codes = new Set(Object.values(L.EXIT)); for (const c of [3, 10, 11, 12, 13, 14, 15, 16, 17]) assert.ok(codes.has(c), `exit ${c} mapped`);
  assert.equal(L.EXIT.STALE_WORKER, 14); assert.equal(L.EXIT.FILE_FORBIDDEN, 13); assert.equal(L.EXIT.EXPIRED, 11);
});
test('glob engine: ** and * semantics', () => {
  assert.ok(L.matchGlob('a/**', 'a/b/c')); assert.ok(!L.matchGlob('a/*', 'a/b/c')); assert.ok(L.matchGlob('**/migrations/**', 'x/y/migrations/z')); assert.ok(L.matchGlob('**/migrations/**', 'migrations/z'));
  assert.ok(!L.matchGlob('a/**', 'ab/c')); assert.ok(L.matchGlob('a/?.md', 'a/b.md')); assert.ok(!L.matchGlob('a/?.md', 'a/bb.md')); assert.ok(L.matchGlob('docs/LOCAL-SDK*', 'docs/LOCAL-SDK-QUEUE.md'));
});

// ------------------------------------------------------------------ review-1 fixes (H1, M1, M2, M3, L1-L3)
const cp = require('child_process');
const gitIn = (dir, ...a) => cp.execFileSync('git', ['-C', dir, '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8', env: { ...process.env, GIT_AUTHOR_NAME: 'x', GIT_AUTHOR_EMAIL: 'a@b.c', GIT_COMMITTER_NAME: 'x', GIT_COMMITTER_EMAIL: 'a@b.c' } }).trim();
const newRepo = () => { const d = fs.mkdtempSync(path.join(TMP, 'atk-')); gitIn(d, 'init', '-q'); fs.writeFileSync(path.join(d, 'README'), 'x'); gitIn(d, 'add', '.'); gitIn(d, 'commit', '-qm', 'base'); return d; };
const FENCED = `e\n\nLocal-SDK-Fence: ${RID}:2`;
test('H1: repo-local gpg.program via log.showSignature is never executed by the collector', () => {
  const d = newRepo(); const base = gitIn(d, 'rev-parse', 'HEAD'); const marker = path.join(TMP, `marker-${n++}`);
  const prog = path.join(TMP, `gpg-${n++}.sh`); fs.writeFileSync(prog, `#!/bin/sh\ntouch ${marker}\nexit 1\n`, { mode: 0o755 });
  gitIn(d, 'config', 'log.showSignature', 'true'); gitIn(d, 'config', 'gpg.program', prog);
  fs.mkdirSync(path.join(d, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(d, 'docs/evidence/ls-001/a.md'), 'ok'); gitIn(d, 'add', '.');
  const tree = gitIn(d, 'write-tree');
  const raw = `tree ${tree}\nparent ${base}\nauthor x <a@b.c> 1700000000 +0000\ncommitter x <a@b.c> 1700000000 +0000\ngpgsig -----BEGIN PGP SIGNATURE-----\n \n abc\n -----END PGP SIGNATURE-----\n\n${FENCED}\n`;
  const head = cp.execFileSync('git', ['-C', d, 'hash-object', '-t', 'commit', '-w', '--stdin'], { input: raw, encoding: 'utf8' }).trim();
  const r = mk({ base_sha: base });
  assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), (e) => e instanceof L.InputError && /allow-list/.test(e.message));
  const g = collectGit(d, base, head, { unsafeSkipConfigCheck: true }); // defence in depth: neutralisation holds with the allow-list bypassed
  assert.equal(fs.existsSync(marker), false, 'gpg.program was executed');
  assert.equal(g.git.entries.length, 1); assert.equal(g.commits.length, 1);
});
test('H1: git replace cannot hide a forbidden workflow file from the collector', () => {
  const d = newRepo(); const base = gitIn(d, 'rev-parse', 'HEAD');
  fs.mkdirSync(path.join(d, '.github/workflows'), { recursive: true }); fs.writeFileSync(path.join(d, '.github/workflows/x.yml'), 'on: push'); gitIn(d, 'add', '.'); gitIn(d, 'commit', '-qm', FENCED);
  const evil = gitIn(d, 'rev-parse', 'HEAD'); gitIn(d, 'reset', '-q', '--hard', base);
  fs.mkdirSync(path.join(d, 'docs/evidence/ls-001'), { recursive: true }); fs.writeFileSync(path.join(d, 'docs/evidence/ls-001/a.md'), 'ok'); gitIn(d, 'add', '.'); gitIn(d, 'commit', '-qm', FENCED);
  const clean = gitIn(d, 'rev-parse', 'HEAD'); gitIn(d, 'replace', evil, clean);
  assert.equal(gitIn(d, 'diff', '--name-only', base, evil), 'docs/evidence/ls-001/a.md', 'replace is active in the plain repo (attack precondition)');
  const r = mk({ base_sha: base }); const f = baseFacts(r); delete f.git; delete f.commits;
  assert.throws(() => V('verify-push', { rsv: r, facts: f, args: ['--repo', d, '--head', evil] }), (e) => e instanceof L.InputError && /replace refs/.test(e.message)); // N1: refused outright (main maps InputError to exit 3)
});
test('M1: verify-push and check-fence without --current-token fail closed (14); old attested version with old commits is not OK', () => {
  const r = baseRsv(); let x = V('verify-push', { rsv: r, facts: baseFacts(r), noToken: true }); assert.equal(x.exit, 14); assert.ok(x.codes.includes('FENCE_UNVERIFIABLE'));
  x = V('check-fence', { rsv: r, facts: baseFacts(r), noToken: true }); assert.equal(x.exit, 14);
  x = V('verify-push', { rsv: r, facts: baseFacts(r), args: ['--current-token', '3'] }); assert.equal(x.exit, 14); assert.ok(x.codes.includes('STALE_WORKER'));
});
test('M1: empty commit list with a non-empty diff is rejected (14); empty diff with empty commits is fine', () => {
  const r = baseRsv(); const x = V('verify-push', { rsv: r, facts: baseFacts(r, { commits: [] }) }); assert.equal(x.exit, 14); assert.ok(x.codes.includes('FENCE_UNVERIFIABLE'));
  const y = V('check-fence', { rsv: r, facts: baseFacts(r, { commits: [], git: { base_sha: BASE, head_sha: HEAD, base_is_ancestor: true, entries: [] } }) }); assert.equal(y.exit, 0);
});
test('M2: claim requires lock facts, active_reservations and the server claim time (fail closed 3)', () => {
  const r = mk({ status: 'RESERVED' });
  for (const k of ['lock', 'active_reservations', 'claim_server_time']) { const f = baseFacts(r, { claim: claimDoc() }); delete f[k]; assert.equal(V('claim', { rsv: r, facts: f }).exit, 3, k); }
});
test('M2: backdated worker claimed_at cannot beat the deadline; the server time decides', () => {
  const r = mk({ status: 'RESERVED' });
  const f = baseFacts(r, { claim: claimDoc({ claimed_at: '2026-12-12T10:10:00Z' }), claim_server_time: '2026-12-12T16:55:00Z' });
  const x = V('claim', { rsv: r, facts: f, now: '2026-12-12T17:00:00Z' }); assert.equal(x.exit, 11); assert.ok(x.codes.includes('CLAIM_LATE'));
  assert.ok(x.codes.includes('CLAIM_TIME_INVALID'));
});
test('M2: overlapping reservation on the same branch or files is rejected; finished or same-id ones are ignored', () => {
  const r = mk({ status: 'RESERVED' }); const other = (o) => ({ reservation_id: 'RSV-20261212T090000Z-cd34', branch: 'local/other', allowed_files: ['docs/other/**'], status: 'IN_PROGRESS', ...o });
  const C = (list) => V('claim', { rsv: r, facts: baseFacts(r, { claim: claimDoc(), active_reservations: list }) });
  assert.equal(C([other({})]).exit, 0);
  assert.ok(C([other({ branch: r.branch })]).codes.includes('RESERVATION_OVERLAP'));
  assert.ok(C([other({ allowed_files: ['docs/evidence/**'] })]).codes.includes('RESERVATION_OVERLAP'));
  assert.equal(C([other({ branch: r.branch, status: 'DONE' })]).exit, 0);
  assert.equal(C([other({ reservation_id: RID, branch: r.branch })]).exit, 0);
  assert.equal(C([other({ branch: r.branch })]).exit, 12);
});
test('M3: nested and governance paths are forbidden even under a broad attested allowed glob; forbidden wins over allowed', () => {
  const r = mk({ allowed_files: ['src/**', '.claude/**', 'docs/review-records/**', 'docs/COORDINATION.md', 'CLAUDE.md'] });
  for (const p of ['src/.gitattributes', 'src/sub/.gitignore', 'src/.gitmodules', 'src/.github/workflows/x.yml', '.claude/settings.json', 'docs/review-records/PR-1-review.md', 'src/.husky/pre-commit',
    'docs/COORDINATION.md', 'docs/INTEGRATION-STATUS.md', 'docs/SESSION-ROTATION.md', 'docs/CLAUDE-OPERATIONS-REFERENCE.md', 'docs/LOCAL-SDK-VERIFIER-CONTRACT.md', 'CLAUDE.md', 'src/CLAUDE.md', 'src/x.SQL', '.gitattributes'])
    assert.ok(diffWith(r, [ent(p)]).codes.includes('FILE_FORBIDDEN') || diffWith(r, [ent(p)]).codes.includes('PATH_UNSAFE'), p);
  assert.equal(diffWith(r, [ent('src/ok.ts')]).exit, 0);
});
test('L1: Object.prototype-named keys are rejected in every input (reservation, nested, facts)', () => {
  for (const k of ['__proto__', 'constructor', 'prototype']) {
    const text = JSON.stringify(baseRsv()).replace(/^\{/, `{"${k}":1,`);
    assert.throws(() => run(['validate', '--reservation', wf(text), '--now', NOW, '--authoring']), /forbidden key/, k);
    const nested = JSON.stringify(baseRsv()).replace('"resources":{', `"resources":{"${k}":1,`);
    assert.throws(() => run(['validate', '--reservation', wf(nested), '--now', NOW, '--authoring']), /forbidden key/, `nested ${k}`);
  }
  const r = baseRsv(); const f = JSON.stringify(baseFacts(r)).replace(/^\{/, '{"__proto__":{"x":1},');
  assert.throws(() => run(['validate', '--reservation', wf(r), '--facts', wf(f), '--now', NOW]), /forbidden key/);
  const sch = []; L.checkSchema(JSON.parse('{"toString":1,"valueOf":2}'), { type: 'object', properties: {}, additionalProperties: false }, '$', sch); assert.equal(sch.length, 2);
});
test('L2: fence lines and LOCAL-SYNC comments are detected with leading whitespace and case variants', () => {
  assert.ok(FN([cm(2)], [{ id: 1, body: ' [LOCAL-SYNC] checkpoint' }]).codes.includes('FENCE_MISSING'));
  assert.ok(FN([cm(2)], [{ id: 2, body: '\n\t[local-sync] checkpoint' }]).codes.includes('FENCE_MISSING'));
  assert.ok(FN([{ sha: 'e'.repeat(40), message: `x\n\n  Local-SDK-Fence: ${RID}:1\n` }]).codes.includes('STALE_WORKER'));
  assert.equal(FN([{ sha: 'e'.repeat(40), message: `x\n\n  Local-SDK-Fence: ${RID}:2\n` }]).exit, 0);
});
test('L3: check-reclaim consumes lock facts (missing 3, not ACTIVE 12, older lock_seq 12, newer session OK)', () => {
  const r = baseRsv(); const R2 = (lock) => { const f = baseFacts(r, { reclaim: rcFacts({}) }); if (lock === null) delete f.lock; else f.lock = lock; return V('check-reclaim', { rsv: r, facts: f }); };
  assert.equal(R2(null).exit, 3);
  assert.equal(R2({ state: 'DRAINING', owner: 'session_X', lock_seq: 17 }).exit, 12);
  assert.equal(R2({ state: 'ACTIVE', owner: 'session_X', lock_seq: 16 }).exit, 12);
  assert.equal(R2({ state: 'ACTIVE', owner: 'session_Y', lock_seq: 18 }).exit, 0);
});
test('L3: contract documents --now as a trust input and the verifier-owned clone requirement', () => {
  const c = fs.readFileSync(path.join(__dirname, '..', '..', '..', 'docs', 'LOCAL-SDK-VERIFIER-CONTRACT.md'), 'utf8');
  assert.match(c, /Trust inputs[^\n]*`--now`/); assert.match(c, /verifier-owned clone/); assert.match(c, /privilege separation/i); assert.match(c, /activation prerequisite/i);
});

// ------------------------------------------------------------------ review-2 fixes (N1-N8)
const stdRepo = () => { const d = newRepo(); const base = gitIn(d, 'rev-parse', 'HEAD'); return { d, base }; };
const commitAt = (d, file, content, msg = FENCED) => { fs.mkdirSync(path.dirname(path.join(d, file)), { recursive: true }); fs.writeFileSync(path.join(d, file), content); gitIn(d, 'add', '-A'); gitIn(d, 'commit', '-qm', msg); return gitIn(d, 'rev-parse', 'HEAD'); };
const pushFacts = (r) => { const f = baseFacts(r); delete f.git; delete f.commits; return f; };
test('N1: info/grafts that fakes ancestry or hides a stale-fenced commit is refused (InputError, exit 3), not OK', () => {
  const { d, base } = stdRepo();
  const stale = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok', `e\n\nLocal-SDK-Fence: ${RID}:1`);
  const head = commitAt(d, 'docs/evidence/ls-001/b.md', 'ok');
  fs.mkdirSync(path.join(d, '.git/info'), { recursive: true }); fs.writeFileSync(path.join(d, '.git/info/grafts'), `${head} ${base}\n`);
  const r = mk({ base_sha: base });
  assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), (e) => e instanceof L.InputError && /info\/grafts/.test(e.message)); assert.notEqual(stale, head);
});
test('N1: grafts cannot fake ancestry of an unrelated orphan head', () => {
  const { d, base } = stdRepo(); gitIn(d, 'checkout', '-q', '--orphan', 'o'); gitIn(d, 'rm', '-rfq', '.'); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok');
  fs.writeFileSync(path.join(d, '.git/info/grafts'), `${head} ${base}\n`);
  const r = mk({ base_sha: base }); assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), L.InputError);
});
test('N1: diff.ignoreSubmodules=all in repo config cannot hide an added gitlink (13 SYMLINK_OR_SUBMODULE)', () => {
  const { d, base } = stdRepo(); gitIn(d, 'config', 'diff.ignoreSubmodules', 'all');
  gitIn(d, 'update-index', '--add', '--cacheinfo', `160000,${'1'.repeat(40)},docs/evidence/ls-001/sub`); gitIn(d, 'commit', '-qm', FENCED); const head = gitIn(d, 'rev-parse', 'HEAD');
  assert.equal(gitIn(d, 'diff', '--name-only', base, head), '', 'config hides the gitlink in plain git (attack precondition)');
  const r = mk({ base_sha: base });
  assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), (e) => e instanceof L.InputError && /allow-list/.test(e.message));
  const g = collectGit(d, base, head, { unsafeSkipConfigCheck: true }); // defence in depth
  assert.ok(L.checkDiff(r, g.git).some((x) => x.code === 'SYMLINK_OR_SUBMODULE'));
});
test('N1: shallow file and alternates are refused', () => {
  for (const [rel, txt] of [['shallow', ''], ['objects/info/alternates', '/nonexistent\n']]) {
    const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok');
    fs.mkdirSync(path.dirname(path.join(d, '.git', rel)), { recursive: true }); fs.writeFileSync(path.join(d, '.git', rel), txt);
    const r = mk({ base_sha: base }); assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), L.InputError, rel);
  }
});
test('N2/N7: env, agent-instruction, mcp and verifier-owned files are forbidden at any depth', () => {
  const r = mk({ allowed_files: ['src/**', 'docs/**', 'scripts/**'] });
  for (const p of ['src/.envrc', 'src/.env-local', '.env.production', 'src/CLAUDE.local.md', 'CLAUDE.local.md', 'src/AGENTS.override.md', 'AGENTS.override.md', 'src/.mcp.json', '.mcp.json', 'docs/notes.local.md',
    'scripts/ops/tests/local-sdk-verify.test.js', 'scripts/ops/local-sdk-verify.js', 'scripts/ops/local-sdk/lib.js', 'docs/local-sdk/reservation.schema.json', 'docs/LOCAL-SDK-QUEUE.md'])
    assert.ok(diffWith(r, [ent(p)]).codes.includes('FILE_FORBIDDEN'), p);
  assert.equal(diffWith(r, [ent('src/environment.ts')]).exit, 0);
});
test('N3: unknown diff status fails closed (13), including lowercase a with executable mode', () => {
  const r = mk({ allowed_files: ['src/**'] });
  for (const st of ['a', 'Z', '', 'AM']) { const x = diffWith(r, [ent('src/x.sh', { status: st, mode_old: '000000', mode_new: '100755' })]); assert.equal(x.exit, 13, JSON.stringify(st)); assert.ok(x.codes.includes('TYPE_CHANGE')); }
});
test('N4: PAUSED, STALE, unknown and lowercase statuses hold files; case differences still overlap; AVAILABLE/done release', () => {
  const r = mk({ status: 'RESERVED' }); const other = (o) => ({ reservation_id: 'RSV-20261212T090000Z-cd34', branch: 'local/other', allowed_files: ['docs/other/**'], status: 'IN_PROGRESS', ...o });
  const C = (list) => V('claim', { rsv: r, facts: baseFacts(r, { claim: claimDoc(), active_reservations: list }) });
  for (const st of ['PAUSED', 'STALE', 'REVIEW_REQUIRED', 'in_progress', 'weird']) assert.ok(C([other({ branch: r.branch, status: st })]).codes.includes('RESERVATION_OVERLAP'), st);
  assert.ok(C([other({ branch: r.branch.toUpperCase() })]).codes.includes('RESERVATION_OVERLAP'));
  assert.ok(C([other({ allowed_files: ['Docs/Evidence/**'] })]).codes.includes('RESERVATION_OVERLAP'));
  for (const st of ['AVAILABLE', 'done', 'Cancelled']) assert.equal(C([other({ branch: r.branch, status: st })]).exit, 0, st);
});
test('N5: quoted and markdown-wrapped LOCAL-SYNC comments are fenced', () => {
  for (const body of ['> [LOCAL-SYNC] cp', '**[LOCAL-SYNC]** cp', '- [local-sync] cp', 'intro\n> > [LOCAL-SYNC] cp', '_[LOCAL-SYNC]_ x'])
    assert.ok(FN([cm(2)], [{ id: 1, body }]).codes.includes('FENCE_MISSING'), body);
  assert.equal(FN([cm(2)], [{ id: 1, body: 'plain text about [LOCAL-SYNC] mid-line' }]).exit, 14); // R2: anywhere + not strict = unparsable, rejected
  assert.equal(FN([cm(2)], [{ id: 1, body: 'nothing to see' }]).exit, 0);
});
test('N6: verify-push rejects a RESERVED (unclaimed) reservation; check-diff still accepts it', () => {
  const r = mk({ status: 'RESERVED' }); const x = V('verify-push', { rsv: r, facts: baseFacts(r) }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('STATUS_NOT_ACTIVE'));
});
test('N8: contract states case-fold collisions are checked only within the diff', () => {
  const c = fs.readFileSync(path.join(__dirname, '..', '..', '..', 'docs', 'LOCAL-SDK-VERIFIER-CONTRACT.md'), 'utf8'); assert.match(c, /NOT checked against the base tree/);
  assert.match(c, /info\/grafts/);
});

// ------------------------------------------------------------------ review-3 fixes (R1-R4)
const refuses = (d, base, head, re = /allow-list|top level|include|unparsable/) => { const r = mk({ base_sha: base }); assert.throws(() => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }), (e) => e instanceof L.InputError && re.test(e.message)); };
const wfHead = (d) => commitAt(d, '.github/workflows/x.yml', 'on: push');
test('R1: core.worktree + diff.relative=true attack is refused (it hid a workflow file from plain git diff)', () => {
  const { d, base } = stdRepo(); const head = wfHead(d);
  gitIn(d, 'config', 'diff.relative', 'true'); gitIn(d, 'config', 'core.worktree', path.dirname(d));
  refuses(d, base, head);
});
test('R1: diff.relative=true alone (a diff-config key) is refused', () => { const { d, base } = stdRepo(); const head = wfHead(d); gitIn(d, 'config', 'diff.relative', 'true'); refuses(d, base, head, /allow-list/); });
test('R1: subdirectory --repo is refused (show-prefix non-empty), also with the config clean', () => {
  const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok'); fs.mkdirSync(path.join(d, 'sub'), { recursive: true });
  refuses(path.join(d, 'docs'), base, head, /top level|show-prefix/);
});
test('R1: plain diff-affecting keys not previously probed all fail closed (diff.noprefix, diff.mnemonicPrefix, diff.renames, core.quotepath, status/log keys, core.sparseCheckout, includes, extensions)', () => {
  for (const [k, v] of [['diff.noprefix', 'true'], ['diff.mnemonicPrefix', 'true'], ['diff.renames', 'copies'], ['core.quotepath', 'false'], ['status.relativePaths', 'false'], ['log.follow', 'true'],
    ['log.mailmap', 'true'], ['core.sparseCheckout', 'true'], ['include.path', '/dev/null'], ['includeIf.gitdir:/.path', '/dev/null'], ['extensions.worktreeConfig', 'true'], ['diff.context', '0'], ['core.abbrev', '4']]) {
    const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok'); gitIn(d, 'config', k, v); refuses(d, base, head, /allow-list|include/);
  }
});
test('R1: config.worktree, a hand-edited include section and a continuation line are refused; allow-listed keys pass', () => {
  const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok'); const r = mk({ base_sha: base });
  const ok = () => V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] });
  gitIn(d, 'config', 'remote.origin.url', 'https://example.invalid/x.git'); gitIn(d, 'config', 'remote.origin.fetch', '+refs/heads/*:refs/remotes/origin/*'); gitIn(d, 'config', 'branch.main.remote', 'origin'); gitIn(d, 'config', 'user.name', 'x');
  assert.equal(ok().exit, 0);
  fs.writeFileSync(path.join(d, '.git/config.worktree'), '[diff]\n\trelative = true\n'); refuses(d, base, head); fs.unlinkSync(path.join(d, '.git/config.worktree'));
  fs.appendFileSync(path.join(d, '.git/config'), '[include]\n\tpath = /dev/null\n'); refuses(d, base, head, /include/);
});
test('R1: the same attack through a linked worktree (config in the common dir) is refused', () => {
  const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok'); gitIn(d, 'config', 'diff.noprefix', 'true');
  const w = path.join(TMP, `wt-${n++}`); gitIn(d, '-c', 'diff.noprefix=false', 'worktree', 'add', '-q', '--detach', w, head); refuses(w, base, head, /allow-list/);
});
test('R1: honest repository with default git-init config and a bare clone are accepted', () => {
  const { d, base } = stdRepo(); const head = commitAt(d, 'docs/evidence/ls-001/a.md', 'ok'); const r = mk({ base_sha: base });
  assert.equal(V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }).exit, 0);
  const b = path.join(TMP, `bare-${n++}.git`); cp.execFileSync('git', ['clone', '-q', '--bare', d, b]);
  const x = V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', b, '--head', head] }); assert.equal(x.exit, 0, JSON.stringify(x.v.reasons));
});
test('R1: workflow file still reported 13 by an honest repository (plumbing diff-tree path)', () => {
  const { d, base } = stdRepo(); const head = wfHead(d); const r = mk({ base_sha: base });
  const x = V('verify-push', { rsv: r, facts: pushFacts(r), args: ['--repo', d, '--head', head] }); assert.equal(x.exit, 13); assert.ok(x.codes.includes('FILE_FORBIDDEN'));
});
test('R2: LOCAL-SYNC in numbered, table, HTML, escaped, spaced, zero-width, hyphen-variant forms is fenced; anywhere else is rejected as unparsable', () => {
  for (const body of ['1. [LOCAL-SYNC] cp', '| [LOCAL-SYNC] |', '<b>[LOCAL-SYNC]</b>', '\\[LOCAL-SYNC\\]', '[ LOCAL-SYNC ] cp', '\u200b[LOCAL-SYNC] cp', '[LOCAL\u2011SYNC] cp', '\uff3bLOCAL-SYNC\uff3d cp',
    '<!-- x -->[LOCAL-SYNC]', 'a)  [LOCAL-SYNC]', '\u2028[LOCAL-SYNC] cp'])
    assert.ok(FN([cm(2)], [{ id: 1, body }]).codes.some((c) => c === 'FENCE_MISSING'), JSON.stringify(body));
  for (const body of ['see the [LOCAL-SYNC] marker', 'text LOCAL-SYNC text', 'x [LOCAL\u200b-SYNC] y', 'foo\n\\ text [LOCAL\u2010SYNC]'])
    assert.ok(FN([cm(2)], [{ id: 1, body }]).codes.includes('FENCE_AMBIGUOUS'), JSON.stringify(body));
  assert.equal(FN([cm(2)], [{ id: 1, body: '1. [LOCAL-SYNC] cp\n\nLocal-SDK-Fence: ' + RID + ':2' }]).exit, 0);
});
test('R3: a missing or non-string status of another reservation holds its files (RESERVATION_OVERLAP)', () => {
  const r = mk({ status: 'RESERVED' }); const other = (o) => ({ reservation_id: 'RSV-20261212T090000Z-cd34', branch: r.branch, allowed_files: ['docs/other/**'], ...o });
  const C = (list) => V('claim', { rsv: r, facts: baseFacts(r, { claim: claimDoc(), active_reservations: list }) });
  for (const st of [null, 5, true, {}, []]) assert.ok(C([other({ status: st })]).codes.includes('RESERVATION_OVERLAP'), JSON.stringify(st));
  assert.ok(C([other({})]).codes.includes('RESERVATION_OVERLAP'));
  assert.equal(C([other({ status: 'DONE' })]).exit, 0);
});
test('R4: contract documents verify-push IN_PROGRESS, the LOCAL-SYNC rule and the config allow-list', () => {
  const c = fs.readFileSync(path.join(__dirname, '..', '..', '..', 'docs', 'LOCAL-SDK-VERIFIER-CONTRACT.md'), 'utf8');
  assert.match(c, /`verify-push` requires status `IN_PROGRESS`/); assert.match(c, /ALLOW-LIST/); assert.match(c, /NOT DETECTED/);
});

// ------------------------------------------------------------------ round 4
const withFacts = (rsv, over) => baseFacts(rsv, over);
test('R4-M1: live token below the reservation token fails closed; fences must equal the reservation token', () => {
  const r = mk({ fencing_token: 5 });
  const f = withFacts(r, { commits: [{ sha: 'd'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${RID}:3\n` }, { sha: 'e'.repeat(40), message: `y\n\nLocal-SDK-Fence: ${RID}:1\n` }] });
  const x = V('verify-push', { rsv: r, facts: f, args: ['--current-token', '1'] });
  assert.equal(x.exit, 14); assert.ok(x.codes.includes('FENCE_UNVERIFIABLE'));
  const y = V('check-fence', { rsv: r, facts: f, args: ['--current-token', '5'] });
  assert.equal(y.exit, 14); assert.ok(y.codes.includes('STALE_WORKER'));
  const hi = withFacts(r, { commits: [{ sha: 'd'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${RID}:6\n` }] });
  assert.ok(V('check-fence', { rsv: r, facts: hi, args: ['--current-token', '5'] }).codes.includes('FENCE_FUTURE'));
  const ok = withFacts(r, { commits: [{ sha: 'd'.repeat(40), message: `x\n\nLocal-SDK-Fence: ${RID}:5\n` }] });
  assert.equal(V('check-fence', { rsv: r, facts: ok, args: ['--current-token', '5'] }).exit, 0);
});
test('R4-M2: verify-push and check-diff bind to the reservation branch (case-folded); missing branch refused', () => {
  const r = baseRsv();
  for (const cmd of ['check-diff', 'verify-push']) {
    assert.ok(V(cmd, { rsv: r, facts: withFacts(r, { branch: 'feature/other' }) }).codes.includes('BRANCH_MISMATCH'), cmd);
    assert.equal(V(cmd, { rsv: r, facts: withFacts(r, { branch: r.branch.toUpperCase() }) }).exit, 0, cmd);
    const nf = withFacts(r); delete nf.branch;
    const x = V(cmd, { rsv: r, facts: nf }); assert.equal(x.exit, 3); assert.ok(x.codes.includes('MISSING_FACTS'));
    assert.equal(V(cmd, { rsv: r, facts: nf, args: ['--branch', r.branch] }).exit, 0, cmd);
    assert.equal(V(cmd, { rsv: r, facts: nf, args: ['--branch', 'main'] }).exit, 13, cmd);
  }
});
test('R4-L1: Windows device names and illegal characters in worker paths -> 13', () => {
  const r = baseRsv(); r.allowed_files = ['docs/evidence/**'];
  for (const p of ['aux', 'CON', 'nul.txt', 'com1', 'LPT9.log', 'prn.', 'aux .md', 'a*b', 'a<b', 'a>b', 'a|b', 'a"b', 'a?b', 'x.cs::$DATA']) {
    const x = diffWith(r, [ent(`docs/evidence/${p}`)]); assert.equal(x.exit, 13, p); assert.ok(x.codes.includes('PATH_UNSAFE'), p);
  }
  assert.equal(diffWith(r, [ent('docs/evidence/console.md'), ent('docs/evidence/com10.md')]).exit, 0);
});
test('R4-L2: ops scripts, IDE config, root build entry points and governance docs are built-in forbidden even under broad allowed globs', () => {
  const r = baseRsv(); r.allowed_files = ['scripts/**', 'docs/**', '.vscode/**', '.devcontainer/**', 'src/**'];
  for (const p of ['scripts/ops/local-ci.sh', 'scripts/ops/other.js', '.vscode/tasks.json', '.devcontainer/devcontainer.json', 'docs/OWNER-PACKAGE-1.md', 'docs/EXTERNAL-AUDIT-AGENTS.md',
    'docs/COORDINATION.md', 'docs/AUTONOMOUS-STATE.json', 'docs/DECISIONS.md', 'docs/ROADMAP.md', 'docs/SESSION-ROTATION.md', 'docs/INTEGRATION-STATUS.md', 'docs/CLAUDE-OPERATIONS-REFERENCE.md', 'src/Directory.Build.props', 'global.json', '.editorconfig', 'nuget.config', 'package.json', 'package-lock.json']) {
    const x = diffWith(r, [ent(p)]); assert.equal(x.exit, 13, p); assert.ok(x.codes.includes('FILE_FORBIDDEN'), p);
  }
  assert.equal(diffWith(r, [ent('scripts/other/x.sh'), ent('docs/guide.md')]).exit, 0);
});
test('R4-L3: malformed existing_claims and non-string allowed_files of other reservations fail closed', () => {
  const r = mk({ status: 'RESERVED' }); const claim = { reservation_id: RID, fencing_token: 2, base_sha: BASE, worker_id: 'local-sdk-1', claimed_at: '2026-12-12T10:10:00Z' };
  const go = (over) => V('claim', { rsv: r, facts: withFacts(r, { claim, claim_server_time: claim.claimed_at, ...over }) });
  assert.equal(go({}).exit, 0);
  for (const ec of [[null], [5], ['x'], [{}], [{ reservation_id: 5 }]]) { const x = go({ existing_claims: ec }); assert.equal(x.exit, 3, JSON.stringify(ec)); }
  const other = { reservation_id: 'RSV-20261212T090000Z-cd34', branch: 'local/other', status: 'DONE' };
  for (const af of [[5], [null], ['a', 7]]) assert.equal(go({ active_reservations: [{ ...other, allowed_files: af }] }).exit, 3);
});
test('R4-L4: duplicate JSON keys at any depth are rejected (3), strings containing key-like text are fine', () => {
  const r = JSON.stringify(baseRsv());
  assert.throws(() => V('validate', { raw: r.replace('"status":"IN_PROGRESS"', '"status":"IN_PROGRESS","status":"DONE"') }), /duplicate key/);
  assert.throws(() => V('validate', { raw: r.replace('"cpu_share":2', '"cpu_share":2,"cpu_share":1') }), /duplicate key/);
  assert.equal(require('../local-sdk-verify.js').main(['validate', '--reservation', wf(r.replace('"status":"IN_PROGRESS"', '"status":"IN_PROGRESS","status":"DONE"'))]), 3);
  assert.ok(V('validate', { raw: r.replace('"acceptance":["registry equality"]', '"acceptance":["a\\",\\"status\\":1"]') }).exit, 0);
  assert.throws(() => L.parseJsonText('{"a":[{"b":1,"b":2}]}', 't'), L.InputError);
  assert.doesNotThrow(() => L.parseJsonText('{"a":{"b":1},"c":{"b":2},"d":[{"b":1},{"b":1}]}', 't'));
});
test('R4-L5: checkpoint before issued_at rejected (15); cumulative cost decrease detected when previous_cost given', () => {
  const r = baseRsv(); const cp = (o = {}) => ({ head: HEAD, time: '2026-12-12T10:50:00Z', cost: { tokens: 100, usd: 1 }, tests: 'ok', resources: { cpu_share: 1, ram_gib: 1, disk_gib: 1, pg_workers: 0, heavy_build_slot: false }, ...o });
  const go = (c, over = {}) => V('check-checkpoint', { rsv: r, now: '2026-12-12T11:00:00Z', facts: withFacts(r, { checkpoint: c, remote_head: HEAD, ...over }) });
  assert.equal(go(cp()).exit, 0);
  const x = go(cp({ time: '2026-12-12T09:59:59Z' })); assert.equal(x.exit, 15); assert.ok(x.codes.includes('CHECKPOINT_TIME_INVALID'));
  assert.equal(go(cp(), { previous_cost: { tokens: 50, usd: 0.5 } }).exit, 0);
  const d = go(cp(), { previous_cost: { tokens: 500, usd: 0.5 } }); assert.equal(d.exit, 15); assert.ok(d.codes.includes('COST_INVALID'));
  assert.equal(go(cp(), { previous_cost: { tokens: 'x' } }).exit, 3);
});
test('R4-L6: ** is recursive only as a whole segment', () => {
  assert.ok(L.matchGlob('src/**', 'src/a/b')); assert.ok(L.matchGlob('src/**/x.ts', 'src/x.ts')); assert.ok(L.matchGlob('src/**/x.ts', 'src/a/b/x.ts'));
  assert.ok(L.matchGlob('src/a**', 'src/ab')); assert.ok(!L.matchGlob('src/a**', 'src/ab/c')); assert.ok(!L.matchGlob('src/**a', 'src/x/a')); assert.ok(!L.matchGlob('src/a**/x', 'src/ab/c/x'));
});
test('R4-L7: obfuscated LOCAL-SYNC forms are ambiguity-rejected (14), strict line-start marker still fenced', () => {
  const r = baseRsv();
  const go = (body) => V('check-fence', { rsv: r, facts: withFacts(r, { comments: [{ id: 1, body }] }) });
  for (const b of ['[`LOCAL`-`SYNC`] checkpoint', 'done [LOCAL&#45;SYNC]', 'x [LOCAL&#x2d;SYNC]', 'done LOCAL<b></b>-SYNC', 'x [LОCAL-SYNC]', 'x [LOCAL‑SYNC] mid', 'x `LOCAL-SYNC`']) {
    const x = go(b); assert.equal(x.exit, 14, b); assert.ok(x.codes.includes('FENCE_AMBIGUOUS'), b);
  }
  assert.ok(go(`[LOCAL-SYNC] ok\nLocal-SDK-Fence: ${RID}:2`).exit === 0);
  assert.ok(go('[LOCAL-SYNC] no fence').codes.includes('FENCE_MISSING'));
  assert.equal(go('hello world').exit, 0);
});
test('R4-L8: git collector stderr is silenced (cosmetic hints)', () => {
  assert.ok(fs.readFileSync(path.join(__dirname, '..', 'local-sdk', 'broker', 'git-collect.js'), 'utf8').includes("stdio: ['ignore', 'pipe', 'ignore']"));
});

// ------------------------------------------------------------------ F-03: live status is a broker fact; attested bytes untouched
const ISSUED = () => mk({ status: 'RESERVED' });   // the attested, committed file: always RESERVED
const LIVE = (r, live, extra = {}) => V('verify-push', { rsv: r, facts: baseFacts(r, { live_status: live, ...extra }) });
test('F-03: attested RESERVED file + live status IN_PROGRESS (fact) passes; the attestation covers the ORIGINAL bytes', () => {
  const r = ISSUED(); const x = LIVE(r, 'IN_PROGRESS'); assert.equal(x.exit, 0, JSON.stringify(x.v.reasons)); assert.equal(x.v.facts.attested, true);
});
test('F-03: --live-status flag works like the fact', () => {
  const r = ISSUED(); const x = V('verify-push', { rsv: r, facts: baseFacts(r), args: ['--live-status', 'IN_PROGRESS'] }); assert.equal(x.exit, 0, JSON.stringify(x.v.reasons));
  const y = V('verify-push', { rsv: r, facts: baseFacts(r), args: ['--live-status', 'PAUSED'] }); assert.equal(y.exit, 12); assert.ok(y.codes.includes('STATUS_NOT_ACTIVE'));
});
test('F-03: live status mismatch (RESERVED, PAUSED, STALE, absent value types) is refused with STATUS_NOT_ACTIVE', () => {
  for (const live of ['RESERVED', 'PAUSED', 'STALE', 'REVIEW_REQUIRED', 'in_progress', '', 1, null, ['IN_PROGRESS']]) { const x = LIVE(ISSUED(), live); assert.equal(x.exit, 12, String(live)); assert.ok(x.codes.includes('STATUS_NOT_ACTIVE'), String(live)); }
});
test('F-03: hash mismatch is still refused when the live status is supplied (edited bytes never pass)', () => {
  const r = ISSUED(); const f = baseFacts(r, { live_status: 'IN_PROGRESS' }); f.issuer_attestation.file_sha256 = 'f'.repeat(64);
  const x = V('verify-push', { rsv: r, facts: f }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('ATTESTATION_HASH_MISMATCH'));
  // editing the status in the file to IN_PROGRESS (the old workaround) breaks the hash of the original bytes AND is refused as a non-issued status
  const orig = JSON.stringify(ISSUED()); const fo = baseFacts(ISSUED(), { live_status: 'IN_PROGRESS' }); const edited = ISSUED(); edited.status = 'IN_PROGRESS';
  const y = V('verify-push', { rsv: edited, raw: JSON.stringify(edited), facts: { ...fo, issuer_attestation: { ...fo.issuer_attestation, file_sha256: require('crypto').createHash('sha256').update(orig).digest('hex') } } });
  assert.equal(y.exit, 12); assert.ok(y.codes.includes('ATTESTATION_HASH_MISMATCH')); assert.ok(y.codes.includes('STATUS_NOT_ACTIVE'));
});
test('F-03: with a live status the attested file must still say RESERVED (an attested IN_PROGRESS copy is refused)', () => {
  const r = mk({ status: 'IN_PROGRESS' }); const x = LIVE(r, 'IN_PROGRESS'); assert.equal(x.exit, 12); assert.ok(x.codes.includes('STATUS_NOT_ACTIVE'));
});
test('F-03: without the live-status fact verify-push stays fail-closed on a RESERVED file (legacy rule unchanged)', () => {
  const r = ISSUED(); const x = V('verify-push', { rsv: r, facts: baseFacts(r) }); assert.equal(x.exit, 12); assert.ok(x.codes.includes('STATUS_NOT_ACTIVE'));
});
test('F-03: the verifier never writes or rewrites the reservation file (bytes unchanged after verify-push)', () => {
  const r = ISSUED(); const text = JSON.stringify(r); const f = wf(text); const before = require('crypto').createHash('sha256').update(fs.readFileSync(f)).digest('hex');
  const res = run(['verify-push', '--reservation', f, '--now', NOW, '--live-status', 'IN_PROGRESS', '--current-token', String(r.fencing_token), '--facts', wf(baseFacts(r))]);
  assert.equal(res.exit, 0, JSON.stringify(res.verdict.reasons)); assert.equal(require('crypto').createHash('sha256').update(fs.readFileSync(f)).digest('hex'), before);
});
