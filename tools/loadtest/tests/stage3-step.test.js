"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { Client } = require("../lib/client");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const K = require("../lib/stage3/capacity");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81"; const LOGIN = "lt-user-canary"; const APW = "approver-pw-canary-77";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW, HASM_LT_APPROVER_LOGIN: "ap", HASM_LT_APPROVER_PASSWORD: APW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const NOW = () => new Date("2026-12-14T00:00:00Z");
const FAST = { vus: "4", "think-ms": "40", "ramp-up-seconds": "0", "warmup-seconds": "0", "progress-seconds": "1" };

async function seededStub(extra = {}) {
  const stub = createStubApi({ password: PW, extraPasswords: [APW], ...extra });
  const c = new Client({ baseUrl: base.api, fetchImpl: stub.fetch }); await c.login(LOGIN, PW);
  for (let i = 1; i <= 5; i++) { await c.call("createItem", undefined, { body: { code: `LT-I-${String(i).padStart(6, "0")}`, nameEn: "n", nameAr: "ن", itemType: 1 } }); await c.call("createParty", undefined, { body: { code: `LT-P-${String(i).padStart(6, "0")}`, displayName: "p" } }); }
  return stub;
}
const run = (command, stub, a, env = ENV) => execute({ command, a: { ...base, ...FAST, ...a }, env, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} });

test("steps parsing: defaults, bounds, duplicates, junk and a budget over 4 hours are refused", () => {
  assert.deepEqual(K.parseSteps(undefined), [10, 25, 50, 75, 100, 150]);
  assert.deepEqual(K.parseSteps("5,20"), [5, 20]);
  for (const bad of ["", "0", "201", "5,5", "a", "1,2,3,4,5,6,7,8,9", "1.5"]) assert.throws(() => K.parseSteps(bad), (e) => e.code === "bad_argument", bad);
  assert.throws(() => K.checkStepBudget([10, 25, 50, 75, 100, 150], 3000), (e) => e.code === "bad_argument");
  K.checkStepBudget([10, 25, 50, 75, 100, 150], 600);
  assert.throws(() => K.parseTargets({ "target-search": "0" }), (e) => e.code === "bad_argument");
  assert.equal(K.parseTargets({ "target-report": "7000" }).report, 7000);
});

test("knee: the FIRST step whose class P95 exceeds its target; none when nothing does; a class without data cannot exceed", () => {
  const T = K.PROPOSED_TARGETS_MS;
  const mk = (vus, p) => ({ vus, classes: Object.entries(p).map(([cls, v]) => ({ cls, corrected: { p95: v } })) });
  const r = K.findKnee([mk(10, { search: 100, screen: 100 }), mk(25, { search: 900, screen: 2500 }), mk(50, { search: 5000, screen: 9000 })], T);
  assert.equal(r.knee.vus, 25); assert.deepEqual(r.knee.exceeded.map((e) => e.cls), ["screen"]);
  assert.equal(K.findKnee([mk(10, { search: 1000 })], T).knee, null);                        // equal to the target does not exceed
  const nd = K.findKnee([mk(10, { save: null })], T); assert.equal(nd.knee, null); assert.deepEqual(nd.steps[0].noData, ["save"]);
});

test("a mutation of the knee rule (using the last instead of the first step) would be caught: the earliest step wins", () => {
  const mk = (vus, v) => ({ vus, classes: [{ cls: "screen", corrected: { p95: v } }] });
  assert.equal(K.findKnee([mk(10, 5000), mk(25, 6000)], K.PROPOSED_TARGETS_MS).knee.vus, 10);
});

test("endurance drift: equal windows, first and last window P95 and their ratio (synthetic samples, warm-up excluded)", () => {
  const mkS = (at, cor) => ({ s: "x", cls: "screen", v: 0, at, svc: cor, cor, st: 200 });
  const samples = [mkS(0, 9999), ...[1000, 1100].map((t) => mkS(t, 10)), ...[2000, 2100].map((t) => mkS(t, 20)), ...[3000, 3100].map((t) => mkS(t, 40)), ...[4000, 4100].map((t) => mkS(t, 80))];
  const [d] = K.enduranceDrift(samples, { warmupMs: 500, durationMs: 4500, windows: 4 });
  assert.deepEqual(d.windows.map((w) => w.correctedP95), [10, 20, 40, 80]); assert.equal(d.lastOverFirstRatio, 8);
});

test("step command against the stub: one run per step, knee reported not judged, invariants hold, verdict null", async () => {
  const stub = await seededStub();
  const r = await run("step", stub, { steps: "2,3", "step-seconds": "1" });
  assert.equal(r.report.steps.length, 2); assert.deepEqual(r.report.steps.map((s) => s.vus), [2, 3]);
  assert.equal(r.report.verdict, null); assert.equal(r.report.configuration.targetsAreProposals, true);
  assert.ok(r.report.invariants.every((i) => i.ok), JSON.stringify(r.report.invariants));
  assert.ok("knee" in r.report.knee); assert.match(r.markdown, /## Step load/);
  assert.ok(r.report.notVerified.some((l) => l.includes("10-minute step duration")));
});

test("a tiny proposed target makes the knee appear at the first step (reported, still no verdict)", async () => {
  const stub = await seededStub({ latencyMs: 5 });
  const r = await run("step", stub, { steps: "2,3", "step-seconds": "1", "target-search": "1", "target-screen": "1", "target-save": "1", "target-report": "1" });
  assert.ok(r.report.knee.knee && r.report.knee.knee.vus === 2, JSON.stringify(r.report.knee));
  assert.equal(r.report.verdict, null);
});

test("step refuses bad options before any request, and the safety gate still applies", async () => {
  const stub = await seededStub(); const before = stub.state.requests.length;
  await assert.rejects(() => run("step", stub, { steps: "0" }), (e) => e.code === "bad_argument");
  await assert.rejects(() => run("step", stub, { steps: "10", "step-seconds": "20000" }), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, before);
  const r = await execute({ command: "step", a: { ...base, ...FAST, steps: "2" }, env: { ...ENV, HASM_LOADTEST_DISPOSABLE: "" }, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} }).catch((e) => e);
  assert.ok(r.code === "target_not_disposable" || (r.exitCode === 3), String(r && r.code));
});

test("endurance command: drift per class in the report, 4-hour maximum enforced, NOT VERIFIED for server-side growth", async () => {
  const stub = await seededStub();
  const r = await run("endurance", stub, { "duration-seconds": "2", windows: "2" });
  assert.ok(Array.isArray(r.report.drift) && r.report.drift.length > 0 && r.report.drift[0].windows.length === 2);
  assert.equal(r.report.verdict, null); assert.ok(r.report.invariants.every((i) => i.ok));
  assert.ok(r.report.notVerified.some((l) => l.includes("4-hour endurance")));
  await assert.rejects(() => run("endurance", stub, { "duration-seconds": String(4 * 3600 + 1) }), (e) => e.code === "bad_argument");
});

test("growth command: only screens and reports run, no write is issued, the report carries the MEASURED volumes and the level label", async () => {
  const stub = await seededStub(); const before = stub.state.requests.length;
  const r = await run("growth", stub, { "duration-seconds": "2", level: "S1" });
  assert.equal(r.report.label.level, "S1"); assert.ok(r.report.label.measuredVolumes && Object.keys(r.report.label.measuredVolumes).length > 0);
  assert.ok(r.report.classes.every((c) => c.cls === "screen" || c.cls === "report"));
  const nonGet = stub.state.requests.slice(before).filter((q) => q.method !== "GET");
  // review M-1 (MC) of LW-M12: the only non-GET requests allowed are the sign-in calls; every route of the product is under /api/v1/company, so the old allow-list matched everything and proved nothing
  assert.ok(nonGet.every((q) => q.method === "POST" && /^\/api\/v1\/(auth\/login|session\/company)$/.test(String(q.path).split("?")[0])), `growth must not write: ${JSON.stringify(nonGet.slice(0, 5).map((q) => q.method + " " + q.path))}`);
  await assert.rejects(() => run("growth", stub, { level: "bad level!" }), (e) => e.code === "bad_argument");
});

test("growth guard can fail: a command WITH a write share does issue non-GET product requests that the growth predicate would reject", async () => {
  const stub = await seededStub(); const before = stub.state.requests.length;
  await run("step", stub, { steps: "2", "step-seconds": "1" });
  const nonGet = stub.state.requests.slice(before).filter((q) => q.method !== "GET");
  const productWrites = nonGet.filter((q) => !(q.method === "POST" && /^\/api\/v1\/(auth\/login|session\/company)$/.test(String(q.path).split("?")[0])));
  assert.ok(productWrites.length > 0, "the step command (with writes) must create product rows, otherwise the growth assertion above proves nothing");
});

test("no secret appears in any step, endurance or growth report (canary)", async () => {
  const stub = await seededStub();
  for (const [cmd, a] of [["step", { steps: "2", "step-seconds": "1" }], ["endurance", { "duration-seconds": "2", windows: "2" }], ["growth", { "duration-seconds": "2" }]]) {
    const r = await run(cmd, stub, a); const text = JSON.stringify(r.report) + r.markdown;
    for (const s of [PW, APW, LOGIN]) assert.ok(!text.includes(s), `${cmd} leaked a canary`);
  }
});
