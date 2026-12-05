"use strict";
// Verifies the EXECUTED geometry run from the Playwright JSON report (CI step of ui-geometry.yml): exactly 24 tests ran and passed first time; none skipped, failed, flaky or retried.
const fs = require("node:fs");
const r = JSON.parse(fs.readFileSync(process.argv[2], "utf8")), s = r.stats || {};
const tests = [];
(function walk(suite) { for (const sp of suite.specs || []) for (const t of sp.tests || []) tests.push(t); for (const c of suite.suites || []) walk(c); })({ suites: r.suites || [] });
const retried = tests.filter(t => (t.results || []).length !== 1).length;
const problems = [];
if (tests.length !== 24) problems.push(`expected exactly 24 tests, found ${tests.length}`);
if (s.expected !== 24) problems.push(`expected 24 passed, stats.expected = ${s.expected}`);
for (const k of ["skipped", "unexpected", "flaky"]) if (s[k] !== 0) problems.push(`stats.${k} = ${s[k]}`);
if (retried !== 0) problems.push(`${retried} test(s) ran more than once`);
if (problems.length) { console.error("ui-geometry executed-run check FAILED:\n - " + problems.join("\n - ")); process.exit(1); }
console.log("ui-geometry executed-run check OK: 24 tests, none skipped, flaky or retried");
