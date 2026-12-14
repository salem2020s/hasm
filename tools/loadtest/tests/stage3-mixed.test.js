"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { Client } = require("../lib/client");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const M = require("../lib/stage3/mixed");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81"; const LOGIN = "lt-user-canary"; const APW = "approver-pw-canary-77";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW, HASM_LT_APPROVER_LOGIN: "ap", HASM_LT_APPROVER_PASSWORD: APW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const NOW = () => new Date("2026-12-14T00:00:00Z");
const FAST = { "duration-seconds": "2", vus: "5", "think-ms": "40", "ramp-up-seconds": "0", "warmup-seconds": "0", "progress-seconds": "1" };

async function seededStub(extra = {}) {
  const stub = createStubApi({ password: PW, extraPasswords: [APW], ...extra });
  const c = new Client({ baseUrl: base.api, fetchImpl: stub.fetch }); await c.login(LOGIN, PW);
  for (let i = 1; i <= 5; i++) { await c.call("createItem", undefined, { body: { code: `LT-I-${String(i).padStart(6, "0")}`, nameEn: "n", nameAr: "ن", itemType: 1 } }); await c.call("createParty", undefined, { body: { code: `LT-P-${String(i).padStart(6, "0")}`, displayName: "p" } }); }
  return stub;
}
const run = (stub, a, env = ENV, more = {}) => execute({ command: "mixed", a: { ...base, ...FAST, ...a }, env, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {}, ...more });

test("ratio parsing: default 70/25/5, three integers summing to 100, anything else refused", () => {
  assert.deepEqual(M.parseRatio(undefined), { read: 70, write: 25, report: 5 });
  assert.deepEqual(M.parseRatio("50/40/10"), { read: 50, write: 40, report: 10 });
  for (const bad of ["70/25", "70/25/6", "a/b/c", "100/0/1", "70-25-5", ""]) assert.throws(() => M.parseRatio(bad), (e) => e.code === "bad_argument");
});

test("the plan is deterministic per seed, differs between seeds and ratios, and the class shares converge to the ratio (deterministic PRNG)", () => {
  const members = { search: [{ id: "s1" }, { id: "s2" }], screen: [{ id: "c1" }, { id: "c2" }, { id: "c3" }], report: [{ id: "r1" }], save: [{ id: "w1" }] };
  const o = { vus: 3, durationMs: 1000, rampUpMs: 0, warmupMs: 0, thinkMs: 100, thinkDistribution: "exponential", members };
  const d1 = M.buildMixedPlan({ seed: "a", ratio: M.DEFAULT_RATIO, ...o }).digest;
  assert.equal(d1, M.buildMixedPlan({ seed: "a", ratio: M.DEFAULT_RATIO, ...o }).digest);
  assert.notEqual(d1, M.buildMixedPlan({ seed: "b", ratio: M.DEFAULT_RATIO, ...o }).digest);
  assert.notEqual(d1, M.buildMixedPlan({ seed: "a", ratio: { read: 50, write: 40, report: 10 }, ...o }).digest);
  const counts = {}; const N = 20000;
  for (let k = 1; k <= N; k++) { const op = M.opAt("a", 0, k, M.DEFAULT_RATIO, { ...members, search: members.search.map((m) => ({ ...m, cls: "search" })), screen: members.screen.map((m) => ({ ...m, cls: "screen" })), report: [{ id: "r1", cls: "report" }], save: [{ id: "w1", cls: "save" }] }); counts[op.cls] = (counts[op.cls] || 0) + 1; }
  const share = (c) => (counts[c] || 0) / N;
  assert.ok(Math.abs(share("save") - 0.25) < 0.02 && Math.abs(share("report") - 0.05) < 0.01, JSON.stringify(counts));
  assert.ok(Math.abs(share("search") - 0.28) < 0.02 && Math.abs(share("screen") - 0.42) < 0.02, JSON.stringify(counts));   // 70% read split 40/60
});

test("a class without members falls back to screens instead of stalling a virtual user", () => {
  const op = M.opAt("a", 0, 1, { read: 0, write: 100, report: 0 }, { search: [], screen: [{ id: "c1", cls: "screen" }], report: [], save: [] });
  assert.equal(op.id, "c1");
  assert.equal(M.opAt("a", 0, 1, M.DEFAULT_RATIO, { search: [], screen: [], report: [], save: [] }), null);
});

test("warm-up excluded, per-class nearest-rank percentiles, errors and refusals counted apart (synthetic samples)", () => {
  const mk = (cls, at, cor, st = 200) => ({ s: cls + at, cls, v: 0, at, svc: cor, cor, st });
  const samples = [mk("save", 0, 9999), ...[10, 20, 30, 40].map((c, i) => mk("save", 1000 + i, c)), mk("search", 1000, 5), mk("search", 1001, 7, 500), mk("search", 1002, 7, 429)];
  const r = M.summarizeMixed(samples, { warmupMs: 500, bucketMs: 1000, durationMs: 2000 });
  const save = r.perClass.find((c) => c.cls === "save"); const search = r.perClass.find((c) => c.cls === "search");
  assert.deepEqual([save.requests, save.corrected.p95, save.corrected.max], [4, 40, 40]);     // the 9999 ms warm-up sample is excluded
  assert.deepEqual([search.ok, search.errors, search.refused], [1, 1, 1]);
  assert.equal(r.aggregate.warmupExcluded, 1);
});

test("a short mixed run against the stub: all four classes run, per-class stats, invariants hold, verdict null, writes verified by read-back", async () => {
  const stub = await seededStub(); const before = stub.state.requests.length;
  const r = await run(stub, {});
  const cls = Object.fromEntries(r.report.classes.map((c) => [c.cls, c]));
  assert.ok(cls.save.requests > 0 && cls.search.requests > 0 && cls.screen.requests > 0, JSON.stringify(r.report.classes.map((c) => [c.cls, c.requests])));
  assert.ok(r.report.classes.every((c) => c.errors === 0), JSON.stringify(r.report.classes));
  assert.equal(r.report.verdict, null); assert.equal(r.report.thresholdApplied, false);
  assert.ok(r.report.invariants.every((i) => i.ok), JSON.stringify(r.report.invariants));
  assert.equal(r.report.run.stopReason, "duration_elapsed");
  assert.equal(r.report.configuration.ratioIsProposal, true);
  assert.ok(stub.state.requests.slice(before).some((q) => q.method === "POST" && /journal/.test(q.path)));
  assert.match(r.markdown, /## Per class/);
  assert.ok(r.report.notVerified.some((l) => l.includes("60-minute acceptance run")));
});

test("server errors are counted per class and never abort the run; the invariants still run", async () => {
  const stub = await seededStub({ onRequest: ({ method, path }) => (method === "GET" && /reports\//.test(path) && !/trial-balance/.test(path) ? { status: 500, body: { error: "boom" } } : null) });
  const r = await run(stub, { ratio: "0/0/100" });
  const rep = r.report.classes.find((c) => c.cls === "report");
  assert.ok(rep.requests > 0 && rep.errors > 0 && rep.byStatus[500] > 0);
  assert.ok(r.report.invariants.length >= 2);
});

test("a stop signal ends the run gracefully, the report says NOT VERIFIED: stopped early", async () => {
  const stub = await seededStub(); const ac = new AbortController(); setTimeout(() => ac.abort(), 300);
  const r = await run(stub, { "duration-seconds": "30" }, ENV, { signal: ac.signal });
  assert.equal(r.report.run.stopReason, "signal");
  assert.ok(r.report.notVerified.some((l) => l.includes("stopped early")));
  assert.equal(r.report.validity.flags.find((f) => f.id === "duration").status, "incomplete");
});

test("bad mixed options are refused before any request", async () => {
  const stub = await seededStub(); const n = stub.state.requests.length;
  for (const a of [{ ratio: "70/25/6" }, { vus: "0" }, { vus: "201" }, { "duration-seconds": "99999" }, { "think-ms": "0" }, { "think-dist": "weird" }, { only: "nope" }, { "bucket-seconds": "0" }])
    await assert.rejects(run(stub, a), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, n);
});

test("a session that cannot sign in stops the run with session_failed (fail closed)", async () => {
  const stub = await seededStub();
  let logins = 0; const orig = stub.fetch;
  const fetchImpl = (url, init) => { if (/auth\/login/.test(String(url)) && ++logins > 3) return Promise.resolve(new Response(JSON.stringify({ error: "invalid_credentials" }), { status: 401 })); return orig(url, init); };
  const r = await execute({ command: "mixed", a: { ...base, ...FAST }, env: ENV, fetchImpl, writeFiles: false, now: NOW, onLog: () => {} });
  assert.equal(r.report.run.stopReason, "session_failed");
});
