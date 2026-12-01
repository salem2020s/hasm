#!/usr/bin/env node
// Head-SHA verification (Phase 4.0): proves every required check is green on the EXACT head commit of a pull request.
// Usage: node tools/verify/verify-head.js --pr <number> [--expect-sha <sha>] [--manifest .github/required-checks.json] [--input <json>]
// Required checks come from the manifest; a check is required for a PR when the PR touches one of its paths (the manifest mirrors the workflow path filters; check-docs verifies that).
// Refuses when: the head SHA differs from --expect-sha, a required check is missing, pending, skipped, cancelled or failed, a check exists only for an older SHA, or the run was not created by GitHub Actions.
// --input lets tests supply {repo, headSha, files, checkRuns:[{name,status,conclusion,headSha,appId,workflowPath,runRepo,runHeadSha,runEvent,jobOk}]} instead of calling GitHub (the live path builds the run fields with bindRuns, REST only).
"use strict";
const { execFileSync } = require("child_process");
const fs = require("fs");

const GITHUB_ACTIONS_APP_ID = 15368;

function globToRe(g) {
  const esc = g.replace(/[.+^${}()|[\]\\]/g, "\\$&").replace(/\*\*/g, "\u0000").replace(/\*/g, "[^/]*").replace(/\u0000/g, ".*");
  return new RegExp("^" + esc + "$");
}
const touches = (files, paths) => paths.some(p => { const re = globToRe(p); return files.some(f => re.test(f)); });

function evaluate({ headSha, expectSha, files, checkRuns, manifest, repo }) {
  const problems = [];
  if (expectSha && !headSha.startsWith(expectSha) && !expectSha.startsWith(headSha)) problems.push(`head SHA ${headSha.slice(0, 7)} differs from the expected ${expectSha.slice(0, 7)}`);
  for (const c of manifest.checks) {
    if (!touches(files, c.paths)) continue;
    // only runs created by GitHub Actions count: any other app or token able to create a check run of the same name must not satisfy a requirement
    // each check is bound to the workflow file(s) that the manifest names for it: a job of ANOTHER workflow with the same name (a new workflow, or a rejected backend.yml replaced by an echo job elsewhere) never counts. A missing binding or a run whose workflow path is unknown fails closed.
    if (!Array.isArray(c.workflows) || !c.workflows.length || c.workflows.some(w => typeof w !== "string" || !w)) { problems.push(`${c.name}: the manifest names no workflow file for this check (fail closed)`); continue; }
    const wfOk = r => { const p = String(r.workflowPath || "").replace(/@.*$/, ""); return c.workflows.includes(p); };
    // A check run is only evidence when it is PROVEN to be the job of a real workflow run of this repository for this very head: created by GitHub Actions (any other app or a missing app never counts), and the run it
    // points to (details_url, set by whoever creates a check run) has the same head SHA and repository, a pull_request or push event, and really contains a job with the id, name, status and conclusion of this check
    // run (bindRuns). Anything missing means the run does not count (fail closed).
    const proven = r => r.appId === GITHUB_ACTIONS_APP_ID && wfOk(r) && repo !== undefined && r.runRepo === repo && r.runHeadSha === r.headSha && (r.runEvent === "pull_request" || r.runEvent === "push") && r.jobOk === true;
    const runs = checkRuns.filter(r => r.name === c.name && proven(r));
    // a GitHub Actions run of a required name on THIS head that cannot be proven (unreadable run, completed between the two reads, deleted run, another workflow) is a problem of its own and is never silently ignored:
    // otherwise a failing or pending run could hide behind another proven success of the same name (verification workflows re-run on label events)
    for (const r of checkRuns) if (r.name === c.name && r.headSha === headSha && r.appId === GITHUB_ACTIONS_APP_ID && !proven(r)) problems.push(`${c.name}: a GitHub Actions check run (${r.status}${r.conclusion ? "/" + r.conclusion : ""}) could not be proven to belong to a run of an allowed workflow for this head (fail closed)`);
    // A check name can be defined by two jobs, one per runner mode (HASM_RUNNER_MODE); the job of the other mode is SKIPPED. A skipped run never counts as passing:
    // it is ignored only when the required number of runs of that name really ran, so a check that was skipped everywhere is refused.
    const isSkipped = r => r.status === "completed" && r.conclusion === "skipped";
    const all = runs.filter(r => r.headSha === headSha);
    const onHead = all.filter(r => !isSkipped(r));
    if (onHead.length === 0 && all.length > 0) { problems.push(`${c.name}: conclusion skipped (no run of this check executed on ${headSha.slice(0, 7)})`); continue; }
    if (onHead.length < (c.count || 1)) { problems.push(`${c.name}: expected ${c.count || 1} run(s) on ${headSha.slice(0, 7)}, found ${onHead.length}${runs.length > onHead.length ? " (others belong to an older SHA)" : ""}`); continue; }
    for (const r of onHead) if (r.status !== "completed") problems.push(`${c.name}: still ${r.status}`);
    else if (r.conclusion !== "success") problems.push(`${c.name}: conclusion ${r.conclusion}`);
  }
  return problems;
}

function gh(args) { return execFileSync("gh", args, { encoding: "utf8", maxBuffer: 1 << 27 }); }
/** gh api --paginate with --slurp returns an array of pages (REST only: GraphQL is not used anywhere in this tool). */
function ghPages(endpoint, pick) { return JSON.parse(gh(["api", "--paginate", "--slurp", endpoint])).flatMap(pick); }

/**
 * Turns the REST check runs of a commit into evaluate-ready runs and PROVES their origin. api(endpoint) -> parsed JSON (one object), pages(endpoint, pick) -> flattened list.
 * For every check run created by GitHub Actions: the run id comes from its details_url; GET actions/runs/<id> gives path, head SHA, repository and event; GET actions/runs/<id>/jobs?filter=all
 * must contain a job with the same id, run_id, name, head SHA, status and conclusion. Nothing the check run says about itself is trusted without that cross-check.
 */
function bindRuns(rawRuns, { api, pages, repo }) {
  const runInfo = {}, jobsOf = {};
  const info = id => { if (!(id in runInfo)) { try { runInfo[id] = api(`repos/${repo}/actions/runs/${id}`); } catch { runInfo[id] = null; } } return runInfo[id]; };
  const jobs = id => { if (!(id in jobsOf)) { try { jobsOf[id] = pages(`repos/${repo}/actions/runs/${id}/jobs?filter=all&per_page=100`, p => p.jobs); } catch { jobsOf[id] = null; } } return jobsOf[id]; };
  return rawRuns.map(r => {
    const out = { id: r.id, name: r.name, status: r.status, conclusion: r.conclusion, headSha: r.head_sha, appId: r.app && r.app.id };
    if (out.appId !== GITHUB_ACTIONS_APP_ID) return out;
    const m = /\/actions\/runs\/(\d+)(?:\/|$)/.exec(String(r.details_url || "")); if (!m) return out;
    const run = info(m[1]); if (!run) return out;
    out.workflowPath = run.path; out.runHeadSha = run.head_sha; out.runEvent = run.event; out.runRepo = run.repository && run.repository.full_name;
    const js = jobs(m[1]);
    out.jobOk = Array.isArray(js) && js.some(j => j.id === r.id && String(j.run_id) === m[1] && j.name === r.name && j.head_sha === r.head_sha && j.status === r.status && j.conclusion === r.conclusion);
    return out;
  });
}

function main() {
  const a = process.argv.slice(2); const get = k => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : null; };
  const manifest = JSON.parse(fs.readFileSync(get("--manifest") || ".github/required-checks.json", "utf8"));
  let data;
  if (get("--input")) data = JSON.parse(fs.readFileSync(get("--input"), "utf8"));
  else {
    const pr = get("--pr"); if (!pr) { console.error("--pr or --input required"); process.exit(2); }
    const repo = gh(["api", "repos/{owner}/{repo}", "--jq", ".full_name"]).trim();
    const headSha = JSON.parse(gh(["api", `repos/${repo}/pulls/${pr}`])).head.sha;
    const files = ghPages(`repos/${repo}/pulls/${pr}/files?per_page=100`, p => p.map(f => f.filename));
    const runs = ghPages(`repos/${repo}/commits/${headSha}/check-runs?per_page=100`, p => p.check_runs);
    data = { repo, headSha, files, checkRuns: bindRuns(runs, { repo, api: e => JSON.parse(gh(["api", e])), pages: ghPages }) };
  }
  const problems = evaluate({ ...data, expectSha: get("--expect-sha"), manifest });
  if (problems.length) { console.error("HEAD VERIFICATION FAILED:\n - " + problems.join("\n - ")); process.exit(1); }
  console.log(`All required checks are green on ${data.headSha.slice(0, 7)}`);
}
module.exports = { evaluate, bindRuns, globToRe, touches, GITHUB_ACTIONS_APP_ID };
if (require.main === module) main();
