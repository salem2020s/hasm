#!/usr/bin/env node
// Head-SHA verification and merge gate (Phase 4.0, hardened 2026-12-04, OWNER-2026-12-04-CI-GATE-HARDENING, docs/CI-GATE-HARDENING.md).
// Proves every required check is green on the EXACT head commit of a pull request, and (with --wait) waits for them with a hard timeout. Used by the mandatory `merge-gate` job
// (.github/workflows/merge-gate.yml), which runs THIS file from a checkout of the BASE branch, never from the pull-request head.
// Usage: node tools/verify/verify-head.js --pr <number> --expect-sha <40 hex> [--wait <seconds>] [--interval <s>] [--grace <s>] [--strict-attempts] [--require-trusted-checkout]
//        [--manifest <file>] [--input <json>]
//   --expect-sha   MANDATORY, the full 40-character lowercase SHA the verification is bound to (a short or missing value is a usage error, exit 2).
//   --wait         poll until every required check is green, up to <seconds> (default 0 = one single evaluation); anything that cannot become green by waiting (a failed, cancelled, neutral, timed_out,
//                  stale, skipped-everywhere, unproven or misbound check, a head that does not contain the base tip, a moved head) fails at once; the timeout fails closed. Maximum 7200.
//   --grace        seconds a required check whose workflow has not started at all may stay missing before it counts as never started (default 300).
//   --strict-attempts   refuse (instead of warn about) a superseded failed attempt or run of a required check on the same head.
//   --require-trusted-checkout   the checkout this script lives in must be the base branch tip or one of its ancestors (the gate never runs code of the pull request).
//   --main-push <sha>   post-merge mode (no --pr, no --expect-sha): every push run of that commit on the base branch must be completed and successful; a CANCELLED or failed one is a hard failure (exit 1), unfinished runs exit 3.
//   --manifest     default: the required-checks.json NEXT TO THIS SCRIPT (the trusted checkout), never the current directory; the path and its sha256 are printed.
// Required checks come from the manifest; a check is required for a PR when the PR touches one of its paths (the manifest mirrors the workflow path filters; check-docs verifies that).
// A renamed file counts under BOTH its old and new name, a deleted file under its old name; a pull request listing 3000 files or more (the REST limit) or fewer files than it declares is refused.
// Refuses when: the head SHA differs from --expect-sha, the head does not contain the current base tip, a required check is missing, pending, skipped everywhere, cancelled, neutral, timed_out, stale or failed, a check
// exists only for an older SHA, a same-named run cannot be proven to belong to an allowed workflow of this repository, or the run was not created by GitHub Actions.
// ALL attempts and runs of a check are read (filter=all): per workflow and name the NEWEST run (then the highest attempt) is authoritative; an older failed attempt is reported as a warning (an error with --strict-attempts).
// The gate never evaluates itself: the manifest must not list `merge-gate` (circular wait), and a check run called merge-gate is ignored.
// --input lets tests supply the collected data ({repo, headSha, files, changedFiles, base, state, workflowRuns, checkRuns:[{name,status,conclusion,headSha,appId,workflowPath,runRepo,runHeadSha,runEvent,jobOk,runId,attempt}]})
// instead of calling GitHub (the live path builds the run fields with bindRuns, REST only).
"use strict";
const { execFileSync } = require("child_process");
const crypto = require("crypto");
const fs = require("fs");
const path = require("path");
const { triggersOf } = require("./workflow-triggers.js");

const GITHUB_ACTIONS_APP_ID = 15368;
const GATE_NAME = "merge-gate";
const SHA40 = /^[0-9a-f]{40}$/;
const FILE_CAP = 3000;           // pulls/<n>/files never returns more than 3000 files
const MAX_WAIT_SECONDS = 7200;

function globToRe(g) {
  const esc = g.replace(/[.+^${}()|[\]\\]/g, "\\$&").replace(/\*\*/g, "\u0000").replace(/\*/g, "[^/]*").replace(/\u0000/g, ".*");
  return new RegExp("^" + esc + "$");
}
const touches = (files, paths) => paths.some(p => { const re = globToRe(p); return files.some(f => re.test(f)); });

/** Every path a pull request touches: the new name AND the previous name of a rename, the name of a deletion. Entries are plain strings or the REST objects {filename, previous_filename}. */
function touchedNames(files) {
  const out = new Set();
  for (const f of files || []) {
    if (typeof f === "string") out.add(f);
    else if (f && typeof f === "object") { if (f.filename) out.add(f.filename); if (f.previous_filename) out.add(f.previous_filename); }
  }
  return [...out];
}

const wfPath = r => String(r.workflowPath || "").replace(/@.*$/, "");

/**
 * Pure decision. Returns { problems: [{msg, wait}], warnings: [string] }; `wait` marks a problem that can still disappear by waiting (pending, not yet started, transient proof gap).
 * Everything else is terminal. Options: headSha, expectSha (mandatory 40 hex), repo, manifest, files (strings or REST file objects), changedFiles (declared count, optional for legacy callers),
 * checkRuns (bound runs), base ({ref, tipSha, behindBy}), state (open/closed), workflowRuns ([{path,status,conclusion}] of the head, only used to tell "not started yet" from "never started"),
 * inGrace (true while a not-yet-started workflow may still start), strictAttempts.
 */
function evaluateDetailed(o) {
  const { headSha, expectSha, manifest, repo } = o;
  const checkRuns = o.checkRuns || [];
  const problems = [], warnings = [];
  const P = (msg, wait = false) => problems.push({ msg, wait });
  if (typeof headSha !== "string" || !SHA40.test(headSha)) P(`the head SHA ${JSON.stringify(String(headSha).slice(0, 12))} is not a full 40-character SHA`);
  if (typeof expectSha !== "string" || !expectSha) P("--expect-sha is mandatory: the verification must be bound to an exact 40-character head SHA");
  else {
    if (!SHA40.test(expectSha)) P(`--expect-sha must be a full 40-character lowercase hex SHA (got ${JSON.stringify(expectSha.slice(0, 12))})`);
    if (expectSha !== headSha) P(`head SHA ${String(headSha).slice(0, 7)} differs from the expected ${expectSha.slice(0, 7)}`);
  }
  if (o.state !== undefined && o.state !== "open") P(`the pull request is ${o.state}, not open`);
  // the head must contain the CURRENT tip of the base branch: the checks then tested the tree that a merge produces (the merge ref equals the head tree)
  const b = o.base;
  // the pull request must target the repository's DEFAULT branch: a pull request into an attacker-controlled branch (carrying its own verification logic) that is retargeted to main afterwards must not pass
  if (typeof o.defaultBranch !== "string" || !o.defaultBranch) P("the default branch of the repository is unknown (fail closed)");
  else if (!b || b.ref !== o.defaultBranch) P(`the pull request targets ${JSON.stringify(b && b.ref)}, not the default branch ${JSON.stringify(o.defaultBranch)} (fail closed)`);
  if (!b || typeof b.behindBy !== "number" || !Number.isFinite(b.behindBy)) P("could not determine whether the head contains the current base tip (fail closed)");
  else if (b.behindBy > 0) P(`head does not contain the current ${b.ref || "base"} tip ${String(b.tipSha || "").slice(0, 7)} (behind by ${b.behindBy}): merge the base branch into the pull request and re-run the checks`);
  // complete affected-file detection
  const entries = o.files || [];
  const names = touchedNames(entries);
  if ("changedFiles" in o) {
    const d = o.changedFiles;
    if (!Number.isInteger(d) || d < 0) P("the number of changed files of the pull request is unknown (fail closed)");
    else if (d >= FILE_CAP) P(`the pull request changes ${d} files, at or above the REST listing limit of ${FILE_CAP}: the affected files cannot be enumerated completely (fail closed)`);
    else if (entries.length < d) P(`only ${entries.length} of the ${d} changed files could be listed (fail closed)`);
  }
  if (entries.length >= FILE_CAP) P(`the file listing reached the REST limit of ${FILE_CAP} entries: the affected files cannot be enumerated completely (fail closed)`);
  if (!manifest || !Array.isArray(manifest.checks)) { P("the check manifest is missing or malformed (fail closed)"); return { problems, warnings }; }
  const wf = Array.isArray(o.workflowRuns) ? o.workflowRuns : null;
  for (const c of manifest.checks) {
    if (c.name === GATE_NAME) { P(`${GATE_NAME}: the manifest must not list the gate itself (circular wait)`); continue; }
    if (!touches(names, c.paths)) continue;
    // only runs created by GitHub Actions count: any other app or token able to create a check run of the same name must not satisfy a requirement
    // each check is bound to the workflow file(s) that the manifest names for it: a job of ANOTHER workflow with the same name (a new workflow, or a rejected backend.yml replaced by an echo job elsewhere) never counts. A missing binding or a run whose workflow path is unknown fails closed.
    if (!Array.isArray(c.workflows) || !c.workflows.length || c.workflows.some(w => typeof w !== "string" || !w)) { P(`${c.name}: the manifest names no workflow file for this check (fail closed)`); continue; }
    const wfOk = r => c.workflows.includes(wfPath(r));
    // A check run is only evidence when it is PROVEN to be the job of a real workflow run of this repository for this very head: created by GitHub Actions (any other app or a missing app never counts), and the run it
    // points to (details_url, set by whoever creates a check run) has the same head SHA and repository, a pull_request or push event, and really contains a job with the id, name, status and conclusion of this check
    // run (bindRuns). Anything missing means the run does not count (fail closed).
    const proven = r => r.appId === GITHUB_ACTIONS_APP_ID && wfOk(r) && repo !== undefined && r.runRepo === repo && r.runHeadSha === r.headSha && (r.runEvent === "pull_request" || r.runEvent === "push") && r.jobOk === true;
    const runs = checkRuns.filter(r => r.name === c.name && proven(r));
    // a GitHub Actions run of a required name on THIS head that cannot be proven (unreadable run, completed between the two reads, deleted run, another workflow) is a problem of its own and is never silently ignored:
    // otherwise a failing or pending run could hide behind another proven success of the same name (verification workflows re-run on label events). It may be a read race, so it can clear by waiting.
    for (const r of checkRuns) if (r.name === c.name && r.headSha === headSha && r.appId === GITHUB_ACTIONS_APP_ID && !proven(r)) {
      // a run that was started by another event (workflow_dispatch, schedule, ...) can never become evidence: terminal at once, with the remedy, instead of a 45-minute wait
      const foreign = r.runEvent && r.runEvent !== "pull_request" && r.runEvent !== "push";
      P(foreign ? `${c.name}: a GitHub Actions check run (${r.status}${r.conclusion ? "/" + r.conclusion : ""}) of run ${r.runId || "?"} was started by the event ${r.runEvent} (not pull_request/push) on this head and can never count: push a new commit (a manual dispatch on a pull-request head poisons it)` : `${c.name}: a GitHub Actions check run (${r.status}${r.conclusion ? "/" + r.conclusion : ""}) could not be proven to belong to a run of an allowed workflow for this head (fail closed)`, !foreign);
    }
    // runs of the workflows of this check on the head: tells "not started yet" (may still start) from "never started" and from "finished without the job"
    const wfOfCheck = wf ? wf.filter(w => c.workflows.includes(String(w.path || "").replace(/@.*$/, ""))) : null;
    const notCompleted = wfOfCheck ? wfOfCheck.some(w => w.status !== "completed") : false;
    const missingCanWait = wfOfCheck ? (wfOfCheck.length === 0 ? !!o.inGrace : notCompleted) : false;
    // ALL runs and attempts on the head are read. Per workflow file and job name the newest run (highest run id, then highest attempt) is authoritative: a cancelled run superseded by a label event, or a failed attempt that was re-run, no longer
    // decides, but it is reported (a re-run of a flaky failure must be visible and justified in the review record). Runs without a run id (legacy callers) are never superseded.
    const hasId = r => Number.isFinite(r.runId);
    const groups = new Map(); let loose = 0;
    for (const r of runs.filter(r => r.headSha === headSha)) { const k = hasId(r) ? `${wfPath(r)}\u0000${r.name}` : `loose${loose++}`; (groups.get(k) || groups.set(k, []).get(k)).push(r); }
    const all = [];
    for (const g of groups.values()) {
      g.sort((x, y) => (y.runId - x.runId) || ((y.attempt || 1) - (x.attempt || 1)));
      all.push(g[0]);
      for (const s of g.slice(1)) {
        if (s.status === "completed" && (s.conclusion === "success" || s.conclusion === "skipped")) continue;
        const msg = `${c.name}: an earlier ${hasId(s) ? `run ${s.runId} attempt ${s.attempt || 1}` : "run"} ended ${s.status}${s.conclusion ? "/" + s.conclusion : ""} and was superseded by run ${g[0].runId} attempt ${g[0].attempt || 1}`;
        if (o.strictAttempts) P(msg + " (--strict-attempts)"); else warnings.push(msg);
      }
    }
    // A check name can be defined by two jobs, one per runner mode (HASM_RUNNER_MODE); the job of the other mode is SKIPPED. A skipped run never counts as passing:
    // it is ignored only when the required number of runs of that name really ran, so a check that was skipped everywhere is refused.
    const isSkipped = r => r.status === "completed" && r.conclusion === "skipped";
    const isCancelled = r => r.status === "completed" && r.conclusion === "cancelled";
    const onHead = all.filter(r => !isSkipped(r));
    // A skipped twin never counts as the result of the check, and it never fails it either; but a check whose ONLY run is a skipped twin may still get its real run: the workflow of the other runner mode is still running, or has
    // not started yet inside the start grace (some workflow of the check has no run on the head while another one already finished). Everything else (skipped everywhere, no workflow information) is terminal.
    if (onHead.length === 0 && all.length > 0) {
      const otherNotStarted = !!o.inGrace && wfOfCheck !== null && wfOfCheck.length > 0 && c.workflows.some(w => !wfOfCheck.some(x => String(x.path || "").replace(/@.*$/, "") === w));
      P(`${c.name}: conclusion skipped (no run of this check executed on ${headSha.slice(0, 7)})`, notCompleted || otherNotStarted); continue;
    }
    // A CANCELLED latest run is usually a duplicate that the workflow concurrency cancelled because a newer run of the same workflow started (ready_for_review, synchronize, label events): the superseding run
    // exists but its job may not be listed yet (PR 575, merge-gate run 47713461939: failed after 13 s). It is pending only while that successor is evidenced (a newer or an unfinished run of the SAME workflow file as the cancelled run
    // on the head; a skipped twin of the other runner mode is no successor); a cancelled run that nothing replaced stays a terminal failure, and the hard timeout still fails closed.
    const samePath = (w, r) => String(w.path || "").replace(/@.*$/, "") === wfPath(r);
    const successorOf = r => !!wfOfCheck && wfOfCheck.some(w => samePath(w, r) && (w.status !== "completed" || (Number.isFinite(w.id) && Number.isFinite(r.runId) && w.id > r.runId)));
    const live = onHead.filter(r => !isCancelled(r)), cancelled = onHead.filter(isCancelled);
    if (live.length < (c.count || 1)) {
      if (cancelled.length) { for (const r of live) if (r.status !== "completed") P(`${c.name}: still ${r.status}`, true); else if (r.conclusion !== "success") P(`${c.name}: conclusion ${r.conclusion}`); P(`${c.name}: conclusion cancelled`, cancelled.every(successorOf)); continue; }
      P(`${c.name}: expected ${c.count || 1} run(s) on ${headSha.slice(0, 7)}, found ${onHead.length}${runs.length > all.length || runs.some(r => r.headSha !== headSha) ? " (others belong to an older SHA)" : ""}`, missingCanWait); continue;
    }
    for (const r of live) if (r.status !== "completed") P(`${c.name}: still ${r.status}`, true);
    else if (r.conclusion !== "success") P(`${c.name}: conclusion ${r.conclusion}`);
    for (const r of cancelled) P(`${c.name}: conclusion cancelled`, successorOf(r));
  }
  return { problems, warnings };
}
/** Compatibility wrapper: the problem messages only. */
function evaluate(o) { return evaluateDetailed(o).problems.map(p => p.msg); }

function gh(args) { return execFileSync("gh", args, { encoding: "utf8", maxBuffer: 1 << 27, timeout: 180000 }); }
/** gh api --paginate with --slurp returns an array of pages (REST only: GraphQL is not used anywhere in this tool). */
function ghPages(endpoint, pick) { return JSON.parse(gh(["api", "--paginate", "--slurp", endpoint])).flatMap(pick); }

/**
 * Turns the REST check runs of a commit into evaluate-ready runs and PROVES their origin. api(endpoint) -> parsed JSON (one object), pages(endpoint, pick) -> flattened list.
 * For every check run created by GitHub Actions: the run id comes from its details_url; GET actions/runs/<id> gives path, head SHA, repository and event; GET actions/runs/<id>/jobs?filter=all
 * must contain a job with the same id, run_id, name, head SHA, status and conclusion. Nothing the check run says about itself is trusted without that cross-check.
 * The run id and the attempt of the job are kept so that evaluate can tell a re-run from a second, independent run.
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
    const job = Array.isArray(js) ? js.find(j => j.id === r.id && String(j.run_id) === m[1] && j.name === r.name && j.head_sha === r.head_sha && j.status === r.status && j.conclusion === r.conclusion) : undefined;
    out.jobOk = !!job;
    out.runId = Number(m[1]); out.attempt = job && Number.isFinite(job.run_attempt) ? job.run_attempt : 1;
    return out;
  });
}

/**
 * Reads everything the decision needs from GitHub (REST only): the pull request, its COMPLETE file list with rename sources, the base tip and the containment of it in the head, the workflow runs of the head
 * and ALL check runs (filter=all) of the manifest names, bound with bindRuns. api(endpoint) -> object, pages(endpoint, pick) -> flattened list.
 */
function collect({ api, pages, repo, pr, manifest }) {
  const prObj = api(`repos/${repo}/pulls/${pr}`);
  const headSha = prObj.head.sha;
  const baseRef = prObj.base.ref;
  const files = pages(`repos/${repo}/pulls/${pr}/files?per_page=100`, p => p.map(f => ({ filename: f.filename, previous_filename: f.previous_filename, status: f.status })));
  const tip = api(`repos/${repo}/branches/${encodeURIComponent(baseRef)}`).commit.sha;
  const cmp = api(`repos/${repo}/compare/${tip}...${headSha}`);
  const wanted = new Set((manifest.checks || []).map(c => c.name));
  const raw = pages(`repos/${repo}/commits/${headSha}/check-runs?filter=all&per_page=100`, p => p.check_runs);
  const total = api(`repos/${repo}/commits/${headSha}/check-runs?filter=all&per_page=1`).total_count;
  const workflowRuns = pages(`repos/${repo}/actions/runs?head_sha=${headSha}&per_page=100`, p => p.workflow_runs)
    .filter(w => w.head_sha === headSha && w.repository && w.repository.full_name === repo).map(w => ({ id: w.id, path: w.path, status: w.status, conclusion: w.conclusion, event: w.event, attempt: w.run_attempt }));
  const data = {
    repo, headSha, defaultBranch: api(`repos/${repo}`).default_branch, state: prObj.state, changedFiles: prObj.changed_files, files, workflowRuns,
    base: { ref: baseRef, tipSha: tip, behindBy: cmp && Number.isInteger(cmp.behind_by) ? cmp.behind_by : undefined },
    checkRuns: bindRuns(raw.filter(r => wanted.has(r.name)), { repo, api, pages }),
  };
  // the listing must be complete: a truncated check-run listing could hide a failed run
  if (Number.isInteger(total) && raw.length < total) data.listingProblem = `only ${raw.length} of ${total} check runs of the head could be listed (fail closed)`;
  return data;
}

/**
 * The gate loop. collectFn() -> data (fresh read each call), evaluate on it, and either finish or wait. Hard deadline (now()-based), fail closed on timeout, on terminal problems and after 3 consecutive read errors.
 * sleep(ms) and now() are injectable for tests. Returns {code, problems, warnings, timedOut, polls}.
 */
function runGate({ collectFn, expectSha, manifest, waitSeconds = 0, intervalSeconds = 30, graceSeconds = 300, strictAttempts = false, sleep, now = Date.now, log = () => {} }) {
  const start = now(), deadline = start + waitSeconds * 1000;
  let polls = 0, errors = 0;
  for (;;) {
    polls++;
    let data;
    try { data = collectFn(); errors = 0; } catch (e) {
      errors++;
      const msg = `could not read GitHub data: ${String(e && e.message || e).split("\n")[0].slice(0, 200)}`;
      if (waitSeconds <= 0 || errors >= 3 || now() >= deadline) return { code: 1, problems: [msg], warnings: [], polls };
      log(`read error (${errors}/3), retrying`); sleep(Math.max(1, Math.min(intervalSeconds * 1000, deadline - now()))); continue;
    }
    const r = evaluateDetailed({ ...data, expectSha, manifest, strictAttempts, inGrace: now() - start < graceSeconds * 1000 });
    if (data.listingProblem) r.problems.push({ msg: data.listingProblem, wait: true });
    if (!r.problems.length) return { code: 0, problems: [], warnings: r.warnings, polls, data };
    const terminal = r.problems.filter(p => !p.wait);
    if (terminal.length || waitSeconds <= 0) return { code: 1, problems: r.problems.map(p => p.msg), warnings: r.warnings, polls, data };
    if (now() >= deadline) return { code: 1, problems: r.problems.map(p => p.msg).concat(`timed out after ${waitSeconds} s while waiting for the checks above`), warnings: r.warnings, timedOut: true, polls, data };
    log(`waiting (${r.problems.length} pending): ${r.problems.map(p => p.msg).join("; ").slice(0, 400)}`);
    sleep(Math.max(1, Math.min(intervalSeconds * 1000, deadline - now())));
  }
}

/** The checkout this script lives in must be the tip of the DEFAULT branch (which must also be the pull request's base) or one of its ancestors (so it contains no pull-request code). api(endpoint) -> object. Returns a problem string or null. */
function trustedCheckoutProblem({ api, repo, baseRef, checkoutSha, headSha }) {
  const def = api(`repos/${repo}`).default_branch;
  if (baseRef !== def) return `the pull request targets ${JSON.stringify(baseRef)}, not the default branch ${JSON.stringify(def)}: the checkout of a non-default branch is not trusted (fail closed)`;
  if (!SHA40.test(String(checkoutSha || ""))) return "the checkout of the verification tool has no readable commit (fail closed)";
  if (checkoutSha === headSha) return "the verification tool runs from the pull-request head, not from the base branch (fail closed)";
  const tip = api(`repos/${repo}/branches/${encodeURIComponent(baseRef)}`).commit.sha;
  if (tip === checkoutSha) return null;
  const cmp = api(`repos/${repo}/compare/${checkoutSha}...${tip}`);
  return cmp && (cmp.status === "ahead" || cmp.status === "identical") ? null : `the verification tool's checkout ${checkoutSha.slice(0, 7)} is not on ${baseRef} (compare says ${cmp && cmp.status}): refusing to run untrusted verification logic`;
}

/**
 * Does a workflow file run on a push to `branch`? {runs, unsure}: block `push:` with no `paths`/`paths-ignore`/`tags` filter and no `branches` filter (or one containing the branch) runs on every push; a path filter, a flow-style or
 * scalar push trigger, or a branches filter that cannot be read exactly is `unsure` (fail closed).
 */
function pushWorkflowsOf(text, branch = "main") {
  const t = triggersOf(text);
  if (!t.push) return { runs: false };
  if (t.unsure) return { runs: true, unsure: t.unsure };
  if (t.inline && !/^\{\s*\}$/.test(t.inline)) return { runs: true, unsure: "inline push value" };
  const blk = t.block;
  if (blk.some(l => /^(paths|paths-ignore|tags|tags-ignore)\s*:/.test(l))) return { runs: true, unsure: "push has a path or tag filter" };
  const b = blk.find(l => l.startsWith("branches:")); if (!b) return { runs: true };
  const names = b.slice(9).trim().replace(/^\[|\]$/g, "").split(",").map(x => x.trim().replace(/^["']|["']$/g, "")).filter(Boolean);
  if (!names.length) return { runs: true, unsure: "block-style branches list" };
  return names.includes(branch) ? { runs: true } : (names.some(n => /[*]/.test(n)) ? { runs: true, unsure: "branch pattern" } : { runs: false });
}

/** The workflow files of a commit with their push behaviour: {expected:[{path,runs,unsure?}]} or {problem} (a truncated tree cannot be evaluated: fail closed). api(endpoint) -> parsed JSON. */
function expectedPushWorkflows({ api, repo, sha }) {
  const def = api(`repos/${repo}`).default_branch;
  const tree = api(`repos/${repo}/git/trees/${sha}?recursive=1`);
  if (tree.truncated) return { problem: "the file tree of the commit is truncated: the expected push workflows cannot be determined (fail closed)" };
  const expected = tree.tree.filter(f => /^\.github\/workflows\/[^/]+\.ya?ml$/.test(f.path)).map(f => ({ path: f.path, ...pushWorkflowsOf(Buffer.from(api(`repos/${repo}/contents/${f.path}?ref=${sha}`).content, "base64").toString("utf8"), def) }));
  return { expected };
}

/**
 * Post-merge signal for a push run set (owner instruction 2026-12-04): the push runs of ONE commit on the base branch (normally the merge commit). A run that was cancelled, failed, timed out, was never
 * allowed to run (action_required, stale, startup_failure) or neutral is a HARD failure: main is unhealthy, further merges are suspended until fixed (CLAUDE.md). Per workflow file the newest run decides
 * (a later successful re-run clears an earlier failure, which is then a warning). Runs not yet completed are pending (the merge counts as unverified). Returns {problems, pending, warnings, workflows}.
 * runs: [{id, path, status, conclusion, event, attempt}] of head_sha === sha.
 */
function evaluateMainPush(runs, sha, expected) {
  const problems = [], pending = [], warnings = [];
  if (!SHA40.test(String(sha))) return { problems: ["the commit SHA must be a full 40-character lowercase hex SHA"], pending, warnings, workflows: 0 };
  const by = new Map();
  for (const r of (runs || []).filter(r => r.event === "push")) (by.get(String(r.path || "").replace(/@.*$/, "")) || by.set(String(r.path || "").replace(/@.*$/, ""), []).get(String(r.path || "").replace(/@.*$/, ""))).push(r);
  if (!by.size) problems.push(`no push workflow run exists for ${sha.slice(0, 7)} (a push run that never started or was deleted is a failure signal)`);
  // every workflow file of the commit that runs on push must have produced a run (a workflow whose run is missing was never started, deleted or silently replaced); `expected` is the list from pushWorkflowsOf over the files of that commit
  for (const e of expected || []) {
    if (e.unsure) problems.push(`${e.path}: its push trigger cannot be evaluated exactly (${e.unsure}); treated as unverified (fail closed)`);
    else if (e.runs && !by.has(e.path)) problems.push(`${e.path}: runs on push but has NO push run for ${sha.slice(0, 7)} (never started, deleted or replaced): treat as unverified`);
  }
  for (const [p, g] of by) {
    g.sort((x, y) => (y.id - x.id) || ((y.attempt || 1) - (x.attempt || 1)));
    const n = g[0], label = `${p.replace(/^\.github\/workflows\//, "")} run ${n.id}`;
    if (n.status !== "completed") pending.push(`${label} is ${n.status}`);
    else if (n.conclusion !== "success" && n.conclusion !== "skipped") problems.push(`${label} concluded ${n.conclusion} on the push to ${sha.slice(0, 7)}: main CI is unhealthy, suspend merges and fix main first`);
    for (const o of g.slice(1)) if (o.status === "completed" && o.conclusion !== "success" && o.conclusion !== "skipped") warnings.push(`${label}: an earlier run ${o.id} concluded ${o.conclusion}`);
  }
  return { problems, pending, warnings, workflows: by.size };
}

function usage(msg) { console.error(`verify-head: ${msg}\nusage: node tools/verify/verify-head.js --pr <n> --expect-sha <40 hex> [--wait <s>] [--interval <s>] [--grace <s>] [--strict-attempts] [--require-trusted-checkout] [--manifest <file>] [--input <json>]`); process.exit(2); }

function main() {
  const a = process.argv.slice(2); const get = k => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : null; };
  const has = k => a.includes(k);
  if (has("--main-push")) {
    const sha = get("--main-push"); if (!SHA40.test(String(sha))) usage("--main-push needs a full 40-character lowercase hex SHA");
    const repo = process.env.GITHUB_REPOSITORY || gh(["api", "repos/{owner}/{repo}", "--jq", ".full_name"]).trim();
    const api0 = e => JSON.parse(gh(["api", e]));
    const ex = expectedPushWorkflows({ api: api0, repo, sha });
    if (ex.problem) { console.error("POST-MERGE VERIFICATION FAILED:\n - " + ex.problem); process.exit(1); }
    const expected = ex.expected;
    const runs = ghPages(`repos/${repo}/actions/runs?head_sha=${sha}&event=push&per_page=100`, p => p.workflow_runs).filter(w => w.head_sha === sha && w.repository && w.repository.full_name === repo).map(w => ({ id: w.id, path: w.path, status: w.status, conclusion: w.conclusion, event: w.event, attempt: w.run_attempt }));
    const r = evaluateMainPush(runs, sha, expected);
    for (const w of r.warnings) console.warn(`WARNING: ${w}`);
    if (r.problems.length) { console.error("POST-MERGE VERIFICATION FAILED (hard failure signal):\n - " + r.problems.join("\n - ")); process.exit(1); }
    if (r.pending.length) { console.log("PENDING (the merge counts as unverified):\n - " + r.pending.join("\n - ")); process.exit(3); }
    console.log(`All ${r.workflows} push workflow run(s) of ${sha.slice(0, 7)} completed successfully`); return;
  }
  const expectSha = get("--expect-sha");
  if (expectSha === null || expectSha === undefined || expectSha.startsWith("--")) usage("--expect-sha <full 40-character SHA> is mandatory");
  if (!SHA40.test(expectSha)) usage(`--expect-sha must be a full 40-character lowercase hex SHA (got ${JSON.stringify(expectSha)})`);
  const num = (k, d, max) => { const v = get(k); if (v === null) return d; if (!/^\d+$/.test(v) || Number(v) > max) usage(`${k} must be an integer from 0 to ${max}`); return Number(v); };
  const waitSeconds = num("--wait", 0, MAX_WAIT_SECONDS), intervalSeconds = Math.max(5, num("--interval", 30, 600)), graceSeconds = num("--grace", 300, 3600);
  // the manifest of the TRUSTED checkout (next to this script), never of the current directory (a pull-request checkout could carry a weakened one)
  const manifestPath = path.resolve(get("--manifest") || path.join(__dirname, "..", "..", ".github", "required-checks.json"));
  const manifestText = fs.readFileSync(manifestPath, "utf8");
  console.log(`manifest: ${manifestPath} sha256 ${crypto.createHash("sha256").update(manifestText).digest("hex")}`);
  const manifest = JSON.parse(manifestText);
  let result;
  if (get("--input")) {
    const data = JSON.parse(fs.readFileSync(get("--input"), "utf8"));
    result = runGate({ collectFn: () => data, expectSha, manifest, waitSeconds: 0, strictAttempts: has("--strict-attempts"), sleep: () => {} });
  } else {
    const pr = get("--pr"); if (!pr || !/^\d+$/.test(pr)) usage("--pr <number> or --input required");
    const repo = process.env.GITHUB_REPOSITORY || gh(["api", "repos/{owner}/{repo}", "--jq", ".full_name"]).trim();
    const api = e => JSON.parse(gh(["api", e]));
    if (has("--require-trusted-checkout")) {
      let checkoutSha = ""; try { checkoutSha = execFileSync("git", ["-C", __dirname, "rev-parse", "HEAD"], { encoding: "utf8" }).trim(); } catch { /* reported below */ }
      let bad;
      try { const prObj = api(`repos/${repo}/pulls/${pr}`); bad = trustedCheckoutProblem({ api, repo, baseRef: prObj.base.ref, checkoutSha, headSha: prObj.head.sha }); } catch (e) { bad = "could not verify the checkout of the verification tool: " + String(e.message).split("\n")[0]; }
      if (bad) { console.error("HEAD VERIFICATION FAILED:\n - " + bad); process.exit(1); }
      console.log(`trusted checkout: ${checkoutSha.slice(0, 7)} is on the base branch`);
    }
    result = runGate({ collectFn: () => collect({ api, pages: ghPages, repo, pr, manifest }), expectSha, manifest, waitSeconds, intervalSeconds, graceSeconds, strictAttempts: has("--strict-attempts"),
      sleep: ms => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms), log: m => console.log(`[${new Date().toISOString()}] ${m}`) });
  }
  for (const w of result.warnings) console.warn(`WARNING: ${w}`);
  if (result.code !== 0) { console.error("HEAD VERIFICATION FAILED:\n - " + result.problems.join("\n - ")); process.exit(1); }
  console.log(`All required checks are green on ${expectSha.slice(0, 7)} (${result.polls} evaluation${result.polls === 1 ? "" : "s"})`);
}
module.exports = { expectedPushWorkflows, pushWorkflowsOf, evaluateMainPush, evaluate, evaluateDetailed, bindRuns, collect, runGate, trustedCheckoutProblem, touchedNames, globToRe, touches, GITHUB_ACTIONS_APP_ID, GATE_NAME, FILE_CAP, SHA40 };
if (require.main === module) main();
