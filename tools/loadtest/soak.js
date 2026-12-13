#!/usr/bin/env node
"use strict";
// HASM load-test harness, stage 2 (LW-47): time-boxed soak with bounded concurrency. READ-ONLY; measurement only (no threshold, no verdict: OD-PERF).
//   node tools/loadtest/soak.js --api URL --company ID [--duration-seconds 3600] [--vus 4] [--ramp-up-seconds S] [--warmup-seconds S]
//        [--think-ms 500] [--think-dist fixed|uniform|exponential] [--only a,b] [--seed S] [--year 2026] [--progress-seconds 60] [--bucket-seconds 60]
//        [--environment FILE] [--out-dir DIR]
// Credentials only from the environment: HASM_LT_LOGIN, HASM_LT_PASSWORD (every virtual user signs in separately: independent sessions).
// Safety: the stage 1 target guard (HASM_LOADTEST_DISPOSABLE acknowledgement, never port 5432, https for a non-loopback host) and the stage 1 company check
// (a company holding data that is not load-test data is refused) run BEFORE the first measured request. SIGINT/SIGTERM stop gracefully and still write the report.
const fs = require("fs");
const path = require("path");
const cp = require("child_process");
const { Client } = require("./lib/client");
const { assertDisposableTarget } = require("./lib/guard");
const { assertLoadTestOnly } = require("./lib/company");
const { SCENARIOS, SCENARIO_IDS, collectIds } = require("./lib/perf");
const { path: route } = require("./lib/endpoints");
const soak = require("./lib/soak");
const { aggregate } = require("./lib/soakstats");
const { buildReport, toMarkdown, hostFacts } = require("./lib/soakreport");

function parseArgs(argv) {
  const out = {};
  for (let i = 0; i < argv.length; i++) if (argv[i].startsWith("--")) { const k = argv[i].slice(2); out[k] = argv[i + 1] && !argv[i + 1].startsWith("--") ? argv[++i] : "true"; }
  return out;
}
const log = (m) => process.stderr.write(m + "\n");

/** Everything after the guards: signs in one client per VU, builds the context, runs the soak, writes the report files. Injectable for tests. */
async function executeSoak({ a, login, password, seed, year, measured, clientFactory, signal, clock, writeFiles = true, now = () => new Date(), commit = "unknown", onLog = log }) {
  const opts = soak.parseSoakArgs(a, SCENARIO_IDS);
  const bucketMs = (a["bucket-seconds"] === undefined ? 60 : Number(a["bucket-seconds"])) * 1000;
  if (!(bucketMs >= 1000 && Number.isInteger(bucketMs / 1000))) { const e = new Error("--bucket-seconds must be a positive integer"); e.code = "bad_argument"; throw e; }
  const first = await clientFactory(-1);   // setup session (also reused as the context reader)
  const accounts = (await first.call("accounts")).json.accounts.filter((x) => x.postable && x.isActive && ["base", "any"].includes(x.currencyPolicy));
  const ctx = { year, accountIds: accounts.map((x) => x.id), sizes: measured,
    journalIds: await collectIds(first, "journalList", "entries", 200), stockDocIds: await collectIds(first, "stockDocList", "documents", 200),
    itemIds: await collectIds(first, "items", "items", 200), partyIds: await collectIds(first, "parties", "parties", 200) };
  if (!ctx.accountIds.length) throw Object.assign(new Error("the company has no active postable base-currency account"), { code: "no_accounts" });
  const skipped = SCENARIOS.filter((s) => (!opts.only || opts.only.includes(s.id)) && s.needs && !(ctx[s.needs] && ctx[s.needs].length)).map((s) => ({ id: s.id, reason: `no ${s.needs} available in the company` }));
  const startedAtUtc = now().toISOString();
  const run = await soak.runSoak({ clientFactory, ctx, scenarios: SCENARIOS, route, opts, seed, signal, clock,
    onProgress: ({ elapsedMs, samples, snapshot }) => {
      const agg = aggregate(snapshot, { warmupMs: opts.warmupMs, bucketMs: 60000 });
      onLog(`progress: ${Math.round(elapsedMs / 1000)}s, ${samples} requests, ok=${agg.overall.ok} refused=${agg.overall.refused} errors=${agg.overall.errors} p95(corrected)=${agg.overall.corrected.p95 === null ? "-" : agg.overall.corrected.p95 + "ms"}`);
    } });
  const agg = aggregate(run.samples, { warmupMs: opts.warmupMs, bucketMs, durationMs: Math.min(run.elapsedMs, opts.durationMs) });
  const report = buildReport({ commit, seed, run, aggregate: agg, environment: hostFacts(), dataProfile: measured, startedAtUtc, finishedAtUtc: now().toISOString(), skipped, bucketMs, warmupMs: opts.warmupMs });
  const md = toMarkdown(report);
  let files = null;
  if (writeFiles) {
    const dir = a["out-dir"] || "loadtest-results"; const stamp = startedAtUtc.replace(/[:.]/g, "-");
    fs.mkdirSync(dir, { recursive: true });
    files = { json: path.join(dir, `soak-${stamp}.json`), md: path.join(dir, `soak-${stamp}.md`) };
    fs.writeFileSync(files.json, JSON.stringify(report, null, 2) + "\n"); fs.writeFileSync(files.md, md);
  }
  return { report, markdown: md, files, run };
}

async function main() {
  const a = parseArgs(process.argv.slice(2)); const seed = a.seed ?? "hasm-loadtest-1"; const year = a.year === undefined ? 2026 : Number(a.year);
  if (!a.api || !a.company) { log("--api and --company are required"); process.exit(2); }
  const envFile = a.environment ? JSON.parse(fs.readFileSync(a.environment, "utf8")) : null;
  assertDisposableTarget({ apiUrl: a.api, databasePort: a["database-port"], environmentFile: envFile });
  { let u; try { u = new URL(a.api); } catch { /* reported by the guard */ } if (u && u.port === "5432") { const e = new Error("refused: port 5432 is never a target"); e.code = "target_not_disposable"; throw e; } }
  const login = process.env.HASM_LT_LOGIN, password = process.env.HASM_LT_PASSWORD;
  if (!login || !password) { log("set HASM_LT_LOGIN and HASM_LT_PASSWORD"); process.exit(2); }
  soak.parseSoakArgs(a, SCENARIO_IDS);   // refuse bad options before any request
  const clientFactory = async () => { const c = new Client({ baseUrl: a.api }); await c.login(login, password); await c.selectCompany(a.company); return c; };
  const measured = await assertLoadTestOnly(await clientFactory());
  const controller = new AbortController(); const unhook = soak.installStopSignals(controller);
  let commit = "unknown"; try { commit = cp.execFileSync("git", ["rev-parse", "HEAD"], { cwd: __dirname, encoding: "utf8" }).trim(); } catch { /* not a git checkout */ }
  try {
    const r = await executeSoak({ a, login, password, seed, year, measured, clientFactory, signal: controller.signal, commit });
    process.stdout.write(r.markdown + "\n");
    if (r.files) process.stdout.write(`report: ${r.files.json}\nsummary: ${r.files.md}\n`);
  } finally { unhook(); }
}
if (require.main === module) main().catch((e) => { log(e.message || String(e)); process.exit(e.code === "target_not_disposable" ? 3 : e.code === "bad_argument" ? 2 : 1); });
module.exports = { executeSoak, parseArgs };
