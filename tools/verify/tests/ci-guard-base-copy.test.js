"use strict";
// Regression (post-merge defect of PR 480, 2026-12-04): the verification workflows run the BASE copy of ci-guard.js from a
// temporary directory. ci-guard.js requires sibling modules (workflow-triggers.js), so copying ONLY ci-guard.js crashes with
// MODULE_NOT_FOUND on every pull request. The workflows must extract the whole base tools/verify directory.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync, spawnSync } = require("child_process");
const root = path.resolve(__dirname, "..", "..", "..");

test("both verification workflows extract the whole base tools/verify directory (not a single file)", () => {
  for (const f of ["verification.yml", "verification-selfhosted.yml"]) {
    const t = fs.readFileSync(path.join(root, ".github/workflows", f), "utf8");
    assert.match(t, /git archive[^\n]*tools\/verify/, f + ": must archive the whole base tools/verify directory");
    assert.doesNotMatch(t, /git show[^\n]*tools\/verify\/ci-guard\.js\s*>/, f + ": must not copy ci-guard.js alone");
    assert.doesNotMatch(t, /cmd \/c "git show[^\n]*ci-guard\.js/, f + ": must not copy ci-guard.js alone");
  }
});

test("ci-guard.js works from an isolated directory holding the whole tools/verify tree and fails from a lone copy", () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "ci-guard-base-"));
  try {
    const dir = path.join(tmp, "tools", "verify");
    fs.mkdirSync(dir, { recursive: true });
    for (const f of fs.readdirSync(path.join(root, "tools/verify"))) {
      const src = path.join(root, "tools/verify", f);
      if (fs.statSync(src).isFile()) fs.copyFileSync(src, path.join(dir, f));
    }
    const ok = spawnSync("node", [path.join(dir, "ci-guard.js"), "--base", "HEAD"], { cwd: root, encoding: "utf8" });
    assert.ok(!/MODULE_NOT_FOUND/.test(ok.stderr), "whole-directory copy must not crash: " + ok.stderr.slice(0, 200));
    const lone = path.join(tmp, "ci-guard-alone.js");
    fs.copyFileSync(path.join(root, "tools/verify/ci-guard.js"), lone);
    const bad = spawnSync("node", [lone, "--base", "HEAD"], { cwd: root, encoding: "utf8" });
    assert.match(bad.stderr, /MODULE_NOT_FOUND/, "documenting the defect: a lone copy cannot run");
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
});
