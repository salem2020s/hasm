#!/usr/bin/env node
// CI weakening guard (Phase 4.0). Compares a base revision with the working tree and fails when a change could silently weaken verification:
//  * the PostgreSQL expected-count registry in backend.yml loses a class, lowers a count, repeats a key or becomes unparseable (fail closed);
//  * a workflow ADDS (occurrence counts, not presence) continue-on-error, a constant-false/never condition, an ignored failure (|| true, || exit 0) or a dotnet test --filter, narrows a paths filter,
//    adds a job-level name (which renames its check), removes a required job, is deleted or is renamed away;
//  * the number of test attributes/cases (PostgreSQL/xUnit, frontend, Playwright) decreases, or skipped/ignored/focused tests are added;
//  * the ONE sanctioned selection form `--filter "$(node tools/verify/pg-shard.js filter --shard ${{ matrix.shard }} --of N)"` is exempt in backend.yml only (it needs tools/verify/pg-shard.js and a postgres-integration job that depends on pg-shard); every other --filter is a finding;
//  * protected verification files (this guard, the check manifest, the secret allow list, the verification workflow, CODEOWNERS) change without the owner approval flag (env CI_CHANGE_APPROVED=1, set from an owner label).
//  * R-REG (informational, never a finding; owner decision DP-02): a diff of backend.yml made only of registry entry lines, comments inside the registry block and the carrier title is reported as a registry bookkeeping edit (registryBookkeeping).
// Limits (documented, not hidden): without a GitHub ruleset that requires these checks nothing enforces them at merge time; label approval is not bound to a commit.
// Usage: node tools/verify/ci-guard.js --base <git ref> [--root <dir>]   Exit 0 = clean, 1 = findings.
"use strict";
const { execFileSync } = require("child_process");
const { triggersOf } = require("./workflow-triggers.js");
const fs = require("fs");
const path = require("path");

const pipe = { encoding: "utf8", maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] };
function git(root, args) { return execFileSync("git", ["-C", root, ...args], pipe); }
function showBase(root, base, file) { try { return git(root, ["show", `${base}:${file}`]); } catch { return null; } }
function gitGrepCount(root, ref, pattern, pathspec) {
  try {
    const out = git(root, ["grep", "-E", "-c", ...(ref ? [] : ["--untracked"]), pattern, ...(ref ? [ref] : []), "--", ...pathspec]);
    return out.split("\n").filter(Boolean).reduce((n, l) => n + Number(l.slice(l.lastIndexOf(":") + 1)), 0);
  } catch { return 0; }      // git grep exits 1 when nothing matches
}

/** Strips a trailing YAML/Python comment (a # outside quotes) from one line. */
function stripComment(line) {
  let q = null;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) { if (c === q) q = null; }
    else if (c === '"' || c === "'") q = c;
    else if (c === "#" && (i === 0 || /\s/.test(line[i - 1]))) return line.slice(0, i);
  }
  return line;
}

/** Per-class expected counts of the EXPECTED = { ... } block. Returns {map, errors}: duplicate keys and malformed entries are errors (fail closed). */
function parseRegistry(text) {
  if (!text) return null;
  const m = text.match(/EXPECTED\s*=\s*\{([\s\S]*?)\n\s*\}\s*\n/);
  if (!m) return null;
  const map = {}; const errors = [];
  const body = m[1].split("\n").map(stripComment).join("\n");
  const entries = body.split(",").map(s => s.trim()).filter(Boolean);
  for (const e of entries) {
    const x = e.match(/^"([A-Za-z0-9_]+)"\s*:\s*(\d+)$/);
    if (!x) { errors.push(`unparseable registry entry: ${e.slice(0, 60)}`); continue; }
    if (x[1] in map) errors.push(`duplicate registry key ${x[1]}`);
    map[x[1]] = Number(x[2]);
  }
  return { map, errors };
}

const bool = String.raw`["']?\s*(?:true|yes|on|1)\s*["']?`;
const WEAKENERS = [
  [new RegExp(String.raw`continue-on-error\s*:\s*(?:${bool}|\$\{\{\s*(?:true|1)\s*\}\})`, "gi"), "continue-on-error enabled"],
  [/^\s*(?:-\s*)?if\s*:\s*["']?\s*(?:false|0|never|1\s*==\s*2|\$\{\{\s*(?:false|0)\s*\}\})\s*["']?\s*$/gim, "a job or step disabled with a constant-false condition"],
  [/\|\|\s*(?:true|exit\s+0|:)(?=\s|$|;|\))/g, "a command that ignores failure"],
  [/dotnet\s+test[\s\S]{0,1500}?--filter/gi, "dotnet test with --filter"],
  [/TestCaseFilter/gi, "a test case filter property or runsettings key (VSTestTestCaseFilter, RunConfiguration.TestCaseFilter)"],
  [/dotnet\s+test[\s\S]{0,1500}?(?:--settings|\.runsettings)/gi, "dotnet test with a settings file (it can carry a test case filter)"],
  [/--no-verify|--no-gpg-sign/g, "a bypass flag"],
  [/^\s*["']?(?:checks|statuses)["']?\s*:\s*["']?write\b|\{[^}\n]*["']?\b(?:checks|statuses)["']?\s*:\s*["']?write\b/gim, "a checks or statuses write permission (a workflow step could forge a check run of a required name)"],
  [/^\s*["']?permissions["']?\s*:\s*["']?write-all\b/gim, "permissions: write-all"],
  [/^[^#\n]*\bpull_request_target\b/gm,"pull_request_target (it would run pull-request code with repository secrets and, on the self-hosted runner, on the development machine)"],
];
// The ONE sanctioned selection form (owner-authorized 2026-11-29, docs/CI-OPTIMIZATION-PROPOSAL.md section 4): the shard filter generated from the registry by tools/verify/pg-shard.js, only in backend.yml.
// It must be preceded and followed by whitespace (no glued text, no `$EXTRA`, no `""&...`). Anything else (a plain --filter, another selection command, a changed argument list, a pipe) is NOT matched here and stays a finding.
const SANCTIONED_SHARD_FILTER = /(?<=\s)--filter\s+"\$\(node tools\/verify\/pg-shard\.js filter --shard \$\{\{ matrix\.shard \}\} --of ([1-9][0-9]?)\)"(?=\s|$)/g;
const BACKEND_WF = ".github/workflows/backend.yml";
const stripSanctioned = (text, rel) => (rel === BACKEND_WF ? text.replace(SANCTIONED_SHARD_FILTER, "SANCTIONED_SHARD_FILTER") : text);
const IF_SHARD = "${{ vars.HASM_RUNNER_MODE != 'self-hosted' }}", IF_AGG = "${{ always() && vars.HASM_RUNNER_MODE != 'self-hosted' }}";
/** The lines of job <id> (2-space indented key) up to the next job or top-level key; null when absent. Exact id match. */
function jobBlock(lines, id) {
  const at = lines.findIndex(l => l.trimEnd() === `  ${id}:`); if (at < 0) return null;
  const rest = lines.slice(at + 1); const end = rest.findIndex(l => (l.trim() && /^\S/.test(l)) || /^  [A-Za-z0-9_-]+\s*:\s*$/.test(l));
  return rest.slice(0, end < 0 ? rest.length : end);
}

// Canonical gate commands (the ENTIRE single-line `run:` of their own step). The gates are bound to the current run: run id, attempt and SHA come from the github context, never from variables or files.
const PATHARG = String.raw`[A-Za-z0-9_./"$-]+`;
const CTX = String.raw`--run-id \$\{\{ github\.run_id \}\} --attempt \$\{\{ github\.run_attempt \}\} --sha \$\{\{ github\.sha \}\}`;
const canon = (cmd, n) => new RegExp("^" + {
  "check-shard": String.raw`node tools/verify/pg-shard\.js check-shard --shard \$\{\{ matrix\.shard \}\} --of ${n} --trx ${PATHARG} --out ${PATHARG} ${CTX}`,
  verify: String.raw`node tools/verify/pg-shard\.js verify --dir ${PATHARG} --of ${n} ${CTX}`,
  discover: String.raw`node tools/verify/pg-shard\.js discover --list ${PATHARG}`,
}[cmd] + "$");
const CANON_RESULT = /^test "\$\{\{ needs\.pg-shard\.result \}\}" = "success"$/;
// Record-only reuse (A1, D-315; tools/verify/record-reuse.js): the ONLY step-level condition allowed in the shard jobs, and the canonical form of the reuse step (there is no attestation artifact).
const TOKEN_LINE = "GITHUB_TOKEN: ${{ github.token }}";
const REUSE_IF = "${{ steps.reuse.outputs.reuse != 'true' }}";
const CANON_REUSE = /^node tools\/verify\/record-reuse\.js check --job postgres-integration$/;
const stepVal = (st, key) => { const r = st.map(l => l.match(new RegExp("^(?:      - |        )" + key + "\\s*:\\s*(.*)$"))).find(Boolean); return r ? r[1].trim() : undefined; };
/** Steps of a job block: arrays of lines, each starting at a `      - ` item. */
function stepsOf(block) { const out = []; for (const l of block) { if (/^      - /.test(l)) out.push([l]); else if (out.length && /^ {8,}\S/.test(l)) out[out.length - 1].push(l); } return out; }
/** Every gate (marker text) must be its OWN step whose `run:` is exactly the canonical single-line command; a step may carry only `name` and `run`. Anything that could stop a gate from really running or failing is refused in the whole job. */
function gateSteps(block, jobName, want, N, F) {
  const text = block.join("\n"); const steps = stepsOf(block);
  for (const [re, what] of [[/^\s*(?:-\s+)?shell\s*:/m, "a shell: key"], [/^\s*(?:-\s+)?defaults\s*:/m, "defaults:"], [/GITHUB_ACTIONS/, "GITHUB_ACTIONS"], [/set\s+\+e/, "set +e"], [/--registry/, "--registry"], [/\bexit\s+0\b/, "exit 0"]])
    if (re.test(text)) F(`job ${jobName}: ${what} is not allowed`);
  const sanctionedStripped = s => s.replace(SANCTIONED_SHARD_FILTER, "");
  const used = new Set();
  for (const st of steps) {
    const body = st.join("\n"); const keys = st.map(l => (l.match(/^(?:      - |        )([A-Za-z-]+)\s*:/) || [])[1]).filter(Boolean);
    const marker = want.find(([m]) => body.includes(m));
    if (!marker) { if (/tools\/verify|pg-shard/.test(sanctionedStripped(body))) F(`job ${jobName}: a step mentions tools/verify or pg-shard but is not a gate step`); continue; }
    const run = (st.map(l => l.match(/^(?:      - |        )run\s*:\s*(.*)$/)).find(Boolean) || [])[1];
    const [m, rx] = marker;
    if (!run || !rx.test(run.trim())) F(`job ${jobName}: the step containing "${m}" must have exactly the canonical single-line run (got: ${String(run).slice(0, 80)})`);
    if (keys.some(k => !(m === "record-reuse.js" ? ["name", "run", "if", "id", "env"] : ["name", "run", "if", "id"]).includes(k))) F(`job ${jobName}: the gate step "${m}" may only have name and run (and the canonical reuse condition)`);
    if (stepVal(st, "if") !== undefined && stepVal(st, "if") !== REUSE_IF) F(`job ${jobName}: the gate step "${m}" has a condition other than the canonical reuse condition`);
    if (stepVal(st, "id") !== undefined && stepVal(st, "id") !== "reuse") F(`job ${jobName}: the gate step "${m}" has an unexpected id`);
    if (used.has(m)) F(`job ${jobName}: gate "${m}" appears in more than one step`); used.add(m);
  }
  for (const [m] of want) if (!used.has(m)) F(`job ${jobName}: the gate step "${m}" is missing`);
}
// ---- GOLDEN TEMPLATE of the two guarded jobs (PR 351 review 2: a positional guard is the wrong tool, valid YAML defeats line and column checks) ----
// The text of the jobs pg-shard and postgres-integration must equal tools/verify/golden/backend-pg-jobs.tpl byte for byte (after LF normalisation and trimming trailing blank lines).
// Only two regions are variable and individually validated: the lines of the registry block (checked by the registry rules: counts only rise, no duplicates) and the test count in the
// title of the registry carrier step (it must equal the registry total). Environment, services, keys, order, indentation, run lines and action refs are all fixed by the template, so
// no env, services, $GITHUB_ENV or $GITHUB_PATH write, explicit key, wrong indentation or key placed after `steps:` can be added without editing the (protected) template.
const GOLDEN_FILE = "tools/verify/golden/backend-pg-jobs.tpl";
const GOLDEN_JOBS = ["pg-shard", "postgres-integration"];
const lfLines = t => t.replace(/\r\n/g, "\n").split("\n");
/** Any character that is not printable ASCII (after CRLF to LF) is refused: YAML treats a lone CR, NEL (U+0085), U+2028 and U+2029 as line breaks that JavaScript line splitting does not see. */
const badChars = t => { const x = t.replace(/\r\n/g, "\n"); const m = /[^\x20-\x7E\n]/.exec(x); return m ? `U+${m[0].codePointAt(0).toString(16).toUpperCase().padStart(4, "0")}` : null; };
/** The workflow split at its single top-level `jobs:` line: { top (lines before), jobs (lines after) } or null. */
function splitJobs(text) {
  const lines = lfLines(text); const at = lines.map((l, i) => (l === "jobs:" ? i : -1)).filter(i => i >= 0);
  return at.length === 1 ? { top: lines.slice(0, at[0]), jobs: lines.slice(at[0] + 1) } : null;
}
/** Problems of the shape of the jobs section: every non-comment line at indent 2 or less must be exactly `  <id>:` with a unique id (no quotes, no space before the colon, no explicit or flow keys). */
function jobsSectionProblems(jobLines) {
  const ids = new Set(); const out = []; let first = true;
  for (const l of jobLines) {
    if (!l.trim() || /^\s*#/.test(l)) continue;
    if (first) { first = false; if (l.search(/\S/) !== 2) out.push(`the jobs section must be indented by exactly 2 spaces: ${JSON.stringify(l.slice(0, 40))}`); }
    if (l.search(/\S/) > 2) continue;
    const m = /^  ([A-Za-z0-9_-]+):$/.exec(l);
    if (!m) { out.push(`an unusual line in the jobs section (a job key must be exactly "  <id>:"): ${JSON.stringify(l.slice(0, 50))}`); continue; }
    if (ids.has(m[1])) out.push(`duplicate job id ${m[1]}`); ids.add(m[1]);
  }
  return out;
}
/** The top-level block (name, on, permissions, concurrency) without comment lines, pinned by the template. */
const topText = topLines => topLines.filter(l => l.trim() && !/^\s*#/.test(l)).join("\n");
/** Exact lines of job <id> (header included) inside the jobs section up to the next job, trailing blank lines trimmed; null when absent or not unique. */
function rawJob(text, id) {
  const sj = splitJobs(text); if (!sj) return null;
  const lines = sj.jobs; const at = lines.map((l, i) => (l === `  ${id}:` ? i : -1)).filter(i => i >= 0);
  if (at.length !== 1) return null;
  let end = lines.length;
  for (let i = at[0] + 1; i < lines.length; i++) if (/^  [A-Za-z0-9_-]+:$/.test(lines[i])) { end = i; break; }
  const out = lines.slice(at[0], end); while (out.length && !out[out.length - 1].trim()) out.pop();
  return out;
}
/** Replaces the two variable regions by placeholders; returns {text, registryLines, count}. A job without them is returned unchanged (and then differs from the template). */
function templateOf(jobLines) {
  const out = []; let registry = null, count = null;
  for (let i = 0; i < jobLines.length; i++) {
    const l = jobLines[i];
    const m = /^( +(?:- )?name: Registry of the expected PostgreSQL test counts \()(\d+)( tests, checked per class by the gates above\))$/.exec(l);
    if (m) { count = Number(m[2]); out.push(m[1] + "{{COUNT}}" + m[3]); continue; }
    out.push(l);
    if (l === "            EXPECTED = {" && registry === null) {
      const j = jobLines.indexOf("            }", i + 1); if (j < 0) return null;
      registry = jobLines.slice(i + 1, j);
      // every line must stay inside the block scalar and have exactly the shape of a registry comment or entry line (no other text can hide there)
      if (registry.some(x => x.trim() && !/^ {14,}(?:# .*|"[A-Za-z0-9_]+": \d+(?:, "[A-Za-z0-9_]+": \d+)*,?(?: # .*)?)$/.test(x))) return null;
      out.push("{{REGISTRY}}"); i = j - 1;
    }
  }
  return { text: out.join("\n"), registryLines: registry, count };
}
/** The template text of a workflow (the two jobs, sections separated by `#### <id>`), or null. Used to create and to check the golden file. */
function pgJobsTemplate(workflowText) {
  const sj = splitJobs(workflowText); if (!sj) return null;
  const parts = [`#### top\n${topText(sj.top)}`];
  for (const id of GOLDEN_JOBS) { const j = rawJob(workflowText, id); if (!j) return null; const t = templateOf(j); if (!t) return null; parts.push(`#### ${id}\n${t.text}`); }
  return parts.join("\n") + "\n";
}
function goldenFindings(root, workflowText, registryMap) {
  const out = []; const F = m => out.push(`${BACKEND_WF}: ${m}`);
  const gp = path.join(root, GOLDEN_FILE);
  if (!fs.existsSync(gp)) { F(`the golden template ${GOLDEN_FILE} is missing`); return out; }
  const golden = fs.readFileSync(gp, "utf8").replace(/\r\n/g, "\n");
  const bc = badChars(workflowText) || badChars(golden);
  if (bc) { F(`the workflow or the golden template contains ${bc}: only printable ASCII, LF and CRLF are allowed (a lone CR, NEL, U+2028/2029, BOM or tab is a YAML line break or separator the guard cannot see)`); return out; }
  const sj0 = splitJobs(workflowText);
  if (!sj0) { F("the workflow must have exactly one top-level `jobs:` line"); return out; }
  jobsSectionProblems(sj0.jobs).forEach(F);
  allJobsShape(workflowText).forEach(F);
  const sections = {}; let cur = null;
  for (const l of golden.replace(/\n$/, "").split("\n")) { const h = /^#### (\S+)$/.exec(l); if (h) { cur = h[1]; sections[cur] = []; } else if (cur) sections[cur].push(l); }
  if (!sections.top || topText(sj0.top) !== sections.top.join("\n")) F(`the top-level block (name, on, permissions, concurrency) differs from the golden template ${GOLDEN_FILE}`);
  for (const id of GOLDEN_JOBS) {
    const j = rawJob(workflowText, id); if (!j) { F(`job ${id} is missing or not unique`); continue; }
    const t = templateOf(j); if (!t) { F(`job ${id}: its text could not be normalised against the golden template (registry block outside the scalar)`); continue; }
    if (!sections[id] || t.text !== sections[id].join("\n")) {
      const a = t.text.split("\n"), b = (sections[id] || []).join("\n").split("\n"); let k = 0; while (k < a.length && a[k] === b[k]) k++;
      F(`job ${id} differs from the golden template ${GOLDEN_FILE} (first difference at job line ${k + 1}: ${JSON.stringify(String(a[k]).slice(0, 80))} against ${JSON.stringify(String(b[k]).slice(0, 80))})`);
    }
    if (id === "postgres-integration" && t.count !== null && registryMap) { const sum = Object.values(registryMap).reduce((x, y) => x + y, 0); if (t.count !== sum) F(`the registry carrier title says ${t.count} tests, the registry totals ${sum}`); }
  }
  return out;
}
/** Record-only reuse (record-reuse.js) inside the shard jobs: only when a job references it. The reuse step is canonical, unique and right after a plain checkout (no `with:`: no ref, repository or path); every later step carries exactly the canonical condition (so a wrong decision can only skip work, never a gate that runs before it); nothing else writes the step output; no attestation artifact exists (the evidence is recomputed from git objects, D-315); the job may read actions metadata. */
function reuseRules(block, name, isAgg, F) {
  const text = block.join("\n"); if (!/record-reuse|steps\.reuse/.test(text)) return;
  const steps = stepsOf(block); const idx = steps.findIndex(st => st.join("\n").includes("record-reuse.js"));
  if (idx < 0) return F(`job ${name}: steps.reuse is referenced but the reuse step is missing`);
  const rs = steps[idx]; const keys = rs.map(l => (l.match(/^(?:      - |        )([A-Za-z-]+)\s*:/) || [])[1]).filter(Boolean);
  if ((text.match(/record-reuse\.js/g) || []).length !== 1) F(`job ${name}: the reuse tool must appear exactly once`);
  if (!CANON_REUSE.test(stepVal(rs, "run") || "") || stepVal(rs, "id") !== "reuse" || keys.some(k => !["name", "id", "run", "env"].includes(k)) || rs.some(l => /^ {10,}\S/.test(l) && l.trim() !== TOKEN_LINE)) F(`job ${name}: the reuse step must be exactly: id reuse, run node tools/verify/record-reuse.js check --job postgres-integration`);
  if ((text.match(/^\s*(?:-\s+)?id\s*:\s*reuse\s*$/gm) || []).length !== 1) F(`job ${name}: exactly one step may have id reuse`);
  if (/GITHUB_OUTPUT/.test(text)) F(`job ${name}: no step may write GITHUB_OUTPUT (only the reuse tool sets steps.reuse)`);
  if (/tested-/.test(text)) F(`job ${name}: no attestation artifact is allowed (the reuse evidence is recomputed from git objects)`);
  // the token is passed exactly once and ONLY in the env of the reuse step (no `env` of the job or of any other step carries it). Residual exposure, accepted: actions/checkout itself stores a repository token in .git/config, readable by the later PR-controlled build and test steps (contents: read and actions: read only; it must stay, the reuse step fetches commits with it)
  const tokenLines = block.filter(l => /GITHUB_TOKEN/.test(l));
  if (tokenLines.length !== 1 || tokenLines[0].trim() !== TOKEN_LINE || !rs.includes(tokenLines[0]) || !rs.some(l => /^        env\s*:\s*$/.test(l))) F(`job ${name}: GITHUB_TOKEN: \${{ github.token }} must appear exactly once, in the env of the reuse step only`);
  // the result gate of the aggregator is unconditional and runs BEFORE the reuse step (a later or conditional gate could be skipped by a wrong reuse decision)
  if (isAgg) {
    const gi = steps.findIndex(st => CANON_RESULT.test(stepVal(st, "run") || ""));
    if (gi < 0 || gi > idx || stepVal(steps[gi], "if") !== undefined) F(`job ${name}: the result gate must be an unconditional step before the reuse step`);
  }
  const pi = block.findIndex(l => /^    permissions\s*:\s*$/.test(l)); const perm = pi < 0 ? [] : block.slice(pi + 1).filter((l, k, a) => a.slice(0, k).every(x => /^      \S/.test(x)) && /^      \S/.test(l)).map(l => l.trim());
  if (!perm.includes("actions: read") || !perm.includes("contents: read") || perm.length !== 2) F(`job ${name}: job permissions must be exactly contents: read and actions: read`);
  steps.slice(0, idx).forEach(st => {
    const b = st.join("\n");
    if (stepVal(st, "if") !== undefined) F(`job ${name}: a step before the reuse step has a condition`);
    const isCheckout = /uses\s*:\s*actions\/checkout@v4\s*$/m.test(b) && st.length === 1;
    if (!isCheckout && !(isAgg && CANON_RESULT.test(stepVal(st, "run") || ""))) F(`job ${name}: only a plain checkout (a single line, no with:) and the result gate may run before the reuse step`);
  });
  steps.slice(idx + 1).forEach(st => { if (stepVal(st, "if") !== REUSE_IF) F(`job ${name}: every step after the reuse step must carry exactly: if: ${REUSE_IF}`); });
}
// ---- environment and YAML-shape allowlist of the guarded jobs (PR 351 review 1, High: NODE_OPTIONS in a job env let PR code forge reuse=true) ----
const TOP_KEYS = ["name", "on", "permissions", "concurrency", "jobs"];                                              // no workflow-level env or defaults
const JOB_KEYS = ["if", "needs", "runs-on", "timeout-minutes", "strategy", "services", "permissions", "env", "steps"]; // no container, defaults, outputs, continue-on-error
const STEP_KEYS = ["name", "id", "run", "uses", "with", "if", "env"];                                                 // no shell, working-directory, continue-on-error, timeout-minutes
const JOB_ENV_ALLOWED = { "pg-shard": ["HASM_REQUIRE_PG_TESTS", "HASM_REQUIRE_PG_ROLE_TESTS", "HASM_TEST_PG_DISPOSABLE"], "postgres-integration": [] };
const CARRIER_ENV = ["EXPECTED_REGISTRY"];                                                                            // the registry carrier step of the aggregator
const UNUSUAL = /(?:^|\s)(?:&[A-Za-z0-9_-]+|\*[A-Za-z0-9_-]+)(?:\s|$)|^(?:- )?<<\s*:|:\s+!|^(?:- )?["'][^"']*["']\s*:/;   // anchors, aliases, merge keys, tags, quoted keys
/** Structural (non block-scalar) lines of a block with their indentation. */
function structLines(block) {
  const out = []; let skip = -1;
  for (const raw of block) {
    const l = raw.replace(/\s+$/, ""); if (!l.trim()) continue; const ind = l.search(/\S/);
    if (skip >= 0) { if (ind > skip) continue; skip = -1; }
    const t = l.trim(); if (t.startsWith("#")) continue;
    out.push({ ind, t });
    if (/^(?:- )?[A-Za-z0-9_.-]+\s*:\s*[|>][+-]?\d*$/.test(t)) skip = ind;
  }
  return out;
}
function envRules(block, name, F) {
  const lines = structLines(block); const stepsAt = lines.findIndex(x => x.ind === 4 && x.t === "steps:");
  const jobPart = stepsAt < 0 ? lines : lines.slice(0, stepsAt);
  let inJobEnv = false;
  for (const { ind, t } of jobPart) {
    if (UNUSUAL.test(t)) F(`job ${name}: an anchor, alias, merge key, tag or quoted key is not allowed (fail closed): ${t.slice(0, 60)}`);
    if (ind === 4) {
      inJobEnv = false; const m = /^([A-Za-z0-9_-]+)\s*:(.*)$/.exec(t);
      if (!m) { F(`job ${name}: unparseable job-level line: ${t.slice(0, 60)}`); continue; }
      if (!JOB_KEYS.includes(m[1])) F(`job ${name}: the job key ${m[1]} is not allowed`);
      if (m[1] === "env") { inJobEnv = true; if (m[2].trim()) F(`job ${name}: env must be a plain block (no flow style, alias or inline value)`); }
      else if (/^\s*(?:\{(?!\{)|\[|!)/.test(m[2]) && !["needs", "runs-on"].includes(m[1])) F(`job ${name}: a flow-style value is not allowed for ${m[1]}`);
    } else if (inJobEnv && ind === 6) {
      const m = /^([A-Za-z0-9_]+)\s*:\s*(\S.*)$/.exec(t);
      if (!m || !JOB_ENV_ALLOWED[name].includes(m[1])) F(`job ${name}: the job env key ${m ? m[1] : t.slice(0, 40)} is not on the allowlist (${JOB_ENV_ALLOWED[name].join(", ")})`);
    } else if (inJobEnv && ind > 6) F(`job ${name}: nested or multi-line job env values are not allowed`);
  }
  for (const st of stepsOf(block)) {
    const isReuse = st.join("\n").includes("record-reuse.js"); const sl = structLines(st); let envCol = -1;
    for (const { ind, t } of sl) {
      if (UNUSUAL.test(t)) F(`job ${name}: an anchor, alias, merge key, tag or quoted key is not allowed (fail closed): ${t.slice(0, 60)}`);
      if (envCol >= 0 && ind > envCol) {
        const m = /^([A-Za-z0-9_]+)\s*:/.exec(t); const allowed = isReuse ? ["GITHUB_TOKEN"] : (name === "postgres-integration" ? CARRIER_ENV : []);
        if (ind === envCol + 2 && (!m || !allowed.includes(m[1]))) F(`job ${name}: the step env key ${m ? m[1] : t.slice(0, 40)} is not on the allowlist`);
        continue;
      }
      envCol = -1;
      const m = /^(?:- )?([A-Za-z0-9_-]+)\s*:(.*)$/.exec(t);
      if (ind > 8 + (t.startsWith("- ") ? 0 : 0) && !m) continue;
      if (!m) { if (ind === 6 && t.startsWith("- ")) F(`job ${name}: a step must start with a key: ${t.slice(0, 40)}`); continue; }
      if (ind >= 6 && ind <= 8 && (ind === 8 || t.startsWith("- "))) {
        if (!STEP_KEYS.includes(m[1])) F(`job ${name}: the step key ${m[1]} is not allowed`);
        if (m[1] === "env") { if (m[2].trim()) F(`job ${name}: a step env must be a plain block (no flow style, alias or inline value)`); envCol = ind + (t.startsWith("- ") ? 2 : 0); }
        else if (/^\s*(?:\{(?!\{)|!)/.test(m[2])) F(`job ${name}: a flow-style value is not allowed for ${m[1]}`);
      }
    }
  }
}
/** Shape rules for EVERY job of backend.yml (PR 351 review 4: one malformed line in any job makes GitHub reject the whole file, so no Backend check runs exist while another workflow can produce the names): even indentation, job keys and step keys from the allowlists, and the unconditional restore, build and test steps of backend-build-test. */
function allJobsShape(text) {
  const out = []; const sj = splitJobs(text); if (!sj) return out;
  const jobLines = sj.jobs; const ids = jobLines.map((l, i) => (/^  [A-Za-z0-9_-]+:$/.test(l) ? i : -1)).filter(i => i >= 0);
  ids.forEach((at, k) => {
    const id = jobLines[at].trim().slice(0, -1); const block = jobLines.slice(at, k + 1 < ids.length ? ids[k + 1] : jobLines.length);
    let inSteps = false;
    for (const { ind, t } of structLines(block.slice(1))) {
      if (ind === 4) inSteps = /^steps\s*:\s*$/.test(t);
      if (ind % 2 !== 0) { out.push(`job ${id}: an odd indentation (${ind}) is not allowed: ${t.slice(0, 50)}`); continue; }
      if (ind === 4) { const m = /^([A-Za-z0-9_-]+)\s*:/.exec(t); if (!m || !JOB_KEYS.includes(m[1])) out.push(`job ${id}: the job line "${t.slice(0, 40)}" is not an allowed job key`); }
      if (inSteps && ind === 6 && t.startsWith("- ")) { const m = /^- ([A-Za-z0-9_-]+)\s*:/.exec(t); if (!m || !STEP_KEYS.includes(m[1])) out.push(`job ${id}: the step line "${t.slice(0, 40)}" does not start with an allowed step key`); }
      if (inSteps && ind === 8) { const m = /^([A-Za-z0-9_-]+)\s*:/.exec(t); if (!m || !STEP_KEYS.includes(m[1])) out.push(`job ${id}: the step line "${t.slice(0, 40)}" is not an allowed step key`); }
    }
    if (id === "backend-build-test") {
      for (const want of ["      - run: dotnet restore src/backend/Hasm.slnx", "      - run: dotnet build src/backend/Hasm.slnx --no-restore --configuration Release", "      - run: dotnet test src/backend/Hasm.slnx --no-build --configuration Release"]) {
        const i = block.indexOf(want);
        if (i < 0) out.push(`job backend-build-test: the step ${JSON.stringify(want.trim())} is missing or changed`);
        else if (block.slice(i + 1).find(l => l.trim() && !/^\s*#/.test(l)) && /^ {8}\S/.test(block.slice(i + 1).find(l => l.trim() && !/^\s*#/.test(l)))) out.push(`job backend-build-test: the step ${JSON.stringify(want.trim())} may not carry further keys (a condition, env or shell)`);
      }
    }
  });
  return out;
}
/** Plain job ids and plain job names in every workflow file: no expressions, quotes, flow style or odd keys that could make a job pass for a required check or hide a line. */
function workflowNameFindings(text, rel) {
  const out = []; const sj = splitJobs(text);
  if (!sj) { if (/^jobs\s*:/m.test(text)) out.push(`${rel}: the \`jobs:\` line must stand alone (no flow style)`); return out; }
  jobsSectionProblems(sj.jobs).forEach(m => out.push(`${rel}: ${m}`));
  for (const l of sj.jobs) { const m = /^    name\s*:\s*(.*)$/.exec(l); if (m && !/^[A-Za-z0-9][A-Za-z0-9 ._()\/-]*$/.test(m[1].trim())) out.push(`${rel}: an unusual job name ${JSON.stringify(m[1].slice(0, 40))} (only plain text is allowed)`); }
  return out;
}
/** Strict structure of the sharded suite whenever pg-shard.js is referenced by backend.yml. Findings only; every rule is additive (nothing here relaxes another guard rule). */
function shardStructure(root, text) {
  const t = norm(text); if (!/pg-shard\.js/.test(t) && !jobBlock(t.split("\n"), "pg-shard")) return [];
  const out = []; const F = m => out.push(`${BACKEND_WF}: ${m}`); const lines = t.split("\n");
  if (!fs.existsSync(path.join(root, "tools/verify/pg-shard.js"))) F("tools/verify/pg-shard.js does not exist");
  if (lines.some(l => /pg-shard\.js/.test(l) && /--registry/.test(l))) F("pg-shard.js must not be given --registry in CI");
  const forms = [...t.matchAll(SANCTIONED_SHARD_FILTER)];
  if (forms.length !== 1) { F(`exactly one sanctioned shard filter is required, found ${forms.length}`); return out; }
  const N = Number(forms[0][1]); const shard = jobBlock(lines, "pg-shard"), agg = jobBlock(lines, "postgres-integration");
  if (!shard) { F("job pg-shard is missing"); return out; }
  if (!shard.join("\n").match(SANCTIONED_SHARD_FILTER)) F("the sanctioned shard filter is allowed only inside job pg-shard");
  // matrix: literally 1..N, nothing else (no include/exclude, no embedded options)
  const mi = shard.findIndex(l => /^\s+matrix\s*:\s*$/.test(l));
  if (mi < 0) F("job pg-shard has no literal matrix");
  else {
    const ind = shard[mi].search(/\S/); const body = []; for (const l of shard.slice(mi + 1)) { if (l.trim() && l.search(/\S/) <= ind) break; if (l.trim()) body.push(l.trim()); }
    const m = body.length === 1 && body[0].match(/^shard\s*:\s*\[\s*(\d+(?:\s*,\s*\d+)*)\s*\]$/);
    const vals = m ? m[1].split(",").map(x => Number(x.trim())) : [];
    if (!m || vals.length !== N || vals.some((v, i) => v !== i + 1)) F(`the pg-shard matrix must be exactly "shard: [1, ..., ${N}]" (the N of --of)`);
  }
  if (shard.some(l => /^\s+(include|exclude)\s*:/.test(l))) F("the pg-shard matrix must not use include or exclude");
  const sj = shard.join("\n");
  const gates = (b, name, want) => gateSteps(b, name, want, N, F);
  gates(shard, "pg-shard", [["check-shard", canon("check-shard", N)], ...(sj.includes("record-reuse") ? [["record-reuse.js", CANON_REUSE]] : [])]);
  reuseRules(shard, "pg-shard", false, F);
  for (const l of lines) if (/^\S/.test(l) && !new RegExp(`^(?:${TOP_KEYS.join("|")}):`).test(l)) F(`the top-level line "${l.slice(0, 30)}" is not allowed in a workflow with the sharded suite (only ${TOP_KEYS.join(", ")}; no workflow-level env, defaults or explicit keys)`);
  out.push(...goldenFindings(root, lfLines(text).join("\n"), parseRegistry(text) ? parseRegistry(text).map : null));
  envRules(shard, "pg-shard", F);
  const jobIf = (b, want, name) => { const ifs = b.filter(l => /^    if\s*:/.test(l)); if (name === "postgres-integration" ? ifs.length !== 1 || ifs[0].replace(/^    if\s*:\s*/, "").trim() !== want : ifs.length > 1 || (ifs.length && ifs[0].replace(/^    if\s*:\s*/, "").trim() !== want)) F(`job ${name}: its job-level if must be exactly ${want}`); if (b.some(l => /^\s{6,}(?:-\s+)?if\s*:/.test(l) && l.replace(/^\s*(?:-\s+)?if\s*:\s*/, "").trim() !== REUSE_IF)) F(`job ${name}: step-level if conditions are not allowed (only the canonical reuse condition)`); };
  jobIf(shard, IF_SHARD, "pg-shard");
  if (!agg) { F("job postgres-integration is missing"); return out; }
  jobIf(agg, IF_AGG, "postgres-integration");
  const ni = agg.findIndex(l => /^    needs\s*:/.test(l)); let needs = [];
  if (ni >= 0) { const inline = agg[ni].replace(/^    needs\s*:/, "").trim(); if (inline) needs = inline.replace(/^\[|\]$/g, "").split(",").map(x => x.trim().replace(/^["']|["']$/g, "")); else for (const l of agg.slice(ni + 1)) { const m = l.match(/^      -\s*(\S+)\s*$/); if (!m) break; needs.push(m[1].replace(/^["']|["']$/g, "")); } }
  if (needs.length !== 1 || needs[0] !== "pg-shard") F("job postgres-integration must need exactly pg-shard");
  const aj = agg.join("\n");
  gates(agg, "postgres-integration", [["needs.pg-shard.result", CANON_RESULT], ["pg-shard.js verify", canon("verify", N)], ["pg-shard.js discover", canon("discover", N)], ...(aj.includes("record-reuse") ? [["record-reuse.js", CANON_REUSE]] : [])]);
  reuseRules(agg, "postgres-integration", true, F);
  if (agg) envRules(agg, "postgres-integration", F);
  if (/\|\|/.test(aj)) F("job postgres-integration must not use ||");
  if (/continue-on-error/.test(aj + sj)) F("continue-on-error is not allowed in the shard jobs");
  return out;
}
const isSharded = t => /pg-shard\.js/.test(norm(t)) || !!jobBlock(norm(t).split("\n"), "pg-shard");
/** Only the workflow files that define a required check name on the BASE may define it (a new workflow with an echo-only job of that name would satisfy verify-head). Job ids and job-level names are scanned. */
function requiredNameFindings(root, base, required) {
  const out = []; const wfDir = path.join(root, ".github/workflows");
  const defines = text => { const names = new Set(jobNames(text)); for (const m of norm(text).matchAll(/^    name\s*:\s*["']?([^"'\n#]+?)["']?\s*$/gm)) names.add(m[1].trim()); return [...names].filter(n => required.includes(n)); };
  const allowed = {};
  for (const b of git(root, ["ls-tree", "-r", "--name-only", base, ".github/workflows/"]).split("\n").filter(f => /\.ya?ml$/.test(f))) allowed[b] = new Set(defines(showBase(root, base, b) || ""));
  if (!fs.existsSync(wfDir)) return out;
  for (const f of fs.readdirSync(wfDir).filter(x => /\.ya?ml$/.test(x))) {
    const rel = `.github/workflows/${f}`;
    for (const n of defines(fs.readFileSync(path.join(wfDir, f), "utf8"))) if (!(allowed[rel] && allowed[rel].has(n))) out.push(`${rel}: defines a job named like the required check ${n}, which no workflow file of the base defined there`);
  }
  return out;
}

// ---- the mandatory merge gate (OWNER-2026-12-04-CI-GATE-HARDENING, docs/CI-GATE-HARDENING.md) ----
// .github/workflows/merge-gate.yml must keep its shape: a single always-on job that checks out ONLY the base branch, runs the canonical verify-head command with a hard timeout, holds read-only permissions and uses no
// condition, path or branch filter (a skipped required job counts as passing for GitHub), no secret, no pull_request_target and no step that could run pull-request code. Any deviation is a finding.
const GATE_WF = ".github/workflows/merge-gate.yml";
const GATE_RUN = /^node tools\/verify\/verify-head\.js --pr "\$PR_NUMBER" --expect-sha "\$HEAD_SHA" --wait ([1-9][0-9]{2,3}) --interval [0-9]{1,3} --grace [0-9]{1,4} --require-trusted-checkout$/;
function mergeGateFindings(root) {
  const f = path.join(root, GATE_WF); if (!fs.existsSync(f)) return [];
  const out = []; const F = m => out.push(`${GATE_WF}: ${m}`);
  const raw = fs.readFileSync(f, "utf8"); const bc = badChars(raw); if (bc) { F(`contains ${bc}: only printable ASCII, LF and CRLF are allowed`); return out; }
  const text = norm(raw); const lines = text.split("\n").filter(l => l.trim());
  const ids = jobNames(text); if (ids.length !== 1 || ids[0] !== "merge-gate") F(`the workflow must define exactly one job, merge-gate (found: ${ids.join(", ") || "none"})`);
  if (/pull_request_target|workflow_run|workflow_dispatch|\bschedule\s*:|\bpush\s*:/.test(text)) F("the only trigger is pull_request (no pull_request_target, workflow_run, push, schedule or dispatch)");
  if (!/^on:\s*\n  pull_request:\s*\n    branches: \[main\]\s*\n    types: \[opened, synchronize, reopened, ready_for_review, labeled, unlabeled, edited\]\s*$/m.test(text)) F("the trigger must be exactly: pull_request with branches [main] and types [opened, synchronize, reopened, ready_for_review, labeled, unlabeled, edited]");
  if (/^\s*(?:-\s+)?if\s*:/m.test(text) || /continue-on-error|\bpaths(?:-ignore)?\s*:|\bbranches-ignore\s*:|\bsecrets\./.test(text)) F("no condition, continue-on-error, path or branch filter and no secret is allowed (a skipped or filtered required job counts as passing)");
  if (/\bcontainer\s*:|\bservices\s*:|\bdefaults\s*:|\bshell\s*:|\bGITHUB_(?:ENV|PATH|OUTPUT)\b/.test(text)) F("no container, services, defaults, shell or GITHUB_ENV/PATH/OUTPUT write is allowed");
  const perm = /^permissions:\s*\n((?:  \S.*\n?)+)/m.exec(text);
  const permLines = perm ? perm[1].split("\n").filter(Boolean).map(x => x.trim()).sort().join("|") : "";
  if (permLines !== ["actions: read", "checks: read", "contents: read", "pull-requests: read"].sort().join("|")) F("the permissions must be exactly: contents, actions, checks, pull-requests, all read");
  if (!/^    runs-on: ubuntu-latest$/m.test(text)) F("the job must run on ubuntu-latest (a single self-hosted runner waiting for its own queue would deadlock)");
  const uses = lines.filter(l => /^\s*(?:-\s+)?uses\s*:/.test(l)).map(l => l.replace(/^\s*(?:-\s+)?uses\s*:\s*/, "").trim());
  if (uses.length !== 2 || uses[0] !== "actions/checkout@v4" || uses[1] !== "actions/setup-node@v4") F(`the job must use exactly actions/checkout@v4 then actions/setup-node@v4 (found: ${uses.join(", ")})`);
  if (!/uses: actions\/checkout@v4\n        with:\n          ref: \$\{\{ github\.event\.pull_request\.base\.ref \}\}\n          persist-credentials: false\n/.test(text)) F("the checkout must be exactly the base branch (ref: github.event.pull_request.base.ref) with persist-credentials: false");
  for (const m of text.matchAll(/\$\{\{([^}]*)\}\}/g)) { const e = m[1].trim(); if (!["github.event.pull_request.base.ref", "github.token", "github.event.pull_request.number", "github.event.pull_request.head.sha"].includes(e)) F(`an unexpected expression: ${e.slice(0, 60)} (only the base ref, token, pull-request number and head SHA are allowed)`); }
  const runs = lines.filter(l => /^\s*(?:-\s+)?run\s*:/.test(l)).map(l => l.replace(/^\s*(?:-\s+)?run\s*:\s*/, "").trim());
  const g = runs.length === 1 ? GATE_RUN.exec(runs[0]) : null;
  if (!g) F("the job must have exactly one run line: node tools/verify/verify-head.js --pr \"$PR_NUMBER\" --expect-sha \"$HEAD_SHA\" --wait <seconds> --interval <s> --grace <s> --require-trusted-checkout");
  const tm = /^    timeout-minutes:\s*(\d+)\s*$/m.exec(text);
  if (!tm || (g && Number(tm[1]) * 60 < Number(g[1]) + 300) || (tm && Number(tm[1]) > 60)) F("timeout-minutes must be present, at most 60 and longer than the --wait seconds plus 5 minutes (a hard backstop)");
  if (!/^          PR_NUMBER: \$\{\{ github\.event\.pull_request\.number \}\}$/m.test(text) || !/^          HEAD_SHA: \$\{\{ github\.event\.pull_request\.head\.sha \}\}$/m.test(text)) F("PR_NUMBER and HEAD_SHA must come from the pull_request event as env values");
  return out;
}
// ---- push runs on main are never cancelled or replaced (CLAUDE.md; owner instruction 2026-12-04, docs/CI-GATE-HARDENING.md section 11) ----
// GitHub keeps at most ONE running and ONE pending run per concurrency group: a newer run silently CANCELS the pending one even with cancel-in-progress false (evidence: the cancelled Backend push runs of main).
// So a workflow that runs on push must not share a group between pushes: the group is per pull-request ref for pull_request events and the unique run id for every other event, and cancel-in-progress may only
// be false or the pull_request-only expression.
const CONC_GROUP = /^[a-z0-9-]+-\$\{\{ github\.event_name == 'pull_request' && github\.ref \|\| github\.run_id \}\}$/;
const CONC_CANCEL = new Set(["false", "${{ github.event_name == 'pull_request' }}"]);
function concurrencyFindings(text, rel) {
  const t = norm(text);
  // the trigger reader fails closed: any `on` form it cannot read exactly counts as a push trigger
  if (!triggersOf(t).push) return [];
  const out = []; const lines = t.split("\n");
  // every `concurrency` key in any form (indented, quoted, job-level) other than the one plain column-0 block is refused in such a workflow
  const keys = lines.map((l, i) => (/^\s*["']?concurrency["']?[ \t]*:/.test(l) ? i : -1)).filter(i => i >= 0);
  for (const k of keys) if (!/^concurrency:\s*$/.test(lines[k])) out.push(`${rel}: a concurrency key that is not the plain top-level block (indented, quoted, inline or job-level) is not allowed in a workflow that runs on push (it could cancel or replace push runs)`);
  if (keys.length > 1) out.push(`${rel}: more than one concurrency key in a workflow that runs on push`);
  if (out.length) return out;
  const at = keys.length ? keys[0] : -1;
  if (at < 0) return out;   // no concurrency: every push run is independent
  const blk = []; for (const l of lines.slice(at + 1)) { if (l.trim() && !/^\s/.test(l)) break; if (l.trim()) blk.push(l.trim()); }
  const g = blk.find(l => l.startsWith("group:")), c = blk.find(l => l.startsWith("cancel-in-progress:"));
  if (!g || !CONC_GROUP.test(g.slice(6).trim())) out.push(`${rel}: the concurrency group of a workflow that runs on push must be <name>-\${{ github.event_name == 'pull_request' && github.ref || github.run_id }} (a shared group lets a newer push run cancel the pending one)`);
  if (!c || !CONC_CANCEL.has(c.slice(19).trim())) out.push(`${rel}: cancel-in-progress must be false or \${{ github.event_name == 'pull_request' }} in a workflow that runs on push`);
  if (blk.some(l => !/^(group|cancel-in-progress):/.test(l))) out.push(`${rel}: unexpected keys in concurrency`);
  return out;
}
const SKIPS = [/\[(?:Fact|Theory|PostgresFact|PostgresTheory)\s*\(\s*Skip\s*=/g, /\bSkip\s*=\s*"/g, /\b(?:it|test|describe)\.(?:skip|todo|fixme|skipIf|runIf)\s*\(/g, /\b(?:xit|xdescribe)\s*\(/g, /\.only\s*\(/g,
  /\[Ignore\b/g, /\[Explicit\b/g, /Assert\.Skip/g, /\[SkippableFact/g];
const PROTECTED = [".github/required-checks.json", ".github/secret-scan-allow.json", ".github/workflows/verification.yml", ".github/workflows/merge-gate.yml", ".github/CODEOWNERS"];

function jobNames(text) {
  const names = []; let inJobs = false;
  for (const line of text.split("\n")) {
    if (/^jobs\s*:/.test(line)) { inJobs = true; continue; }
    if (inJobs && /^\S/.test(line) && !/^\s*#/.test(line)) inJobs = false;
    const m = inJobs && line.match(/^  ([A-Za-z0-9_-]+)\s*:\s*$/);
    if (m) names.push(m[1]);
  }
  return names;
}
const norm = t => t.replace(/\r\n/g, "\n").split("\n").map(stripComment).join("\n");
const occurrences = (text, re) => (norm(text).match(new RegExp(re.source, re.flags.includes("g") ? re.flags : re.flags + "g")) || []).length;
const countMatches = (text, res) => res.reduce((n, re) => n + ((text.match(re) || []).length), 0);
/** The paths entries of every `paths:` filter of a workflow (flat list). */
function pathFilters(text) { return [...norm(text).matchAll(/paths\s*:\s*\[([^\]]*)\]/g)].flatMap(m => m[1].split(",").map(s => s.trim().replace(/^["']|["']$/g, "")).filter(Boolean)); }
const jobLevelNames = text => (norm(text).match(/^    name\s*:/gm) || []).length;

// ---- R-REG (owner decision DP-02, 2026-12-10; docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md option (ii)) ----
// A POSITIVE classification, not a restriction: it documents and tests what a routine registry bookkeeping edit of backend.yml looks like. It never produces a finding; every rule above and below stays byte for byte.
// An edit is "registry bookkeeping" only when the whole diff of backend.yml (base against the working tree, zero context lines; in CI the tree is the merge ref and the base is origin/main, so this equals base...HEAD, and on a stale
// local base the result can only become false) consists of registry entry lines, ADDED comment lines inside the EXPECTED block and the registry carrier step title, every changed line sits at its exact position (old lines inside
// the old block, new lines inside the new block), at least one class is added or one count raised, nothing is removed, lowered, reordered or re-worded, only printable ASCII is present, the carrier text is the base's and the carrier title equals the registry sum.
// A whole-file rewrite or line-ending change is one large diff and is therefore not bookkeeping. ci-guard checks NOTHING about discovery or execution: the added or raised count must be verified in the Backend workflow run on the same head (pg-shard discover: class set and upper bound; check-shard and verify: exact TRX count).
const REG_LINE = /^ {14,}(?:# .*|"[A-Za-z0-9_]+": \d+(?:, "[A-Za-z0-9_]+": \d+)*,?(?: # .*)?)$/;
const REG_CARRIER = /^( +(?:- )?name: Registry of the expected PostgreSQL test counts \()(\d+)( tests, checked per class by the gates above\))$/;
function registryRegion(text) {
  const lines = text.split("\n"); const s = lines.findIndex(l => /^\s*EXPECTED\s*=\s*\{\s*$/.test(l)); if (s < 0) return null;
  const e = lines.findIndex((l, i) => i > s && /^\s*\}\s*$/.test(l)); if (e < 0) return null;
  const c = lines.map((l, i) => (REG_CARRIER.test(l) ? i + 1 : -1)).filter(i => i > 0);
  return { first: s + 2, last: e, carrier: c.length === 1 ? c[0] : null, carrierCount: c.length === 1 ? Number(REG_CARRIER.exec(lines[c[0] - 1])[2]) : null };   // 1-based, entries are first..last
}
/** { bookkeeping, reasons, classesAdded, countsRaised, headerFrom, headerTo, summary } for backend.yml against <base>; bookkeeping is false for no change, any other kind of change or any inconsistency. */
function registryBookkeeping(root, base) {
  const res = { bookkeeping: false, reasons: [], classesAdded: [], countsRaised: [], headerFrom: null, headerTo: null, summary: "" };
  const no = r => { res.reasons.push(r); return res; };
  const oldText = showBase(root, base, BACKEND_WF); const p = path.join(root, BACKEND_WF);
  if (oldText === null || !fs.existsSync(p)) return no("backend.yml missing on the base or in the tree");
  const newText = fs.readFileSync(p, "utf8");
  if (oldText === newText) return no("backend.yml is unchanged");
  if (/\r/.test(oldText + newText)) return no("a carriage return is present (whole-file or line-ending rewrite)");
  if (badChars(oldText) || badChars(newText)) return no("a character other than printable ASCII is present");
  const bo = parseRegistry(oldText), bn = parseRegistry(newText), ro = registryRegion(oldText), rn = registryRegion(newText);
  if (!bo || !bn || !ro || !rn || bn.errors.length || bo.errors.length) return no("the registry block of the base or of the head could not be read");
  let diff; try { diff = git(root, ["diff", "--no-renames", "--no-color", "-U0", base, "--", BACKEND_WF]); } catch { return no("the diff could not be computed"); }
  let oldNo = 0, newNo = 0, changed = 0;
  for (const l of diff.split("\n")) {
    const h = /^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@/.exec(l);
    if (h) { oldNo = Number(h[1]); newNo = Number(h[2]); continue; }
    if (!/^[-+]/.test(l) || /^(?:\+\+\+|---) /.test(l)) { if (/^(?:new file|deleted file|old mode|new mode|similarity|rename|Binary)/.test(l)) return no(`unexpected diff header: ${l.slice(0, 40)}`); continue; }
    const body = l.slice(1); changed++;
    const r = l[0] === "-" ? ro : rn; const at = l[0] === "-" ? oldNo++ : newNo++;
    const inBlock = at >= r.first && at <= r.last;
    if (inBlock && l[0] === "-" && /^\s*#/.test(body)) return no("a registry comment line was removed or re-worded (only added comment lines are accepted)");
    if (inBlock ? !REG_LINE.test(body) : !(REG_CARRIER.test(body) && at === r.carrier)) return no(`a changed line is outside the registry block or not a registry line: ${JSON.stringify(body.slice(0, 60))}`);
  }
  if (!changed) return no("no changed lines");
  for (const [k, v] of Object.entries(bo.map)) { if (!(k in bn.map)) return no(`class ${k} was removed`); if (bn.map[k] < v) return no(`count of ${k} was lowered`); if (bn.map[k] > v) res.countsRaised.push(k); }
  res.classesAdded = Object.keys(bn.map).filter(k => !(k in bo.map));
  if (!res.classesAdded.length && !res.countsRaised.length) return no("no class was added and no count was raised");
  if (res.classesAdded.some(k => !(bn.map[k] > 0))) return no("an added class has a count below 1 (a class without tests is not bookkeeping)");
  const newOrder = Object.keys(bn.map).filter(k => k in bo.map); if (Object.keys(bo.map).some((k, i) => newOrder[i] !== k)) return no("existing registry entries were reordered");
  const carrierOf = t => REG_CARRIER.exec(t.split("\n").find(l => REG_CARRIER.test(l)) || ""); const po = carrierOf(oldText), pn = carrierOf(newText);
  if ((po && po[1] + po[3]) !== (pn && pn[1] + pn[3])) return no("the carrier step title text changed beyond the count");
  const sum = o => Object.values(o).reduce((a, b) => a + b, 0);
  res.headerFrom = ro.carrierCount; res.headerTo = rn.carrierCount;
  if (rn.carrier !== null && rn.carrierCount !== sum(bn.map)) return no(`the registry carrier title says ${rn.carrierCount}, the registry totals ${sum(bn.map)}`);
  res.bookkeeping = true;
  res.summary = `registry bookkeeping edit: ${res.classesAdded.length} classes added, ${res.countsRaised.length} counts raised, header ${res.headerFrom === null ? "n/a" : res.headerFrom}->${res.headerTo === null ? "n/a" : res.headerTo}, registry total ${sum(bo.map)}->${sum(bn.map)}, discovery and execution are NOT checked by ci-guard: verify the Backend workflow (pg-shard discover, check-shard, verify) on the same head`;
  return res;
}

function run(root, base, env = process.env) {
  const findings = [];
  const changed = [...new Set(git(root, ["diff", "--no-renames", "--name-only", `${base}...HEAD`]).split("\n").concat(git(root, ["diff", "--no-renames", "--name-only"]).split("\n")).filter(Boolean))];
  // 1. registry (fail closed)
  const wf = ".github/workflows/backend.yml";
  const beforeText = showBase(root, base, wf);
  const before = parseRegistry(beforeText);
  const nowText = fs.existsSync(path.join(root, wf)) ? fs.readFileSync(path.join(root, wf), "utf8") : null;
  const after = parseRegistry(nowText);
  if (before) {
    if (!after) findings.push(`${wf}: the expected-count registry disappeared or could not be parsed`);
    else {
      after.errors.forEach(e => findings.push(`${wf}: ${e}`));
      for (const [k, v] of Object.entries(before.map)) {
        if (!(k in after.map)) findings.push(`${wf}: test class ${k} (expected ${v}) was removed from the registry`);
        else if (after.map[k] < v) findings.push(`${wf}: expected count of ${k} was lowered from ${v} to ${after.map[k]}`);
      }
      const sum = o => Object.values(o).reduce((a, b) => a + b, 0);
      if (sum(after.map) < sum(before.map)) findings.push(`${wf}: total expected PostgreSQL tests decreased from ${sum(before.map)} to ${sum(after.map)}`);
    }
  }
  // 2. workflows
  const manifestText = fs.existsSync(path.join(root, ".github/required-checks.json")) ? fs.readFileSync(path.join(root, ".github/required-checks.json"), "utf8") : null;
  const required = manifestText ? JSON.parse(manifestText).checks.map(c => c.name) : [];
  const wfDir = path.join(root, ".github/workflows");
  const files = fs.existsSync(wfDir) ? fs.readdirSync(wfDir).filter(f => /\.ya?ml$/.test(f)) : [];
  const baseWorkflows = git(root, ["ls-tree", "-r", "--name-only", base, ".github/workflows/"]).split("\n").filter(f => /\.ya?ml$/.test(f));
  for (const b of baseWorkflows) if (!fs.existsSync(path.join(root, b))) findings.push(`${b}: workflow file deleted or renamed away`);
  for (const f of files) {
    const rel = `.github/workflows/${f}`; const text = fs.readFileSync(path.join(wfDir, f), "utf8");
    const old = showBase(root, base, rel) || "";
    for (const [re, label] of WEAKENERS) if (occurrences(stripSanctioned(text, rel), re) > occurrences(stripSanctioned(old, rel), re)) findings.push(`${rel}: added ${label}`);
    findings.push(...workflowNameFindings(text, rel));
    findings.push(...concurrencyFindings(text, rel));
    if (rel === BACKEND_WF) {
      findings.push(...shardStructure(root, text));
      // the strict structure is opt-in by its own text: once the BASE has the sharded suite the head must have it (otherwise removing pg-shard.js and the pg-shard job would skip every rule)
      if (old && isSharded(old) && !isSharded(text)) findings.push(`${rel}: the base has the sharded PostgreSQL suite and the head does not (the strict structure and the golden template would be skipped)`);
    }
    if (old) {
      jobNames(old).filter(j => !jobNames(text).includes(j) && required.includes(j)).forEach(j => findings.push(`${rel}: required job ${j} was removed`));
      const oldPaths = pathFilters(old), newPaths = pathFilters(text);
      oldPaths.filter(p => !newPaths.includes(p)).forEach(p => findings.push(`${rel}: paths filter entry ${p} was removed (the job may stop running)`));
      if (jobLevelNames(text) > jobLevelNames(old)) findings.push(`${rel}: a job-level name was added (it renames the check run)`);
    }
  }
  let baseRequired = []; try { baseRequired = JSON.parse(showBase(root, base, ".github/required-checks.json") || "{}").checks.map(c => c.name); } catch { /* base manifest unreadable: the head manifest still counts */ }
  findings.push(...requiredNameFindings(root, base, [...new Set([...required, ...baseRequired])]));
  // the merge gate: only its own workflow may define the job merge-gate, and that workflow keeps its canonical shape; the manifest never lists the gate (circular wait)
  for (const f of files) { const rel = `.github/workflows/${f}`; if (rel !== GATE_WF && (jobNames(fs.readFileSync(path.join(wfDir, f), "utf8")).includes("merge-gate") || /^    name\s*:\s*["']?merge-gate["']?\s*$/m.test(norm(fs.readFileSync(path.join(wfDir, f), "utf8"))))) findings.push(`${rel}: defines a job named merge-gate (job id or job-level name), which only ${GATE_WF} may define`); }
  if (required.includes("merge-gate")) findings.push(".github/required-checks.json: the manifest must not list merge-gate (the gate would wait for itself)");
  findings.push(...mergeGateFindings(root));
  // 3. skipped tests and shrinking test inventory
  for (const f of changed) {
    if (!/(\.cs|\.tsx?|\.js)$/.test(f) || !/(test|spec|Tests)/i.test(f)) continue;
    if (f.startsWith("tools/verify/")) continue;   // the guard self-tests hold the skip patterns as sample text; those files are protected by the approval flag instead
    const p = path.join(root, f); if (!fs.existsSync(p)) continue;
    const now = fs.readFileSync(p, "utf8"); const old = showBase(root, base, f) || "";
    if (countMatches(now, SKIPS) > countMatches(old, SKIPS)) findings.push(`${f}: adds skipped, ignored or focused tests`);
  }
  const inventories = [
    ["PostgreSQL/xUnit test attributes", String.raw`\[(PostgresFact|PostgresTheory|Fact|Theory)(\]|\()`, ["tests/*.cs"]],
    ["frontend test cases", String.raw`^\s*(it|test)(\.each)?\(`, ["src/frontend/*.test.ts", "src/frontend/*.test.tsx"]],
    ["browser smoke tests", String.raw`^\s*test\(`, ["src/frontend/e2e/*.spec.ts"]],
  ];
  const approved = env.CI_CHANGE_APPROVED === "1";
  for (const [label, pat, spec] of inventories) {
    const was = gitGrepCount(root, base, pat, spec), now = gitGrepCount(root, null, pat, spec);
    if (now < was && !approved) findings.push(`${label} decreased from ${was} to ${now} (a deliberate removal needs the owner approval flag)`);
  }
  // 4. protected files
  const protectedChanged = changed.filter(f => PROTECTED.includes(f) || f.startsWith("tools/verify/") || f.startsWith(".github/rulesets-proposed/") || /^\.github\/workflows\/[a-z-]+-selfhosted\.yml$/.test(f));
  const guardExistedOnBase = showBase(root, base, "tools/verify/ci-guard.js") !== null;   // the PR that introduces the guard cannot be judged by it
  if (guardExistedOnBase && protectedChanged.length && !approved)
    findings.push(`protected verification files changed without the owner approval flag (CI_CHANGE_APPROVED): ${protectedChanged.join(", ")}`);
  return findings;
}

module.exports = { registryBookkeeping, concurrencyFindings, mergeGateFindings, GATE_WF, pgJobsTemplate, GOLDEN_FILE, run, parseRegistry, jobNames, stripComment, pathFilters };

if (require.main === module) {
  const a = process.argv.slice(2); const get = k => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : null; };
  const base = get("--base"); const root = path.resolve(get("--root") || ".");
  if (!base) { console.error("usage: ci-guard.js --base <ref> [--root <dir>]"); process.exit(2); }
  const findings = run(root, base);
  try { if (!findings.length) { const rb = registryBookkeeping(root, base); if (rb.bookkeeping) console.log("CI guard: " + rb.summary); } } catch { /* informational only */ }
  if (findings.length) { console.error("CI GUARD FAILED:\n - " + findings.join("\n - ")); process.exit(1); }
  console.log("CI guard: no weakening of verification found against " + base);
}
