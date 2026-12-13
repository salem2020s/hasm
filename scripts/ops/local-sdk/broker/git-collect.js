'use strict';
// The hardened local git collector (config allow-list, no replace/graft/alternates/shallow, neutralised hooks/pager/fsmonitor/external diff, fixed argv, bounded output and time).
// It lives inside the Local SDK package so the installed release carries it. `collectGit` is for a VERIFIER-OWNED clone (scripts/ops/local-sdk-verify.js `--repo`); moved verbatim from the
// verifier, the only addition is a timeout. `collectSnapshot` (below) is what the BROKER uses on the worker-owned reservation worktree: it never runs git against that repository.
const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');
const L = require('../lib.js');

// optional local git collector: refs must be 40-hex, no shell, read-only git commands
// R1: repository config is attacker data. Instead of enumerating dangerous keys (an open-ended class: core.worktree, diff.relative, diff.noprefix,
// diff.mnemonicPrefix, diff.renames, core.quotepath, log.*, status.* ...), the config files are read DIRECTLY and refused unless every key is on this list.
const CONFIG_ALLOW = new Set(['core.repositoryformatversion', 'core.filemode', 'core.bare', 'core.logallrefupdates', 'core.ignorecase', 'core.precomposeunicode', 'core.symlinks',
  'user.name', 'user.email',
  // housekeeping that cannot alter what diff/log/rev-list report: gc.auto and gc.autodetach (background gc), receive.fsckobjects (stricter object checks)
  'gc.auto', 'gc.autodetach', 'receive.fsckobjects']);
const CONFIG_ALLOW_SUB = new Set(['remote.url', 'remote.fetch', 'branch.remote', 'branch.merge']); // section.<subsection>.key
function checkConfigText(text, label) {
  if (text.indexOf('\0') >= 0) throw new L.InputError(`${label}: binary config refused`);
  let section = null; let sub = null;
  for (const raw of text.split(/\r?\n/)) {
    if (/^\s*$/.test(raw) || /^\s*[#;]/.test(raw)) continue;
    let m = /^\s*\[([A-Za-z0-9-]+)(?:\s+"([^"\\]*)")?\]\s*$/.exec(raw);
    if (m) { section = m[1].toLowerCase(); sub = m[2] === undefined ? null : m[2]; if (section === 'include' || section === 'includeif') throw new L.InputError(`${label}: include sections refused`); continue; }
    m = /^\s*([A-Za-z][A-Za-z0-9-]*)\s*(?:=\s*(.*?))?\s*$/.exec(raw);
    if (!m || section === null) throw new L.InputError(`${label}: unparsable config line refused`);
    if (m[2] !== undefined && /\\$/.test(m[2])) throw new L.InputError(`${label}: continuation lines refused`);
    const key = m[1].toLowerCase();
    const ok = sub === null ? CONFIG_ALLOW.has(`${section}.${key}`) : CONFIG_ALLOW_SUB.has(`${section}.${key}`) && (section === 'remote' || section === 'branch');
    if (!ok) throw new L.InputError(`${label}: config key ${section}${sub === null ? '' : '.<' + 'name>'}.${key} is not on the allow-list: refused`);
  }
}
function checkRepoConfig(gitDirs) {
  for (const g of gitDirs) for (const f of ['config', 'config.worktree']) {
    const p = path.join(g, f);
    let st; try { st = fs.lstatSync(p); } catch (e) { continue; }
    if (!st.isFile() || st.size > L.MAX_JSON_BYTES) throw new L.InputError(`${f}: not a regular file or too large: refused`);
    checkConfigText(fs.readFileSync(p, 'utf8'), f);
  }
}
function collectGit(repo, base, head, opts = {}) {
  const hex = /^[0-9a-f]{40}$/;
  if (!hex.test(base) || !hex.test(head)) throw new L.InputError('git collector needs 40-hex base and head');
  // The repository must be a verifier-owned clone (contract section 2). Even so, repository config and replace refs are neutralized:
  // no replace objects, no signature/fsmonitor/external-diff/textconv/pager programs, no system or global config, scrubbed environment.
  const env = {
    PATH: process.env.PATH || '/usr/bin:/bin', HOME: '/nonexistent', LC_ALL: 'C', GIT_CONFIG_NOSYSTEM: '1',
    GIT_CONFIG_GLOBAL: process.platform === 'win32' ? 'NUL' : '/dev/null', GIT_NO_REPLACE_OBJECTS: '1', GIT_GRAFT_FILE: process.platform === 'win32' ? 'NUL' : '/dev/null', GIT_PAGER: 'cat', GIT_TERMINAL_PROMPT: '0', GIT_OPTIONAL_LOCKS: '0',
  };
  const pre = ['--no-replace-objects', '--no-pager', '-c', 'core.fsmonitor=false', '-c', 'log.showSignature=false', '-c', 'diff.external=', '-c', 'core.pager=cat',
    '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', '-c', 'core.commitGraph=false', '-c', 'diff.ignoreSubmodules=none', '-c', 'status.submoduleSummary=false',
    '-C', repo];
  const gitRaw = (args, opts) => execFileSync('git', [...pre, ...args], { maxBuffer: 16 * 1024 * 1024, timeout: 60000, encoding: 'utf8', env, stdio: ['ignore', 'pipe', 'ignore'], ...opts });
  // N1: refuse repositories carrying history overrides (grafts, shallow, replace refs, alternates) instead of trusting neutralisation alone.
  const gitDirs = [gitRaw(['rev-parse', '--git-dir']).trim(), gitRaw(['rev-parse', '--git-common-dir']).trim()].map((x) => path.resolve(repo, x));
  // R1(3): --repo must be the top level of the work tree (or the bare git dir itself): a subdirectory makes porcelain path-limit to a prefix.
  const isBare = gitRaw(['rev-parse', '--is-bare-repository']).trim() === 'true';
  const realRepo = fs.realpathSync(repo);
  if (isBare) { if (fs.realpathSync(gitDirs[0]) !== realRepo) throw new L.InputError('--repo is not the bare repository directory: refused'); }
  else {
    if (gitRaw(['rev-parse', '--show-prefix']).trim() !== '') throw new L.InputError('--repo is not the repository top level (show-prefix non-empty): refused');
    if (fs.realpathSync(gitRaw(['rev-parse', '--show-toplevel']).trim()) !== realRepo) throw new L.InputError('--repo is not the repository top level: refused');
  }
  // R1(1): config files read directly, allow-list only (the neutralisation above and below stays as defence in depth).
  if (!opts.unsafeSkipConfigCheck) checkRepoConfig([...new Set(gitDirs)]);
  const hasPath = (x) => gitDirs.some((g) => fs.existsSync(path.join(g, x)));
  for (const x of ['info/grafts', 'shallow', 'objects/info/alternates']) if (hasPath(x)) throw new L.InputError(`repository has ${x} (history override): refused`);
  if (gitRaw(['for-each-ref', '--count=1', 'refs/replace']).trim()) throw new L.InputError('repository has replace refs: refused');
  let anc = true;
  try { gitRaw(['merge-base', '--is-ancestor', base, head], { stdio: 'ignore' }); } catch (e) { anc = false; }
  const entries = L.parseRawDiffZ(gitRaw(['diff-tree', '-r', '--no-renames', '--raw', '-z', '--root', '--no-abbrev', '--no-relative', '--ignore-submodules=none', '--no-ext-diff', '--no-textconv', base, head]));
  const log = gitRaw(['log', '--no-show-signature', '--no-notes', '--format=%H%x00%B%x01', `${base}..${head}`]);
  const commits = log.split('\x01').map((x) => x.replace(/^\n/, '')).filter((x) => x.trim()).map((x) => { const i = x.indexOf('\0'); return { sha: x.slice(0, i), message: x.slice(i + 1) }; });
  return { git: { base_sha: base, head_sha: head, base_is_ancestor: anc, entries }, commits };
}


// ---------------------------------------------------------------------------------------------------------------------------------------------------------------------
// BROKER SIDE (review H1): the reservation worktree is owned and writable by the WORKER uid, the broker runs as another uid. Running git against that repository would execute whatever its
// (racing, swappable) .git/config says (core.sshCommand through a partial-clone lazy fetch, ext:: remotes, fsmonitor, hooks...): a worker-uid to broker-uid crossing, and a one-time config
// check is a check-then-use race. So git is NEVER run against the worker's repository and its config is never read:
//   1. HEAD is resolved by this code from the plain files (HEAD, loose ref or packed-refs; regular files only, bounded, strict ref syntax);
//   2. a broker-owned, private, EMPTY bare repository is created with a minimal config written HERE (no remote, no extensions, no hooks) and `objects/info/alternates` pointing at the worker's
//      object directory (read-only use of the objects: nothing in the worker's config, refs, grafts, shallow file or replace refs is consulted);
//   3. git runs against that snapshot with a scrubbed environment (no lazy fetch, no protocol allowed, no global/system config), async, bounded in time and output.
const { spawn } = require('child_process');
const os = require('os');
const HEX40 = /^[0-9a-f]{40}$/;
const SNAP_CONFIG = '[core]\n\trepositoryformatversion = 0\n\tbare = true\n\tfilemode = false\n';
const SNAP_ENV = { PATH: '/usr/bin:/bin', HOME: '/nonexistent', LC_ALL: 'C', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null', GIT_NO_REPLACE_OBJECTS: '1', GIT_GRAFT_FILE: '/dev/null', GIT_PAGER: 'cat',
  GIT_TERMINAL_PROMPT: '0', GIT_OPTIONAL_LOCKS: '0', GIT_NO_LAZY_FETCH: '1', GIT_ALLOW_PROTOCOL: 'none', GIT_ASKPASS: '/bin/false', SSH_ASKPASS: '/bin/false', GIT_EXTERNAL_DIFF: '' };
const SNAP_PRE = ['--no-replace-objects', '--no-pager', '-c', 'core.fsmonitor=false', '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', '-c', 'core.pager=cat', '-c', 'core.sshCommand=/bin/false',
  '-c', 'core.alternateRefsCommand=', '-c', 'diff.external=', '-c', 'log.showSignature=false', '-c', 'protocol.allow=never', '-c', 'protocol.ext.allow=never', '-c', 'protocol.file.allow=never', '-c', 'uploadpack.packObjectsHook=',
  '-c', 'core.commitGraph=false', '-c', 'gc.auto=0', '-c', 'diff.ignoreSubmodules=none'];
const MAX_FILE = 1 << 20; const MAX_COMMITS = 500;
function readRegular(file, max = MAX_FILE) {
  // review N1: open first (never block on a FIFO, never follow a symlink), then check the OPEN descriptor and read from it: nothing can be swapped between the check and the read
  const fd = fs.openSync(file, fs.constants.O_RDONLY | fs.constants.O_NOFOLLOW | fs.constants.O_NONBLOCK);
  try {
    const st = fs.fstatSync(fd); if (!st.isFile() || st.size > max) throw new L.InputError(`${path.basename(file)}: not a regular file or too large`);
    const buf = Buffer.alloc(st.size); let n = 0; while (n < st.size) { const r = fs.readSync(fd, buf, n, st.size - n, n); if (r <= 0) break; n += r; }
    return buf.toString('utf8', 0, n);
  } finally { fs.closeSync(fd); }
}
function gitDirsOf(wt) {
  const dot = path.join(wt, '.git'); const st = fs.lstatSync(dot);
  if (st.isDirectory()) return { gitDir: dot, commonDir: dot };
  // review N2: only a plain clone is accepted; a `.git` FILE (gitdir/commondir pointers) could point at any readable path
  throw new L.InputError('the reservation worktree must be a plain clone (.git is a directory)');
}
const REF_OK = (r) => /^refs\/[A-Za-z0-9._\/-]{1,200}$/.test(r) && !r.includes('..') && !r.includes('//') && !r.endsWith('/') && !r.endsWith('.lock') && !/\/\./.test(r);
function resolveRefSha(dirs, ref) {
  // `ref` is a full ref name; a loose ref that is not 40 hex (for example a symbolic `ref: ...`) is NOT followed
  if (!REF_OK(ref)) throw new L.InputError('not a plain reference name');
  for (const d of [dirs.commonDir, dirs.gitDir]) {
    let v = null; try { v = readRegular(path.join(d, ref), 256).trim(); } catch (e) { /* not a loose ref here */ }
    if (v !== null) { if (HEX40.test(v)) return v; throw new L.InputError('the reference is not a plain commit id (symbolic or malformed)'); }
  }
  try { for (const l of readRegular(path.join(dirs.commonDir, 'packed-refs'), 8 << 20).split('\n')) { const x = /^([0-9a-f]{40}) (\S+)$/.exec(l); if (x && x[2] === ref) return x[1]; } } catch (e) { /* none */ }
  return null;
}
function resolveHeadSha(dirs) {
  const head = readRegular(path.join(dirs.gitDir, 'HEAD'), 4096).trim();
  if (HEX40.test(head)) return head;
  const m = /^ref: (\S+)$/.exec(head); if (!m || !REF_OK(m[1])) throw new L.InputError('HEAD is not a plain branch reference');
  const v = resolveRefSha(dirs, m[1]); if (v) return v;
  throw new L.InputError('HEAD does not resolve to a commit');
}
function runGit(snap, args, { timeoutMs = 60000, maxBytes = 16 * 1024 * 1024 } = {}) {
  return new Promise((resolve, reject) => {
    const c = spawn('git', [...SNAP_PRE, '--git-dir', snap, ...args], { env: { ...SNAP_ENV, GIT_DIR: snap }, cwd: snap, stdio: ['ignore', 'pipe', 'ignore'] });
    const chunks = []; let n = 0; let done = false;
    const fail = (e) => { if (!done) { done = true; clearTimeout(t); try { c.kill('SIGKILL'); } catch (x) { /* gone */ } reject(e); } };
    const t = setTimeout(() => fail(new L.InputError('git timed out')), timeoutMs);
    c.stdout.on('data', (d) => { n += d.length; if (n > maxBytes) fail(new L.InputError('git output too large')); else chunks.push(d); });
    c.on('error', (e) => fail(new L.InputError(`git failed to start: ${e.code}`)));
    c.on('close', (code) => { if (done) return; done = true; clearTimeout(t); resolve({ code, out: Buffer.concat(chunks).toString('utf8') }); });
  });
}
// Shared by collectSnapshot (async) and the owner-side export-bundle tool (sync): ONE audited snapshot implementation. Returns { snap, dirs, objs, cleanup }.
function createSnapshot(wt) {
  const dirs = gitDirsOf(wt);
  const objs = path.join(dirs.commonDir, 'objects'); const ost = fs.lstatSync(objs);
  if (fs.existsSync(path.join(objs, 'info', 'alternates'))) throw new L.InputError('the worktree object directory has alternates: refused');   // review N2: no chained object stores
  if (!ost.isDirectory() || objs.includes('\n')) throw new L.InputError('the object directory is not a plain directory');
  const snap = fs.mkdtempSync(path.join(os.tmpdir(), 'lssnap-'));
  const cleanup = () => fs.rmSync(snap, { recursive: true, force: true });
  try {
    fs.chmodSync(snap, 0o700); fs.mkdirSync(path.join(snap, 'objects', 'info'), { recursive: true }); fs.mkdirSync(path.join(snap, 'refs'));
    fs.writeFileSync(path.join(snap, 'HEAD'), 'ref: refs/heads/snapshot\n');
    fs.writeFileSync(path.join(snap, 'config'), SNAP_CONFIG);
    fs.writeFileSync(path.join(snap, 'objects', 'info', 'alternates'), `${objs}\n`);
  } catch (e) { cleanup(); throw e; }
  return { snap, dirs, objs, cleanup };
}
// synchronous git on the snapshot with the same scrubbed environment and overrides as the async runner
function runGitSync(snap, args, { timeoutMs = 120000, maxBytes = 64 * 1024 * 1024 } = {}) {
  const { spawnSync } = require('child_process');
  return spawnSync('git', [...SNAP_PRE, '--git-dir', snap, ...args], { env: { ...SNAP_ENV, GIT_DIR: snap }, cwd: snap, encoding: 'utf8', timeout: timeoutMs, maxBuffer: maxBytes });
}
async function collectSnapshot(wt, base) {
  if (!HEX40.test(base)) throw new L.InputError('base must be 40 hex');
  const { snap, dirs, cleanup } = createSnapshot(wt);
  try {
    const head = resolveHeadSha(dirs);
    let anc = true; const m = await runGit(snap, ['merge-base', '--is-ancestor', base, head]);
    if (m.code === 1) anc = false; else if (m.code !== 0) throw new L.InputError('the base or head commit cannot be read from the worktree objects');
    const dt = await runGit(snap, ['diff-tree', '-r', '--no-renames', '--raw', '-z', '--root', '--no-abbrev', '--no-relative', '--ignore-submodules=none', '--no-ext-diff', '--no-textconv', base, head]);
    if (dt.code !== 0) throw new L.InputError('diff-tree failed');
    const lg = await runGit(snap, ['log', '--no-show-signature', '--no-notes', `--max-count=${MAX_COMMITS + 1}`, '--format=%H%x00%B%x01', `${base}..${head}`]);
    if (lg.code !== 0) throw new L.InputError('log failed');
    const commits = lg.out.split('\x01').map((x) => x.replace(/^\n/, '')).filter((x) => x.trim()).map((x) => { const i = x.indexOf('\0'); return { sha: x.slice(0, i), message: x.slice(i + 1) }; });
    if (commits.length > MAX_COMMITS) throw new L.InputError(`more than ${MAX_COMMITS} commits since base: refused`);
    return { git: { base_sha: base, head_sha: head, base_is_ancestor: anc, entries: L.parseRawDiffZ(dt.out) }, commits };
  } finally { cleanup(); }
}
module.exports = { collectGit, checkConfigText, checkRepoConfig, collectSnapshot, createSnapshot, runGitSync, resolveRefSha, resolveHeadSha, SNAP_ENV, SNAP_PRE, SNAP_CONFIG };
