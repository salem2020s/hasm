"use strict";
// Tests of the record-only reuse decision (A1, D-315): the identity tree and the evidence rules. Everything fails closed.
const test = require("node:test");
const assert = require("node:assert");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { execFileSync } = require("child_process");
const rr = require("../record-reuse.js");

const madeDirs = [];
const mkTmp = prefix => { const d = fs.mkdtempSync(path.join(os.tmpdir(), prefix)); madeDirs.push(d); return d; };
test.after(() => { for (const d of madeDirs.splice(0)) fs.rmSync(d, { recursive: true, force: true }); });
const git = (cwd, ...a) => execFileSync("git", ["-C", cwd, "-c", "user.email=t@t", "-c", "user.name=t", ...a], { encoding: "utf8" });
const put = (root, f, t) => { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); };
function repo() { const r = mkTmp("hasm-rr-"); git(r, "init", "-q", "-b", "main"); put(r, "src/a.cs", "a"); put(r, "docs/review-records/PR-1.md", "one"); git(r, "add", "-A"); git(r, "commit", "-q", "-m", "base"); return r; }
const commit = (r, msg = "x") => { git(r, "add", "-A"); git(r, "commit", "-q", "-m", msg); return identityTreeOf(r); };
const identityTreeOf = r => rr.identityTree(r);

test("identity tree: a new or edited review record does not change it", () => {
  const r = repo(); const t0 = identityTreeOf(r);
  put(r, "docs/review-records/PR-2.md", "two"); put(r, "docs/review-records/PR-1.md", "edited");
  assert.strictEqual(commit(r), t0);
});
test("identity tree: code, a nested record, a non-md file, a look-alike directory and a symlink each change it", () => {
  const r = repo(); const t0 = identityTreeOf(r);
  for (const [f, t] of [["src/a.cs", "changed"], ["docs/review-records/x/PR-3.md", "n"], ["docs/review-records/PR-3.txt", "n"], ["docs/review-records-x/PR-3.md", "n"], ["docs/other.md", "n"], [".github/workflows/backend.yml", "w"]]) {
    put(r, f, t); assert.notStrictEqual(commit(r), t0, f);
    git(r, "reset", "-q", "--hard", "HEAD~1");
  }
  fs.symlinkSync("../../src/a.cs", path.join(r, "docs/review-records/link.md"));
  assert.notStrictEqual(commit(r), t0, "symlink under the record path");
});
test("identity tree: deleting a record keeps it, while the plain tree of the commit does change", () => {
  const r = repo(); const t0 = identityTreeOf(r); const raw0 = git(r, "rev-parse", "HEAD^{tree}").trim();
  assert.notStrictEqual(raw0, t0);
  fs.rmSync(path.join(r, "docs/review-records/PR-1.md")); assert.strictEqual(commit(r), t0);
});

const H2 = "b".repeat(40), H1 = "c".repeat(40), TREE = "a".repeat(40);
const RUN = { id: 11, conclusion: "success", event: "pull_request", head_sha: H1, path: ".github/workflows/backend.yml", created_at: "2026-12-01T10:00:00Z", repository: { id: 7 }, head_repository: { id: 7 } };
const mkApi = (o = {}) => ({
  repoId: 7,
  baseTipDate: async () => o.tip || "2026-12-01T09:00:00Z",
  listRuns: async () => o.runs || [RUN],
  listJobs: async () => o.jobs || [{ name: "postgres-integration", status: "completed", conclusion: "success" }],
});
const D = (o = {}) => rr.decide({ job: "postgres-integration", event: "pull_request", headSha: H2, baseRef: "main", branch: "feature/x", identity: o.identity || (() => TREE), api: mkApi(o), ...(o.over || {}) });
test("decide: an earlier successful run on an identical identity tree, base unmoved, reuses", async () => assert.strictEqual((await D()).reuse, true));
test("decide: no artifact name is trusted - a different identity tree of the earlier head never reuses (the forged-attestation attack)", async () => {
  assert.strictEqual((await D({ identity: sha => (sha === H1 ? "d".repeat(40) : TREE) })).reuse, false);
});
test("decide: push events, other jobs, a malformed head or missing context never reuse", async () => {
  assert.strictEqual((await D({ over: { event: "push" } })).reuse, false);
  assert.strictEqual((await D({ over: { job: "backend-build-test" } })).reuse, false);
  assert.strictEqual((await D({ over: { headSha: "xyz" } })).reuse, false);
  assert.strictEqual((await D({ over: { baseRef: "" } })).reuse, false);
  assert.strictEqual((await D({ over: { branch: "" } })).reuse, false);
});
test("decide: failed, cancelled or foreign runs, other workflow, other event, the same head never reuse", async () => {
  for (const r of [{ conclusion: "failure" }, { conclusion: "cancelled" }, { event: "push" }, { path: ".github/workflows/other.yml" }, { repository: { id: 8 } }, { head_repository: { id: 9 } }, { head_sha: H2 }, { head_sha: "zz" }, { created_at: "garbage" }])
    assert.strictEqual((await D({ runs: [{ ...RUN, ...r }] })).reuse, false, JSON.stringify(r));
  assert.strictEqual((await D({ runs: [] })).reuse, false);
});
test("decide: the base must not have moved since the run (tip newer than run creation minus 5 minutes)", async () => {
  assert.strictEqual((await D({ tip: "2026-12-01T09:56:00Z" })).reuse, false);     // 4 minutes before the run: too close
  assert.strictEqual((await D({ tip: "2026-12-01T10:30:00Z" })).reuse, false);     // after the run
  assert.strictEqual((await D({ tip: "2026-12-01T09:54:00Z" })).reuse, true);      // more than 5 minutes before
  assert.strictEqual((await D({ tip: "not a date" })).reuse, false);
});
test("decide: the job of that run must have completed with success (failure, cancelled, skipped, in progress, other job name)", async () => {
  for (const j of [{ status: "completed", conclusion: "failure" }, { status: "completed", conclusion: "cancelled" }, { status: "completed", conclusion: "skipped" }, { status: "in_progress", conclusion: null }])
    assert.strictEqual((await D({ jobs: [{ name: "postgres-integration", ...j }] })).reuse, false, JSON.stringify(j));
  assert.strictEqual((await D({ jobs: [{ name: "pg-shard (1)", status: "completed", conclusion: "success" }] })).reuse, false);
});
test("decide: a commit that cannot be fetched is skipped, the next run is still examined; api errors propagate", async () => {
  const r2 = { ...RUN, id: 12, head_sha: "e".repeat(40) };
  assert.strictEqual((await D({ runs: [RUN, r2], identity: sha => { if (sha === H1) throw new Error("fetch failed"); return TREE; } })).reuse, true);
  await assert.rejects(rr.decide({ job: "postgres-integration", event: "pull_request", headSha: H2, baseRef: "main", branch: "b", identity: () => TREE, api: { baseTipDate: async () => { throw new Error("HTTP 500"); } } }));
});
test("decide: at most 20 runs are examined", async () => {
  const runs = Array.from({ length: 25 }, (_, i) => ({ ...RUN, id: 100 + i, head_sha: String(i).padStart(2, "0").repeat(20) }));
  let seen = 0; const identity = sha => { if (sha !== H2) seen++; return sha === H2 || sha === runs[22].head_sha ? TREE : "d".repeat(40); };
  assert.strictEqual((await D({ runs, identity })).reuse, false); assert.ok(seen <= 20);
});
test("the CLI fails closed: without a token it reports reuse=false and still exits 0", () => {
  const out = mkTmp("hasm-rr-out-"); const f = path.join(out, "o.txt"); const r = repo();
  const env = { PATH: process.env.PATH, GITHUB_OUTPUT: f, GITHUB_WORKSPACE: r, GITHUB_EVENT_NAME: "pull_request" };
  execFileSync(process.execPath, [path.join(__dirname, "..", "record-reuse.js"), "check", "--job", "postgres-integration"], { env });
  assert.match(fs.readFileSync(f, "utf8"), /^reuse=false\n$/);
  execFileSync(process.execPath, [path.join(__dirname, "..", "record-reuse.js"), "check", "--job", "postgres-integration", "x"], { env });
  assert.match(fs.readFileSync(f, "utf8"), /reuse=false\n$/m);
});
