"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");

const CLI = path.resolve(__dirname, "..", "test-summary.js");
const dir = fs.mkdtempSync(path.join(os.tmpdir(), "ts-"));
test.after(() => fs.rmSync(dir, { recursive: true, force: true }));
const put = (name, content) => { const f = path.join(dir, name); fs.writeFileSync(f, content); return f; };
const run = (...args) => { const r = spawnSync(process.execPath, [CLI, ...args], { encoding: "utf8" }); let json = null; try { json = JSON.parse(r.stdout || r.stderr); } catch { /* text */ } return { code: r.status, out: r.stdout, err: r.stderr, json }; };

const trx = (results, counters = null, close = true) => `<?xml version="1.0" encoding="UTF-8"?>
<TestRun id="1" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="2026-12-04T10:00:00.0Z" start="2026-12-04T10:00:01.0Z" finish="2026-12-04T10:00:04.5Z" />
  <Results>
${results.map(([n, o, msg]) => msg ? `    <UnitTestResult testName="${n}" outcome="${o}" duration="00:00:00.1"><Output><ErrorInfo><Message>${msg}</Message></ErrorInfo></Output></UnitTestResult>` : `    <UnitTestResult testName="${n}" outcome="${o}" duration="00:00:00.1" />`).join("\n")}
  </Results>
  <ResultSummary outcome="Completed">${counters === null ? `<Counters total="${results.length}" executed="${results.length}" passed="0" failed="0" />` : counters}</ResultSummary>
${close ? "</TestRun>" : ""}`;

const vitest = (over = {}) => JSON.stringify({ numTotalTests: 3, numPassedTests: 2, numFailedTests: 1, success: false, testResults: [
  { name: "/a.test.ts", status: "failed", startTime: 1000, endTime: 1500, assertionResults: [
    { fullName: "a works", status: "passed", failureMessages: [] },
    { fullName: "a breaks", status: "failed", failureMessages: ["\u001b[31mAssertionError: expected 1 to be 2\u001b[39m\n at x"] },
    { fullName: "a todo", status: "pending", failureMessages: [] }] }], ...over });

const pw = (over = {}) => JSON.stringify({ stats: { expected: 1, unexpected: 1, flaky: 1, skipped: 1, duration: 4321 }, errors: [], suites: [
  { title: "a.spec.ts", specs: [{ title: "ok", tests: [{ status: "expected", results: [{ status: "passed" }] }] }, { title: "bad", tests: [{ status: "unexpected", results: [{ status: "failed", error: { message: "Timeout 5000ms exceeded\ncall log" } }] }] }],
    suites: [{ title: "inner", specs: [{ title: "flk", tests: [{ status: "flaky", results: [] }] }, { title: "skp", tests: [{ status: "skipped", results: [] }] }] }] }], ...over });

test("trx: totals, failure name and first error line, duration, exit 1", () => {
  const f = put("a.trx", trx([["T.Ok", "Passed"], ["T.Bad", "Failed", "Assert.Equal() Failure &amp; more\nline2"], ["T.Skip", "NotExecuted"]]));
  const r = run(f);
  assert.equal(r.code, 1);
  assert.equal(r.json.ok, false);
  assert.deepEqual([r.json.totals.total, r.json.totals.passed, r.json.totals.failed, r.json.totals.skipped], [3, 1, 1, 1]);
  assert.deepEqual(r.json.failures[0], { file: f, name: "T.Bad", error: "Assert.Equal() Failure & more" });
  assert.equal(r.json.duration_ms, 3500);
});

test("trx: all green exits 0; text mode", () => {
  const f = put("g.trx", trx([["A", "Passed"], ["B", "Passed"]]));
  assert.equal(run(f).code, 0);
  assert.match(run("--text", f).out, /^PASS: 2 passed, 0 failed/);
});

test("trx fail closed: truncated, counters mismatch, no counters, unknown outcome, empty results", () => {
  assert.equal(run(put("t1.trx", trx([["A", "Passed"]], null, false))).code, 2);
  assert.match(run(put("t2.trx", trx([["A", "Passed"]], '<Counters total="5" />'))).json.errors[0].error, /Counters total 5/);
  assert.equal(run(put("t3.trx", trx([["A", "Passed"]], " "))).code, 2);
  assert.equal(run(put("t4.trx", trx([["A", "Weird"]]))).code, 2);
  assert.match(run(put("t5.trx", trx([]))).json.errors[0].error, /zero tests/);
});

test("vitest json: failures, skipped, ANSI stripped, duration, exit 1", () => {
  const r = run(put("v.json", vitest()));
  assert.equal(r.code, 1);
  assert.deepEqual([r.json.totals.total, r.json.totals.passed, r.json.totals.failed, r.json.totals.skipped], [3, 1, 1, 1]);
  assert.equal(r.json.failures[0].error, "AssertionError: expected 1 to be 2");
  assert.equal(r.json.duration_ms, 500);
  assert.equal(run("--format", "vitest", put("v2.json", vitest())).code, 1);
});

test("vitest fail closed: count mismatch, file-level failure counted, green only with real tests", () => {
  assert.equal(run(put("v3.json", vitest({ numTotalTests: 9 }))).code, 2);
  const green = JSON.stringify({ numTotalTests: 1, success: true, testResults: [{ name: "x", status: "passed", assertionResults: [{ fullName: "ok", status: "passed" }] }] });
  assert.equal(run(put("v4.json", green)).code, 0);
  const crash = JSON.stringify({ numTotalTests: 0, success: false, testResults: [{ name: "/broken.ts", status: "failed", message: "Failed to import x", assertionResults: [] }] });
  const r = run(put("v5.json", crash));
  assert.equal(r.code, 1);
  assert.equal(r.json.failures[0].error, "Failed to import x");
  assert.equal(run(put("v6.json", JSON.stringify({ numTotalTests: 0, success: true, testResults: [] }))).code, 2);
});

test("playwright json: expected/unexpected/flaky/skipped, nested suites, exit 1", () => {
  const r = run(put("p.json", pw()));
  assert.equal(r.code, 1);
  assert.deepEqual([r.json.totals.total, r.json.totals.failed, r.json.totals.flaky, r.json.totals.skipped], [4, 1, 1, 1]);
  assert.equal(r.json.failures[0].name, "a.spec.ts > bad");
  assert.equal(r.json.failures[0].error, "Timeout 5000ms exceeded");
  assert.equal(r.json.duration_ms, 4321);
});

test("playwright: all green, flaky only passes; stats mismatch and global errors", () => {
  const green = JSON.stringify({ stats: { expected: 1, unexpected: 0, flaky: 0, skipped: 0, duration: 10 }, errors: [], suites: [{ title: "s", specs: [{ title: "t", tests: [{ status: "expected", results: [] }] }] }] });
  assert.equal(run(put("p2.json", green)).code, 0);
  assert.equal(run(put("p3.json", pw({ stats: { expected: 9, unexpected: 0, flaky: 0, skipped: 0, duration: 1 } }))).code, 2);
  const g = JSON.parse(green); g.errors = [{ message: "globalSetup failed" }];
  const r = run(put("p4.json", JSON.stringify(g)));
  assert.equal(r.code, 1);
  assert.equal(r.json.failures[0].error, "globalSetup failed");
});

test("fail closed: missing, empty, whitespace, truncated JSON, line-reporter text, unknown JSON", () => {
  assert.equal(run(path.join(dir, "nope.trx")).code, 2);
  assert.equal(run(put("e.json", "")).code, 2);
  assert.equal(run(put("w.json", "  \n")).code, 2);
  assert.match(run(put("tr.json", pw().slice(0, 100))).json.errors[0].error, /truncated JSON/);
  assert.equal(run(put("line.txt", "  1 passed (2s)\n")).code, 2);
  assert.equal(run(put("o.json", "{}")).code, 2);
  assert.equal(run().code, 2);
  assert.equal(run("--bogus", "x").code, 2);
});

test("several files: worst code wins; one bad input never hides behind a green one", () => {
  const g = put("m1.trx", trx([["A", "Passed"]]));
  const f = put("m2.json", vitest());
  assert.equal(run(g, f).code, 1);
  assert.equal(run(g, path.join(dir, "missing.json")).code, 2);
  assert.equal(run(g, g).json.totals.total, 2);
});

test("--max-failures caps the list and says how many were omitted; inputs are never modified", () => {
  const many = trx(Array.from({ length: 5 }, (_, i) => [`T${i}`, "Failed", "boom"]));
  const f = put("many.trx", many);
  const r = run("--max-failures", "2", f);
  assert.equal(r.json.failures.length, 2);
  assert.equal(r.json.failures_omitted, 3);
  assert.equal(fs.readFileSync(f, "utf8"), many);
});
