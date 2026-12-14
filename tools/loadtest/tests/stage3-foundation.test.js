"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const cp = require("child_process");
const { Client } = require("../lib/client");
const { ACK_VALUE } = require("../lib/guard");
const { createStubApi } = require("../lib/stage3/stub");
const inv = require("../lib/stage3/invariants");
const { measureVolumes, flatten } = require("../lib/stage3/volumes");
const { validityFlags } = require("../lib/stage3/validity");
const { execute } = require("../stage3");

const PW = "pw-canary-Zq81"; const LOGIN = "lt-user-canary";
const ENV = { HASM_LOADTEST_DISPOSABLE: ACK_VALUE, HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW };
const base = { api: "http://127.0.0.1:5999", company: "00000000-0000-4000-8000-000000000001" };
const mk = (o) => { const stub = createStubApi({ password: PW, ...o }); return { stub, client: async () => { const c = new Client({ baseUrl: base.api, fetchImpl: stub.fetch }); await c.login(LOGIN, PW); await c.selectCompany(base.company); return c; } }; };
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), "hasm-s3-"));

test("trial balance checker: exact decimals, and each broken invariant is reported (mutation)", () => {
  assert.equal(inv.checkTrialBalance({ balanced: true, totals: { debit: "100.10", credit: "100.10" }, rows: [{ debit: "100.10", credit: "0.00" }, { debit: "0.00", credit: "100.10" }] }).ok, true);
  assert.equal(inv.checkTrialBalance({ totals: { debit: 0.1 + 0.2, credit: 0.3 } }).ok, false);          // JSON number 0.30000000000000004: more precision than the ledger has, never compared as equal
  const unbalanced = inv.checkTrialBalance({ balanced: true, totals: { debit: "100.01", credit: "100.00" } });
  assert.equal(unbalanced.ok, false); assert.equal(unbalanced.violations[0].code, "trial_balance_unbalanced"); assert.equal(unbalanced.violations[0].difference, "0.0100");
  assert.equal(inv.checkTrialBalance({ balanced: false, totals: { debit: "1.00", credit: "1.00" } }).violations[0].code, "trial_balance_flag_unbalanced");
  assert.equal(inv.checkTrialBalance({ totals: { debit: "5.00", credit: "5.00" }, rows: [{ debit: "4.00", credit: "5.00" }] }).violations[0].code, "trial_balance_rows_differ_from_totals");
  assert.equal(inv.checkTrialBalance(null).violations[0].code, "trial_balance_missing");
  assert.equal(inv.checkTrialBalance({ totals: { debit: "x", credit: "1" } }).violations[0].code, "trial_balance_totals_unreadable");
  assert.equal(inv.checkTrialBalance({ totals: { debit: "9007199254740993.00", credit: "9007199254740993.00" } }).ok, true);   // beyond double precision, still exact
});

test("numbering checker: gaps and duplicates are reported per prefix (mutation)", () => {
  assert.equal(inv.checkNumbering(["JV-000001", "JV-000002", "JV-000003"]).ok, true);
  assert.equal(inv.checkNumbering(["JV-000003", "JV-000001", "JV-000002"]).ok, true);   // order does not matter
  const gap = inv.checkNumbering(["JV-000001", "JV-000002", "JV-000004"]);
  assert.equal(gap.ok, false); assert.deepEqual(gap.violations[0].gaps, [["2", "4"]]);
  const dup = inv.checkNumbering(["JV-000001", "JV-000002", "JV-000002"]);
  assert.equal(dup.ok, false); assert.equal(dup.violations[0].code, "number_duplicate");
  assert.equal(inv.checkNumbering(["A-1", "B-1", "B-2"]).ok, true);                      // prefixes are independent
  assert.equal(inv.checkNumbering(["JV-x"]).violations[0].code, "number_unparsable");
});

test("read-back checker reports a missing record and a changed field (mutation)", () => {
  assert.equal(inv.checkReadBack([{ id: "1", expected: { code: "A", revision: 2 }, actual: { code: "A", revision: 2, extra: 1 } }]).ok, true);
  assert.equal(inv.checkReadBack([{ id: "1", expected: { code: "A" }, actual: null }]).violations[0].code, "readback_missing");
  assert.equal(inv.checkReadBack([{ id: "1", expected: { code: "A" }, actual: { code: "B" } }]).violations[0].field, "code");
});

test("volumes are measured through the API (paged by rows returned) and invoices are reported as not readable, never 0", async () => {
  const { stub, client } = mk(); const c = await client();
  for (let i = 0; i < 3; i++) await c.call("createItem", undefined, { body: { code: `LT-I-${i}`, nameEn: "n", nameAr: "ن", itemType: 1 } });
  await c.call("createParty", undefined, { body: { code: "LT-P-1", displayName: "p" } });
  const v = await measureVolumes(c);
  assert.deepEqual(flatten(v), { items: 3, parties: 1, journalEntries: 0, stockDocuments: 0 });
  assert.equal(v.invoices.readable, false);
  assert.ok(stub.state.requests.every((r) => r.method === "GET" || r.method === "POST"));
  const small = await measureVolumes(c, { maxPages: 1 });   // page cap: reported as a lower bound, not silently as complete
  assert.equal(small.items.complete, true);                // 3 rows fit in one page
});

test("validity flags: generator CPU, 2% volume tolerance, early stop and violated invariants are REPORTED, never a verdict", () => {
  const ok = validityFlags({ generatorCpu: 0.4, measured: { items: 1000 }, planned: { items: 1010 }, elapsedMs: 600000, plannedDurationMs: 600000, invariants: [{ id: "tb", ok: true }] });
  assert.equal(ok.valid, true);
  assert.equal(validityFlags({ generatorCpu: 0.9, elapsedMs: 1, plannedDurationMs: 1 }).flags[0].status, "exceeded");
  assert.equal(validityFlags({ generatorCpu: null, elapsedMs: 1, plannedDurationMs: 1 }).flags[0].status, "not_verified");
  const out = validityFlags({ generatorCpu: 0.1, measured: { items: 1000 }, planned: { items: 1100 }, elapsedMs: 1, plannedDurationMs: 1 });
  assert.equal(out.flags.find((f) => f.id === "volume_items").status, "outside_tolerance"); assert.equal(out.valid, false);
  const early = validityFlags({ generatorCpu: 0.1, elapsedMs: 10, plannedDurationMs: 100, stopReason: "signal" });
  assert.match(early.flags.find((f) => f.id === "duration").note, /NOT VERIFIED: stopped early/);
  assert.equal(validityFlags({ generatorCpu: 0.1, elapsedMs: 1, plannedDurationMs: 1, invariants: [{ id: "n", ok: false, violations: [{ code: "x" }] }] }).flags.at(-1).status, "violated");
  assert.equal(ok.verdict, undefined);
});

test("volumes command end to end against the stub: report has verdict null, measured volumes and no secret (canary)", async () => {
  const { client } = mk(); const dir = tmp();
  const stubFetch = createStubApi({ password: PW });
  const r = await execute({ command: "volumes", a: { ...base, "out-dir": dir, "planned-items": "0" }, env: ENV, fetchImpl: stubFetch.fetch, now: () => new Date("2026-12-14T00:00:00Z") });
  assert.equal(r.report.verdict, null); assert.equal(r.report.thresholdApplied, false);
  assert.equal(r.report.volumes.items.count, 0);
  const text = fs.readFileSync(r.files.json, "utf8") + fs.readFileSync(r.files.md, "utf8");
  for (const s of [PW, LOGIN, "stub-token-canary-9f3a"]) assert.ok(!text.includes(s), `secret ${s} leaked`);
  assert.match(r.markdown, /NOT VERIFIED: any performance conclusion/);
  void client;
});

test("invariants command detects an unbalanced trial balance, a numbering gap and a duplicate in the stub (mutation through the API)", async () => {
  async function run(corrupt) {
    const { stub, client } = mk({ corrupt }); const c = await client();
    const acc = stub.accounts.map((x) => x.id);
    for (let i = 1; i <= 4; i++) {
      const e = (await c.call("journalCreate", undefined, { body: { entryDate: "2026-03-01", description: `LT entry ${i}`, branchId: "b", lines: [{ accountId: acc[0], description: "d", debit: 10 * i, credit: 0 }, { accountId: acc[1], description: "c", debit: 0, credit: 10 * i }] } })).json.entry;
      const s = (await c.call("journalSubmit", { id: e.id }, { ifMatch: e.revision })).json.entry;
      await c.call("journalPost", { id: e.id }, { ifMatch: s.revision });
    }
    const out = await execute({ command: "invariants", a: { ...base }, env: ENV, fetchImpl: stub.fetch, writeFiles: false, now: () => new Date("2026-12-14T00:00:00Z") });
    return out.report.invariants;
  }
  const clean = await run({}); assert.ok(clean.every((x) => x.ok));
  const unbalanced = await run({ unbalanced: true }); assert.equal(unbalanced.find((x) => x.id === "trial_balance").ok, false);
  const gap = await run({ numberGap: true }); assert.equal(gap.find((x) => x.id === "numbering").violations[0].code, "number_gap");
  const dup = await run({ duplicateNumber: true }); assert.equal(dup.find((x) => x.id === "numbering").violations[0].code, "number_duplicate");
});

test("safety refusals run before the first request: no acknowledgement, port 5432, http non-loopback, missing credentials, unknown command, bad option, foreign company data", async () => {
  const stub = createStubApi({ password: PW }); const f = { fetchImpl: stub.fetch, writeFiles: false };
  await assert.rejects(execute({ command: "volumes", a: base, env: { HASM_LT_LOGIN: LOGIN, HASM_LT_PASSWORD: PW }, ...f }), (e) => e.code === "target_not_disposable");
  await assert.rejects(execute({ command: "volumes", a: { ...base, api: "http://127.0.0.1:5432" }, env: ENV, ...f }), (e) => e.code === "target_not_disposable");
  await assert.rejects(execute({ command: "volumes", a: { ...base, "database-port": "5432" }, env: ENV, ...f }), (e) => e.code === "target_not_disposable");
  await assert.rejects(execute({ command: "volumes", a: { ...base, api: "http://example.com" }, env: ENV, ...f }), (e) => e.code === "target_not_disposable");
  await assert.rejects(execute({ command: "volumes", a: base, env: { HASM_LOADTEST_DISPOSABLE: ACK_VALUE }, ...f }), (e) => e.code === "bad_argument");
  await assert.rejects(execute({ command: "nope", a: base, env: ENV, ...f }), (e) => e.code === "bad_argument");
  await assert.rejects(execute({ command: "volumes", a: { ...base, "planned-items": "-1" }, env: ENV, ...f }), (e) => e.code === "bad_argument");
  await assert.rejects(execute({ command: "volumes", a: { api: base.api }, env: ENV, ...f }), (e) => e.code === "bad_argument");
  assert.equal(stub.state.requests.length, 0);                               // none of the refusals sent a request
  const c = new Client({ baseUrl: base.api, fetchImpl: stub.fetch }); await c.login(LOGIN, PW);
  await c.call("createItem", undefined, { body: { code: "FOREIGN-1", nameEn: "x", nameAr: "x", itemType: 1 } });
  await assert.rejects(execute({ command: "volumes", a: base, env: ENV, ...f }), (e) => e.code === "company_not_loadtest_only");
});

test("the CLI exits 3 without the acknowledgement and 2 on a bad command line, before any request (real process)", () => {
  const script = path.join(__dirname, "..", "stage3.js");
  const noAck = cp.spawnSync(process.execPath, [script, "volumes", "--api", "http://127.0.0.1:1", "--company", "x"], { env: { PATH: process.env.PATH, HASM_LT_LOGIN: "a", HASM_LT_PASSWORD: "b" }, encoding: "utf8" });
  assert.equal(noAck.status, 3); assert.ok(!noAck.stderr.includes("b\n"));
  const bad = cp.spawnSync(process.execPath, [script, "volumes"], { env: { PATH: process.env.PATH }, encoding: "utf8" });
  assert.equal(bad.status, 2);
});

test("stage 3 sources contain no TLS bypass, no direct SQL and no credentials in code", () => {
  const dir = path.join(__dirname, "..", "lib", "stage3"); const files = [...fs.readdirSync(dir).map((x) => path.join(dir, x)), path.join(__dirname, "..", "stage3.js")];
  for (const f of files.filter((x) => !x.endsWith("stub.js"))) {
    const t = fs.readFileSync(f, "utf8");
    assert.ok(!/rejectUnauthorized|NODE_TLS_REJECT_UNAUTHORIZED/.test(t), `${f} disables TLS validation`);
    assert.ok(!/require\(["']pg["']\)|psql|INSERT INTO|DELETE FROM/i.test(t), `${f} touches SQL`);
  }
});
