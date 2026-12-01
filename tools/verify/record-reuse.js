#!/usr/bin/env node
// Safe reuse of a successful heavy CI result for a head that differs from an already validated one ONLY in review-record files (CI optimization A1, D-315).
//
// Rule: the job keeps running on every head (its check run exists and succeeds on the exact head, so verify-head and the required-check names are untouched), but its first step
// decides whether the heavy work can be skipped. NO artifact or name written by an earlier run is trusted: the evidence is the CONTENT the earlier run really tested, recomputed here
// from git objects. Reuse requires ALL of:
//   1. the event is a pull_request of this repository (never a push, never a fork);
//   2. an earlier Backend workflow run (same repository, workflow file backend.yml, event pull_request, conclusion success) that belongs to THIS pull request (its `pull_requests` list
//      names this PR number with the same base branch), whose job `postgres-integration` concluded success according to the API, and whose head commit E satisfies
//      identity(E) == identity(current head), where identity(X) is the tree of commit X with every regular `docs/review-records/<name>.md` file removed. Nothing else is excluded, so code,
//      dependencies, configuration, workflows and tools of E are those of the current head. A run that used a doctored workflow therefore ran the very workflow text the current head
//      carries (and ci-guard judges that text), it cannot vouch for different content;
//   3. the pull request was never retargeted (no `base_ref_changed` timeline event), and the CURRENT tip of the base branch is an ancestor of BOTH the current head and E (server-side
//      git comparison): the tested head had already merged everything now on the base, so the run tested the same merge result. A moved base means: merge it into the PR and run in full.
// Accepted limit: "the base tip is an ancestor of both heads" proves the same tested merge result only while the base branch never moves backwards (it is protected against force-push).
// Any error, missing or expired evidence or doubt means reuse=false, i.e. the full run (fail closed). The tool never fails the job by itself.
// Accepted limits (not part of the identity): repository variables, the runner image and service-container tags, external services.
//   node tools/verify/record-reuse.js check --job <job id>     env: GITHUB_TOKEN (actions: read), GITHUB_REPOSITORY, GITHUB_EVENT_NAME, GITHUB_EVENT_PATH, GITHUB_OUTPUT, GITHUB_WORKSPACE
// Outputs (GITHUB_OUTPUT): reuse=true|false.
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

const MAX_RUNS = 20;

/** Tree of <rev> with every regular review-record .md file removed (symlinks, other extensions, nested directories and look-alike directories stay in the tree). */
function identityTree(cwd, rev = "HEAD") {
  if (!/^(HEAD|[0-9a-f]{40})$/.test(rev)) throw new Error("bad revision");
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "hasm-idx-"));
  try {
    const env = { GIT_INDEX_FILE: path.join(tmp, "index") };
    git(cwd, ["read-tree", rev], env);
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
 * Decision. in: { job, event, prNumber, headSha (current PR head), baseRef, branch, identity(sha) -> identity tree of a commit (fetches it), api }.
 * api = { repoId, baseTip(ref) -> sha, retargeted(prNumber) -> boolean, branchPulls(branch) -> every pull request (open or closed) ever opened from this branch, or null when truncated, isAncestor(ancestorSha, descendantSha) -> boolean, listRuns(branch) -> workflow runs of backend.yml, listJobs(runId) -> jobs }.
 * Returns {reuse, why}. Every doubt is reuse=false; api errors propagate (the CLI turns them into a full run).
 */
async function decide({ job, event, prNumber, prCreatedAt, headSha, baseRef, branch, identity, api }) {
  if (!JOBS.has(job)) return { reuse: false, why: `job ${job} is not eligible` };
  if (event !== "pull_request") return { reuse: false, why: `event ${event} always runs in full` };
  if (!/^[0-9a-f]{40}$/.test(String(headSha)) || !baseRef || !branch || !Number.isInteger(prNumber) || !Number.isFinite(Date.parse(prCreatedAt))) return { reuse: false, why: "incomplete pull request context" };
  if (await api.retargeted(prNumber)) return { reuse: false, why: "the pull request was retargeted" };
  // GitHub fills a run's `pull_requests` at READ time (open PRs whose head matches), not with the PRs that triggered it, so a run of a second PR from the same branch against another base
  // would look like ours: the branch must have had exactly ONE pull request ever, this one (open or closed); truncated or unreadable means a full run.
  const pulls = await api.branchPulls(branch);
  if (!Array.isArray(pulls) || pulls.length !== 1 || pulls[0].number !== prNumber) return { reuse: false, why: "the branch has had more than one pull request (or the list is incomplete)" };
  const baseSha = await api.baseTip(baseRef);
  if (!/^[0-9a-f]{40}$/.test(String(baseSha))) return { reuse: false, why: "base tip unknown" };
  if (!(await api.isAncestor(baseSha, headSha))) return { reuse: false, why: "the current head does not contain the base tip (merge the base into the pull request)" };
  const want = identity(headSha);
  const runs = (await api.listRuns(branch)) || [];
  let n = 0;
  for (const r of runs) {
    if (n++ >= MAX_RUNS) break;
    if (!r || r.conclusion !== "success" || r.event !== "pull_request" || r.head_sha === headSha) continue;
    if (!/^[0-9a-f]{40}$/.test(String(r.head_sha))) continue;
    if (r.head_branch !== branch) continue;                                         // the run must be of this very branch name (list filters are not trusted)
    if (!(Date.parse(r.created_at) >= Date.parse(prCreatedAt))) continue;           // a run older than this pull request (branch renamed or reused) is not its evidence
    if (!r.repository || !r.head_repository || String(r.repository.id) !== String(api.repoId) || String(r.head_repository.id) !== String(api.repoId)) continue;
    if (r.path !== WORKFLOW_PATH && !String(r.path || "").startsWith(WORKFLOW_PATH + "@")) continue;
    // the run must belong to THIS pull request and its base branch (a second PR from the same branch against another base, or a retargeted PR, is a different test)
    if (!(r.pull_requests || []).some(p => p && p.number === prNumber && p.base && p.base.ref === baseRef && p.base.repo && String(p.base.repo.id) === String(api.repoId))) continue;
    const jobs = await api.listJobs(r.id);
    if (!(jobs || []).some(j => j.name === job && j.status === "completed" && j.conclusion === "success")) continue;
    if (!(await api.isAncestor(baseSha, r.head_sha))) continue;                 // that run's head had not merged the current base: it tested a different merge result
    let theirs; try { theirs = identity(r.head_sha); } catch { continue; }
    if (theirs === want) return { reuse: true, why: `job ${job} succeeded in run ${r.id} on head ${r.head_sha} whose identity tree equals the current head's (${want}); base tip ${baseSha} is contained in both` };
  }
  return { reuse: false, why: "no successful earlier run of this pull request with an identical identity tree and the current base merged was found" };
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
    baseTip: async ref => (await get(`/repos/${repo}/commits/${encodeURIComponent(ref)}`)).sha,
    async retargeted(n) {
      for (let page = 1; page <= 10; page++) {
        const ev = await get(`/repos/${repo}/issues/${n}/timeline?per_page=100&page=${page}`);
        if (ev.some(e => e.event === "base_ref_changed")) return true;
        if (ev.length < 100) return false;
      }
      return true;        // too long to read: doubt means full run
    },
    async branchPulls(branch) {
      const owner = repo.split("/")[0]; const all = [];
      for (let page = 1; page <= 3; page++) {
        const ps = await get(`/repos/${repo}/pulls?state=all&per_page=100&page=${page}&head=${encodeURIComponent(owner + ":" + branch)}`);
        all.push(...ps.map(p => ({ number: p.number })));
        if (ps.length < 100) return all;
      }
      return null;        // more than 200: doubt means full run
    },
    async isAncestor(a, d) { const c = await get(`/repos/${repo}/compare/${a}...${d}`); return c.status === "ahead" || c.status === "identical"; },
    listRuns: async branch => (await get(`/repos/${repo}/actions/workflows/backend.yml/runs?event=pull_request&status=success&per_page=30&branch=${encodeURIComponent(branch)}`)).workflow_runs,
    listJobs: async id => (await get(`/repos/${repo}/actions/runs/${id}/jobs?filter=latest&per_page=100`)).jobs,
  };
}

/** Variables that can change what this process or its git children do. Defense in depth only: code injected through NODE_OPTIONS runs BEFORE this check, so the real control is the ci-guard allowlist of the job env (PR 351 review 1). */
const SUSPICIOUS_ENV = ["NODE_OPTIONS", "NODE_PATH", "NODE_EXTRA_CA_CERTS", "NODE_TLS_REJECT_UNAUTHORIZED", "LD_PRELOAD", "LD_LIBRARY_PATH", "BASH_ENV", "ENV",
  "GIT_DIR", "GIT_WORK_TREE", "GIT_EXEC_PATH", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_CONFIG", "GIT_CONFIG_GLOBAL", "GIT_CONFIG_SYSTEM", "GIT_CONFIG_COUNT"];
const suspiciousEnv = env => SUSPICIOUS_ENV.filter(k => env[k] !== undefined && env[k] !== "");

module.exports = { identityTree, decide, suspiciousEnv, RECORD, JOBS };

if (require.main === module) {
  (async () => {
    const [cmd, flag, job] = process.argv.slice(2);
    const out = (reuse, why) => {
      console.log(`record-reuse: reuse=${reuse} (${why})`);
      if (process.env.GITHUB_OUTPUT) fs.appendFileSync(process.env.GITHUB_OUTPUT, `reuse=${reuse}\n`);
    };
    if (cmd !== "check" || flag !== "--job" || !job || process.argv.length !== 5) { out(false, "usage: record-reuse.js check --job <job id>"); return; }
    try {
      const bad = suspiciousEnv(process.env);
      if (bad.length) { out(false, `full run: the environment sets ${bad.join(", ")}`); return; }
      const { GITHUB_TOKEN, GITHUB_REPOSITORY, GITHUB_EVENT_NAME, GITHUB_EVENT_PATH } = process.env;
      if (!GITHUB_TOKEN || !GITHUB_REPOSITORY || GITHUB_EVENT_NAME !== "pull_request" || !GITHUB_EVENT_PATH) { out(false, "not a pull_request run with a token"); return; }
      const pr = JSON.parse(fs.readFileSync(GITHUB_EVENT_PATH, "utf8")).pull_request;
      if (!pr || !pr.head || !pr.base || !pr.head.repo || pr.head.repo.full_name !== GITHUB_REPOSITORY) { out(false, "not a same-repository pull request"); return; }
      const cwd = process.env.GITHUB_WORKSPACE || process.cwd();
      const fetched = new Set();
      const identity = sha => {
        if (!fetched.has(sha)) { git(cwd, ["fetch", "--no-tags", "--depth=1", "origin", sha]); fetched.add(sha); }
        return identityTree(cwd, sha);
      };
      const api = await githubApi(GITHUB_REPOSITORY, GITHUB_TOKEN).init();
      const d = await decide({ job, event: GITHUB_EVENT_NAME, headSha: pr.head.sha, prNumber: pr.number, prCreatedAt: pr.created_at, baseRef: pr.base.ref, branch: pr.head.ref, identity, api });
      out(d.reuse, d.why);
    } catch (e) { out(false, `error, full run: ${e.message}`); }
  })();
}
