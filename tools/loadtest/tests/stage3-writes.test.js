"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81"; const LOGIN = "lt-user-canary"; const APW = "approver-pw-canary-77"; const ALOGIN = "approver-login-canary";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW };
const ENV2 = { ...ENV, HASM_LT_APPROVER_LOGIN: ALOGIN, HASM_LT_APPROVER_PASSWORD: APW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const NOW = () => new Date("2026-12-14T00:00:00Z");
const run = (a, env, stub) => execute({ command: "writes", a: { ...base, ...a }, env, fetchImpl: stub.fetch, writeFiles: false, now: NOW });

test("W1, W2 and W4 write through the API, every sampled effect reads back, and the end invariants hold", async () => {
  const stub = createStubApi({ password: PW, extraPasswords: [APW] });
  const r = await run({ sessions: "3", iterations: "4", "verify-sample": "1000" }, ENV2, stub);
  const by = Object.fromEntries(r.report.scenarios.map((s) => [s.id, s]));
  assert.deepEqual([by.W1.requests, by.W1.ok, by.W2.requests, by.W2.ok, by.W4.requests, by.W4.ok], [12, 12, 12, 12, 12, 12]);
  assert.equal(stub.state.journals.filter((j) => j.status === "posted").length, 12);
  assert.ok(stub.state.stockDocs.every((d) => d.status === 3));
  assert.equal(stub.state.parties.length, 12);
  const names = stub.state.parties.map((p) => p.displayName); assert.ok(names.every((n) => n.endsWith("updated")));
  assert.ok(r.report.invariants.every((i) => i.ok), JSON.stringify(r.report.invariants));
  assert.equal(r.report.invariants.find((i) => i.id === "read_back").sampled, 12 + 12 + 24);   // journals + stock docs + items and parties
  assert.equal(r.report.verdict, null);
  // every record carries the load-test markers the stage 1 company check recognises
  assert.ok(stub.state.journals.every((j) => j.description.startsWith("LT entry ")));
  assert.ok(stub.state.stockDocs.every((d) => d.reference.startsWith("LT-S-")));
  assert.ok(stub.state.items.every((i) => i.code.startsWith("LT-I-")) && stub.state.parties.every((p) => p.code.startsWith("LT-P-")));
});

test("W3 and W5 are reported implemented:false with their reason, and W2 is reported skipped without approver credentials (never omitted)", async () => {
  const stub = createStubApi({ password: PW });
  const r = await run({ sessions: "1", iterations: "1" }, ENV, stub);
  const ids = r.report.notRun.map((n) => n.id).sort(); assert.deepEqual(ids, ["W2", "W3", "W5"]);
  assert.equal(r.report.notRun.find((n) => n.id === "W3").implemented, false);
  assert.match(r.report.notRun.find((n) => n.id === "W2").reason, /approver credentials/);
  assert.ok(r.report.notVerified.some((l) => l.includes("scenario W3 did not run")));
  assert.deepEqual(r.report.scenarios.map((s) => s.id).sort(), ["W1", "W4"]);
  assert.equal(stub.state.stockDocs.length, 0);
  assert.match(r.markdown, /## Not run/);
});

test("a lost update (server answers 200 but stores nothing) is caught by the read-back check (mutation)", async () => {
  const stub = createStubApi({ password: PW, corrupt: { lostUpdate: true } });
  const r = await run({ sessions: "1", iterations: "2", only: "W4", "verify-sample": "1000" }, ENV, stub);
  const rb = r.report.invariants.find((i) => i.id === "read_back");
  assert.equal(rb.ok, false); assert.ok(rb.violations.some((v) => v.code === "readback_differs"));
  assert.equal(r.report.validity.valid, false);
});

test("failed calls are counted by status and step and never abort the run; a refused step leaves the later steps unsent", async () => {
  let n = 0;
  const stub = createStubApi({ password: PW, onRequest: ({ method, path }) => (method === "POST" && /\/journal\/[^/]+\/post$/.test(path) && ++n % 2 === 0 ? { status: 503, body: { error: "busy" } } : null) });
  const r = await run({ sessions: "1", iterations: "4", only: "W1" }, ENV, stub);
  const w1 = r.report.scenarios[0];
  assert.deepEqual([w1.requests, w1.ok, w1.byStatus[503], w1.failedSteps.post], [4, 2, 2, 2]);
  assert.equal(stub.state.journals.filter((j) => j.status === "posted").length, 2);
});

test("bad options are refused before any request; no secret of either user reaches a report", async () => {
  const stub = createStubApi({ password: PW });
  for (const a of [{ sessions: "0" }, { sessions: "51" }, { iterations: "x" }, { only: "W9" }, { only: "W3" }, { "verify-sample": "-1" }])
    await assert.rejects(run(a, ENV, stub), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, 0);
  const fs = require("fs"), os = require("os"), path = require("path");
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-s3w-"));
  const stub2 = createStubApi({ password: PW, extraPasswords: [APW] }); const r = await execute({ command: "writes", a: { ...base, sessions: "1", iterations: "1", "out-dir": dir }, env: ENV2, fetchImpl: stub2.fetch, now: NOW });
  const text = fs.readFileSync(r.files.json, "utf8") + fs.readFileSync(r.files.md, "utf8");
  for (const s of [PW, LOGIN, APW, ALOGIN, "stub-token-canary-9f3a"]) assert.ok(!text.includes(s), `secret ${s} leaked`);
});
