'use strict';
// Pure decision logic of the Local SDK delegation verifier. No network, no clock, no filesystem
// except the schema loader and the optional git collector. See docs/LOCAL-SDK-VERIFIER-CONTRACT.md.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const SKEW_SEC = 120;
const PUSH_QUIET_SEC = 600;
const MAX_JSON_BYTES = 1024 * 1024;
const CHECKPOINT_GRACE_SEC = 60;
const COORD_BRANCH = 'local-sdk-coordination';
const SCHEMA_PATH = path.join(__dirname, '..', '..', '..', 'docs', 'local-sdk', 'reservation.schema.json');

// reason code -> exit code. Unknown codes map to 3 (fail closed).
const EXIT = {
  SCHEMA_INVALID: 10, SEMANTIC_INVALID: 10, GLOB_INVALID: 10, STATUS_NOT_ACTIVE: 12,
  EXPIRED: 11, CLAIM_LATE: 11, CLAIM_TIME_INVALID: 11,
  ATTESTATION_MISSING: 12, ATTESTATION_INVALID: 12, ATTESTATION_UNSIGNED: 12, ATTESTATION_HASH_MISMATCH: 12,
  ENFORCEMENT_INVALID: 12, LOCK_MISMATCH: 12, LOCK_NOT_ACTIVE: 12, CLAIM_MISMATCH: 12, DOUBLE_CLAIM: 12, RESERVATION_OVERLAP: 12,
  FILE_FORBIDDEN: 13, BRANCH_MISMATCH: 13, FILE_NOT_ALLOWED: 13, PATH_UNSAFE: 13, DELETION_NOT_ALLOWED: 13, MODE_VIOLATION: 13,
  SYMLINK_OR_SUBMODULE: 13, BASE_MISMATCH: 13, BASE_NOT_ANCESTOR: 13, HEAD_MISMATCH: 13, TYPE_CHANGE: 13,
  STALE_WORKER: 14, FENCE_MISSING: 14, FENCE_FUTURE: 14, FENCE_AMBIGUOUS: 14, FENCE_RESERVATION_MISMATCH: 14, FENCE_UNVERIFIABLE: 14,
  CHECKPOINT_HEAD_MISMATCH: 15, CHECKPOINT_LATE: 15, CHECKPOINT_STALE: 15, CHECKPOINT_INVALID: 15,
  CHECKPOINT_TIME_INVALID: 15, COST_INVALID: 15,
  RECLAIM_NOT_ALLOWED: 16,
  RESOURCE_EXCEEDED: 17,
  MISSING_FACTS: 3, INPUT_INVALID: 3, INTERNAL: 3,
};
const PRIORITY = [10, 12, 11, 14, 13, 15, 17, 16];

const R = (code, detail) => ({ code, detail: String(detail === undefined ? '' : detail) });

// ---------------------------------------------------------------- input
// Windows PowerShell 5.1 (`Set-Content -Encoding UTF8`, `Out-File`, `>`) and old editors write a UTF-8 BOM or UTF-16 with BOM. Accepted formats: UTF-8 (plain or BOM), UTF-16 LE/BE WITH BOM. Nothing else is guessed;
// invalid content still fails in the caller's own parser (fail closed). ONE helper for every text/JSON file that may originate on Windows.
function decodeTextTolerant(buf) {
  if (!Buffer.isBuffer(buf)) throw new InputError('not a buffer');
  if (buf.length >= 2 && buf[0] === 0xff && buf[1] === 0xfe) return buf.subarray(2, 2 + ((buf.length - 2) & ~1)).toString('utf16le');
  if (buf.length >= 2 && buf[0] === 0xfe && buf[1] === 0xff) { const b = Buffer.from(buf.subarray(2, 2 + ((buf.length - 2) & ~1))); b.swap16(); return b.toString('utf16le'); }
  const t = buf.toString('utf8');
  return t.charCodeAt(0) === 0xfeff ? t.slice(1) : t;
}
const readTextFileTolerant = (file) => decodeTextTolerant(fs.readFileSync(file));
const stripBom = (text) => (typeof text === 'string' && text.charCodeAt(0) === 0xfeff ? text.slice(1) : text);

function parseJsonText(text, label) {
  if (typeof text !== 'string') throw new InputError(`${label}: not text`);
  text = stripBom(text);
  if (Buffer.byteLength(text) > MAX_JSON_BYTES) throw new InputError(`${label}: larger than ${MAX_JSON_BYTES} bytes`);
  let v;
  try { v = JSON.parse(text); } catch (e) { throw new InputError(`${label}: invalid JSON`); }
  if (v === null || typeof v !== 'object' || Array.isArray(v)) throw new InputError(`${label}: top level must be an object`);
  rejectProtoKeys(v, label);
  rejectDuplicateKeys(text, label);
  return v;
}
// L4: JSON.parse keeps the last duplicate key; a first-wins reader (Cloud/Console tooling) would see a different scope. Rejected at any depth.
// The text is already known to be valid JSON, so this is a small tokenizer pass over it.
function rejectDuplicateKeys(text, label) {
  const stack = []; // per container: Set of keys (object) or null (array)
  let expectKey = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (c === '"') {
      let j = i + 1;
      while (text[j] !== '"') j += text[j] === '\\' ? 2 : 1;
      const top = stack[stack.length - 1];
      if (top && expectKey) {
        const key = JSON.parse(text.slice(i, j + 1));
        if (top.has(key)) throw new InputError(`${label}: duplicate key ${JSON.stringify(key)}`);
        top.add(key); expectKey = false;
      }
      i = j;
    } else if (c === '{') { stack.push(new Set()); expectKey = true; }
    else if (c === '[') { stack.push(null); expectKey = false; }
    else if (c === '}' || c === ']') { stack.pop(); expectKey = false; }
    else if (c === ',') { const top = stack[stack.length - 1]; expectKey = top instanceof Set; }
  }
}
class InputError extends Error {}
// Keys named like Object.prototype members are never legitimate input (L1): rejected at any depth, fail closed (exit 3).
const PROTO_KEYS = new Set(['__proto__', 'constructor', 'prototype']);
function rejectProtoKeys(root, label) {
  const stack = [root];
  while (stack.length) {
    const v = stack.pop();
    if (v === null || typeof v !== 'object') continue;
    if (Array.isArray(v)) { for (const x of v) stack.push(x); continue; }
    for (const k of Object.keys(v)) { if (PROTO_KEYS.has(k)) throw new InputError(`${label}: forbidden key ${k}`); stack.push(v[k]); }
  }
}

// ---------------------------------------------------------------- time
const TS_RE = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/;
function ts(s) {
  if (typeof s !== 'string' || !TS_RE.test(s)) return NaN;
  const ms = Date.parse(s);
  if (Number.isNaN(ms)) return NaN;
  if (new Date(ms).toISOString().slice(0, 19) + 'Z' !== s) return NaN; // rejects 2026-02-30 etc.
  return ms;
}

// ---------------------------------------------------------------- mini JSON Schema (subset used by the schema file)
function loadSchema() { return JSON.parse(fs.readFileSync(SCHEMA_PATH, 'utf8')); }
function checkSchema(value, schema, at, errs) {
  if (schema.const !== undefined && value !== schema.const) { errs.push(`${at}: must equal ${JSON.stringify(schema.const)}`); return; }
  if (schema.enum && !schema.enum.includes(value)) { errs.push(`${at}: not in enum`); return; }
  const t = schema.type;
  if (t) {
    const ok = t === 'object' ? (value !== null && typeof value === 'object' && !Array.isArray(value))
      : t === 'array' ? Array.isArray(value)
      : t === 'string' ? typeof value === 'string'
      : t === 'boolean' ? typeof value === 'boolean'
      : t === 'integer' ? (typeof value === 'number' && Number.isInteger(value))
      : t === 'number' ? (typeof value === 'number' && Number.isFinite(value)) : false;
    if (!ok) { errs.push(`${at}: expected ${t}`); return; }
  }
  if (typeof value === 'string') {
    if (schema.minLength !== undefined && value.length < schema.minLength) errs.push(`${at}: too short`);
    if (schema.maxLength !== undefined && value.length > schema.maxLength) errs.push(`${at}: too long`);
    if (schema.pattern && !new RegExp(schema.pattern).test(value)) errs.push(`${at}: pattern mismatch`);
  }
  if (typeof value === 'number') {
    if (schema.minimum !== undefined && value < schema.minimum) errs.push(`${at}: below minimum`);
    if (schema.maximum !== undefined && value > schema.maximum) errs.push(`${at}: above maximum`);
  }
  if (Array.isArray(value)) {
    if (schema.minItems !== undefined && value.length < schema.minItems) errs.push(`${at}: too few items`);
    if (schema.maxItems !== undefined && value.length > schema.maxItems) errs.push(`${at}: too many items`);
    if (schema.items) value.forEach((v, i) => checkSchema(v, schema.items, `${at}[${i}]`, errs));
  }
  if (t === 'object') {
    for (const k of schema.required || []) if (!Object.prototype.hasOwnProperty.call(value, k)) errs.push(`${at}.${k}: required`);
    const props = schema.properties || {};
    for (const k of Object.keys(value)) {
      if (Object.prototype.hasOwnProperty.call(props, k)) checkSchema(value[k], props[k], `${at}.${k}`, errs);
      else if (schema.additionalProperties === false) errs.push(`${at}.${k}: unknown property`);
    }
  }
}

// ---------------------------------------------------------------- globs and paths
const BUILTIN_FORBIDDEN = [
  '.github/**', '**/.github/**', 'tools/verify/**', '**/CLAUDE.md', '**/AGENTS.md', '.claude/**', '**/.claude/**', '.codex/**', '**/.codex/**',
  'docs/review-records/**', 'docs/COORDINATION.md', 'docs/INTEGRATION-STATUS.md', 'docs/SESSION-ROTATION.md', 'docs/CLAUDE-OPERATIONS-REFERENCE.md',
  'docs/DECISIONS.md', 'docs/ROADMAP.md', 'docs/AUTONOMOUS-*', 'docs/LOCAL-SDK*', 'docs/local-sdk/**',
  'scripts/ops/local-sdk-verify.js', 'scripts/ops/local-sdk/**', 'scripts/session/**', 'scripts/test-pg/**',
  '**/migrations/**', '**/Migrations/**', '**/DataMigration/**', '**/*.sql',
  '**/.git*', '**/.git*/**', '**/.husky/**', '**/.env*',
  // agent-instruction and tool-config analogues (N2) and the verifier's own test (N7)
  '**/CLAUDE.local.md', '**/AGENTS.override.md', '**/.mcp.json', '**/*.local.md',
  'scripts/ops/tests/local-sdk-verify.test.js',
  // round 4 (L2): every ops script (local-ci.sh etc.), auto-run IDE and dev-container config, root build/CI entry points, governance documents
  'scripts/ops/**', '**/.vscode/**', '**/.devcontainer/**', 'package.json', 'package-lock.json', '**/nuget.config', '**/Directory.Build.*', '**/global.json', '**/.editorconfig',
  'docs/OWNER-PACKAGE*', 'docs/EXTERNAL-AUDIT-AGENTS.md', 'docs/DESIGN-FIDELITY-DOD.md', 'docs/UI-UX-DESIGN-SPECIFICATION*', 'docs/VISUAL-LOCALIZATION-QA.md', 'docs/LOCAL-CI-PARITY.md',
];
const GLOB_CHARS = /^[A-Za-z0-9._/*?@+-]+$/;
function validGlob(g, isAllowed) {
  if (typeof g !== 'string' || g.length === 0 || g.length > 200) return 'bad length';
  if (!GLOB_CHARS.test(g)) return 'illegal characters';
  if (g.startsWith('/') || g.includes('//') || g.endsWith('/')) return 'bad slash';
  if (g.includes('***')) return 'bad wildcard';
  const segs = g.split('/');
  if (segs.some((s) => s === '.' || s === '..')) return 'dot segment';
  if (isAllowed && /[*?]/.test(segs[0])) return 'allowed glob must start with a literal directory or file name';
  if (isAllowed && segs.length === 1 && /[*?]/.test(g)) return 'allowed glob must not be a top-level wildcard';
  return null;
}
function globToRegex(g) {
  let re = '';
  for (let i = 0; i < g.length; i++) {
    const c = g[i];
    if (c === '*') {
      // L6: `**` is recursive only as a WHOLE path segment; inside a segment (src/a**) each * is a single-segment wildcard.
      const segStart = i === 0 || g[i - 1] === '/';
      if (g[i + 1] === '*' && segStart && (i + 2 === g.length || g[i + 2] === '/')) {
        if (g[i + 2] === '/') { re += '(?:.*/)?'; i += 2; } else { re += '.*'; i += 1; }
      } else re += '[^/]*';
    } else if (c === '?') re += '[^/]';
    else re += c.replace(/[.+^${}()|[\]\\@-]/g, '\\$&');
  }
  return new RegExp('^' + re + '$');
}
const matchGlob = (g, p) => globToRegex(g).test(p);

function unsafePath(p) {
  if (typeof p !== 'string' || p.length === 0 || p.length > 400) return 'empty or too long';
  if (/[^\x20-\x7e]/.test(p)) return 'non-ASCII or control character';
  if (p.includes('\\')) return 'backslash';
  if (p.startsWith('/') || /^[A-Za-z]:/.test(p)) return 'absolute path';
  if (p.endsWith('/')) return 'trailing slash';
  const segs = p.split('/');
  for (const s of segs) {
    if (s === '' || s === '.' || s === '..') return 'empty, dot or traversal segment';
    if (s.toLowerCase() === '.git') return '.git segment';
    if (/[. ]$/.test(s)) return 'trailing dot or space (Windows alias)';
    if (/~\d/.test(s)) return 'short-name alias';
    if (s.includes(':')) return 'colon (stream or drive)';
    if (/[*?<>|"]/.test(s)) return 'Windows-illegal character';
    if (/^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])$/i.test(s.split('.')[0].replace(/[. ]+$/, ''))) return 'Windows reserved device name';
  }
  return null;
}

// ---------------------------------------------------------------- validation
function validateReservation(rsv, now, opts = {}) {
  const reasons = [];
  const errs = [];
  checkSchema(rsv, loadSchema(), '$', errs);
  if (errs.length) { reasons.push(...errs.slice(0, 20).map((e) => R('SCHEMA_INVALID', e))); return reasons; }
  const iss = ts(rsv.issued_at); const cd = ts(rsv.claim_deadline); const ex = ts(rsv.expires_at);
  if ([iss, cd, ex].some(Number.isNaN)) { reasons.push(R('SEMANTIC_INVALID', 'timestamp is not a real UTC calendar time')); return reasons; }
  if (!(iss < cd)) reasons.push(R('SEMANTIC_INVALID', 'claim_deadline must be after issued_at'));
  if (!(cd < ex)) reasons.push(R('SEMANTIC_INVALID', 'expires_at must be after claim_deadline'));
  if (ex - iss > 7 * 86400000) reasons.push(R('SEMANTIC_INVALID', 'reservation longer than 7 days'));
  if (rsv.stale_after_min <= rsv.checkpoint_interval_min) reasons.push(R('SEMANTIC_INVALID', 'stale_after_min must exceed checkpoint_interval_min'));
  if (/^0+$/.test(rsv.base_sha)) reasons.push(R('SEMANTIC_INVALID', 'base_sha is all zeros'));
  if (rsv.reservation_id.slice(4, 19) !== rsv.issued_at.replace(/[-:]/g, '').slice(0, 15)) reasons.push(R('SEMANTIC_INVALID', 'reservation_id timestamp differs from issued_at'));
  rsv.allowed_files.forEach((g) => { const e = validGlob(g, true); if (e) reasons.push(R('GLOB_INVALID', `allowed_files ${JSON.stringify(g)}: ${e}`)); });
  rsv.forbidden.forEach((g) => { const e = validGlob(g, false); if (e) reasons.push(R('GLOB_INVALID', `forbidden ${JSON.stringify(g)}: ${e}`)); });
  const r = rsv.resources;
  if (r.heavy_build_slot === false && r.cpu_share === 0) reasons.push(R('SEMANTIC_INVALID', 'cpu_share 0'));
  if (r.pg_workers > 0 && r.ram_gib < 4) reasons.push(R('SEMANTIC_INVALID', 'pg_workers > 0 needs ram_gib >= 4'));
  if (new Set(rsv.allowed_files).size !== rsv.allowed_files.length) reasons.push(R('SEMANTIC_INVALID', 'duplicate allowed_files'));
  if (now > ex && !opts.allowExpired) reasons.push(R('EXPIRED', `now ${new Date(now).toISOString()} is after expires_at ${rsv.expires_at}`));
  return reasons;
}
const activeStatus = (rsv, allowed) => (allowed.includes(rsv.status) ? [] : [R('STATUS_NOT_ACTIVE', `status ${rsv.status}`)]);

function checkAttestation(rsv, rawBytes, facts, cloudLogin) {
  const a = facts && facts.issuer_attestation;
  const out = [];
  if (!a || typeof a !== 'object') return [R('ATTESTATION_MISSING', 'issuer_attestation facts block absent; a trailer or comment is never authorization')];
  if (typeof cloudLogin !== 'string' || !cloudLogin) return [R('ATTESTATION_MISSING', 'expected Cloud lead login not supplied (--cloud-login or facts.expected_cloud_login)')];
  if (a.author_login !== cloudLogin) out.push(R('ATTESTATION_INVALID', 'reservation author is not the Cloud lead identity'));
  if (typeof a.commit_sha !== 'string' || !/^[0-9a-f]{40}$/.test(a.commit_sha)) out.push(R('ATTESTATION_INVALID', 'commit_sha is not 40 hex'));
  if (a.branch !== COORD_BRANCH) out.push(R('ATTESTATION_INVALID', `reservation file not on branch ${COORD_BRANCH}`));
  if (typeof a.file_sha256 !== 'string' || !/^[0-9a-f]{64}$/.test(a.file_sha256)) out.push(R('ATTESTATION_INVALID', 'file_sha256 missing'));
  else if (rawBytes !== undefined && sha256(rawBytes) !== a.file_sha256) out.push(R('ATTESTATION_HASH_MISMATCH', 'reservation bytes differ from the attested file'));
  const enf = facts.enforcement || {};
  if (a.signature_verified !== true && enf.mode !== 'detection_only') out.push(R('ATTESTATION_UNSIGNED', 'signature not verified and enforcement mode is not declared detection_only'));
  if (out.length === 0 && rsv && rsv.reservation_id && a.reservation_id !== undefined && a.reservation_id !== rsv.reservation_id) out.push(R('ATTESTATION_INVALID', 'attestation reservation_id differs'));
  return out;
}
const sha256 = (b) => crypto.createHash('sha256').update(b).digest('hex');

// Enforcement declaration: A (server-enforced) can only be declared, never proven here.
function enforcementFacts(facts, cloudLogin) {
  const e = facts && facts.enforcement;
  if (!e || typeof e !== 'object') return { reasons: [R('MISSING_FACTS', 'enforcement block absent')], effective: 'UNKNOWN' };
  if (e.mode === 'detection_only') return { reasons: [], effective: 'B_detection_only' };
  if (e.mode !== 'server_enforced') return { reasons: [R('ENFORCEMENT_INVALID', 'enforcement.mode must be server_enforced or detection_only')], effective: 'UNKNOWN' };
  const bad = [];
  if (typeof e.worker_login !== 'string' || !e.worker_login || e.worker_login === cloudLogin) bad.push('worker_login must be a separate identity from the Cloud lead');
  if (e.ruleset_branch_prefix !== 'local/') bad.push('ruleset_branch_prefix must be local/');
  if (e.worker_can_push_protected !== false) bad.push('worker_can_push_protected must be false');
  if (e.workflow_scope !== false) bad.push('workflow_scope must be false');
  if (e.required_status !== true) bad.push('required_status must be true');
  if (bad.length) return { reasons: bad.map((b) => R('ENFORCEMENT_INVALID', b)), effective: 'UNKNOWN' };
  return { reasons: [], effective: 'A_declared_unverified' };
}

// ---------------------------------------------------------------- claim
const TERMINAL_STATUS = ['AVAILABLE', 'DONE', 'CANCELLED', 'CANCELED', 'EXPIRED', 'RELEASED', 'MERGED', 'CLOSED', 'ABANDONED'];
const rangeOverlap = (a, b) => { const lit = (g) => g.split(/[*?]/)[0].toLowerCase(); const pa = lit(a); const pb = lit(b); return pa.startsWith(pb) || pb.startsWith(pa); };
function checkClaim(rsv, claim, facts, now) {
  const out = [];
  if (!claim || typeof claim !== 'object') return [R('MISSING_FACTS', 'claim acknowledgement absent')];
  for (const k of ['reservation_id', 'fencing_token', 'base_sha', 'worker_id', 'claimed_at']) if (claim[k] === undefined) out.push(R('MISSING_FACTS', `claim.${k} absent`));
  if (out.length) return out;
  // The claim time is the SERVER timestamp of the claim comment (REST created_at), supplied by Cloud/Console as facts.claim_server_time.
  // The worker-written claim.claimed_at is never trusted for the deadline (M2).
  const srv = facts && facts.claim_server_time;
  if (srv === undefined) out.push(R('MISSING_FACTS', 'claim_server_time (server timestamp of the claim comment) absent'));
  if (rsv.status !== 'RESERVED') out.push(R(rsv.status === 'IN_PROGRESS' ? 'DOUBLE_CLAIM' : 'STATUS_NOT_ACTIVE', `reservation status ${rsv.status}`));
  const prior = (facts && Array.isArray(facts.existing_claims)) ? facts.existing_claims : null;
  if (prior === null) out.push(R('MISSING_FACTS', 'existing_claims list absent (needed to detect a double claim)'));
  else if (prior.some((c) => !c || typeof c !== 'object' || Array.isArray(c) || typeof c.reservation_id !== 'string')) out.push(R('MISSING_FACTS', 'malformed existing_claims entry'));
  else if (prior.some((c) => c.reservation_id === rsv.reservation_id)) out.push(R('DOUBLE_CLAIM', 'a claim for this reservation already exists'));
  const act = facts && Array.isArray(facts.active_reservations) ? facts.active_reservations : null;
  if (act === null) out.push(R('MISSING_FACTS', 'active_reservations list absent (needed to detect overlapping reservations)'));
  else {
    for (const o of act) {
      if (!o || typeof o !== 'object' || typeof o.reservation_id !== 'string' || typeof o.branch !== 'string' || !Array.isArray(o.allowed_files) || o.allowed_files.some((g) => typeof g !== 'string')) { out.push(R('MISSING_FACTS', 'malformed active_reservations entry')); continue; }
      if (o.reservation_id === rsv.reservation_id) continue;
      // N4: every non-terminal status (PAUSED, STALE, REVIEW_REQUIRED, unknown, any case) still holds its branch and files.
      // R3: a missing or non-string status is unknown and therefore holds (fail closed); only a known terminal string releases.
      if (typeof o.status === 'string' && TERMINAL_STATUS.includes(o.status.trim().toUpperCase())) continue;
      if (o.branch.toLowerCase() === rsv.branch.toLowerCase()) out.push(R('RESERVATION_OVERLAP', `branch ${rsv.branch} held by ${o.reservation_id}`));
      else if (o.allowed_files.some((g) => typeof g === 'string' && rsv.allowed_files.some((h) => rangeOverlap(g, h)))) out.push(R('RESERVATION_OVERLAP', `allowed_files overlap with ${o.reservation_id}`));
    }
  }
  if (claim.reservation_id !== rsv.reservation_id) out.push(R('CLAIM_MISMATCH', 'reservation_id'));
  if (claim.base_sha !== rsv.base_sha) out.push(R('CLAIM_MISMATCH', 'base_sha'));
  if (claim.worker_id !== rsv.worker_id) out.push(R('CLAIM_MISMATCH', 'worker_id'));
  if (claim.task_id !== undefined && claim.task_id !== rsv.task_id) out.push(R('CLAIM_MISMATCH', 'task_id'));
  if (!Number.isInteger(claim.fencing_token)) out.push(R('CLAIM_MISMATCH', 'fencing_token not an integer'));
  else if (claim.fencing_token < rsv.fencing_token) out.push(R('STALE_WORKER', `claim token ${claim.fencing_token} < ${rsv.fencing_token}`));
  else if (claim.fencing_token > rsv.fencing_token) out.push(R('CLAIM_MISMATCH', 'fencing_token higher than issued'));
  if (Number.isNaN(ts(claim.claimed_at))) out.push(R('CLAIM_TIME_INVALID', 'claimed_at not a UTC time'));
  if (srv !== undefined) {
    const at = ts(srv);
    if (Number.isNaN(at)) out.push(R('CLAIM_TIME_INVALID', 'claim_server_time not a UTC time'));
    else {
      if (at > ts(rsv.claim_deadline)) out.push(R('CLAIM_LATE', `claim server time ${srv} after claim_deadline ${rsv.claim_deadline}`));
      if (at < ts(rsv.issued_at) - SKEW_SEC * 1000) out.push(R('CLAIM_TIME_INVALID', 'claim server time before issued_at'));
      if (at > now + SKEW_SEC * 1000) out.push(R('CLAIM_TIME_INVALID', 'claim server time in the future'));
      if (at > ts(rsv.expires_at)) out.push(R('EXPIRED', 'claimed after expiry'));
      const w = ts(claim.claimed_at);
      if (!Number.isNaN(w) && Math.abs(w - at) > SKEW_SEC * 1000) out.push(R('CLAIM_TIME_INVALID', 'worker claimed_at differs from the server claim time'));
    }
  }
  return out;
}

// ---------------------------------------------------------------- diff
function parseRawDiffZ(buf) {
  // `git diff --raw -z`: ":om nm osha nsha S\0path\0" or ":om nm osha nsha S<score>\0old\0new\0"
  const parts = buf.split('\0');
  const entries = [];
  for (let i = 0; i < parts.length;) {
    const h = parts[i];
    if (h === '') { i++; continue; }
    const m = /^:(\d{6}) (\d{6}) [0-9a-f]+ [0-9a-f]+ ([ACDMRTUX])\d*$/.exec(h);
    if (!m) throw new InputError('unparseable git raw diff header');
    const st = m[3];
    if (st === 'R' || st === 'C') { entries.push({ status: st, mode_old: m[1], mode_new: m[2], old_path: parts[i + 1], path: parts[i + 2] }); i += 3; }
    else { entries.push({ status: st, mode_old: m[1], mode_new: m[2], path: parts[i + 1] }); i += 2; }
  }
  return entries;
}
function pathVerdict(p, rsv, forb, kind) {
  const out = [];
  const bad = unsafePath(p);
  if (bad) return [R('PATH_UNSAFE', `${JSON.stringify(p)}: ${bad}`)];
  const low = p.toLowerCase();
  if (forb.some((g) => matchGlob(g.toLowerCase(), low))) out.push(R('FILE_FORBIDDEN', `${p} (${kind})`));
  // forbidden always wins: allowed is evaluated for the report only when not forbidden
  else if (!rsv.allowed_files.some((g) => matchGlob(g, p))) out.push(R('FILE_NOT_ALLOWED', `${p} (${kind})`));
  return out;
}
function checkDiff(rsv, git, branch) {
  const out = [];
  // M2: the diff must be of the reserved branch. The branch name is a server-supplied fact (never from the worker); missing = fail closed.
  if (typeof branch !== 'string' || !branch) out.push(R('MISSING_FACTS', 'branch fact absent (--branch or facts.branch): the diff cannot be bound to the reservation branch'));
  else if (branch.toLowerCase() !== rsv.branch.toLowerCase()) out.push(R('BRANCH_MISMATCH', `verified branch ${JSON.stringify(branch)} differs from reservation branch ${rsv.branch}`));
  if (!git || typeof git !== 'object' || !Array.isArray(git.entries)) return [R('MISSING_FACTS', 'git.entries absent')];
  if (git.base_sha !== rsv.base_sha) out.push(R('BASE_MISMATCH', 'git facts base differs from reservation'));
  if (git.base_is_ancestor !== true) out.push(R('BASE_NOT_ANCESTOR', 'base_sha is not an ancestor of head'));
  if (typeof git.head_sha !== 'string' || !/^[0-9a-f]{40}$/.test(git.head_sha)) out.push(R('MISSING_FACTS', 'git.head_sha not 40 hex'));
  const forb = BUILTIN_FORBIDDEN.concat(rsv.forbidden);
  for (const e of git.entries) {
    if (!e || typeof e !== 'object' || typeof e.path !== 'string' || typeof e.status !== 'string') { out.push(R('MISSING_FACTS', 'malformed diff entry')); continue; }
    const st = e.status;
    for (const m of [e.mode_old, e.mode_new]) {
      if (m === '120000') out.push(R('SYMLINK_OR_SUBMODULE', `${e.path}: symlink`));
      if (m === '160000') out.push(R('SYMLINK_OR_SUBMODULE', `${e.path}: submodule`));
    }
    if (!['A', 'M', 'D', 'R', 'C', 'T', 'U', 'X'].includes(st)) { out.push(R('TYPE_CHANGE', `${e.path}: unknown diff status ${JSON.stringify(st)}`)); continue; }
    if (st === 'T') out.push(R('TYPE_CHANGE', e.path));
    else if (st === 'U' || st === 'X') out.push(R('TYPE_CHANGE', `${e.path}: unmerged/unknown status ${st}`));
    else if (st === 'M' && e.mode_old !== e.mode_new) out.push(R('MODE_VIOLATION', `${e.path}: ${e.mode_old}->${e.mode_new}`));
    else if (st === 'A' && e.mode_new !== '100644') out.push(R('MODE_VIOLATION', `${e.path}: new file mode ${e.mode_new}`));
    else if ((st === 'R' || st === 'C') && (e.mode_new !== '100644' || e.mode_old !== '100644')) out.push(R('MODE_VIOLATION', `${e.path}: ${st} mode ${e.mode_old}->${e.mode_new}`));
    else if (st === 'M' && !['100644'].includes(e.mode_new)) out.push(R('MODE_VIOLATION', `${e.path}: mode ${e.mode_new}`));
    if (st === 'D' && rsv.allow_deletions !== true) out.push(R('DELETION_NOT_ALLOWED', e.path));
    if (st === 'R') {
      if (typeof e.old_path !== 'string') { out.push(R('MISSING_FACTS', 'rename without old_path')); continue; }
      out.push(...pathVerdict(e.old_path, rsv, forb, 'rename source'));
      if (rsv.allow_deletions !== true) out.push(R('DELETION_NOT_ALLOWED', `${e.old_path} (rename removes it)`));
    }
    if (st === 'C') {
      if (typeof e.old_path !== 'string') { out.push(R('MISSING_FACTS', 'copy without old_path')); continue; }
      out.push(...pathVerdict(e.old_path, rsv, forb, 'copy source'));
    }
    out.push(...pathVerdict(e.path, rsv, forb, st === 'D' ? 'deletion' : 'target'));
  }
  // case-folding collision between two entries (a/B and a/b in one change) is ambiguous on Windows/macOS
  const seen = new Map();
  for (const e of git.entries) if (e && typeof e.path === 'string') {
    const k = e.path.toLowerCase();
    if (seen.has(k) && seen.get(k) !== e.path) out.push(R('PATH_UNSAFE', `case-folding collision ${e.path} / ${seen.get(k)}`));
    seen.set(k, e.path);
  }
  return out;
}

// ---------------------------------------------------------------- fencing
const FENCE_RE = /^[ \t]*Local-SDK-Fence:[ \t]*(RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}):([0-9]{1,7})[ \t]*$/;
function fenceOf(text) {
  const found = [];
  for (const line of String(text).split(/\r?\n/)) {
    if (/^\s*local-sdk-fence:/i.test(line)) { const m = FENCE_RE.exec(line); found.push(m ? { rid: m[1], token: Number(m[2]) } : { bad: true }); }
  }
  return found;
}
function fenceCheck(rsv, label, text) {
  const f = fenceOf(text);
  if (f.length === 0) return [R('FENCE_MISSING', label)];
  if (f.length > 1 || f[0].bad) return [R('FENCE_AMBIGUOUS', `${label}: ${f.length} fence lines or malformed`)];
  if (f[0].rid !== rsv.reservation_id) return [R('FENCE_RESERVATION_MISMATCH', label)];
  // M1: every fence must equal the reservation's own token exactly (lower = stale, higher = future).
  if (f[0].token < rsv.fencing_token) return [R('STALE_WORKER', `${label}: token ${f[0].token} < reservation token ${rsv.fencing_token}`)];
  if (f[0].token > rsv.fencing_token) return [R('FENCE_FUTURE', `${label}: token ${f[0].token} > reservation token ${rsv.fencing_token}`)];
  return [];
}
const HOMOGLYPH = { '\u0430': 'a', '\u0435': 'e', '\u043e': 'o', '\u0441': 'c', '\u0455': 's', '\u0456': 'i', '\u0443': 'y', '\u0445': 'x', '\u03bf': 'o', '\u03b9': 'i', '`': '',
  '\u0410': 'A', '\u0415': 'E', '\u041e': 'O', '\u0421': 'C', '\u0405': 'S', '\u0406': 'I', '\u041a': 'K', '\u041c': 'M', '\u039f': 'O', '\u0399': 'I', '\u039a': 'K' };
const safeCp = (n) => { try { return String.fromCodePoint(n); } catch (e) { return '-'; } };
function syncMarker(body) {
  const norm = String(body).normalize('NFKC').replace(/[­͏؜ᅟᅠ឴឵᠋-᠎​-‏‪-‮⁠-⁯ㅤ︀-️﻿ﾠ]/g, '')
    .replace(/[‐-―−﹘﹣－]/g, '-');
  // L7: obfuscations that a renderer shows as LOCAL-SYNC (code spans, HTML tags and entities mid-line, Cyrillic/Greek homoglyphs) are
  // folded into a LOOSE copy used only for the any-position ambiguity test; they are rejected (FENCE_AMBIGUOUS), never treated as a marker.
  const loose = norm.replace(/<[^>]*>/g, '').replace(/&#x([0-9a-f]{1,6});/gi, (m, h) => safeCp(parseInt(h, 16))).replace(/&#(\d{1,7});/g, (m, d) => safeCp(Number(d)))
    .replace(/&[a-z]{2,10};/gi, '-').replace(/[`\u0430\u0435\u043e\u0441\u0455\u0456\u0443\u0445\u03bf\u03b9\u0455]/g, (ch) => HOMOGLYPH[ch] || '').replace(/[\u0410\u0415\u041e\u0421\u0405\u0406\u041a\u041c\u039f\u0399\u039a]/g, (ch) => HOMOGLYPH[ch] || '');
  let any = /local[\s\-_.*\\]*sync/i.test(norm) || /local[\s\-_.*\\]*sync/i.test(loose);
  for (const line of norm.split(/[\r\n\u2028\u2029\u0085]+/)) {
    let l = line.replace(/<[^>]*>/g, '').replace(/&nbsp;|&#160;/gi, ' ').replace(/\\/g, '');
    l = l.replace(/^(?:[\s>*_`~#+\-|:]|\d+[.)]|[a-z][.)](?=\s))+/i, '');
    if (/^\[\s*LOCAL-SYNC\s*\]/i.test(l)) return 'fence';
  }
  return any ? 'unparsable' : 'none';
}
function checkFence(rsv, facts, currentToken) {
  const out = [];
  // Fail closed (M1): the live token must be supplied by Cloud/Console; the reservation's own token is never assumed to be live.
  if (currentToken === undefined) return [R('FENCE_UNVERIFIABLE', 'live fencing token not supplied (--current-token); staleness cannot be checked')];
  const current = currentToken;
  if (!Number.isInteger(current) || current < 1) return [R('INPUT_INVALID', 'current token invalid')];
  // M1: tokens only grow and the reservation is issued with the live token, so live < reservation is an inconsistent state: fail closed.
  if (current < rsv.fencing_token) return [R('FENCE_UNVERIFIABLE', `live token ${current} < reservation token ${rsv.fencing_token}: inconsistent token facts`)];
  const commits = facts && facts.commits; const comments = facts && facts.comments;
  if (!Array.isArray(commits)) return [R('MISSING_FACTS', 'commits list absent')];
  if (!Array.isArray(comments)) return [R('MISSING_FACTS', 'comments list absent')];
  if (commits.length === 0 && facts.git && Array.isArray(facts.git.entries) && facts.git.entries.length > 0) out.push(R('FENCE_UNVERIFIABLE', 'diff has changes but the commit list is empty'));
  for (const c of commits) {
    if (!c || typeof c.sha !== 'string' || typeof c.message !== 'string') { out.push(R('MISSING_FACTS', 'malformed commit fact')); continue; }
    out.push(...fenceCheck(rsv, `commit ${c.sha.slice(0, 12)}`, c.message));
  }
  for (const c of comments) {
    if (!c || typeof c.body !== 'string') { out.push(R('MISSING_FACTS', 'malformed comment fact')); continue; }
    // N5/R2: normalise (NFKC, zero-width, Unicode hyphens), strip a broad prefix set (quotes, emphasis, lists, numbering, tables, HTML, escapes);
    // a marker at the start of ANY line is fenced. LOCAL-SYNC anywhere else in the comment is unparsable and REJECTED (never ignored).
    const m = syncMarker(c.body);
    if (m === 'none') continue;
    if (m === 'unparsable') { out.push(R('FENCE_AMBIGUOUS', `comment ${c.id === undefined ? '?' : c.id}: LOCAL-SYNC present but not a strict line-start marker`)); continue; }
    out.push(...fenceCheck(rsv, `comment ${c.id === undefined ? '?' : c.id}`, c.body));
  }
  if (current > rsv.fencing_token) out.push(R('STALE_WORKER', `reservation token ${rsv.fencing_token} < live token ${current}: reservation superseded`));
  return out;
}

// ---------------------------------------------------------------- lock
function checkLock(rsv, lock) {
  if (!lock || typeof lock !== 'object') return [R('MISSING_FACTS', 'lock state absent')];
  const out = [];
  if (typeof lock.owner !== 'string' || !Number.isInteger(lock.lock_seq) || typeof lock.state !== 'string') return [R('MISSING_FACTS', 'lock needs state, owner, lock_seq')];
  if (lock.state !== 'ACTIVE') out.push(R('LOCK_NOT_ACTIVE', `lock state ${lock.state}`));
  if (rsv.issued_by !== `cloud-lead:${lock.owner}`) out.push(R('LOCK_MISMATCH', 'issued_by differs from the current lock owner'));
  if (rsv.lock_seq !== lock.lock_seq) out.push(R('LOCK_MISMATCH', `lock_seq ${rsv.lock_seq} != ${lock.lock_seq}`));
  return out;
}

// ---------------------------------------------------------------- checkpoint and resources
function checkCheckpoint(rsv, cp, remoteHead, now, extra = {}) {
  const out = [];
  if (!cp || typeof cp !== 'object') return [R('MISSING_FACTS', 'checkpoint absent')];
  if (typeof remoteHead !== 'string' || !/^[0-9a-f]{40}$/.test(remoteHead)) return [R('MISSING_FACTS', 'remote head not supplied as 40 hex')];
  if (typeof cp.head !== 'string' || !/^[0-9a-f]{40}$/.test(cp.head)) out.push(R('CHECKPOINT_INVALID', 'head not 40 hex'));
  else if (cp.head !== remoteHead) out.push(R('CHECKPOINT_HEAD_MISMATCH', 'checkpoint head differs from remote branch head'));
  const t = ts(cp.time);
  if (Number.isNaN(t)) out.push(R('CHECKPOINT_TIME_INVALID', 'time not UTC'));
  else {
    if (t > now + SKEW_SEC * 1000) out.push(R('CHECKPOINT_TIME_INVALID', 'checkpoint time in the future'));
    if (t < ts(rsv.issued_at)) out.push(R('CHECKPOINT_TIME_INVALID', 'checkpoint dated before issued_at'));
    if (now - t > rsv.stale_after_min * 60000) out.push(R('CHECKPOINT_STALE', `older than stale_after_min ${rsv.stale_after_min}`));
    else if (now - t > (rsv.checkpoint_interval_min * 60 + CHECKPOINT_GRACE_SEC) * 1000) out.push(R('CHECKPOINT_LATE', `older than checkpoint_interval_min ${rsv.checkpoint_interval_min}`));
    if (extra.previous_time !== undefined) {
      const p = ts(extra.previous_time);
      if (Number.isNaN(p) || t < p) out.push(R('CHECKPOINT_TIME_INVALID', 'previous checkpoint time invalid or later than this one'));
      else if (t - p > (rsv.checkpoint_interval_min * 60 + CHECKPOINT_GRACE_SEC) * 1000) out.push(R('CHECKPOINT_LATE', 'gap between checkpoints exceeds the interval'));
    }
    if (t > ts(rsv.expires_at)) out.push(R('EXPIRED', 'checkpoint after expiry'));
  }
  const c = cp.cost;
  if (!c || !Number.isInteger(c.tokens) || c.tokens < 0 || typeof c.usd !== 'number' || !Number.isFinite(c.usd) || c.usd < 0) out.push(R('COST_INVALID', 'cost.tokens (int) and cost.usd (number) are mandatory and non-negative'));
  else if (extra.previous_cost !== undefined && (!extra.previous_cost || !Number.isInteger(extra.previous_cost.tokens) || typeof extra.previous_cost.usd !== 'number')) out.push(R('MISSING_FACTS', 'previous_cost malformed (needs tokens int, usd number)'));
  else if (extra.previous_cost && (c.tokens < extra.previous_cost.tokens || c.usd < extra.previous_cost.usd)) out.push(R('COST_INVALID', 'cumulative cost decreased'));
  if (typeof cp.tests !== 'string' || cp.tests.length === 0) out.push(R('CHECKPOINT_INVALID', 'tests summary absent'));
  const u = cp.resources; const r = rsv.resources;
  if (!u || typeof u !== 'object') out.push(R('CHECKPOINT_INVALID', 'resources used absent'));
  else {
    for (const k of ['cpu_share', 'ram_gib', 'disk_gib', 'pg_workers']) {
      if (typeof u[k] !== 'number' || !Number.isFinite(u[k]) || u[k] < 0) out.push(R('CHECKPOINT_INVALID', `resources.${k} invalid`));
      else if (u[k] > r[k]) out.push(R('RESOURCE_EXCEEDED', `${k} ${u[k]} > reserved ${r[k]}`));
    }
    if (typeof u.heavy_build_slot !== 'boolean') out.push(R('CHECKPOINT_INVALID', 'resources.heavy_build_slot invalid'));
    else if (u.heavy_build_slot && !r.heavy_build_slot) out.push(R('RESOURCE_EXCEEDED', 'heavy build slot used but not reserved'));
  }
  const rm = extra.resource_manager;
  if (rm !== undefined) {
    if (!rm || typeof rm !== 'object' || !Number.isInteger(rm.pg_workers_active) || rm.worker_id !== rsv.worker_id || !('heavy_build_lock_holder' in rm)) out.push(R('MISSING_FACTS', 'resource_manager facts malformed or for another worker'));
    else {
      if (rm.pg_workers_active > r.pg_workers) out.push(R('RESOURCE_EXCEEDED', `pg workers active ${rm.pg_workers_active} > reserved ${r.pg_workers}`));
      if (rm.heavy_build_lock_holder === rsv.worker_id && !r.heavy_build_slot) out.push(R('RESOURCE_EXCEEDED', 'worker holds the heavy build lock without a reservation'));
    }
  }
  return out;
}

// ---------------------------------------------------------------- reclaim
function checkReclaim(rsv, f, now, lock) {
  if (!f || typeof f !== 'object') return [R('MISSING_FACTS', 'reclaim facts absent')];
  const need = ['worker_shutdown_confirmed', 'last_checkpoint_head', 'remote_head', 'last_checkpoint_time', 'active_run_isolated_pids', 'lock_files_free', 'last_push_time'];
  const miss = need.filter((k) => f[k] === undefined);
  if (miss.length) return [R('MISSING_FACTS', `reclaim facts missing: ${miss.join(', ')}`)];
  const out = [];
  // Lock facts are consumed (L3): reclaim needs a live ACTIVE lock that is not older than the reservation's lock_seq (a newer session may reclaim).
  if (!lock || typeof lock !== 'object' || typeof lock.state !== 'string' || !Number.isInteger(lock.lock_seq)) return [R('MISSING_FACTS', 'lock facts absent or malformed (needed for reclaim)')];
  if (lock.state !== 'ACTIVE') out.push(R('LOCK_NOT_ACTIVE', `lock state ${lock.state}`));
  if (lock.lock_seq < rsv.lock_seq) out.push(R('LOCK_MISMATCH', `lock_seq ${lock.lock_seq} older than reservation ${rsv.lock_seq}`));
  const lcp = ts(f.last_checkpoint_time); const lp = ts(f.last_push_time);
  if (typeof f.worker_shutdown_confirmed !== 'boolean' || !Array.isArray(f.active_run_isolated_pids) || typeof f.lock_files_free !== 'boolean' || Number.isNaN(lcp) || Number.isNaN(lp)
    || !/^[0-9a-f]{40}$/.test(String(f.remote_head)) || !/^[0-9a-f]{40}$/.test(String(f.last_checkpoint_head))) return [R('MISSING_FACTS', 'reclaim facts malformed')];
  const stale = now - lcp >= rsv.stale_after_min * 60000;
  if (!f.worker_shutdown_confirmed && !stale) out.push(R('RECLAIM_NOT_ALLOWED', '(a) worker shutdown not confirmed and not stale'));
  const fetched = f.cloud_fetched_head;
  if (f.remote_head !== f.last_checkpoint_head && fetched !== f.remote_head) out.push(R('RECLAIM_NOT_ALLOWED', '(b) remote head differs from last checkpoint head and was not fetched by Cloud'));
  if (f.active_run_isolated_pids.length > 0) out.push(R('RECLAIM_NOT_ALLOWED', `(c) active run-isolated PIDs: ${f.active_run_isolated_pids.length}`));
  if (f.lock_files_free !== true) out.push(R('RECLAIM_NOT_ALLOWED', '(c) lock files not free'));
  if (lp > now + SKEW_SEC * 1000) out.push(R('RECLAIM_NOT_ALLOWED', '(d) last_push_time in the future'));
  else if (now - lp < PUSH_QUIET_SEC * 1000) out.push(R('RECLAIM_NOT_ALLOWED', '(d) a push happened within the last 10 minutes'));
  return out;
}

// ---------------------------------------------------------------- verdict
function finish(command, reasons, facts, opts = {}) {
  const codes = reasons.map((r) => (EXIT[r.code] === undefined ? 3 : EXIT[r.code]));
  let exit = 0; let verdict = 'OK';
  if (reasons.length) {
    if (codes.includes(3)) { exit = 3; verdict = 'ERROR'; }
    else { exit = PRIORITY.find((p) => codes.includes(p)); verdict = opts.pushed && exit >= 10 && exit <= 14 ? 'QUARANTINE' : 'REJECT'; }
  }
  const code = reasons.length ? (reasons.find((r) => (EXIT[r.code] === undefined ? 3 : EXIT[r.code]) === exit) || reasons[0]).code : 'OK';
  return { verdict: { schema: 'hasm-local-sdk-verdict/1', command, verdict, code, reasons, facts }, exit };
}

module.exports = { decodeTextTolerant, readTextFileTolerant, stripBom, SKEW_SEC, EXIT, PRIORITY, R, InputError, parseJsonText, ts, loadSchema, checkSchema, validGlob, globToRegex, matchGlob, unsafePath,
  BUILTIN_FORBIDDEN, validateReservation, activeStatus, checkAttestation, enforcementFacts, checkClaim, parseRawDiffZ, checkDiff, fenceOf, checkFence, fenceCheck,
  checkLock, checkCheckpoint, checkReclaim, finish, sha256, MAX_JSON_BYTES };
