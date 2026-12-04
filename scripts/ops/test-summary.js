#!/usr/bin/env node
"use strict";
// test-summary: READ-ONLY compact summary of dotnet .trx, vitest (--reporter=json) and Playwright (--reporter=json) result files.
// Full logs are never modified: the tool only reads the files named on the command line. See docs/TEST-OUTPUT-SUMMARY.md.
// Exit codes: 0 all tests passed (at least one executed), 1 at least one failure, 2 missing/empty/truncated/malformed/inconsistent input
// or zero tests (fail closed: never "green" from nothing). The worst code over all files wins.
const fs = require("fs");
const crypto = require("crypto");

class BadInput extends Error {}
const bad = (m) => { throw new BadInput(m); };
const ANSI = /\u001b\[[0-9;]*[A-Za-z]/g;
const firstLine = (s) => { const l = String(s || "").replace(ANSI, "").split(/\r?\n/).map((x) => x.trim()).find(Boolean) || "(no message)"; return l.length > 200 ? l.slice(0, 199) + "…" : l; };
const unxml = (s) => s.replace(/&(#x[0-9a-fA-F]+|#\d+|amp|lt|gt|quot|apos);/g, (_, e) => e[0] === "#" ? String.fromCodePoint(e[1] === "x" ? parseInt(e.slice(2), 16) : parseInt(e.slice(1), 10)) : ({ amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" })[e]);
const attrs = (tag) => { const o = {}; for (const m of tag.matchAll(/([\w:.-]+)\s*=\s*"([^"]*)"/g)) o[m[1]] = unxml(m[2]); return o; };
const newTotals = () => ({ total: 0, passed: 0, failed: 0, skipped: 0, flaky: 0 });

// ---- dotnet .trx (XML; no XML dependency, regex over UnitTestResult elements) ----
const TRX_FAIL = new Set(["Failed", "Error", "Timeout", "Aborted", "Disconnected"]);
const TRX_SKIP = new Set(["NotExecuted", "Pending", "Inconclusive", "NotRunnable", "Warning"]);
function parseTrx(text) {
  if (!/<TestRun\b/.test(text)) bad("not a .trx file (no <TestRun>)");
  if (!/<\/TestRun>\s*$/.test(text)) bad("truncated .trx (no closing </TestRun>)");
  const t = newTotals(), failures = [];
  for (const m of text.matchAll(/<UnitTestResult\b([^>]*?)(?:\/>|>([\s\S]*?)<\/UnitTestResult>)/g)) {
    const a = attrs(m[1]);
    if (!a.testName || !a.outcome) bad("UnitTestResult without testName/outcome");
    t.total++;
    if (a.outcome === "Passed") t.passed++;
    else if (TRX_FAIL.has(a.outcome)) { t.failed++; const msg = /<Message>([\s\S]*?)<\/Message>/.exec(m[2] || ""); failures.push({ name: a.testName, error: firstLine(msg ? unxml(msg[1]) : a.outcome) }); }
    else if (TRX_SKIP.has(a.outcome)) t.skipped++;
    else bad(`unknown outcome '${a.outcome}' for ${a.testName}`);
  }
  const c = /<Counters\b([^>]*)\/?>/.exec(text);
  if (c) { const k = attrs(c[1]); if (k.total !== undefined && Number(k.total) !== t.total) bad(`Counters total ${k.total} != ${t.total} results parsed (inconsistent or truncated)`); }
  else bad("no <Counters> summary (incomplete .trx)");
  const tm = /<Times\b([^>]*)\/?>/.exec(text); let duration_ms = null;
  if (tm) { const k = attrs(tm[1]), d = Date.parse(k.finish) - Date.parse(k.start); if (Number.isFinite(d) && d >= 0) duration_ms = d; }
  return { format: "trx", t, failures, duration_ms };
}

// ---- vitest --reporter=json ----
function parseVitest(j) {
  if (!Array.isArray(j.testResults) || typeof j.numTotalTests !== "number") bad("vitest json without testResults/numTotalTests");
  const t = newTotals(), failures = []; let lo = Infinity, hi = -Infinity, asserted = 0;
  for (const f of j.testResults) {
    if (typeof f.startTime === "number" && typeof f.endTime === "number") { lo = Math.min(lo, f.startTime); hi = Math.max(hi, f.endTime); }
    const ar = f.assertionResults || [];
    if (!ar.length && f.status === "failed") { t.total++; t.failed++; failures.push({ name: f.name, error: firstLine(f.message) }); continue; }
    for (const a of ar) {
      t.total++; asserted++;
      if (a.status === "passed") t.passed++;
      else if (a.status === "failed") { t.failed++; failures.push({ name: a.fullName || a.title, error: firstLine((a.failureMessages || [])[0]) }); }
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
      const name = [...here, sp.title].filter(Boolean).join(" > ");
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

function main(argv) {
  const files = []; let format = null, text = false, max = 20;
  try {
    for (let i = 0; i < argv.length; i++) {
      const a = argv[i];
      if (a === "--text") text = true;
      else if (a === "--format") { format = argv[++i]; if (!["trx", "vitest", "playwright"].includes(format)) bad("--format must be trx, vitest or playwright"); }
      else if (a === "--max-failures") { max = Number(argv[++i]); if (!Number.isInteger(max) || max < 0) bad("--max-failures must be a non-negative integer"); }
      else if (a.startsWith("--")) bad(`unknown option ${a}`);
      else files.push(a);
    }
    if (!files.length) bad("usage: test-summary.js [--format trx|vitest|playwright] [--text] [--max-failures n] <result-file>...");
  } catch (e) { process.stderr.write(JSON.stringify({ ok: false, error: e.message }) + "\n"); return 2; }
  const results = [], errors = [], totals = newTotals(); let dur = 0, durKnown = true;
  for (const f of files) {
    try {
      const r = summarizeFile(f, format);
      results.push(r);
      for (const k of Object.keys(totals)) totals[k] += r.t[k];
      if (r.duration_ms === null) durKnown = false; else dur += r.duration_ms;
    } catch (e) { if (!(e instanceof BadInput)) throw e; errors.push({ file: f, error: e.message }); }
  }
  const code = errors.length ? 2 : totals.failed ? 1 : 0;
  const allFailures = results.flatMap((r) => r.failures.map((x) => ({ file: r.file, ...x })));
  const out = { ok: code === 0, exit: code, totals, duration_ms: durKnown && results.length ? dur : null,
    files: results.map((r) => ({ file: r.file, format: r.format, bytes: r.bytes, sha256: r.sha256, ...r.t, duration_ms: r.duration_ms })),
    failures: allFailures.slice(0, max), failures_omitted: Math.max(0, allFailures.length - max), errors };
  if (text) {
    const L = [`${out.ok ? "PASS" : errors.length ? "INVALID INPUT" : "FAIL"}: ${totals.passed} passed, ${totals.failed} failed, ${totals.skipped} skipped${totals.flaky ? `, ${totals.flaky} flaky` : ""} of ${totals.total}${out.duration_ms === null ? "" : ` in ${out.duration_ms} ms`}`];
    out.files.forEach((f) => L.push(`  ${f.format} ${f.file} sha256:${f.sha256} bytes:${f.bytes}`));
    out.failures.forEach((f) => L.push(`FAILED ${f.name} :: ${f.error}  [${f.file}]`));
    if (out.failures_omitted) L.push(`... ${out.failures_omitted} more failures omitted (see the full log)`);
    errors.forEach((e) => L.push(`ERROR ${e.file}: ${e.error}`));
    process.stdout.write(L.join("\n") + "\n");
  } else process.stdout.write(JSON.stringify(out) + "\n");
  return code;
}
if (require.main === module) { try { process.exitCode = main(process.argv.slice(2)); } catch (e) { process.stderr.write(JSON.stringify({ ok: false, error: "unexpected error: " + e.message }) + "\n"); process.exitCode = 2; } }
module.exports = { main, summarizeFile };
