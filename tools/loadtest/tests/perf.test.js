"use strict";
// Unit tests of the PKG-PERF-00 measurement logic. No database and no real API. Loaded by smoke.test.js so the existing CI step runs them.
const test = require("node:test");
const assert = require("node:assert");
const path = require("path");
const { execFile } = require("child_process");
const { percentile, summarize } = require("../lib/stats");
const { ACK_VALUE } = require("../lib/guard");
const perf = require("../lib/perf");

const ack = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE };

test("perf percentile maths: nearest rank, p50/p95/max, empty sample is null", () => {
  const v = Array.from({ length: 100 }, (_, i) => i + 1).reverse();
  assert.strictEqual(percentile(v, 50), 50);
  assert.strictEqual(percentile(v, 95), 95);
  assert.strictEqual(summarize(v).max, 100);
  assert.strictEqual(percentile([7], 95), 7);
  assert.strictEqual(summarize([]).p50, null);
  assert.strictEqual(summarize([]).max, null);
});

test("perf target refusal: needs the acknowledgement, loopback only, never 5432, database port must be exactly 5433", () => {
  const ok = { apiUrl: "http://127.0.0.1:5000", databasePort: "5433", env: ack };
  perf.assertPerfTarget(ok);
  perf.assertPerfTarget({ ...ok, apiUrl: "http://localhost:5000" });
  assert.throws(() => perf.assertPerfTarget({ ...ok, env: {} }), /disposable/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, databasePort: "5432" }), /5432/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, databasePort: undefined }), /5433 is required/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, databasePort: "5434" }), /not the isolated cluster/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, env: { ...ack, PGPORT: "5432" } }), /5432/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, env: { ...ack, HASM_LOADTEST_DB_PORT: "5440" } }), /not the isolated cluster/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, apiUrl: "https://hasm.example.com", environmentFile: {} }), /loopback/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, apiUrl: "http://10.0.0.5:5000" }), /loopback|https/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, apiUrl: "http://127.0.0.1:5432" }), /5432/);
  assert.throws(() => perf.assertPerfTarget({ ...ok, apiUrl: "not a url" }), /valid URL/);
});

test("perf argument validation", () => {
  assert.deepStrictEqual(perf.parsePerfArgs({}), { mode: "smoke", warmup: 3, iterations: 15, only: null });
  assert.strictEqual(perf.parsePerfArgs({ mode: "large" }).iterations, 100);
  assert.strictEqual(perf.parsePerfArgs({ warmup: "0" }).warmup, 0);
  assert.deepStrictEqual(perf.parsePerfArgs({ only: "ledger_trial_balance,list_items_paged" }).only, ["ledger_trial_balance", "list_items_paged"]);
  for (const bad of [{ mode: "huge" }, { mode: "__proto__" }, { iterations: "0" }, { iterations: "-3" }, { iterations: "2.5" }, { iterations: "abc" }, { iterations: "10001" }, { warmup: "x" }, { only: "nope" }, { only: "" }])
    assert.throws(() => perf.parsePerfArgs(bad), (e) => e.code === "bad_argument", JSON.stringify(bad));
});

test("perf page offsets are deterministic and stay inside the collection", () => {
  assert.strictEqual(perf.pageOffset(0, 50, 5), 0);
  assert.strictEqual(perf.pageOffset(40, 50, 3), 0);
  const seen = new Set(); for (let k = 1; k <= 20; k++) { const o = perf.pageOffset(120, 50, k); assert.ok(o >= 0 && o < 120 && o % 50 === 0); seen.add(o); }
  assert.deepStrictEqual([...seen].sort((a, b) => a - b), [0, 50, 100]);
});

test("perf runPerf discards warm-up, counts errors apart from timings, skips scenarios without targets, and only reads", async () => {
  const calls = []; let n = 0;
  const client = { request: async (method, url) => { calls.push(method); n++; return n % 5 === 0 ? { status: 500, ms: 999, json: null } : { status: 200, ms: n, json: { items: [1, 2, 3] } }; } };
  const ctx = { year: 2026, accountIds: ["a"], sizes: { items: 120, parties: 0, journals: 0, stockDocs: 0 }, journalIds: [], stockDocIds: [] };
  const r = await perf.runPerf({ client, ctx, warmup: 2, iterations: 10, only: ["list_items_paged", "lookup_journal_by_id"] });
  assert.strictEqual(r.length, 2);
  const items = r[0];
  assert.strictEqual(items.samples + items.errors, 10);
  assert.strictEqual(items.errors, 2);                                  // calls 5 and 10 of 12 (call 5 falls in the timed part, so does 10)
  assert.ok(items.p50 !== null && items.max <= 12 && items.rowsInLastResponse === 3);
  assert.ok(r[1].skipped && !("p50" in r[1]));
  assert.strictEqual(calls.length, 12);
  assert.ok(calls.every((m) => m === "GET"));
});

test("perf command line refuses without the acknowledgement, with 5432, and with a missing database port, before any request", async () => {
  const cli = path.join(__dirname, "..", "loadtest.js");
  const run = (args, env) => new Promise((resolve) => execFile("node", [cli, ...args], { env }, (err, stdout, stderr) => resolve({ status: err ? err.code : 0, stderr })));
  const base = { ...process.env, HASM_LT_LOGIN: "m", HASM_LT_PASSWORD: "p" }; delete base.HASM_LOADTEST_DISPOSABLE; delete base.PGPORT; delete base.HASM_LOADTEST_DB_PORT;
  const a = ["perf", "--api", "http://127.0.0.1:1", "--company", "c"];
  assert.strictEqual((await run([...a, "--database-port", "5433"], base)).status, 3);
  assert.strictEqual((await run([...a, "--database-port", "5432"], { ...base, HASM_LOADTEST_DISPOSABLE: ACK_VALUE })).status, 3);
  const noPort = await run(a, { ...base, HASM_LOADTEST_DISPOSABLE: ACK_VALUE });
  assert.ok(noPort.status === 3 && /5433 is required/.test(noPort.stderr), noPort.stderr);
});

test("perf by-id lookup scenarios for items and parties exist, rotate over real ids, and are skipped without targets", async () => {
  assert.ok(perf.SCENARIO_IDS.includes("lookup_item_by_id") && perf.SCENARIO_IDS.includes("lookup_party_by_id"));
  const urls = [];
  const client = { request: async (method, url) => { urls.push(url); return { status: 200, ms: 1, json: {} }; } };
  const ctx = { year: 2026, accountIds: ["a"], sizes: {}, itemIds: ["i1", "i2"], partyIds: [] };
  const r = await perf.runPerf({ client, ctx, warmup: 0, iterations: 4, only: ["lookup_item_by_id", "lookup_party_by_id"] });
  assert.strictEqual(r[0].samples, 4);
  assert.ok(r[1].skipped);
  assert.ok(urls.every((u) => /\/inventory\/items\/i[12]$/.test(u)), urls.join());
  assert.strictEqual(new Set(urls).size, 2);
});

test("perf stock_balances_paged reads the stock-balances route only (first page of 50)", async () => {
  assert.ok(perf.SCENARIO_IDS.includes("stock_balances_paged"));
  const urls = [];
  const client = { request: async (method, url, opts) => { urls.push(`${method} ${url} ${JSON.stringify(opts.query)}`); return { status: 200, ms: 1, json: { balances: [1, 2] } }; } };
  const r = await perf.runPerf({ client, ctx: { year: 2026, accountIds: ["a"], sizes: {} }, warmup: 0, iterations: 2, only: ["stock_balances_paged"] });
  assert.strictEqual(r[0].samples, 2);
  assert.strictEqual(r[0].rowsInLastResponse, 2);
  assert.ok(urls.every((u) => u.startsWith("GET /api/v1/company/stock-balances ") && u.endsWith('{"limit":50,"offset":0}')), urls.join());
});

test("the company check accepts the automatic 'Stock receipt/issue <number>' entry of a stock posting but still refuses any other foreign journal entry", async () => {
  const { inspectCompany } = require("../lib/company");
  const entries = [{ id: "1", description: "LT entry 000001" }, { id: "2", description: "Stock receipt SD-000001" }, { id: "3", description: "Stock issue SD-000002" }];
  const client = { call: async (name, params, opts) => {
    const o = (opts && opts.query && opts.query.offset) || 0;
    if (name === "journalList") return { json: { entries: o === 0 ? entries : [] } };
    if (name === "items") return { json: { items: [], total: 0 } };
    if (name === "parties") return { json: { parties: [], total: 0 } };
    return { json: { documents: [], total: 0 } };
  } };
  assert.strictEqual((await inspectCompany(client)).foreignCount, 0);
  entries.push({ id: "4", description: "Stock receipt SD-1 and a manual note" }, { id: "5", description: "Rent" });
  assert.strictEqual((await inspectCompany(client)).foreignCount, 2);
});
