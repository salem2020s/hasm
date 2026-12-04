"use strict";
// Regression (post-merge defect of PR 480, 2026-12-04): the verification workflows run the BASE copy of ci-guard.js from a
// temporary directory. ci-guard.js requires sibling modules (workflow-triggers.js), so copying ONLY ci-guard.js crashed with
// MODULE_NOT_FOUND on every pull request. These tests execute the exact `run:` block of the Linux step and pin the Windows step.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync, spawnSync } = require("child_process");
const root = path.resolve(__dirname, "..", "..", "..");

function stepRun(file) {
  const t = fs.readFileSync(path.join(root, ".github/workflows", file), "utf8");
  const i = t.indexOf("name: Guard against weakened verification");
  assert.ok(i >= 0, file + ": guard step not found");
  const r = t.indexOf("run: |\n", i);
  assert.ok(r > i, file + ": run block not found");
  const lines = t.slice(r + "run: |\n".length).split("\n");
  const out = [];
  for (const l of lines) { if (l.trim() !== "" && !/^ {10}/.test(l)) break; out.push(l.replace(/^ {10}/, "")); }
  return out.join("\n");
}
function git(cwd, ...a) { return execFileSync("git", ["-c", "user.name=t", "-c", "user.email=t@t", ...a], { cwd, encoding: "utf8" }); }

test("Linux step: the guard that judges the change comes from the extracted BASE tools/verify directory", () => {
  const script = stepRun("verification.yml");
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "ci-guard-step-"));
  try {
    const repo = path.join(tmp, "repo"); fs.mkdirSync(repo);
    git(repo, "init", "-q", "-b", "main");
    const copyTree = (src, dst) => { fs.mkdirSync(dst, { recursive: true }); for (const e of fs.readdirSync(src, { withFileTypes: true })) { if (e.name === "tests") continue; const s = path.join(src, e.name), d = path.join(dst, e.name); e.isDirectory() ? copyTree(s, d) : fs.copyFileSync(s, d); } };
    copyTree(path.join(root, "tools/verify"), path.join(repo, "tools/verify"));
    fs.mkdirSync(path.join(repo, ".github/workflows"), { recursive: true });
    for (const f of fs.readdirSync(path.join(root, ".github/workflows"))) fs.copyFileSync(path.join(root, ".github/workflows", f), path.join(repo, ".github/workflows", f));
    for (const f of [".github/required-checks.json", ".github/CODEOWNERS"]) if (fs.existsSync(path.join(root, f))) fs.copyFileSync(path.join(root, f), path.join(repo, f));
    git(repo, "add", "-A"); git(repo, "commit", "-q", "-m", "base");
    git(repo, "update-ref", "refs/remotes/origin/main", "HEAD");
    // the HEAD copy of the guard is changed: if the step ran the head copy it would print this marker
    const g = path.join(repo, "tools/verify/ci-guard.js");
    fs.writeFileSync(g, fs.readFileSync(g, "utf8").replace('"use strict";', '"use strict"; process.stdout.write("HEAD-COPY-MARKER\\n");'));
    git(repo, "commit", "-q", "-am", "head change to the guard");
    const runner = path.join(tmp, "runner"); fs.mkdirSync(runner);
    const r = spawnSync("bash", ["-e", "-c", script], { cwd: repo, encoding: "utf8", env: { ...process.env, BASE_REF: "origin/main", RUNNER_TEMP: runner, CI_CHANGE_APPROVED: "1" } });
    assert.ok(!/MODULE_NOT_FOUND/.test(r.stderr), "the guard must not crash on a missing sibling module: " + r.stderr.slice(0, 300));
    assert.ok(!/HEAD-COPY-MARKER/.test(r.stdout), "the step must run the BASE copy of the guard, not the head copy");
    assert.strictEqual(r.status, 0, "with the owner label the judged change is accepted: " + r.stdout.slice(0, 300) + r.stderr.slice(0, 300));
    assert.ok(fs.existsSync(path.join(runner, "base-verify/tools/verify/workflow-triggers.js")), "the sibling modules must be extracted next to the guard");
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
});

test("self-hosted (Windows) step: archives the whole base directory, checks both exit codes and runs the extracted copy", () => {
  const t = stepRun("verification-selfhosted.yml");
  const ifBlock = t.slice(t.indexOf("if ($LASTEXITCODE -eq 0) {"), t.indexOf("} else {"));
  assert.match(ifBlock, /git archive --format=zip -o \$zip \$env:BASE_REF tools\/verify/, "must archive the whole base tools/verify");
  assert.match(ifBlock, /if \(\$LASTEXITCODE -ne 0\) \{ exit \$LASTEXITCODE \}/, "must stop when the archive fails");
  assert.match(ifBlock, /Expand-Archive/, "must extract the archive");
  assert.match(ifBlock, /if \(-not \$\?\) \{ exit 1 \}/, "must stop when the extraction fails");
  assert.match(ifBlock, /node \(Join-Path \$dir 'tools\/verify\/ci-guard\.js'\) --base \$env:BASE_REF/, "must run the guard from the extracted base directory");
  assert.doesNotMatch(ifBlock, /node tools\/verify\/ci-guard\.js/, "the head copy must not judge the change when a base guard exists");
  assert.doesNotMatch(t, /git show[^\n]*ci-guard\.js/, "must not copy ci-guard.js alone");
});
