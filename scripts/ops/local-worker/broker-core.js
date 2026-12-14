'use strict';
// Credential-free core of the Local Worker Broker (docs/LOCAL-WORKER-BROKER-DESIGN.md). Pure functions: no network, no credentials, no git writes.
const crypto = require('crypto');
const { execFileSync } = require('child_process');

const PROTECTED = /^(CLAUDE\.md|\.github(\/|$)|tools\/verify(\/|$)|tools\/schema(\/|$)|\.claude(\/|$)|docs\/SESSION-ROTATION\.md|docs\/CLAUDE-OPERATIONS-REFERENCE\.md|\.gitattributes$|\.gitmodules$|src\/backend\/Hasm\.Infrastructure\/(CompanyDatabase|SystemDatabase)\/Migrations(\/|$))|(^|\/)(migrations|\.local-worker|CODEOWNERS|\.gitattributes|\.gitmodules|CLAUDE\.md|CLAUDE\.local\.md|AGENTS\.md|\.claude)(\/|$)/i;
const SAFE_PATH = /^[A-Za-z0-9._@+\-\/]+$/;
const SAFE_BRANCH = /^local\/[A-Za-z0-9][A-Za-z0-9._-]{0,48}$/;
const SHA = /^[0-9a-f]{40}$/;
const IDENTITY = 'Claude Local <claude-local@hasm.invalid>';
const DEFAULT_CAPS = { bundleBytes: 20 * 1024 * 1024, files: 200, fileBytes: 2 * 1024 * 1024, commits: 200 };

function pathProblem(p) {
  if (typeof p !== 'string' || p.length === 0 || p.length > 240) return 'invalid path';
  if (!SAFE_PATH.test(p)) return 'unsafe characters';
  if (p.startsWith('/') || p.includes('//') || p.split('/').some(s => s === '' || s === '.' || s === '..')) return 'path traversal or absolute';
  if (/^\.git(\/|$)/i.test(p) || /(^|\/)\.git(\/|$)/i.test(p)) return 'git metadata path';
  if (p.split('/').some(s => /[. ]$/.test(s))) return 'component ends with a dot or space (Windows alias)';
  if (/~\d/.test(p) || /[:\\]/.test(p)) return 'Windows alias (8.3 short name, stream or backslash)';
  return null;
}
function inAllowed(p, allowed) {
  return allowed.some(a => a.endsWith('/') ? p.startsWith(a) : p === a);
}

// Returns {ok, errors[]}; never throws on bad input.
function validateDelivery(res, d, opts = {}) {
  const caps = Object.assign({}, DEFAULT_CAPS, opts.caps || {});
  const now = opts.now === undefined ? Date.now() : opts.now;
  const errors = [];
  const e = m => errors.push(m);
  if (!res || typeof res !== 'object' || !d || typeof d !== 'object') return { ok: false, errors: ['missing reservation or delivery'] };
  if (!SAFE_BRANCH.test(d.branch || '')) e('branch is not local/<safe id>');
  if (d.branch !== res.branch) e('branch differs from reservation');
  if (!SHA.test(res.base_sha || '') || d.base !== res.base_sha) e('base differs from reserved base');
  if (!SHA.test(d.head || '') || d.head === d.base) e('invalid or empty head');
  const exp = typeof res.expires === 'string' ? Date.parse(res.expires) : NaN;
  if (!(exp >= now)) e('reservation expired or expires missing/unparsable (fails closed)');
  if (!res.fencing || d.fencing !== res.fencing) e('fencing token mismatch');
  if (d.merges !== 0) e('merge commits are not allowed');
  if (!Array.isArray(d.authors) || d.authors.length === 0 || d.authors.some(a => a !== IDENTITY)) e('commit identity is not the fixed identity');
  if (!Number.isInteger(d.commits) || d.commits < 1 || d.commits > caps.commits) e('commit count out of range');
  if (!Number.isFinite(d.bundleBytes) || d.bundleBytes <= 0 || d.bundleBytes > caps.bundleBytes) e('bundle size out of range');
  if (!Array.isArray(d.refs) || d.refs.length !== 1 || d.refs[0] !== 'refs/heads/' + res.branch) e('bundle must contain exactly the reserved branch ref');
  const allowed = Array.isArray(res.allowed) ? res.allowed : [];
  const exec = new Set(Array.isArray(res.executable) ? res.executable : []);
  if (allowed.length === 0) e('empty allow-list');
  const changes = Array.isArray(d.changes) ? d.changes : [];
  if (changes.length === 0) e('no changes');
  if (changes.length > caps.files) e('too many files');
  for (const c of changes) {
    const p = c && c.path;
    const pp = pathProblem(p);
    if (pp) { e(`${pp}: ${JSON.stringify(p)}`); continue; }
    if (c.status !== 'A' && c.status !== 'M') e(`only add/modify allowed (${c.status} ${p})`);
    if (PROTECTED.test(p)) e(`protected path: ${p}`);
    if (!inAllowed(p, allowed)) e(`outside allow-list: ${p}`);
    if (c.newMode === '120000') e(`symlink: ${p}`);
    else if (c.newMode === '160000') e(`submodule/gitlink: ${p}`);
    else if (c.newMode === '100755') { if (!exec.has(p)) e(`executable mode not reserved: ${p}`); }
    else if (c.newMode !== '100644') e(`unsupported mode ${c.newMode}: ${p}`);
    if (c.status === 'M' && c.oldMode && c.oldMode !== c.newMode) e(`mode change: ${p}`);
    if (c.binary) e(`binary file: ${p}`);
    if (c.lfs) e(`LFS pointer: ${p}`);
    if (!Number.isFinite(c.size) || c.size > caps.fileBytes) e(`file too large: ${p}`);
  }
  return { ok: errors.length === 0, errors };
}

// Refspec is computed by the broker: fast-forward only (no '+'), single local/** branch.
function pushRefspec(d) {
  if (!SAFE_BRANCH.test(d.branch) || !SHA.test(d.head)) throw new Error('unsafe push target');
  return `${d.head}:refs/heads/${d.branch}`;
}

// Builds the change list from a local repository (read-only git, no network). EVERY commit of base..head is inspected (parent..commit),
// so a protected/out-of-scope/binary/oversized file that is added in one commit and removed in a later one is still seen (and refused).
const BLOB_READ_LIMIT = 8 * 1024 * 1024;
// opts.delegateBinary: the NUL heuristic is NOT applied; binary/text classification of every blob is then the sole job of the shared binary-policy.js, which the caller
// MUST run over the same range (broker-run.js does, fail closed). Without it (default) any NUL blob is refused here, as before.
function describeRange(repo, base, head, caps, opts) {
  const delegateBinary = !!(opts && opts.delegateBinary);
  caps = Object.assign({}, DEFAULT_CAPS, caps || {});
  if (!SHA.test(base) || !SHA.test(head)) throw new Error('bad sha');
  const git = (...a) => execFileSync('git', ['-C', repo, ...a], { encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  const commits = git('rev-list', '--reverse', '--topo-order', `${base}..${head}`).split('\n').filter(Boolean);
  if (commits.length > caps.commits) throw new Error('too many commits (' + commits.length + ' > ' + caps.commits + ')');   // checked before any commit is inspected
  const changes = [];
  for (const c of commits) {
    const parents = git('rev-list', '--parents', '-n', '1', c).trim().split(' ').slice(1);
    if (parents.length !== 1) { changes.push({ status: 'X', path: 'commit-' + c, oldMode: '', newMode: '', size: 0, commit: c }); continue; } // merge or root: refused by validation
    const raw = git('diff-tree', '-r', '--raw', '-z', '--no-renames', '--no-abbrev', parents[0], c).split('\0');
    for (let i = 0; i + 1 < raw.length; i += 2) {
      if (!raw[i]) continue;
      const [om, nm, , nsha, st] = raw[i].slice(1).split(' ');
      const p = raw[i + 1];
      let size = 0, binary = false, lfs = false;
      if (changes.length >= caps.files) throw new Error('too many files (> ' + caps.files + ')');
      if (st !== 'D' && nm !== '160000') {
        size = Number(git('cat-file', '-s', nsha).trim());
        if (size <= BLOB_READ_LIMIT) {
          const blob = execFileSync('git', ['-C', repo, 'cat-file', 'blob', nsha], { maxBuffer: 64 * 1024 * 1024 });
          binary = delegateBinary ? false : blob.includes(0);
          lfs = blob.slice(0, 60).toString('latin1').startsWith('version https://git-lfs.github.com/spec');
        } else binary = true;                                  // too large to inspect: refused by the size cap anyway
      }
      changes.push({ status: st[0], path: p, oldMode: om, newMode: nm, size, binary, lfs, commit: c });
      if (changes.length > caps.files) throw new Error('too many files (> ' + caps.files + ')');   // incremental cap
    }
  }
  const authors = git('log', '--format=%an <%ae>%n%cn <%ce>', `${base}..${head}`).split('\n').filter(Boolean);
  return {
    base, head, changes, authors: [...new Set(authors)],
    merges: git('rev-list', '--merges', `${base}..${head}`).split('\n').filter(Boolean).length,
    commits: commits.length,
  };
}

// ---- audit log: JSON Lines, append-only, hash-chained, redacted ----
const ZERO = '0'.repeat(64);
function redact(v) {
  if (typeof v === 'string') {
    return v
      .replace(/(gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,})/g, '[REDACTED]')
      .replace(/([a-z][a-z0-9+.-]*:\/\/)[^\s\/@]+@/gi, '$1[REDACTED]@')
      .replace(/(authorization|token|password|passwd|secret|api[_-]?key)(["']?\s*[:=]\s*["']?)(bearer\s+)?[^\s,"'}]+/gi, '$1$2[REDACTED]')
      .replace(/\bbearer\s+[A-Za-z0-9._~+\/=-]+/gi, 'Bearer [REDACTED]')
      .replace(/-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(-----END [A-Z ]*PRIVATE KEY-----|$)/g, '[REDACTED]');
  }
  if (Array.isArray(v)) return v.map(redact);
  if (v && typeof v === 'object') { const o = {}; for (const k of Object.keys(v)) o[k] = redact(v[k]); return o; }
  return v;
}
function canonical(o) {
  if (Array.isArray(o)) return '[' + o.map(canonical).join(',') + ']';
  if (o && typeof o === 'object') return '{' + Object.keys(o).sort().map(k => JSON.stringify(k) + ':' + canonical(o[k])).join(',') + '}';
  return JSON.stringify(o);
}
const sha256 = s => crypto.createHash('sha256').update(s).digest('hex');
// entries: array of prior entries; returns the new entry (caller appends one JSON line).
function appendEntry(entries, { event, task, reservation, detail, ts }) {
  const prev = entries.length ? entries[entries.length - 1].hash : ZERO;
  const body = { seq: entries.length, ts: ts || new Date().toISOString(), event, task: task || null, reservation: reservation || null, detail: redact(detail === undefined ? null : detail), prev };
  return Object.assign({}, body, { hash: sha256(prev + canonical(body)) });
}
function verifyChain(entries) {
  let prev = ZERO;
  for (let i = 0; i < entries.length; i++) {
    const { hash, ...body } = entries[i];
    if (body.seq !== i || body.prev !== prev || sha256(prev + canonical(body)) !== hash) return { ok: false, brokenAt: i };
    prev = hash;
  }
  return { ok: true, head: prev };
}

module.exports = { validateDelivery, pushRefspec, describeRange, appendEntry, verifyChain, redact, pathProblem, PROTECTED, DEFAULT_CAPS, IDENTITY };
