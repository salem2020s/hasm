"use strict";
// Offline tests for scripts/ops/pre-exit-audit.{js,sh} and scripts/ops/wait-ci.sh (no network: fixtures and a fake gh).
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawnSync } = require("child_process");

const OPS = path.resolve(__dirname, "..");
const SHA = "a".repeat(40), SHA2 = "b".repeat(40);
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), "peatest-"));
const put = (d, n, v) => fs.writeFileSync(path.join(d, n), typeof v === "string" ? v : JSON.stringify(v));
const green = { check_runs: [{ name: "x", status: "completed", conclusion: "success" }] };

function base(over = {}) {
  const d = tmp();
  put(d, "pulls.json", over.pulls || []);
  put(d, "main-runs.json", over.main || { workflow_runs: [] });
  put(d, "branches.json", over.branches || []);
  put(d, "ready.json", over.ready || { items: [] });
  for (const [k, v] of Object.entries(over.files || {})) put(d, k, v);
  return d;
}
const run = (d, extra = []) => spawnSync(process.execPath, [path.join(OPS, "pre-exit-audit.js"), "--data", d, ...extra], { encoding: "utf8" });
const pr = (n, sha = SHA) => ({ number: n, draft: false, title: "t", head: { sha, ref: `claude/p${n}` } });

test("nothing left and no agents: EXIT_ALLOWED", () => {
  const r = run(base());
  assert.equal(r.status, 0); assert.match(r.stdout, /^EXIT_ALLOWED: no eligible work remains/);
});
test("pending CI is never a reason to exit: EXIT_BLOCKED with wait-ci instruction", () => {
  const d = base({ pulls: [pr(7)], files: { [`checks-${SHA}.json`]: { check_runs: [{ name: "x", status: "in_progress", conclusion: null }] } } });
  const r = run(d);
  assert.equal(r.status, 10); assert.match(r.stdout, /PR_CI_PENDING/); assert.match(r.stdout, /wait-ci\.sh 7 a{40}/); assert.match(r.stdout, /Do not end the session/);
});
test("no check run yet counts as pending, not green", () => {
  const r = run(base({ pulls: [pr(7)] }));
  assert.equal(r.status, 10); assert.match(r.stdout, /no check run exists yet/);
});
test("failed check, merge-ready, needs-review and gates-open PRs are told apart", () => {
  const d = base({
    pulls: [pr(1, SHA), pr(2, SHA2), pr(3, "c".repeat(40)), pr(4, "d".repeat(40))],
    files: {
      [`checks-${SHA}.json`]: { check_runs: [{ name: "build", status: "completed", conclusion: "failure" }] },
      [`checks-${SHA2}.json`]: green, [`review-2.json`]: { records: ["docs/review-records/x.md"] }, "verify-2.json": { exit: 0 },
      [`checks-${"c".repeat(40)}.json`]: green, "review-3.json": { records: [] },
      [`checks-${"d".repeat(40)}.json`]: green, "review-4.json": { records: ["r.md"] }, "verify-4.json": { exit: 1 },
    },
  });
  const r = run(d);
  assert.equal(r.status, 10);
  assert.match(r.stdout, /PR_CI_FAILED\] PR #1.*failed checks: build/);
  assert.match(r.stdout, /PR_MERGE_READY\] PR #2/);
  assert.match(r.stdout, /PR_NEEDS_REVIEW\] PR #3/);
  assert.match(r.stdout, /PR_GATES_OPEN\] PR #4.*exit 1/);
});
test("failed main push run, branch without PR and delivered Local branch are actionable; branch with PR is not", () => {
  const d = base({
    main: { workflow_runs: [{ name: "Backend", conclusion: "failure", head_sha: SHA }, { name: "Docs", conclusion: "success", head_sha: SHA }] },
    branches: [{ name: "claude/x", ahead: 3, hasPr: false }, { name: "local/LW-1", ahead: 2, hasPr: false }, { name: "claude/y", ahead: 5, hasPr: true }, { name: "docs/z", ahead: 0, hasPr: false }],
  });
  const r = run(d);
  assert.match(r.stdout, /MAIN_CI_FAILED/); assert.match(r.stdout, /BRANCH_NO_PR\] claude\/x/); assert.match(r.stdout, /LOCAL_DELIVERED\] local\/LW-1/);
  assert.doesNotMatch(r.stdout, /claude\/y/); assert.doesNotMatch(r.stdout, /docs\/z/);
});
test("ready phases and unwired rows are eligible work; running agents block; idle slots are named against the owner-set cap", () => {
  const d = base({ ready: { items: [{ id: "3.9", title: "Phase", owner_open_mentions: [{ id: "OD-1" }] }] }, files: { "unwired.json": { rows: ["| item | wiring |"] } } });
  let r = run(d, ["--agents", "1", "--cap", "3"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /READY_PHASE\] roadmap ready: 3\.9/); assert.match(r.stdout, /UNWIRED/); assert.match(r.stdout, /AGENTS_RUNNING/); assert.match(r.stdout, /2 free subagent slot\(s\) of the operating cap 3/);
  r = run(base(), ["--agents", "2"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /AGENTS_RUNNING/); assert.doesNotMatch(r.stdout, /IDLE_SLOTS/);
});
test("a genuine recorded constraint allows exit; malformed or unknown constraints do not", () => {
  const d = base({ ready: { items: [{ id: "3.9", title: "Phase" }] } });
  let r = run(d, ["--constraint", "quota", "--evidence", "weekly usage limit reached per platform banner 2026-12-14"]);
  assert.equal(r.status, 0); assert.match(r.stdout, /EXIT_ALLOWED: recorded genuine constraint: quota/);
  r = run(d, ["--constraint", "quota", "--evidence", "tired"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /CONSTRAINT-REJECTED/);
  r = run(d, ["--constraint", "boredom", "--evidence", "x".repeat(30)]);
  assert.equal(r.status, 10); assert.match(r.stdout, /unknown constraint class/);
  r = run(d, ["--constraint", "schedule", "--evidence", "x".repeat(30)]);
  assert.equal(r.status, 10); assert.match(r.stdout, /--lock-phase DRAIN/);
  r = run(d, ["--constraint", "schedule", "--evidence", "x".repeat(30), "--lock-phase", "DRAIN"]);
  assert.equal(r.status, 0);
});
test("missing or unparsable evidence fails closed (exit 11), even with a constraint", () => {
  const d = base(); fs.unlinkSync(path.join(d, "pulls.json")); put(d, "ready.json", "{not json");
  const r = run(d, ["--constraint", "platform", "--evidence", "x".repeat(30)]);
  assert.equal(r.status, 11); assert.match(r.stdout, /evidence unavailable \(fail closed\): pulls\.json, ready\.json \(unparsable\)/);
});
test("--record writes docs/session-exits style file with class, reason, verdict and pending work", () => {
  const d = base({ ready: { items: [{ id: "3.9", title: "Phase" }] } }), out = path.join(tmp(), "exits");
  const r = run(d, ["--record", out, "--class", "B", "--reason", "weekly limit reached", "--constraint", "quota", "--evidence", "platform usage banner weekly limit reached"]);
  assert.equal(r.status, 0);
  const f = fs.readdirSync(out)[0], t = fs.readFileSync(path.join(out, f), "utf8");
  assert.match(t, /Reason class: B \(platform limit/); assert.match(t, /Constraint: quota/); assert.match(t, /READY_PHASE/);
  const r2 = run(base({ ready: { items: [{ id: "3.9", title: "P" }] } }), ["--record", out, "--class", "A", "--reason", "voluntary stop forced"]);
  assert.equal(r2.status, 10);
  assert.match(fs.readFileSync(path.join(out, f), "utf8"), /exit happened while the audit said EXIT_BLOCKED/);
  assert.equal(run(d, ["--record", out, "--class", "Z", "--reason", "x".repeat(12)]).status, 2);
});
test("shell wrapper: --agents is mandatory; offline --data mode delegates to the evaluator", () => {
  const sh = path.join(OPS, "pre-exit-audit.sh");
  assert.equal(spawnSync("bash", [sh], { encoding: "utf8" }).status, 2);
  const r = spawnSync("bash", [sh, "--agents", "0", "--data", base()], { encoding: "utf8" });
  assert.equal(r.status, 0); assert.match(r.stdout, /EXIT_ALLOWED/);
});

test("one owner-pending item never permits exit while unrelated eligible work exists (even with constraint owner)", () => {
  const d = base({ ready: { items: [{ id: "OWN-1", title: "needs authorization" }, { id: "3.9", title: "independent phase" }] } });
  let r = run(d, ["--owner-pending", "OWN-1"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /OWNER_PENDING\] OWN-1/); assert.match(r.stdout, /READY_PHASE\] roadmap ready: 3\.9/); assert.doesNotMatch(r.stdout, /READY_PHASE\] roadmap ready: OWN-1/);
  r = run(d, ["--owner-pending", "OWN-1", "--constraint", "owner", "--evidence", "authorization of OWN-1 pending with the owner"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /never permits an exit while 1 unrelated eligible/);
  // other eligible kinds count too: an unmerged branch
  const d2 = base({ ready: { items: [{ id: "OWN-1", title: "x" }] }, branches: [{ name: "claude/x", ahead: 1, hasPr: false }] });
  assert.equal(run(d2, ["--owner-pending", "OWN-1", "--constraint", "owner", "--evidence", "x".repeat(30)]).status, 10);
});
test("only owner-pending items: exit needs the recorded constraint class owner; also via owner-pending.json", () => {
  const d = base({ ready: { items: [{ id: "OWN-1", title: "a" }, { id: "OWN-2", title: "b" }] } });
  let r = run(d, ["--owner-pending", "OWN-1,OWN-2"]);
  assert.equal(r.status, 10); assert.match(r.stdout, /only owner-pending items remain/);
  r = run(d, ["--owner-pending", "OWN-1,OWN-2", "--constraint", "owner", "--evidence", "authorizations OWN-1 and OWN-2 recorded in the owner-decision register"]);
  assert.equal(r.status, 0); assert.match(r.stdout, /EXIT_ALLOWED: recorded genuine constraint: owner/);
  put(d, "owner-pending.json", { ids: ["OWN-1", "OWN-2"] });
  r = run(d, ["--constraint", "owner", "--evidence", "authorizations OWN-1 and OWN-2 recorded in the owner-decision register"]);
  assert.equal(r.status, 0);
  // running agents still block even with only owner-pending work
  r = run(d, ["--agents", "1", "--owner-pending", "OWN-1,OWN-2", "--constraint", "owner", "--evidence", "x".repeat(30)]);
  assert.equal(r.status, 10); assert.match(r.stdout, /never permits an exit while subagents are still running/);
});

// ---- wait-ci.sh with a fake gh ----
function fakeGh(dir, head, runsJson) {
  const gh = path.join(dir, "gh");
  fs.writeFileSync(gh, `#!/usr/bin/env bash
case "$*" in
  *"/pulls/"*) cat ${JSON.stringify(path.join(dir, "head.txt"))};;
  *check-runs*) cat ${JSON.stringify(path.join(dir, "runs.json"))};;
esac\n`, { mode: 0o755 });
  fs.writeFileSync(path.join(dir, "head.txt"), head); fs.writeFileSync(path.join(dir, "runs.json"), JSON.stringify(runsJson));
  return gh;
}
const wait = (gh, args) => spawnSync("bash", [path.join(OPS, "wait-ci.sh"), ...args], { encoding: "utf8", env: { ...process.env, HASM_GH: gh } });
test("wait-ci: success, failure, head moved, timeout and bad usage", () => {
  const d = tmp();
  let gh = fakeGh(d, SHA, [{ name: "a", status: "completed", conclusion: "success" }, { name: "b", status: "completed", conclusion: "skipped" }]);
  let r = wait(gh, ["5", SHA, "--interval", "0"]);
  assert.equal(r.status, 0); assert.equal(r.stdout.trim(), `CI-COMPLETE pr=5 sha=${SHA.slice(0, 8)} result=success checks=2 failed=none`);
  gh = fakeGh(d, SHA, [{ name: "a", status: "completed", conclusion: "failure" }]);
  r = wait(gh, ["5", SHA, "--interval", "0"]); assert.equal(r.status, 1); assert.match(r.stdout, /result=failure checks=1 failed=a/);
  gh = fakeGh(d, SHA2, [{ name: "a", status: "completed", conclusion: "success" }]);
  r = wait(gh, ["5", SHA, "--interval", "0"]); assert.equal(r.status, 3); assert.match(r.stdout, /CI-HEAD-MOVED/);
  gh = fakeGh(d, SHA, [{ name: "a", status: "in_progress", conclusion: null }]);
  r = wait(gh, ["5", SHA, "--interval", "0", "--timeout", "0"]); assert.equal(r.status, 4); assert.match(r.stdout, /CI-WAIT-TIMEOUT.*pending=1/);
  gh = fakeGh(d, SHA, []);
  r = wait(gh, ["5", SHA, "--interval", "0", "--grace", "0"]); assert.equal(r.status, 1); assert.match(r.stdout, /none-started/);
  assert.equal(wait(gh, ["x", "short"]).status, 2);
});
test("wait-ci: five consecutive API failures end with CI-EVIDENCE-UNREADABLE", () => {
  const d = tmp(); const gh = path.join(d, "gh"); fs.writeFileSync(gh, "#!/usr/bin/env bash\nexit 1\n", { mode: 0o755 });
  const r = wait(gh, ["5", SHA, "--interval", "0"]); assert.equal(r.status, 5); assert.match(r.stdout, /CI-EVIDENCE-UNREADABLE/);
});
