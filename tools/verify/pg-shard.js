#!/usr/bin/env node
// Registry-driven sharding of the PostgreSQL integration suite (CI optimization step B1; docs/CI-OPTIMIZATION-PROPOSAL.md section 4).
// The EXPECTED = { ... } block of .github/workflows/backend.yml stays the single source. Nothing here is hand-written per class.
//   filter       --shard <i> --of <N>                 prints the VSTest filter of shard i (class-exact; shard 1 also runs SafetyGateTests)
//   classes      --shard <i> --of <N>                 prints the classes of shard i, one per line
//   check-shard  --shard <i> --of <N> --trx <f> --out <summary.json> --run-id <id> --attempt <n> --sha <sha>   exact counts for exactly this shard's classes; writes the summary
//   verify       --dir <d> --of <N> --run-id <id> --attempt <n> --sha <sha>   aggregator: recomputes everything from the raw shard-<i>.trx files (the JSON is only compared, never trusted)
//   discover     --list <f>                           whole-assembly discovery: the class set of `dotnet test --list-tests` must equal the registry plus SafetyGateTests; methods per class may not exceed the registry (theory cases are listed once, so exact counts come from the TRX)
// Common option: --registry <file> (default .github/workflows/backend.yml; refused when GITHUB_ACTIONS=true). Options are strict: only the documented ones, each exactly once; --run-id/--attempt numeric, --sha 40-hex.
// A failing `$(pg-shard.js filter ...)` inside an argument does NOT fail a bash step; the safety net is check-shard (an empty filter runs foreign classes and fails closed) and the ci-guard rule that job pg-shard runs check-shard. B2 should also compute the filter in its own step under set -e and refuse an empty result.
// Every failure exits 1 (fail closed).
"use strict";
const fs = require("fs");
const path = require("path");
const { parseRegistry } = require("./ci-guard.js");

const PREFIX = "Hasm.Database.IntegrationTests.";
const SAFETY = "SafetyGateTests";   // pure logic, no database: not in the registry; always runs in shard 1

function loadRegistry(file) {
  const r = parseRegistry(fs.readFileSync(file, "utf8"));
  if (!r) throw new Error("the expected-count registry could not be found");
  if (r.errors.length) throw new Error(r.errors.join("; "));
  if (SAFETY in r.map) throw new Error(`${SAFETY} must not be in the registry`);
  return r.map;
}

// Measured per-class durations (seconds, tools/verify/pg-shard-weights.json) balance the shards. They only choose WHICH shard runs a class: every class of the registry is still in exactly one shard,
// and every count/partition check is unchanged. A class without a weight gets a conservative default (its test count times the 75th percentile of the measured seconds per test).
const WEIGHTS_FILE = path.join(__dirname, "pg-shard-weights.json");
let WEIGHTS = {};
function loadWeights(file) {
  const w = JSON.parse(fs.readFileSync(file, "utf8")).seconds;
  if (!w || typeof w !== "object" || Array.isArray(w)) throw new Error("the weights file needs a `seconds` object");
  for (const [k, v] of Object.entries(w)) if (!/^[A-Za-z0-9_]+$/.test(k) || typeof v !== "number" || !Number.isFinite(v) || v <= 0) throw new Error(`invalid weight for ${k}`);
  return w;
}
function setWeights(w) { WEIGHTS = w || {}; }
/** Weight of every registry class (measured seconds, else the conservative default). */
function weightsFor(registry, w = WEIGHTS) {
  const per = Object.keys(registry).filter(c => w[c] > 0 && registry[c] > 0).map(c => w[c] / registry[c]).sort((a, b) => a - b);
  const def = per.length ? per[Math.min(per.length - 1, Math.ceil(per.length * 0.75) - 1)] : 1;
  const out = {}; for (const [c, n] of Object.entries(registry)) out[c] = w[c] > 0 ? w[c] : n * def;
  return out;
}
/** Deterministic greedy longest-processing-time assignment (weight as the time proxy; count when no weights are set): classes by (weight desc, name asc), each to the lightest shard (lowest index on ties). Returns an array of N arrays. */
function assign(registry, n) {
  if (!Number.isInteger(n) || n < 1 || n > 32) throw new Error(`invalid shard count ${n}`);
  const shards = Array.from({ length: n }, () => ({ load: 0, classes: [] }));
  const wt = Object.keys(WEIGHTS).length ? weightsFor(registry) : registry;
  for (const [cls, count] of Object.entries(wt).sort((a, b) => b[1] - a[1] || (a[0] < b[0] ? -1 : 1))) {
    const s = shards.reduce((m, x) => (x.load < m.load ? x : m));
    s.load += count; s.classes.push(cls);
  }
  return shards.map(s => s.classes.sort());
}
function shardClasses(registry, i, n) {
  if (!Number.isInteger(i) || i < 1 || i > n) throw new Error(`invalid shard ${i} of ${n}`);
  return assign(registry, n)[i - 1];
}
/** Class-exact filter: the trailing dot ends the class name, so CashAccountTests never selects CashAccountAccessTests. */
function filterFor(registry, i, n) {
  const names = shardClasses(registry, i, n).concat(i === 1 ? [SAFETY] : []);
  if (!names.length) throw new Error(`shard ${i} of ${n} has no class (more shards than classes)`);
  return names.map(c => `FullyQualifiedName~${PREFIX}${c}.`).join("|");
}

const attrs = tag => { const o = {}; for (const m of tag.matchAll(/([A-Za-z:]+)="([^"]*)"/g)) o[m[1]] = m[2]; return o; };
const unescape = s => s.replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, "&");

/** Per-class counts and outcomes of a TRX. Tests outside the prefix are listed under `outside`. */
function analyse(trxText) {
  const byClass = {}; const outside = [];
  for (const m of String(trxText).matchAll(/<UnitTestResult\b[^>]*>/g)) {
    const a = attrs(m[0]); const name = unescape(a.testName || "");
    const cls = (name.match(/^Hasm\.Database\.IntegrationTests\.(\w+)\./) || [])[1];
    if (!cls) { outside.push(name); continue; }
    const c = byClass[cls] || (byClass[cls] = { count: 0, notPassed: 0 });
    c.count++; if (a.outcome !== "Passed") c.notPassed++;
  }
  return { byClass, outside };
}

/** Problems of one shard's TRX: exactly the classes of this shard with exactly the registered counts, all Passed. */
function checkShard(trxText, registry, i, n) {
  const problems = []; const want = shardClasses(registry, i, n); const { byClass, outside } = analyse(trxText);
  const mine = new Set(want.concat(i === 1 ? [SAFETY] : []));
  for (const t of outside.slice(0, 5)) problems.push(`test outside ${PREFIX}: ${t}`);
  for (const [cls, c] of Object.entries(byClass)) {
    if (!mine.has(cls)) problems.push(`${cls} executed in shard ${i} but is not assigned to it`);
    if (c.notPassed) problems.push(`${cls}: ${c.notPassed} test(s) not Passed`);
  }
  for (const cls of want) if ((byClass[cls] ? byClass[cls].count : 0) !== registry[cls]) problems.push(`${cls}: expected ${registry[cls]}, found ${byClass[cls] ? byClass[cls].count : 0}`);
  if (i === 1 && !(byClass[SAFETY] && byClass[SAFETY].count > 0)) problems.push(`${SAFETY}: not executed in shard 1`);
  return problems;
}
function summarise(trxText, i, n, runId, sha, attempt) {
  const { byClass } = analyse(trxText); const classes = {};
  for (const [k, v] of Object.entries(byClass)) classes[k] = v.count;
  return { shard: i, of: n, runId: String(runId), attempt: String(attempt), sha, classes };
}

/** Aggregator: <dir>/shard-<i>.json and <dir>/shard-<i>.trx for every i in 1..n. Everything is recomputed from the TRX; a summary that disagrees is a failure. */
function verifyAll(dir, registry, n, runId, sha, attempt) {
  const problems = [];
  if (!/^\d+$/.test(String(runId)) || !/^[0-9a-f]{40}$/.test(String(sha)) || !/^\d+$/.test(String(attempt))) return ["verify requires a numeric --run-id, a 40-hex --sha and a numeric --attempt"]; const seen = {}; let total = 0;
  for (let i = 1; i <= n; i++) {
    const jf = path.join(dir, `shard-${i}.json`), tf = path.join(dir, `shard-${i}.trx`);
    if (!fs.existsSync(jf) || !fs.existsSync(tf)) { problems.push(`shard ${i}: summary or TRX missing`); continue; }
    let sum; try { sum = JSON.parse(fs.readFileSync(jf, "utf8")); } catch { problems.push(`shard ${i}: unreadable summary`); continue; }
    const trx = fs.readFileSync(tf, "utf8");
    if (sum.shard !== i || sum.of !== n) problems.push(`shard ${i}: summary says shard ${sum.shard} of ${sum.of}`);
    if (String(sum.runId) !== String(runId)) problems.push(`shard ${i}: summary run id ${sum.runId} is not the current run ${runId}`);
    if (String(sum.attempt) !== String(attempt)) problems.push(`shard ${i}: summary attempt ${sum.attempt} is not the current attempt ${attempt}`);
    if (sum.sha !== sha) problems.push(`shard ${i}: summary SHA ${String(sum.sha).slice(0, 7)} is not the current SHA ${String(sha).slice(0, 7)}`);
    checkShard(trx, registry, i, n).forEach(p => problems.push(`shard ${i}: ${p}`));
    const real = summarise(trx, i, n, runId, sha, attempt).classes;
    if (JSON.stringify(Object.entries(real).sort()) !== JSON.stringify(Object.entries(sum.classes || {}).sort())) problems.push(`shard ${i}: the summary disagrees with its TRX`);
    for (const [cls, c] of Object.entries(real)) {
      if (cls === SAFETY) continue;
      if (cls in seen) problems.push(`${cls} executed in shards ${seen[cls]} and ${i}`); else seen[cls] = i;
      total += c;
    }
  }
  for (const cls of Object.keys(registry)) if (!(cls in seen)) problems.push(`${cls}: executed in no shard`);
  const want = Object.values(registry).reduce((a, b) => a + b, 0);
  if (total !== want) problems.push(`total executed ${total}, registry ${want}`);
  return problems;
}

/** Whole-assembly discovery from `dotnet test --list-tests` output (names indented under the header). Every namespace is examined, not only the prefix. Measured on the real assembly: the list shows a theory once (1902 entries against 1968 registered cases), so only the class set and an upper bound per class can be checked here. */
function discover(listText, registry) {
  const problems = []; const found = {}; let any = false;
  for (const line of String(listText).split(/\r?\n/)) {
    if (/^The following Tests are available/i.test(line)) { any = true; continue; }
    if (!any || !/^\s+\S/.test(line)) continue;
    const name = line.trim().replace(/\(.*$/, ""); const dot = name.lastIndexOf(".");
    const cls = dot > 0 ? name.slice(0, dot) : name;
    found[cls] = (found[cls] || 0) + 1;
  }
  if (!any || !Object.keys(found).length) return ["no tests were discovered (the list output is empty or unrecognised)"];
  for (const [fq, c] of Object.entries(found)) {
    if (!fq.startsWith(PREFIX)) { problems.push(`discovered class outside ${PREFIX}: ${fq}`); continue; }
    const cls = fq.slice(PREFIX.length);
    if (cls === SAFETY) continue;
    if (!(cls in registry)) problems.push(`discovered class ${cls} is not in the registry`);
    else if (c > registry[cls]) problems.push(`${cls}: discovered ${c} test methods, more than the registry ${registry[cls]}`);   // the list shows a theory once, so fewer than the registry is normal; the exact count is enforced on the executed TRX
  }
  for (const cls of Object.keys(registry)) if (!((PREFIX + cls) in found)) problems.push(`${cls}: registered but not discovered`);
  if (!((PREFIX + SAFETY) in found)) problems.push(`${SAFETY}: not discovered`);
  return problems;
}

module.exports = { loadWeights, setWeights, weightsFor, WEIGHTS_FILE, assign, shardClasses, filterFor, analyse, checkShard, summarise, verifyAll, discover, loadRegistry, PREFIX, SAFETY };

/** Strict option parsing: only the documented options of the command, each exactly once, no positional arguments. */
const OPTS = { filter: ["--shard", "--of"], classes: ["--shard", "--of"], "check-shard": ["--shard", "--of", "--trx", "--out", "--run-id", "--attempt", "--sha"], verify: ["--of", "--dir", "--run-id", "--attempt", "--sha"], discover: ["--list"] };
function parseArgs(cmd, a, env = process.env) {
  if (!(cmd in OPTS)) throw new Error("usage: pg-shard.js filter|classes|check-shard|verify|discover (see the file header)");
  const allowed = [...OPTS[cmd], "--registry"]; const o = {};
  for (let k = 0; k < a.length; k += 2) {
    const key = a[k]; if (!allowed.includes(key)) throw new Error(`unknown or unexpected argument ${key}`);
    if (key in o) throw new Error(`option ${key} given more than once`);
    if (a[k + 1] === undefined || a[k + 1].startsWith("--")) throw new Error(`option ${key} needs a value`);
    o[key] = a[k + 1];
  }
  if ("--registry" in o && env.GITHUB_ACTIONS === "true") throw new Error("--registry is not allowed in CI (the registry is always the workflow file)");
  for (const k of OPTS[cmd]) if (!(k in o)) throw new Error(`missing ${k}`);
  for (const k of ["--shard", "--of", "--run-id", "--attempt"]) if (k in o && !/^[1-9][0-9]*$/.test(o[k])) throw new Error(`${k} must be a positive integer`);
  if ("--sha" in o && !/^[0-9a-f]{40}$/.test(o["--sha"])) throw new Error("--sha must be 40 lowercase hex characters");
  return o;
}
module.exports.parseArgs = parseArgs;

if (require.main === module) {
  const [cmd, ...a] = process.argv.slice(2);
  const fail = ps => { console.error("::error::PostgreSQL shard verification FAILED:\n - " + ps.join("\n - ")); process.exit(1); };
  try {
    const o = parseArgs(cmd, a); const registry = loadRegistry(o["--registry"] || ".github/workflows/backend.yml"); setWeights(loadWeights(WEIGHTS_FILE));
    const i = Number(o["--shard"]), n = Number(o["--of"]);
    if (cmd === "filter") process.stdout.write(filterFor(registry, i, n));
    else if (cmd === "classes") console.log(shardClasses(registry, i, n).join("\n"));
    else if (cmd === "check-shard") {
      const trx = fs.readFileSync(o["--trx"], "utf8"); const ps = checkShard(trx, registry, i, n);
      if (ps.length) fail(ps);
      fs.mkdirSync(path.dirname(path.resolve(o["--out"])), { recursive: true });   // the summary directory need not exist (it did not on the first hosted run)
      fs.writeFileSync(o["--out"], JSON.stringify(summarise(trx, i, n, o["--run-id"], o["--sha"], o["--attempt"]), null, 1));
      console.log(`shard ${i}/${n}: ${shardClasses(registry, i, n).length} classes executed with the registered counts, all Passed`);
    } else if (cmd === "verify") {
      const ps = verifyAll(o["--dir"], registry, n, o["--run-id"], o["--sha"], o["--attempt"]); if (ps.length) fail(ps);
      console.log(`all ${n} shards present once; every registered class executed exactly once with the registered count`);
    } else {
      const ps = discover(fs.readFileSync(o["--list"], "utf8"), registry); if (ps.length) fail(ps);
      console.log("discovered tests equal the registry plus " + SAFETY);
    }
  } catch (e) { fail([e.message]); }
}
