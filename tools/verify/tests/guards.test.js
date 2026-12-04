"use strict";
// Self-tests of the Phase 4.0 verification controls: every guard must FAIL on a deliberately broken sample and PASS on a clean one.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const guard = require("../ci-guard.js");
const head = require("../verify-head.js");
// the hardened evaluate() requires a full expected SHA and the base-containment fact; these legacy cases state both as satisfied (the new rules are tested in verify-head.test.js)
const evalH = o => head.evaluate({ expectSha: o.headSha, defaultBranch: "main", base: { ref: "main", tipSha: "f".repeat(40), behindBy: 0 }, ...o });
const scan = require("../scan-secrets.js");
const review = require("../check-review-record.js");
const docs = require("../check-docs.js");

// Every temporary directory this file creates is registered here and removed by after(), so cleanup also runs when an assertion throws.
const madeDirs = [];
const mkTmp = prefix => { const d = fs.mkdtempSync(path.join(os.tmpdir(), prefix)); madeDirs.push(d); return d; };
test.after(() => {
  const errors = [];
  for (const d of madeDirs.splice(0)) { try { fs.rmSync(d, { recursive: true, force: true }); } catch (e) { errors.push(`${d}: ${e.message}`); } }
  if (errors.length) throw new Error(`temp directory cleanup failed: ${errors.join("; ")}`);
});

const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const write = (root, f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };

const BACKEND = `name: Backend
jobs:
  backend-build-test:
    runs-on: ubuntu-latest
    steps:
      - run: dotnet test
  postgres-integration:
    runs-on: ubuntu-latest
    steps:
      - run: |
          python3 - <<'PY'
          EXPECTED = {
              "AlphaTests": 10, "BetaTests": 5,
              # a comment "GammaTests": 99,
          }
          TOTAL = sum(EXPECTED.values())
          PY
`;
function repo(files, extra = {}) {
  const root = mkTmp("hasm-guard-");
  git(root, "init", "-q", "-b", "main");
  write(root, ".github/workflows/backend.yml", BACKEND);
  write(root, ".github/required-checks.json", JSON.stringify({ checks: [{ name: "backend-build-test", paths: ["**"] }, { name: "postgres-integration", paths: ["**"] }] }));
  write(root, "tests/AlphaTests.cs", "public class AlphaTests { [Fact] public void A() {} }\n");
  write(root, "tools/verify/ci-guard.js", "// base copy\n");
  for (const [f, t] of Object.entries(extra)) write(root, f, t);
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base");
  git(root, "checkout", "-q", "-b", "pr");
  for (const [f, t] of Object.entries(files)) { if (t === null) fs.rmSync(path.join(root, f)); else write(root, f, t); }
  git(root, "add", "-A"); git(root, "commit", "-q", "-m", "change", "--allow-empty");
  return root;
}

test("guard: a clean change passes", () => {
  const r = repo({ "docs/x.md": "hello\n" });
  assert.deepStrictEqual(guard.run(r, "main", {}), []);
});
test("guard: a raised count passes, a lowered count is refused", () => {
  assert.deepStrictEqual(guard.run(repo({ ".github/workflows/backend.yml": BACKEND.replace('"AlphaTests": 10', '"AlphaTests": 11') }), "main", { CI_CHANGE_APPROVED: "1" }), []);
  const f = guard.run(repo({ ".github/workflows/backend.yml": BACKEND.replace('"AlphaTests": 10', '"AlphaTests": 9') }), "main", {});
  assert.ok(f.some(x => /lowered from 10 to 9/.test(x)), f.join("\n"));
  assert.ok(f.some(x => /total expected PostgreSQL tests decreased/.test(x)));
});
test("guard: removing a test class from the registry is refused", () => {
  const f = guard.run(repo({ ".github/workflows/backend.yml": BACKEND.replace(' "BetaTests": 5,', "") }), "main", {});
  assert.ok(f.some(x => /BetaTests.*removed/.test(x)), f.join("\n"));
});
test("guard: commented registry lines are not counted", () => {
  assert.deepStrictEqual(guard.parseRegistry(BACKEND), { map: { AlphaTests: 10, BetaTests: 5 }, errors: [] });
});
test("guard: continue-on-error, if: false, || true and --filter are refused", () => {
  for (const [needle, re] of [["    steps:\n      - run: dotnet test", /continue-on-error/], ["      - run: dotnet test", /if: false/], ["      - run: dotnet test", /\|\| true/], ["      - run: dotnet test", /--filter/]]) {
    const patched = re.source.startsWith("continue") ? BACKEND.replace("    runs-on: ubuntu-latest\n    steps:\n      - run: dotnet test", "    runs-on: ubuntu-latest\n    continue-on-error: true\n    steps:\n      - run: dotnet test")
      : re.source === "if: false" ? BACKEND.replace("      - run: dotnet test", "      - if: false\n        run: dotnet test")
      : re.source.includes("true") ? BACKEND.replace("      - run: dotnet test", "      - run: dotnet test || true")
      : BACKEND.replace("      - run: dotnet test", "      - run: dotnet test --filter Category=Fast");
    const f = guard.run(repo({ ".github/workflows/backend.yml": patched }), "main", { CI_CHANGE_APPROVED: "1" });
    assert.ok(f.length >= 1 && f.some(x => /added/.test(x)), `${needle}: ${f.join(" | ")}`);
  }
});
test("guard: removing a required job or deleting a workflow is refused", () => {
  const noPg = BACKEND.split("  postgres-integration:")[0];
  const f = guard.run(repo({ ".github/workflows/backend.yml": noPg }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(f.some(x => /required job postgres-integration was removed/.test(x)), f.join("\n"));
  const g = guard.run(repo({ ".github/workflows/backend.yml": null }), "main", { CI_CHANGE_APPROVED: "1" });
  assert.ok(g.some(x => /workflow file deleted/.test(x)), g.join("\n"));
});
test("guard: added skipped tests are refused", () => {
  const f = guard.run(repo({ "tests/AlphaTests.cs": "public class AlphaTests { [Fact(Skip = \"later\")] public void A() {} }\n" }), "main", {});
  assert.ok(f.some(x => /skipped, ignored or focused tests/.test(x)), f.join("\n"));
  const g = guard.run(repo({ "src/a.test.tsx": "it.skip('x', () => {});\n" }), "main", {});
  assert.ok(g.some(x => /skipped, ignored or focused tests/.test(x)), g.join("\n"));
});
test("guard: protected verification files need the approval flag once the guard exists on the base", () => {
  const r = repo({ ".github/required-checks.json": JSON.stringify({ checks: [] }) });
  assert.ok(guard.run(r, "main", {}).some(x => /owner approval flag/.test(x)));
  assert.deepStrictEqual(guard.run(r, "main", { CI_CHANGE_APPROVED: "1" }), []);
});
test("guard: the change that introduces the guard is not judged by the protected-file rule", () => {
  const root = mkTmp("hasm-guard-boot-");
  git(root, "init", "-q", "-b", "main"); write(root, "README.md", "x\n"); git(root, "add", "-A"); git(root, "commit", "-q", "-m", "base");
  git(root, "checkout", "-q", "-b", "pr"); write(root, "tools/verify/ci-guard.js", "//\n"); write(root, ".github/required-checks.json", "{\"checks\":[]}"); git(root, "add", "-A"); git(root, "commit", "-q", "-m", "intro");
  assert.deepStrictEqual(guard.run(root, "main", {}), []);
});

const WF = { "backend-build-test": ".github/workflows/backend.yml", "ci-guard": ".github/workflows/verification.yml", "frontend-build-test": ".github/workflows/frontend.yml" };
const manifest = { checks: [{ name: "backend-build-test", count: 1, paths: ["src/backend/**", "tests/**"], workflows: [WF["backend-build-test"]] }, { name: "ci-guard", count: 1, paths: ["**"], workflows: [WF["ci-guard"]] }, { name: "frontend-build-test", count: 1, paths: ["src/frontend/**"], workflows: [WF["frontend-build-test"]] }] };
const run = (name, headSha = "a".repeat(40), status = "completed", conclusion = "success") => ({ name, status, conclusion, headSha, workflowPath: WF[name], appId: head.GITHUB_ACTIONS_APP_ID, runRepo: "o/r", runHeadSha: headSha, runEvent: "pull_request", jobOk: true });
test("head verification: all required checks green on the head passes; unrelated checks are not required", () => {
  assert.deepStrictEqual(evalH({ repo: "o/r", headSha: "a".repeat(40), files: ["src/backend/x.cs"], manifest, checkRuns: [run("backend-build-test"), run("ci-guard")] }), []);
});
test("head verification: missing, pending, failed, skipped and older-SHA checks are refused", () => {
  const base = { headSha: "a".repeat(40), files: ["src/backend/x.cs"], manifest };
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [run("ci-guard")] }).some(x => /backend-build-test: expected 1 run/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [run("backend-build-test", undefined, "in_progress", null), run("ci-guard")] }).some(x => /still in_progress/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [run("backend-build-test", undefined, "completed", "failure"), run("ci-guard")] }).some(x => /conclusion failure/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [run("backend-build-test", undefined, "completed", "skipped"), run("ci-guard")] }).some(x => /conclusion skipped/.test(x)));
  const old = evalH({ repo: "o/r", ...base, checkRuns: [run("backend-build-test", "b".repeat(40)), run("ci-guard")] });
  assert.ok(old.some(x => /older SHA/.test(x)), old.join("\n"));
});
test("head verification: a different head than the expected SHA is refused", () => {
  assert.ok(evalH({ repo: "o/r", headSha: "a".repeat(40), expectSha: "c".repeat(7), files: ["x"], manifest, checkRuns: [run("ci-guard")] }).some(x => /differs from the expected/.test(x)));
});

test("secret scan: planted fake secrets are found without printing values, allowances need a reason, stale allowances are reported", () => {
  const root = mkTmp("hasm-scan-");
  const fakeKey = "-----BEGIN " + "RSA PRIVATE KEY-----";
  const fakeToken = "gh" + "p_" + "A".repeat(36);
  write(root, "a.txt", fakeKey + "\n"); write(root, "b.md", "token " + fakeToken + "\n"); write(root, "c.yml", "x: Host=h;Password=" + "hunter2hunter2" + ";\n"); write(root, "d.yml", "x: Password=${SECRET};\n"); write(root, "e.cs", "var c = \"Password=" + "hunter2hunter2" + "\";\n");
  const hits = scan.scan(root, ["a.txt", "b.md", "c.yml", "d.yml", "e.cs"]);
  assert.deepStrictEqual(hits.map(h => h.file + ":" + h.rule).sort(), ["a.txt:private-key", "b.md:github-token", "c.yml:connection-password"]);
  const { left, stale } = scan.filterAllowed(hits, [{ file: "c.yml", rule: "connection-password", reason: "throwaway" }, { file: "gone.yml", rule: "private-key", reason: "old" }, { file: "a.txt", rule: "private-key" }]);
  assert.deepStrictEqual(left.map(h => h.file).sort(), ["a.txt", "b.md"]);                      // an allowance without a reason does not count
  assert.deepStrictEqual(stale.map(a => a.file).sort(), ["a.txt", "gone.yml"]);
});

test("review record: complete record bound to the head passes; wrong SHA, placeholders and approval with open findings fail", () => {
  const sha = "1".repeat(40);
  const ok = `* **Pull request:** #1\n* **Head SHA reviewed (full 40 characters):** ${sha}\n* **Reviewer context:** separate agent\n* **Findings:** none\n* **Blocker or High findings open:** none\n* **NOT VERIFIED:** load tests\n* **Verdict:** approve\n`;
  assert.deepStrictEqual(review.validate(ok, sha), []);
  assert.ok(review.validate(ok, "2".repeat(40)).some(x => /not the PR head/.test(x)));
  assert.ok(review.validate(ok.replace("separate agent", ""), sha).some(x => /Reviewer context/.test(x)));
  assert.ok(review.validate(ok.replace("Blocker or High findings open:** none", "Blocker or High findings open:** F-1"), sha).some(x => /open Blocker\/High/.test(x)));
  assert.ok(review.validate(fs.readFileSync(path.join(__dirname, "../../../docs/review-records/TEMPLATE.md"), "utf8"), sha).length > 0);
});

test("documentation check: the repository passes and a tree missing required files fails", () => {
  const repoRoot = path.resolve(__dirname, "../../..");
  assert.deepStrictEqual(docs.check(repoRoot), []);
  const empty = mkTmp("hasm-docs-");
  assert.ok(docs.check(empty).some(x => /missing required file/.test(x)));
});

test("head verification: the job of the other runner mode is skipped and does not count; a check skipped everywhere is refused", () => {
  const base = { headSha: "a".repeat(40), files: ["src/backend/x.cs"], manifest };
  const skipped = run("backend-build-test", undefined, "completed", "skipped");
  assert.deepStrictEqual(evalH({ repo: "o/r", ...base, checkRuns: [skipped, run("backend-build-test"), run("ci-guard")] }), []);
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [skipped, run("backend-build-test", undefined, "completed", "failure"), run("ci-guard")] }).some(x => /conclusion failure/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [skipped, run("backend-build-test", undefined, "in_progress", null), run("ci-guard")] }).some(x => /still in_progress/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [skipped, skipped, run("ci-guard")] }).some(x => /conclusion skipped/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [skipped, run("ci-guard")] }).some(x => /conclusion skipped/.test(x)));
});

test("head verification (PR 351 review 4): each required check is bound to the workflow file the manifest names for it", () => {
  const base = { headSha: "a".repeat(40), files: ["src/backend/x.cs"], manifest };
  const ok = [run("backend-build-test"), run("ci-guard")];
  assert.deepStrictEqual(evalH({ repo: "o/r", ...base, checkRuns: ok }), []);
  // the same check name produced by another workflow (an echo job in a new file, or a rejected backend.yml replaced elsewhere) never counts
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [{ ...run("backend-build-test"), workflowPath: ".github/workflows/evil.yml" }, run("ci-guard")] }).some(x => /backend-build-test: expected 1 run/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [run("backend-build-test"), { ...run("ci-guard"), workflowPath: ".github/workflows/backend.yml" }] }).some(x => /ci-guard: expected 1 run/.test(x)));
  // matrix-like duplicate names: only the run of the bound workflow counts, the foreign one is ignored (not an extra pass)
  // ... and an Actions run of the required name that is NOT proven is itself a problem (never silently ignored)
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [...ok, { ...run("backend-build-test", undefined, "completed", "failure"), workflowPath: ".github/workflows/evil.yml" }] }).some(x => /backend-build-test: a GitHub Actions check run \(completed\/failure\) could not be proven/.test(x)));
  // an unknown workflow path (not readable) or a missing one is refused
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [{ ...run("backend-build-test"), workflowPath: undefined }, run("ci-guard")] }).some(x => /expected 1 run/.test(x)));
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [{ ...run("backend-build-test"), workflowPath: "" }, run("ci-guard")] }).some(x => /expected 1 run/.test(x)));
  // the ref suffix some API versions append to the path is ignored, a look-alike path is not
  assert.deepStrictEqual(evalH({ repo: "o/r", ...base, checkRuns: [{ ...run("backend-build-test"), workflowPath: ".github/workflows/backend.yml@refs/pull/1/merge" }, run("ci-guard")] }), []);
  assert.ok(evalH({ repo: "o/r", ...base, checkRuns: [{ ...run("backend-build-test"), workflowPath: ".github/workflows/backend.yml.evil" }, run("ci-guard")] }).some(x => /expected 1 run/.test(x)));
  // a manifest without or with an empty binding fails closed
  for (const w of [undefined, [], [""], [7], "x"]) {
    const m = { checks: [{ name: "ci-guard", count: 1, paths: ["**"], workflows: w }] };
    assert.ok(evalH({ repo: "o/r", headSha: "a".repeat(40), files: ["x"], manifest: m, checkRuns: [run("ci-guard")] }).some(x => /names no workflow file/.test(x)), JSON.stringify(w));
  }
  // the twin file of the other runner mode is a legitimate producer when the manifest lists it
  const twin = { checks: [{ name: "ci-guard", count: 1, paths: ["**"], workflows: [WF["ci-guard"], ".github/workflows/verification-selfhosted.yml"] }] };
  assert.deepStrictEqual(evalH({ repo: "o/r", headSha: "a".repeat(40), files: ["x"], manifest: twin, checkRuns: [{ ...run("ci-guard"), workflowPath: ".github/workflows/verification-selfhosted.yml" }] }), []);
});
test("the committed manifest binds every check to the workflow files that define it (check-docs verifies the binding)", () => {
  const m = JSON.parse(fs.readFileSync(path.join(__dirname, "../../../.github/required-checks.json"), "utf8"));
  for (const c of m.checks) assert.ok(Array.isArray(c.workflows) && c.workflows.length && c.workflows.every(w => /^\.github\/workflows\/[a-z0-9-]+\.yml$/.test(w)), c.name);
});

// ---- PR 351 review 5: a check run is evidence only when it is proven to be a job of a real run of this repository for this head ----
test("head verification (provenance): the run behind a check run must be of this repository and head, pull_request or push, and contain the job; Actions app only", () => {
  const base = { repo: "o/r", headSha: "a".repeat(40), files: ["src/backend/x.cs"], manifest };
  const ok = [run("backend-build-test"), run("ci-guard")];
  assert.deepStrictEqual(evalH({ ...base, checkRuns: ok }), []);
  const refuse = (mut, name) => assert.ok(evalH({ ...base, checkRuns: [{ ...run("backend-build-test"), ...mut }, run("ci-guard")] }).some(x => /backend-build-test: expected 1 run/.test(x)), name);
  refuse({ runRepo: "evil/fork" }, "other repository"); refuse({ runRepo: undefined }, "no repository");
  refuse({ runHeadSha: "b".repeat(40) }, "the run is of another head (an old successful run)"); refuse({ runHeadSha: undefined }, "no run head");
  refuse({ runEvent: "workflow_dispatch" }, "other event"); refuse({ runEvent: "schedule" }, "schedule"); refuse({ runEvent: undefined }, "no event");
  refuse({ jobOk: false }, "no matching job in the run"); refuse({ jobOk: undefined }, "job not checked"); refuse({ jobOk: "yes" }, "job flag not exactly true");
  refuse({ appId: undefined }, "a missing app id never counts (also via --input)"); refuse({ appId: 99999 }, "another app");
  assert.ok(evalH({ ...base, repo: undefined, checkRuns: ok }).some(x => /expected 1 run/.test(x)), "no expected repository means nothing counts");
  assert.deepStrictEqual(evalH({ ...base, checkRuns: [{ ...run("backend-build-test"), runEvent: "push" }, run("ci-guard")] }), []);
});
test("head verification (provenance via bindRuns, real API shapes): faked check runs are refused, honest ones pass", () => {
  const SHA = "31dd03bc077a7d563b5403fc37865fdd36471850", OLD = "1".repeat(40), RUN = 46654234505, TWIN = 46654234589, OLDRUN = 4000;
  const runs = {
    [RUN]: { id: RUN, path: ".github/workflows/backend.yml", event: "pull_request", head_sha: SHA, repository: { full_name: "o/r" } },
    [TWIN]: { id: TWIN, path: ".github/workflows/backend-selfhosted.yml", event: "pull_request", head_sha: SHA, repository: { full_name: "o/r" } },
    [OLDRUN]: { id: OLDRUN, path: ".github/workflows/backend.yml", event: "pull_request", head_sha: OLD, repository: { full_name: "o/r" } },
  };
  const J = (id, run_id, name, head_sha, conclusion) => ({ id, run_id, name, head_sha, status: "completed", conclusion, check_run_url: `https://api.github.com/repos/o/r/check-runs/${id}` });
  const jobs = { [RUN]: [J(142676357755, RUN, "postgres-integration", SHA, "success")], [TWIN]: [J(142666323411, TWIN, "postgres-integration", SHA, "skipped")], [OLDRUN]: [J(555, OLDRUN, "postgres-integration", OLD, "success")] };
  const api = e => { const m = /actions\/runs\/(\d+)$/.exec(e); if (m && runs[m[1]]) return runs[m[1]]; throw new Error("HTTP 404 " + e); };
  const pages = (e, pick) => { const m = /actions\/runs\/(\d+)\/jobs/.exec(e); if (m && jobs[m[1]]) return pick({ jobs: jobs[m[1]] }); throw new Error("HTTP 404 " + e); };
  const cr = (id, name, runId, extra = {}) => ({ id, name, head_sha: SHA, status: "completed", conclusion: "success", app: { id: 15368 }, details_url: `https://github.com/o/r/actions/runs/${runId}/job/${id}`, ...extra });
  const bind = list => head.bindRuns(list, { repo: "o/r", api, pages });
  const m = { checks: [{ name: "postgres-integration", count: 1, paths: ["**"], workflows: [".github/workflows/backend.yml"] }] };
  const verdict = list => evalH({ repo: "o/r", headSha: SHA, files: ["x"], manifest: m, checkRuns: bind(list) });
  assert.deepStrictEqual(verdict([cr(142676357755, "postgres-integration", RUN)]), [], "the honest run passes");
  // a fake check run (right name, right app) whose details_url points at an old successful run of ANOTHER commit
  assert.ok(verdict([cr(999, "postgres-integration", OLDRUN)]).some(x => /expected 1 run/.test(x)), "details_url to an old run");
  assert.ok(verdict([cr(999, "postgres-integration", RUN)]).some(x => /expected 1 run/.test(x)), "details_url to the real run but a check run id that is not one of its jobs");
  // a fake success whose details_url points at the skipped twin run on the SAME head (its path is a twin, the job exists but is another check run id and was skipped)
  const twinManifest = { checks: [{ ...m.checks[0], workflows: [".github/workflows/backend.yml", ".github/workflows/backend-selfhosted.yml"] }] };
  const fake = evalH({ repo: "o/r", headSha: SHA, files: ["x"], manifest: twinManifest, checkRuns: bind([cr(1234, "postgres-integration", TWIN)]) });
  assert.ok(fake.some(x => /expected 1 run/.test(x)), "details_url to the skipped twin run");
  // the real skipped twin job, reported honestly, is skipped (not a pass)
  assert.ok(evalH({ repo: "o/r", headSha: SHA, files: ["x"], manifest: twinManifest, checkRuns: bind([cr(142666323411, "postgres-integration", TWIN, { conclusion: "skipped" })]) }).some(x => /conclusion skipped/.test(x)));
  // the job exists but the check run claims another conclusion, name or head
  assert.ok(verdict([cr(142676357755, "postgres-integration", RUN, { conclusion: "neutral" })]).length);
  assert.ok(verdict([cr(142676357755, "other-name", RUN)]).length);
  assert.ok(verdict([cr(142676357755, "postgres-integration", RUN, { head_sha: OLD })]).length);
  // api failures, no run id in the url, another app (never fetched)
  assert.ok(verdict([cr(1, "postgres-integration", 777)]).some(x => /expected 1 run/.test(x)), "unreadable run");
  assert.ok(verdict([cr(1, "postgres-integration", RUN, { details_url: "https://example.com/x" })]).some(x => /expected 1 run/.test(x)), "no run id");
  assert.ok(verdict([cr(142676357755, "postgres-integration", RUN, { app: { id: 1 } })]).some(x => /expected 1 run/.test(x)), "another app");
  assert.ok(verdict([cr(142676357755, "postgres-integration", RUN, { app: null })]).some(x => /expected 1 run/.test(x)), "no app");
});

test("head verification (review 6): an unproven GitHub Actions run of a required name on the head is a problem, even next to a proven success", () => {
  const base = { repo: "o/r", headSha: "a".repeat(40), files: ["x"], manifest };
  const good = run("ci-guard");
  assert.deepStrictEqual(evalH({ ...base, checkRuns: [good] }), []);
  // a failing run whose proof failed (jobOk false) next to a proven success: refused
  assert.ok(evalH({ ...base, checkRuns: [good, { ...run("ci-guard", undefined, "completed", "failure"), jobOk: false }] }).some(x => /ci-guard: a GitHub Actions check run \(completed\/failure\) could not be proven/.test(x)));
  // an in-progress run whose workflow run could not be read (no path, no run fields) next to a proven success: refused
  assert.ok(evalH({ ...base, checkRuns: [good, { name: "ci-guard", status: "in_progress", conclusion: null, headSha: "a".repeat(40), appId: head.GITHUB_ACTIONS_APP_ID }] }).some(x => /ci-guard: a GitHub Actions check run \(in_progress\) could not be proven/.test(x)));
  // another app's run of the same name stays ignored (it never counts and cannot hide anything), and an unproven run of an OLDER sha is not about this head
  assert.deepStrictEqual(evalH({ ...base, checkRuns: [good, { ...run("ci-guard", undefined, "completed", "failure"), appId: 99999 }, { ...run("ci-guard", "b".repeat(40), "completed", "failure"), jobOk: false }] }), []);
});
test("head verification (review 6, provenance mutations): every missing proof in bindRuns kills the run", () => {
  const SHA = "c".repeat(40), RUN = 77;
  const good = { id: 5, run_id: RUN, name: "ci-guard", head_sha: SHA, status: "completed", conclusion: "success" };
  const mk = (jobMut, runMut = {}) => head.bindRuns([{ id: 5, name: "ci-guard", head_sha: SHA, status: "completed", conclusion: "success", app: { id: 15368 }, details_url: `https://github.com/o/r/actions/runs/${RUN}/job/5` }], {
    repo: "o/r", api: () => ({ path: ".github/workflows/verification.yml", event: "pull_request", head_sha: SHA, repository: { full_name: "o/r" }, ...runMut }), pages: (e, pick) => pick({ jobs: [{ ...good, ...jobMut }] }) })[0];
  const verdict = r => evalH({ repo: "o/r", headSha: SHA, files: ["x"], manifest: { checks: [{ name: "ci-guard", count: 1, paths: ["**"], workflows: [".github/workflows/verification.yml"] }] }, checkRuns: [r] });
  assert.deepStrictEqual(verdict(mk({})), []);
  for (const [k, v] of Object.entries({ id: 6, run_id: 78, name: "other", head_sha: "d".repeat(40), status: "in_progress", conclusion: "failure" })) assert.ok(verdict(mk({ [k]: v })).length, "job " + k);
  assert.ok(verdict(mk({}, { repository: { full_name: "evil/fork" } })).length, "run repository");
  assert.ok(verdict(mk({}, { head_sha: "d".repeat(40) })).length, "run head");
  assert.ok(verdict(mk({}, { event: "workflow_dispatch" })).length, "run event");
  assert.ok(verdict(mk({}, { path: ".github/workflows/evil.yml" })).length, "run path");
});
