"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: "lt-user-canary", HASM_LT_PASSWORD: PW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const NOW = () => new Date("2026-12-14T00:00:00Z");
const run = (stub, a) => execute({ command: "contention", a: { ...base, sessions: "6", rounds: "3", ...a }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: NOW });
const by = (r) => Object.fromEntries(r.report.scenarios.map((s) => [s.id, s]));

test("on a correct server C1, C2 and C4 hold: one winner per race, contiguous unique numbers, no server error; C3 is reported not implemented", async () => {
  const stub = createStubApi({ password: PW });
  const r = await run(stub, {});
  const s = by(r);
  assert.deepEqual(s.C1.winners, [1, 1, 1]); assert.equal(s.C1.ok, true);
  assert.equal(s.C2.posted, 18); assert.equal(s.C2.ok, true);
  assert.equal(s.C4.posted, 18); assert.equal(s.C4.ok, true); assert.ok(s.C4.postTimingMs.p95 !== null);
  assert.ok(r.report.invariants.every((i) => i.ok), JSON.stringify(r.report.invariants.filter((i) => !i.ok)));
  assert.equal(r.report.notRun[0].id, "C3"); assert.equal(r.report.notRun[0].implemented, false);
  assert.equal(r.report.verdict, null);
  assert.match(r.markdown, /## Contention results/);
});

test("C1 fails when the server accepts a second post of the same document (mutation: double posting)", async () => {
  const stub = createStubApi({ password: PW, corrupt: { doublePost: true } });
  const r = await run(stub, { only: "c1" });
  const c1 = by(r).C1;
  assert.equal(c1.ok, false); assert.ok(c1.violations.some((v) => v.code === "multiple_winners"));
  assert.equal(r.report.validity.valid, false);
});

test("C2 fails on a duplicate number and on a gap (mutations: numbering)", async () => {
  const dup = await run(createStubApi({ password: PW, corrupt: { duplicateNumber: true } }), { only: "c2" });
  assert.ok(by(dup).C2.violations.some((v) => v.code === "number_duplicate"));
  const gap = await run(createStubApi({ password: PW, corrupt: { numberGap: true } }), { only: "c2" });
  assert.ok(by(gap).C2.violations.some((v) => v.code === "number_gap"));
});

test("C4 reports a deadlock or 5xx during the hot-account burst as a violation (mutation)", async () => {
  let n = 0;
  const stub = createStubApi({ password: PW, onRequest: ({ method, path }) => (method === "POST" && /\/post$/.test(path) && ++n === 4 ? { status: 500, body: { error: "deadlock_detected" } } : null) });
  const r = await run(stub, { only: "c4" });
  const c4 = by(r).C4;
  assert.equal(c4.ok, false); assert.equal(c4.violations[0].code, "deadlock_or_server_error");
});

test("the deadline bounds the run: scenarios after it are skipped and the report says so", async () => {
  const stub = createStubApi({ password: PW, latencyMs: 25 });
  const t0 = Date.now();
  const r = await execute({ command: "contention", a: { ...base, sessions: "2", rounds: "1000", "max-seconds": "10", only: "c2" }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: NOW });
  assert.ok(Date.now() - t0 < 20000);
  assert.equal(r.report.scenarios[0].implemented, true);
  assert.ok(r.report.notVerified.some((l) => l.includes("deadline stopped")));
});

test("bad options are refused before any request (sessions, rounds, max-seconds, unknown or unimplemented scenario)", async () => {
  const stub = createStubApi({ password: PW });
  for (const a of [{ sessions: "1" }, { sessions: "101" }, { rounds: "0" }, { "max-seconds": "9" }, { "max-seconds": "601" }, { only: "c3" }, { only: "zz" }])
    await assert.rejects(run(stub, a), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, 0);
});
