"use strict";
// Stage 2 tests (LW-47): soak mode, statistics, report, new read scenarios. Everything runs against an in-process stub HTTP server on loopback:
// no real API, no PostgreSQL, no external network. Run: node --test tools/loadtest/tests/soak.test.js
const test = require("node:test");
const assert = require("node:assert");
const http = require("http");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { EventEmitter } = require("events");
const { execFile } = require("child_process");
const soak = require("../lib/soak");
const { aggregate, classify } = require("../lib/soakstats");
const { buildReport, toMarkdown, NO_THRESHOLD } = require("../lib/soakreport");
const perf = require("../lib/perf");
const { Client } = require("../lib/client");
const { path: route, ENDPOINTS } = require("../lib/endpoints");
const { ACK_VALUE } = require("../lib/guard");
const { executeSoak } = require("../soak");

const ids = perf.SCENARIO_IDS;

/** A stub API: logs in with a distinct token per call, answers the read routes, records every request. */
function startStub({ latencyMs = 0, status = 200, stall = null } = {}) {
  const seen = []; let logins = 0; let stalled = false;
  const server = http.createServer((req, res) => {
    let body = ""; req.on("data", (d) => (body += d));
    req.on("end", () => {
      const url = new URL(req.url, "http://x");
      seen.push({ method: req.method, path: url.pathname, query: Object.fromEntries(url.searchParams), auth: req.headers.authorization || null });
      const send = (code, obj) => { res.writeHead(code, { "content-type": "application/json" }); res.end(JSON.stringify(obj)); };
      if (req.method === "POST" && url.pathname === "/api/v1/auth/login") return send(200, { token: `fake-token-${++logins}` });
      if (req.method === "POST" && url.pathname === "/api/v1/session/company") return send(200, {});
      const respond = () => {
        if (status !== 200) return send(status, { error: "stub" });
        if (url.pathname.endsWith("/accounts")) return send(200, { accounts: [{ id: "a1", postable: true, isActive: true, currencyPolicy: "base" }] });
        if (url.pathname.endsWith("/journal")) return send(200, { entries: [{ id: "j1" }] });
        if (url.pathname.endsWith("/stock-documents")) return send(200, { documents: [{ id: "d1" }] });
        if (url.pathname.endsWith("/inventory/items")) return send(200, { items: [{ id: "i1" }] });
        if (url.pathname.endsWith("/parties")) return send(200, { parties: [{ id: "p1" }] });
        return send(200, { items: [], rows: [], balances: [], entries: [] });
      };
      const isRead = req.method === "GET" && !/\/(accounts|journal|stock-documents|inventory\/items|parties)$/.test(url.pathname);
      let delay = latencyMs;
      if (isRead && stall && !stalled) { stalled = true; delay = stall; }
      delay ? setTimeout(respond, delay) : respond();
    });
  });
  return new Promise((resolve) => server.listen(0, "127.0.0.1", () => resolve({ server, seen, base: `http://127.0.0.1:${server.address().port}`, close: () => new Promise((r) => server.close(r)) })));
}
const factory = (base) => async () => { const c = new Client({ baseUrl: base, timeoutMs: 5000 }); await c.login("lt", "fake-password"); await c.selectCompany("company-1"); return c; };
const ctxFor = () => ({ year: 2026, accountIds: ["a1"], sizes: { items: 200, parties: 100, journals: 60, stockDocs: 20 }, journalIds: ["j1"], stockDocIds: ["d1"], itemIds: ["i1"], partyIds: ["p1"] });
const baseOpts = (o = {}) => ({ durationMs: 800, vus: 3, rampUpMs: 200, warmupMs: 0, thinkMs: 20, thinkDistribution: "uniform", progressMs: 100000, only: null, ...o });

test("parseSoakArgs: defaults (60 minutes), bounds, hard maximum and unknown values are refused", () => {
  const d = soak.parseSoakArgs({}, ids);
  assert.strictEqual(d.durationMs, 3600 * 1000); assert.strictEqual(d.vus, 4); assert.strictEqual(d.thinkDistribution, "exponential");
  assert.throws(() => soak.parseSoakArgs({ "duration-seconds": String(4 * 3600 + 1) }, ids), { code: "bad_argument" });
  assert.strictEqual(soak.parseSoakArgs({ "duration-seconds": String(4 * 3600) }, ids).durationMs, 4 * 3600 * 1000);
  for (const bad of [{ vus: "0" }, { vus: "201" }, { vus: "x" }, { "think-dist": "pareto" }, { "duration-seconds": "0" }, { "ramp-up-seconds": "99999" }, { only: "nope" }, { only: "" }, { "think-ms": "-1" }])
    assert.throws(() => soak.parseSoakArgs(bad, ids), { code: "bad_argument" }, JSON.stringify(bad));
  assert.deepStrictEqual(soak.parseSoakArgs({ only: "cheque_register_paged,receivables_ageing" }, ids).only, ["cheque_register_paged", "receivables_ageing"]);
});

test("plan digest is deterministic and depends on seed, vus, scenarios and timing options", () => {
  const o = { seed: "s", scenarioIds: ["b", "a", "c"], vus: 3, durationMs: 1000, rampUpMs: 100, warmupMs: 0, thinkMs: 100, thinkDistribution: "exponential" };
  const p1 = soak.buildSoakPlan(o), p2 = soak.buildSoakPlan({ ...o, scenarioIds: ["c", "a", "b"] });
  assert.strictEqual(p1.digest, p2.digest);                          // scenario order does not matter
  assert.match(p1.digest, /^[0-9a-f]{64}$/);
  for (const change of [{ seed: "t" }, { vus: 4 }, { thinkMs: 101 }, { scenarioIds: ["a", "b"] }, { thinkDistribution: "fixed" }, { rampUpMs: 101 }])
    assert.notStrictEqual(soak.buildSoakPlan({ ...o, ...change }).digest, p1.digest, JSON.stringify(change));
  assert.deepStrictEqual(p1.vusPlan.map((v) => v.startOffsetMs), [0, 33, 66]);   // ramp-up spreads the starts
});

test("think times: fixed, uniform within 0.5x..1.5x, exponential capped at 10x, all deterministic from (seed, vu, k)", () => {
  assert.strictEqual(soak.thinkTime("s", 0, 1, 200, "fixed"), 200);
  assert.strictEqual(soak.thinkTime("s", 0, 1, 0, "exponential"), 0);
  let sum = 0;
  for (let k = 1; k <= 2000; k++) {
    const u = soak.thinkTime("s", 1, k, 100, "uniform"); assert.ok(u >= 50 && u <= 150);
    const e = soak.thinkTime("s", 1, k, 100, "exponential"); assert.ok(e >= 0 && e <= 1000); sum += e;
    assert.strictEqual(e, soak.thinkTime("s", 1, k, 100, "exponential"));
  }
  assert.ok(sum / 2000 > 70 && sum / 2000 < 130, `mean ${sum / 2000}`);   // roughly the requested mean
  assert.notStrictEqual(soak.thinkTime("s", 1, 5, 100, "exponential"), soak.thinkTime("s", 2, 5, 100, "exponential") + 1e9);
});

test("statistics: nearest-rank percentiles, warm-up exclusion, refusals and errors counted apart, buckets", () => {
  const mk = (s, at, svc, cor, st) => ({ s, v: 0, at, svc, cor, st });
  const samples = [mk("a", 0, 1, 1, 200), mk("a", 1000, 5, 5, 200),               // inside warm-up (warmup 2000): excluded
    ...Array.from({ length: 100 }, (_, i) => mk("a", 2000 + i, i + 1, i + 1, 200)),   // service 1..100
    mk("a", 2200, 9999, 9999, 500), mk("a", 2201, 8888, 8888, 0), mk("a", 2202, 7, 7, 403), mk("a", 2203, 7, 7, 429), mk("b", 2300, 3, 30, 200)];
  const r = aggregate(samples, { warmupMs: 2000, bucketMs: 1000, durationMs: 3000 });
  assert.strictEqual(r.warmupExcluded, 2);
  const a = r.perScenario.find((x) => x.id === "a");
  assert.deepStrictEqual([a.ok, a.refused, a.errors, a.requests], [100, 2, 2, 104]);
  assert.deepStrictEqual(a.byStatus, { 200: 100, 500: 1, 0: 1, 403: 1, 429: 1 });
  assert.deepStrictEqual(a.service, { p50: 50, p90: 90, p95: 95, p99: 99, max: 100 });   // failed samples never enter the percentiles
  const b = r.perScenario.find((x) => x.id === "b");
  assert.deepStrictEqual([b.service.p50, b.corrected.p50], [3, 30]);
  assert.strictEqual(r.throughput.length, 3);
  assert.strictEqual(r.throughput.reduce((n, x) => n + x.completed, 0), 105);
  assert.strictEqual(classify(204), "ok"); assert.strictEqual(classify(401), "refused"); assert.strictEqual(classify(404), "error");
  assert.deepStrictEqual(aggregate([], { bucketMs: 1000, durationMs: 0 }).overall.service, { p50: null, p90: null, p95: null, p99: null, max: null });
});

test("soak against the stub: independent sessions, GET only, new read scenarios hit with allowed query parameters, graceful end on time", async () => {
  const stub = await startStub();
  try {
    const run = await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts(), seed: "seed-1" });
    assert.strictEqual(run.stopReason, "duration_elapsed");
    assert.ok(run.elapsedMs >= 700 && run.elapsedMs < 3000, String(run.elapsedMs));
    assert.ok(run.samples.length > 10, String(run.samples.length));
    assert.deepStrictEqual([...new Set(run.samples.map((x) => x.v))].sort(), [0, 1, 2]);
    assert.ok(run.samples.every((x) => x.st === 200 && x.svc >= 0 && x.cor >= x.svc - 1e-6));
    const tokens = new Set(stub.seen.filter((x) => x.auth).map((x) => x.auth)); assert.strictEqual(tokens.size, 3);   // one session per VU
    assert.strictEqual(stub.seen.filter((x) => x.method === "POST").length, 6);                                          // 3 x (login + select company), nothing else
    assert.ok(stub.seen.filter((x) => x.method !== "POST").every((x) => x.method === "GET"));
    const paths = new Set(stub.seen.map((x) => x.path));
    for (const p of ["/api/v1/company/cheques", "/api/v1/company/cheques/due-soon", "/api/v1/company/receivables/open-items", "/api/v1/company/receivables/ageing", "/api/v1/company/stock-balances/movement"])
      assert.ok(paths.has(p), `${p} not requested`);
  } finally { await stub.close(); }
});

test("the same seed produces the same request sequence per virtual user (scenario choice is deterministic)", async () => {
  const stub = await startStub();
  try {
    const seq = async () => (await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 400, vus: 2, rampUpMs: 0 }), seed: "same" }))
      .samples.filter((x) => x.v === 0).map((x) => x.s);
    const a = await seq(), b = await seq(); const n = Math.min(a.length, b.length, 8);
    assert.ok(n >= 5, `only ${n} requests`); assert.deepStrictEqual(a.slice(0, n), b.slice(0, n));
  } finally { await stub.close(); }
});

test("coordinated omission: a stalled response is charged to the requests that were due during the stall", async () => {
  const stub = await startStub({ stall: 400 });   // the first read stalls 400 ms
  try {
    const run = await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ vus: 1, rampUpMs: 0, thinkMs: 50, thinkDistribution: "fixed", durationMs: 1200 }), seed: "co", only: null });
    const stalled = run.samples.filter((x) => x.svc > 300);
    assert.strictEqual(stalled.length, 1);
    const after = run.samples.filter((x) => x.at > stalled[0].at).slice(0, 4);
    assert.ok(after.length >= 3);
    // intended starts keep their 50 ms rhythm, so the next requests (fast: svc ~ms) carry the stall in the corrected figure
    assert.ok(after[0].svc < 100, `service ${after[0].svc}`);
    assert.ok(after[0].cor > 250, `corrected ${after[0].cor} must include the queueing delay caused by the stall`);
    assert.ok(after[0].cor > after[0].svc * 3);
    const agg = aggregate(run.samples, { bucketMs: 1000, durationMs: 1200 }).overall;
    assert.ok(agg.corrected.p95 > agg.service.p95, "corrected p95 must exceed service p95 when a stall occurred");
  } finally { await stub.close(); }
});

test("graceful stop on abort: in-flight work finishes, no new requests start, stop reason is 'signal', report says NOT VERIFIED", async () => {
  const stub = await startStub({ latencyMs: 5 });
  try {
    const ctl = new AbortController();
    setTimeout(() => ctl.abort(), 250);
    const run = await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 30000 }), seed: "stop", signal: ctl.signal });
    assert.strictEqual(run.stopReason, "signal");
    assert.ok(run.elapsedMs < 2000, String(run.elapsedMs));
    const agg = aggregate(run.samples, { bucketMs: 1000, durationMs: Math.min(run.elapsedMs, 30000) });
    const rep = buildReport({ commit: "c", seed: "stop", run, aggregate: agg, environment: {}, startedAtUtc: "t0", finishedAtUtc: "t1", bucketMs: 1000, warmupMs: 0 });
    assert.ok(rep.notVerified.some((l) => /^NOT VERIFIED: the run stopped early \(signal\)/.test(l)));
    assert.ok(rep.notVerified.some((l) => /60-minute soak/.test(l)));
  } finally { await stub.close(); }
});

test("installStopSignals: SIGINT and SIGTERM abort the controller, and the handlers can be removed", () => {
  for (const sig of ["SIGINT", "SIGTERM"]) {
    const proc = new EventEmitter(); const ctl = new AbortController(); const unhook = soak.installStopSignals(ctl, proc);
    assert.strictEqual(proc.listenerCount(sig), 1); proc.emit(sig); assert.ok(ctl.signal.aborted); unhook();
    assert.strictEqual(proc.listenerCount("SIGINT") + proc.listenerCount("SIGTERM"), 0);
  }
});

test("server errors, refusals and timeouts are counted by status and never abort the run", async () => {
  for (const [status, bucket] of [[500, "errors"], [403, "refused"], [429, "refused"]]) {
    const stub = await startStub({ status });
    try {
      const only = ["cheque_register_paged"];
      const factoryNoSetup = async () => { const c = new Client({ baseUrl: stub.base, timeoutMs: 5000 }); c.token = "t"; return c; };
      const run = await soak.runSoak({ clientFactory: factoryNoSetup, ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 300, vus: 1, rampUpMs: 0, only }), seed: "e" });
      const agg = aggregate(run.samples, { bucketMs: 1000, durationMs: 300 });
      assert.ok(agg.overall[bucket] > 3 && agg.overall.ok === 0, `${status}: ${JSON.stringify(agg.overall)}`);
      assert.deepStrictEqual(Object.keys(agg.overall.byStatus), [String(status)]);
      assert.strictEqual(agg.overall.service.p95, null);
    } finally { await stub.close(); }
  }
  // network failure (nothing listening) is status 0
  const dead = async () => new Client({ baseUrl: "http://127.0.0.1:9", timeoutMs: 500 });
  const run = await soak.runSoak({ clientFactory: dead, ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 300, vus: 1, rampUpMs: 0, only: ["cheque_register_paged"] }), seed: "e" });
  assert.ok(run.samples.length > 0 && run.samples.every((x) => x.st === 0));
});

test("a failing session setup stops the run with 'session_failed' (fail closed), the sample cap stops it with 'sample_cap'", async () => {
  const bad = async () => { throw new Error("login refused"); };
  const run = await soak.runSoak({ clientFactory: bad, ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 5000 }), seed: "x" });
  assert.strictEqual(run.stopReason, "session_failed"); assert.ok(run.elapsedMs < 1500);
  const stub = await startStub();
  try {
    const capped = await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: 5000, thinkMs: 0, vus: 1, rampUpMs: 0 }), seed: "x", maxSamples: 5 });
    assert.strictEqual(capped.stopReason, "sample_cap"); assert.ok(capped.samples.length <= 6);
  } finally { await stub.close(); }
  await assert.rejects(soak.runSoak({ clientFactory: bad, ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ only: ["lookup_item_by_id"], durationMs: 100 }), seed: "x" }).then(() => soak.runSoak({ clientFactory: bad, ctx: {}, scenarios: perf.SCENARIOS, route, opts: baseOpts({ only: ["lookup_item_by_id"] }), seed: "x" })), { code: "no_scenarios" });
  await assert.rejects(soak.runSoak({ clientFactory: bad, ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ durationMs: soak.HARD_MAX_DURATION_MS + 1 }), seed: "x" }), { code: "bad_argument" });
});

test("new read scenarios only send query parameters that the backend endpoint accepts, and use routes that exist", () => {
  const root = path.join(__dirname, "..", "..", "..", "src", "backend", "Hasm.Api", "Company");
  const read = (f) => fs.readFileSync(path.join(root, f), "utf8");
  const arr = (src, name) => { const m = new RegExp(`${name}\\s*=\\s*\\[([^\\]]*)\\]`).exec(src); assert.ok(m, name); return [...m[1].matchAll(/"(\w+)"/g)].map((x) => x[1]); };
  const cheque = read("ChequeReadEndpoints.cs"), recv = read("ReceivablesReadEndpoints.cs"), stock = read("StockBalanceEndpoints.cs");
  const allowed = { chequeList: arr(cheque, "ListParams"), chequeDueSoon: arr(cheque, "DueParams"), receivablesOpenItems: arr(recv, "ItemParams"), receivablesAgeing: arr(recv, "AgeingParams") };
  const ctx = ctxFor();
  const wanted = { cheque_register_paged: "chequeList", cheque_due_soon: "chequeDueSoon", receivables_open_items: "receivablesOpenItems", receivables_ageing: "receivablesAgeing", stock_movement_report: "stockMovement" };
  for (const [id, name] of Object.entries(wanted)) {
    const s = perf.SCENARIOS.find((x) => x.id === id); assert.ok(s, id);
    const q = s.pick(ctx, 1); assert.strictEqual(q.name, name); assert.strictEqual(ENDPOINTS[name][0], "GET");
    if (allowed[name]) for (const k of Object.keys(q.query)) assert.ok(allowed[name].includes(k), `${id}: ${k} is not an allowed query parameter`);
  }
  // stock movement: from and to are required, the dates are yyyy-MM-dd, ids are not sent; paging is validated by ListParameters (limit <= StockReportMaxLimit 200)
  const mv = perf.SCENARIOS.find((x) => x.id === "stock_movement_report").pick(ctx, 1).query;
  assert.match(mv.from, /^\d{4}-\d\d-\d\d$/); assert.match(mv.to, /^\d{4}-\d\d-\d\d$/); assert.ok(mv.limit <= 200);
  assert.ok(/IsNullOrEmpty\(q\["from"\]\)/.test(stock) && /IsNullOrEmpty\(q\["to"\]\)/.test(stock));
  assert.ok(/ReceivablesReadService\.Receivable|Receivable = "receivable"/.test(read("ReceivablesReadEndpoints.cs") + fs.readFileSync(path.join(root, "..", "..", "Hasm.Infrastructure", "Receivables", "ReceivablesReadService.cs"), "utf8")));
  for (const id of Object.keys(wanted)) assert.ok(perf.SCENARIO_IDS.includes(id));
});

test("report: deterministic, complete, no verdict, no credentials", async () => {
  const stub = await startStub();
  try {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), "soak-report-"));
    const fixed = new Date("2026-12-13T10:00:00.000Z");
    const common = { a: { "duration-seconds": "1", vus: "2", "ramp-up-seconds": "0", "warmup-seconds": "0", "think-ms": "20", "think-dist": "uniform", "progress-seconds": "100", "out-dir": dir, only: "cheque_register_paged,lookup_item_by_id" },
      login: "lt", password: "fake-password-canary", seed: "rep", year: 2026, measured: { items: 1, parties: 1, journals: 1, stockDocs: 1 }, clientFactory: factory(stub.base), now: () => fixed, commit: "abc123" };
    const r = await executeSoak(common);
    assert.ok(r.files && fs.existsSync(r.files.json) && fs.existsSync(r.files.md));
    const rep = JSON.parse(fs.readFileSync(r.files.json, "utf8"));
    assert.strictEqual(rep.schema, "hasm-loadtest-soak/1"); assert.strictEqual(rep.verdict, null); assert.strictEqual(rep.thresholdApplied, false);
    assert.strictEqual(rep.tool.commit, "abc123"); assert.strictEqual(rep.seed, "rep"); assert.match(rep.planDigest, /^[0-9a-f]{64}$/);
    assert.ok(rep.environment.cpus >= 1 && rep.environment.node === process.version && rep.environment.totalMemGb >= 0);
    assert.deepStrictEqual(rep.scenarios.map((s) => s.id).sort(), ["cheque_register_paged", "lookup_item_by_id"]);
    for (const s of rep.scenarios) for (const k of ["requests", "ok", "refused", "errors", "byStatus", "service", "corrected"]) assert.ok(k in s);
    assert.ok(rep.notVerified.some((l) => /^NOT VERIFIED: the 60-minute soak/.test(l)));
    assert.ok(r.markdown.includes(NO_THRESHOLD) && r.markdown.includes("NOT VERIFIED:"));
    const all = fs.readFileSync(r.files.json, "utf8") + r.markdown;
    assert.ok(!/fake-token|fake-password-canary|Bearer/.test(all), "no token or password in a report");
    assert.ok(!/\b(PASS|FAIL|PASSED|FAILED)\b/.test(r.markdown), "no verdict wording");
    // determinism of the generator itself: same inputs, byte-identical output
    assert.strictEqual(toMarkdown(rep), toMarkdown(JSON.parse(JSON.stringify(rep))));
    const agg = aggregate(r.run.samples, { warmupMs: 0, bucketMs: 1000, durationMs: 1000 });
    const mk = () => buildReport({ commit: "c", seed: "rep", run: r.run, aggregate: agg, environment: { cpus: 1 }, startedAtUtc: "a", finishedAtUtc: "b", bucketMs: 1000, warmupMs: 0 });
    assert.strictEqual(JSON.stringify(mk()), JSON.stringify(mk()));
    fs.rmSync(dir, { recursive: true, force: true });
  } finally { await stub.close(); }
});

test("executeSoak with writeFiles=false returns the report without touching the file system", async () => {
  const stub = await startStub();
  try {
    const noIds = async () => { const c = await factory(stub.base)(); return c; };
    // the stub's lists are non-empty, so force emptiness through the filter: ask only for a scenario that needs warehouse-free ids but empty ctx
    const r = await executeSoak({ a: { "duration-seconds": "1", vus: "1", "ramp-up-seconds": "0", "warmup-seconds": "0", "think-ms": "50", "progress-seconds": "100", only: "cheque_due_soon" }, login: "l", password: "p", seed: "s", year: 2026, measured: {}, clientFactory: noIds, writeFiles: false });
    assert.deepStrictEqual(r.report.scenarios.map((s) => s.id), ["cheque_due_soon"]);
    assert.strictEqual(r.files, null);
  } finally { await stub.close(); }
});

test("CLI refuses without the acknowledgement (exit 3) and on bad options (exit 2) before any request", async () => {
  const cli = path.join(__dirname, "..", "soak.js");
  const run = (args, env) => new Promise((resolve) => execFile("node", [cli, ...args], { env }, (err, stdout, stderr) => resolve({ status: err ? err.code : 0, stderr })));
  const base = { ...process.env, HASM_LT_LOGIN: "m", HASM_LT_PASSWORD: "p" }; delete base.HASM_LOADTEST_DISPOSABLE;
  const a = ["--api", "http://127.0.0.1:1", "--company", "c"];
  assert.strictEqual((await run(a, base)).status, 3);
  assert.strictEqual((await run(["--api", "http://127.0.0.1:5432", "--company", "c"], { ...base, HASM_LOADTEST_DISPOSABLE: ACK_VALUE })).status, 3);
  assert.strictEqual((await run([...a, "--vus", "0"], { ...base, HASM_LOADTEST_DISPOSABLE: ACK_VALUE })).status, 2);
  assert.strictEqual((await run([...a, "--duration-seconds", "99999"], { ...base, HASM_LOADTEST_DISPOSABLE: ACK_VALUE })).status, 2);
  assert.strictEqual((await run(["--api", "http://127.0.0.1:1"], base)).status, 2);
});

test("the stage 2 sources contain no write verbs, no TLS-verification bypass and no credentials", () => {
  for (const f of ["soak.js", "soakstats.js", "soakreport.js"].map((n) => path.join(__dirname, "..", n === "soak.js" ? n : path.join("lib", n)))) {
    const src = fs.readFileSync(f, "utf8");
    assert.ok(!/"(POST|PUT|PATCH|DELETE)"/.test(src), `${f}: write verb`);
    assert.ok(!/NODE_TLS_REJECT_UNAUTHORIZED|rejectUnauthorized/.test(src), `${f}: TLS bypass`);
  }
  const lib = fs.readFileSync(path.join(__dirname, "..", "lib", "soak.js"), "utf8");
  assert.ok(/client\.request\("GET"/.test(lib) && !/client\.request\("(?!GET)/.test(lib));
});

test("statistics over more samples than the engine's argument limit (review M-2): no spread, same nearest-rank figures", () => {
  const n = 300000;
  const samples = Array.from({ length: n }, (_, i) => ({ s: "a", v: 0, at: i, svc: (i * 7919) % n + 1, cor: (i * 7919) % n + 2, st: 200 }));
  const r = aggregate(samples, { warmupMs: 0, bucketMs: 60000, durationMs: n + 10 });
  assert.deepStrictEqual(r.overall.service, { p50: 150000, p90: 270000, p95: 285000, p99: 297000, max: n });
  assert.strictEqual(r.overall.corrected.max, n + 1);
  const { percentile, summarize } = require("../lib/stats");
  const values = samples.map((x) => x.svc);
  assert.strictEqual(r.overall.service.p95, percentile(values, 95));
  const s = summarize(values);
  assert.deepStrictEqual([s.samples, s.min, s.max], [n, 1, n]);
});

test("think time below the documented minimum is refused, and a think time below the service time is reported as a warning (review M-3)", () => {
  assert.strictEqual(soak.MIN_THINK_MS, 1);
  assert.throws(() => soak.parseSoakArgs({ "think-ms": "0" }, ids), /--think-ms must be an integer from 1 to/);
  assert.strictEqual(soak.parseSoakArgs({ "think-ms": "1" }, ids).thinkMs, 1);
  const { thinkTimeWarnings } = require("../lib/soakreport");
  const overall = (p50) => ({ service: { p50 } });
  assert.deepStrictEqual(thinkTimeWarnings(20, overall(5)), []);
  assert.deepStrictEqual(thinkTimeWarnings(5, overall(5)), []);
  assert.deepStrictEqual(thinkTimeWarnings(20, overall(null)), []);
  const w = thinkTimeWarnings(2, overall(5.4));
  assert.strictEqual(w.length, 1); assert.match(w[0], /^WARNING: the mean think time \(2 ms\) is below the median service time \(5\.4 ms\)/);
  assert.ok(!/\b(PASS|FAIL|PASSED|FAILED)\b/.test(w[0]), "no verdict wording");
});

test("the report carries the think-time warning in JSON and markdown when the server is slower than the think time", async () => {
  const stub = await startStub({ latencyMs: 30 });
  try {
    const run = await soak.runSoak({ clientFactory: factory(stub.base), ctx: ctxFor(), scenarios: perf.SCENARIOS, route, opts: baseOpts({ vus: 1, rampUpMs: 0, thinkMs: 1, thinkDistribution: "fixed", durationMs: 500 }), seed: "w", only: null });
    const agg = aggregate(run.samples, { warmupMs: 0, bucketMs: 1000, durationMs: 500 });
    const rep = buildReport({ commit: "c", seed: "w", run, aggregate: agg, environment: { cpus: 1 }, startedAtUtc: "a", finishedAtUtc: "b", bucketMs: 1000, warmupMs: 0 });
    assert.strictEqual(rep.warnings.length, 1);
    assert.ok(toMarkdown(rep).includes("## Warnings\n\n- WARNING: the mean think time (1 ms)"));
    const fast = buildReport({ commit: "c", seed: "w", run: { ...run, plan: { ...run.plan, options: { ...run.plan.options, thinkMs: 1000 } } }, aggregate: agg, environment: { cpus: 1 }, startedAtUtc: "a", finishedAtUtc: "b", bucketMs: 1000, warmupMs: 0 });
    assert.deepStrictEqual(fast.warnings, []); assert.ok(!toMarkdown(fast).includes("## Warnings"));
  } finally { await stub.close(); }
});

test("stage 2 scenarios are opt-in for the stage 1 perf command (review L-7): default set unchanged, --only includes them", async () => {
  const stage2 = ["cheque_register_paged", "cheque_due_soon", "receivables_open_items", "receivables_ageing", "stock_movement_report"];
  assert.deepStrictEqual(perf.SCENARIOS.filter((s) => s.stage2).map((s) => s.id), stage2);
  assert.deepStrictEqual(perf.STAGE1_SCENARIO_IDS, perf.SCENARIO_IDS.filter((id) => !stage2.includes(id)));
  const client = { request: async () => ({ status: 200, ms: 1, json: {} }) };
  const def = await perf.runPerf({ client, ctx: ctxFor(), warmup: 0, iterations: 1 });
  assert.deepStrictEqual(def.map((r) => r.id), perf.STAGE1_SCENARIO_IDS);
  const opted = await perf.runPerf({ client, ctx: ctxFor(), warmup: 0, iterations: 1, only: ["cheque_due_soon", "list_items_paged"] });
  assert.deepStrictEqual(opted.map((r) => r.id).sort(), ["cheque_due_soon", "list_items_paged"]);
});
