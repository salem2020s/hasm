#!/usr/bin/env node
'use strict';
// Pre-assignment implementation audit (docs/PRE-ASSIGNMENT-AUDIT.md). Read-only, no dependencies.
// Usage: node scripts/ops/pre-assignment-audit.js --slices <file.json> [--repo <dir>] [--main-ref origin/main]
//        [--ref-pattern refs/remotes/origin/] [--prs-json <file>] [--scope "src tests tools/schema"] [--json]
// Slices JSON: {"package":"X","slices":[{"id":"P1","title":"..","symbols":[],"paths":[],"endpoints":[],"tests":[],"migrations":[],"flags":[]}]}
// symbols/endpoints/tests are fixed strings searched with git grep; paths/migrations are globs (* and **) on file names.
// Classification is a CANDIDATE only; the auditor confirms it against the definitions in the procedure document.
const { execFileSync } = require('node:child_process');
const fs = require('node:fs');

function parseArgs(argv) {
  const o = { repo: process.cwd(), mainRef: 'origin/main', refPattern: 'refs/remotes/origin/', scope: ['src', 'tests', 'tools/schema'], json: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--slices') o.slices = argv[++i];
    else if (a === '--repo') o.repo = argv[++i];
    else if (a === '--main-ref') o.mainRef = argv[++i];
    else if (a === '--ref-pattern') o.refPattern = argv[++i];
    else if (a === '--prs-json') o.prs = argv[++i];
    else if (a === '--scope') o.scope = argv[++i].split(/\s+/).filter(Boolean);
    else if (a === '--json') o.json = true;
    else throw new Error('unknown argument ' + a);
  }
  if (!o.slices) throw new Error('--slices is required');
  return o;
}

function git(repo, args, okCodes = [0]) {
  try {
    return execFileSync('git', args, { cwd: repo, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024, stdio: ['ignore', 'pipe', 'pipe'] });
  } catch (e) {
    if (e.status !== undefined && e.status === 1 && okCodes.includes(1)) return e.stdout || '';
    throw e;
  }
}

const short = (repo, ref) => git(repo, ['rev-parse', '--short=8', ref]).trim();

function globToRegex(g) {
  let r = '';
  for (let i = 0; i < g.length; i++) {
    const c = g[i];
    if (c === '*') { if (g[i + 1] === '*') { r += '.*'; i++; } else r += '[^/]*'; }
    else r += c.replace(/[.+?^${}()|[\]\\]/g, '\\$&');
  }
  return new RegExp(r + '$');
}

function listRefs(o) {
  const out = git(o.repo, ['for-each-ref', '--format=%(refname) %(objectname)', o.refPattern]).trim();
  const mainSha = git(o.repo, ['rev-parse', o.mainRef]).trim();
  const refs = [];
  for (const line of out ? out.split('\n') : []) {
    const [name, sha] = line.split(' ');
    if (sha === mainSha || name.endsWith('/HEAD')) continue;
    refs.push({ name: name.replace(o.refPattern, ''), spec: sha, kind: 'branch' });
  }
  if (o.prs) {
    const prs = JSON.parse(fs.readFileSync(o.prs, 'utf8'));
    for (const p of prs) {
      const sha = (p.head && p.head.sha) || p.sha;
      const num = p.number !== undefined ? p.number : p.n;
      const ref = (p.head && p.head.ref) || p.ref || p.h;
      let ok = true;
      try { git(o.repo, ['cat-file', '-e', sha + '^{commit}']); } catch { ok = false; }
      if (ok && sha !== mainSha) refs.push({ name: `PR#${num} (${ref})`, spec: sha, kind: 'pr' });
      else if (!ok) refs.push({ name: `PR#${num} (${ref})`, spec: null, kind: 'pr-unfetched' });
    }
  }
  return refs;
}

function changedFiles(o, ref) {
  try {
    const out = git(o.repo, ['diff', '--name-only', `${o.mainRef}...${ref.spec}`]).trim();
    const all = out ? out.split('\n') : [];
    return all.filter((f) => o.scope.some((p) => f === p || f.startsWith(p.replace(/\/$/, '') + '/')));
  } catch { return null; } // no merge base (unrelated history, e.g. audit/design-artifacts)
}

function grepRef(o, spec, term, files) {
  const args = ['grep', '-n', '-I', '-F', '--no-color', '-e', term, spec, '--'];
  const paths = files || o.scope;
  if (!paths.length) return [];
  args.push(...paths);
  const out = git(o.repo, args, [0, 1]).trim();
  if (!out) return [];
  return out.split('\n').slice(0, 200).map((l) => {
    const rest = l.slice(spec.length + 1);
    const m = /^(.*?):(\d+):/.exec(rest);
    return m ? { file: m[1], line: Number(m[2]) } : null;
  }).filter(Boolean);
}

function lastCommit(o, spec, file) {
  try { return git(o.repo, ['log', '-1', '--format=%h', spec, '--', file]).trim(); } catch { return '?'; }
}

function termsOf(s) {
  const t = [];
  for (const k of ['symbols', 'endpoints', 'tests']) for (const v of s[k] || []) t.push({ kind: k, value: v });
  for (const k of ['paths', 'migrations']) for (const v of s[k] || []) t.push({ kind: k, value: v });
  return t;
}

const isTest = (f) => /(^|\/)tests?\//.test(f) || /Tests?\.cs$|\.test\.[jt]sx?$/.test(f);
const isApi = (f) => /^src\/backend\/Hasm\.Api\//.test(f);

function auditSlice(o, s, refs, mainTree) {
  const res = { id: s.id, title: s.title || '', terms: [], overlaps: [] };
  for (const t of termsOf(s)) {
    const e = { kind: t.kind, value: t.value, main: [], hasProd: false, hasApi: false, hasTest: false };
    if (t.kind === 'paths' || t.kind === 'migrations') {
      const re = globToRegex(t.value);
      for (const f of mainTree) if (re.test(f)) e.main.push({ file: f, line: 0 });
    } else {
      e.main = grepRef(o, o.mainRef, t.value);
    }
    for (const h of e.main) {
      h.commit = lastCommit(o, o.mainRef, h.file);
      if (isTest(h.file)) e.hasTest = true; else if (/^src\//.test(h.file)) { e.hasProd = true; if (isApi(h.file)) e.hasApi = true; }
    }
    e.main = e.main.slice(0, 5);
    res.terms.push(e);
  }
  for (const r of refs) {
    if (!r.spec) { res.overlaps.push({ ref: r.name, note: 'head not fetched locally: NOT CHECKED' }); continue; }
    const files = changedFiles(o, r);
    if (files === null) { res.overlaps.push({ ref: r.name, note: 'no merge base with main: skipped' }); continue; }
    if (!files.length) continue;
    const hits = [];
    for (const t of termsOf(s)) {
      if (t.kind === 'paths' || t.kind === 'migrations') {
        const re = globToRegex(t.value);
        for (const f of files) if (re.test(f)) hits.push({ term: t.value, file: f, line: 0 });
      } else {
        for (const h of grepRef(o, r.spec, t.value, files)) hits.push({ term: t.value, file: h.file, line: h.line });
      }
    }
    if (hits.length) res.overlaps.push({ ref: r.name, sha: short(o.repo, r.spec), hits: hits.slice(0, 5), count: hits.length });
  }
  res.candidate = classify(s, res);
  return res;
}

function classify(s, res) {
  const found = res.terms.filter((t) => t.main.length);
  const missing = res.terms.filter((t) => !t.main.length);
  const branchHits = res.overlaps.some((x) => x.hits && x.hits.length);
  const prodFound = res.terms.some((t) => t.hasProd);
  const needsApi = (s.endpoints || []).length > 0;
  const apiFound = res.terms.some((t) => t.hasApi);
  if (!found.length) return branchHits ? 'IN PROGRESS' : 'NOT IMPLEMENTED';
  if (missing.length && missing.every((t) => t.kind === 'endpoints') && prodFound && !apiFound) return 'IMPLEMENTED BUT UNWIRED';
  if (missing.length) return 'PARTIALLY IMPLEMENTED';
  if (prodFound && !apiFound && (needsApi || (s.requireApi === true))) return 'IMPLEMENTED BUT UNWIRED';
  if (apiFound && (s.flags || []).length) {
    const flagHit = res.terms.some((t) => t.kind === 'symbols' && (s.flags || []).includes(t.value));
    if (flagHit) return 'IMPLEMENTED BUT INACTIVE';
  }
  if (branchHits) return 'COMPLETE (check overlapping refs)';
  return 'COMPLETE';
}

function run(argv, out = process.stdout) {
  const o = parseArgs(argv);
  const spec = JSON.parse(fs.readFileSync(o.slices, 'utf8'));
  const mainSha = short(o.repo, o.mainRef);
  const refs = listRefs(o);
  const tree = git(o.repo, ['ls-tree', '-r', '--name-only', o.mainRef]).trim().split('\n');
  const results = spec.slices.map((s) => auditSlice(o, s, refs, tree));
  const report = { package: spec.package || '', main: mainSha, refsChecked: refs.length, results };
  if (o.json) { out.write(JSON.stringify(report, null, 2) + '\n'); return report; }
  const lines = [`# Pre-assignment audit: ${report.package}`, `main ${o.mainRef} = ${mainSha}; refs checked: ${refs.length}`, '',
    '| Slice | Candidate | Evidence on main (file:line @commit) | Missing terms | Overlapping refs (unmerged) |', '|---|---|---|---|---|'];
  for (const r of results) {
    const ev = r.terms.filter((t) => t.main.length).map((t) => `${t.value} -> ${t.main[0].file}${t.main[0].line ? ':' + t.main[0].line : ''} @${t.main[0].commit}`);
    const miss = r.terms.filter((t) => !t.main.length).map((t) => t.value);
    const ov = r.overlaps.map((x) => x.hits ? `${x.ref} @${x.sha} (${x.count}: ${x.hits[0].file}${x.hits[0].line ? ':' + x.hits[0].line : ''})` : `${x.ref}: ${x.note}`);
    lines.push(`| ${r.id} ${r.title} | ${r.candidate} | ${ev.join('<br>') || '-'} | ${miss.join(', ') || '-'} | ${ov.join('<br>') || '-'} |`);
  }
  out.write(lines.join('\n') + '\n');
  return report;
}

if (require.main === module) {
  try { run(process.argv.slice(2)); } catch (e) { process.stderr.write('pre-assignment-audit: ' + e.message + '\n'); process.exit(2); }
}
module.exports = { run, globToRegex, classify };
