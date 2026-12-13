#!/usr/bin/env node
'use strict';
// local-sdk-task: the WORKER-side command line (runs as the unprivileged worker uid inside WSL; talks to the broker ONLY through the admission socket).
// Every command prints ONE JSON line (schema hasm-local-sdk-task/1) and exits 0 ok | 2 usage | 3 error | 16/17 refused by the verifier or the broker. No GitHub write exists here:
// `fetch` is a read-only git fetch; `checkpoint` pushes ONLY the reservation branch (the worker's own branch) and writes the [LOCAL-SYNC] text to a file for the owner/console.
const fs = require('fs');
const net = require('net');
const path = require('path');
const { spawnSync } = require('child_process');
const L = require('../lib.js');

const DEFAULT_CONFIG = '/etc/hasm-sdk/broker.json';
const GIT = ['/usr/bin/git', '/usr/local/bin/git', '/bin/git'].find((x) => fs.existsSync(x)) || 'git';
// ---- git: ONLY through gitSafe (review NEW-H1). The repository config is attacker data: it is read DIRECTLY and refused unless every key is on the verifier collector's
// allow-list (copied from scripts/ops/local-sdk-verify.js, which this package must not edit), and git runs with neutralised config/env and fixed argv built here.
const CONFIG_ALLOW = new Set(['core.repositoryformatversion', 'core.filemode', 'core.bare', 'core.logallrefupdates', 'core.ignorecase', 'core.precomposeunicode', 'core.symlinks', 'user.name', 'user.email', 'gc.auto', 'gc.autodetach', 'receive.fsckobjects']);
const CONFIG_ALLOW_SUB = new Set(['remote.url', 'remote.fetch', 'branch.remote', 'branch.merge']);
function checkConfigText(text, label) {
  if (text.indexOf('\0') >= 0) throw new Error(`${label}: binary config refused`);
  let section = null; let sub = null;
  for (const raw of text.split(/\r?\n/)) {
    if (/^\s*$/.test(raw) || /^\s*[#;]/.test(raw)) continue;
    let m = /^\s*\[([A-Za-z0-9-]+)(?:\s+"([^"\\]*)")?\]\s*$/.exec(raw);
    if (m) { section = m[1].toLowerCase(); sub = m[2] === undefined ? null : m[2]; if (section === 'include' || section === 'includeif') throw new Error(`${label}: include sections refused`); continue; }
    m = /^\s*([A-Za-z][A-Za-z0-9-]*)\s*(?:=\s*(.*?))?\s*$/.exec(raw);
    if (!m || section === null) throw new Error(`${label}: unparsable config line refused`);
    if (m[2] !== undefined && /\\$/.test(m[2])) throw new Error(`${label}: continuation lines refused`);
    const key = m[1].toLowerCase();
    const ok = sub === null ? CONFIG_ALLOW.has(`${section}.${key}`) : CONFIG_ALLOW_SUB.has(`${section}.${key}`) && (section === 'remote' || section === 'branch');
    if (!ok) throw new Error(`${label}: config key ${section}.${key} is not on the allow-list: refused`);
  }
}
function gitDirs(wt) {
  const dot = path.join(wt, '.git'); let st; try { st = fs.lstatSync(dot); } catch (e) { return [wt]; }   // a bare repository is its own git dir
  const dirs = [];
  if (st.isDirectory()) dirs.push(dot);
  else { const m = /^gitdir: (.+)$/m.exec(fs.readFileSync(dot, 'utf8')); if (!m) throw new Error('.git file unreadable'); const g = path.resolve(wt, m[1].trim()); dirs.push(g); try { dirs.push(path.resolve(g, fs.readFileSync(path.join(g, 'commondir'), 'utf8').trim())); } catch (e) { /* no commondir */ } }
  return dirs;
}
function checkRepoConfig(wt) {
  for (const g of gitDirs(wt)) for (const f of ['config', 'config.worktree']) {
    const p = path.join(g, f); let st; try { st = fs.lstatSync(p); } catch (e) { continue; }
    if (!st.isFile() || st.size > 1 << 20) throw new Error(`${f}: not a regular file or too large: refused`);
    checkConfigText(fs.readFileSync(p, 'utf8'), f);
  }
}
const GENV = { PATH: '/usr/bin:/bin:/usr/local/bin', GIT_TERMINAL_PROMPT: '0', GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null', GIT_NO_REPLACE_OBJECTS: '1', GIT_PAGER: 'cat', GIT_OPTIONAL_LOCKS: '0', HOME: '/nonexistent', LANG: 'C', LC_ALL: 'C' };
const PRE = ['--no-replace-objects', '--no-pager', '-c', 'core.fsmonitor=false', '-c', 'core.hooksPath=/dev/null', '-c', 'core.attributesFile=/dev/null', '-c', 'core.pager=cat', '-c', 'diff.external=', '-c', 'log.showSignature=false',
  '-c', 'commit.gpgsign=false', '-c', 'status.submoduleSummary=false', '-c', 'core.commitGraph=false', '-c', 'protocol.ext.allow=never', '-c', 'protocol.file.allow=user'];
const checked = new Set();
function gitSafe(cwd, ...a) {
  if (!checked.has(cwd)) { checkRepoConfig(cwd); checked.add(cwd); }
  return spawnSync(GIT, [...PRE, '-C', cwd, ...a], { encoding: 'utf8', env: GENV, maxBuffer: 64 * 1024 * 1024 });
}
const git = gitSafe;
const out = (o, code = 0) => { process.stdout.write(JSON.stringify({ schema: 'hasm-local-sdk-task/1', ...o }) + '\n'); process.exitCode = code; };

function parse(argv) { const a = { _: [] }; for (let i = 0; i < argv.length; i++) { const t = argv[i]; if (t.startsWith('--')) { const n = argv[i + 1]; if (n === undefined || n.startsWith('--')) a[t.slice(2)] = true; else { a[t.slice(2)] = n; i++; } } else a._.push(t); } return a; }
function need(a, k) { if (a[k] === undefined || a[k] === true) throw Object.assign(new Error(`--${k} is required`), { code: 2 }); return a[k]; }
function readRsv(file) { const text = L.readTextFileTolerant(file); const rsv = L.parseJsonText(text, 'reservation'); return { rsv, text }; }
// --reservation <file> (WSL path) or --reservation-b64 <base64 of the file text>, so a Windows console never has to share a path with WSL
function readRsvArg(a) { if (a['reservation-b64'] && a['reservation-b64'] !== true) { const text = L.decodeTextTolerant(Buffer.from(String(a['reservation-b64']), 'base64')); return { rsv: L.parseJsonText(text, 'reservation'), text }; } return readRsv(need(a, 'reservation')); }
function socketPath(cfgFile) { const c = JSON.parse(L.readTextFileTolerant(cfgFile)); const p = c.admission && c.admission.socket_path; if (!p) throw new Error('admission.socket_path is not configured'); return p; }
function request(sock, obj, timeoutMs = 130000) {
  return new Promise((res, rej) => {
    const c = net.connect(sock); let b = ''; const t = setTimeout(() => { c.destroy(); rej(new Error('admission request timed out')); }, timeoutMs);
    c.on('error', (e) => { clearTimeout(t); rej(new Error(`cannot reach the broker (${e.code})`)); });
    c.on('data', (d) => { b += d; if (b.length > 1 << 20) c.destroy(); });
    c.on('close', () => { clearTimeout(t); try { res(JSON.parse(b)); } catch (e) { rej(new Error('the broker closed the connection without an answer (peer not allowed, rate limit or listener down)')); } });
    c.on('connect', () => c.write(JSON.stringify({ v: 1, ...obj }) + '\n'));
  });
}
const pathCheck = (rsv, rel) => {
  const base = typeof rel === 'string' ? rel : '';
  return L.checkDiff(rsv, { entries: [{ status: 'M', mode_old: '100644', mode_new: '100644', path: base }], base_sha: rsv.base_sha, base_is_ancestor: true, head_sha: '0'.repeat(40) }, rsv.branch);
};
// Maps an absolute or relative tool path to a path relative to the worktree; refuses anything outside (also via ..) BEFORE the verifier looks at it.
function relToWorktree(wt, p) {
  if (typeof p !== 'string' || !p) return null;
  const abs = path.resolve(wt, p); const root = path.resolve(wt);
  if (abs !== root && !abs.startsWith(root + path.sep)) return null;
  return path.relative(root, abs).split(path.sep).join('/');
}

// Worker-side checks use the ROOT-HELD reservation (review NEW-L6): the file the console passes (a Windows-user-writable file) only names the reservation; the broker's stored
// copy decides. A supplied copy that differs materially from the stored one is refused. `--trust-supplied` exists only for tests (HASM_SDK_ENV=test).
async function rootRsv(a, ask) {
  const { rsv: supplied } = readRsvArg(a);
  if (a['trust-supplied']) { if (process.env.HASM_SDK_ENV !== 'test') throw Object.assign(new Error('--trust-supplied is refused outside the test environment'), { code: 17 }); return { rsv: supplied, live: { status: 'IN_PROGRESS', token: Number(a['test-token'] || supplied.fencing_token) } }; }
  const r = await ask({ op: 'reservation', reservation_id: supplied.reservation_id });
  if (!r.ok) throw Object.assign(new Error(`the broker does not hold this reservation: ${r.error || 'unknown'}`), { code: 17 });
  const strip = (x) => JSON.stringify({ ...x, status: undefined });
  if (strip(r.reservation) !== strip(supplied) && JSON.stringify(Object.keys(r.reservation).sort().map((k) => [k, k === 'status' ? 0 : r.reservation[k]])) !== JSON.stringify(Object.keys(supplied).sort().map((k) => [k, k === 'status' ? 0 : supplied[k]]))) throw Object.assign(new Error('the reservation file differs from the broker copy (refused)'), { code: 17 });
  return { rsv: r.reservation, live: { status: r.status, token: r.token } };
}
// F-06: a missing or non-git worktree gets one clear error instead of a misleading git failure.
function worktreeError(wt) {
  if (typeof wt !== 'string' || !path.isAbsolute(wt) || !fs.existsSync(wt)) return `the reservation worktree ${String(wt).slice(0, 150)} does not exist: the owner must prepare it first (clone at base_sha on the reservation branch, owned by the worker uid)`;
  if (!fs.existsSync(path.join(wt, '.git'))) return `the reservation worktree ${wt} is not a git repository (no .git): the owner must prepare it first`;
  return null;
}
// V-23: the [LOCAL-SYNC] comment text carries the strict `Local-SDK-Fence: <reservation_id>:<token>` line the verifier contract requires for checkpoint comments.
function syncText(rsv, token, head, branch, checkpoint, cost, ok) {
  return ['[LOCAL-SYNC]', `reservation: ${rsv.reservation_id}`, `token: ${token}`, `head: ${head}`, `branch: ${branch}`, `time: ${checkpoint.time}`, `cost: tokens=${cost.tokens} usd=${cost.usd} (reported, no cap)`, `tests: ${checkpoint.tests}`, `result: ${ok ? 'accepted' : 'REFUSED'}`, `Local-SDK-Fence: ${rsv.reservation_id}:${token}`, ''].join('\n');
}
async function main(argv) {
  const a = parse(argv); const cmd = a._[0]; const cfg = a.config || DEFAULT_CONFIG;
  const sock = () => socketPath(cfg);
  const ask = async (o) => request(sock(), o);
  switch (cmd) {
    case 'fetch': {   // read-only: git fetch of the coordination branch (or a local reservation file), staged into --out; the owner/lead issues (reserves) them
      const outDir = need(a, 'out'); fs.mkdirSync(outDir, { recursive: true, mode: 0o700 }); const staged = [];
      if (a.file) { const { rsv, text } = readRsv(a.file); const f = path.join(outDir, `${rsv.reservation_id}.json`); fs.writeFileSync(f, text, { mode: 0o600 }); staged.push({ reservation_id: rsv.reservation_id, file: f }); }
      else {
        const repo = need(a, 'repo'); const branch = a.branch || 'local-sdk-coordination';
        if (!/^[A-Za-z0-9._\/-]{1,100}$/.test(branch)) throw new Error('branch name invalid');
        const f = git(repo, 'fetch', '--no-tags', '--no-recurse-submodules', 'origin', branch); if (f.status !== 0) throw new Error(`git fetch failed: ${(f.stderr || '').trim().slice(0, 200)}`);
        const ls = git(repo, 'ls-tree', '-r', '--name-only', 'FETCH_HEAD', '--', 'docs/local-sdk/reservations/');
        for (const n of ls.stdout.split('\n').filter((x) => /^docs\/local-sdk\/reservations\/RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}\.json$/.test(x))) {
          const sh = git(repo, 'show', `FETCH_HEAD:${n}`); if (sh.status !== 0) continue;
          const rid = path.basename(n, '.json'); const file = path.join(outDir, `${rid}.json`); fs.writeFileSync(file, sh.stdout, { mode: 0o600 }); staged.push({ reservation_id: rid, file });
        }
      }
      return out({ ok: true, staged });
    }
    case 'validate': { const { rsv } = readRsvArg(a); const reasons = L.validateReservation(rsv, Date.now()); return out({ ok: reasons.length === 0, reasons }, reasons.length ? 16 : 0); }
    case 'path-check': {
      const { rsv } = await rootRsv(a, ask); const rel = relToWorktree(rsv.worktree, need(a, 'path'));
      if (rel === null) return out({ allowed: false, reasons: [{ code: 'PATH_OUTSIDE_WORKTREE', detail: String(a.path).slice(0, 200) }] }, 17);
      const reasons = pathCheck(rsv, rel); return out({ allowed: reasons.length === 0, path: rel, reasons }, reasons.length ? 17 : 0);
    }
    case 'session': {   // long-lived WSL-side identity of ONE console window: registers PID+start time, heartbeats, deregisters when stdin closes or on SIGTERM/SIGINT (also after a fault)
      const agent = need(a, 'agent'); const { procStart } = require('../broker/util');
      const reg = await ask({ op: 'register', agent, pid: process.pid, start: procStart(process.pid) });
      out({ ok: !!reg.ok, event: 'registered', agent, pid: process.pid, reply: reg }, reg.ok ? 0 : 17); if (!reg.ok) return;
      const hb = setInterval(() => { ask({ op: 'heartbeat', agent }).catch(() => {}); }, Number(a.interval || 60) * 1000);
      let done = false; const end = async () => { if (done) return; done = true; clearInterval(hb); let r; try { r = await ask({ op: 'deregister', agent }); } catch (e) { r = { ok: false, error: e.message }; } out({ ok: true, event: 'deregistered', agent, reply: r }); process.exit(0); };
      process.stdin.on('end', end); process.stdin.on('close', end); process.stdin.resume(); process.on('SIGTERM', end); process.on('SIGINT', end);
      return;
    }
    case 'status': return out(await ask({ op: 'status' }));
    case 'register': return out(await ask({ op: 'register', agent: need(a, 'agent'), pid: Number(need(a, 'pid')), ...(a.start ? { start: String(a.start) } : {}) }));
    case 'heartbeat': return out(await ask({ op: 'heartbeat', agent: need(a, 'agent') }));
    case 'deregister': return out(await ask({ op: 'deregister', agent: need(a, 'agent') }));
    case 'claim': { const r = await ask({ op: 'claim', reservation_id: need(a, 'reservation-id') }); return out(r, r.ok ? 0 : 17); }
    case 'admit': { const r = await ask({ op: 'admit', agent: need(a, 'agent'), job: need(a, 'job'), reservation_id: need(a, 'reservation-id'), fencing_token: Number(need(a, 'fencing-token')), ...(a['pg-workers'] ? { pg_workers: Number(a['pg-workers']) } : {}) }); return out(r, r.ok ? 0 : 17); }
    case 'release': return out(await ask({ op: 'release', job: need(a, 'job') }));
    case 'pause': return out(await ask({ op: 'pause_admission' }));
    case 'resume': return out(await ask({ op: 'resume_admission' }));
    case 'pg-run': {   // ask for ONE shard run; the root-side drain re-authorises it; optionally wait for the result
      const rid = need(a, 'reservation-id'); const shard = need(a, 'shard');
      const q = await ask({ op: 'pg_request', reservation_id: rid, shard }); if (!q.ok) return out(q, 17);
      const until = Date.now() + (Number(a.wait || 0) * 1000);
      for (;;) { const r = await ask({ op: 'pg_result', reservation_id: rid, shard }); if (!r.pending && r.result) return out({ ok: true, result: r.result }, r.result.exit === 0 ? 0 : 1); if (Date.now() >= until) return out({ ok: true, pending: true, queued: q.queued }); await new Promise((x) => setTimeout(x, 2000)); }
    }
    case 'brief': {
      const { rsv } = await rootRsv(a, ask); const st = (await ask({ op: 'status' })).status; const live = st && st.reservations && st.reservations[rsv.reservation_id];
      if (!live || live.status !== 'IN_PROGRESS') return out({ ok: false, error: 'the reservation is not IN_PROGRESS in the broker (claim it first)' }, 17);
      const token = live.token; const f = need(a, 'out');
      const md = [`# Local SDK task brief: ${rsv.task_id} (${rsv.reservation_id})`, '',
        '> The SDK tool restrictions are application guards, not an operating-system sandbox. Work only inside the worktree below.', '',
        `- Goal / acceptance: ${rsv.acceptance.map((x) => `\n  - ${x}`).join('')}`, `- Base SHA: ${rsv.base_sha}`, `- Branch (push only this): ${rsv.branch}`, `- Worktree (your cwd): ${rsv.worktree}`,
        `- Expected tests: ${rsv.expected_tests.join(', ')}`, `- Resources: ${JSON.stringify(rsv.resources)}`, `- Expires at: ${rsv.expires_at}; checkpoint at least every ${rsv.checkpoint_interval_min} minutes`, '',
        '## Allowed files (everything else is denied by the path hook and rejected by the verifier)', ...rsv.allowed_files.map((g) => `- \`${g}\``), '',
        '## FORBIDDEN (always, in addition to the built-in list)', ...(rsv.forbidden.length ? rsv.forbidden.map((g) => `- \`${g}\``) : ['- (none beyond the built-in list: .github/**, CLAUDE.md, tools/verify/**, scripts/ops/local-sdk/** and similar protected paths)']), '',
        '## Fencing trailer', '```', `Local-SDK-Fence: ${rsv.reservation_id}:${token}`, '```', 'The broker adds this trailer to every commit it makes for you; a commit without it, or with another token, is rejected as a stale or foreign worker.', '',
        '## Rules', '- No GitHub writes except pushing the reservation branch; no sudo, no root, no network beyond the allowed tools.', '- You have NO shell and NO git: you edit files only. The console commits your allowed changes (with the fencing trailer, built by the broker) at every checkpoint, and runs tests through the broker (`/pg <shard>`).',
        '- Cost is only reported, there is no fixed budget; do not stop for cost reasons.', `- Checkpoints: automatic every 25 minutes and on exit (the console runs commit + checkpoint)`, ''].join('\n');
      try { fs.writeFileSync(f, md, { mode: 0o600 }); } catch (e) { /* the text is also returned inline */ } return out({ ok: true, text: md, brief: f, fencing_token: token, trailer: `Local-SDK-Fence: ${rsv.reservation_id}:${token}`, allowed_files: rsv.allowed_files, worktree: rsv.worktree, branch: rsv.branch });
    }
    case 'commit': {   // the ONLY way a worker's edits become a commit: stage ONLY paths the verifier allows, fixed argv, message and fencing trailer built here (review NEW-H1)
      const { rsv, live } = await rootRsv(a, ask); const wt = rsv.worktree;
      if (!live || live.status !== 'IN_PROGRESS') return out({ ok: false, error: 'the reservation is not IN_PROGRESS in the broker' }, 17);
      { const we = worktreeError(wt); if (we) return out({ ok: false, error: we }, 17); }
      const msg = a.message === undefined || a.message === true ? `${rsv.task_id}: checkpoint` : String(a.message);
      if (!/^[A-Za-z0-9 .,:;_()\/-]{1,200}$/.test(msg)) return out({ ok: false, error: 'commit message must be 1-200 plain characters' }, 17);
      const br = gitSafe(wt, 'symbolic-ref', '--short', 'HEAD').stdout.trim(); if (br !== rsv.branch) return out({ ok: false, error: `HEAD is on ${br}, not on the reservation branch ${rsv.branch}` }, 17);
      const stt = gitSafe(wt, 'status', '--porcelain=v1', '-z', '--untracked-files=all', '--no-renames'); if (stt.status !== 0) throw new Error('git status failed');
      const entries = stt.stdout.split('\0').filter(Boolean).map((e) => ({ xy: e.slice(0, 2), p: e.slice(3) }));
      if (!entries.length) return out({ ok: true, committed: false, note: 'nothing to commit' });
      const refused = [];
      for (const e of entries) {
        if (e.p.startsWith('-') || /[\x00-\x1f]/.test(e.p)) { refused.push({ path: e.p.slice(0, 80), code: 'PATH_UNSAFE' }); continue; }
        const r = L.checkDiff(rsv, { entries: [{ status: e.xy.includes('D') ? 'D' : (e.xy === '??' || e.xy.includes('A') ? 'A' : 'M'), mode_old: '100644', mode_new: '100644', path: e.p }], base_sha: rsv.base_sha, base_is_ancestor: true, head_sha: '0'.repeat(40) }, rsv.branch);
        for (const x of r) refused.push({ path: e.p.slice(0, 120), code: x.code });
      }
      if (refused.length) return out({ ok: false, committed: false, refused }, 16);   // nothing was staged
      const add = gitSafe(wt, 'add', '-A', '--', ...entries.map((e) => e.p)); if (add.status !== 0) throw new Error(`git add failed: ${add.stderr.trim().slice(0, 150)}`);
      const raw = gitSafe(wt, 'diff', '--cached', '--raw', '-z', '--no-abbrev', '--no-renames', '--no-ext-diff', '--no-textconv'); const head0 = gitSafe(wt, 'rev-parse', 'HEAD').stdout.trim();
      const post = L.checkDiff(rsv, { entries: L.parseRawDiffZ(raw.stdout), base_sha: rsv.base_sha, base_is_ancestor: true, head_sha: head0 }, rsv.branch).filter((x) => x.code !== 'MISSING_FACTS');   // modes (symlinks, executables) are checked on the STAGED result
      if (post.length) { gitSafe(wt, 'reset', '-q'); return out({ ok: false, committed: false, refused: post.map((x) => ({ code: x.code, detail: x.detail })) }, 16); }
      const cm = gitSafe(wt, '-c', 'user.name=local-sdk-worker', '-c', 'user.email=local-sdk-worker@invalid', 'commit', '--no-verify', '--no-gpg-sign', '--no-edit', '-m', msg, '-m', `Local-SDK-Fence: ${rsv.reservation_id}:${live.token}`);
      if (cm.status !== 0) throw new Error(`git commit failed: ${(cm.stderr + cm.stdout).trim().slice(0, 150)}`);
      return out({ ok: true, committed: true, head: gitSafe(wt, 'rev-parse', 'HEAD').stdout.trim(), paths: entries.length, trailer: `Local-SDK-Fence: ${rsv.reservation_id}:${live.token}` });
    }
    case 'checkpoint': {
      const { rsv } = await rootRsv(a, ask); const wt = rsv.worktree; { const we = worktreeError(wt); if (we) return out({ ok: false, pushed: false, error: we }, 17); } const cost = { tokens: Number(a['cost-tokens'] || 0), usd: Number(a['cost-usd'] || 0) };
      const head = git(wt, 'rev-parse', 'HEAD').stdout.trim(); if (!/^[0-9a-f]{40}$/.test(head)) throw new Error('cannot read HEAD of the worktree');
      const raw = git(wt, 'diff', '--raw', '-z', '--no-abbrev', `${rsv.base_sha}..${head}`); if (raw.status !== 0) throw new Error('git diff failed');
      const anc = git(wt, 'merge-base', '--is-ancestor', rsv.base_sha, head).status === 0;
      const reasons = L.checkDiff(rsv, { entries: L.parseRawDiffZ(raw.stdout), base_sha: rsv.base_sha, base_is_ancestor: anc, head_sha: head }, git(wt, 'rev-parse', '--abbrev-ref', 'HEAD').stdout.trim() === rsv.branch ? rsv.branch : git(wt, 'rev-parse', '--abbrev-ref', 'HEAD').stdout.trim());
      if (reasons.length) return out({ ok: false, pushed: false, reasons }, 16);
      const log = git(wt, 'log', '--format=%B%x00', `${rsv.base_sha}..${head}`).stdout.split('\0').filter((x) => x.trim());
      const st = (await ask({ op: 'status' })).status; const live = st.reservations[rsv.reservation_id]; if (!live) throw new Error('reservation unknown to the broker');
      const fenceReasons = []; for (const m of log) fenceReasons.push(...L.fenceCheck({ ...rsv, fencing_token: live.token }, 'commit', m));
      if (fenceReasons.length) return out({ ok: false, pushed: false, reasons: fenceReasons }, 16);
      if (a.push) { const p = git(wt, 'push', 'origin', `${head}:refs/heads/${rsv.branch}`); if (p.status !== 0) throw new Error(`push of the reservation branch failed: ${(p.stderr || '').trim().slice(0, 200)}`); }
      const remote = a.push ? head : ((git(wt, 'ls-remote', 'origin', `refs/heads/${rsv.branch}`).stdout.split('\t')[0]) || head);
      const checkpoint = { head, time: new Date().toISOString().slice(0, 19) + 'Z', cost, tests: String(a.tests || 'not run'), resources: { cpu_share: 0, ram_gib: 0, disk_gib: 0, pg_workers: Math.min(rsv.resources.pg_workers, st.pg_workers_active || 0), heavy_build_slot: false } };
      const r = await ask({ op: 'checkpoint', reservation_id: rsv.reservation_id, checkpoint, remote_head: remote });
      const sync = syncText(rsv, live.token, head, rsv.branch, checkpoint, cost, r.ok);
      if (a['sync-out']) fs.writeFileSync(a['sync-out'], sync, { mode: 0o600 });
      return out({ ok: !!r.ok, pushed: !!a.push, head, verdict: r.verdict, sync_text: sync }, r.ok ? 0 : 17);
    }
    case 'complete': { const r = await ask({ op: 'complete', reservation_id: need(a, 'reservation-id'), head: need(a, 'head'), fencing_token: Number(need(a, 'fencing-token')) }); return out(r, r.ok ? 0 : 17); }
    case 'cost': return out(await ask({ op: 'cost', reservation_id: need(a, 'reservation-id'), tokens: Number(need(a, 'tokens')), cost_usd: Number(need(a, 'usd')) }));
    default: return out({ ok: false, error: 'usage: local-sdk-task fetch|validate|path-check|commit|status|register|heartbeat|deregister|claim|admit|release|pause|resume|pg-run|brief|checkpoint|complete|cost [--config f]' }, 2);
  }
}
if (require.main === module) main(process.argv.slice(2)).catch((e) => out({ ok: false, error: String(e.message).slice(0, 300) }, e.code === 2 ? 2 : (e.code === 17 ? 17 : 3)));
module.exports = { main, worktreeError, syncText, pathCheck, relToWorktree, request };
