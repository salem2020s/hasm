#!/usr/bin/env node
"use strict";
// Incremental roadmap evidence refresh (read-only; no dependencies; uses git only).
//
// docs/roadmap-evidence.json records, per phase and slice, the source-level classification and the
// evidence (symbols, tests, paths, planned names, watch prefixes). Given a BASE sha (the stamp of the
// previous check) this tool finds the files changed between BASE and the target ref and re-greps ONLY
// the slices whose evidence files, watch prefixes or (for wired slices) the Hasm.Api/Hasm.Admin wiring
// could be affected. It prints the candidate class per affected slice and flags drift against the
// recorded class. It never edits classes: a human (or the lead) confirms and updates the JSON.
//
// usage: node scripts/ops/roadmap-evidence-refresh.js --base <sha> [--ref origin/main] [--repo .]
//          [--evidence docs/roadmap-evidence.json] [--phases 3.8C,4.3] [--json] [--write-evidence]
//        node scripts/ops/roadmap-evidence-refresh.js --base <sha> --resolve-all   (full re-grep)
//
// Classes: COMPLETE, INACTIVE, UNWIRED, PARTIAL, NOT_IMPLEMENTED, IN_PROGRESS, MIXED (family entry).
// Terms: symbols (src, tools/schema), tests (tests, src/frontend, tools, scripts), paths (exact files),
// planned (names that would exist once a NOT_IMPLEMENTED slice is built), watch (path prefixes).
// wiring: none | lib | api | admin | either  (api/admin/either: expect a reference in Hasm.Api and/or Hasm.Admin).
const { execFileSync } = require("child_process");
const fs = require("fs");
const path = require("path");

const SRC_SCOPE = ["src", "tools/schema"];
const TEST_SCOPE = ["tests", "src/frontend", "tools", "scripts"];
const API = "src/backend/Hasm.Api";
const ADMIN = "src/backend/Hasm.Admin";

function git(repo, args) {
  try {
    return execFileSync("git", ["-C", repo, ...args], { encoding: "utf8", maxBuffer: 256 * 1024 * 1024, stdio: ["ignore", "pipe", "ignore"] });
  } catch (e) {
    if (e.status === 1) return ""; // git grep: no match
    throw e;
  }
}

function grepFirst(repo, ref, term, scope) {
  const out = git(repo, ["grep", "-n", "-F", "-m1", "-e", term, ref, "--", ...scope]);
  const line = out.split("\n").find(Boolean);
  if (!line) return null;
  const rest = line.slice(ref.length + 1); // strip "<ref>:"
  const m = /^(.*?):(\d+):/.exec(rest);
  return m ? `${m[1]}:${m[2]}` : rest.slice(0, 120);
}

function grepFiles(repo, ref, term, scope) {
  const out = git(repo, ["grep", "-l", "-F", "-e", term, ref, "--", ...scope]);
  return out.split("\n").filter(Boolean).map((l) => l.slice(ref.length + 1));
}

function pathExists(repo, ref, p) {
  try {
    execFileSync("git", ["-C", repo, "cat-file", "-e", `${ref}:${p}`], { stdio: "ignore" });
    return true;
  } catch { return false; }
}

function shortSha(repo, ref, p) {
  return git(repo, ["log", "-1", "--format=%h", ref, "--", p]).trim() || null;
}

function changedFiles(repo, base, ref) {
  return git(repo, ["diff", "--name-only", base, ref]).split("\n").filter(Boolean);
}

// Resolve one slice against ref. Returns evidence + candidate class (heuristic, confirm by reading code).
function resolveSlice(repo, ref, slice) {
  const ev = { symbols: {}, tests: {}, paths: {}, planned: {}, wiringHits: [] };
  const files = new Set();
  let missing = 0, total = 0;
  for (const s of slice.symbols || []) {
    total++;
    const hit = grepFirst(repo, ref, s, SRC_SCOPE);
    ev.symbols[s] = hit ? { at: hit, sha: shortSha(repo, ref, hit.split(":")[0]) } : null;
    if (hit) files.add(hit.split(":")[0]); else missing++;
  }
  for (const t of slice.tests || []) {
    total++;
    const f = grepFiles(repo, ref, t, TEST_SCOPE);
    ev.tests[t] = f.length ? { files: f.length, first: f[0] } : null;
    if (f.length) files.add(f[0]); else missing++;
  }
  for (const p of slice.paths || []) {
    total++;
    const ok = pathExists(repo, ref, p);
    ev.paths[p] = ok ? { sha: shortSha(repo, ref, p) } : null;
    if (ok) files.add(p); else missing++;
  }
  const plannedPresent = [];
  for (const n of slice.planned || []) {
    const hit = grepFirst(repo, ref, n, SRC_SCOPE);
    ev.planned[n] = hit ? { at: hit } : null;
    if (hit) plannedPresent.push(n);
  }
  const wired = ["api", "admin", "either"].includes(slice.wiring);
  if (wired) {
    const scopes = slice.wiring === "api" ? [API] : slice.wiring === "admin" ? [ADMIN] : [API, ADMIN];
    for (const s of slice.symbols || []) {
      const f = grepFiles(repo, ref, s, scopes);
      for (const x of f) ev.wiringHits.push(`${s} -> ${x}`);
    }
    // a Program-level reference through a wrapper (for example UpdateApplyCommands) is not found by symbol:
    // the human note on the slice keeps that explanation.
  }
  let candidate;
  if (plannedPresent.length) candidate = "REVIEW_PLANNED_PRESENT";
  else if (total === 0) candidate = slice.class; // no machine terms: keep recorded
  else if (missing === total) candidate = "NOT_IMPLEMENTED";
  else if (missing > 0) candidate = "PARTIAL";
  else if (wired && ev.wiringHits.length === 0 && (slice.symbols || []).length) candidate = "UNWIRED";
  else candidate = slice.class === "INACTIVE" ? "INACTIVE" : "COMPLETE";
  return { evidence: ev, files: [...files], candidate, missing, total, plannedPresent };
}

function driftOf(recorded, candidate) {
  if (candidate === "REVIEW_PLANNED_PRESENT") return true;
  if (recorded === "MIXED") return false;
  if (recorded === candidate) return false;
  if (recorded === "INACTIVE" && candidate === "COMPLETE") return false; // inactive cannot be derived by grep
  if (recorded === "PARTIAL" && candidate === "PARTIAL") return false;
  if (recorded === "PARTIAL" && candidate === "COMPLETE") return false; // partial is a human reading
  return true;
}

function isAffected(slice, changed) {
  if (!changed.length) return false;
  const set = new Set(changed);
  for (const f of slice.evidenceFiles || []) if (set.has(f)) return true;
  for (const p of slice.paths || []) if (set.has(p)) return true;
  for (const w of slice.watch || []) if (changed.some((c) => c === w || c.startsWith(w))) return true;
  if (["api", "admin", "either"].includes(slice.wiring)) {
    if (changed.some((c) => c.startsWith(API + "/") || c.startsWith(ADMIN + "/"))) return true;
  }
  return false;
}

function refresh({ repo, base, ref, evidence, phases, resolveAll }) {
  const changed = resolveAll ? [] : changedFiles(repo, base, ref);
  const out = { base, ref, changedFiles: changed.length, affected: [], unaffected: 0, drift: [] };
  for (const [phase, slices] of Object.entries(evidence.phases)) {
    if (phases && !phases.includes(phase)) continue;
    for (const slice of slices) {
      if (!resolveAll && !isAffected(slice, changed)) { out.unaffected += slice.count || 1; continue; }
      const r = resolveSlice(repo, ref, slice);
      const drift = driftOf(slice.class, r.candidate);
      const watchChanged = (slice.watch || []).flatMap((w) => changed.filter((c) => c === w || c.startsWith(w)));
      const row = { phase, id: slice.id, recorded: slice.class, candidate: r.candidate, drift, missing: r.missing, total: r.total, watchChanged: watchChanged.slice(0, 8), plannedPresent: r.plannedPresent, wiringHits: r.evidence.wiringHits.slice(0, 4), _files: r.files, _evidence: r.evidence };
      out.affected.push(row);
      if (drift || watchChanged.length) out.drift.push(row);
    }
  }
  return out;
}

function render(res) {
  const L = [];
  L.push(`roadmap-evidence-refresh: base ${res.base} -> ${res.ref}: ${res.changedFiles} files changed, ${res.affected.length} slice entries re-checked, ${res.unaffected} slices untouched`);
  if (!res.affected.length) L.push("nothing to re-check");
  for (const r of res.affected) {
    const flag = r.drift ? "DRIFT" : r.watchChanged.length ? "WATCH" : "ok";
    L.push(`${flag.padEnd(5)} ${r.phase} ${r.id}: recorded ${r.recorded}, candidate ${r.candidate}, missing ${r.missing}/${r.total}` +
      (r.plannedPresent.length ? `, planned now present: ${r.plannedPresent.join(", ")}` : "") +
      (r.watchChanged.length ? `, changed under watch: ${r.watchChanged.join(", ")}` : ""));
  }
  L.push(res.drift.length ? `${res.drift.length} slice entries need a human decision (update class, counts and docs/ROADMAP-RECONCILIATION-2026-12-13.md).` : "no drift: recorded classes still hold.");
  return L.join("\n");
}

function args(argv) {
  const a = { repo: ".", ref: "origin/main", evidence: "docs/roadmap-evidence.json" };
  for (let i = 2; i < argv.length; i++) {
    const k = argv[i];
    if (k === "--json") a.json = true;
    else if (k === "--resolve-all") a.resolveAll = true;
    else if (k === "--write-evidence") a.write = true;
    else if (["--base", "--ref", "--repo", "--evidence", "--phases"].includes(k)) a[k.slice(2)] = argv[++i];
    else throw new Error(`unknown argument ${k}`);
  }
  if (!a.base && !a.resolveAll) throw new Error("--base <sha> is required (or --resolve-all)");
  if (a.resolveAll && !a.base) a.base = "(none)";
  return a;
}

function main() {
  const a = args(process.argv);
  const evPath = path.resolve(a.repo, a.evidence);
  const evidence = JSON.parse(fs.readFileSync(evPath, "utf8"));
  const phases = a.phases ? a.phases.split(",") : null;
  const res = refresh({ repo: a.repo, base: a.base, ref: a.ref, evidence, phases, resolveAll: a.resolveAll });
  if (a.write) {
    const head = git(a.repo, ["rev-parse", a.ref]).trim();
    for (const r of res.affected) {
      const slice = evidence.phases[r.phase].find((s) => s.id === r.id);
      slice.evidence = r._evidence;
      slice.evidenceFiles = r._files;
    }
    evidence.stamp = { ...evidence.stamp, lastRefreshBase: a.base, lastRefreshRef: a.ref, lastRefreshSha: head };
    fs.writeFileSync(evPath, JSON.stringify(evidence, null, 1) + "\n");
  }
  const printable = { ...res, affected: res.affected.map(({ _files, _evidence, ...x }) => x), drift: res.drift.map(({ _files, _evidence, ...x }) => x) };
  console.log(a.json ? JSON.stringify(printable, null, 1) : render(res));
  process.exitCode = res.drift.length ? 3 : 0;
}

if (require.main === module) {
  try { main(); } catch (e) { console.error(`error: ${e.message}`); process.exitCode = 2; }
}

module.exports = { resolveSlice, refresh, isAffected, driftOf, changedFiles, render };
