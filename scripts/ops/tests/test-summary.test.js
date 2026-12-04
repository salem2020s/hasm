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
const runRaw = (...args) => { const r = spawnSync(process.execPath, [CLI, ...args], { encoding: "utf8" }); let json = null; try { json = JSON.parse(r.stdout || r.stderr); } catch { /* text */ } return { code: r.status, out: r.stdout, err: r.stderr, json }; };
const run = (...args) => (args.includes("--command-exit") || args.length === 0 ? runRaw(...args) : runRaw("--command-exit", "0", ...args));

const counters_for = (results) => { const c = (o) => results.filter((r) => r[1] === o).length; return `<Counters total="${results.length}" executed="${results.length - c("NotExecuted")}" passed="${c("Passed")}" failed="${c("Failed")}" error="0" timeout="0" aborted="0" inconclusive="0" passedButRunAborted="0" notRunnable="0" notExecuted="${c("NotExecuted")}" disconnected="0" warning="0" completed="0" inProgress="0" pending="0" />`; };
const trx = (results, counters = null, close = true, extra = {}) => `<?xml version="1.0" encoding="UTF-8"?>
<TestRun id="1" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="2026-12-04T10:00:00.0Z" start="2026-12-04T10:00:01.0Z" finish="2026-12-04T10:00:04.5Z" />
  <Results>
${results.map(([n, o, msg]) => msg ? `    <UnitTestResult testName="${n}" outcome="${o}" duration="00:00:00.1"><Output><ErrorInfo><Message>${msg}</Message></ErrorInfo></Output></UnitTestResult>` : `    <UnitTestResult testName="${n}" outcome="${o}" duration="00:00:00.1" />`).join("\n")}
  </Results>
  <ResultSummary outcome="${extra.outcome || "Completed"}">${counters === null ? counters_for(results) : counters}${extra.runInfo || ""}</ResultSummary>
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
  assert.match(run(put("t2.trx", trx([["A", "Passed"]], '<Counters total="5" />'))).json.errors[0].error, /Counters total=5/);
  assert.equal(run(put("t3.trx", trx([["A", "Passed"]], " "))).code, 2);
  assert.equal(run(put("t7.trx", trx([["A", "Passed"], ["B", "Passed"]], counters_for([["A", "Passed"], ["B", "Failed"]]))) ).code, 2); // counters claim a failure the results do not show
  assert.equal(run(put("t8.trx", trx([["A", "Passed"]]).replace("<Results>", "<Results><InnerResults>"))).code, 2);
  assert.equal(run(put("t4.trx", trx([["A", "Weird"]]))).code, 2);
  assert.equal(run(put("t6.trx", trx([["A", "Passed"]], '<Counters passed="1" />'))).code, 2); // no total attribute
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
  assert.equal(run(g, g).code, 2); // the same file twice is refused, never counted twice
});

test("--max-failures caps the list and says how many were omitted; inputs are never modified", () => {
  const many = trx(Array.from({ length: 5 }, (_, i) => [`T${i}`, "Failed", "boom"]));
  const f = put("many.trx", many);
  const r = run("--max-failures", "2", f);
  assert.equal(r.json.failures.length, 2);
  assert.equal(r.json.failures_omitted, 3);
  assert.equal(fs.readFileSync(f, "utf8"), many);
});

test("H1 .trx: a crashed or failed RUN is never PASS even when every recorded test passed", () => {
  const green = [["A", "Passed"], ["B", "Passed"]];
  const crashed = trx(green, null, true, { outcome: "Failed", runInfo: '<RunInfos><RunInfo computerName="x" outcome="Error" timestamp="t"><Text>The test run was aborted. Test host process crashed</Text></RunInfo></RunInfos>' });
  for (const args of [[put("c1.trx", crashed)], ["--text", put("c2.trx", crashed)]]) { const r = run(...args); assert.equal(r.code, 1); }
  assert.match(run(put("c3.trx", crashed)).json.failures.map((f) => f.error).join(" "), /crashed/);
  // outcome Completed but a RunInfo error text, and outcome Aborted without RunInfo
  assert.equal(run(put("c4.trx", trx(green, null, true, { runInfo: '<RunInfos><RunInfo outcome="Information"><Text>Test host process crashed</Text></RunInfo></RunInfos>' }))).code, 1);
  assert.equal(run(put("c5.trx", trx(green, null, true, { outcome: "Aborted" }))).code, 1);
  // the reviewer's mutation: outcome Failed + a Failed result + failed counter
  assert.equal(run(put("c6.trx", trx([["A", "Passed"], ["B", "Failed", "x"]], null, true, { outcome: "Failed" }))).code, 1);
  assert.equal(run(put("c7.trx", trx(green))).code, 0);
});

test("H2 verdict needs --command-exit: no bare PASS from result files alone", () => {
  const g = put("h2.trx", trx([["A", "Passed"]]));
  const none = runRaw(g);
  assert.equal(none.code, 2);
  assert.equal(none.json.verdict, "unverified");
  assert.equal(none.json.ok, false);
  assert.match(runRaw("--text", g).out, /^UNVERIFIED/);
  assert.equal(runRaw("--command-exit", "0", g).json.verdict, "pass");
  const nz = runRaw("--command-exit", "1", g); // vitest-style: green json, command exited 1 (unhandled error)
  assert.equal(nz.code, 1);
  assert.equal(nz.json.verdict, "fail");
  assert.match(nz.json.failures[0].error, /exited 1/);
  assert.equal(runRaw("--command-exit", "x", g).code, 2);
  assert.equal(runRaw("--command-exit", "300", g).code, 2);
  // real failures are reported as failure (1) even without --command-exit
  assert.equal(runRaw(put("h2f.json", vitest())).code, 1);
  // vitest json that says success:true while the command failed
  const vgreen = put("h2v.json", JSON.stringify({ numTotalTests: 1, success: true, testResults: [{ name: "x", status: "passed", assertionResults: [{ fullName: "ok", status: "passed" }] }] }));
  assert.equal(runRaw("--command-exit", "1", vgreen).code, 1);
  assert.equal(runRaw(vgreen).code, 2);
});

test("M1 untrusted text: escapes, OSC, newlines, forged PASS lines and bidi are neutralised in JSON and text", () => {
  const evil = "fails \u001b]0;PWNED\u0007 name\nPASS: 999 passed\r\u202e x \u001b[31mred\u001b[0m";
  const j = JSON.stringify({ stats: { expected: 0, unexpected: 1, flaky: 0, skipped: 0, duration: 1 }, errors: [], suites: [{ title: "s", specs: [{ title: evil, tests: [{ status: "unexpected", results: [{ status: "failed", error: { message: "boom\u001b]8;;http://x\u0007link\nFAKE" } }] }] }] }] });
  const f = put("evil.json", j);
  for (const args of [[f], ["--text", f]]) {
    const r = run(...args);
    assert.equal(r.code, 1);
    assert.ok(!/[\u0000-\u0008\u000b-\u001f\u007f-\u009f\u202e]/.test(r.out), "no control characters in output");
    assert.ok(!/^PASS/m.test(r.out), "no forged PASS line");
    assert.equal(r.out.split("\n").filter((l) => /^(PASS|FAIL)/.test(l)).length, args.includes("--text") ? 1 : 0);
  }
  const t = run("--text", f).out;
  assert.match(t, /untrusted/);
  const long = put("long.json", j.replace("fails", "x".repeat(900)));
  assert.ok(run(long).json.failures[0].name.length <= 200);
});

test("worst code: failure plus invalid input gives 2; vitest success=false without a failed test is a failure", () => {
  assert.equal(run(put("w1.json", vitest()), path.join(dir, "missing.json")).code, 2);
  assert.equal(run(put("w2.json", vitest()), put("w3.json", "   \n")).code, 2);
  const sf = put("w4.json", JSON.stringify({ numTotalTests: 1, success: false, testResults: [{ name: "x", status: "passed", assertionResults: [{ fullName: "ok", status: "passed" }] }] }));
  const r = run(sf);
  assert.equal(r.code, 1);
  assert.match(r.json.failures[0].error, /success=false/);
  assert.equal(run(put("w5.trx", "  \n")).code, 2);
});

test("a REAL Playwright json (browserless run, retries 1) is summarized correctly", () => {
  const f = path.join(__dirname, "fixtures", "playwright-real.json");
  const r = run(f);
  assert.equal(r.code, 1);
  assert.deepEqual([r.json.totals.total, r.json.totals.passed, r.json.totals.failed, r.json.totals.skipped], [4, 1, 2, 1]);
  assert.deepEqual(r.json.failures.map((x) => x.name).sort(), ["a.spec.js > fails", "a.spec.js > flaky"]);
});

test("false-PASS guards: identical copies, repeated --command-exit, stale result files", () => {
  const a = put("d1.trx", trx([["A", "Passed"]]));
  const copy = put("d2.trx", fs.readFileSync(a, "utf8")); // different path, identical content
  const r = run(a, copy);
  assert.equal(r.code, 2);
  assert.match(r.json.errors[0].error, /identical content/);
  const hard = path.join(dir, "d3.trx"); fs.linkSync(a, hard);
  assert.equal(run(a, hard).code, 2); // hard link (also same realpath? no: different path, same content)
  // conflicting exit codes are never resolved by last-wins
  assert.equal(runRaw("--command-exit", "1", "--command-exit", "0", a).code, 2);
  assert.equal(runRaw("--command-exit", "0", "--command-exit", "0", a).code, 2);
  // stale file: mtime before --started-at is refused even with --command-exit 0
  const old = put("d4.trx", trx([["B", "Passed"]]));
  const past = (Date.now() - 3600 * 1000) / 1000;
  fs.utimesSync(old, past, past);
  const started = Math.floor(Date.now() / 1000);
  const st = run("--started-at", String(started), old);
  assert.equal(st.code, 2);
  assert.match(st.json.errors[0].error, /stale result file/);
  assert.equal(run("--started-at", String(started - 7200), old).code, 0); // not stale relative to an earlier start
  const fresh = put("d5.trx", trx([["C", "Passed"]]));
  assert.equal(run("--started-at", String(started - 5), fresh).code, 0);
  assert.equal(run("--started-at", "abc", fresh).code, 2);
  assert.equal(run("--started-at", String(started), "--started-at", String(started), fresh).code, 2);
});
