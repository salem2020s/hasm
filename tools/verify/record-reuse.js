#!/usr/bin/env node
// Safe reuse of a successful heavy CI result for a head that differs from an already validated one ONLY in review-record files (CI optimization A1, D-315).
//
// Rule: the job keeps running on every head (its check run exists and succeeds on the exact head, so verify-head and the required-check names are untouched), but its first step
// decides whether the heavy work can be skipped. It can be skipped only when ALL of these hold:
//   1. the event is a pull_request of this repository (never a push, never a fork);
//   2. the IDENTITY TREE of the commit under test (the merge commit that actions/checkout built: the head merged into the current base) is computed with every
//      `docs/review-records/<name>.md` regular file removed. Nothing else is excluded: code, dependencies, configuration, workflows, tools and a moved base all change the tree;
//   3. an artifact named `tested-<job>-<identity tree>` exists that only a REAL, fully gated execution of the same job uploads as its last step (the reuse path uploads nothing);
//   4. the workflow run that uploaded it belongs to this repository, is a run of the same workflow file, is a pull_request or push run, and the GitHub API reports that job of that run as
//      completed with conclusion success.
// Any error, missing or expired evidence or doubt means reuse=false, i.e. the full run (fail closed). The tool never fails the job by itself.
//   node tools/verify/record-reuse.js check --job <job id>     env: GITHUB_TOKEN (actions: read), GITHUB_REPOSITORY, GITHUB_EVENT_NAME, GITHUB_OUTPUT, GITHUB_WORKSPACE
// Outputs (GITHUB_OUTPUT): reuse=true|false, tree=<40 hex or empty>.
"use strict";
const { execFileSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");

/** Only this exact shape of file may be ignored: a regular .md file directly under docs/review-records/. */
const RECORD = /^docs\/review-records\/[^/]+\.md$/;
const WORKFLOW_PATH = ".github/workflows/backend.yml";
const JOBS = new Set(["postgres-integration"]);

const git = (cwd, args, env, input) => execFileSync("git", ["-C", cwd, ...args], { encoding: "utf8", maxBuffer: 1 << 28, env: { ...process.env, ...env }, input, stdio: ["pipe", "pipe", "pipe"] });

/** Tree of HEAD with every regular review-record .md file removed (symlinks, other extensions, nested directories and look-alike directories stay in the tree). */
function identityTree(cwd) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-idx-"));
  try {
    const env = { GIT_INDEX_FILE: path.join(tmp, "index") };
    git(cwd, ["read-tree", "HEAD"], env);
    const z = git(cwd, ["ls-files", "-s", "-z"], env).split("\0").filter(Boolean);
    let info = "";
    for (const e of z) {
      const m = /^(\d{6}) [0-9a-f]{40} \d\t([\s\S]+)$/.exec(e);
      if (!m) throw new Error("unparseable index entry");
      if (m[1] === "100644" && RECORD.test(m[2])) info += `0 ${"0".repeat(40)}\t${m[2]}\0`;
    }
    if (info) git(cwd, ["update-index", "-z", "--index-info"], env, info);
    const t = git(cwd, ["write-tree"], env).trim();
    if (!/^[0-9a-f]{40}$/.test(t)) throw new Error("bad tree id");
    return t;
  } finally { fs.rmSync(tmp, { recursive: true, force: true }); }
}

/**
 * Decision from API evidence. api = { repoId, listArtifacts(name) -> [{id, expired, workflow_run:{id, head_repository_id}}], getRun(id) -> {path, event, repository:{id}, head_repository:{id}}, listJobs(runId) -> [{name, status, conclusion}] }.
 * Returns {reuse, why}. Pure apart from the api calls; every doubt is reuse=false.
 */
async function decide({ job, tree, event, api }) {
  if (!JOBS.has(job)) return { reuse: false, why: `job ${job} is not eligible` };
  if (event !== "pull_request") return { reuse: false, why: `event ${event} always runs in full` };
  if (!/^[0-9a-f]{40}$/.test(String(tree))) return { reuse: false, why: "no identity tree" };
  const arts = await api.listArtifacts(`tested-${job}-${tree}`);
  for (const a of arts || []) {
    if (!a || a.expired || !a.workflow_run) continue;
    const run = await api.getRun(a.workflow_run.id);
    if (!run || !run.repository || !run.head_repository) continue;
    if (String(run.repository.id) !== String(api.repoId) || String(run.head_repository.id) !== String(api.repoId)) continue;
    if (run.path !== WORKFLOW_PATH && !String(run.path || "").startsWith(WORKFLOW_PATH + "@")) continue;
    if (run.event !== "pull_request" && run.event !== "push") continue;
    const jobs = await api.listJobs(a.workflow_run.id);
    if ((jobs || []).some(j => j.name === job && j.status === "completed" && j.conclusion === "success")) return { reuse: true, why: `job ${job} succeeded in run ${a.workflow_run.id} on the identical tree ${tree}` };
  }
  return { reuse: false, why: "no successful run with an identical identity tree was found" };
}

function githubApi(repo, token) {
  const base = "https://api.github.com";
  const get = async p => {
    const r = await fetch(base + p, { headers: { Authorization: `Bearer ${token}`, Accept: "application/vnd.github+json", "X-GitHub-Api-Version": "2022-11-28" }, signal: AbortSignal.timeout(20000) });
    if (!r.ok) throw new Error(`GET ${p}: HTTP ${r.status}`);
    return r.json();
  };
  return {
    repoId: null,
    async init() { this.repoId = (await get(`/repos/${repo}`)).id; return this; },
    listArtifacts: async name => (await get(`/repos/${repo}/actions/artifacts?per_page=30&name=${encodeURIComponent(name)}`)).artifacts,
    getRun: id => get(`/repos/${repo}/actions/runs/${id}`),
    listJobs: async id => (await get(`/repos/${repo}/actions/runs/${id}/jobs?filter=latest&per_page=100`)).jobs,
  };
}

module.exports = { identityTree, decide, RECORD, JOBS };

if (require.main === module) {
  (async () => {
    const [cmd, flag, job] = process.argv.slice(2);
    const out = (reuse, tree, why) => {
      console.log(`record-reuse: reuse=${reuse} (${why})`);
      if (process.env.GITHUB_OUTPUT) fs.appendFileSync(process.env.GITHUB_OUTPUT, `reuse=${reuse}\ntree=${tree || ""}\n`);
    };
    if (cmd !== "check" || flag !== "--job" || !job || process.argv.length !== 5) { out(false, "", "usage: record-reuse.js check --job <job id>"); return; }
    let tree = "";
    try {
      tree = identityTree(process.env.GITHUB_WORKSPACE || process.cwd());
      const { GITHUB_TOKEN, GITHUB_REPOSITORY, GITHUB_EVENT_NAME } = process.env;
      if (!GITHUB_TOKEN || !GITHUB_REPOSITORY) { out(false, tree, "no token or repository"); return; }
      const api = await githubApi(GITHUB_REPOSITORY, GITHUB_TOKEN).init();
      const d = await decide({ job, tree, event: GITHUB_EVENT_NAME, api });
      out(d.reuse, tree, d.why);
    } catch (e) { out(false, tree, `error, full run: ${e.message}`); }
  })();
}
