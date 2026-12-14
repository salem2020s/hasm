#!/usr/bin/env node
'use strict';
// Validates the Local master-chain manifest (docs/local-worker/WAVES.json). No dependencies. Fail closed: any problem is an error, nothing is repaired.
//   node waves-validate.js validate <manifest.json> [--repo <git dir> --base-refs main,feature/batch-1]
//   node waves-validate.js envelope-hash <manifest.json>             (sha256 of the canonical envelope; the owner approves this value once)
//   node waves-validate.js next <manifest.json> --done id1,id2        (JSON: {state:"ready"|"complete"|"blocked", wave, blockers})
//   node waves-validate.js field <wave.json> <field>                  (a string, or one array element per line)
const fs = require('fs'), crypto = require('crypto');
const { execFileSync } = require('child_process');
const { PROTECTED } = require('./broker-core.js');

const ID_RE = /^[A-Za-z0-9][A-Za-z0-9._-]{0,48}$/;
const FILE_RE = /^[A-Za-z0-9_][A-Za-z0-9._/-]*$/;
const HARD_MAX_ENTRIES = 200;
// never allowed in any wave, whatever the envelope says (in addition to the PROTECTED set of finish.sh / broker-core.js)
const FORBIDDEN = [
  /(^|\/)migrations?(\/|$)/i, /\.sql$/i, /(^|\/)\.github(\/|$)/i, /^tools\/verify(\/|$)/i, /(^|\/)CLAUDE\.md$/i,
  /^docs\/COORDINATION\.md$/i, /^docs\/INTEGRATION-STATUS\.md$/i, /^docs\/DECISIONS\.md$/i, /^\.git(\/|$)/i, /(^|\/)\.git(hub)?(\/|$)/i,
];

function evidenceDir(id) { return 'docs/evidence/' + id.toLowerCase(); }

// one allow-list entry: an exact file or `dir/*` (the only wildcard, last character, after a slash)
function entryProblem(e) {
  if (typeof e !== 'string' || e === '') return 'empty entry';
  if (e.startsWith('/') || /^[A-Za-z]:/.test(e) || e.includes('\\')) return 'absolute or backslash path: ' + e;
  if (e.includes('..')) return 'parent reference: ' + e;
  const star = e.indexOf('*');
  let base = e;
  if (star >= 0) {
    if (star !== e.length - 1 || e.length < 3 || e[e.length - 2] !== '/' || e.indexOf('*', star + 1) >= 0) return 'wildcard only as the final "/*": ' + e;
    base = e.slice(0, -1);   // "dir/"
    if (!FILE_RE.test(base.slice(0, -1))) return 'unsafe characters: ' + e;
    if (base.includes('//')) return 'empty path segment: ' + e;
  } else {
    if (!FILE_RE.test(e) || e.endsWith('/') || e.includes('//')) return 'unsafe or non-file path: ' + e;
  }
  const probes = star >= 0 ? [base, base + 'x', base + 'x/y'] : [e];
  for (const p of probes) {
    if (PROTECTED.test(p)) return 'protected path: ' + e;
    for (const f of FORBIDDEN) if (f.test(p)) return 'forbidden path (migration, SQL, CI, gates or coordination document): ' + e;
  }
  return null;
}
function insideEnvelope(e, roots) {
  const base = e.endsWith('/*') ? e.slice(0, -1) : e;   // "dir/" or the exact file
  return roots.some(r => base.startsWith(r));
}
function canonical(v) {
  if (Array.isArray(v)) return '[' + v.map(canonical).join(',') + ']';
  if (v && typeof v === 'object') return '{' + Object.keys(v).sort().map(k => JSON.stringify(k) + ':' + canonical(v[k])).join(',') + '}';
  return JSON.stringify(v);
}
function envelopeHash(env) { return crypto.createHash('sha256').update(canonical(env)).digest('hex'); }

function envelopeProblems(env) {
  const p = [];
  if (!env || typeof env !== 'object' || Array.isArray(env)) return ['envelope missing'];
  if (!Array.isArray(env.roots) || env.roots.length === 0) p.push('envelope.roots must be a non-empty array');
  else for (const r of env.roots) {
    if (typeof r !== 'string' || !FILE_RE.test(r.replace(/\/$/, '')) || r.includes('..') || r.includes('//')) { p.push('unsafe envelope root: ' + r); continue; }
    if (r === '' || r === '/') p.push('envelope root too wide: ' + r);
    if (!r.includes('/')) p.push('envelope root must be a directory path below the repository root (at least one slash): ' + r);
    if (r.endsWith('/') && r.split('/').filter(Boolean).length < 2) p.push('envelope root too wide (top-level directory): ' + r);
    const probe = r.endsWith('/') ? r + 'x' : r;
    if (PROTECTED.test(probe) || FORBIDDEN.some(f => f.test(probe) || f.test(probe + '/x'))) p.push('envelope root covers a protected path: ' + r);
  }
  if (!Number.isInteger(env.maxEntries) || env.maxEntries < 1 || env.maxEntries > HARD_MAX_ENTRIES) p.push('envelope.maxEntries must be an integer 1..' + HARD_MAX_ENTRIES);
  const known = new Set(['roots', 'maxEntries']);
  for (const k of Object.keys(env)) if (!known.has(k)) p.push('unknown envelope field: ' + k);
  return p;
}

// opts.isAncestor(sha) -> boolean (optional; without it the ancestor rule is reported as NOT CHECKED by the CLI, never as passed)
function validateManifest(m, opts) {
  opts = opts || {};
  const errors = [];
  const err = (w, s) => errors.push((w ? '[' + w + '] ' : '') + s);
  if (!m || typeof m !== 'object' || Array.isArray(m)) return ['manifest is not an object'];
  if (m.schema !== 'hasm-local-waves/1') err('', 'schema must be "hasm-local-waves/1"');
  const envErr = envelopeProblems(m.envelope);
  envErr.forEach(e => err('', e));
  if (!Array.isArray(m.waves) || m.waves.length === 0) { err('', 'waves must be a non-empty array'); return errors; }
  const ids = new Set();
  for (const w of m.waves) {
    const id = w && typeof w.id === 'string' ? w.id : '?';
    if (!w || typeof w !== 'object') { err('', 'wave is not an object'); continue; }
    if (!ID_RE.test(id)) err(id, 'id must match ' + ID_RE);
    if (ids.has(id)) err(id, 'duplicate wave id');
    ids.add(id);
    const known = new Set(['id', 'packages', 'brief', 'baseSha', 'allowed', 'dependsOn', 'firstMessage']);
    for (const k of Object.keys(w)) if (!known.has(k)) err(id, 'unknown field: ' + k);
    if (!Array.isArray(w.packages) || w.packages.length === 0 || !w.packages.every(x => typeof x === 'string' && ID_RE.test(x))) err(id, 'packages must be a non-empty array of package ids');
    if (typeof w.brief !== 'string' || !/^docs\/local-worker\/[A-Za-z0-9._-]+\.md$/.test(w.brief)) err(id, 'brief must be docs/local-worker/<file>.md');
    if (typeof w.baseSha !== 'string' || !/^[0-9a-f]{40}$/.test(w.baseSha)) err(id, 'baseSha must be 40 lowercase hex');
    else if (opts.isAncestor && !opts.isAncestor(w.baseSha)) err(id, 'baseSha is not an ancestor of an approved branch (origin/main or origin/feature/batch-1)');
    if (typeof w.firstMessage !== 'string' || w.firstMessage.trim() === '' || w.firstMessage.length > 12000) err(id, 'firstMessage must be a non-empty string of at most 12000 characters');
    if (!Array.isArray(w.dependsOn) || !w.dependsOn.every(x => typeof x === 'string')) err(id, 'dependsOn must be an array of wave ids');
    if (!Array.isArray(w.allowed) || w.allowed.length === 0) { err(id, 'allowed must be a non-empty array'); continue; }
    const max = Number.isInteger(m.envelope && m.envelope.maxEntries) ? Math.min(m.envelope.maxEntries, HARD_MAX_ENTRIES) : HARD_MAX_ENTRIES;
    if (w.allowed.length > max) err(id, 'too many allowed entries (' + w.allowed.length + ' > ' + max + ')');
    const seen = new Set();
    for (const e of w.allowed) {
      const pr = entryProblem(e);
      if (pr) { err(id, pr); continue; }
      if (seen.has(e)) err(id, 'duplicate allowed entry: ' + e);
      seen.add(e);
      if (Array.isArray(m.envelope && m.envelope.roots) && !insideEnvelope(e, m.envelope.roots)) err(id, 'ENVELOPE VIOLATION: outside the approved roots: ' + e);
    }
    if (ID_RE.test(id) && !w.allowed.includes(evidenceDir(id) + '/*')) err(id, 'allowed must contain ' + evidenceDir(id) + '/* (the wave state and its FINAL.md marker)');
  }
  // dependsOn: known ids, no self reference, acyclic
  const byId = new Map(m.waves.filter(w => w && typeof w.id === 'string').map(w => [w.id, w]));
  for (const w of byId.values()) for (const d of Array.isArray(w.dependsOn) ? w.dependsOn : []) {
    if (d === w.id) err(w.id, 'depends on itself');
    else if (!byId.has(d)) err(w.id, 'dependsOn unknown wave: ' + d);
  }
  const state = new Map();
  const visit = (id, path) => {
    if (state.get(id) === 2) return;
    if (state.get(id) === 1) { err(id, 'dependency cycle: ' + path.concat(id).join(' -> ')); return; }
    state.set(id, 1);
    const w = byId.get(id);
    for (const d of w && Array.isArray(w.dependsOn) ? w.dependsOn : []) if (byId.has(d) && d !== id) visit(d, path.concat(id));
    state.set(id, 2);
  };
  for (const id of byId.keys()) visit(id, []);
  return errors;
}

// first row (manifest order) that is not done and whose dependencies are all done
function nextWave(m, doneIds) {
  const done = new Set(doneIds);
  const pending = m.waves.filter(w => !done.has(w.id));
  if (pending.length === 0) return { state: 'complete', wave: null, blockers: [] };
  for (const w of pending) if (w.dependsOn.every(d => done.has(d))) return { state: 'ready', wave: w, blockers: [] };
  return { state: 'blocked', wave: null, blockers: pending.map(w => w.id + ' waits for ' + w.dependsOn.filter(d => !done.has(d)).join(',')) };
}

function main(argv) {
  const [cmd, file, ...rest] = argv;
  const opt = (n) => { const i = rest.indexOf(n); return i >= 0 ? rest[i + 1] : undefined; };
  const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8'));
  if (cmd === 'validate') {
    const m = readJson(file); const repo = opt('--repo');
    let isAncestor;
    if (repo) {
      const refs = (opt('--base-refs') || 'main,feature/batch-1').split(',').map(s => 'refs/remotes/origin/' + s.trim());
      const have = refs.filter(r => { try { execFileSync('git', ['-C', repo, 'rev-parse', '--verify', '-q', r], { stdio: 'ignore' }); return true; } catch (e) { return false; } });
      if (have.length === 0) { console.error('INVALID: none of the approved base refs exists in ' + repo); return 1; }
      isAncestor = (sha) => have.some(r => { try { execFileSync('git', ['-C', repo, 'merge-base', '--is-ancestor', sha, r], { stdio: 'ignore' }); return true; } catch (e) { return false; } });
    }
    const errs = validateManifest(m, { isAncestor });
    if (errs.length) { errs.forEach(e => console.error('INVALID: ' + e)); return 1; }
    console.log('OK waves=' + m.waves.length + (repo ? '' : ' (baseSha ancestry NOT CHECKED: no --repo)')); return 0;
  }
  if (cmd === 'envelope-hash') { const m = readJson(file); console.log(envelopeHash(m.envelope)); return 0; }
  if (cmd === 'next') { const m = readJson(file); console.log(JSON.stringify(nextWave(m, (opt('--done') || '').split(',').filter(Boolean)))); return 0; }
  if (cmd === 'field') {
    const v = readJson(file)[rest[0]];
    if (Array.isArray(v)) v.forEach(x => console.log(x)); else if (typeof v === 'string') process.stdout.write(v + '\n'); else return 1;
    return 0;
  }
  console.error('usage: waves-validate.js validate|envelope-hash|next|field <file> ...'); return 2;
}
if (require.main === module) { try { process.exitCode = main(process.argv.slice(2)); } catch (e) { console.error('INVALID: ' + e.message); process.exitCode = 1; } }
module.exports = { validateManifest, entryProblem, envelopeHash, nextWave, envelopeProblems, evidenceDir };
