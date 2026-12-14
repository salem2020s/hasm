"use strict";
const test = require("node:test");
const assert = require("node:assert");
const { Client } = require("../lib/client");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const { bulkSeed, measureSeeded } = require("../lib/stage3/bulkseed");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81"; const LOGIN = "lt-user-canary"; const APW = "approver-pw-canary-77";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW, HASM_LT_APPROVER_LOGIN: "ap", HASM_LT_APPROVER_PASSWORD: APW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const NOW = () => new Date("2026-12-14T00:00:00Z");

async function clients(stub) {
  const mk = async () => { const c = new Client({ baseUrl: base.api, fetchImpl: stub.fetch }); await c.login(LOGIN, PW); return c; };
  return { maker: await mk(), approver: await mk() };
}
const counts = (items, parties, journals, stockDocs) => ({ items, parties, journals, stockDocs });
const run = (stub, a, env = ENV) => execute({ command: "bulkseed", a: { ...base, ...a }, env, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} });

test("seeds items, parties, journals and stock documents through the API; every journal posted, every stock document approved; same codes as stage 1", async () => {
  const stub = createStubApi({ password: PW }); const { maker, approver } = await clients(stub);
  const r = await bulkSeed({ maker, approver, counts: counts(6, 5, 7, 8), seed: "s1", year: 2026, concurrency: 3 });
  assert.equal(r.stopReason, "completed"); assert.deepEqual(r.after, { items: 6, parties: 5, journals: 7, stockDocs: 8 });
  assert.ok(stub.state.journals.every((j) => j.status === "posted") && stub.state.journals.length === 7);
  assert.ok(stub.state.stockDocs.every((d) => d.status === 3) && stub.state.stockDocs.length === 8);
  assert.ok(stub.state.items.some((i) => i.code === "LT-I-000001") && stub.state.parties.some((p) => p.code === "LT-P-000005"));
  assert.ok(stub.state.journals.some((j) => j.description === "LT entry 000007") && stub.state.stockDocs.some((d) => d.reference === "LT-S-000008"));
  assert.equal(r.notImplemented[0].id, "invoices"); assert.equal(r.failures.length, 0);
});

test("resume: a second run creates NOTHING new; a larger target creates only the missing records, no duplicates", async () => {
  const stub = createStubApi({ password: PW }); const { maker, approver } = await clients(stub);
  await bulkSeed({ maker, approver, counts: counts(6, 5, 7, 8), seed: "s1", year: 2026 });
  const posts = () => stub.state.requests.filter((q) => q.method === "POST").length; const before = posts();
  const again = await bulkSeed({ maker, approver, counts: counts(6, 5, 7, 8), seed: "s1", year: 2026, overlap: 0 });
  assert.deepEqual(again.planned, { items: 0, parties: 0, journals: 0, stockDocs: 0 }); assert.equal(posts(), before);
  const more = await bulkSeed({ maker, approver, counts: counts(9, 5, 10, 8), seed: "s1", year: 2026 });
  assert.deepEqual(more.planned, { items: 3, parties: 0, journals: 3, stockDocs: 0 });
  assert.deepEqual(more.after, { items: 9, parties: 5, journals: 10, stockDocs: 8 });
  assert.equal(new Set(stub.state.items.map((i) => i.code)).size, stub.state.items.length);
  assert.equal(new Set(stub.state.journals.map((j) => j.description)).size, stub.state.journals.length);
});

test("an interrupted run that left a draft journal is repaired by the overlap window, without creating a duplicate", async () => {
  const stub = createStubApi({ password: PW }); const { maker, approver } = await clients(stub);
  await bulkSeed({ maker, approver, counts: counts(2, 2, 5, 0), seed: "s1", year: 2026 });
  const last = stub.state.journals.find((j) => j.description === "LT entry 000005"); last.status = "draft"; last.number = null;   // as if the run died after create
  const r = await bulkSeed({ maker, approver, counts: counts(2, 2, 5, 0), seed: "s1", year: 2026, overlap: 4 });
  assert.equal(stub.state.journals.length, 5); assert.equal(stub.state.journals.find((j) => j.description === "LT entry 000005").status, "posted");
  assert.ok(r.stats.journalsExisting >= 1);
});

test("a transient failure of a create is not answered by a second create: the record is looked up first", async () => {
  let failedOnce = false;
  const stub = createStubApi({ password: PW, onRequest: ({ method, path, state }) => { if (method === "POST" && path.endsWith("/journal") && !failedOnce) { failedOnce = true; state.journals.push({ id: "00000000-0000-4000-8000-0000000fffff", status: "draft", revision: 1, number: null, description: "LT entry 000001", entryDate: "2026-01-01", lines: [] }); return { status: 503, body: { error: "unavailable" } }; } return null; } });
  const { maker, approver } = await clients(stub);
  const r = await bulkSeed({ maker, approver, counts: counts(2, 0, 1, 0), seed: "s1", year: 2026, concurrency: 1 });
  assert.equal(stub.state.journals.filter((j) => j.description === "LT entry 000001").length, 1);
  assert.equal(stub.state.journals[0].status, "posted"); assert.ok(r.stats.retries >= 1);
});

test("failures are counted with their index; too many errors abort; the run never claims what it did not read back", async () => {
  const stub = createStubApi({ password: PW, onRequest: ({ method, path }) => (method === "POST" && path.endsWith("/inventory/items") ? { status: 400, body: { error: "invalid_request" } } : null) });
  const { maker, approver } = await clients(stub);
  const r = await bulkSeed({ maker, approver, counts: counts(20, 0, 0, 0), seed: "s1", year: 2026, concurrency: 2, maxErrors: 3 });
  assert.equal(r.stopReason, "too_many_errors"); assert.ok(r.failures.length >= 4 && r.failures[0].index >= 1 && r.failures[0].what === "items");
  assert.equal(r.after.items, 0);
});

test("dry run measures and plans, creates nothing", async () => {
  const stub = createStubApi({ password: PW }); const { maker, approver } = await clients(stub);
  const before = stub.state.requests.filter((q) => q.method === "POST").length;
  const r = await bulkSeed({ maker, approver, counts: counts(5, 5, 5, 0), seed: "s1", year: 2026, dryRun: true });
  assert.equal(r.stopReason, "dry_run"); assert.deepEqual(r.planned, { items: 5, parties: 5, journals: 5, stockDocs: 0 });
  assert.equal(stub.state.requests.filter((q) => q.method === "POST").length, before);
});

test("measureSeeded counts only stage-1 style records (W4/W2 scenario records are not counted)", async () => {
  const stub = createStubApi({ password: PW }); const { maker } = await clients(stub);
  await maker.call("createItem", undefined, { body: { code: "LT-I-W4abc000001", nameEn: "x" } }); await maker.call("createItem", undefined, { body: { code: "LT-I-000001", nameEn: "x" } });
  assert.equal((await measureSeeded(maker)).items, 1);
});

test("the command: needs a target, refuses bad options before any request, stock documents need the approver; no secret in the report", async () => {
  const stub = createStubApi({ password: PW, extraPasswords: [APW] }); const before = stub.state.requests.length;
  await assert.rejects(() => run(stub, {}), (e) => e.code === "bad_argument");
  await assert.rejects(() => run(stub, { items: "5", concurrency: "99" }), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, before);
  const r = await run(stub, { items: "4", parties: "3", journals: "3", "stock-docs": "4", concurrency: "2" });
  assert.equal(r.report.verdict, null); assert.equal(r.report.seeding.after.stockDocs, 4); assert.ok(r.report.invariants.every((i) => i.ok));
  const text = JSON.stringify(r.report) + r.markdown; for (const s of [PW, APW, LOGIN]) assert.ok(!text.includes(s));
  assert.ok(r.report.notVerified.some((l) => l.includes("invoices")));
  const noApprover = { ...ENV }; delete noApprover.HASM_LT_APPROVER_LOGIN; delete noApprover.HASM_LT_APPROVER_PASSWORD;
  await assert.rejects(() => run(createStubApi({ password: PW }), { "stock-docs": "3", items: "3" }, noApprover), (e) => /approver/.test(e.message));
});

test("marker records a timestamp only; an unknown kind or a long note is refused; the safety gate applies", async () => {
  const stub = createStubApi({ password: PW }); const before = stub.state.requests.filter((q) => q.method !== "GET").length;
  const r = await execute({ command: "marker", a: { ...base, kind: "O2", note: "restart api" }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} });
  assert.equal(r.report.marker.kind, "O2"); assert.equal(r.report.marker.atUtc, "2026-12-14T00:00:00.000Z");
  assert.equal(stub.state.requests.filter((q) => q.method !== "GET").length - before, 2);   // login + company selection only
  await assert.rejects(() => execute({ command: "marker", a: { ...base, kind: "O9" }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} }), (e) => e.code === "bad_argument");
  await assert.rejects(() => execute({ command: "marker", a: { ...base, kind: "O1", note: "x".repeat(121) }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: NOW, onLog: () => {} }), (e) => e.code === "bad_argument");
});
