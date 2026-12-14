'use strict';
// Local Worker Broker runner (trusted host side). Detects bundles in the worker's outbox, verifies integrity and scope with broker-core.js,
// delivers ONLY to refs/heads/local/<task> (fast-forward, never force, never delete, never main), confirms with ls-remote, writes a JSON
// receipt and a hash-chained redacted audit record. Holds no credential: git uses the credential helper already configured on the host.
// CLI: node broker-run.js once|watch|verify-audit --config <config.json>      (design: docs/LOCAL-WORKER-BROKER-DESIGN.md)
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const { spawnSync } = require('child_process');
const core = require('./broker-core.js');
const bfs = require('./broker-fs.js');       // bounded retry of transient Windows replace/delete/overwrite failures (EPERM/EACCES/EBUSY/ENOTEMPTY)
let binaryPolicy = null, binaryPolicyError = null;     // second layer (shared type-aware policy of finish.sh); a missing module fails closed per request
try { binaryPolicy = require('./binary-policy.js'); } catch (e) { binaryPolicyError = e.message; }

const SAFE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]{0,80}$/;
const SHA = /^[0-9a-f]{40}$/;
const HEX64 = /^[0-9a-f]{64}$/;
const sha256File = f => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
const sha256Str = s => crypto.createHash('sha256').update(s).digest('hex');

function loadConfig(p) {
  const c = JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));   // tolerate a UTF-8 BOM (Windows PowerShell 5.1 Set-Content -Encoding UTF8)
  for (const k of ['outbox', 'state', 'repo', 'remote', 'reservations']) if (typeof c[k] !== 'string' || !c[k]) throw new Error('config.' + k + ' is required');
  if (/^[a-z][a-z0-9+.-]*:\/\/[^\/?#]*@/i.test(c.remote)) throw new Error('config.remote must not contain credentials (user/password in the URL)');
  if (/^(ext|fd|file)::/i.test(c.remote) || /^file:/i.test(c.remote) || /[?#]/.test(c.remote)) throw new Error('config.remote must not use ext::/file transports or carry a query/fragment (token) part');
  c.pushEnabled = c.pushEnabled === true;                       // default false: validate only (dry run)
  c.caps = Object.assign({}, core.DEFAULT_CAPS, c.caps || {});
  c.settleMs = Number.isFinite(c.settleMs) ? c.settleMs : 2000;
  c.maxAttempts = Number.isInteger(c.maxAttempts) && c.maxAttempts > 0 ? c.maxAttempts : 5;
  c.lockStaleMs = Number.isFinite(c.lockStaleMs) ? c.lockStaleMs : 2 * 3600 * 1000;
  c.quarantineDays = Number.isFinite(c.quarantineDays) ? c.quarantineDays : 14;
  c.queuePath = c.queuePath || 'docs/local-worker/QUEUE.json';
  if (c.pushEnabled && (typeof c.credentialHelper !== 'string' || !c.credentialHelper.trim())) throw new Error('config.pushEnabled requires a broker-specific config.credentialHelper (otherwise the host\'s global git credentials would be used)');
  if (c.credentialHelper !== undefined && (typeof c.credentialHelper !== 'string' || !c.credentialHelper || /[\r\n]/.test(c.credentialHelper) || /(gh[pousr]_|github_pat_|:\/\/[^\s\/@]+@)/.test(c.credentialHelper))) throw new Error('config.credentialHelper must be a git credential-helper command without an embedded secret');
  return c;
}
const dirs = c => ({ quarantine: path.join(c.state, 'quarantine'), receipts: path.join(c.state, 'receipts'), done: path.join(c.state, 'done'), audit: path.join(c.state, 'audit.jsonl'), anchor: path.join(c.state, 'audit.anchor'), lock: path.join(c.state, 'broker.lock') });
function ensure(c) { const d = dirs(c); fs.mkdirSync(c.state, { recursive: true }); for (const k of ['quarantine', 'receipts', 'done']) fs.mkdirSync(d[k], { recursive: true }); return d; }

// ---- audit (hash chain; fail closed when the chain is broken) ----
function readAudit(c) {
  const f = dirs(c).audit;
  if (!fs.existsSync(f)) return [];
  return fs.readFileSync(f, 'utf8').split('\n').filter(Boolean).map(l => JSON.parse(l));
}
function audit(c, ev) {
  const entries = readAudit(c);
  const v = verifyAudit(c);
  if (!v.ok) throw new Error('audit chain broken at ' + v.brokenAt + ': refusing to continue');
  const e = core.appendEntry(entries, ev);
  const d = dirs(c);
  fs.appendFileSync(d.audit, JSON.stringify(e) + '\n');
  const tmp = d.anchor + '.tmp';                                // separately stored head anchor: detects truncation/deletion of the log
  bfs.writeFileWithRetry(tmp, JSON.stringify({ seq: e.seq, hash: e.hash }) + '\n'); bfs.renameWithRetry(tmp, d.anchor);   // the entry is already appended: a stale anchor (behind the log) still verifies, the next audit() re-anchors; the destination is never deleted
  return e;
}
function verifyAudit(c) {
  const d = dirs(c); const entries = readAudit(c);
  const v = core.verifyChain(entries);
  if (!v.ok) return v;
  if (fs.existsSync(d.anchor)) {
    let a; try { a = JSON.parse(fs.readFileSync(d.anchor, 'utf8')); } catch (_) { return { ok: false, brokenAt: 'anchor unreadable' }; }
    if (!Number.isInteger(a.seq) || entries.length < a.seq + 1 || entries[a.seq].hash !== a.hash) return { ok: false, brokenAt: 'log truncated or replaced (anchor seq ' + a.seq + ')' };
  } else if (entries.length > 0) return { ok: false, brokenAt: 'anchor missing' };
  if (entries.length === 0 && fs.existsSync(d.receipts) && fs.readdirSync(d.receipts).length > 0) return { ok: false, brokenAt: 'log missing while receipts exist' };
  return v;
}

// ---- git helpers (no shell, minimal environment, output redacted) ----
function git(c, args, opts = {}) {
  const env = Object.assign({}, process.env, { GIT_TERMINAL_PROMPT: '0', GIT_ASKPASS: '', LC_ALL: 'C' });
  const r = spawnSync('git', opts.noRepo ? args : ['-C', c.repo, ...args], { encoding: 'utf8', env, maxBuffer: 64 * 1024 * 1024, timeout: opts.timeout || 300000 });
  return { code: r.status === null ? 1 : r.status, out: (r.stdout || '').trim(), err: core.redact((r.stderr || '').trim()) };
}
function ensureRepo(c) {
  if (!fs.existsSync(path.join(c.repo, 'HEAD'))) {
    fs.mkdirSync(c.repo, { recursive: true });
    const r = git(c, ['init', '--bare', '-q', c.repo], { noRepo: true });
    if (r.code) throw new Error('git init failed: ' + r.err);
  }
  git(c, ['remote', 'remove', 'origin']);
  const r = git(c, ['remote', 'add', 'origin', c.remote]);
  if (r.code) throw new Error('git remote add failed: ' + r.err);
  if (c.credentialHelper) {                                      // the broker's own helper only (dedicated Credential Manager target or the App-token helper); the secret never lives in this config
    git(c, ['config', '--unset-all', 'credential.helper']);
    for (const v of ['', c.credentialHelper]) { const h = git(c, ['config', '--add', 'credential.helper', v]); if (h.code) throw new Error('git config credential.helper failed: ' + h.err); }   // '' resets helpers inherited from system/global config
    git(c, ['config', 'credential.useHttpPath', 'false']);
    git(c, ['config', 'credential.namespace', 'hasm-broker']);   // Git Credential Manager: separate namespace from the owner's own credentials
  }
}
const lsRemote = (c, ref) => { const r = git(c, ['ls-remote', 'origin', ref]); if (r.code) return { error: r.err }; const m = r.out.split('\n').filter(Boolean).map(l => l.split(/\s+/)).filter(x => x[1] === ref && SHA.test(x[0])); return { sha: m.length ? m[0][0] : null }; };

// ---- one request ----
function reject(c, ctx, errors, transient) {
  audit(c, { event: 'rejected', task: ctx.task, reservation: ctx.reservation, detail: { request: ctx.name, errors, transient: transient === true } });
  return receipt(c, ctx, transient ? 'retry' : 'rejected', { errors });
}
// bounded, symlink-refusing read/copy: open with O_NOFOLLOW, fstat the descriptor, copy at most cap bytes and re-check the size AFTER the copy
function safeCopy(src, dst, cap) {
  let fd;
  try { fd = fs.openSync(src, fs.constants.O_RDONLY | (fs.constants.O_NOFOLLOW || 0)); } catch (e) { return { error: e.code === 'ELOOP' ? 'is a symlink' : 'cannot open (' + e.code + ')' }; }
  try {
    const st = fs.fstatSync(fd);
    if (!st.isFile()) return { error: 'not a regular file' };
    if (st.size > cap) return { error: 'size out of range' };
    const out = dst ? fs.openSync(dst, 'wx') : null; const chunks = []; const buf = Buffer.alloc(1024 * 1024); let total = 0;
    try {
      for (;;) {
        const n = fs.readSync(fd, buf, 0, buf.length, null); if (n === 0) break;
        total += n; if (total > cap) return { error: 'size out of range (grew during copy)' };
        if (out !== null) fs.writeSync(out, buf, 0, n); else chunks.push(Buffer.from(buf.subarray(0, n)));
      }
    } finally { if (out !== null) fs.closeSync(out); }
    if (fs.lstatSync(src).isSymbolicLink()) return { error: 'is a symlink' };
    return { bytes: total, data: out === null ? Buffer.concat(chunks) : null };
  } finally { fs.closeSync(fd); }
}
function receipt(c, ctx, status, extra) {
  const a = readAudit(c); const last = a[a.length - 1];
  const rc = core.redact(Object.assign({ schema: 'hasm-broker-receipt/1', status, task: ctx.task || null, reservation: ctx.reservation || null, request: ctx.name, branch: ctx.branch || null,
    base: ctx.base || null, head: ctx.head || null, bundleSha256: ctx.bundleSha256 || null, briefSha256: ctx.briefSha256 || null, remote: c.remote, ts: new Date().toISOString(), auditSeq: last ? last.seq : null, auditHead: last ? last.hash : null }, extra || {}));
  const f = path.join(dirs(c).receipts, `${ctx.name}.${status}.json`);
  bfs.writeFileWithRetry(f, JSON.stringify(rc, null, 2) + '\n');
  return rc;
}

function processRequest(c, name) {
  const ctx = { name };
  const r = processInner(c, name, ctx);
  // delivered/dry-run copies are not kept; rejected ones stay for forensics until pruneQuarantine removes them
  if (r && (r.status === 'delivered' || r.status === 'dry-run') && ctx.qdir) { try { bfs.rmWithRetry(ctx.qdir, { recursive: true, force: true }); } catch (_) {} }
  return r;
}
function pruneQuarantine(c) {
  const q = dirs(c).quarantine; if (!fs.existsSync(q)) return;
  const limit = Date.now() - c.quarantineDays * 86400000;
  const keep = [];
  for (const n of fs.readdirSync(q)) { const p = path.join(q, n); try { const m = fs.lstatSync(p).mtimeMs; if (m < limit) bfs.rmWithRetry(p, { recursive: true, force: true }); else keep.push({ p, m }); } catch (_) {} }
  const MAXQ = 200;   // count cap on rejected copies (up to 20 MiB each): the oldest beyond the cap are removed
  keep.sort((a, b) => b.m - a.m); for (const k of keep.slice(MAXQ)) { try { bfs.rmWithRetry(k.p, { recursive: true, force: true }); } catch (_) {} }
}
function processInner(c, name, ctx) {
  const d = ensure(c);
  const reqFile = path.join(c.outbox, name + '.request.json');
  audit(c, { event: 'request', detail: { request: name } });
  const rq = safeCopy(reqFile, null, 64 * 1024);   // request files: hard cap 64 KiB before hashing/parsing
  if (rq.error) return reject(c, ctx, ['request is not a small regular file: ' + rq.error]);
  const reqBytes = rq.data;
  const reqHash = sha256Str(reqBytes.toString('latin1'));
  let req;
  try { req = JSON.parse(reqBytes.toString('utf8')); } catch (_) { return reject(c, ctx, ['request is not valid JSON']); }
  const bad = [];
  if (!req || req.version !== 1) bad.push('unsupported request version');
  if (typeof req.task !== 'string' || !SAFE_NAME.test(req.task)) bad.push('unsafe task id');
  if (typeof req.bundle !== 'string' || !SAFE_NAME.test(req.bundle)) bad.push('unsafe bundle file name');
  if (!HEX64.test(req.bundleSha256 || '')) bad.push('bundleSha256 missing');
  if (!SHA.test(req.head || '') || !SHA.test(req.base || '')) bad.push('base/head missing');
  if (bad.length) return reject(c, ctx, bad);
  Object.assign(ctx, { task: req.task, reservation: req.reservation || null, base: req.base, head: req.head, bundleSha256: req.bundleSha256, branch: 'local/' + req.task });

  // quarantine copy (regular file only, size cap before copying), then work only on the copy
  const src = path.join(c.outbox, req.bundle);
  if (!fs.existsSync(src) && !fs.lstatSync(src, { throwIfNoEntry: false })) return reject(c, ctx, ['bundle file missing']);
  const qdir = path.join(d.quarantine, `${Date.now()}-${req.task}`); fs.mkdirSync(qdir, { recursive: true }); ctx.qdir = qdir;
  const qb = path.join(qdir, 'in.bundle');
  const cp = safeCopy(src, qb, c.caps.bundleBytes);
  if (cp.error) return reject(c, ctx, ['bundle refused (' + cp.error + ')']);
  const bundleBytes = fs.statSync(qb).size;
  if (bundleBytes !== cp.bytes || bundleBytes > c.caps.bundleBytes) return reject(c, ctx, ['bundle size out of range']);
  if (sha256File(qb) !== req.bundleSha256) return reject(c, ctx, ['bundle hash differs from the request (tampered or incomplete)']);
  if (Number.isFinite(req.bundleBytes) && req.bundleBytes !== bundleBytes) return reject(c, ctx, ['bundle size differs from the request']);

  // trusted reservation (obtained from Cloud out of band, never from the worker)
  let res;
  try { res = JSON.parse(fs.readFileSync(path.join(c.reservations, req.task + '.json'), 'utf8')); } catch (_) { return reject(c, ctx, ['no trusted reservation for this task']); }
  if (req.base !== res.base_sha) return reject(c, ctx, ['request base differs from the reserved base']);
  if (res.branch !== ctx.branch || (req.reservation && res.id !== req.reservation)) return reject(c, ctx, ['request does not match the reservation (task/branch/id)']);
  ctx.briefSha256 = /^[0-9a-f]{64}$/.test(res.brief_sha256 || '') ? res.brief_sha256 : null;   // the Cloud-authorized brief the launcher bound the reservation to
  // replay: a consumed (task, fencing) pair is refused
  if (audit_consumed(c, req.task, res.fencing)) return reject(c, ctx, ['reservation already consumed (replay)']);

  // git: refresh read-only view of origin, verify bundle, import into a private ref namespace
  ensureRepo(c);
  const f = git(c, ['fetch', '--no-tags', '--quiet', 'origin', '+refs/heads/main:refs/hasm/main', '+refs/heads/local/*:refs/hasm/local/*']);
  if (f.code) return reject(c, ctx, ['cannot read origin: ' + f.err], true);
  if (git(c, ['cat-file', '-e', res.base_sha + '^{commit}']).code) return reject(c, ctx, ['reserved base is not known on origin']);
  const v = git(c, ['bundle', 'verify', qb]);
  if (v.code) return reject(c, ctx, ['git bundle verify failed: ' + v.err.split('\n')[0]]);
  const heads = git(c, ['bundle', 'list-heads', qb]); const refs = heads.out.split('\n').filter(Boolean).map(l => l.split(/\s+/));
  if (heads.code || refs.length !== 1 || refs[0][1] !== 'refs/heads/' + ctx.branch || refs[0][0] !== req.head) return reject(c, ctx, ['bundle must contain exactly refs/heads/' + ctx.branch + ' at the declared head']);
  // git does not fsck objects arriving from a bundle on fetch, so the bundle is first unpacked into a throw-away repository (base objects via alternates)
  // and checked with fsck --strict; only a clean bundle is imported into the broker repository.
  const chk = path.join(qdir, 'chk.git');
  const ci = git(c, ['init', '--bare', '-q', chk], { noRepo: true });
  if (ci.code) return reject(c, ctx, ['cannot create the check repository: ' + ci.err], true);
  fs.mkdirSync(path.join(chk, 'objects', 'info'), { recursive: true });
  fs.writeFileSync(path.join(chk, 'objects', 'info', 'alternates'), path.resolve(c.repo, 'objects') + '\n');
  const gc = (args) => git(c, ['-C', chk, ...args], { noRepo: true, timeout: 120000 });   // bounded: fsck/unpack of a hostile bundle
  const un = gc(['fetch', '--no-tags', '--quiet', qb, `+refs/heads/${ctx.branch}:refs/hasm/incoming/${req.task}`]);
  if (un.code) return reject(c, ctx, ['bundle import failed (unpack): ' + un.err.split('\n')[0]]);
  const fk = gc(['fsck', '--strict', '--no-dangling', '--no-progress']);
  if (fk.code) return reject(c, ctx, ['bundle import failed (fsck): ' + (fk.err || fk.out).split('\n')[0]]);
  const imp = git(c, ['-c', 'transfer.fsckObjects=true', 'fetch', '--no-tags', '--quiet', qb, `+refs/heads/${ctx.branch}:refs/hasm/incoming/${req.task}`]);
  if (imp.code) return reject(c, ctx, ['bundle import failed: ' + imp.err.split('\n')[0]]);
  if (git(c, ['rev-parse', 'refs/hasm/incoming/' + req.task]).out !== req.head) return reject(c, ctx, ['imported head differs from the declared head']);
  if (git(c, ['merge-base', '--is-ancestor', res.base_sha, req.head]).code) return reject(c, ctx, ['reserved base is not an ancestor of the head']);

  // owner correction 2026-12-14: binary/text classification is delegated to the shared binary-policy.js (authoritative for every blob of every commit of base..head); fail closed if it is unavailable
  if (!binaryPolicy) return reject(c, ctx, ['binary policy module unavailable (fail closed): ' + binaryPolicyError]);
  let desc;
  try { desc = core.describeRange(c.repo, res.base_sha, req.head, c.caps, { delegateBinary: true }); } catch (e) { return reject(c, ctx, ['cannot describe the change: ' + e.message]); }
  const delivery = Object.assign(desc, { branch: ctx.branch, fencing: req.fencing, bundleBytes, refs: [refs[0][1]] });
  const vr = core.validateDelivery(res, Object.assign(delivery, { base: res.base_sha }), { caps: c.caps });
  if (!vr.ok) return reject(c, ctx, vr.errors);
  // authoritative binary policy (owner decision OWNER-2026-12-14-BINARY-POLICY and correction): replaces the former blanket NUL rejection. Enforced elsewhere (validateDelivery above): modes/executable bit, allow-list, protected set, symlink/gitlink/LFS, caps. Credential scanning: this policy scans BINARY blobs (incl. PNG chunks); the broker does NOT scan text files for credentials (that is Cloud intake and the hosted secret scan)
  let bp;
  try { bp = binaryPolicy.checkRange({ repo: c.repo, base: res.base_sha, head: req.head, allowed: res.allowed.map(a => a.endsWith('/') ? a + '*' : a), protectedRe: core.PROTECTED.source }); } catch (e) { return reject(c, ctx, ['binary policy check failed (fail closed): ' + e.message]); }
  if (!bp.ok) return reject(c, ctx, ['binary policy: ' + bp.reason]);
  audit(c, { event: 'validated', task: req.task, reservation: res.id, detail: { head: req.head, files: desc.changes.map(x => x.path), commits: desc.commits, briefSha256: ctx.briefSha256 } });
  const files = desc.changes.map(x => x.path);

  // fast-forward check against the remote branch
  const cur = lsRemote(c, 'refs/heads/' + ctx.branch);
  if (cur.error) return reject(c, ctx, ['ls-remote failed: ' + cur.error], true);
  if (cur.sha === req.head) {
    if (!c.pushEnabled) return receipt(c, ctx, 'dry-run', { files, note: 'already on origin' });
    audit(c, { event: 'pushed', task: req.task, reservation: res.id, detail: { head: req.head, note: 'already on origin (idempotent)', consumed: { task: req.task, fencing: res.fencing } } });
    const rc0 = receipt(c, ctx, 'delivered', { files, note: 'already on origin' }); transition(c); return rc0;
  }
  if (cur.sha) {
    git(c, ['fetch', '--no-tags', '--quiet', 'origin', '+refs/heads/' + ctx.branch + ':refs/hasm/remote-current']);
    if (git(c, ['merge-base', '--is-ancestor', cur.sha, req.head]).code) return reject(c, ctx, ['not a fast-forward of origin ' + ctx.branch]);
  }
  if (!c.pushEnabled) { audit(c, { event: 'validated', task: req.task, reservation: res.id, detail: { note: 'dry run: pushEnabled is false, nothing pushed' } }); return receipt(c, ctx, 'dry-run', { files }); }

  // delivery: the refspec is computed here (no '+', one local/** branch); the worker never influences it
  const spec = core.pushRefspec({ branch: ctx.branch, head: req.head });
  if (!/^[0-9a-f]{40}:refs\/heads\/local\/[A-Za-z0-9._-]+$/.test(spec) || spec.startsWith('+')) return reject(c, ctx, ['internal: unsafe refspec']);
  const mainBeforeR = lsRemote(c, 'refs/heads/main');
  const p = git(c, ['push', '--porcelain', 'origin', spec], { timeout: 600000 });
  if (p.code) return reject(c, ctx, ['push refused: ' + p.err.split('\n').slice(-3).join(' | ')], true);
  const after = lsRemote(c, 'refs/heads/' + ctx.branch);
  // the push may already have succeeded: a failed confirmation is a RETRY/confirm state (next attempt finds the head on origin = idempotent delivered), never a permanent rejection
  if (after.error) return reject(c, ctx, ['push confirmation could not be read (ls-remote failed; will confirm on retry): ' + after.error], true);
  const mainAfterR = lsRemote(c, 'refs/heads/main');
  if (after.sha !== req.head) return reject(c, ctx, ['push NOT confirmed: origin has ' + after.sha]);
  const mainKnown = !mainBeforeR.error && !mainAfterR.error;
  const mainUnchanged = mainKnown ? mainBeforeR.sha === mainAfterR.sha : null;      // null = unknown (never reported as unchanged)
  if (!mainKnown) audit(c, { event: 'rejected', task: req.task, detail: { alarm: 'main state could not be read around the delivery (unknown)', before: mainBeforeR.error || mainBeforeR.sha, after: mainAfterR.error || mainAfterR.sha } });
  else if (!mainUnchanged) audit(c, { event: 'rejected', task: req.task, detail: { alarm: 'main changed during delivery (not by the broker push)', before: mainBeforeR.sha, after: mainAfterR.sha } });
  audit(c, { event: 'pushed', task: req.task, reservation: res.id, detail: { head: req.head, ref: 'refs/heads/' + ctx.branch, confirmed: true, consumed: { task: req.task, fencing: res.fencing } } });
  const rc = receipt(c, ctx, 'delivered', { files, confirmedSha: after.sha, mainUnchanged });
  transition(c);
  return rc;
}
function audit_consumed(c, task, fencing) {
  return readAudit(c).some(e => e.event === 'pushed' && e.task === task && e.detail && e.detail.consumed && e.detail.consumed.fencing === fencing);
}

// ---- continuation: only a package that Cloud recorded in the repository (origin/main:QUEUE.json); the broker never invents work ----
function transition(c) {
  const out = path.join(c.state, 'next-package.json');
  const fetched = git(c, ['fetch', '--no-tags', '--quiet', 'origin', '+refs/heads/main:refs/hasm/main']);
  const show = fetched.code ? fetched : git(c, ['show', 'refs/hasm/main:' + c.queuePath]);
  let next = null;
  if (!show.code) {
    try {
      const q = JSON.parse(show.out);
      const done = new Set(readAudit(c).filter(e => e.event === 'pushed').map(e => e.task));
      next = (q.packages || []).find(p => p && p.status === 'authorized' && SAFE_NAME.test(p.task || '') && !done.has(p.task) && (!p.expires || Date.parse(p.expires) > Date.now())) || null;
    } catch (_) { next = null; }
  }
  if (next) bfs.writeFileWithRetry(out, JSON.stringify(core.redact({ schema: 'hasm-broker-next/1', ts: new Date().toISOString(), package: next }), null, 2) + '\n');
  else if (fs.existsSync(out)) bfs.unlinkWithRetry(out);
  audit(c, { event: 'transition', task: next ? next.task : null, detail: next ? { next: next.task } : { idle: true } });
  return next;
}

// ---- watcher/poller ----
function pending(c) {
  if (!fs.existsSync(c.outbox)) return [];
  const d = dirs(c); const now = Date.now(); const out = [];
  for (const f of fs.readdirSync(c.outbox)) {
    const m = /^(.+)\.request\.json$/.exec(f); if (!m || !SAFE_NAME.test(m[1])) continue;
    const p = path.join(c.outbox, f); let s; try { s = fs.lstatSync(p); } catch (_) { continue; }
    if (!s.isFile() || s.size > 64 * 1024 || Math.max(0, now - s.mtimeMs) < c.settleMs) continue;   // oversized request files are never hashed (they stay unprocessed)
    let key; try { key = m[1] + '.' + sha256File(p).slice(0, 16); } catch (_) { continue; }
    if (fs.existsSync(path.join(d.done, key))) continue;
    out.push({ name: m[1], key });
  }
  return out;
}
// Lock: created atomically (wx) with a per-instance nonce; heartbeat refreshes ts per request; a stale lock (dead pid, or ts older than lockStaleMs
// which also covers PID reuse) is taken over by an atomic rename that is verified against the content that was judged stale. A lock that turns out
// to belong to someone else is restored (link, no overwrite), and release only removes a lock that still carries this instance's nonce.
function lockWrite(file, o, flag) { fs.writeFileSync(file, JSON.stringify(o), { flag }); }
function acquireLock(d, c) {
  const me = { pid: process.pid, ts: Date.now(), nonce: crypto.randomBytes(8).toString('hex') };
  for (let attempt = 0; attempt < 3; attempt++) {
    try { lockWrite(d.lock, me, 'wx'); return me; } catch (_) {}
    let raw = null; try { raw = fs.readFileSync(d.lock, 'utf8'); } catch (_) { continue; }
    let o = null; try { o = JSON.parse(raw); } catch (_) {}
    let alive = false;
    if (o && Number.isInteger(o.pid)) { try { process.kill(o.pid, 0); alive = true; } catch (e) { alive = e.code === 'EPERM'; } }
    const fresh = o && Number.isFinite(o.ts) && Date.now() - o.ts < c.lockStaleMs;
    if (alive && fresh) break;                                   // a live, recently refreshed owner: never steal
    const take = d.lock + '.take.' + me.nonce;
    try { bfs.renameWithRetry(d.lock, take); } catch (_) { continue; }  // somebody else took it first
    let moved = null; try { moved = fs.readFileSync(take, 'utf8'); } catch (_) {}
    if (moved === raw) { try { bfs.unlinkWithRetry(take); } catch (_) {} continue; }   // exactly the stale lock that was judged: gone, retry wx
    try { fs.linkSync(take, d.lock); } catch (_) {}              // it was a different (newer) lock: give it back
    try { bfs.unlinkWithRetry(take); } catch (_) {}
    break;
  }
  throw new Error('another broker instance holds ' + d.lock);
}
function heartbeat(d, me) {
  try { const o = JSON.parse(fs.readFileSync(d.lock, 'utf8')); if (o.nonce !== me.nonce) return false; const t = d.lock + '.hb.' + me.nonce; bfs.writeFileWithRetry(t, JSON.stringify(Object.assign({}, me, { ts: Date.now() }))); bfs.renameWithRetry(t, d.lock); return true; } catch (_) { return false; }
}
function releaseLock(d, me) { try { const o = JSON.parse(fs.readFileSync(d.lock, 'utf8')); if (o.nonce === me.nonce) bfs.unlinkWithRetry(d.lock); } catch (_) {} }
function runOnce(c) {
  const d = ensure(c);
  const v = verifyAudit(c); if (!v.ok) throw new Error('audit chain broken at ' + v.brokenAt);
  const me = acquireLock(d, c);
  const results = [];
  try {
    pruneQuarantine(c);
    for (const p of pending(c)) {
      heartbeat(d, me);
      let r; try { r = processRequest(c, p.name); } catch (e) { r = { status: 'retry', error: core.redact(String(e.message)) }; try { receipt(c, { name: p.name }, 'retry', { errors: ['unexpected error while processing (retried): ' + r.error] }); } catch (_) {} try { audit(c, { event: 'rejected', task: null, detail: { request: p.name, error: r.error, transient: true } }); } catch (_) {} }
      if (r.status === 'retry') {                                // transient (origin unreachable, push failed): retried, never marked done until exhausted
        const af = path.join(d.done, p.key + '.attempts'); const n = (fs.existsSync(af) ? Number(fs.readFileSync(af, 'utf8')) || 0 : 0) + 1;
        bfs.writeFileWithRetry(af, String(n));
        if (n >= c.maxAttempts) { bfs.writeFileWithRetry(path.join(d.done, p.key), 'rejected (retries exhausted)\n'); r = { status: 'rejected' }; try { audit(c, { event: 'rejected', task: null, detail: { request: p.name, error: 'retries exhausted after ' + n } }); } catch (_) {} }
      } else bfs.writeFileWithRetry(path.join(d.done, p.key), r.status + '\n');
      results.push({ request: p.name, status: r.status });
    }
  } finally { releaseLock(d, me); }
  return results;
}
function watch(c, intervalMs) { const tick = () => { try { const r = runOnce(c); if (r.length) console.log(JSON.stringify(r)); } catch (e) { console.error('broker:', core.redact(e.message)); } }; tick(); return setInterval(tick, intervalMs); }

module.exports = { acquireLock, heartbeat, releaseLock, lsRemote, ensureRepo, pruneQuarantine, loadConfig, runOnce, processRequest, verifyAudit, readAudit, transition, pending, dirs, watch };

if (require.main === module) {
  const a = process.argv.slice(2); const cmd = a[0]; const ci = a.indexOf('--config');
  if (!cmd || ci < 0) { console.error('usage: broker-run.js once|watch|verify-audit --config <config.json> [--interval <s>]'); process.exit(2); }
  const c = loadConfig(a[ci + 1]);
  try {
    if (cmd === 'once') { console.log(JSON.stringify(runOnce(c))); }
    else if (cmd === 'verify-audit') { const v = verifyAudit(c); console.log(JSON.stringify(v)); process.exit(v.ok ? 0 : 1); }
    else if (cmd === 'watch') { const i = a.indexOf('--interval'); watch(c, (i > 0 ? Number(a[i + 1]) : 15) * 1000); }
    else { console.error('unknown command'); process.exit(2); }
  } catch (e) { console.error('broker:', core.redact(e.message)); process.exit(1); }
}
