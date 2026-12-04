// Tests of the merge gate workflow guard, the prepared ruleset and the bootstrap-safe wiring (OWNER-2026-12-04-CI-GATE-HARDENING, docs/CI-GATE-HARDENING.md).
"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const guard = require("../ci-guard.js");
const head = require("../verify-head.js");

const ROOT = path.resolve(__dirname, "../../..");
const GATE = fs.readFileSync(path.join(ROOT, ".github/workflows/merge-gate.yml"), "utf8");
const made = [];
test.after(() => { for (const d of made.splice(0)) fs.rmSync(d, { recursive: true, force: true }); });
const mk = (text) => { const d = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-mg-")); made.push(d); fs.mkdirSync(path.join(d, ".github/workflows"), { recursive: true }); if (text !== null) fs.writeFileSync(path.join(d, guard.GATE_WF), text); return d; };
const findings = text => guard.mergeGateFindings(mk(text));

test("the committed merge-gate.yml satisfies its own guard", () => assert.deepStrictEqual(guard.mergeGateFindings(ROOT), []));
test("no merge gate file means no gate findings (the PR that introduces it is judged by the other rules)", () => assert.deepStrictEqual(findings(null), []));

test("workflow design: base checkout only, read-only token, no secrets, no PR code, no filter or condition, bounded", () => {
  assert.match(GATE, /ref: \$\{\{ github\.event\.pull_request\.base\.ref \}\}/);
  assert.strictEqual((GATE.match(/actions\/checkout@/g) || []).length, 1);
  assert.ok(!/pull_request_target|secrets\.|head\.ref|head\.repo|refs\/pull|merge_commit_sha/.test(GATE.replace(/^#.*$/gm, "")));
  assert.ok(!/^\s*(-\s+)?if\s*:/m.test(GATE) && !/paths/.test(GATE.replace(/^#.*$/gm, "")) && (GATE.match(/branches/g) || []).length === 1, "no skip path: a skipped required job counts as passing");
  assert.match(GATE, /--require-trusted-checkout/);
  const wait = Number(/--wait (\d+)/.exec(GATE)[1]), timeout = Number(/timeout-minutes: (\d+)/.exec(GATE)[1]);
  assert.ok(wait > 0 && wait <= 7200 && timeout * 60 >= wait + 300 && timeout <= 60, "the step deadline is shorter than the job backstop");
  assert.match(GATE, /PR_NUMBER: \$\{\{ github\.event\.pull_request\.number \}\}/); assert.match(GATE, /HEAD_SHA: \$\{\{ github\.event\.pull_request\.head\.sha \}\}/);
  assert.ok(!/run:.*\$\{\{/.test(GATE), "no expression is interpolated into a script (injection)");
});

test("every deviation of the gate workflow is a finding", () => {
  const mut = (a, b) => GATE.replace(a, b);
  const cases = {
    "head checkout": mut("ref: ${{ github.event.pull_request.base.ref }}", "ref: ${{ github.event.pull_request.head.sha }}"),
    "merge ref checkout": mut("ref: ${{ github.event.pull_request.base.ref }}", "ref: refs/pull/1/merge"),
    "no ref": mut("          ref: ${{ github.event.pull_request.base.ref }}\n", ""),
    "credentials persisted": mut("persist-credentials: false", "persist-credentials: true"),
    "second checkout": mut("      - uses: actions/setup-node@v4", "      - uses: actions/checkout@v4\n      - uses: actions/setup-node@v4"),
    "pull_request_target": mut("  pull_request:\n", "  pull_request_target:\n"),
    "extra trigger": mut("on:\n", "on:\n  push:\n    branches: [main]\n"),
    "job condition": mut("  merge-gate:\n", "  merge-gate:\n    if: ${{ github.event.pull_request.draft == false }}\n"),
    "step condition": mut("      - uses: actions/setup-node@v4", "      - if: always()\n        uses: actions/setup-node@v4"),
    "continue-on-error": mut("    runs-on: ubuntu-latest\n", "    runs-on: ubuntu-latest\n    continue-on-error: true\n"),
    "path filter": mut("    types: [", "    paths: [\"src/**\"]\n    types: ["),
    "write permission": mut("  contents: read\n", "  contents: write\n"),
    "extra permission": mut("  contents: read\n", "  contents: read\n  statuses: write\n"),
    "self-hosted": mut("runs-on: ubuntu-latest", "runs-on: [self-hosted, Windows, X64]"),
    "secret": mut("GH_TOKEN: ${{ github.token }}", "GH_TOKEN: ${{ secrets.PAT }}"),
    "head sha from another expression": mut("HEAD_SHA: ${{ github.event.pull_request.head.sha }}", "HEAD_SHA: ${{ github.event.pull_request.head.ref }}"),
    "no expect-sha": mut(' --expect-sha "$HEAD_SHA"', ""),
    "no trusted checkout flag": mut(" --require-trusted-checkout", ""),
    "no branches filter": mut("    branches: [main]\n", ""),
    "other branches": mut("branches: [main]", "branches: [main, x]"),
    "no edited trigger": mut(", edited]", "]"),
    "no wait (single shot)": mut(" --wait 2700", ""),
    "tail ignores the result": mut("--require-trusted-checkout", "--require-trusted-checkout || true"),
    "second run line": mut("      - name: Wait", "      - run: echo hi\n      - name: Wait"),
    "no timeout backstop": mut("    timeout-minutes: 55\n", ""),
    "timeout shorter than the wait": mut("timeout-minutes: 55", "timeout-minutes: 30"),
    "another job": GATE + "  other:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo\n",
    "GITHUB_ENV write": mut("--require-trusted-checkout", "--require-trusted-checkout\n          echo x >> $GITHUB_ENV"),
    "non ASCII": GATE + "\u200b",
  };
  for (const [name, text] of Object.entries(cases)) assert.ok(findings(text).length > 0, `not detected: ${name}`);
});

function repoWith(files) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-mg-")); made.push(root);
  const g = (...a) => execFileSync("git", ["-C", root, ...a], { stdio: "ignore", env: { ...process.env, GIT_AUTHOR_NAME: "t", GIT_AUTHOR_EMAIL: "t@t", GIT_COMMITTER_NAME: "t", GIT_COMMITTER_EMAIL: "t@t" } });
  const put = (f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };
  g("init", "-q", "-b", "main"); put("README.md", "x\n"); put("tools/verify/ci-guard.js", "//\n"); put(".github/required-checks.json", JSON.stringify({ checks: [] })); put(".github/workflows/a.yml", "name: A\non: push\njobs:\n  j:\n    runs-on: ubuntu-24.04\n");
  g("add", "-A"); g("commit", "-q", "-m", "base"); g("checkout", "-q", "-b", "pr");
  for (const [f, t] of Object.entries(files)) put(f, t);
  g("add", "-A"); g("commit", "-q", "-m", "change");
  return root;
}
test("ci-guard: the gate workflow and the proposed rulesets are protected files; the gate job name belongs to merge-gate.yml only; the manifest never lists the gate", () => {
  for (const f of [".github/workflows/merge-gate.yml", ".github/rulesets-proposed/protect-main.json"]) {
    assert.ok(guard.run(repoWith({ [f]: f.endsWith("json") ? "{}" : GATE }), "main", {}).some(x => /owner approval flag/.test(x) && x.includes(f)), f);
    assert.ok(!guard.run(repoWith({ [f]: f.endsWith("json") ? "{}" : GATE }), "main", { CI_CHANGE_APPROVED: "1" }).some(x => x.includes(f) && /approval/.test(x)), f + " approved");
  }
  const other = guard.run(repoWith({ ".github/workflows/b.yml": "name: B\non: push\njobs:\n  merge-gate:\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo ok\n" }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(other.some(x => /b\.yml: defines a job named merge-gate/.test(x)), other.join("\n"));
  const named = guard.run(repoWith({ ".github/workflows/c.yml": "name: C\non: push\njobs:\n  fake:\n    name: merge-gate\n    runs-on: ubuntu-24.04\n    steps:\n      - run: echo ok\n" }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(named.some(x => /c\.yml: defines a job named merge-gate/.test(x)), "L-1 job-level name\n" + named.join("\n"));
  const listed = guard.run(repoWith({ ".github/required-checks.json": JSON.stringify({ checks: [{ name: "merge-gate", count: 1, paths: ["**"], workflows: [".github/workflows/merge-gate.yml"] }] }) }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(listed.some(x => /must not list merge-gate/.test(x)), listed.join("\n"));
  const weakened = guard.run(repoWith({ ".github/workflows/merge-gate.yml": GATE.replace("--wait 2700", "--wait 0") }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(weakened.some(x => /merge-gate\.yml/.test(x)), weakened.join("\n"));
});

test("the prepared ruleset (not applied) requires the gate and every always-on check, pinned to the GitHub Actions app, strict up to date, no bypass", () => {
  const rs = JSON.parse(fs.readFileSync(path.join(ROOT, ".github/rulesets-proposed/protect-main.json"), "utf8"));
  const manifest = JSON.parse(fs.readFileSync(path.join(ROOT, ".github/required-checks.json"), "utf8"));
  const rule = rs.rules.find(r => r.type === "required_status_checks").parameters;
  assert.strictEqual(rule.strict_required_status_checks_policy, true);
  assert.deepStrictEqual(rule.required_status_checks.map(c => c.context).sort(), ["merge-gate", ...manifest.checks.filter(c => c.paths.includes("**")).map(c => c.name)].sort());
  assert.ok(rule.required_status_checks.every(c => c.integration_id === head.GITHUB_ACTIONS_APP_ID && c.integration_id === 15368));
  assert.strictEqual(rs.enforcement, "active"); assert.deepStrictEqual(rs.bypass_actors, []);
  for (const t of ["deletion", "non_fast_forward", "pull_request"]) assert.ok(rs.rules.some(r => r.type === t), "keeps " + t);
  // path-filtered checks are NOT listed by name (a required check that never starts would hang the pull request); the gate covers them
  for (const c of manifest.checks.filter(c => !c.paths.includes("**"))) assert.ok(!rule.required_status_checks.some(x => x.context === c.name), c.name);
  assert.strictEqual(manifest.gate.name, "merge-gate");
});

test("bootstrap: the merge gate is not part of the committed manifest and no workflow other than the gate defines it, so merging the gate PR cannot deadlock", () => {
  const dir = path.join(ROOT, ".github/workflows");
  for (const f of fs.readdirSync(dir).filter(x => /\.ya?ml$/.test(x) && x !== "merge-gate.yml")) assert.ok(!guard.jobNames(fs.readFileSync(path.join(dir, f), "utf8")).includes("merge-gate"), f);
  const rs = JSON.parse(fs.readFileSync(path.join(ROOT, ".github/rulesets-proposed/protect-main.json"), "utf8"));
  assert.ok(rs.rules.find(r => r.type === "required_status_checks").parameters.required_status_checks.some(c => c.context === "merge-gate"), "applying the ruleset is the owner's later, separate step (docs/CI-GATE-HARDENING.md section 8)");
});

test("the proposed ruleset differs from the recorded current one ONLY in the required status checks (contexts, pinning, strict); the rollback file is the unchanged current ruleset", () => {
  const dir = path.join(ROOT, ".github/rulesets-proposed");
  const cur = JSON.parse(fs.readFileSync(path.join(dir, "protect-main.rollback-2026-12-04.json"), "utf8")), nxt = JSON.parse(fs.readFileSync(path.join(dir, "protect-main.json"), "utf8"));
  const strip = r => ({ ...r, rules: r.rules.filter(x => x.type !== "required_status_checks") });
  assert.deepStrictEqual(strip(nxt), strip(cur));
  const old = cur.rules.find(r => r.type === "required_status_checks").parameters;
  assert.strictEqual(old.strict_required_status_checks_policy, false); assert.ok(old.required_status_checks.every(c => c.integration_id === undefined), "the rollback file records the unpinned, non-strict state");
});

test("same-head variant: every workflow that produces a required check name only runs for pull requests INTO main and for pushes to main (no green required-named run for a PR into another branch or from a feature-branch push)", () => {
  const fs2 = require("fs"); const dir = path.join(ROOT, ".github/workflows");
  const { triggersOf } = require("../workflow-triggers.js");
  const manifest = JSON.parse(fs2.readFileSync(path.join(ROOT, ".github/required-checks.json"), "utf8"));
  const wfs = new Set([...manifest.checks.flatMap(c => c.workflows), manifest.gate.workflow]);
  assert.ok(wfs.size >= 11);
  for (const w of wfs) {
    const text = fs2.readFileSync(path.join(ROOT, w), "utf8").replace(/\r\n/g, "\n");
    assert.match(text, /^  pull_request:\n    branches: \[main\]\n/m, `${w}: pull_request must be limited to branches: [main]`);
    const t = triggersOf(text); assert.strictEqual(t.unsure, null, w);
    if (t.push) assert.deepStrictEqual(t.block, ["branches: [main]"], `${w}: push only for main`);
    assert.ok(!/^  (workflow_dispatch|schedule|workflow_run|pull_request_target)\b/m.test(text.split(/^jobs:/m)[0]) || /e2e-fullstack|linux-verification/.test(w), `${w}: no other trigger can start a required-named run on a feature head`);
  }
});
