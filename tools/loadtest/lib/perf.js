"use strict";
// PKG-PERF-00 measurement harness (backlog D-1). READ-ONLY timed scenarios on an already seeded load-test company: ledger reports, paged
// transaction lists and single-record lookups. It writes nothing to the company; seeding is the separate `seed` command. It is measurement
// only: it asserts NO timing threshold and has no verdict (any threshold is an owner decision, OD-PERF). Timings are indicative and specific to
// the machine they were taken on.
const os = require("os");
const { rng } = require("./prng");
const { summarize } = require("./stats");
const { assertDisposableTarget } = require("./guard");
const { path: route } = require("./endpoints");

const LOOPBACK = new Set(["localhost", "127.0.0.1", "::1", "[::1]"]);
const ALLOWED_DB_PORT = "5433";   // the isolated test cluster; the only database port this harness accepts
const MAX_ITERATIONS = 10000;

// smoke: small enough for CI-unit time against a tiny seed. large: the documented larger run (seed with the `large` counts first).
const MODES = {
  smoke: { warmup: 3, iterations: 15, seedCounts: { items: 200, parties: 100, journals: 60, stockDocs: 20 } },
  large: { warmup: 10, iterations: 100, seedCounts: { items: 20000, parties: 10000, journals: 20000, stockDocs: 5000 } },
};

function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

/** Stricter than the stage 1 guard: loopback API only, and the operator must state the database port, which must be 5433. */
function assertPerfTarget({ apiUrl, databasePort, env = process.env, environmentFile }) {
  assertDisposableTarget({ apiUrl, env, databasePort, environmentFile });   // acknowledgement, 5432, https rules
  const problems = [];
  let url; try { url = new URL(apiUrl); } catch { /* reported by the base guard */ }
  if (url && !LOOPBACK.has(url.hostname)) problems.push("the perf harness only measures a local (loopback) API");
  if (url && url.port === "5432") problems.push("port 5432 is never a target");
  if (databasePort === undefined || databasePort === "") problems.push(`--database-port ${ALLOWED_DB_PORT} is required (the isolated test cluster)`);
  for (const p of [databasePort, env.PGPORT, env.HASM_LOADTEST_DB_PORT]) if (p !== undefined && p !== "" && String(p) !== ALLOWED_DB_PORT) problems.push(`database port ${p} is not the isolated cluster port ${ALLOWED_DB_PORT}`);
  if (problems.length) throw fail("target_not_disposable", "refused: " + [...new Set(problems)].join("; "));
}

function posInt(name, v, max) {
  const n = Number(v);
  if (!Number.isInteger(n) || n < 1 || (max && n > max)) throw fail("bad_argument", `--${name} must be an integer from 1 to ${max || "infinity"}`);
  return n;
}
/** Validates the command line (no I/O). Returns { mode, warmup, iterations, only }. */
function parsePerfArgs(a, scenarioIds = SCENARIO_IDS) {
  const mode = a.mode === undefined ? "smoke" : a.mode;
  if (!Object.prototype.hasOwnProperty.call(MODES, mode)) throw fail("bad_argument", `--mode must be one of ${Object.keys(MODES).join(", ")}`);
  const m = MODES[mode];
  const warmup = a.warmup === undefined ? m.warmup : (a.warmup === "0" ? 0 : posInt("warmup", a.warmup, 1000));
  const iterations = a.iterations === undefined ? m.iterations : posInt("iterations", a.iterations, MAX_ITERATIONS);
  let only = null;
  if (a.only !== undefined) {
    only = String(a.only).split(",").filter(Boolean);
    const unknown = only.filter((x) => !scenarioIds.includes(x));
    if (!only.length || unknown.length) throw fail("bad_argument", `--only names unknown scenario(s): ${unknown.join(", ") || "(none given)"}; known: ${scenarioIds.join(", ")}`);
  }
  return { mode, warmup, iterations, only };
}

const dateRange = (c) => ({ from: `${c.year}-01-01`, to: `${c.year}-12-31` });
// Each scenario: pick(ctx, k) -> { name, params?, query? } describing ONE read; rows(json) counts the records returned (for the record only).
const SCENARIOS = [
  { id: "ledger_trial_balance", group: "ledger", title: "Trial balance, whole year", pick: (c) => ({ name: "trialBalance", query: dateRange(c) }), rows: (j) => (j && (j.rows || j.lines || j.accounts) || []).length },
  { id: "ledger_general_ledger_100", group: "ledger", title: "General ledger of one account (rotating), 100 rows", pick: (c, k) => ({ name: "generalLedger", query: { accountId: c.accountIds[k % c.accountIds.length], ...dateRange(c), limit: 100 } }), rows: (j) => (j && (j.rows || j.lines || j.entries) || []).length },
  { id: "list_journal_paged", group: "list", title: "Journal list, page of 50 (rotating offsets)", pick: (c, k) => ({ name: "journalList", query: { limit: 50, offset: pageOffset(c.sizes.journals, 50, k) } }), rows: (j) => (j && j.entries || []).length },
  { id: "list_stock_docs_paged", group: "list", title: "Stock document list, page of 50 (rotating offsets)", pick: (c, k) => ({ name: "stockDocList", query: { limit: 50, offset: pageOffset(c.sizes.stockDocs, 50, k) } }), rows: (j) => (j && j.documents || []).length },
  { id: "list_items_paged", group: "list", title: "Item list, page of 50 (rotating offsets)", pick: (c, k) => ({ name: "items", query: { limit: 50, offset: pageOffset(c.sizes.items, 50, k) } }), rows: (j) => (j && j.items || []).length },
  { id: "list_parties_paged", group: "list", title: "Party list, page of 50 (rotating offsets)", pick: (c, k) => ({ name: "parties", query: { limit: 50, offset: pageOffset(c.sizes.parties, 50, k) } }), rows: (j) => (j && j.parties || []).length },
  { id: "stock_balances_paged", group: "stock", title: "Stock balances (quantity and value per item and warehouse), first page of 50, rows with stock only", pick: (c, k) => ({ name: "stockBalances", query: { limit: 50, offset: 0 } }), rows: (j) => (j && j.balances || []).length },
  { id: "lookup_journal_by_id", group: "lookup", title: "Single journal entry by id", needs: "journalIds", pick: (c, k) => ({ name: "journalGet", params: { id: c.journalIds[k % c.journalIds.length] } }), rows: (j) => (j && j.entry ? 1 : 0) },
  { id: "lookup_stock_doc_by_id", group: "lookup", title: "Single stock document by id", needs: "stockDocIds", pick: (c, k) => ({ name: "stockDocGet", params: { id: c.stockDocIds[k % c.stockDocIds.length] } }), rows: (j) => (j ? 1 : 0) },
  { id: "lookup_item_by_id", group: "lookup", title: "Single item by id (compare with lookup_item_via_full_collection, F-180)", needs: "itemIds", pick: (c, k) => ({ name: "itemGet", params: { id: c.itemIds[k % c.itemIds.length] } }), rows: (j) => (j ? 1 : 0) },
  { id: "lookup_party_by_id", group: "lookup", title: "Single party by id", needs: "partyIds", pick: (c, k) => ({ name: "partyGet", params: { id: c.partyIds[k % c.partyIds.length] } }), rows: (j) => (j ? 1 : 0) },
  // F-180 pattern: the UI looks one record up by loading the unpaged collection (no limit). Measured as the cost a by-id read would remove.
  { id: "lookup_item_via_full_collection", group: "lookup", title: "One item looked up by reading the item collection with no limit (F-180 pattern; server default page)", pick: () => ({ name: "items" }), rows: (j) => (j && j.items || []).length },
  // stage 2 (LW-47): read-only endpoints delivered after stage 1. Request shapes verified in src/backend/Hasm.Api/Company/{ChequeRead,ReceivablesRead,StockBalance}Endpoints.cs
  // (unknown query parameters are refused with 400 there, so only the allowed names are sent). Permissions: company.cheques.view, company.receivables.view,
  // company.stockbalance.view (see docs/PERF-LOAD-STAGE2.md). In production the receivable/payable document-type sets are still empty, so those two reads answer empty pages.
  { id: "cheque_register_paged", stage2: true, group: "cheques", title: "Cheque register, first page of 50 (company.cheques.view)", pick: () => ({ name: "chequeList", query: { limit: 50, offset: 0 } }), rows: (j) => (j && j.items || []).length },
  { id: "cheque_due_soon", stage2: true, group: "cheques", title: "Cheques due within 30 days of mid-year, page of 50 (company.cheques.view)", pick: (c) => ({ name: "chequeDueSoon", query: { asOf: `${c.year}-06-30`, days: 30, limit: 50, offset: 0 } }), rows: (j) => (j && j.items || []).length },
  { id: "receivables_open_items", stage2: true, group: "receivables", title: "Open receivable items, first page of 50 (company.receivables.view)", pick: () => ({ name: "receivablesOpenItems", query: { kind: "receivable", limit: 50, offset: 0 } }), rows: (j) => (j && j.items || []).length },
  { id: "receivables_ageing", stage2: true, group: "receivables", title: "Receivables ageing at year end, default buckets (company.receivables.view)", pick: (c) => ({ name: "receivablesAgeing", query: { kind: "receivable", asOf: `${c.year}-12-31` } }), rows: (j) => (j && j.rows || []).length },
  { id: "stock_movement_report", stage2: true, group: "stock", title: "Stock movement report for the year, first page of 50 (company.stockbalance.view)", pick: (c) => ({ name: "stockMovement", query: { ...dateRange(c), limit: 50, offset: 0 } }), rows: (j) => (j && j.rows || []).length },
];
const SCENARIO_IDS = SCENARIOS.map((s) => s.id);
const STAGE1_SCENARIO_IDS = SCENARIOS.filter((s) => !s.stage2).map((s) => s.id);

/** Deterministic rotating page offset inside [0, total). */
function pageOffset(total, size, k) {
  if (!(total > size)) return 0;
  const pages = Math.ceil(total / size);
  return ((k - 1) % pages) * size;
}

/** Fetches up to `n` record ids from a paged list so by-id lookups have real targets. */
async function collectIds(client, name, key, n) {
  const r = await client.call(name, undefined, { query: { limit: n } });
  return ((r.json && r.json[key]) || []).map((x) => x.id).filter(Boolean).slice(0, n);
}

/** Runs the selected scenarios one after another (single session, no concurrency): warm-up iterations are discarded, then `iterations` are timed. */
async function runPerf({ client, ctx, warmup, iterations, only = null, log = () => {}, scenarios = SCENARIOS }) {
  const results = [];
  for (const s of scenarios) {
    // Stage 2 scenarios are opt-in for the stage 1 perf command (review L-7): without --only the stage 1 set is unchanged, so stage 1 runs before and
    // after LW-47 stay comparable; name them in --only to include them.
    if (only ? !only.includes(s.id) : s.stage2) continue;
    if (s.needs && !(ctx[s.needs] && ctx[s.needs].length)) { results.push({ id: s.id, group: s.group, title: s.title, skipped: `no ${s.needs} available in the seeded company` }); continue; }
    const times = []; let errors = 0; let lastRows = null;
    for (let k = 1; k <= warmup + iterations; k++) {
      const q = s.pick(ctx, k);
      let r = null;
      try { r = await client.request("GET", route(q.name, q.params), { query: q.query }); } catch { /* network failure or timeout: an error sample */ }
      if (k <= warmup) continue;
      if (r && r.status >= 200 && r.status < 300) { times.push(r.ms); lastRows = s.rows(r.json); } else errors++;
    }
    const sum = summarize(times);
    results.push({ id: s.id, group: s.group, title: s.title, warmup, iterations, errors, samples: sum.samples, p50: sum.p50, p95: sum.p95, max: sum.max, min: sum.min, rowsInLastResponse: lastRows });
    log(`${s.id}: n=${sum.samples} err=${errors} p50=${sum.p50 === null ? "-" : sum.p50.toFixed(1)}ms`);
  }
  return results;
}

function hostFacts() { return { platform: os.platform(), arch: os.arch(), cpus: os.cpus().length, cpuModel: (os.cpus()[0] || {}).model || null, totalMemGb: Math.round(os.totalmem() / 2 ** 30), node: process.version }; }

module.exports = { MODES, SCENARIOS, SCENARIO_IDS, STAGE1_SCENARIO_IDS, assertPerfTarget, parsePerfArgs, runPerf, collectIds, pageOffset, hostFacts, ALLOWED_DB_PORT };
