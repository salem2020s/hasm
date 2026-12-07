"use strict";

const { readFileSync } = require("node:fs");

const FILE = "tabStrip.spec.ts";
const TITLES = [
  "170 px strip: End reaches the last tab with its label visible; ring inside; selection and input kept across resize; one roving stop",
  "a long single label wraps inside a 160 px strip instead of being clipped",
];
const EXPECTED = new Set(
  ["ar", "en"].flatMap((locale) => ["1920x1080", "1366x768", "960x600"].flatMap((viewport) =>
    TITLES.map((title) => `tab strip ${locale} ${viewport} › ${title}`))),
);

function verify(report) {
  const { stats, suites } = report;
  if (stats?.expected !== EXPECTED.size || ["skipped", "unexpected", "flaky"].some((key) => stats[key] !== 0)) {
    throw new Error("expected exactly 12 passes and zero skipped, failed or flaky tests");
  }
  const unseen = new Set(EXPECTED);
  function visit(suite, parents) {
    for (const spec of suite.specs ?? []) {
      const title = [...parents, spec.title].join(" › ");
      if (spec.file !== FILE || !unseen.delete(title) || spec.tests.length !== 1) {
        throw new Error(`unexpected or duplicate tab-strip case: ${spec.file} › ${title}`);
      }
      const [test] = spec.tests;
      const [result] = test.results;
      if (test.expectedStatus !== "passed" || test.status !== "expected" ||
          test.results.length !== 1 || result?.status !== "passed" || result.retry !== 0) {
        throw new Error(`tab-strip case did not pass on its first attempt: ${title}`);
      }
    }
    for (const child of suite.suites ?? []) visit(child, [...parents, child.title]);
  }
  const [suite] = suites;
  if (suites.length !== 1 || suite.file !== FILE || suite.title !== FILE || suite.specs?.length || suite.suites?.length !== 6) {
    throw new Error("expected only the tab-strip spec and its six locale/viewport suites");
  }
  visit(suite, []);
  if (unseen.size) throw new Error(`missing ${unseen.size} tab-strip cases`);
}

module.exports = { verify };

if (require.main === module) {
  try {
    verify(JSON.parse(readFileSync(process.argv[2], "utf8")));
    console.log("Tab-strip executed-run check OK: 12 first-pass cases");
  } catch (error) {
    console.error(`Tab-strip executed-run check failed: ${error.message}`);
    process.exitCode = 1;
  }
}
