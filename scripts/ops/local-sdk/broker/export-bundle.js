#!/usr/bin/env node
'use strict';
// export-bundle: TRUSTED-SIDE tool (root or the broker user, OUTSIDE the worker sandbox) that turns the REVIEWED commits of ONE reservation branch into a git bundle plus a manifest in a
// Windows-visible transfer directory, so the OWNER can import, review and push them with their own credentials (owner decision F-04; docs/LOCAL-SDK-LS001-MANUAL-PUSH.md).
// It never reads or writes a credential, never pushes, never touches the network (no net/http/ssh import; the test also runs it under `unshare -n`). Node built-ins and ../lib.js only.
// Exit: 0 exported | 2 usage | 3 error | 16 refused by a verifier rule or a bundle rule (nothing is left in the transfer directory).
const fs = require('fs');
const os = require('os');
const path = require('path');
const crypto = require('crypto');
const { spawnSync } = require('child_process');
const L = require('../lib.js');
const GC = require('./git-collect.js');   // the ONE audited broker snapshot implementation (PR 770): git never runs against the worker-owned repository

const TOOL_VERSION = 'hasm-local-sdk-export-bundle/1';
const GIT = ['/usr/bin/git', '/usr/local/bin/git', '/bin/git'].find((x) => fs.existsSync(x)) || 'git';
const DEFAULT_TRANSFER = '/mnt/c/HASM/transfer';
const LIMITS = { maxCommits: 200, maxFiles: 500, maxFileBytes: 2 * 1024 * 1024, maxBinaryBytes: 256 * 1024, maxBundleBytes: 64 * 1024 * 1024, maxOut: 64 * 1024 * 1024 };
const REFUSED_BRANCH_SEGMENTS = new Set(['main', 'master', 'release', 'head']);
const WORKER_IDENT = { name: 'local-sdk-worker', email: 'local-sdk-worker@invalid' };   // the identity `local-sdk-task commit` sets
class Refused extends Error { constructor(code, detail) { super(`${code}: ${detail}`); this.code = code; this.detail = detail; } }

// ---- hardened git (same policy as local-sdk-task.js gitSafe, which this package must not edit): repository config is attacker data and is read DIRECTLY against an allow-list.
const CONFIG_ALLOW = new Set(['core.repositoryformatversion', 'core.filemode', 'core.bare', 'core.logallrefupdates', 'core.ignorecase', 'core.precomposeunicode', 'core.symlinks', 'user.name', 'user.email', 'gc.auto', 'gc.autodetach', 'receive.fsckobjects']);
const CONFIG_ALLOW_SUB = new Set(['remote.url', 'remote.fetch', 'branch.remote', 'branch.merge']);
function checkConfigText(text, label) {
  if (text.indexOf('\0') >= 0) throw new Refused('REPO_CONFIG', `${label}: binary config`);
  let section = null; let sub = null;
  for (const raw of text.split(/\r?\n/)) {
    if (/^\s*$/.test(raw) || /^\s*[#;]/.test(raw)) continue;
    let m = /^\s*\[([A-Za-z0-9-]+)(?:\s+"([^"\\]*)")?\]\s*$/.exec(raw);
    if (m) { section = m[1].toLowerCase(); sub = m[2] === undefined ? null : m[2]; if (section === 'include' || section === 'includeif') throw new Refused('REPO_CONFIG', `${label}: include sections`); continue; }
    m = /^\s*([A-Za-z][A-Za-z0-9-]*)\s*(?:=\s*(.*?))?\s*$/.exec(raw);
    if (!m || section === null) throw new Refused('REPO_CONFIG', `${label}: unparsable line`);
    if (m[2] !== undefined && /\\$/.test(m[2])) throw new Refused('REPO_CONFIG', `${label}: continuation line`);
    const key = m[1].toLowerCase();
    const ok = sub === null ? CONFIG_ALLOW.has(`${section}.${key}`) : CONFIG_ALLOW_SUB.has(`${section}.${key}`) && (section === 'remote' || section === 'branch');
    if (!ok) throw new Refused('REPO_CONFIG', `${label}: key ${section}.${key} is not on the allow-list`);
  }
}
function gitDirs(wt) {
  const dot = path.join(wt, '.git'); let st; try { st = fs.lstatSync(dot); } catch (e) { throw new Refused('REPO_CONFIG', 'no .git directory: the reservation worktree must be a plain clone'); }
  if (!st.isDirectory()) throw new Refused('REPO_CONFIG', '.git is not a directory (gitdir/commondir pointer files are refused)');   // review M-1: a pointer file may name any readable path
  return [dot];
}
function checkRepo(wt) {
  for (const g of gitDirs(wt)) {
    for (const f of ['config', 'config.worktree']) {
      const p = path.join(g, f); let st; try { st = fs.lstatSync(p); } catch (e) { continue; }
      if (!st.isFile() || st.size > 1 << 20) throw new Refused('REPO_CONFIG', `${f}: not a regular file or too large`);
      checkConfigText(fs.readFileSync(p, 'utf8'), f);
    }
    // object-store redirection and history rewriting files the worker could plant: alternates, grafts, shallow, replace refs
    for (const f of ['objects/info/alternates', 'info/grafts', 'shallow']) if (fs.existsSync(path.join(g, f))) throw new Refused('REPO_CONFIG', `${f} exists: refused`);
  }
}
// review M-1: git runs ONLY on a broker-owned private snapshot (empty bare repo, minimal config written here, alternates to the worker object store); the worker's config, hooks, refs, grafts, shallow
// and replace refs are never consulted. checkRepo above stays as an early, defence-in-depth refusal (it is NOT what makes the git calls safe: a swap after the check changes nothing).
function mkGit(snap) {
  return (...a) => {
    const r = GC.runGitSync(snap, a, { maxBytes: LIMITS.maxOut });
    if (r.error) throw new Error(`git failed to run: ${r.error.code || r.error.message}`);
    return r;
  };
}
const must = (r, what) => { if (r.status !== 0) throw new Error(`${what} failed: ${String(r.stderr || '').trim().slice(0, 200)}`); return r.stdout; };

// ---- branch rules
function checkBranchName(branch) {
  if (typeof branch !== 'string' || !/^local\/LS-[0-9]{3,6}-[a-z0-9][a-z0-9-]{0,60}$/.test(branch)) throw new Refused('BRANCH_NAME', `${JSON.stringify(branch)} is not an assigned local/LS-<n>-<slug> branch`);
  for (const seg of branch.toLowerCase().split('/')) if (REFUSED_BRANCH_SEGMENTS.has(seg) || /^release/.test(seg)) throw new Refused('BRANCH_NAME', `${branch}: protected segment ${seg}`);
}

// ---- bundle header: exactly one ref line, prerequisites exactly the base
function parseBundleHeader(buf) {
  const text = buf.toString('latin1'); const end = text.indexOf('\n\n'); if (end < 0) throw new Refused('BUNDLE_HEADER', 'no header terminator');
  const lines = text.slice(0, end).split('\n'); if (!/^# v[23] git bundle$/.test(lines[0])) throw new Refused('BUNDLE_HEADER', 'not a git bundle');
  const prereq = []; const refs = []; const caps = [];
  for (const l of lines.slice(1)) {
    let m;
    if ((m = /^-([0-9a-f]{40})(?: .*)?$/.exec(l))) prereq.push(m[1]);
    else if ((m = /^([0-9a-f]{40}) (.+)$/.exec(l))) refs.push({ sha: m[1], ref: m[2] });
    else if (/^@[A-Za-z0-9=.:-]+$/.test(l)) caps.push(l);
    else throw new Refused('BUNDLE_HEADER', `unexpected header line ${JSON.stringify(l.slice(0, 60))}`);
  }
  return { prereq, refs, caps };
}
function sha256File(p) { const h = crypto.createHash('sha256'); const fd = fs.openSync(p, 'r'); const b = Buffer.alloc(1 << 20); try { for (let n; (n = fs.readSync(fd, b, 0, b.length, null)) > 0;) h.update(b.subarray(0, n)); } finally { fs.closeSync(fd); } return h.digest('hex'); }

// ---- the commits and every changed file
function numstat(git, a, b) {
  const r = must(git('diff', '--numstat', '-z', '--no-renames', '--no-ext-diff', '--no-textconv', a, b), 'git diff --numstat'); const m = new Map();
  for (const rec of r.split('\0').filter(Boolean)) { const x = /^(\S+)\t(\S+)\t([\s\S]+)$/.exec(rec); if (!x) throw new Refused('DIFF_UNPARSABLE', 'numstat record'); m.set(x[3], x[1] === '-' && x[2] === '-'); }
  return m;                                      // path -> isBinary
}
function inspect(git, rsv, opts, head) {
  const branch = rsv.branch; const ref = `refs/heads/${branch}`;
  const hr = git('rev-parse', '--verify', '--end-of-options', `${ref}^{commit}`); if (hr.status !== 0 || hr.stdout.trim() !== head) throw new Refused('BRANCH_MISSING', `${ref} does not resolve to a commit in the object store`);
  if (git('cat-file', '-e', `${rsv.base_sha}^{commit}`).status !== 0) throw new Refused('BASE_MISSING', 'base_sha is not a commit of this repository');
  const anc = git('merge-base', '--is-ancestor', rsv.base_sha, head).status === 0;
  if (head === rsv.base_sha) throw new Refused('NO_COMMITS', 'the branch has no commit beyond the base');
  const revs = must(git('rev-list', '--parents', '--reverse', `--max-count=${LIMITS.maxCommits + 1}`, `${rsv.base_sha}..${head}`), 'git rev-list').split('\n').filter(Boolean).map((l) => l.split(' '));
  if (revs.length > LIMITS.maxCommits) throw new Refused('TOO_MANY_COMMITS', `more than ${LIMITS.maxCommits}`);
  // strictly linear on the base: every commit has exactly one parent and parent[0] is the base, then the previous commit (an extra commit "outside the base" or a merge is refused)
  let prev = rsv.base_sha; const commits = [];
  for (const [sha, ...parents] of revs) {
    if (parents.length !== 1) throw new Refused('NOT_LINEAR', `commit ${sha.slice(0, 12)} has ${parents.length} parents (merge or root commit)`);
    if (parents[0] !== prev) throw new Refused('NOT_LINEAR', `commit ${sha.slice(0, 12)} does not follow ${prev.slice(0, 12)}`);
    prev = sha;
    const meta = must(git('show', '-s', '--no-show-signature', '--format=%an%x00%ae%x00%cn%x00%ce%x00%B', sha), 'git show').split('\0');
    if (meta.length < 5) throw new Refused('COMMIT_UNPARSABLE', sha.slice(0, 12));
    const [an, ae, cn, ce] = meta; const message = meta.slice(4).join('\0');
    if (an !== WORKER_IDENT.name || ae !== WORKER_IDENT.email || cn !== WORKER_IDENT.name || ce !== WORKER_IDENT.email) throw new Refused('AUTHOR_CONVENTION', `commit ${sha.slice(0, 12)} is not authored and committed as ${WORKER_IDENT.name}`);
    commits.push({ sha, parent: parents[0], message, subject: message.split('\n')[0].slice(0, 200) });
  }
  if (prev !== head) throw new Refused('NOT_LINEAR', 'the commit chain does not end at the branch head');
  // fence trailer on EVERY commit (verifier fence rule; live token = the reservation token)
  const fr = L.checkFence(rsv, { commits: commits.map((c) => ({ sha: c.sha, message: c.message })), comments: [] }, rsv.fencing_token);
  if (fr.length) throw new Refused('FENCE', fr.map((x) => `${x.code}:${x.detail || ''}`).join('; ').slice(0, 300));
  // path check on EVERY change of EVERY commit and on the net diff
  const files = new Map(); const reasons = []; const check = (entries, label) => {
    for (const x of L.checkDiff(rsv, { entries, base_sha: rsv.base_sha, base_is_ancestor: anc, head_sha: head }, branch)) reasons.push({ code: x.code, detail: `${label}: ${x.detail}` });
  };
  for (const c of commits) {
    const raw = must(git('diff-tree', '-r', '-z', '--raw', '--no-abbrev', '--no-renames', '--no-ext-diff', '--no-textconv', c.parent, c.sha), 'git diff-tree');
    const entries = L.parseRawDiffZ(raw); if (entries.length > LIMITS.maxFiles) throw new Refused('TOO_MANY_FILES', c.sha.slice(0, 12));
    check(entries, `commit ${c.sha.slice(0, 12)}`);
  }
  const rawAll = must(git('diff', '--raw', '-z', '--no-abbrev', '--no-renames', '--no-ext-diff', '--no-textconv', rsv.base_sha, head), 'git diff'); const net = L.parseRawDiffZ(rawAll);
  if (net.length > LIMITS.maxFiles) throw new Refused('TOO_MANY_FILES', `${net.length} files`);
  check(net, 'net diff');
  if (reasons.length) { const e = new Refused('VERIFIER', reasons.slice(0, 8).map((x) => `${x.code} (${x.detail})`).join('; ').slice(0, 600)); e.reasons = reasons; throw e; }
  // size caps (binary files have their own, smaller cap) from the net diff
  const bin = numstat(git, rsv.base_sha, head);
  for (const e of net) {
    let size = 0; const sha = /^:\d{6} \d{6} [0-9a-f]{40} ([0-9a-f]{40}) /.exec(rawAllHeader(rawAll, e.path));
    if (e.status !== 'D' && sha) { size = Number(must(git('cat-file', '-s', sha[1]), 'git cat-file -s')); }
    const isBin = bin.get(e.path) === true;
    if (size > (opts.maxFileBytes || LIMITS.maxFileBytes)) throw new Refused('FILE_TOO_LARGE', `${e.path} is ${size} bytes`);
    if (isBin && size > (opts.maxBinaryBytes || LIMITS.maxBinaryBytes)) throw new Refused('BINARY_TOO_LARGE', `${e.path} is a binary of ${size} bytes`);
    files.set(e.path, { path: e.path, status: e.status, bytes: size, binary: isBin });
  }
  return { head, commits, files: [...files.values()] };
}
function rawAllHeader(raw, p) {   // the raw header line preceding `p` in `git diff --raw -z --no-renames` output
  const parts = raw.split('\0'); for (let i = 0; i + 1 < parts.length; i += 2) if (parts[i + 1] === p) return parts[i]; return '';
}

// ---- transfer directory
function prepareTransferDir(dir, strict) {
  if (typeof dir !== 'string' || !path.isAbsolute(dir) || /[\0\n]/.test(dir)) throw new Refused('TRANSFER_DIR', 'must be an absolute path');
  let st; try { st = fs.lstatSync(dir); } catch (e) { st = null; }
  if (st && st.isSymbolicLink()) throw new Refused('TRANSFER_DIR', 'the transfer directory is a symlink');
  if (!st) fs.mkdirSync(dir, { recursive: true, mode: 0o700 });
  st = fs.lstatSync(dir); if (!st.isDirectory()) throw new Refused('TRANSFER_DIR', 'not a directory');
  const warnings = [];
  if (st.mode & 0o022) { const w = 'the transfer directory is group- or world-writable as seen from WSL (on a drvfs mount this is the mount mapping, NOT a proof the worker can write; verify with the test in docs/LOCAL-SDK-LS001-MANUAL-PUSH.md)'; if (strict) throw new Refused('TRANSFER_DIR', w); warnings.push(w); }
  if (typeof process.getuid === 'function' && st.uid !== 0 && st.uid !== process.getuid()) warnings.push(`the transfer directory is owned by uid ${st.uid}`);
  return { warnings };
}
function windowsPath(p) { const m = /^\/mnt\/([a-z])(\/.*)?$/.exec(p); return m ? `${m[1].toUpperCase()}:${(m[2] || '').replace(/\//g, '\\')}` : null; }
const psq = (s) => `'${String(s).replace(/'/g, "''")}'`;

function exportBundle(o) {
  const env = o.env || process.env; const now = o.now || Date.now(); const allowExpired = o.allowExpired === true;
  const stat = fs.lstatSync(o.reservation);
  if (!stat.isFile() || stat.size > L.MAX_JSON_BYTES) throw new Refused('RESERVATION', 'not a regular file or too large');
  if (env.HASM_SDK_ENV !== 'test' && (stat.mode & 0o022)) throw new Refused('RESERVATION', 'the reservation file is group/world-writable: use the root-held broker copy');
  const rsv = L.parseJsonText(fs.readFileSync(o.reservation, 'utf8'), 'reservation');
  // review M-3: time basis = EXPORT time. An expired lease is refused unless the operator passes --allow-expired (documented: finished-but-expired work); the manifest then carries
  // reservation_expired_at_export=true and the owner-side import refuses it again unless the owner types -AllowExpiredLease.
  const bad = L.validateReservation(rsv, now, { allowExpired });
  if (bad.length) throw new Refused(bad.some((x) => x.code === 'EXPIRED') ? 'RESERVATION_EXPIRED' : 'RESERVATION', bad.slice(0, 5).map((x) => `${x.code} ${x.detail || ''}`).join('; '));
  if (['BLOCKED', 'STALE', 'AVAILABLE'].includes(rsv.status)) throw new Refused('RESERVATION', `status ${rsv.status} is not exportable`);
  checkBranchName(rsv.branch); if (o.branch !== undefined && o.branch !== rsv.branch) throw new Refused('BRANCH_NAME', `--branch ${JSON.stringify(o.branch)} differs from the reservation branch ${rsv.branch}`);
  const repo = path.resolve(o.repo || rsv.worktree); if (!fs.existsSync(repo)) throw new Refused('REPO', 'repository path does not exist');
  const work = fs.mkdtempSync(path.join(os.tmpdir(), 'lsbundle-')); fs.chmodSync(work, 0o700);       // private scratch: the bundle is verified HERE before it reaches the transfer dir
  let snapshot = null;
  try {
    checkRepo(repo);
    if (o.testHooks && env.HASM_SDK_ENV === 'test' && o.testHooks.afterRepoCheck) o.testHooks.afterRepoCheck(repo);   // test seam: swap the repository between the check and the use
    try { snapshot = GC.createSnapshot(repo); } catch (e) { if (e instanceof L.InputError) throw new Refused('REPO_CONFIG', e.message); throw e; }
    const ref = `refs/heads/${rsv.branch}`; let head;
    try { head = GC.resolveRefSha(snapshot.dirs, ref); } catch (e) { if (e instanceof L.InputError) throw new Refused('BRANCH_SYMBOLIC', `${ref}: ${e.message}`); throw e; }
    if (!head) throw new Refused('BRANCH_MISSING', `${ref} does not exist`);
    // the branch ref exists ONLY in the snapshot (written here from the plain file value); nothing of the worker's refs is trusted beyond that one 40-hex value, which is re-checked against the bundle header
    fs.mkdirSync(path.dirname(path.join(snapshot.snap, ref)), { recursive: true }); fs.writeFileSync(path.join(snapshot.snap, ref), head + '\n');
    const git = mkGit(snapshot.snap);
    const ins = inspect(git, rsv, o, head);
    const transfer = path.resolve(o.transferDir || DEFAULT_TRANSFER); const td = prepareTransferDir(transfer, o.strictDir);
    const stem = `${rsv.task_id}-${ins.head.slice(0, 12)}`; const bname = `${stem}.bundle`; const mname = `${stem}.manifest.json`;
    for (const n of [bname, mname]) if (fs.existsSync(path.join(transfer, n))) throw new Refused('EXISTS', `${n} already exists in the transfer directory (never overwritten)`);
    const tmpB = path.join(work, bname);
    must(git('bundle', 'create', tmpB, `refs/heads/${rsv.branch}`, `^${rsv.base_sha}`), 'git bundle create');
    const bst = fs.statSync(tmpB); if (bst.size > LIMITS.maxBundleBytes) throw new Refused('BUNDLE_TOO_LARGE', `${bst.size} bytes`);
    const hdr = Buffer.alloc(Math.min(65536, bst.size)); const fd = fs.openSync(tmpB, 'r'); try { fs.readSync(fd, hdr, 0, hdr.length, 0); } finally { fs.closeSync(fd); }
    const h = parseBundleHeader(hdr);
    if (h.refs.length !== 1 || h.refs[0].ref !== `refs/heads/${rsv.branch}` || h.refs[0].sha !== ins.head) throw new Refused('BUNDLE_CONTENT', 'the bundle must carry exactly the reservation branch at the verified head');
    if (h.prereq.length !== 1 || h.prereq[0] !== rsv.base_sha) throw new Refused('BUNDLE_CONTENT', 'the bundle prerequisite must be exactly the base sha');
    must(git('bundle', 'verify', tmpB), 'git bundle verify');
    const sha = sha256File(tmpB);
    fs.copyFileSync(tmpB, path.join(transfer, bname), fs.constants.COPYFILE_EXCL);
    if (sha256File(path.join(transfer, bname)) !== sha) { fs.rmSync(path.join(transfer, bname), { force: true }); throw new Error('the copy in the transfer directory differs from the verified bundle'); }
    const manifest = { schema: 'hasm-local-sdk-bundle-manifest/1', advisory: 'the owner reviews the diff; this manifest is not authorization', tool: TOOL_VERSION, created_at: new Date(now).toISOString().slice(0, 19) + 'Z',
      reservation_id: rsv.reservation_id, task_id: rsv.task_id, branch: rsv.branch, ref: `refs/heads/${rsv.branch}`, base_sha: rsv.base_sha, head_sha: ins.head, fencing_token: rsv.fencing_token,
      reservation_expires_at: rsv.expires_at, reservation_expired_at_export: now > L.ts(rsv.expires_at), commits: ins.commits.map((c) => ({ sha: c.sha, subject: c.subject })), files: ins.files,
      bundle: { file: bname, sha256: sha, bytes: bst.size } };
    fs.writeFileSync(path.join(transfer, mname), JSON.stringify(manifest, null, 2) + '\n', { flag: 'wx', mode: 0o644 });
    const wdir = windowsPath(transfer); const wm = wdir ? `${wdir}\\${mname}` : `<Windows path of ${transfer}>\\${mname}`;
    const command = `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ${psq('C:\\HASM\\Repository\\scripts\\ops\\local-sdk\\windows\\Import-HasmLocalSdkBundle.ps1')} -Manifest ${psq(wm)} -ExpectedSha256 ${sha} -ExpectedHead ${ins.head}${now > L.ts(rsv.expires_at) ? ' -AllowExpiredLease' : ''}`;
    return { ok: true, tool: TOOL_VERSION, reservation_id: rsv.reservation_id, branch: rsv.branch, base_sha: rsv.base_sha, head_sha: ins.head, commits: ins.commits.length, files: ins.files.length,
      bundle: path.join(transfer, bname), manifest: path.join(transfer, mname), sha256: sha, expected_head: ins.head, reservation_expired_at_export: now > L.ts(rsv.expires_at), powershell_import_command: command, warnings: td.warnings };
  } finally { if (snapshot) snapshot.cleanup(); fs.rmSync(work, { recursive: true, force: true }); }
}

function parseArgs(argv) {
  const a = {}; const VAL = ['reservation', 'repo', 'transfer-dir', 'branch', 'max-binary-bytes', 'max-file-bytes']; const BOOL = ['strict-dir', 'allow-expired'];
  for (let i = 0; i < argv.length; i++) {
    const t = argv[i]; if (!t.startsWith('--')) throw Object.assign(new Error(`unexpected argument ${t}`), { usage: true });
    const k = t.slice(2); if (BOOL.includes(k)) a[k] = true;
    else if (VAL.includes(k)) { if (i + 1 >= argv.length) throw Object.assign(new Error(`--${k} needs a value`), { usage: true }); a[k] = argv[++i]; }
    else throw Object.assign(new Error(`unknown option --${k}`), { usage: true });
  }
  if (!a.reservation) throw Object.assign(new Error('--reservation <file> is required'), { usage: true });
  for (const k of ['max-binary-bytes', 'max-file-bytes']) if (a[k] !== undefined && !/^[1-9][0-9]{0,9}$/.test(a[k])) throw Object.assign(new Error(`--${k} must be a positive integer`), { usage: true });
  return a;
}
function main(argv) {
  let a; try { a = parseArgs(argv); } catch (e) { process.stderr.write(`usage: export-bundle.js --reservation <file> [--repo <dir>] [--transfer-dir <dir>] [--strict-dir] [--allow-expired] [--max-binary-bytes n] [--max-file-bytes n]\n${e.message}\n`); return 2; }
  try {
    const r = exportBundle({ reservation: a.reservation, repo: a.repo, transferDir: a['transfer-dir'], branch: a.branch, strictDir: !!a['strict-dir'], allowExpired: !!a['allow-expired'],
      maxBinaryBytes: a['max-binary-bytes'] ? Number(a['max-binary-bytes']) : undefined, maxFileBytes: a['max-file-bytes'] ? Number(a['max-file-bytes']) : undefined });
    process.stdout.write(JSON.stringify(r) + '\n'); return 0;
  } catch (e) {
    if (e instanceof Refused) { process.stdout.write(JSON.stringify({ ok: false, refused: true, code: e.code, detail: String(e.detail).slice(0, 700) }) + '\n'); return 16; }
    if (e instanceof L.InputError) { process.stdout.write(JSON.stringify({ ok: false, error: String(e.message).slice(0, 300) }) + '\n'); return 3; }
    process.stdout.write(JSON.stringify({ ok: false, error: String(e.message).slice(0, 300) }) + '\n'); return 3;
  }
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { exportBundle, parseBundleHeader, checkBranchName, checkConfigText, windowsPath, main, LIMITS, TOOL_VERSION, Refused };
