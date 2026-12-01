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

const T = "a".repeat(40);
const mkApi = (o = {}) => ({
  repoId: 7,
  listArtifacts: async () => o.arts || [{ expired: false, workflow_run: { id: 11 } }],
  getRun: async () => o.run || { path: ".github/workflows/backend.yml", event: "pull_request", repository: { id: 7 }, head_repository: { id: 7 } },
  listJobs: async () => o.jobs || [{ name: "postgres-integration", status: "completed", conclusion: "success" }],
});
const D = o => rr.decide({ job: "postgres-integration", tree: T, event: "pull_request", api: mkApi(o), ...(o && o.over) });
test("decide: full evidence reuses", async () => assert.strictEqual((await D()).reuse, true));
test("decide: push events, other jobs, a missing or malformed tree never reuse", async () => {
  assert.strictEqual((await D({ over: { event: "push" } })).reuse, false);
  assert.strictEqual((await D({ over: { job: "backend-build-test" } })).reuse, false);
  assert.strictEqual((await D({ over: { tree: "" } })).reuse, false);
  assert.strictEqual((await D({ over: { tree: "xyz" } })).reuse, false);
});
test("decide: no artifact, expired artifact, no workflow run never reuse", async () => {
  assert.strictEqual((await D({ arts: [] })).reuse, false);
  assert.strictEqual((await D({ arts: [{ expired: true, workflow_run: { id: 1 } }] })).reuse, false);
  assert.strictEqual((await D({ arts: [{ expired: false }] })).reuse, false);
});
test("decide: foreign repository, fork run, other workflow file, other event never reuse", async () => {
  const run = { path: ".github/workflows/backend.yml", event: "pull_request", repository: { id: 7 }, head_repository: { id: 7 } };
  assert.strictEqual((await D({ run: { ...run, repository: { id: 8 } } })).reuse, false);
  assert.strictEqual((await D({ run: { ...run, head_repository: { id: 9 } } })).reuse, false);
  assert.strictEqual((await D({ run: { ...run, path: ".github/workflows/other.yml" } })).reuse, false);
  assert.strictEqual((await D({ run: { ...run, event: "workflow_dispatch" } })).reuse, false);
});
test("decide: the job must have completed with success (failure, cancelled, skipped, in progress, other job name)", async () => {
  for (const j of [{ status: "completed", conclusion: "failure" }, { status: "completed", conclusion: "cancelled" }, { status: "completed", conclusion: "skipped" }, { status: "in_progress", conclusion: null }])
    assert.strictEqual((await D({ jobs: [{ name: "postgres-integration", ...j }] })).reuse, false, JSON.stringify(j));
  assert.strictEqual((await D({ jobs: [{ name: "pg-shard (1)", status: "completed", conclusion: "success" }] })).reuse, false);
});
test("decide: an API error propagates (the CLI turns it into a full run)", async () => {
  await assert.rejects(rr.decide({ job: "postgres-integration", tree: T, event: "pull_request", api: { listArtifacts: async () => { throw new Error("HTTP 500"); } } }));
});
test("the CLI fails closed: without a token it reports reuse=false and still exits 0", () => {
  const out = mkTmp("hasm-rr-out-"); const f = path.join(out, "o.txt"); const r = repo();
  const env = { PATH: process.env.PATH, GITHUB_OUTPUT: f, GITHUB_WORKSPACE: r, GITHUB_EVENT_NAME: "pull_request" };
  execFileSync(process.execPath, [path.join(__dirname, "..", "record-reuse.js"), "check", "--job", "postgres-integration"], { env });
  assert.match(fs.readFileSync(f, "utf8"), /^reuse=false\ntree=[0-9a-f]{40}\n$/);
  execFileSync(process.execPath, [path.join(__dirname, "..", "record-reuse.js"), "check", "--job", "postgres-integration", "x"], { env });
  assert.match(fs.readFileSync(f, "utf8"), /reuse=false\ntree=\n$/m);
});
