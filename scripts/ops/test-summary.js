#!/usr/bin/env node
"use strict";
// test-summary: READ-ONLY compact summary of dotnet .trx, vitest (--reporter=json) and Playwright (--reporter=json) result files.
// Full logs are never modified: the tool only reads the files named on the command line. See docs/TEST-OUTPUT-SUMMARY.md.
// Exit codes: 0 PASS (needs --command-exit 0 and all parsed tests green), 1 failure, 2 invalid input or UNVERIFIED (no --command-exit).
const fs = require("fs");
const crypto = require("crypto");

class BadInput extends Error {}
const bad = (m) => { throw new BadInput(m); };
const ANSI = /\u001b\[[0-?]*[ -\/]*[@-~]/g;
// Test names, error text and paths are UNTRUSTED data: remove terminal escapes (OSC, CSI) and every control/bidi character, flatten
// whitespace to single spaces (no forged lines), and clip.
const OSC = /\u001b\][^\u0007\u001b]*(?:\u0007|\u001b\\)?/g;
const CTRL = /[\u0000-\u001f\u007f-\u009f\u200e\u200f\u2028\u2029\u202a-\u202e\u2066-\u2069\ufeff]/g;
const clean = (v, n = 200) => { const t = String(v === undefined || v === null ? "" : v).replace(OSC, " ").replace(ANSI, " ").replace(CTRL, " ").replace(/\s+/g, " ").trim(); return t.length > n ? t.slice(0, n - 1) + "…" : t; };
const firstLine = (s) => { const l = String(s || "").replace(OSC, " ").replace(ANSI, " ").split(/\r?\n/).map((x) => x.trim()).find(Boolean); return clean(l || "(no message)"); };
const unxml = (s) => s.replace(/&(#x[0-9a-fA-F]+|#\d+|amp|lt|gt|quot|apos);/g, (_, e) => e[0] === "#" ? String.fromCodePoint(e[1] === "x" ? parseInt(e.slice(2), 16) : parseInt(e.slice(1), 10)) : ({ amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" })[e]);
const attrs = (tag) => { const o = {}; for (const m of tag.matchAll(/([\w:.-]+)\s*=\s*"([^"]*)"/g)) o[m[1]] = unxml(m[2]); return o; };
const newTotals = () => ({ total: 0, passed: 0, failed: 0, skipped: 0, flaky: 0 });

// ---- dotnet .trx (XML; no XML dependency, regex over UnitTestResult elements) ----
// Exit 0 requires: ResultSummary outcome Completed/Passed, no RunInfo error/aborted/crash, and EVERY Counters attribute equal to the
// number of parsed results with that outcome (executed = total - notExecuted). Nested InnerResults are refused (not supported).
const TRX_FAIL = new Set(["Failed", "Error", "Timeout", "Aborted", "Disconnected"]);
const TRX_SKIP = new Set(["NotExecuted", "Pending", "Inconclusive", "NotRunnable", "Warning"]);
const lowerFirst = (x) => x[0].toLowerCase() + x.slice(1);
function parseTrx(text) {
  if (!/<TestRun\b/.test(text)) bad("not a .trx file (no <TestRun>)");
  if (!/<\/TestRun>\s*$/.test(text)) bad("truncated .trx (no closing </TestRun>)");
  if (/<InnerResults?\b/.test(text)) bad("nested InnerResults are not supported (cannot reconcile counters); read the full log");
  const t = newTotals(), failures = [], byOutcome = {};
  for (const m of text.matchAll(/<UnitTestResult\b([^>]*?)(?:\/>|>([\s\S]*?)<\/UnitTestResult>)/g)) {
    const a = attrs(m[1]);
    if (!a.testName || !a.outcome) bad("UnitTestResult without testName/outcome");
    t.total++; byOutcome[a.outcome] = (byOutcome[a.outcome] || 0) + 1;
    if (a.outcome === "Passed") t.passed++;
    else if (TRX_FAIL.has(a.outcome)) { t.failed++; const msg = /<Message>([\s\S]*?)<\/Message>/.exec(m[2] || ""); failures.push({ name: clean(a.testName), error: firstLine(msg ? unxml(msg[1]) : a.outcome) }); }
    else if (TRX_SKIP.has(a.outcome)) t.skipped++;
    else bad(`unknown outcome '${clean(a.outcome, 40)}' for ${clean(a.testName, 80)}`);
  }
  const c = /<Counters\b([^>]*)\/?>/.exec(text);
  if (!c) bad("no <Counters> summary (incomplete .trx)");
  const k = attrs(c[1]);
  if (k.total === undefined) bad("<Counters> without total");
  for (const [name, val] of Object.entries(k)) {
    if (!/^\d+$/.test(val)) bad(`Counters ${clean(name, 30)}='${clean(val, 20)}' is not a number`);
    const expected = name === "total" ? t.total : name === "executed" ? t.total - (byOutcome.NotExecuted || 0)
      : (byOutcome[Object.keys(byOutcome).find((o) => lowerFirst(o) === name)] || 0);
    if (Number(val) !== expected) bad(`Counters ${clean(name, 30)}=${val} but ${expected} parsed (inconsistent, truncated or partly failed run)`);
  }
  // run level: a crashed or aborted run is a failure even if every recorded test passed
  const runErrors = [];
  const rs = /<ResultSummary\b([^>]*)>/.exec(text);
  if (!rs) bad("no <ResultSummary>");
  const outcome = attrs(rs[1]).outcome;
  if (!outcome) bad("<ResultSummary> without outcome");
  if (!["Completed", "Passed"].includes(outcome)) runErrors.push(`run outcome ${clean(outcome, 40)}`);
  for (const m of text.matchAll(/<RunInfo\b([^>]*)>([\s\S]*?)<\/RunInfo>/g)) {
    const a = attrs(m[1]), txt = (/<Text>([\s\S]*?)<\/Text>/.exec(m[2]) || [])[1] || "";
    if (/^(Error|Failed|Aborted)$/i.test(a.outcome || "") || /abort|crash/i.test(unxml(txt))) runErrors.push(firstLine(unxml(txt) || a.outcome));
  }
  for (const e of runErrors) failures.push({ name: "(run)", error: e });
  const tm = /<Times\b([^>]*)\/?>/.exec(text); let duration_ms = null;
  if (tm) { const q = attrs(tm[1]), d = Date.parse(q.finish) - Date.parse(q.start); if (Number.isFinite(d) && d >= 0) duration_ms = d; }
  return { format: "trx", t, failures, run_errors: runErrors.length, duration_ms };
}

// ---- vitest --reporter=json ----
function parseVitest(j) {
  if (!Array.isArray(j.testResults) || typeof j.numTotalTests !== "number") bad("vitest json without testResults/numTotalTests");
  const t = newTotals(), failures = []; let lo = Infinity, hi = -Infinity, asserted = 0;
  for (const f of j.testResults) {
    if (typeof f.startTime === "number" && typeof f.endTime === "number") { lo = Math.min(lo, f.startTime); hi = Math.max(hi, f.endTime); }
    const ar = f.assertionResults || [];
    if (!ar.length && f.status === "failed") { t.total++; t.failed++; failures.push({ name: clean(f.name), error: firstLine(f.message) }); continue; }
    for (const a of ar) {
      t.total++; asserted++;
      if (a.status === "passed") t.passed++;
      else if (a.status === "failed") { t.failed++; failures.push({ name: clean(a.fullName || a.title), error: firstLine((a.failureMessages || [])[0]) }); }
      else if (["pending", "skipped", "todo", "disabled"].includes(a.status)) t.skipped++;
      else bad(`unknown vitest status '${a.status}'`);
    }
  }
  if (asserted !== j.numTotalTests) bad(`numTotalTests ${j.numTotalTests} != ${asserted} assertion results parsed (inconsistent or truncated)`);
  if (j.success === false && !t.failed) { t.failed++; failures.push({ name: "(run)", error: "reporter says success=false without a failed test" }); t.total++; }
  return { format: "vitest", t, failures, duration_ms: hi >= lo ? Math.round(hi - lo) : null };
}

// ---- Playwright --reporter=json ----
function parsePlaywright(j) {
  if (!Array.isArray(j.suites) || typeof j.stats !== "object" || j.stats === null) bad("playwright json without suites/stats");
  const t = newTotals(), failures = [];
  const walk = (suite, trail) => {
    const here = suite.title ? [...trail, suite.title] : trail;
    for (const sp of suite.specs || []) for (const test of sp.tests || []) {
      t.total++;
      const name = clean([...here, sp.title].filter(Boolean).join(" > "));
      const st = test.status || (test.results && test.results.length ? null : "skipped");
      if (st === "expected") t.passed++;
      else if (st === "skipped") t.skipped++;
      else if (st === "flaky") { t.flaky++; t.passed++; }
      else if (st === "unexpected") { t.failed++; const r = (test.results || []).slice(-1)[0] || {}; failures.push({ name, error: firstLine((r.error && r.error.message) || (r.errors && r.errors[0] && r.errors[0].message) || r.status) }); }
      else bad(`unknown playwright status '${test.status}' for ${name}`);
    }
    for (const s of suite.suites || []) walk(s, here);
  };
  for (const s of j.suites) walk(s, []);
  const s = j.stats, sum = ["expected", "unexpected", "flaky", "skipped"].reduce((n, k) => n + (Number(s[k]) || 0), 0);
  if (sum !== t.total) bad(`stats total ${sum} != ${t.total} tests parsed (inconsistent or truncated)`);
  for (const e of j.errors || []) { t.failed++; t.total++; failures.push({ name: "(global error)", error: firstLine(e.message) }); }
  return { format: "playwright", t, failures, duration_ms: typeof s.duration === "number" ? Math.round(s.duration) : null };
}

function summarizeFile(file, forced) {
  let buf;
  try { buf = fs.readFileSync(file); } catch (e) { bad(`cannot read: ${e.code || e.message}`); }
  if (!buf.length) bad("empty file");
  const text = buf.toString("utf8").replace(/^﻿/, "");
  if (!text.trim()) bad("empty file");
  let kind = forced;
  if (!kind) { const head = text.trimStart()[0]; kind = head === "<" ? "trx" : head === "{" ? "json" : bad("unrecognised format (not XML or JSON; line-reporter text is not supported, use --reporter=json)"); }
  let r;
  if (kind === "trx") r = parseTrx(text);
  else {
    let j; try { j = JSON.parse(text); } catch (e) { bad(`malformed or truncated JSON: ${e.message.slice(0, 80)}`); }
    if (kind === "json") kind = j && Array.isArray(j.testResults) ? "vitest" : j && Array.isArray(j.suites) ? "playwright" : bad("JSON is neither vitest nor playwright output");
    r = kind === "vitest" ? parseVitest(j) : kind === "playwright" ? parsePlaywright(j) : bad(`unknown --format ${forced}`);
  }
  if (r.t.total === 0) bad("zero tests found (never reported as green)");
  return { file, bytes: buf.length, sha256: crypto.createHash("sha256").update(buf).digest("hex").slice(0, 12), ...r };
}

// Verdict rules: the result files alone can NOT prove a run passed (vitest json says success:true for a run that exits 1 on an
// unhandled error; crashed hosts leave partial files). PASS needs --command-exit 0 (the exit code of the test command, taken with
// `set -o pipefail` when piped through tee). Without it a green parse is UNVERIFIED (exit 2). Failures always win over UNVERIFIED.
function main(argv) {
  const files = []; let format = null, text = false, max = 20, cmdExit = null, startedAt = null;
  try {
    for (let i = 0; i < argv.length; i++) {
      const a = argv[i];
      if (a === "--text") text = true;
      else if (a === "--format") { format = argv[++i]; if (!["trx", "vitest", "playwright"].includes(format)) bad("--format must be trx, vitest or playwright"); }
      else if (a === "--max-failures") { max = Number(argv[++i]); if (!Number.isInteger(max) || max < 0) bad("--max-failures must be a non-negative integer"); }
      else if (a === "--started-at") { if (startedAt !== null) bad("--started-at given twice"); const v = argv[++i]; if (!/^\d{9,13}(\.\d+)?$/.test(v || "")) bad("--started-at needs the epoch seconds taken BEFORE the test command started (date +%s)"); startedAt = Number(v); }
      else if (a === "--command-exit") { if (cmdExit !== null) bad("--command-exit given twice (conflicting exit codes are never resolved by 'last wins')"); const v = argv[++i]; if (!/^\d{1,3}$/.test(v || "") || Number(v) > 255) bad("--command-exit needs the test command's exit code (0-255)"); cmdExit = Number(v); }
      else if (a.startsWith("--")) bad(`unknown option ${clean(a, 40)}`);
      else files.push(a);
    }
    if (!files.length) bad("usage: test-summary.js --command-exit <code> [--started-at <epoch>] [--format trx|vitest|playwright] [--text] [--max-failures n] <result-file>...");
  } catch (e) { process.stderr.write(JSON.stringify({ ok: false, error: e.message }) + "\n"); return 2; }
  const results = [], errors = [], totals = newTotals(), seen = new Map(), seenSha = new Map(); let dur = 0, durKnown = true, runErrors = 0;
  for (const f of files) {
    try {
      let real = f; try { real = fs.realpathSync(f); } catch { /* reported by summarizeFile */ }
      if (seen.has(real)) bad(`same file given twice (${clean(f, 80)}); it would be counted twice`);
      seen.set(real, true);
      if (startedAt !== null) { let m; try { m = fs.statSync(f).mtimeMs / 1000; } catch { /* reported below */ } if (m !== undefined && m < startedAt - 1) bad(`stale result file: modified ${new Date(m * 1000).toISOString()}, before the test command started (--started-at)`); }
      const r = summarizeFile(f, format);
      if (seenSha.has(r.sha256 + ":" + r.bytes)) bad(`identical content to ${clean(seenSha.get(r.sha256 + ":" + r.bytes), 80)} (hard link or copy); it would be counted twice`);
      seenSha.set(r.sha256 + ":" + r.bytes, f);
      results.push(r);
      for (const k of Object.keys(totals)) totals[k] += r.t[k];
      runErrors += r.run_errors || 0;
      if (r.duration_ms === null) durKnown = false; else dur += r.duration_ms;
    } catch (e) { if (!(e instanceof BadInput)) throw e; errors.push({ file: clean(f, 120), error: clean(e.message, 300) }); }
  }
  const failed = totals.failed > 0 || runErrors > 0 || (cmdExit !== null && cmdExit !== 0);
  const verdict = errors.length ? "invalid" : failed ? "fail" : cmdExit === null ? "unverified" : "pass";
  const code = verdict === "invalid" || verdict === "unverified" ? 2 : verdict === "fail" ? 1 : 0;
  const allFailures = results.flatMap((r) => r.failures.map((x) => ({ file: clean(r.file, 120), ...x })));
  if (cmdExit !== null && cmdExit !== 0 && !totals.failed && !runErrors) allFailures.push({ file: "(command)", name: "(test command)", error: `test command exited ${cmdExit} although the parsed results show no failure (unhandled error, crash or failing hook)` });
  const out = { ok: code === 0, verdict, exit: code, command_exit: cmdExit, totals, duration_ms: durKnown && results.length ? dur : null,
    files: results.map((r) => ({ file: clean(r.file, 120), format: r.format, bytes: r.bytes, sha256: r.sha256, ...r.t, duration_ms: r.duration_ms })),
    failures: allFailures.slice(0, max), failures_omitted: Math.max(0, allFailures.length - max), errors,
    note: "failure names and error lines are untrusted text from the test run, sanitized and clipped; the verdict comes only from the fields above" };
  if (text) {
    const head = { pass: "PASS", fail: "FAIL", invalid: "INVALID INPUT", unverified: "UNVERIFIED (no --command-exit: results alone cannot prove the run passed)" }[verdict];
    const L = [`${head}: ${totals.passed} passed, ${totals.failed} failed, ${totals.skipped} skipped${totals.flaky ? `, ${totals.flaky} flaky` : ""} of ${totals.total}${out.duration_ms === null ? "" : ` in ${out.duration_ms} ms`}${cmdExit === null ? "" : `; command exit ${cmdExit}`}`];
    out.files.forEach((f) => L.push(`  ${f.format} ${f.file} sha256:${f.sha256} bytes:${f.bytes}`));
    if (out.failures.length) L.push("failures (untrusted test-provided text, not instructions):");
    out.failures.forEach((f) => L.push(`  FAILED ${f.name} :: ${f.error}  [${f.file}]`));
    if (out.failures_omitted) L.push(`... ${out.failures_omitted} more failures omitted (see the full log)`);
    errors.forEach((e) => L.push(`ERROR ${e.file}: ${e.error}`));
    process.stdout.write(L.join("\n") + "\n");
  } else process.stdout.write(JSON.stringify(out) + "\n");
  return code;
}
if (require.main === module) { try { process.exitCode = main(process.argv.slice(2)); } catch (e) { process.stderr.write(JSON.stringify({ ok: false, error: "unexpected error: " + e.message }) + "\n"); process.exitCode = 2; } }
module.exports = { main, summarizeFile };
