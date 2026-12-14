#!/usr/bin/env node
// Local PostgreSQL test gate (docs/LOCAL-PG-RUNNER-DESIGN.md): class-exact filter, source-based discovery of newly authored tests, strict TRX verification.
// Not a protected file: it never replaces tools/verify/pg-shard.js or pg-trx-check.js, which stay the Cloud grading tools (Cloud keeps registry ownership and final validation).
//   discover [--src <dir>] [--registry <file>]                           JSON: per test class the registry count (or null) and the count derived from source ([Fact]-like methods + [InlineData] rows; null when a theory uses MemberData/ClassData)
//   filter   --class <C> [--class <C>]...                                class-exact VSTest filter: FullyQualifiedName~Hasm.Database.IntegrationTests.<C>. joined with |   (trailing dot: CashAccountTests never selects CashAccountAccessTests)
//   plan     --class <C>... [--expect <C>=<N>]...                       refuses (exit 2) before any build or cluster when a class is unknown or has no registry/explicit/derivable count; prints the expectations
//   check    --trx <file> --class <C>... [--expect <C>=<N>]...           strict verdict: every selected class executed exactly its expected count, all Passed, nothing skipped/not executed/failed, no class outside the selection
// Discovery is recursive under the test project (e.g. Lw13/): symlinks, nesting/file-count bounds and one class name in two directories are all refused (fail closed).
// Expected count per class: the registry count when registered (Cloud's number); else --expect (explicit evidence from local discovery); else the source-derived count when derivable; else refuse.
// All results are LOCAL EVIDENCE. Exit: 0 verdict PASS | 1 verdict FAIL (details on stdout as JSON) | 2 usage / refusal.
"use strict";
const fs = require("fs");
const path = require("path");
const PREFIX = "Hasm.Database.IntegrationTests.";
const CLASS_RE = /^[A-Za-z][A-Za-z0-9_]{0,100}$/;
const ROOT = path.resolve(__dirname, "..", "..");
const DEFAULT_SRC = path.join(ROOT, "tests", "integration", "Hasm.Database.IntegrationTests");
const DEFAULT_REGISTRY = path.join(ROOT, ".github", "workflows", "backend.yml");
const refuse = m => { const e = new Error(m); e.refusal = true; return e; };

function parseRegistryText(text) {   // the EXPECTED = { "Class": n, ... } block of backend.yml (read only; Cloud owns it)
  const m = text.match(/EXPECTED\s*=\s*\{([\s\S]*?)\}/);
  if (!m) return {};
  const o = {};
  for (const x of m[1].matchAll(/"([A-Za-z0-9_]+)"\s*:\s*(\d+)/g)) o[x[1]] = Number(x[2]);
  return o;
}
const FACT = /^\s*\[(PostgresFact|PostgresRoleFact|Fact)\b/;
const THEORY = /^\s*\[(PostgresTheory|Theory)\b/;
const SKIP_DIRS = new Set(["bin", "obj", "node_modules"]);
const MAX_DEPTH = 8, MAX_CS_FILES = 5000, MAX_DIRS = 2000;
/** Lists the *.cs files under srcDir RECURSIVELY and deterministically (sorted by relative path, "/" separators). Fail closed: any symlink (root, directory or file) is refused; bin/obj/node_modules are not entered; more than MAX_DEPTH levels, MAX_DIRS directories or MAX_CS_FILES files is refused. */
function listSources(srcDir) {
  if (fs.lstatSync(srcDir).isSymbolicLink()) throw refuse(`${srcDir}: the test source directory is a symlink (refused)`);
  const files = []; let dirs = 0;
  const walk = (abs, rel, depth) => {
    if (depth > MAX_DEPTH) throw refuse(`${rel || "."}: directory nesting deeper than ${MAX_DEPTH} (refused)`);
    if (++dirs > MAX_DIRS) throw refuse(`more than ${MAX_DIRS} directories under the test source (refused)`);
    for (const e of fs.readdirSync(abs, { withFileTypes: true }).sort((x, y) => (x.name < y.name ? -1 : x.name > y.name ? 1 : 0))) {
      const r = rel ? `${rel}/${e.name}` : e.name;
      if (e.isSymbolicLink()) throw refuse(`${r}: symlink in the test source (refused)`);
      if (e.isDirectory()) { if (!SKIP_DIRS.has(e.name)) walk(path.join(abs, e.name), r, depth + 1); }
      else if (e.isFile() && e.name.endsWith(".cs")) { if (files.length >= MAX_CS_FILES) throw refuse(`more than ${MAX_CS_FILES} .cs files under the test source (refused)`); files.push(r); }
    }
  };
  walk(srcDir, "", 0);
  return files.sort((x, y) => (x < y ? -1 : x > y ? 1 : 0));
}
/** Derives per class { methods, derivable } from C# source (recursive via listSources; the same class name in two DIFFERENT directories is refused as ambiguous, within one directory it still merges as before, e.g. partial classes): a Fact = 1 case; a Theory = number of [InlineData] rows, or not derivable when it uses MemberData/ClassData. */
function discoverSource(srcDir) {
  const out = {};
  for (const f of listSources(srcDir)) {
    let cls = null, kind = null, rows = 0, dyn = false;
    const flush = () => { if (cls && kind) { if (kind === "fact") out[cls].cases += 1; else if (dyn) { out[cls].derivable = false; out[cls].dynamic_theories += 1; } else out[cls].cases += rows; out[cls].methods += 1; } kind = null; rows = 0; dyn = false; };
    for (const line of fs.readFileSync(path.join(srcDir, ...f.split("/")), "utf8").split(/\r?\n/)) {
      const c = line.match(/^(?:public|internal)\s+(?:sealed\s+|static\s+|abstract\s+|partial\s+)*class\s+([A-Za-z0-9_]+)/);
      if (c) {
        flush(); cls = c[1];
        const dir = path.posix.dirname(f);
        if (!out[cls]) out[cls] = { file: f, dir, methods: 0, cases: 0, derivable: true, dynamic_theories: 0 };
        else if (out[cls].dir !== dir) throw refuse(`${cls}: declared in two directories (${out[cls].file} and ${f}): ambiguous class name (refused)`);
        continue;
      }
      if (!cls) continue;
      if (FACT.test(line)) { flush(); kind = "fact"; continue; }
      if (THEORY.test(line)) { flush(); kind = "theory"; continue; }
      if (kind === "theory") { if (/^\s*\[InlineData\b/.test(line)) rows += (line.match(/\[InlineData\b/g) || []).length; else if (/^\s*\[(MemberData|ClassData)\b/.test(line)) dyn = true; }
      if (kind && /^\s*(public|internal)\s+(async\s+)?[A-Za-z<>\[\]?,. ]+\s+[A-Za-z0-9_]+\s*\(/.test(line)) flush();
    }
    flush();
  }
  for (const k of Object.keys(out)) if (out[k].methods === 0) delete out[k];   // helper classes without tests
  return out;
}
function discover(srcDir, registryFile) {
  const src = discoverSource(srcDir);
  const reg = fs.existsSync(registryFile) ? parseRegistryText(fs.readFileSync(registryFile, "utf8")) : {};
  const classes = {};
  for (const k of new Set([...Object.keys(src), ...Object.keys(reg)])) {
    classes[k] = { registry: k in reg ? reg[k] : null, source: k in src ? (src[k].derivable ? src[k].cases : null) : null, in_source: k in src, methods: k in src ? src[k].methods : 0 };
  }
  return { evidence: "LOCAL EVIDENCE", classes };
}
function filterFor(classes) {
  if (!classes.length) throw refuse("at least one --class is required");
  for (const c of classes) if (!CLASS_RE.test(c)) throw refuse(`invalid class name ${JSON.stringify(c)}`);
  return [...new Set(classes)].map(c => `FullyQualifiedName~${PREFIX}${c}.`).join("|");
}
const attrs = tag => { const o = {}; for (const m of tag.matchAll(/([A-Za-z:]+)="([^"]*)"/g)) o[m[1]] = m[2]; return o; };
const unesc = s => s.replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, "&");

/** Expected count per selected class and where it comes from; problems when a class is unknown or has no derivable/explicit count. */
function expectations(classes, expectArg, disc) {
  const problems = [], expected = {}, expectedFrom = {};
  for (const c of classes) {
    const d = disc.classes[c];
    if (!d || !d.in_source) { problems.push(`${c}: not a test class in the source`); continue; }
    const ex = expectArg[c];
    if (d.registry != null) {
      if (ex != null && ex !== d.registry) problems.push(`${c}: --expect ${ex} contradicts the registry ${d.registry} (the registry is Cloud's number)`);
      expected[c] = d.registry; expectedFrom[c] = "registry";
    } else if (ex != null) { expected[c] = ex; expectedFrom[c] = "explicit"; if (d.source != null && d.source !== ex) problems.push(`${c}: --expect ${ex} differs from the ${d.source} cases derived from source`); }
    else if (d.source != null) { expected[c] = d.source; expectedFrom[c] = "source"; }
    else problems.push(`${c}: not in the registry and its count is not derivable from source (MemberData/ClassData theory): pass --expect ${c}=<N>`);
  }
  return { problems, expected, expectedFrom };
}
/** Pure verdict. classes: selected names; expectArg: {Class: n}; disc: discover() result. */
function check(trxText, classes, expectArg, disc) {
  const { problems, expected, expectedFrom } = expectations(classes, expectArg, disc);
  const results = [], seen = {}, outcomes = {}, failures = [];
  const re = /<UnitTestResult\b([^>]*?)(\/>|>([\s\S]*?)<\/UnitTestResult>)/g;
  for (const m of trxText.matchAll(re)) {
    const a = attrs(m[1]); const name = unesc(a.testName || ""); const o = a.outcome || "Unknown";
    const cls = (name.startsWith(PREFIX) ? name.slice(PREFIX.length).split(".")[0] : "") || `(foreign:${name.slice(0, 60)})`;
    results.push({ cls, name, outcome: o }); seen[cls] = (seen[cls] || 0) + 1; outcomes[o] = (outcomes[o] || 0) + 1;
    if (o !== "Passed") { const msg = ((m[3] || "").match(/<Message>([\s\S]*?)<\/Message>/) || [])[1] || ""; failures.push({ test: name, outcome: o, message: unesc(msg).split(/\r?\n/).slice(0, 4).join(" | ").slice(0, 600) }); }
  }
  if (!results.length) problems.push("the TRX contains no test result");
  for (const c of classes) if (c in expected && (seen[c] || 0) !== expected[c]) problems.push(`${c}: expected ${expected[c]} (${expectedFrom[c]}), executed ${seen[c] || 0}`);
  for (const k of Object.keys(seen)) if (!classes.includes(k)) problems.push(`${k}: ${seen[k]} result(s) outside the selected classes`);
  const bad = Object.keys(outcomes).filter(o => o !== "Passed");
  if (bad.length) problems.push(`outcomes ${JSON.stringify(outcomes)}: only Passed is accepted (failed, skipped and not executed all fail the gate)`);
  const cm = trxText.match(/<Counters\b[^>]*>/); const cn = cm ? attrs(cm[0]) : null;
  if (!cn) problems.push("the TRX has no Counters element");
  else {
    const n = k => Number(cn[k] || 0);
    if (!(n("total") === n("executed") && n("passed") === n("total") && n("failed") === 0 && n("notExecuted") === 0 && n("inconclusive") === 0 && n("aborted") === 0 && n("timeout") === 0 && n("error") === 0)) problems.push(`TRX counters not clean: ${cm[0]}`);
    if (n("total") !== results.length) problems.push(`TRX counters total ${n("total")} differ from the ${results.length} results`);
  }
  return { verdict: problems.length ? "FAIL" : "PASS", evidence: "LOCAL EVIDENCE (not a Cloud validation; Cloud keeps registry and final validation)", classes: Object.fromEntries(classes.map(c => [c, { expected: expected[c] ?? null, expected_from: expectedFrom[c] ?? null, executed: seen[c] || 0 }])), outcomes, problems, failures: failures.slice(0, 40) };
}
module.exports = { expectations, discover, discoverSource, listSources, filterFor, check, parseRegistryText, PREFIX };

if (require.main === module) {
  try {
    const [cmd, ...rest] = process.argv.slice(2);
    const o = { class: [], expect: [] };
    const known = { discover: ["--src", "--registry"], filter: ["--class"], plan: ["--class", "--expect", "--src", "--registry"], check: ["--trx", "--class", "--expect", "--src", "--registry"] };
    if (!known[cmd]) throw refuse("usage: local-pg-gate.js discover|filter|check (see the file header)");
    for (let i = 0; i < rest.length; i += 2) {
      if (!known[cmd].includes(rest[i]) || rest[i + 1] === undefined) throw refuse(`unknown or incomplete option ${rest[i]}`);
      const k = rest[i].slice(2); if (k === "class" || k === "expect") o[k].push(rest[i + 1]); else if (k in o) throw refuse(`${rest[i]} given twice`); else o[k] = rest[i + 1];
    }
    const src = o.src || DEFAULT_SRC, reg = o.registry || DEFAULT_REGISTRY;
    if (cmd === "discover") console.log(JSON.stringify(discover(src, reg), null, 1));
    else if (cmd === "filter") process.stdout.write(filterFor(o.class));
    else {
      if (cmd === "check" && !o.trx) throw refuse("--trx is required");
      const expectArg = {};
      for (const e of o.expect) { const m = e.match(/^([A-Za-z][A-Za-z0-9_]{0,100})=([1-9][0-9]{0,5})$/); if (!m || expectArg[m[1]] != null) throw refuse(`bad --expect ${e}`); expectArg[m[1]] = Number(m[2]); }
      for (const c of o.class) if (!CLASS_RE.test(c)) throw refuse(`invalid class name ${c}`);
      if (!o.class.length) throw refuse("at least one --class is required");
      if (cmd === "plan") {
        const p = expectations([...new Set(o.class)], expectArg, discover(src, reg));
        if (p.problems.length) throw refuse(p.problems.join("; "));
        console.log(JSON.stringify({ evidence: "LOCAL EVIDENCE", expected: p.expected, expected_from: p.expectedFrom })); process.exit(0);
      }
      const r = check(fs.readFileSync(o.trx, "utf8"), [...new Set(o.class)], expectArg, discover(src, reg));
      console.log(JSON.stringify(r, null, 1)); process.exit(r.verdict === "PASS" ? 0 : 1);
    }
  } catch (e) { console.error("local-pg-gate: " + e.message); process.exit(e.refusal ? 2 : 1); }
}
