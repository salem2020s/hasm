// Regression tests of the hardened merge-gate logic (OWNER-2026-12-04-CI-GATE-HARDENING, docs/CI-GATE-HARDENING.md).
// T1..T5 are the five false greens reproduced by docs/review-records/CI-GATE-AUDIT-2026-12-04.md section 7; each must now be refused. The rest are edge cases of the same gate.
"use strict";
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");
const head = require("../verify-head.js");

const ROOT = path.resolve(__dirname, "../../..");
const manifest = JSON.parse(fs.readFileSync(path.join(ROOT, ".github/required-checks.json"), "utf8"));
const H = "e9ae1e92f0648c5163c687999ebccac1c954e462", OLD = "1".repeat(40), TIP = "9".repeat(40), repo = "salem2020s/hasm";
const WF = { "backend-build-test": "backend", "postgres-integration": "backend", "frontend-build-test": "frontend", "e2e-smoke": "frontend", "ui-geometry": "ui-geometry", "desktop-build": "desktop",
  "picomatch-policy-validation": "picomatch-validation", "picomatch-artifact-inspection": "picomatch-validation", "e2e-fullstack": "e2e-fullstack" };
let nextRun = 1000;
const run = (name, status = "completed", conclusion = "success", extra = {}) => ({ name, status, conclusion: status === "completed" ? conclusion : null, headSha: H, appId: head.GITHUB_ACTIONS_APP_ID,
  workflowPath: `.github/workflows/${WF[name] || "verification"}.yml`, runRepo: repo, runHeadSha: H, runEvent: "pull_request", jobOk: true, runId: ++nextRun * 10, attempt: 1, ...extra });
const VER = ["docs-traceability", "ci-guard", "secret-scan", "dependency-scan", "guard-selftest"];
const FE = ["frontend-build-test", "e2e-smoke", "ui-geometry", "desktop-build", "picomatch-policy-validation", "picomatch-artifact-inspection", "e2e-fullstack"];
const BE = ["backend-build-test", "postgres-integration"];
const green = names => names.map(n => run(n));
const baseOk = { ref: "main", tipSha: TIP, behindBy: 0 };
const feFiles = ["src/frontend/apps/web/src/pages/CashVouchers.tsx", "docs/DECISIONS.md"];
const ev = (o) => head.evaluate({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: [], checkRuns: [], ...o });
const refused = (p, re, msg) => assert.ok(p.some(x => re.test(x)), (msg || String(re)) + "\n" + p.join("\n"));

test("RM-2: ui-geometry is required on frontend paths (missing or red is refused) and not required on a documentation-only change", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "ui-geometry"))];
  refused(ev({ files: feFiles, checkRuns: rest }), /ui-geometry: expected 1 run/);
  refused(ev({ files: feFiles, checkRuns: [...rest, run("ui-geometry", "completed", "failure")] }), /ui-geometry: conclusion failure/);
  refused(ev({ files: feFiles, checkRuns: [...rest, run("ui-geometry", "completed", "skipped")] }), /ui-geometry/);
  assert.deepStrictEqual(ev({ files: feFiles, checkRuns: [...rest, run("ui-geometry")] }), []);
  assert.deepStrictEqual(ev({ files: ["src/frontend/e2e-geometry/known-gaps.json"], checkRuns: [...rest, run("ui-geometry")] }), []);
  assert.ok(!ev({ files: ["docs/DECISIONS.md"], checkRuns: green(VER) }).some(x => /ui-geometry/.test(x)));
});

test("baseline: a frontend pull request with every applicable check green is accepted (PR 474 shape)", () => {
  assert.deepStrictEqual(ev({ files: feFiles, checkRuns: [...green(VER), ...green(FE)] }), []);
  assert.deepStrictEqual(ev({ files: ["docs/X.md"], checkRuns: green(VER) }), [], "a docs-only PR needs only the always-on checks");
});

// ---- the five audited false greens ----
test("T1: e2e-fullstack FAILED on the head is refused (it is a mandatory check now)", () => {
  refused(ev({ files: feFiles, checkRuns: [...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "completed", "failure")] }), /e2e-fullstack: conclusion failure/);
});
test("T2: e2e-fullstack still in_progress is refused, and is waitable", () => {
  const r = head.evaluateDetailed({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: feFiles, checkRuns: [...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "in_progress")] });
  assert.ok(r.problems.some(p => /e2e-fullstack: still in_progress/.test(p.msg) && p.wait === true));
  assert.ok(manifest.checks.some(c => c.name === "e2e-fullstack" && c.workflows.join() === ".github/workflows/e2e-fullstack.yml"));
});
test("T3: a rename out of src/backend (backend checks failed) is refused: the old path counts", () => {
  const files = [{ filename: "docs/X.cs", previous_filename: "src/backend/X.cs", status: "renamed" }];
  const checks = [...green(VER), run("backend-build-test", "completed", "failure"), run("postgres-integration", "completed", "failure")];
  const p = ev({ files, checkRuns: checks });
  refused(p, /backend-build-test: conclusion failure/); refused(p, /postgres-integration: conclusion failure/);
  refused(ev({ files, checkRuns: green(VER) }), /backend-build-test: expected 1 run/, "no backend run at all");
  // the live path always supplies the REST objects (they carry previous_filename); plain strings stay supported for legacy callers
  assert.deepStrictEqual(head.touchedNames([{ filename: "a", previous_filename: "b" }, "c", null]), ["a", "b", "c"]);
});
test("T4: a short --expect-sha is refused (no prefix matching)", () => {
  for (const s of ["e", "e9ae1e9", H.slice(0, 39), H.toUpperCase(), H + "0"]) refused(ev({ expectSha: s, files: ["docs/X.md"], checkRuns: green(VER) }), /--expect-sha must be a full 40-character|differs from the expected/, s);
  refused(ev({ expectSha: "e", files: ["docs/X.md"], checkRuns: green(VER) }), /differs from the expected/);
});
test("T5: an omitted --expect-sha is refused", () => {
  for (const s of [undefined, null, ""]) refused(ev({ expectSha: s, files: ["docs/X.md"], checkRuns: green(VER) }), /--expect-sha is mandatory/);
});
test("T4/T5 on the command line: usage error (exit 2) for a missing or short SHA, before any GitHub access", () => {
  const cli = args => spawnSync(process.execPath, [path.join(ROOT, "tools/verify/verify-head.js"), ...args], { encoding: "utf8", env: { ...process.env, PATH: "/nonexistent" } });
  for (const args of [["--pr", "1"], ["--pr", "1", "--expect-sha", "abc1234"], ["--pr", "1", "--expect-sha", H.toUpperCase()], ["--pr", "1", "--expect-sha"], ["--pr", "1", "--expect-sha", "--wait", "5"]]) {
    const r = cli(args); assert.strictEqual(r.status, 2, args.join(" ") + r.stderr); assert.match(r.stderr, /--expect-sha/);
  }
  assert.strictEqual(cli(["--pr", "x", "--expect-sha", H]).status, 2, "a non-numeric PR");
  assert.strictEqual(cli(["--pr", "1", "--expect-sha", H, "--wait", "99999"]).status, 2, "wait above the maximum");
});
test("CLI --input: a refusal exits 1 and the manifest path of the TRUSTED checkout (next to the script) is printed, not the current directory's", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-vh-"));
  try {
    fs.mkdirSync(path.join(dir, ".github")); fs.writeFileSync(path.join(dir, ".github/required-checks.json"), JSON.stringify({ checks: [] }));   // a weakened manifest in the cwd must be ignored
    const input = path.join(dir, "in.json"); fs.writeFileSync(input, JSON.stringify({ repo, headSha: H, files: ["docs/X.md"], base: baseOk, checkRuns: [] }));
    const r = spawnSync(process.execPath, [path.join(ROOT, "tools/verify/verify-head.js"), "--expect-sha", H, "--input", input], { cwd: dir, encoding: "utf8" });
    assert.strictEqual(r.status, 1, r.stdout + r.stderr);
    assert.ok(r.stdout.includes(path.join(ROOT, ".github", "required-checks.json")), r.stdout);
    assert.match(r.stderr, /docs-traceability: expected 1 run/);
  } finally { fs.rmSync(dir, { recursive: true, force: true }); }
});

// ---- F-5 up to date, F-3/F-9 files ----
test("F-5: the head must contain the current base tip", () => {
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER), base: { ref: "main", tipSha: TIP, behindBy: 1 } }), /does not contain the current main tip 9999999/);
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER), base: undefined }), /could not determine whether the head contains/);
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER), base: { ref: "main", behindBy: NaN } }), /could not determine/);
});
test("F-3: deleted files count under their name, backend/test paths are required, and every changed file must be listed", () => {
  refused(ev({ files: [{ filename: "tests/Old.cs", status: "removed" }], checkRuns: green(VER) }), /postgres-integration: expected 1 run/);
  refused(ev({ files: [{ filename: "assets/branding/x.svg", previous_filename: "docs/x.svg", status: "renamed" }], checkRuns: green(VER) }), /frontend-build-test: expected 1 run/);
  assert.deepStrictEqual(ev({ files: [{ filename: "docs/a.md" }], changedFiles: 1, checkRuns: green(VER) }), []);
  refused(ev({ files: [{ filename: "docs/a.md" }], changedFiles: 2, checkRuns: green(VER) }), /only 1 of the 2 changed files/);
  refused(ev({ files: [{ filename: "docs/a.md" }], changedFiles: undefined, checkRuns: green(VER) }), /number of changed files .* unknown/);
});
test("F-9: the 3000-file REST cap is a hard error, by declared count and by listing length", () => {
  const many = Array.from({ length: 3000 }, (_, i) => ({ filename: `docs/f${i}.md` }));
  refused(ev({ files: many.slice(0, 2999), changedFiles: 3000, checkRuns: green(VER) }), /at or above the REST listing limit of 3000/);
  refused(ev({ files: many, changedFiles: 2999, checkRuns: green(VER) }), /reached the REST limit/);
  refused(ev({ files: many, checkRuns: green(VER) }), /reached the REST limit/, "even without a declared count");
  assert.deepStrictEqual(ev({ files: many.slice(0, 2999), changedFiles: 2999, checkRuns: green(VER) }), []);
});

// ---- state classification (F-1, F-8 and the owner's fail-closed list) ----
test("every non-success conclusion of a mandatory check is refused (cancelled, neutral, timed_out, stale, action_required, failure, startup_failure)", () => {
  for (const c of ["cancelled", "neutral", "timed_out", "stale", "action_required", "failure", "startup_failure"]) {
    const p = ev({ files: feFiles, checkRuns: [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke")), run("e2e-smoke", "completed", c)] });
    refused(p, new RegExp(`e2e-smoke: conclusion ${c}`), c);
  }
});
test("queued, in_progress, waiting and a status/conclusion mismatch (PR 452 shape: in_progress + success) are pending, never green", () => {
  for (const s of ["queued", "in_progress", "waiting", "pending"]) refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), run("docs-traceability", s)] }), new RegExp(`docs-traceability: still ${s}`));
  const odd = { ...run("docs-traceability"), status: "in_progress", conclusion: "success" };
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), odd] }), /docs-traceability: still in_progress/);
});
test("a missing check, a check only on an older SHA and a check of another app, workflow, repository or event are refused", () => {
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER.slice(1)) }), /docs-traceability: expected 1 run/);
  const stale = { ...run("docs-traceability"), headSha: OLD, runHeadSha: OLD };
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), stale] }), /docs-traceability: expected 1 run\(s\) on e9ae1e9, found 0 \(others belong to an older SHA\)/);
  for (const mut of [{ appId: 1 }, { workflowPath: ".github/workflows/evil.yml" }, { runRepo: "evil/fork" }, { runEvent: "workflow_dispatch" }, { jobOk: false }, { runHeadSha: OLD }]) {
    const p = ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), { ...run("docs-traceability"), ...mut }] });
    refused(p, /docs-traceability: (expected 1 run|a GitHub Actions check run)/, JSON.stringify(mut));
  }
});
test("a pull request that is not open is refused", () => refused(ev({ state: "closed", files: ["docs/X.md"], checkRuns: green(VER) }), /is closed, not open/));

// ---- skipped: conditional skips versus missing execution; ambiguous names ----
test("skipped self-hosted twin next to the real hosted run: accepted; skipped everywhere: refused; twin skipped + hosted failed: refused", () => {
  const twin = n => run(n, "completed", "skipped", { workflowPath: ".github/workflows/verification-selfhosted.yml" });
  assert.deepStrictEqual(ev({ files: ["docs/X.md"], checkRuns: [...green(VER), ...VER.map(twin)] }), []);
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), twin("docs-traceability")] }), /docs-traceability: conclusion skipped/);
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), twin("docs-traceability"), run("docs-traceability", "completed", "failure")] }), /docs-traceability: conclusion failure/);
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.slice(1)), twin("docs-traceability"), run("docs-traceability", "in_progress")] }), /docs-traceability: still in_progress/);
});
test("a path-filtered check whose paths the pull request does not touch is legitimately absent; a touched one that never ran is refused", () => {
  assert.deepStrictEqual(ev({ files: ["docs/X.md"], checkRuns: green(VER) }), []);
  const p = ev({ files: ["src/backend/a.cs"], checkRuns: [...green(VER), run("backend-build-test")] });
  refused(p, /postgres-integration: expected 1 run/); assert.ok(!p.some(x => /frontend|desktop|picomatch|e2e-smoke/.test(x)), p.join("\n"));
});
test("duplicate names: two non-skipped runs of the same name from different workflows must both pass", () => {
  const m = { checks: [{ name: "x", count: 1, paths: ["**"], workflows: [".github/workflows/a.yml", ".github/workflows/b.yml"] }] };
  const mk = (wfp, conclusion) => ({ ...run("x", "completed", conclusion), workflowPath: wfp });
  const o = { manifest: m, files: ["f"] };
  assert.deepStrictEqual(ev({ ...o, checkRuns: [mk(".github/workflows/a.yml", "success")] }), []);
  refused(ev({ ...o, checkRuns: [mk(".github/workflows/a.yml", "success"), mk(".github/workflows/b.yml", "failure")] }), /x: conclusion failure/);
  assert.deepStrictEqual(ev({ ...o, checkRuns: [mk(".github/workflows/a.yml", "success"), mk(".github/workflows/b.yml", "skipped")] }), []);
});

// ---- F-8 attempts and re-runs ----
test("re-run after failure: the newest attempt decides, the failed one is a visible warning (an error with --strict-attempts)", () => {
  const R = 4242;
  const a1 = run("e2e-smoke", "completed", "failure", { runId: R, attempt: 1 }), a2 = run("e2e-smoke", "completed", "success", { runId: R, attempt: 2 });
  const o = { repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: feFiles, checkRuns: [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke")), a1, a2] };
  const r = head.evaluateDetailed(o);
  assert.deepStrictEqual(r.problems, []); assert.ok(r.warnings.some(w => /e2e-smoke: an earlier run 4242 attempt 1 ended completed\/failure and was superseded by run 4242 attempt 2/.test(w)), r.warnings.join());
  refused(head.evaluate({ ...o, strictAttempts: true }), /--strict-attempts/);
  // the order of the listing does not matter
  assert.deepStrictEqual(head.evaluateDetailed({ ...o, checkRuns: [a2, a1, ...o.checkRuns.slice(0, -2)] }).problems, []);
  // a re-run that fails again, is cancelled or is still running is NOT green, whatever the first attempt said
  for (const [st, c, re] of [["completed", "failure", /conclusion failure/], ["completed", "cancelled", /conclusion cancelled/], ["in_progress", null, /still in_progress/]]) {
    const first = run("e2e-smoke", "completed", "success", { runId: R, attempt: 1 }), second = run("e2e-smoke", st, c, { runId: R, attempt: 2 });
    refused(head.evaluate({ ...o, checkRuns: [...o.checkRuns.slice(0, -2), first, second] }), re, st + c);
  }
});
test("a run superseded by a newer run of the same workflow on the same head (label event cancelled the first) does not block; the cancelled newest does", () => {
  const first = run("ci-guard", "completed", "cancelled", { runId: 100 }), second = run("ci-guard", "completed", "success", { runId: 200 });
  assert.deepStrictEqual(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.filter(n => n !== "ci-guard")), first, second] }), []);
  refused(ev({ files: ["docs/X.md"], checkRuns: [...green(VER.filter(n => n !== "ci-guard")), { ...first, runId: 300 }, second] }), /ci-guard: conclusion cancelled/);
});
test("the gate never evaluates itself: a manifest listing merge-gate is refused, and a check run named merge-gate is ignored", () => {
  const bad = { checks: [...manifest.checks, { name: "merge-gate", count: 1, paths: ["**"], workflows: [".github/workflows/merge-gate.yml"] }] };
  refused(ev({ manifest: bad, files: ["docs/X.md"], checkRuns: green(VER) }), /must not list the gate itself/);
  assert.ok(!manifest.checks.some(c => c.name === head.GATE_NAME), "the committed manifest does not list the gate");
  assert.deepStrictEqual(ev({ files: ["docs/X.md"], checkRuns: [...green(VER), run("merge-gate", "in_progress")] }), []);
});
test("a manifest check without a workflow binding and a missing manifest fail closed", () => {
  refused(ev({ manifest: { checks: [{ name: "x", paths: ["**"] }] }, files: ["a"] }), /names no workflow file/);
  refused(ev({ manifest: undefined, files: ["a"] }), /manifest is missing or malformed/);
});

// ---- complete manifest coverage ----
test("the committed manifest covers backend, PostgreSQL, frontend, e2e, desktop, security, picomatch and the always-on checks, each bound to its workflow", () => {
  const by = Object.fromEntries(manifest.checks.map(c => [c.name, c]));
  for (const n of [...VER, ...BE, ...FE]) assert.ok(by[n], `manifest lists ${n}`);
  assert.strictEqual(manifest.gate.name, "merge-gate"); assert.strictEqual(manifest.gate.integrationId, 15368);
  for (const n of ["src/backend/a.cs", "tests/a.cs"]) assert.ok(head.touches([n], by["postgres-integration"].paths));
  assert.ok(head.touches(["src/desktop/x.rs"], by["desktop-build"].paths) && head.touches(["tools/verify/verify-head.js"], by["picomatch-policy-validation"].paths));
  assert.ok(head.touches([".github/workflows/e2e-fullstack.yml"], by["e2e-fullstack"].paths));
});

// ---- the gate loop: wait, timeout, transitions, no indefinite wait ----
const clock = () => { let t = 0; return { now: () => t, sleep: ms => { t += ms; }, get t() { return t; } }; };
const feData = (checkRuns, extra = {}) => ({ repo, headSha: H, defaultBranch: "main", files: feFiles, changedFiles: 2, base: baseOk, state: "open", workflowRuns: [], checkRuns, ...extra });
const gate = (seq, opts = {}) => { const c = clock(); let i = 0; const r = head.runGate({ collectFn: () => { const d = seq[Math.min(i++, seq.length - 1)]; if (d instanceof Error) throw d; return d; }, expectSha: H, manifest, waitSeconds: 600, intervalSeconds: 30, graceSeconds: 120, sleep: c.sleep, now: c.now, ...opts }); return { ...r, time: c.t, reads: i }; };
test("gate: pending -> success returns 0 after polling", () => {
  const pend = feData([...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "in_progress")]), ok = feData([...green(VER), ...green(FE)]);
  const r = gate([pend, pend, ok]); assert.strictEqual(r.code, 0); assert.strictEqual(r.polls, 3); assert.strictEqual(r.time, 60000);
});
test("gate: pending -> failure fails at once (no waiting for the timeout)", () => {
  const pend = feData([...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "in_progress")]), bad = feData([...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "completed", "failure")]);
  const r = gate([pend, bad]); assert.strictEqual(r.code, 1); assert.strictEqual(r.polls, 2); refused(r.problems, /e2e-fullstack: conclusion failure/);
});
test("gate: a check that stays pending times out at the hard deadline and fails closed (bounded, never indefinite)", () => {
  const pend = feData([...green(VER), ...green(FE.slice(0, 5)), run("e2e-fullstack", "queued")]);
  const r = gate([pend], { waitSeconds: 100, intervalSeconds: 30 }); assert.strictEqual(r.code, 1); assert.strictEqual(r.timedOut, true); assert.ok(r.time >= 100000 && r.time <= 100000 + 30000, "time " + r.time);
  refused(r.problems, /timed out after 100 s/); assert.ok(r.polls <= 5);
  assert.strictEqual(gate([pend], { waitSeconds: 0 }).polls, 1, "single shot never sleeps");
});
test("gate: terminal problems never wait (cancelled, neutral, skipped everywhere, behind base, head moved, unknown file count)", () => {
  const okRuns = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  for (const d of [feData([...okRuns, run("e2e-smoke", "completed", "cancelled")]), feData([...okRuns, run("e2e-smoke", "completed", "neutral")]), feData([...okRuns, run("e2e-smoke", "completed", "skipped")]),
    feData([...okRuns, run("e2e-smoke")], { base: { ref: "main", tipSha: TIP, behindBy: 2 } }), feData([...okRuns, run("e2e-smoke")], { headSha: OLD }), feData([...okRuns, run("e2e-smoke")], { changedFiles: undefined })]) {
    const r = gate([d]); assert.strictEqual(r.code, 1); assert.strictEqual(r.polls, 1); assert.strictEqual(r.time, 0);
  }
});
test("gate: stale SHA (checks exist only for an older head) is refused immediately when no workflow is pending", () => {
  const stale = [...green(VER), ...green(FE)].map(r => ({ ...r, headSha: OLD, runHeadSha: OLD }));
  const r = gate([feData(stale, { workflowRuns: [{ path: ".github/workflows/frontend.yml", status: "completed" }, { path: ".github/workflows/verification.yml", status: "completed" }, { path: ".github/workflows/desktop.yml", status: "completed" }, { path: ".github/workflows/picomatch-validation.yml", status: "completed" }, { path: ".github/workflows/e2e-fullstack.yml", status: "completed" }] })]);
  assert.strictEqual(r.code, 1); assert.strictEqual(r.polls, 1); refused(r.problems, /expected 1 run\(s\) on e9ae1e9, found 0/);
});
test("gate: a missing check waits only while its workflow is running or inside the start grace; after the grace without any run it fails", () => {
  const wfAll = st => ["frontend", "desktop", "picomatch-validation", "e2e-fullstack", "verification"].map(w => ({ path: `.github/workflows/${w}.yml`, status: st }));
  const withoutSmoke = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  // workflow running (job not created yet): waits, then succeeds
  const ok = [...withoutSmoke, run("e2e-smoke")];
  const r1 = gate([feData(withoutSmoke, { workflowRuns: wfAll("in_progress") }), feData(ok)]); assert.strictEqual(r1.code, 0); assert.strictEqual(r1.polls, 2);
  // no workflow at all: waits inside the 120 s grace, then fails as never started
  const none = feData(withoutSmoke, { workflowRuns: wfAll("completed").filter(w => !/frontend/.test(w.path)) });
  const r2 = gate([none], { graceSeconds: 120, waitSeconds: 1000 }); assert.strictEqual(r2.code, 1); assert.ok(!r2.timedOut, "failed at the grace end, not at the timeout"); assert.ok(r2.time >= 120000 && r2.time < 200000, "time " + r2.time);
  refused(r2.problems, /e2e-smoke: expected 1 run/);
  // workflow finished without the job: terminal at once
  const r3 = gate([feData(withoutSmoke, { workflowRuns: wfAll("completed") })]); assert.strictEqual(r3.code, 1); assert.strictEqual(r3.polls, 1);
});
test("gate: re-run after failure inside the loop (attempt 1 failed, attempt 2 running, then success)", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  const f = run("e2e-smoke", "completed", "failure", { runId: 7, attempt: 1 });
  const rerun = feData([...rest, f, run("e2e-smoke", "in_progress", null, { runId: 7, attempt: 2 })]), done = feData([...rest, f, run("e2e-smoke", "completed", "success", { runId: 7, attempt: 2 })]);
  const r = gate([rerun, done]); assert.strictEqual(r.code, 0); assert.ok(r.warnings.some(w => /attempt 1 ended completed\/failure/.test(w)));
});
test("gate: read errors are retried at most twice (three consecutive errors fail closed), a single-shot read error fails", () => {
  const ok = feData([...green(VER), ...green(FE)]);
  assert.strictEqual(gate([new Error("HTTP 502"), new Error("HTTP 502"), ok]).code, 0);
  const r = gate([new Error("HTTP 502\nbody")]); assert.strictEqual(r.code, 1); assert.strictEqual(r.polls, 3); refused(r.problems, /could not read GitHub data: HTTP 502/);
  assert.strictEqual(gate([new Error("x"), ok], { waitSeconds: 0 }).code, 1);
});
test("gate: an incomplete check-run listing waits and then times out (fail closed)", () => {
  const d = feData([...green(VER), ...green(FE)], { listingProblem: "only 100 of 140 check runs of the head could be listed (fail closed)" });
  const r = gate([d], { waitSeconds: 60 }); assert.strictEqual(r.code, 1); assert.strictEqual(r.timedOut, true); refused(r.problems, /only 100 of 140/);
});

// ---- collect(): the live read path with REST-shaped fixtures ----
function fakeGithub({ files, changed, behind = 0, checkRuns, jobsOf, runsInfo, workflowRuns = [], prState = "open", totalOverride }) {
  const api = e => {
    let m;
    if ((m = /^repos\/o\/r\/pulls\/7$/.exec(e))) return { state: prState, changed_files: changed, head: { sha: H }, base: { ref: "main" } };
    if (e === "repos/o/r") return { default_branch: "main" };
    if (/^repos\/o\/r\/branches\/main$/.test(e)) return { commit: { sha: TIP } };
    if (/^repos\/o\/r\/compare\/[0-9a-f]{40}\.\.\.[0-9a-f]{40}$/.test(e)) return { status: behind ? "diverged" : "ahead", behind_by: behind };
    if (/check-runs\?filter=all&per_page=1$/.test(e)) return { total_count: totalOverride === undefined ? checkRuns.length : totalOverride };
    if ((m = /^repos\/o\/r\/actions\/runs\/(\d+)$/.exec(e)) && runsInfo[m[1]]) return runsInfo[m[1]];
    throw new Error("HTTP 404 " + e);
  };
  const pages = (e, pick) => {
    if (/pulls\/7\/files\?per_page=100$/.test(e)) return pick(files);
    if (/check-runs\?filter=all&per_page=100$/.test(e)) return pick({ check_runs: checkRuns });
    if (/actions\/runs\?head_sha=/.test(e)) return pick({ workflow_runs: workflowRuns });
    const m = /actions\/runs\/(\d+)\/jobs\?filter=all/.exec(e); if (m && jobsOf[m[1]]) return pick({ jobs: jobsOf[m[1]] });
    throw new Error("HTTP 404 " + e);
  };
  return { api, pages };
}
test("collect: reads the rename source, the declared count, the base containment, all attempts, and binds runs (end to end through evaluate)", () => {
  const m = { checks: [{ name: "backend-build-test", count: 1, paths: ["src/backend/**"], workflows: [".github/workflows/backend.yml"] }, { name: "ci-guard", count: 1, paths: ["**"], workflows: [".github/workflows/verification.yml"] }] };
  const RUN1 = 555, RUN2 = 556, CI = 777;
  const job = (id, run_id, name, conclusion, attempt) => ({ id, run_id, name, head_sha: H, status: "completed", conclusion, run_attempt: attempt });
  const cr = (id, name, runId, conclusion) => ({ id, name, head_sha: H, status: "completed", conclusion, app: { id: 15368 }, details_url: `https://github.com/o/r/actions/runs/${runId}/job/${id}` });
  const info = (p) => ({ path: p, event: "pull_request", head_sha: H, repository: { full_name: "o/r" } });
  const gh = fakeGithub({
    files: [{ filename: "docs/X.cs", previous_filename: "src/backend/X.cs", status: "renamed" }], changed: 1,
    checkRuns: [cr(11, "backend-build-test", RUN1, "failure"), cr(12, "backend-build-test", RUN1, "success"), cr(13, "ci-guard", CI, "success"), cr(14, "unrelated", CI, "failure")],
    jobsOf: { [RUN1]: [job(11, RUN1, "backend-build-test", "failure", 1), job(12, RUN1, "backend-build-test", "success", 2)], [CI]: [job(13, CI, "ci-guard", "success", 1)] },
    runsInfo: { [RUN1]: info(".github/workflows/backend.yml"), [CI]: info(".github/workflows/verification.yml") }, workflowRuns: [{ id: RUN1, path: ".github/workflows/backend.yml", status: "completed", head_sha: H, repository: { full_name: "o/r" } }],
  });
  const data = head.collect({ ...gh, repo: "o/r", pr: "7", manifest: m });
  assert.deepStrictEqual(data.files[0].previous_filename, "src/backend/X.cs"); assert.strictEqual(data.changedFiles, 1); assert.strictEqual(data.base.behindBy, 0); assert.strictEqual(data.checkRuns.length, 3, "unrelated names are not bound");
  const r = head.evaluateDetailed({ ...data, expectSha: H, manifest: m });
  assert.deepStrictEqual(r.problems, []); assert.strictEqual(r.warnings.length, 1, "the failed first attempt is reported");
  // the same data without the rename source would not need backend-build-test: prove the source is what makes it required
  const noRename = head.evaluate({ ...data, files: [{ filename: "docs/X.cs" }], expectSha: H, manifest: m, checkRuns: data.checkRuns.filter(x => x.name === "ci-guard") });
  assert.deepStrictEqual(noRename, []);
  const withRename = head.evaluate({ ...data, expectSha: H, manifest: m, checkRuns: data.checkRuns.filter(x => x.name === "ci-guard") });
  refused(withRename, /backend-build-test: expected 1 run/);
});
test("collect: a behind base, a closed PR and a truncated check-run listing are reported", () => {
  const m = { checks: [{ name: "ci-guard", count: 1, paths: ["**"], workflows: [".github/workflows/verification.yml"] }] };
  const gh = fakeGithub({ files: [{ filename: "a" }], changed: 1, behind: 3, prState: "closed", checkRuns: [], totalOverride: 5, jobsOf: {}, runsInfo: {} });
  const data = head.collect({ ...gh, repo: "o/r", pr: "7", manifest: m });
  assert.strictEqual(data.base.behindBy, 3); assert.ok(data.listingProblem);
  const p = head.evaluate({ ...data, expectSha: H, manifest: m });
  refused(p, /behind by 3/); refused(p, /closed, not open/);
});

// ---- trusted checkout ----
test("trusted checkout: the tool must live on the base branch, never at the pull-request head", () => {
  const api = e => { if (e === "repos/o/r") return { default_branch: "main" }; if (/branches\/main$/.test(e)) return { commit: { sha: TIP } }; if (/compare\/(\w+)\.\.\.(\w+)$/.test(e)) return { status: e.includes(OLD) ? "ahead" : e.includes("a".repeat(40)) ? "diverged" : "behind" }; throw new Error("404"); };
  const t = (checkoutSha, headSha = H) => head.trustedCheckoutProblem({ api, repo: "o/r", baseRef: "main", checkoutSha, headSha });
  assert.strictEqual(t(TIP), null, "the base tip");
  assert.strictEqual(t(OLD), null, "an ancestor of the base tip");
  assert.match(t(H), /pull-request head/);
  assert.match(t("a".repeat(40)), /not on main/);
  assert.match(t("b".repeat(40)), /not on main/, "behind or unrelated");
  assert.match(t(""), /no readable commit/);
});

test("H-1: a pull request whose base is not the default branch is refused (retarget trick), and an unknown default branch fails closed", () => {
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER), base: { ref: "x", tipSha: TIP, behindBy: 0 } }), /targets "x", not the default branch "main"/);
  refused(ev({ files: ["docs/X.md"], checkRuns: green(VER), defaultBranch: undefined }), /default branch of the repository is unknown/);
  const api = e => (e === "repos/o/r" ? { default_branch: "main" } : { commit: { sha: TIP } });
  assert.match(head.trustedCheckoutProblem({ api, repo: "o/r", baseRef: "x", checkoutSha: TIP, headSha: H }), /targets "x", not the default branch "main"/);
  const gh = fakeGithub({ files: [{ filename: "a" }], changed: 1, checkRuns: [], jobsOf: {}, runsInfo: {} });
  assert.strictEqual(head.collect({ ...gh, repo: "o/r", pr: "7", manifest: { checks: [] } }).defaultBranch, "main");
});
test("M-2: a run started by workflow_dispatch (or schedule) on the head is terminal at once with the remedy, not a 45-minute wait", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "e2e-fullstack"))];
  const disp = run("e2e-fullstack", "completed", "success", { runEvent: "workflow_dispatch" });
  const r = head.evaluateDetailed({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: feFiles, checkRuns: [...rest, run("e2e-fullstack"), disp] });
  assert.ok(r.problems.some(p => /started by the event workflow_dispatch/.test(p.msg) && /push a new commit/.test(p.msg) && p.wait === false), JSON.stringify(r.problems));
  const g = gate([feData([...rest, run("e2e-fullstack"), disp])]); assert.strictEqual(g.code, 1); assert.strictEqual(g.polls, 1);
  // an unreadable run (no event known) stays a waitable read race
  const r2 = head.evaluateDetailed({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: feFiles, checkRuns: [...rest, run("e2e-fullstack"), { ...run("e2e-fullstack"), runEvent: undefined, jobOk: false }] });
  assert.ok(r2.problems.some(p => /could not be proven/.test(p.msg) && p.wait === true));
});

// ---- P3-4 option B (OWNER-2026-12-07-P3-4-AUTHORIZATION): a cancelled or skipped duplicate run that a superseding run replaces is pending, never a terminal failure ----
// Verified symptom: PR 575, merge-gate run 47713461939 attempt 1: verify-head failed after 13 s with "guard-selftest: conclusion cancelled" because the cancelled duplicate (concurrency) was the only run listed yet.
const wfr = (p, status, id, conclusion = status === "completed" ? "success" : null) => ({ id, path: `.github/workflows/${p}.yml`, status, conclusion });
const detail = (checkRuns, workflowRuns, extra = {}) => head.evaluateDetailed({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest, files: ["docs/X.md"], checkRuns, workflowRuns, ...extra });
const VERx = n => VER.filter(x => x !== n);
test("P3-4 B1: a cancelled latest run is PENDING while a newer run of its workflow exists (running, or finished but not yet listed); it is terminal when no successor exists", () => {
  const cancelled = run("guard-selftest", "completed", "cancelled", { runId: 100 });
  const rest = green(VERx("guard-selftest"));
  const wfVerif = (status, id) => [wfr("verification", status, id)];
  for (const wfs of [wfVerif("in_progress", 200), wfVerif("queued", 200), [wfr("verification", "completed", 200)]]) {
    const r = detail([...rest, cancelled], wfs);
    const p = r.problems.find(x => /guard-selftest: conclusion cancelled/.test(x.msg)); assert.ok(p, JSON.stringify(r.problems)); assert.strictEqual(p.wait, true, JSON.stringify(wfs));
  }
  // the superseded run itself (id 100) completing as cancelled is not a successor; an OLDER workflow run is not a successor either
  for (const wfs of [[wfr("verification", "completed", 100, "cancelled")], [wfr("verification", "completed", 50)], [], undefined]) {
    const p = detail([...rest, cancelled], wfs).problems.find(x => /guard-selftest: conclusion cancelled/.test(x.msg)); assert.ok(p); assert.strictEqual(p.wait, false, JSON.stringify(wfs));
  }
});
test("P3-4 B2: gate loop: cancelled duplicate then superseding run green -> exit 0 (the PR 575 shape); cancelled and never replaced -> fails; replacement that stays pending -> times out closed", () => {
  const cancelled = run("guard-selftest", "completed", "cancelled", { runId: 100 }), rest = green(VERx("guard-selftest"));
  const docs = (cr, wfs) => ({ repo, headSha: H, defaultBranch: "main", files: ["docs/X.md"], changedFiles: 1, base: baseOk, state: "open", workflowRuns: wfs, checkRuns: cr });
  const early = docs([...rest, cancelled], [wfr("verification", "queued", 200)]), later = docs([...rest, cancelled, run("guard-selftest", "completed", "success", { runId: 200 })], [wfr("verification", "completed", 200)]);
  const r = gate([early, early, later]); assert.strictEqual(r.code, 0, r.problems.join()); assert.strictEqual(r.polls, 3); assert.ok(r.warnings.some(w => /guard-selftest: an earlier run 100 attempt 1 ended completed\/cancelled and was superseded by run 200/.test(w)));
  const never = docs([...rest, cancelled], [wfr("verification", "completed", 100, "cancelled")]); const rn = gate([never]); assert.strictEqual(rn.code, 1); assert.strictEqual(rn.polls, 1); refused(rn.problems, /guard-selftest: conclusion cancelled/);
  const stuck = gate([early], { waitSeconds: 100 }); assert.strictEqual(stuck.code, 1); assert.strictEqual(stuck.timedOut, true); refused(stuck.problems, /guard-selftest: conclusion cancelled/); refused(stuck.problems, /timed out after 100 s/);
  // the superseding run FAILED: terminal at once, whatever the cancelled one said
  const bad = docs([...rest, cancelled, run("guard-selftest", "completed", "failure", { runId: 200 })], [wfr("verification", "completed", 200)]); const rb = gate([early, bad]); assert.strictEqual(rb.code, 1); assert.strictEqual(rb.polls, 2); refused(rb.problems, /guard-selftest: conclusion failure/);
});
test("P3-4 B3: a green or failed LATEST run always wins over an older cancelled one; a cancelled latest still wins over an older green one (never a false green)", () => {
  const rest = green(VERx("guard-selftest")), wfs = [wfr("verification", "completed", 300)];
  assert.deepStrictEqual(detail([...rest, run("guard-selftest", "completed", "cancelled", { runId: 100 }), run("guard-selftest", "completed", "success", { runId: 200 })], wfs).problems, []);
  refused(detail([...rest, run("guard-selftest", "completed", "cancelled", { runId: 100 }), run("guard-selftest", "completed", "failure", { runId: 200 })], wfs).problems.map(p => p.msg), /guard-selftest: conclusion failure/);
  const r = detail([...rest, run("guard-selftest", "completed", "success", { runId: 100 }), run("guard-selftest", "completed", "cancelled", { runId: 200 })], [wfr("verification", "completed", 200, "cancelled")]);
  const p = r.problems.find(x => /guard-selftest: conclusion cancelled/.test(x.msg)); assert.ok(p); assert.strictEqual(p.wait, false);
  // a cancelled latest run next to a still-running one of the same name never hides the running one
  refused(detail([...rest, run("guard-selftest", "completed", "cancelled", { runId: 100, workflowPath: ".github/workflows/verification.yml" }), run("guard-selftest", "in_progress", null, { runId: 100, attempt: 2 })], wfs).problems.map(p => p.msg), /guard-selftest: still in_progress/);
});
test("P3-4 B4: a skipped self-hosted twin never counts as the result of the required check: it neither fails a green hosted run nor satisfies a missing one; it waits only while the other mode's workflow may still produce the run", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  const hosted = (st = "completed", c = "success") => run("e2e-smoke", st, c, { runId: 500 });
  const twin = run("e2e-smoke", "completed", "skipped", { runId: 600, workflowPath: ".github/workflows/frontend-selfhosted.yml" });
  const fe = (cr, wfs, extra = {}) => detail(cr.concat(rest), wfs, { files: feFiles, ...extra });
  const wfBoth = [wfr("frontend", "completed", 500), wfr("frontend-selfhosted", "completed", 600, "skipped")];
  assert.deepStrictEqual(fe([hosted(), twin], wfBoth).problems, [], "hosted green + skipped twin");
  refused(fe([hosted("completed", "failure"), twin], wfBoth).problems.map(p => p.msg), /e2e-smoke: conclusion failure/);
  refused(fe([hosted("in_progress", null), twin], [wfr("frontend", "in_progress", 500), wfBoth[1]]).problems.map(p => p.msg), /e2e-smoke: still in_progress/);
  // only the skipped twin exists: both workflows finished -> terminal (skipped everywhere); hosted workflow running -> wait; hosted workflow not started yet -> wait only inside the grace
  const only = (wfs, inGrace) => fe([twin], wfs, { inGrace }).problems.find(p => /e2e-smoke: conclusion skipped/.test(p.msg));
  assert.strictEqual(only(wfBoth, true).wait, false, "finished everywhere");
  assert.strictEqual(only([wfr("frontend", "in_progress", 500), wfBoth[1]], false).wait, true, "hosted workflow running");
  assert.strictEqual(only([wfBoth[1]], true).wait, true, "hosted workflow not started yet, inside the grace");
  assert.strictEqual(only([wfBoth[1]], false).wait, false, "hosted workflow never started after the grace");
  assert.strictEqual(only([], true).wait, false, "no workflow information at all stays terminal");
  const g = gate([feData([...rest, twin], { workflowRuns: [wfBoth[1]] }), feData([...rest, twin, hosted()], { workflowRuns: wfBoth })]); assert.strictEqual(g.code, 0, g.problems.join()); assert.strictEqual(g.polls, 2);
  const g2 = gate([feData([...rest, twin], { workflowRuns: [wfBoth[1]] })], { graceSeconds: 60, waitSeconds: 1000 }); assert.strictEqual(g2.code, 1); assert.ok(!g2.timedOut); refused(g2.problems, /e2e-smoke: conclusion skipped/);
});
test("P3-4 R1/R2 (review M1): a skipped twin of the OTHER workflow (higher run id) is no successor of a cancelled run: terminal at once; a successor of the SAME workflow still waits", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  const canc = run("e2e-smoke", "completed", "cancelled", { runId: 100 });
  const twinWf = wfr("frontend-selfhosted", "completed", 150, "skipped");
  const p1 = detail([...rest, canc], [wfr("frontend", "completed", 100, "cancelled"), twinWf], { files: feFiles }).problems.find(x => /e2e-smoke: conclusion cancelled/.test(x.msg));
  assert.ok(p1); assert.strictEqual(p1.wait, false, "R1: only the skipped twin has a higher id");
  assert.strictEqual(detail([...rest, canc], [wfr("frontend", "completed", 100, "cancelled"), wfr("frontend-selfhosted", "in_progress", 150)], { files: feFiles }).problems.find(x => /e2e-smoke: conclusion cancelled/.test(x.msg)).wait, false, "an unfinished twin run is no successor either");
  const feD = wfs => feData([...rest, canc], { workflowRuns: wfs });
  const g = gate([feD([wfr("frontend", "completed", 100, "cancelled"), twinWf])], { waitSeconds: 2700 }); assert.strictEqual(g.code, 1); assert.strictEqual(g.polls, 1); assert.strictEqual(g.time, 0); assert.ok(!g.timedOut, "R2: fails at once, not at the timeout");
  const ok = feData([...rest, canc, run("e2e-smoke", "completed", "success", { runId: 200 })], { workflowRuns: [wfr("frontend", "completed", 200), twinWf] });
  const g2 = gate([feD([wfr("frontend", "queued", 200), twinWf]), ok]); assert.strictEqual(g2.code, 0, g2.problems.join()); assert.strictEqual(g2.polls, 2);
});
test("P3-4 L1: with a cancelled run and a required count of 2, a live failed run of the same check is reported at once (never hidden until the timeout)", () => {
  const m = { checks: [{ name: "x-check", count: 2, paths: ["**"], workflows: [".github/workflows/a.yml", ".github/workflows/b.yml"] }] };
  const mk = (c, id, w) => run("x-check", "completed", c, { runId: id, workflowPath: `.github/workflows/${w}.yml` });
  const r = head.evaluateDetailed({ repo, headSha: H, expectSha: H, defaultBranch: "main", base: baseOk, manifest: m, files: ["a"], checkRuns: [mk("cancelled", 100, "a"), mk("failure", 101, "b")], workflowRuns: [wfr("a", "queued", 300)] });
  assert.ok(r.problems.some(p => /x-check: conclusion failure/.test(p.msg) && p.wait === false), JSON.stringify(r.problems));
});
test("P3-4 N1: a CANCELLED run of a required check is reported even when the live runs already reach the count (green hosted run + cancelled twin run): terminal without a same-workflow successor, pending with one, never a green gate", () => {
  const rest = [...green(VER), ...green(FE.filter(n => n !== "e2e-smoke"))];
  const hosted = run("e2e-smoke", "completed", "success", { runId: 500 });
  const canc = run("e2e-smoke", "completed", "cancelled", { runId: 600, workflowPath: ".github/workflows/frontend-selfhosted.yml" });
  const find = wfs => detail([...rest, hosted, canc], wfs, { files: feFiles }).problems.find(x => /e2e-smoke: conclusion cancelled/.test(x.msg));
  const done = [wfr("frontend", "completed", 500), wfr("frontend-selfhosted", "completed", 600, "cancelled")];
  assert.strictEqual(find(done).wait, false, "no same-workflow successor: terminal");
  assert.strictEqual(find([...done, wfr("frontend", "completed", 700)]).wait, false, "a newer run of ANOTHER workflow is no successor");
  assert.strictEqual(find([...done, wfr("frontend-selfhosted", "queued", 700)]).wait, true, "a same-workflow successor: pending");
  const bad = feData([...rest, hosted, canc], { workflowRuns: done });
  const g = gate([bad]); assert.strictEqual(g.code, 1); assert.strictEqual(g.polls, 1); refused(g.problems, /e2e-smoke: conclusion cancelled/);
  const g2 = gate([feData([...rest, hosted, canc], { workflowRuns: [...done, wfr("frontend-selfhosted", "queued", 700)] })], { waitSeconds: 100 }); assert.strictEqual(g2.code, 1); assert.strictEqual(g2.timedOut, true);
});
