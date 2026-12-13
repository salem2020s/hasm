'use strict';
// The hardened local git collector (config allow-list, no replace/graft/alternates/shallow, neutralised hooks/pager/fsmonitor/external diff, fixed argv, bounded output and time).
// It lives inside the Local SDK package so the installed release carries it: the verifier (scripts/ops/local-sdk-verify.js) uses it for `--repo`, and the broker uses it
// (resolveHead mode) to DERIVE checkpoint facts from the reservation worktree on the trusted side. Moved verbatim from the verifier; the only additions are timeout, resolveHead and safe.directory.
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
  // opts.resolveHead (trusted-side callers, e.g. the broker): HEAD is read from the repository itself with the SAME hardened invocation; a caller-supplied head is never trusted.
  if (!hex.test(base) || (!opts.resolveHead && !hex.test(head))) throw new L.InputError('git collector needs 40-hex base and head');
  // The repository must be a verifier-owned clone (contract section 2). Even so, repository config and replace refs are neutralized:
  // no replace objects, no signature/fsmonitor/external-diff/textconv/pager programs, no system or global config, scrubbed environment.
  const env = {
    PATH: process.env.PATH || '/usr/bin:/bin', HOME: '/nonexistent', LC_ALL: 'C', GIT_CONFIG_NOSYSTEM: '1',
    GIT_CONFIG_GLOBAL: process.platform === 'win32' ? 'NUL' : '/dev/null', GIT_NO_REPLACE_OBJECTS: '1', GIT_GRAFT_FILE: process.platform === 'win32' ? 'NUL' : '/dev/null', GIT_PAGER: 'cat', GIT_TERMINAL_PROMPT: '0', GIT_OPTIONAL_LOCKS: '0',
  };
  const pre = ['--no-replace-objects', '--no-pager', '-c', 'core.fsmonitor=false', '-c', 'log.showSignature=false', '-c', 'diff.external=', '-c', 'core.pager=cat',
    '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', '-c', 'core.commitGraph=false', '-c', 'diff.ignoreSubmodules=none', '-c', 'status.submoduleSummary=false',
    // trusted-side callers (the broker uid reading a worker-owned worktree): git refuses a repository owned by another uid unless safe.directory names it on the COMMAND LINE (the only place it is honoured here: no global/system config)
    ...(opts.resolveHead ? ['-c', `safe.directory=${path.resolve(repo)}`] : []), '-C', repo];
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
  if (opts.resolveHead) { head = gitRaw(['rev-parse', '--verify', '--end-of-options', 'HEAD^{commit}']).trim(); if (!hex.test(head)) throw new L.InputError('HEAD of the repository is not a commit: refused'); }
  let anc = true;
  try { gitRaw(['merge-base', '--is-ancestor', base, head], { stdio: 'ignore' }); } catch (e) { anc = false; }
  const entries = L.parseRawDiffZ(gitRaw(['diff-tree', '-r', '--no-renames', '--raw', '-z', '--root', '--no-abbrev', '--no-relative', '--ignore-submodules=none', '--no-ext-diff', '--no-textconv', base, head]));
  const log = gitRaw(['log', '--no-show-signature', '--no-notes', '--format=%H%x00%B%x01', `${base}..${head}`]);
  const commits = log.split('\x01').map((x) => x.replace(/^\n/, '')).filter((x) => x.trim()).map((x) => { const i = x.indexOf('\0'); return { sha: x.slice(0, i), message: x.slice(i + 1) }; });
  return { git: { base_sha: base, head_sha: head, base_is_ancestor: anc, entries }, commits };
}

module.exports = { collectGit, checkConfigText, checkRepoConfig };
