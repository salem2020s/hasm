// Push runs on main are never cancelled or replaced (owner instruction 2026-12-04; CLAUDE.md "push runs on main are never cancelled"), and a cancelled/failed push run is a hard post-merge failure signal.
// Root cause (docs/CI-GATE-HARDENING.md section 11): GitHub allows ONE running and ONE pending run per concurrency group and cancels the PENDING run when a newer one arrives, even with cancel-in-progress false.
"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const path = require("path");
const guard = require("../ci-guard.js");
const head = require("../verify-head.js");

const ROOT = path.resolve(__dirname, "../../..");
const WFDIR = path.join(ROOT, ".github/workflows");
const files = fs.readdirSync(WFDIR).filter(f => /\.ya?ml$/.test(f));
const read = f => fs.readFileSync(path.join(WFDIR, f), "utf8");
const OK = "name: X\non:\n  push:\n    branches: [main]\n  pull_request:\n\nconcurrency:\n  group: x-${{ github.event_name == 'pull_request' && github.ref || github.run_id }}\n  cancel-in-progress: ${{ github.event_name == 'pull_request' }}\n\njobs:\n  a:\n    runs-on: ubuntu-latest\n";

test("every committed workflow that runs on push keeps push runs independent (no shared concurrency group)", () => {
  let pushers = 0;
  for (const f of files) { const t = read(f); if (/^  push\s*:/m.test(t.split(/^jobs\s*:/m)[0])) pushers++; assert.deepStrictEqual(guard.concurrencyFindings(t, f), [], f); }
  assert.ok(pushers >= 11, "the 11 push workflows are covered: " + pushers);
  assert.ok(!/group: \S*\$\{\{ github\.ref \}\}/.test(["backend", "frontend", "desktop", "verification", "picomatch-validation", "e2e-fullstack", "linux-verification", "backend-selfhosted", "desktop-selfhosted", "frontend-selfhosted", "verification-selfhosted"].map(n => read(n + ".yml")).join("\n")), "no ref-only group left");
});
test("the golden template of backend.yml carries the same group (ci-guard compares it byte for byte)", () => assert.match(fs.readFileSync(path.join(ROOT, "tools/verify/golden/backend-pg-jobs.tpl"), "utf8"), /group: backend-\$\{\{ github\.event_name == 'pull_request' && github\.ref \|\| github\.run_id \}\}/));
test("concurrency guard: the old shared group, cancel-in-progress true, a sha group, inline or extra keys are findings; the canonical block and workflows without push are not", () => {
  assert.deepStrictEqual(guard.concurrencyFindings(OK, "x.yml"), []);
  const bad = {
    "ref group": OK.replace("${{ github.event_name == 'pull_request' && github.ref || github.run_id }}", "${{ github.ref }}"),
    "constant group": OK.replace(/group: .*/, "group: x"),
    "sha group (a re-run of one sha would be replaced)": OK.replace("github.run_id", "github.sha"),
    "cancel true": OK.replace("${{ github.event_name == 'pull_request' }}", "true"),
    "cancel on push too": OK.replace("${{ github.event_name == 'pull_request' }}", "${{ github.event_name != 'workflow_dispatch' }}"),
    "inline concurrency": OK.replace(/concurrency:\n  group: .*\n  cancel-in-progress: .*\n/, "concurrency: { group: x, cancel-in-progress: true }\n"),
    "missing cancel": OK.replace(/  cancel-in-progress: .*\n/, ""),
    "extra key": OK.replace("  cancel-in-progress", "  other: 1\n  cancel-in-progress"),
  };
  for (const [n, t] of Object.entries(bad)) assert.ok(guard.concurrencyFindings(t, "x.yml").length > 0, n);
  assert.deepStrictEqual(guard.concurrencyFindings(OK.replace("  push:\n    branches: [main]\n", ""), "x.yml"), [], "no push trigger: not applicable");
  assert.deepStrictEqual(guard.concurrencyFindings(OK.replace(/concurrency:\n  group: .*\n  cancel-in-progress: .*\n/, ""), "x.yml"), [], "no concurrency at all: independent runs");
});

const R = (id, p, status, conclusion, extra = {}) => ({ id, path: `.github/workflows/${p}.yml`, status, conclusion, event: "push", attempt: 1, ...extra });
const S = "6".repeat(40);
test("post-merge: all push runs of the merge commit completed successfully", () => {
  const r = head.evaluateMainPush([R(1, "backend", "completed", "success"), R(2, "verification", "completed", "success"), R(3, "verification-selfhosted", "completed", "skipped")], S);
  assert.deepStrictEqual([r.problems, r.pending, r.workflows], [[], [], 3]);
});
test("post-merge: a CANCELLED push run is a hard failure (the observed Backend cancellations), as are failure, timed_out, action_required, stale, neutral and startup_failure", () => {
  for (const c of ["cancelled", "failure", "timed_out", "action_required", "stale", "neutral", "startup_failure"]) {
    const r = head.evaluateMainPush([R(1, "verification", "completed", "success"), R(9, "backend", "completed", c)], S);
    assert.ok(r.problems.some(p => new RegExp(`backend.yml run 9 concluded ${c}`).test(p) && /suspend merges/.test(p)), c);
  }
});
test("post-merge: unfinished runs are pending (merge counts as unverified), a newer successful re-run clears an older failure with a warning, no run at all is a failure, a pull_request run is ignored", () => {
  const p = head.evaluateMainPush([R(1, "backend", "in_progress", null), R(2, "verification", "completed", "success")], S);
  assert.deepStrictEqual(p.problems, []); assert.strictEqual(p.pending.length, 1);
  const c = head.evaluateMainPush([R(5, "backend", "completed", "cancelled"), R(6, "backend", "completed", "success", { attempt: 1 })], S);
  assert.deepStrictEqual(c.problems, []); assert.strictEqual(c.warnings.length, 1);
  assert.ok(head.evaluateMainPush([], S).problems.some(x => /no push workflow run/.test(x)));
  assert.ok(head.evaluateMainPush([R(1, "backend", "completed", "cancelled", { event: "pull_request" })], S).problems.some(x => /no push workflow run/.test(x)));
  assert.ok(head.evaluateMainPush([], "abc").problems.some(x => /40-character/.test(x)));
});
test("ci-guard end to end: a workflow with the old shared group is refused", () => {
  const root = fs.mkdtempSync(path.join(require("os").tmpdir(), "hasm-pr-"));
  try {
    const g = (...a) => require("child_process").execFileSync("git", ["-C", root, ...a], { stdio: "ignore", env: { ...process.env, GIT_AUTHOR_NAME: "t", GIT_AUTHOR_EMAIL: "t@t", GIT_COMMITTER_NAME: "t", GIT_COMMITTER_EMAIL: "t@t" } });
    const put = (f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };
    g("init", "-q", "-b", "main"); put("tools/verify/ci-guard.js", "//\n"); put(".github/required-checks.json", '{"checks":[]}'); put(".github/workflows/a.yml", OK); g("add", "-A"); g("commit", "-q", "-m", "b"); g("checkout", "-q", "-b", "pr");
    put(".github/workflows/a.yml", OK.replace("${{ github.event_name == 'pull_request' && github.ref || github.run_id }}", "${{ github.ref }}")); g("add", "-A"); g("commit", "-q", "-m", "c");
    assert.ok(guard.run(root, "main", { CI_CHANGE_APPROVED: "1" }).some(x => /a\.yml: the concurrency group/.test(x)));
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
});

test("D-3: the concurrency guard also sees flow-style and list push triggers, and refuses a job-level concurrency block", () => {
  const BADC = "concurrency:\n  group: x-${{ github.ref }}\n  cancel-in-progress: false\n";
  const wf = on => `name: X\n${on}\n\n${BADC}\njobs:\n  a:\n    runs-on: ubuntu-latest\n`;
  for (const on of ["on: [push, pull_request]", "on: push", "on: { push: { branches: [main] } }", "on:\n  - push\n  - pull_request"]) assert.ok(guard.concurrencyFindings(wf(on), "x.yml").length > 0, on);
  assert.deepStrictEqual(guard.concurrencyFindings(wf("on: [pull_request]"), "x.yml"), [], "no push trigger");
  assert.ok(guard.concurrencyFindings(OK.replace("    runs-on: ubuntu-latest\n", "    concurrency:\n      group: j\n      cancel-in-progress: true\n    runs-on: ubuntu-latest\n"), "x.yml").some(x => /job-level concurrency/.test(x)));
  assert.deepStrictEqual(guard.concurrencyFindings(OK, "x.yml"), []);
});
test("D-1: the verification workflows listen to `edited` so ci-guard recomputes against the NEW base after a retarget", () => {
  for (const f of ["verification.yml", "verification-selfhosted.yml"]) assert.match(read(f), /types: \[opened, synchronize, reopened, labeled, unlabeled, edited\]/, f);
});
test("D-2: --main-push expects a run for every workflow of the commit that runs on push; unsure triggers fail closed", () => {
  for (const f of files) { const r = head.pushWorkflowsOf(read(f)); const pushes = /^  push\s*:/m.test(read(f).split(/^jobs\s*:/m)[0]); assert.strictEqual(r.runs, pushes, f); assert.ok(!r.unsure, f + " " + r.unsure); }
  assert.deepStrictEqual(head.pushWorkflowsOf("on:\n  push:\n    branches: [main]\njobs:\n"), { runs: true });
  assert.deepStrictEqual(head.pushWorkflowsOf("on:\n  push:\n    branches: [dev]\njobs:\n"), { runs: false });
  assert.deepStrictEqual(head.pushWorkflowsOf("on:\n  pull_request:\njobs:\n"), { runs: false });
  for (const t of ["on:\n  push:\n    paths: [a]\njobs:\n", "on: [push]\njobs:\n", "on: push\njobs:\n", "on:\n  push:\n    branches:\n      - main\njobs:\n", "on:\n  push:\n    branches: [release/*]\njobs:\n", "on:\n  push:\n    tags: ['v*']\njobs:\n"]) assert.ok(head.pushWorkflowsOf(t).unsure, t);
  const runs = [R(1, "backend", "completed", "success")];
  const miss = head.evaluateMainPush(runs, S, [{ path: ".github/workflows/backend.yml", runs: true }, { path: ".github/workflows/frontend.yml", runs: true }, { path: ".github/workflows/merge-gate.yml", runs: false }]);
  assert.strictEqual(miss.problems.length, 1); assert.match(miss.problems[0], /frontend\.yml: runs on push but has NO push run/);
  assert.ok(head.evaluateMainPush(runs, S, [{ path: ".github/workflows/backend.yml", runs: true, unsure: "x" }]).problems.some(p => /fail closed/.test(p)));
  assert.deepStrictEqual(head.evaluateMainPush(runs, S, [{ path: ".github/workflows/backend.yml", runs: true }]).problems, []);
});
