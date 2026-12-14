#!/usr/bin/env node
'use strict';
// HASM-Worker multi-agent core (docs/LOCAL-MULTI-AGENT.md): up to 4 concurrently active Claude Local agents, one per slot.
// Linux/WSL, no dependency, no network, no credential. Every lock is a KERNEL flock(2) held by a helper process that the owner keeps alive through a pipe:
// the lock is released by the kernel when the owner dies (no stale state, no takeover path, so no check-then-act race). Lock files are never unlinked or renamed.
// A process is only ever signalled when it is the recorded child of the caller's own slot (never by name, never another slot).
//   multi-agent.js start --package P [--slot 0..4] --allowed GLOB... [--root R] [--coordination FILE] [--table packages.json] [--repo DIR [--ref REF] | --tree FILE] [--] CMD ARGS...
//   multi-agent.js status [--root R] [--json|--count-active|--terminate-safe]
//   multi-agent.js stop --package P [--root R]            (SIGTERM to that agent's recorded child only)
//   multi-agent.js with-lock --kind heavy|pg|prep [--package P] [--root R] [--slot N] [--] CMD ARGS...   (global mutex; waits by polling)
//   multi-agent.js rescope --package P --allowed GLOB... [--newonly G]... [--editable F]... [--addonly F]... [--root R]   (narrow the scope files of a NOT running, pre-existing workspace; never widens)
//   multi-agent.js overlap --allowed GLOB... [--package P] [--root R] [--coordination FILE] [--repo DIR|--tree FILE]   (dry-run of the launch check)
// Exit: child's code | 2 usage | 3 no free slot or cannot determine | 4 package already active | 5 file-ownership overlap / unreadable reservation table
//       | 6 orphan of this package still running | 7 a legacy (old-launcher) console of this package is running | 8 cannot determine running agents (fail closed) | 9 the workspace scope files differ from the launcher table (re-prepare) | 10 a lock helper died (lock lost).
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const cp = require('node:child_process');
const MAX_SLOTS = 4;
const PG_PORT_BASE = 5440; // slot N -> 5440+N (isolated range, never 5432); see docs section 6
// Integration points edited only by Cloud (shared registration files). No Local package may allow them; Local writes a request/note instead.
const CLOUD_OWNED = ['src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs', '.github/workflows/backend.yml', 'src/frontend/apps/web/src/errorCodes.test.ts'];
// Areas in which every package only ADDS new files (existing tests and specs are never edited; finish.sh enforces it through <task>.newonly): two globs under these prefixes
// never conflict (a collision would need two packages to create the same new file name; Cloud sees that at integration).
const NEWFILE_PREFIXES = ['tests/', 'docs/api-contracts/', 'src/frontend/e2e-fullstack/specs/'];
const RESERVED_ROOT_DIRS = new Set(['kit', 'locks', 'agents', '.venv', 'core', 'transfer']);
const die = (m, c = 2) => { process.stderr.write('multi-agent: ' + m + '\n'); process.exit(c); };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function procStart(pid) { // field 22 of /proc/<pid>/stat; distinguishes a recycled pid
  try { const s = fs.readFileSync('/proc/' + pid + '/stat', 'utf8'); const f = s.slice(s.lastIndexOf(')') + 2).split(' '); return f[0] === 'Z' || f[0] === 'X' ? null : (f[19] || null); } catch { return null; }
}
const alive = (i) => !!i && Number.isInteger(i.pid) && procStart(i.pid) !== null && procStart(i.pid) === i.start;
function readJson(f) { try { return JSON.parse(fs.readFileSync(f, 'utf8')); } catch { return null; } }
function writeAtomic(f, obj) { const t = f + '.tmp.' + process.pid + '.' + Math.random().toString(36).slice(2); fs.writeFileSync(t, JSON.stringify(obj, null, 1), { mode: 0o600 }); fs.renameSync(t, f); }

// ---- locks: kernel flock held by a helper (`flock -x -n FILE sh -c 'echo L; exec cat'`); the helper dies with its stdin pipe, i.e. with the owner ----
const HOLDERS = new Set(); process.on('exit', () => { for (const c of HOLDERS) { try { c.kill('SIGKILL'); } catch { /* gone */ } } });
const O = fs.constants;
function ensureLockFile(file) { // never follows a symlink, never truncates, never unlinks
  const fd = fs.openSync(file, O.O_RDWR | O.O_CREAT | O.O_NOFOLLOW, 0o600); const st = fs.fstatSync(fd); fs.closeSync(fd);
  if (!st.isFile()) throw new Error('lock path is not a regular file: ' + file);
}
let onLost = (f) => { process.stderr.write('multi-agent: LOCK LOST (' + f + '): its helper process died; stopping\n'); process.exit(10); };
function tryOnce(file) {
  return new Promise((resolve, reject) => {
    const c = cp.spawn('flock', ['-x', '-n', '-E', '99', file, 'sh', '-c', 'echo L; exec cat >/dev/null'], { stdio: ['pipe', 'pipe', 'ignore'], cwd: '/' });
    let got = false; c.on('error', (e) => reject(e));
    c.stdout.on('data', (d) => { if (!got && String(d).includes('L')) { got = true; HOLDERS.add(c); resolve(c); } });
    c.on('close', (code) => { HOLDERS.delete(c); if (!got) { if (code === 99) resolve(null); else reject(new Error('flock failed (exit ' + code + ')')); } else if (!c.released) onLost(file); });
  });
}
async function acquire(file, meta, waitMs) {
  ensureLockFile(file); const deadline = Date.now() + waitMs; const delay = Number(process.env.HASM_TEST_LOCK_DELAY_MS || 0); // delay: test hook that widens any check/act window
  for (;;) {
    if (delay) await sleep(delay);
    let c = await tryOnce(file);
    // a concurrent probe or a dying holder can make a zero-wait attempt fail for a few milliseconds: retry before declaring the lock busy
    for (let r = 0; !c && waitMs === 0 && r < 3; r++) { await sleep(40); c = await tryOnce(file); }
    if (c) {
      const me = { pid: process.pid, start: procStart(process.pid), token: Math.random().toString(36).slice(2) + Date.now(), ...meta, holder: c };
      const fd = fs.openSync(file, O.O_WRONLY | O.O_NOFOLLOW); try { fs.ftruncateSync(fd, 0); fs.writeSync(fd, JSON.stringify({ ...me, holder: undefined })); } finally { fs.closeSync(fd); } // diagnostics only
      return me;
    }
    if (Date.now() >= deadline) return null;
    await sleep(100 + Math.floor(Math.random() * 100));
  }
}
function release(file, me) { if (me && me.holder) { me.holder.released = true; try { me.holder.kill('SIGKILL'); } catch { /* gone */ } HOLDERS.delete(me.holder); me.holder = null; } }
function isHeld(file) { // true when somebody holds the lock right now. /proc/locks is read first (never acquires); only when it shows no holder a very short non-blocking probe confirms
  let st; try { st = fs.lstatSync(file); if (!st.isFile()) return false; } catch { return false; }
  try {
    const maj = ((st.dev >> 8) & 0xfff) | (Math.floor(st.dev / 2 ** 32) & ~0xfff), min = (st.dev & 0xff) | ((st.dev >> 12) & ~0xff);
    for (const l of fs.readFileSync('/proc/locks', 'utf8').split('\n')) { const m = /FLOCK\s+\S+\s+WRITE\s+\d+\s+([0-9a-f]+):([0-9a-f]+):(\d+)\s/.exec(l); if (m && Number(m[3]) === st.ino && parseInt(m[1], 16) === maj && parseInt(m[2], 16) === min) return true; }
  } catch { /* no /proc/locks: use the probe */ }
  const r = cp.spawnSync('flock', ['-x', '-n', '-E', '99', file, 'true'], { stdio: 'ignore' }); if (r.error) throw r.error; return r.status === 99; // zero-wait acquirers retry, so this brief probe never causes a refusal
}

// ---- globs: file-granular overlap ----
const GLOBCHARS = /[*?[]/;
const hasWild = (g) => GLOBCHARS.test(g);
function toRegex(g) { let r = '^'; for (let i = 0; i < g.length; i++) { const ch = g[i]; if (ch === '*') r += '.*'; else if (ch === '?') r += '.'; else if (ch === '[') { const j = g.indexOf(']', i + 2); if (j < 0) r += '\\['; else { r += '[' + g.slice(i + 1, j).replace(/^!/, '^').replace(/\\/g, '\\\\') + ']'; i = j; } } else r += ch.replace(/[.+^${}()|\\]/g, '\\$&'); } return new RegExp(r + '$'); }
const globMatch = (g, s) => toRegex(g).test(s);
function tokens(g) { const t = []; for (let i = 0; i < g.length; i++) { const ch = g[i]; if (ch === '*') t.push('*'); else if (ch === '?') t.push('?'); else if (ch === '[') { const j = g.indexOf(']', i + 2); if (j < 0) t.push('['); else { t.push('?'); i = j; } } else t.push(ch); } return t; }
function globsIntersect(a, b) { // conservative: can ANY string match both globs ('*' crosses '/', as in finish.sh)
  const x = tokens(a), y = tokens(b); const memo = new Map();
  const f = (i, j) => {
    const k = i * 100000 + j; if (memo.has(k)) return memo.get(k); let r;
    if (i === x.length && j === y.length) r = true;
    else if (i < x.length && x[i] === '*') r = f(i + 1, j) || (j < y.length && f(i, j + 1));
    else if (j < y.length && y[j] === '*') r = f(i, j + 1) || (i < x.length && f(i + 1, j));
    else if (i < x.length && j < y.length) r = (x[i] === '?' || y[j] === '?' || x[i] === y[j]) && f(i + 1, j + 1);
    else r = false;
    memo.set(k, r); return r;
  };
  return f(0, 0);
}
// Overlap model (review 2, N-M1). Two globs "conflict" when one is COVERED by the other (every name matching it also matches the other: nothing can be carved out): the launch is refused.
// Two globs that merely INTERSECT (a name, existing or NEW, could match both, e.g. *Report* and *Purchase*) are made disjoint mechanically: the later package gets the other glob in its
// deny list (kit/tasks/<P>.deny, enforced by finish.sh), so it can never deliver a path claimed by an active, legacy or reserved package. Globs that provably cannot match a common string never interact.
const nf = (g) => NEWFILE_PREFIXES.some((p) => g.startsWith(p));
function globCovered(a, b) { // a is a subset of b (conservative: false when unsure is handled by the caller treating intersection as carve-able)
  if (a === b) return true; if (!hasWild(a)) return globMatch(b, a);
  return globMatch(b, a); // the pattern text of a (wildcards as plain characters) matches b: every expansion of a does too
}
// relation of one of my globs to one of theirs: 'disjoint' | 'carve' | 'covered'
function globRelation(a, b) {
  if (nf(a) && nf(b)) return a === b && !hasWild(a) ? 'covered' : 'disjoint'; // new files only (finish.sh --newonly); two packages never edit the same existing file there
  if (globCovered(a, b)) return 'covered';
  return globsIntersect(a, b) ? 'carve' : 'disjoint';
}
function globsOverlap(a, b) { return globRelation(a, b) !== 'disjoint'; } // conservative boolean used by tests and the dry run
function findOverlap(mine, theirs) { for (const a of mine) for (const b of theirs) if (globRelation(a, b) === 'covered') return [a, b]; return null; }
function cloudOwnedHit(mine) { for (const g of mine) for (const f of CLOUD_OWNED) if (globMatch(g, f)) return [g, f]; return null; }
function loadTree(o) {
  if (o.tree) { try { return fs.readFileSync(o.tree, 'utf8').split('\n').filter(Boolean); } catch { return null; } }
  if (o.repo) { const r = cp.spawnSync('git', ['-C', o.repo, 'ls-tree', '-r', '--name-only', o.ref || 'origin/main'], { encoding: 'utf8', maxBuffer: 1 << 28 }); return r.status === 0 ? r.stdout.split('\n').filter(Boolean) : null; }
  return null;
}

// docs/COORDINATION.md section (l): | Phase | Owner | Code areas (backticked globs) | Package | State |; rows of OTHER packages that are not released reserve their areas.
// Fail closed: a given but unreadable file, or one without section (l), is an error (the caller refuses the launch).
function coordinationAreas(file, pkg, retired) { // retired: Set of package names whose status in packages.json is retired (delivered/closed): their rows reserve nothing
  const out = []; if (!file) return out; let txt; try { txt = fs.readFileSync(file, 'utf8'); } catch (e) { throw new Error('reservation table unreadable: ' + file + ' (' + e.code + ')'); }
  const i = txt.indexOf('## (l)'); if (i < 0) throw new Error('reservation table has no section (l): ' + file);
  const rest = txt.slice(i + 6); const j = rest.search(/\n## /); const sec = j < 0 ? rest : rest.slice(0, j);
  for (const row of sec.split('\n')) {
    const c = row.split('|').map((s) => s.trim()); if (c.length < 7 || !/^LW-|^[A-Z]{2,}-/.test(c[4] || '')) continue;
    if (c[4] === pkg || /RELEASED|MERGED|DONE|DELIVERED|CLOSED|RETIRED/i.test(c[5]) || (retired && retired.has(c[4]))) continue;
    for (const m of c[3].matchAll(/`([^`]+)`/g)) out.push({ pkg: c[4], glob: m[1].trim() });
  }
  return out;
}

// ---- running agents: managed (agent.json) and LEGACY (started by the old launcher: a bare console without the core) ----
const dirs = (root) => ({ root, locks: path.join(root, 'locks'), agents: path.join(root, 'agents') });
function activeAgents(root) {
  const d = dirs(root); const res = [];
  let names = []; try { names = fs.readdirSync(d.agents); } catch (e) { if (e.code === 'ENOENT') return res; throw e; }
  for (const n of names) {
    const info = readJson(path.join(d.agents, n, 'agent.json')); if (!info) continue;
    const held = isHeld(path.join(d.locks, 'pkg-' + n + '.lock'));
    const childAlive = !!info.child && procStart(info.child.pid) === info.child.start;
    res.push({ ...info, held, childAlive, active: held || childAlive, orphan: !held && childAlive });
  }
  return res;
}
function procTable() { // throws when /proc cannot be listed (callers fail closed)
  const out = new Map(); let unreadable = 0;
  for (const n of fs.readdirSync('/proc')) {
    if (!/^\d+$/.test(n)) continue; const pid = Number(n);
    try {
      const st = fs.readFileSync('/proc/' + n + '/stat', 'utf8'); const f = st.slice(st.lastIndexOf(')') + 2).split(' ');
      if (f[0] === 'Z' || f[0] === 'X') continue;
      let cmd = []; try { cmd = fs.readFileSync('/proc/' + n + '/cmdline', 'utf8').split('\0').filter(Boolean); } catch (e) { if (e.code !== 'ENOENT' && e.code !== 'ESRCH') unreadable++; }
      let cwd = null; try { cwd = fs.readlinkSync('/proc/' + n + '/cwd'); } catch { /* other user or vanished */ }
      out.set(pid, { pid, ppid: Number(f[1]), cmd, cwd });
    } catch { /* vanished */ }
  }
  if (unreadable) throw new Error('the process list is not fully readable (' + unreadable + ' command lines)');
  return out;
}
function scanProcesses(root, managed) {
  const procs = procTable(); const known = new Set(); const kids = new Map();
  for (const p of procs.values()) { if (!kids.has(p.ppid)) kids.set(p.ppid, []); kids.get(p.ppid).push(p.pid); }
  const closure = (seeds) => { const s = new Set(); const st = [...seeds]; while (st.length) { const x = st.pop(); if (s.has(x)) continue; s.add(x); for (const k of kids.get(x) || []) st.push(k); } return s; };
  const seeds = [];
  for (const a of managed) { if (a.pid && procStart(a.pid) === a.start) seeds.push(a.pid); if (a.childAlive) seeds.push(a.child.pid); }
  for (const x of closure(seeds)) known.add(x);
  const self = new Set([process.pid]); let q = process.pid; for (let i = 0; i < 64; i++) { const p = procs.get(q); if (!p || !p.ppid) break; self.add(p.ppid); q = p.ppid; }
  for (const x of closure([process.pid])) self.add(x);
  const legacy = []; const legacyPids = []; const foreign = []; const rootN = root.replace(/\/+$/, '');
  const WD = /^--w(?:o(?:r(?:k(?:d(?:i(?:r)?)?)?)?)?)?(=|$)/; // argparse accepts any unique prefix of --workdir and the --opt=value form
  for (const p of procs.values()) {
    if (self.has(p.pid) || known.has(p.pid)) continue;
    // any console version, any interpreter path (python, python3, venv, -u, -m is not used by the launcher but a script path is matched by basename)
    if (!p.cmd.some((a) => /^hasm_console_v\d+\.py$/.test(path.basename(a)))) continue;
    let workdir = null;
    for (let i = 0; i < p.cmd.length; i++) { const m = WD.exec(p.cmd[i]); if (!m) continue; workdir = m[1] === '=' ? p.cmd[i].slice(p.cmd[i].indexOf('=') + 1) : (p.cmd[i + 1] || null); break; }
    if (workdir !== null && !path.isAbsolute(workdir)) workdir = p.cwd ? path.resolve(p.cwd, workdir) : null;
    if (workdir === null) workdir = p.cwd || null; // no --workdir: the console works in its own cwd
    if (!workdir || !(workdir + '/').startsWith(rootN + '/')) { foreign.push({ pid: p.pid, cmd: p.cmd.slice(0, 5).join(' ').slice(0, 160), cwd: p.cwd, console: true }); legacyPids.push(p.pid); continue; } // not ours to count, but it blocks any termination
    const pkg = path.basename(workdir.replace(/\/+$/, ''));
    let allowed = null; if (pkg) { try { allowed = fs.readFileSync(path.join(root, 'kit', 'tasks', pkg + '.allowed'), 'utf8').split('\n').map((x) => x.trim()).filter(Boolean); } catch { allowed = null; } }
    legacy.push({ pid: p.pid, package: pkg, workdir, allowed, legacy: true }); legacyPids.push(p.pid);
  }
  const legacySet = closure(legacyPids); const unknown = [...foreign]; const prefix = rootN + '/';
  for (const p of procs.values()) {
    if (self.has(p.pid) || known.has(p.pid) || legacySet.has(p.pid) || !p.cwd || !p.cwd.startsWith(prefix)) continue;
    const seg = p.cwd.slice(prefix.length).split('/')[0]; if (RESERVED_ROOT_DIRS.has(seg) && !p.cmd.some((a) => /multi-agent\.js$/.test(a))) continue;
    unknown.push({ pid: p.pid, cmd: p.cmd.slice(0, 4).join(' ').slice(0, 160), cwd: p.cwd });
  }
  return { legacy, unknown };
}
function parse(argv) {
  const o = { allowed: [], newonly: [], editable: [], addonly: [], cmd: [] };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--') { o.cmd = argv.slice(i + 1); break; }
    const v = () => { if (i + 1 >= argv.length) die('missing value for ' + a); return argv[++i]; };
    if (a === '--root') o.root = v(); else if (a === '--package') o.package = v(); else if (a === '--slot') o.slot = Number(v());
    else if (a === '--allowed') o.allowed.push(v()); else if (a === '--coordination') o.coordination = v(); else if (a === '--table') o.table = v(); else if (a === '--kind') o.kind = v();
    else if (a === '--newonly') o.newonly.push(v()); else if (a === '--editable') o.editable.push(v()); else if (a === '--addonly') o.addonly.push(v()); else if (a === '--require-scope') o.requireScope = true;
    else if (a === '--repo') o.repo = v(); else if (a === '--ref') o.ref = v(); else if (a === '--tree') o.tree = v();
    else if (a === '--json') o.json = true; else if (a === '--count-active') o.count = true; else if (a === '--terminate-safe') o.termSafe = true; else die('unknown argument: ' + a);
  }
  o.root = path.resolve(o.root || process.env.HASM_LOCAL_ROOT || path.join(os.homedir(), 'hasm-local'));
  if (o.package !== undefined && !/^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$/.test(o.package)) die('--package must match [A-Za-z0-9][A-Za-z0-9._-]{0,48}');
  if (o.slot !== undefined && !(Number.isInteger(o.slot) && o.slot >= 0 && o.slot <= MAX_SLOTS)) die('--slot must be 0 (auto) or 1..' + MAX_SLOTS);
  for (const g of o.allowed) if (!g || g[0] === '/' || g.includes('..')) die('unsafe allowed glob: ' + g);
  return o;
}
// packages.json (status active|retired|gated): retired packages are excluded from the overlap checks; running agents and legacy consoles of them stay protected (they are scanned, not read from the table)
function retiredSet(file) { if (!file) return null; const t = readJson(file); if (!t || !Array.isArray(t.packages)) throw new Error('package table unreadable: ' + file); return new Set(t.packages.filter((p) => p.status === 'retired').map((p) => p.name)); }
// overlap of `mine` against every other ACTIVE package (managed incl. orphans, and legacy) and the coordination register; returns { refusal, deny } (throws when it cannot be decided)
function checkOverlap(o, scan, managed) {
  const hit = cloudOwnedHit(o.allowed); if (hit) return { refusal: `${hit[0]} would allow ${hit[1]}, a Cloud-owned integration point (Local writes a request or note instead)`, deny: [] };
  const deny = new Set(); const others = [];
  for (const a of managed) { if (a.package === o.package || !a.active) continue; others.push({ globs: [...(a.allowed || []), ...(a.editable || [])], fmt: (x, y) => `${x} overlaps ${y} of active package ${a.package}${a.orphan ? ' (supervisor gone, child still running)' : ''}` }); }
  for (const l of scan.legacy) {
    if (l.package === o.package) return { refusal: `legacy console of ${l.package} (pid ${l.pid}) is running`, deny: [] };
    if (!l.allowed) return { refusal: `legacy agent ${l.package || '?'} (pid ${l.pid}) has no readable allow-list (kit/tasks/${l.package}.allowed): fail closed`, deny: [] };
    others.push({ globs: l.allowed, fmt: (x, y) => `${x} overlaps ${y} of running legacy agent ${l.package} (pid ${l.pid})` });
  }
  let areas; try { areas = coordinationAreas(o.coordination, o.package, retiredSet(o.table)); } catch (e) { return { refusal: e.message + ' (fail closed)', deny: [] }; }
  for (const r of areas) others.push({ globs: [r.glob], fmt: (x, y) => `${x} overlaps ${y} reserved for ${r.pkg} in section (l)` });
  for (const t of others) for (const b of t.globs) for (const a of [...o.allowed, ...o.editable]) {
    const rel = globRelation(a, b);
    if (rel === 'covered') return { refusal: t.fmt(a, b), deny: [] };
    if (rel === 'carve') deny.add(b);
  }
  return { refusal: null, deny: [...deny].sort() };
}
const readLines = (f) => { try { return fs.readFileSync(f, 'utf8').split('\n').map((x) => x.trim()).filter(Boolean); } catch { return null; } };
const sameSet = (a, b) => a.length === b.length && new Set([...a, ...b]).size === a.length;
// The scope files outside the clone (kit/tasks) are what finish.sh enforces. A workspace prepared by an older revision has other contents (or no .newonly/.deny at all): refuse, never delete.
function verifyScope(o) {
  const t = path.join(o.root, 'kit', 'tasks'); const bad = [];
  const al = readLines(path.join(t, o.package + '.allowed')), nw = readLines(path.join(t, o.package + '.newonly')), ed = readLines(path.join(t, o.package + '.editable')) || [], ad = readLines(path.join(t, o.package + '.addonly'));
  if (!al) bad.push('kit/tasks/' + o.package + '.allowed is missing'); else if (!sameSet(al, o.allowed)) bad.push('the recorded allow-list differs from the launcher table');
  if (nw === null) bad.push('kit/tasks/' + o.package + '.newonly is missing (workspace prepared by an older launcher)'); else if (!sameSet(nw, o.newonly)) bad.push('the recorded new-files-only list differs');
  if (ad === null) bad.push('kit/tasks/' + o.package + '.addonly is missing'); else if (!sameSet(ad, o.addonly)) bad.push('the recorded add-only list differs');
  if (!sameSet(ed, o.editable)) bad.push('the recorded editable list differs');
  // the workspace's own /finish script must be the one that enforces the new rules (finish-v2.sh); a workspace still pointing to the earlier finish.sh would export commits the new rules refuse
  const fin = readLines(path.join(o.root, o.package, '.local-worker', 'FINISH')); const want = path.join(o.root, 'kit', 'finish-v2.sh');
  if (!fin || fin[0] !== want) bad.push('.local-worker/FINISH does not point to ' + want + ' (found ' + (fin ? fin[0] : 'none') + ')'); else if (!fs.existsSync(want)) bad.push(want + ' is missing');
  return bad;
}
const atomicWrite = (f, text, mode) => { const t = f + '.new.' + process.pid; fs.writeFileSync(t, text, { mode: mode || 0o444 }); fs.renameSync(t, f); };
function rescope(o) { // narrow the scope files of a pre-existing workspace of a package that is NOT running; never widens, never touches the workspace contents
  if (!o.package || !o.allowed.length) die('--package and --allowed are required');
  const t = path.join(o.root, 'kit', 'tasks'); const old = readLines(path.join(t, o.package + '.allowed')); if (!old) die('no recorded workspace scope for ' + o.package + ' (nothing to rescope)', 9);
  let snap; try { snap = snapshot(o.root); } catch (e) { die('cannot determine running agents (' + e.message + '): fail closed', 8); }
  if (snap.managed.some((a) => a.package === o.package && a.active) || snap.scan.legacy.some((l) => l.package === o.package)) die(o.package + ' is running: its scope is never changed', 4);
  if (isHeld(path.join(o.root, 'locks', 'pkg-' + o.package + '.lock'))) die(o.package + ' is active', 4);
  if (!o.allowed.every((g) => old.includes(g))) die('REFUSED: the launcher table allows paths the workspace was not prepared for (' + o.allowed.filter((g) => !old.includes(g)).join(', ') + '): re-prepare the workspace (it is NOT deleted)', 9);
  const ws = path.join(o.root, o.package, '.local-worker', 'allowed-paths.txt'); if (!fs.existsSync(ws)) die('workspace scope copy missing: ' + ws, 9);
  const v2 = path.join(o.root, 'kit', 'finish-v2.sh'); if (!fs.existsSync(v2)) die('REFUSED: ' + v2 + ' is missing (refresh the kit first); nothing changed', 9);
  // commits already made under the old scope must still be deliverable under the narrowed scope: otherwise refuse (the owner runs the old /finish first); never silently strand work
  const base = (readLines(path.join(t, o.package + '.base')) || [])[0]; const wsDir = path.join(o.root, o.package);
  if (!/^[0-9a-f]{40}$/.test(base || '')) die('REFUSED: no recorded base commit for ' + o.package + ' (cannot check existing commits); nothing changed', 9);
  const gd = cp.spawnSync('git', ['-C', wsDir, 'diff', '--name-only', '-z', base, 'HEAD'], { encoding: 'utf8' }); if (gd.status !== 0) die('REFUSED: cannot list the commits of the workspace (' + String(gd.stderr).trim() + '); nothing changed', 9);
  const out = gd.stdout.split('\0').filter(Boolean).filter((f) => !o.allowed.some((g) => globMatch(g, f)));
  if (out.length) die('REFUSED: ' + out.length + ' file(s) already changed in the workspace fall outside the narrowed scope (e.g. ' + out.slice(0, 3).join(', ') + '): deliver them with the earlier /finish before relaunching; nothing changed', 9);
  atomicWrite(path.join(t, o.package + '.allowed'), o.allowed.join('\n') + '\n'); atomicWrite(ws, o.allowed.join('\n') + '\n', 0o644);
  if (!fs.existsSync(path.join(t, o.package + '.deny'))) atomicWrite(path.join(t, o.package + '.deny'), ''); // rewritten with the real list at the next launch
  atomicWrite(path.join(wsDir, '.local-worker', 'FINISH'), v2 + '\n', 0o644); // the workspace now uses the script that enforces .newonly/.deny/.addonly (kit/finish.sh itself is never touched)
  for (const [k, v] of [['newonly', o.newonly], ['editable', o.editable], ['addonly', o.addonly]]) atomicWrite(path.join(t, o.package + '.' + k), v.length ? v.join('\n') + '\n' : '');
  console.log('RESCOPED ' + o.package + ': allow-list narrowed to ' + o.allowed.length + ' entries, new-files-only/editable/add-only recorded');
}
const snapshot = (root) => { const managed = activeAgents(root); return { managed, scan: scanProcesses(root, managed) }; };

function pruneLocks(dir) { // leftovers of the old rename-based locks (.stale.*, .new.*) older than an hour; own directory only, regular files only
  try { for (const n of fs.readdirSync(dir)) { if (!/\.(stale|new)\./.test(n)) continue; const f = path.join(dir, n); const st = fs.lstatSync(f); if (st.isFile() && Date.now() - st.mtimeMs > 3600e3) fs.unlinkSync(f); } } catch { /* best effort */ }
}
async function start(o) {
  if (!o.package) die('--package is required'); if (!o.allowed.length) die('at least one --allowed glob is required'); if (!o.cmd.length) die('a command after -- is required');
  const d = dirs(o.root); fs.mkdirSync(d.locks, { recursive: true, mode: 0o700 }); fs.mkdirSync(d.agents, { recursive: true, mode: 0o700 });
  pruneLocks(d.locks);
  const A = path.join(d.agents, o.package);
  // 1. package lock (one live agent per package), then orphan check, then slot lock
  const pkgFile = path.join(d.locks, 'pkg-' + o.package + '.lock');
  const pkgLock = await acquire(pkgFile, { package: o.package }, 0); if (!pkgLock) die('package ' + o.package + ' is already active', 4);
  let slotLock = null, slotFile = null;
  const undo = () => { if (slotLock) release(slotFile, slotLock); release(pkgFile, pkgLock); };
  const prev = readJson(path.join(A, 'agent.json'));
  if (prev && prev.child && procStart(prev.child.pid) === prev.child.start) { undo(); die('an earlier process of ' + o.package + ' (pid ' + prev.child.pid + ') is still running; it is never killed by a start', 6); }
  let managed0; try { managed0 = activeAgents(o.root); } catch (e) { undo(); die('cannot determine running agents (' + e.message + '): fail closed', 8); }
  const orphanSlots = new Set(managed0.filter((a) => a.orphan && a.package !== o.package).map((a) => a.slot));
  const wanted = (o.slot ? [o.slot] : [1, 2, 3, 4]).filter((s) => !orphanSlots.has(s));
  for (const s of wanted) { const f = path.join(d.locks, 'slot-' + s + '.lock'); const l = await acquire(f, { package: o.package, slot: s }, 0); if (l) { slotLock = l; slotFile = f; o.slot = s; break; } }
  if (!slotLock) { undo(); die('no free agent slot (maximum ' + MAX_SLOTS + ' concurrent agents)', 3); }
  // 2. the capacity/overlap check and the registry write are one critical section (no time-of-check/time-of-use gap between two concurrent starts)
  const regFile = path.join(d.locks, 'registry.lock'); const reg = await acquire(regFile, { op: 'register' }, 30000);
  if (!reg) { undo(); die('registry lock busy'); }
  let snap; try { snap = snapshot(o.root); } catch (e) { release(regFile, reg); undo(); die('cannot determine running agents (' + e.message + '): fail closed', 8); }
  const others = snap.managed.filter((a) => a.package !== o.package && a.active).length + snap.scan.legacy.length;
  if (others >= MAX_SLOTS) { release(regFile, reg); undo(); die('no free agent slot: ' + others + ' agents are running (managed or legacy), maximum ' + MAX_SLOTS, 3); }
  let ov; try { ov = checkOverlap(o, snap.scan, snap.managed); } catch (e) { release(regFile, reg); undo(); die('cannot decide file ownership (' + e.message + '): fail closed', 5); }
  if (ov.refusal) { release(regFile, reg); undo(); die('REFUSED: allowed files overlap an active or reserved package: ' + ov.refusal, /legacy console of/.test(ov.refusal) ? 7 : 5); }
  if (o.requireScope) {
    const uncovered = o.allowed.filter((g) => nf(g) && !o.newonly.some((n) => globCovered(g, n)));
    if (uncovered.length) { release(regFile, reg); undo(); die('REFUSED: --newonly does not cover the new-files-only areas of ' + uncovered.join(', ') + ' (the overlap model relies on it)', 9); }
    const bad = verifyScope(o); if (bad.length) { release(regFile, reg); undo(); die('REFUSED: the workspace of ' + o.package + ' must be re-prepared (it is NOT deleted): ' + bad.join('; '), 9); }
    try { atomicWrite(path.join(o.root, 'kit', 'tasks', o.package + '.deny'), ov.deny.length ? ov.deny.join('\n') + '\n' : ''); } catch (e) { release(regFile, reg); undo(); die('cannot record the deny list (' + e.message + '): fail closed', 9); }
  }
  for (const sub of ['state', 'logs', 'outbox', 'evidence', 'claude-home', 'tmp', 'pg', 'bin']) fs.mkdirSync(path.join(A, sub), { recursive: true, mode: 0o700 });
  const info = { schema: 'hasm-agent/1', package: o.package, slot: o.slot, pid: process.pid, start: procStart(process.pid), allowed: o.allowed,
    workspace: path.join(o.root, o.package), dir: A, editable: o.editable, pgPort: PG_PORT_BASE + o.slot, startedAt: new Date().toISOString(), child: null, state: 'starting' };
  writeAtomic(path.join(A, 'agent.json'), info); release(regFile, reg);
  // 3. run the agent with its own environment; only this child is ever signalled. A `dotnet` shim in the agent's own bin dir routes heavy builds through the heavy mutex.
  installShims(A, d.locks, o);
  const env = { ...process.env, HASM_LOCAL_ROOT: o.root, HASM_AGENT_SLOT: String(o.slot), HASM_AGENT_PACKAGE: o.package, HASM_AGENT_DIR: A, HASM_OUTBOX: path.join(A, 'outbox'),
    CLAUDE_CONFIG_DIR: path.join(A, 'claude-home'), HASM_ISO_TMP: path.join(A, 'tmp'), HASM_PG_PORT: String(info.pgPort), HASM_LOCK_DIR: d.locks,
    TMPDIR: path.join(A, 'tmp'), PATH: path.join(A, 'bin') + path.delimiter + (process.env.PATH || '') };
  const child = cp.spawn(o.cmd[0], o.cmd.slice(1), { stdio: 'inherit', env });
  onLost = (f) => { process.stderr.write('multi-agent: LOCK LOST (' + f + '): its helper process died; stopping the agent of ' + o.package + '\n'); try { child.kill('SIGTERM'); } catch { /* exited */ } process.exit(10); };
  child.on('error', (e) => { process.stderr.write('multi-agent: cannot start: ' + e.message + '\n'); });
  await new Promise((r) => child.once('spawn', r).once('error', r));
  if (child.pid) { info.child = { pid: child.pid, start: procStart(child.pid) }; info.state = 'running'; writeAtomic(path.join(A, 'agent.json'), info); }
  for (const sg of ['SIGTERM', 'SIGINT']) process.on(sg, () => { try { child.kill(sg); } catch { /* exited */ } });
  const code = await new Promise((r) => child.once('close', (c, s) => r(c === null ? 128 + (os.constants.signals[s] || 0) : c)));
  info.state = 'exited'; info.exitCode = code; info.child = null; info.endedAt = new Date().toISOString(); writeAtomic(path.join(A, 'agent.json'), info);
  undo(); process.exit(code);
}
// bin/dotnet: build-like subcommands run under `with-lock --kind heavy` (once; nested dotnet calls inside a held build are not re-locked); everything else runs directly.
function installShims(A, locksDir, o) {
  const self = __filename; const binDir = path.join(A, 'bin');
  const real = (process.env.PATH || '').split(path.delimiter).filter((p) => p && path.resolve(p) !== path.resolve(binDir)).map((p) => path.join(p, 'dotnet')).find((f) => { try { fs.accessSync(f, fs.constants.X_OK); return fs.statSync(f).isFile(); } catch { return false; } });
  if (!real) return;
  const q = (s) => "'" + String(s).replace(/'/g, "'\\''") + "'";
  const sh = `#!/bin/sh\n# generated by multi-agent.js: heavy dotnet steps hold the global heavy-build mutex\nREAL=${q(real)}\ncase "\${1:-}" in\n  build|restore|test|publish|pack|msbuild|vstest|clean)\n    if [ -n "\${HASM_HEAVY_HELD:-}" ]; then exec "$REAL" "$@"; fi\n    exec ${q(process.execPath)} ${q(self)} with-lock --kind heavy --root ${q(o.root)} --package ${q(o.package)} -- "$REAL" "$@";;\n  *) exec "$REAL" "$@";;\nesac\n`;
  const f = path.join(binDir, 'dotnet'); const t = f + '.new.' + process.pid; fs.writeFileSync(t, sh, { mode: 0o755 }); fs.renameSync(t, f);
}
function status(o) {
  let snap; try { snap = snapshot(o.root); } catch (e) { if (o.termSafe || o.count) { console.log('UNKNOWN: ' + e.message); process.exit(8); } throw e; }
  const ag = snap.managed; const act = ag.filter((a) => a.active); const total = act.length + snap.scan.legacy.length;
  if (o.count) { console.log(String(total)); return; }
  if (o.termSafe) { const n = act.length + snap.scan.legacy.length + snap.scan.unknown.length; if (n === 0) { console.log('SAFE_TO_TERMINATE'); return; } console.log(`NOT_SAFE: managed=${act.length} legacy=${snap.scan.legacy.length} other-processes-in-workspaces=${snap.scan.unknown.length}`); process.exit(4); }
  const holder = (k) => { const f = path.join(dirs(o.root).locks, k + '.lock'); if (!isHeld(f)) return null; const l = readJson(f) || {}; return { package: l.package || null, slot: l.slot || null, pid: l.pid || null }; };
  const out = { max: MAX_SLOTS, active: total, managedActive: act.length,
    agents: ag.map((a) => ({ package: a.package, slot: a.slot, active: a.active, orphan: a.orphan, state: a.state, pid: a.pid, childPid: a.child ? a.child.pid : null, pgPort: a.pgPort, workspace: a.workspace, startedAt: a.startedAt })),
    legacy: snap.scan.legacy.map((l) => ({ package: l.package, pid: l.pid, workdir: l.workdir, allowListKnown: !!l.allowed })), otherProcesses: snap.scan.unknown, heavyBuild: holder('heavy'), pgRun: holder('pg') };
  if (o.json) { console.log(JSON.stringify(out, null, 1)); return; }
  console.log(`agents active: ${out.active}/${MAX_SLOTS} (legacy ${out.legacy.length})   heavy-build: ${out.heavyBuild ? 'held by ' + out.heavyBuild.package : 'free'}   pg-run: ${out.pgRun ? 'held by ' + out.pgRun.package : 'free'}`);
  for (const a of out.agents) console.log(`  slot ${a.slot}  ${a.package.padEnd(12)} ${a.active ? (a.orphan ? 'ORPHAN ' : 'ACTIVE ') : 'inactive'} state=${a.state} pid=${a.pid} child=${a.childPid} pg-port=${a.pgPort}`);
  for (const l of out.legacy) console.log(`  legacy     ${String(l.package).padEnd(12)} console pid=${l.pid} (started by the old launcher; counted, protected, never signalled)`);
}
function stop(o) {
  if (!o.package) die('--package is required'); const info = readJson(path.join(dirs(o.root).agents, o.package, 'agent.json'));
  if (!info || !info.child || procStart(info.child.pid) !== info.child.start) die('no running child recorded for ' + o.package, 1);
  process.kill(info.child.pid, 'SIGTERM'); console.log('SIGTERM sent to the recorded child pid ' + info.child.pid + ' of ' + o.package);
}
async function withLock(o) {
  if (!['heavy', 'pg', 'prep'].includes(o.kind)) die('--kind must be heavy, pg or prep'); if (!o.cmd.length) die('a command after -- is required');
  if (o.kind === 'prep' && !o.package) die('--package is required for --kind prep');
  const d = dirs(o.root); fs.mkdirSync(d.locks, { recursive: true, mode: 0o700 });
  const held = o.kind === 'heavy' ? 'HASM_HEAVY_HELD' : o.kind === 'pg' ? 'HASM_PG_HELD' : null;
  if (held && process.env[held]) { const r = cp.spawnSync(o.cmd[0], o.cmd.slice(1), { stdio: 'inherit' }); process.exit(r.status === null ? 1 : r.status); } // re-entrant: this process tree already holds it
  const f = path.join(d.locks, (o.kind === 'prep' ? 'prep-' + o.package : o.kind) + '.lock'); const t0 = Date.now();
  const l = await acquire(f, { kind: o.kind, package: process.env.HASM_AGENT_PACKAGE || o.package || null, slot: Number(process.env.HASM_AGENT_SLOT || o.slot || 0) }, 24 * 3600 * 1000);
  if (!l) die('could not acquire the ' + o.kind + ' mutex');
  process.stderr.write(`multi-agent: ${o.kind} mutex acquired after ${Date.now() - t0} ms\n`);
  let child; onLost = (f) => { process.stderr.write('multi-agent: LOCK LOST (' + f + '): its helper process died; stopping the guarded command\n'); try { child.kill('SIGTERM'); } catch { /* exited */ } process.exit(10); };
  child = cp.spawn(o.cmd[0], o.cmd.slice(1), { stdio: 'inherit', env: held ? { ...process.env, [held]: '1' } : process.env });
  for (const sg of ['SIGTERM', 'SIGINT']) process.on(sg, () => { try { child.kill(sg); } catch { /* exited */ } });
  const code = await new Promise((r) => { child.once('error', () => r(127)); child.once('close', (c, s) => r(c === null ? 128 + (os.constants.signals[s] || 0) : c)); });
  release(f, l); process.exit(code);
}
async function main() {
  const [cmd, ...rest] = process.argv.slice(2); const o = parse(rest);
  switch (cmd) {
    case 'start': return start(o);
    case 'status': case 'list': return status(o);
    case 'stop': return stop(o);
    case 'with-lock': return withLock(o);
    case 'rescope': return rescope(o);
    case 'overlap': {
      if (!o.allowed.length) die('--allowed is required'); let r; try { const s = snapshot(o.root); r = checkOverlap(o, s.scan, s.managed); } catch (e) { die('cannot decide (' + e.message + '): fail closed', 8); }
      if (r.refusal) die('REFUSED: ' + r.refusal, 5); console.log('NO_OVERLAP' + (r.deny.length ? ' (deny: ' + r.deny.join(' ') + ')' : '')); return undefined;
    }
    default: die('usage: multi-agent.js start|status|stop|with-lock|overlap ... (see the header)');
  }
  return undefined;
}
if (require.main === module) main().catch((e) => die(e.stack || String(e), 1));
module.exports = { pruneLocks, globRelation, globCovered, verifyScope, globsOverlap, globsIntersect, globMatch, findOverlap, cloudOwnedHit, coordinationAreas, procStart, alive, acquire, release, isHeld, scanProcesses, activeAgents, checkOverlap, MAX_SLOTS, CLOUD_OWNED, NEWFILE_PREFIXES };
