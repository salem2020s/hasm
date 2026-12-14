'use strict';
// Owner-side (Windows host) derivation of the TRUSTED single-worker reservation the Broker validates against (docs/LOCAL-WORKER-P0-BROKER.md).
// The reservation is derived ONCE, right after setup.sh and BEFORE the model runs, from the kit scope files the launcher already creates
// (<kit>/tasks/<task>.base, .allowed, .executable) and written to the broker-side reservations folder, which the worker cannot reach
// (dedicated HASM-Worker distro: automount and interop disabled). Later edits of the kit copy by the worker do not widen the scope.
//   node broker-reserve.js derive --kit <kit dir (UNC ok)> --task <id> --expect-base <40-hex from Cloud> --out <reservations dir> [--hours 72] [--renew]
//   node broker-reserve.js derive-params --kit <kit dir> --task <id> --base <40-hex> --brief-sha256 <64-hex> --allowed a,b/* [--executable p,q] --out <dir> [--hours 72] [--ensure]   (used by the launcher; scope from its own command line, kit never read)
//   node broker-reserve.js revoke --task <id> --out <reservations dir>
// Fail closed: unsupported glob forms, protected paths, a base that differs from the Cloud-given one, an existing reservation (without --renew) are all refused.
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const core = require('./broker-core.js');
const bfs = require('./broker-fs.js');

const TASK = /^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$/;
const SHA = /^[0-9a-f]{40}$/;
const GLOBCHARS = /^[A-Za-z0-9._@+\-\/*]+$/;

// Kit globs are bash `case` patterns ('*' also crosses '/'). The broker knows exact files and `dir/` prefixes only: the two forms with the SAME meaning convert,
// everything else is refused (the owner lists exact files or `dir/*`).
function globToAllowed(g) {
  if (typeof g !== 'string' || !GLOBCHARS.test(g)) throw new Error('unsupported characters in allowed glob: ' + JSON.stringify(g));
  let out;
  if (!g.includes('*')) {
    if (g.endsWith('/')) throw new Error('allowed entry ending with "/" matches nothing in finish.sh; use "dir/*": ' + g);
    out = g;
  } else {
    const m = /^(.+)\/\*{1,2}$/.exec(g);
    if (!m || m[1].includes('*')) throw new Error('allowed glob form not supported by the broker (only exact files and "dir/*" or "dir/**"): ' + g);
    out = m[1] + '/';
  }
  const probe = out.endsWith('/') ? out + 'x' : out;
  const pp = core.pathProblem ? core.pathProblem(probe) : null;
  if (pp) throw new Error(pp + ': ' + g);
  if (core.PROTECTED.test(probe) || core.PROTECTED.test(out)) throw new Error('protected path cannot be reserved: ' + g);
  return out;
}
function readKitFile(file) {
  const st = fs.lstatSync(file);
  if (!st.isFile() || st.isSymbolicLink()) throw new Error('kit file is not a regular file: ' + file);
  if (st.size > 64 * 1024) throw new Error('kit file too large: ' + file);
  return fs.readFileSync(file, 'utf8').replace(/^﻿/, '');
}
const lines = t => t.split(/\r?\n/).map(x => x.trim()).filter(Boolean);

function derive(o) {
  const { kit, task, expectBase, out } = o;
  const hours = o.hours === undefined ? 72 : o.hours;
  if (!TASK.test(task || '')) throw new Error('unsafe task id');
  if (!SHA.test(expectBase || '')) throw new Error('--expect-base must be the 40-hex base commit Cloud assigned');
  if (!(hours > 0 && hours <= 24 * 14)) throw new Error('--hours out of range (1..336)');
  const t = path.join(kit, 'tasks', task);
  fs.mkdirSync(out, { recursive: true });
  const rf = path.join(out, task + '.json');
  const exists = fs.existsSync(rf);
  if (exists && !o.renew) throw new Error('a reservation for ' + task + ' already exists (use --renew for a follow-up delivery; the previous one is replaced)');
  let base, allowed, exec;
  if (exists) {
    // renew: the trusted (host-side) reservation is the only source of scope; the worker-owned kit is NEVER re-read, so the worker cannot widen it
    let prev; try { prev = JSON.parse(fs.readFileSync(rf, 'utf8')); } catch (_) { throw new Error('existing reservation unreadable; revoke it and derive again'); }
    if (!prev || prev.task !== task || !SHA.test(prev.base_sha || '') || !Array.isArray(prev.allowed) || !Array.isArray(prev.executable)) throw new Error('existing reservation malformed; revoke it and derive again');
    if (prev.base_sha !== expectBase) throw new Error('existing reservation base ' + prev.base_sha + ' differs from the Cloud-assigned base ' + expectBase + ' (nothing written)');
    base = prev.base_sha; allowed = prev.allowed; exec = prev.executable;
  } else {
    base = readKitFile(t + '.base').trim();
    if (!SHA.test(base)) throw new Error('kit base is not a commit id');
    if (base !== expectBase) throw new Error('kit base ' + base + ' differs from the Cloud-assigned base ' + expectBase + ' (nothing written)');
    const allowedRaw = lines(readKitFile(t + '.allowed'));
    if (allowedRaw.length === 0) throw new Error('empty allow-list');
    allowed = [...new Set(allowedRaw.map(globToAllowed))];
    let execRaw = []; try { execRaw = lines(readKitFile(t + '.executable')); } catch (e) { if (e.code !== 'ENOENT') throw e; }
    exec = [...new Set(execRaw)];
    for (const e of exec) { if (!GLOBCHARS.test(e) || e.includes('*') || core.pathProblem(e) || !allowed.some(a => a.endsWith('/') ? e.startsWith(a) : e === a)) throw new Error('executable path not inside the allow-list: ' + e); }
  }
  return issue(o, rf, t, task, base, allowed, exec, hours, 'kit');
}
// Writes the reservation (host side) and hands the replay-guard fencing token to the kit. Shared by both derivation paths.
function issue(o, rf, t, task, base, allowed, exec, hours, derivedFrom, briefSha256) {
  const fencing = crypto.randomBytes(16).toString('hex');
  const now = o.now === undefined ? Date.now() : o.now;
  const res = { id: 'R-' + task + '-' + fencing.slice(0, 8), task, base_sha: base, branch: 'local/' + task, allowed, executable: exec, expires: new Date(now + hours * 3600 * 1000).toISOString(), fencing, derived_from: derivedFrom, brief_sha256: briefSha256 || null, created: new Date(now).toISOString() };
  // the fencing token is handed to the worker side through the kit (submit.sh reads <kit>/tasks/<task>.fencing); it is a replay guard, not a secret
  const ff = t + '.fencing';
  try { bfs.rmWithRetry(ff, { force: true }); bfs.writeFileWithRetry(ff, fencing + '\n', { mode: 0o444 }); } catch (e) { throw new Error('cannot write the fencing token into the kit (' + e.code + '); nothing reserved'); }
  const tmp = rf + '.tmp'; bfs.writeFileWithRetry(tmp, JSON.stringify(res, null, 2) + '\n', { mode: 0o600 }); bfs.renameWithRetry(tmp, rf);
  return res;
}
const splitList = v => (Array.isArray(v) ? v : String(v === undefined ? '' : v).split(',')).map(x => String(x).trim()).filter(Boolean);
const sameSet = (a, b) => a.length === b.length && [...a].sort().every((x, i) => x === [...b].sort()[i]);
// LAUNCHER-INTEGRATED derivation (owner correction 2026-12-14): base and scope come ONLY from the launcher's own pinned command line (Cloud-authorized brief), never from the
// worker-owned kit files; the kit receives nothing but the fencing token. --ensure makes a relaunch idempotent: an existing reservation is renewed (new fencing, new expiry)
// ONLY when its base, allow-list and executables are identical to the parameters; any difference is refused (the worker cannot widen it, a stale one cannot silently change).
function deriveFromParams(o) {
  const { kit, task, base, out } = o;
  const brief = o.briefSha256;
  const hours = o.hours === undefined ? 72 : o.hours;
  if (!TASK.test(task || '')) throw new Error('unsafe task id');
  if (!SHA.test(base || '')) throw new Error('--base must be the 40-hex base commit Cloud assigned');
  if (!/^[0-9a-f]{64}$/.test(brief || '')) throw new Error('--brief-sha256 must be the 64-hex SHA-256 of the Cloud-authorized brief (verified by the launcher on Windows)');
  if (!(hours > 0 && hours <= 24 * 14)) throw new Error('--hours out of range (1..336)');
  const allowedRaw = splitList(o.allowed);
  if (allowedRaw.length === 0) throw new Error('empty allow-list');
  const allowed = [...new Set(allowedRaw.map(globToAllowed))];
  const exec = [...new Set(splitList(o.executable))];
  for (const e of exec) { if (!GLOBCHARS.test(e) || e.includes('*') || core.pathProblem(e) || !allowed.some(a => a.endsWith('/') ? e.startsWith(a) : e === a)) throw new Error('executable path not inside the allow-list: ' + e); }
  fs.mkdirSync(out, { recursive: true });
  const rf = path.join(out, task + '.json');
  if (fs.existsSync(rf)) {
    if (!o.ensure && !o.renew) throw new Error('a reservation for ' + task + ' already exists (use --ensure/--renew for a follow-up delivery)');
    let prev; try { prev = JSON.parse(fs.readFileSync(rf, 'utf8')); } catch (_) { throw new Error('existing reservation unreadable; revoke it and derive again'); }
    if (!prev || prev.task !== task || prev.base_sha !== base || prev.brief_sha256 !== brief || !Array.isArray(prev.allowed) || !Array.isArray(prev.executable) || !sameSet(prev.allowed, allowed) || !sameSet(prev.executable, exec)) throw new Error('existing reservation differs from the launcher parameters (base, brief hash, scope or executables); nothing written. Revoke it deliberately if the package changed');
  }
  return issue(o, rf, path.join(kit, 'tasks', task), task, base, allowed, exec, hours, 'launcher', brief);
}
function revoke(o) {
  if (!TASK.test(o.task || '')) throw new Error('unsafe task id');
  bfs.rmWithRetry(path.join(o.out, o.task + '.json'), { force: true });
}
module.exports = { derive, deriveFromParams, revoke, globToAllowed };

if (require.main === module) {
  const a = process.argv.slice(2), cmd = a[0], o = {};
  for (let i = 1; i < a.length; i++) { if (a[i] === '--renew') o.renew = true; else if (a[i] === '--ensure') o.ensure = true; else if (a[i].startsWith('--')) o[a[i].slice(2).replace(/-([a-z])/g, (_, c) => c.toUpperCase())] = a[++i]; }
  try {
    if (o.hours !== undefined) o.hours = Number(o.hours);
    if (cmd === 'derive') { const r = derive(o); console.log(JSON.stringify({ ok: true, reservation: r.id, task: r.task, branch: r.branch, base: r.base_sha, allowed: r.allowed, executable: r.executable, expires: r.expires }, null, 2)); }
    else if (cmd === 'derive-params') { const r = deriveFromParams(o); console.log(JSON.stringify({ ok: true, reservation: r.id, task: r.task, branch: r.branch, base: r.base_sha, briefSha256: r.brief_sha256, allowed: r.allowed, executable: r.executable, expires: r.expires, derived_from: r.derived_from }, null, 2)); }
    else if (cmd === 'revoke') { revoke(o); console.log('revoked'); }
    else { console.error('usage: broker-reserve.js derive|derive-params|revoke ...'); process.exit(2); }
  } catch (e) { console.error('REFUSED: ' + e.message); process.exit(1); }
}
