#!/usr/bin/env node
'use strict';
// Local SDK delegation verifier (docs/LOCAL-SDK-VERIFIER-CONTRACT.md). Runs unprivileged, Node built-ins only.
// Decision logic is pure (scripts/ops/local-sdk/lib.js); this file only reads explicit inputs and prints one JSON verdict.
const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');
const L = require('./local-sdk/lib');

const COMMANDS = ['validate', 'claim', 'check-diff', 'check-checkpoint', 'check-fence', 'check-reclaim', 'check-lock', 'verify-push'];
const VALUE_FLAGS = ['reservation', 'facts', 'claim', 'lock-json', 'remote-head', 'checkpoint', 'git-facts', 'repo', 'head', 'commits', 'reclaim-facts',
  'now', 'branch', 'cloud-login', 'current-token', 'previous-checkpoint-time', 'resource-facts'];
const BOOL_FLAGS = ['pushed', 'authoring', 'github', 'require-checkpoint'];

class UsageError extends Error {}

function parseArgs(argv) {
  const a = { _: [] };
  for (let i = 0; i < argv.length; i++) {
    const t = argv[i];
    if (!t.startsWith('--')) { a._.push(t); continue; }
    const k = t.slice(2);
    if (BOOL_FLAGS.includes(k)) a[k] = true;
    else if (VALUE_FLAGS.includes(k)) { if (i + 1 >= argv.length) throw new UsageError(`--${k} needs a value`); a[k] = argv[++i]; }
    else throw new UsageError(`unknown option --${k}`);
  }
  return a;
}
function readInput(file, label, stdinCache) {
  let text;
  try {
    if (file === '-') { if (stdinCache.used) throw new L.InputError('stdin already consumed'); stdinCache.used = true; text = fs.readFileSync(0, 'utf8'); }
    else {
      const st = fs.statSync(file);
      if (!st.isFile() || st.size > L.MAX_JSON_BYTES) throw new L.InputError(`${label}: not a regular file or too large`);
      text = fs.readFileSync(file, 'utf8');
    }
  } catch (e) { if (e instanceof L.InputError) throw e; throw new L.InputError(`${label}: unreadable`); }
  return { text, obj: L.parseJsonText(text, label) };
}
function resolveNow(a) {
  if (a.now === undefined) return Date.now();
  const n = L.ts(a.now);
  if (Number.isNaN(n)) throw new UsageError('--now must be strict UTC YYYY-MM-DDTHH:MM:SSZ');
  return n;
}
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
    '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', '-c', 'core.commitGraph=false', '-c', 'diff.ignoreSubmodules=none', '-c', 'status.submoduleSummary=false', '-C', repo];
  const gitRaw = (args, opts) => execFileSync('git', [...pre, ...args], { maxBuffer: 16 * 1024 * 1024, encoding: 'utf8', env, stdio: ['ignore', 'pipe', 'ignore'], ...opts });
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

function run(argv, stdinCache = {}) {
  const a = parseArgs(argv);
  const command = a._[0];
  if (!COMMANDS.includes(command) || a._.length !== 1) throw new UsageError(`command must be one of: ${COMMANDS.join(', ')}`);
  if (!a.reservation) throw new UsageError('--reservation <file|-> is required');
  const now = resolveNow(a);
  const nowIso = new Date(now).toISOString().slice(0, 19) + 'Z';
  const rawR = readInput(a.reservation, 'reservation', stdinCache);
  const rsv = rawR.obj;
  const facts = a.facts ? readInput(a.facts, 'facts', stdinCache).obj : {};
  const opt = (flag, key, label) => { if (a[flag]) facts[key] = readInput(a[flag], label, stdinCache).obj; };
  opt('claim', 'claim', 'claim'); opt('lock-json', 'lock', 'lock'); opt('checkpoint', 'checkpoint', 'checkpoint');
  opt('git-facts', 'git', 'git-facts'); opt('reclaim-facts', 'reclaim', 'reclaim-facts'); opt('resource-facts', 'resource_manager', 'resource-facts');
  if (a.commits) { const c = readInput(a.commits, 'commits', stdinCache).obj; facts.commits = c.commits; if (c.comments !== undefined) facts.comments = c.comments; }
  if (a.branch) facts.branch = a.branch;
  if (a['remote-head']) facts.remote_head = a['remote-head'];
  if (a['previous-checkpoint-time']) facts.previous_checkpoint_time = a['previous-checkpoint-time'];
  if (a.repo) { if (!a.head) throw new UsageError('--repo needs --head'); const g = collectGit(a.repo, String(rsv.base_sha), a.head); facts.git = g.git; facts.commits = g.commits; if (!facts.comments) facts.comments = []; }
  if (a.github) throw new UsageError('--github mode is not implemented in this version; supply facts files (offline contract)');
  const cloudLogin = a['cloud-login'] || facts.expected_cloud_login;
  const pushed = a.pushed === true || facts.pushed === true;
  const outFacts = { now: nowIso, reservation_id: typeof rsv.reservation_id === 'string' ? rsv.reservation_id : null, pushed };
  const reasons = [];

  // Reservation shape and authenticity come first for every command: a reservation that is not valid and attested authorizes nothing.
  const allowExpired = command === 'check-reclaim' || command === 'check-lock';
  const vr = L.validateReservation(rsv, now, { allowExpired });
  reasons.push(...vr);
  if (vr.some((r) => r.code === 'SCHEMA_INVALID')) return L.finish(command, reasons, outFacts, { pushed });

  if (a.authoring && command === 'validate') outFacts.attested = false;
  else {
    const at = L.checkAttestation(rsv, rawR.text === undefined ? undefined : Buffer.from(rawR.text, 'utf8'), facts, cloudLogin);
    reasons.push(...at); outFacts.attested = at.length === 0;
    const ef = L.enforcementFacts(facts, cloudLogin);
    reasons.push(...ef.reasons); outFacts.enforcement_effective = ef.effective;
  }
  const curTok = a['current-token'] !== undefined ? Number(a['current-token']) : undefined;
  if (a['current-token'] !== undefined && !/^[0-9]{1,7}$/.test(a['current-token'])) throw new UsageError('--current-token must be a positive integer');

  const needActive = ['claim', 'check-diff', 'check-checkpoint', 'check-fence', 'verify-push'].includes(command);
  if (needActive) reasons.push(...L.activeStatus(rsv, command === 'claim' ? ['RESERVED'] : command === 'verify-push' ? ['IN_PROGRESS'] : ['IN_PROGRESS', 'RESERVED']));
  const sub = {
    lock: () => reasons.push(...L.checkLock(rsv, facts.lock)),
    claim: () => reasons.push(...L.checkClaim(rsv, facts.claim, facts, now)),
    diff: () => {
      reasons.push(...L.checkDiff(rsv, facts.git, facts.branch));
      if (facts.push_time !== undefined) { const p = L.ts(facts.push_time); if (Number.isNaN(p)) reasons.push(L.R('INPUT_INVALID', 'push_time invalid')); else if (p > L.ts(rsv.expires_at)) reasons.push(L.R('EXPIRED', 'push after expires_at')); }
      if (facts.git && Array.isArray(facts.git.entries)) outFacts.changed_paths = facts.git.entries.length;
      if (facts.git && typeof facts.git.head_sha === 'string') outFacts.head = facts.git.head_sha;
    },
    fence: () => reasons.push(...L.checkFence(rsv, facts, curTok)),
    checkpoint: () => {
      reasons.push(...L.checkCheckpoint(rsv, facts.checkpoint, facts.remote_head, now, { previous_time: facts.previous_checkpoint_time, resource_manager: facts.resource_manager, previous_cost: facts.previous_cost }));
      if (facts.git && facts.checkpoint && facts.git.head_sha !== facts.checkpoint.head) reasons.push(L.R('HEAD_MISMATCH', 'checkpoint head differs from the diffed head'));
    },
    reclaim: () => reasons.push(...L.checkReclaim(rsv, facts.reclaim, now, facts.lock)),
  };
  if (command === 'check-lock') sub.lock();
  else if (command === 'claim') { sub.claim(); sub.lock(); }
  else if (command === 'check-diff') sub.diff();
  else if (command === 'check-fence') sub.fence();
  else if (command === 'check-checkpoint') sub.checkpoint();
  else if (command === 'check-reclaim') sub.reclaim();
  else if (command === 'verify-push') {
    sub.lock(); sub.diff(); sub.fence();
    if (facts.checkpoint !== undefined || a['require-checkpoint']) sub.checkpoint();
  }
  return L.finish(command, reasons, outFacts, { pushed });
}

function main(argv) {
  let res;
  try { res = run(argv); }
  catch (e) {
    if (e instanceof UsageError) res = { exit: 2, verdict: { schema: 'hasm-local-sdk-verdict/1', command: argv[0] || null, verdict: 'ERROR', code: 'USAGE', reasons: [L.R('USAGE', e.message)], facts: {} } };
    else if (e instanceof L.InputError) res = { exit: 3, verdict: { schema: 'hasm-local-sdk-verdict/1', command: argv[0] || null, verdict: 'ERROR', code: 'INPUT_INVALID', reasons: [L.R('INPUT_INVALID', e.message)], facts: {} } };
    else res = { exit: 3, verdict: { schema: 'hasm-local-sdk-verdict/1', command: argv[0] || null, verdict: 'ERROR', code: 'INTERNAL', reasons: [L.R('INTERNAL', e && e.message ? e.message : 'unknown')], facts: {} } };
  }
  process.stdout.write(JSON.stringify(res.verdict) + '\n');
  return res.exit;
}

if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { run, main, parseArgs, collectGit };
