#!/usr/bin/env node
// Pre-exit audit evaluator (docs/SESSION-CONTINUITY.md). PURE and OFFLINE: reads a data directory written by
// scripts/ops/pre-exit-audit.sh (or a test fixture) and prints the verdict. It never calls the network.
// Usage: node scripts/ops/pre-exit-audit.js --data <dir> [--agents N] [--cap N] [--constraint CLASS --evidence TEXT]
//        [--lock-phase ACTIVE_ASSIGN|STOP_NEW|DRAIN] [--record <exit-dir> --class A|B|C|D --reason TEXT] [--json]
// Verdict: EXIT_ALLOWED (exit 0) only when no eligible work remains OR a recorded genuine constraint applies;
//          EXIT_BLOCKED (exit 10) with the list of actionable items; evidence missing or unreadable: EXIT_BLOCKED (exit 11, fail closed).
// --owner-pending id1,id2   ids (roadmap phase ids or other item ids) the lead has RECORDED as blocked on an owner decision/authorization;
//          also read from <data>/owner-pending.json {"ids":[...]}. They are listed as OWNER_PENDING and never count as eligible work,
//          but they NEVER permit an exit while ANY other eligible work exists: only when nothing else remains AND the constraint
//          class "owner" is recorded (with evidence) is the exit allowed.
// --cap N  the AUTHORIZED maximum of subagents is FOUR (five Cloud agents including the lead); pass a lower N only when the owner has recorded a temporary lower operating limit.
// Genuine constraints (self-attested by the lead; the script checks form only): quota | safety | owner | platform | schedule
//   (schedule is accepted only with --lock-phase DRAIN, i.e. the stored lock deadline has really passed).
"use strict";
const fs = require("fs");
const path = require("path");

const CONSTRAINTS = ["quota", "safety", "owner", "platform", "schedule"];
const CLASSES = { A: "voluntary termination by the lead", B: "platform limit (usage quota, context, wall-clock)", C: "scheduler or rotation (drain, handover)", D: "lead waiting on CI without a wake mechanism" };

function args(argv) {
  const o = { agents: 0, cap: 4, ownerPending: [], json: false };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i], v = () => argv[++i];
    if (a === "--data") o.data = v(); else if (a === "--agents") o.agents = Number(v()); else if (a === "--cap") o.cap = Number(v()); else if (a === "--owner-pending") o.ownerPending = v().split(",").map((x) => x.trim()).filter(Boolean);
    else if (a === "--constraint") o.constraint = v(); else if (a === "--evidence") o.evidence = v(); else if (a === "--lock-phase") o.lockPhase = v();
    else if (a === "--record") o.record = v(); else if (a === "--class") o.cls = v(); else if (a === "--reason") o.reason = v(); else if (a === "--json") o.json = true;
    else { process.stderr.write(`unknown option ${a}\n`); process.exit(2); }
  }
  if (!o.data) { process.stderr.write("--data <dir> required\n"); process.exit(2); }
  if (!Number.isInteger(o.agents) || o.agents < 0 || !Number.isInteger(o.cap) || o.cap < 1) { process.stderr.write("--agents/--cap must be integers\n"); process.exit(2); }
  return o;
}

function readJson(dir, name, required) {
  const p = path.join(dir, name);
  if (!fs.existsSync(p)) return required ? { missing: name } : null;
  try { return JSON.parse(fs.readFileSync(p, "utf8")); } catch { return { missing: `${name} (unparsable)` }; }
}

// Classify one check-run list: pending (incomplete or none yet), failed, green.
function classify(runs) {
  const list = (runs && runs.check_runs) || [];
  if (list.length === 0) return { state: "pending", why: "no check run exists yet", failed: [] };
  const pending = list.filter((r) => r.status !== "completed");
  const failed = list.filter((r) => r.status === "completed" && !["success", "skipped", "neutral"].includes(r.conclusion));
  if (failed.length) return { state: "failed", failed: failed.map((r) => r.name) };
  if (pending.length) return { state: "pending", why: `${pending.length} of ${list.length} check runs incomplete`, failed: [] };
  return { state: "green", failed: [] };
}

function audit(o) {
  const d = o.data, items = [], missing = [];
  const need = (x, label) => { if (x && x.missing) { missing.push(x.missing); return null; } if (!x) { missing.push(label); return null; } return x; };
  const pulls = need(readJson(d, "pulls.json", true), "pulls.json");
  const mainRuns = need(readJson(d, "main-runs.json", true), "main-runs.json");
  const branches = need(readJson(d, "branches.json", true), "branches.json");
  const ready = need(readJson(d, "ready.json", true), "ready.json");
  for (const pr of pulls || []) {
    const sha = pr.head.sha, ck = classify(readJson(d, `checks-${sha}.json`, false));
    const verify = readJson(d, `verify-${pr.number}.json`, false), rev = readJson(d, `review-${pr.number}.json`, false);
    const hasReview = !!(rev && rev.records && rev.records.length > 0);
    const tag = `PR #${pr.number} ${pr.head.ref} head=${sha.slice(0, 8)}${pr.draft ? " (draft)" : ""}`;
    if (ck.state === "failed") items.push({ kind: "PR_CI_FAILED", text: `${tag}: failed checks: ${ck.failed.join(", ")} -> read the failed-step log and fix` });
    else if (ck.state === "pending") items.push({ kind: "PR_CI_PENDING", text: `${tag}: ${ck.why} -> arm scripts/ops/wait-ci.sh ${pr.number} ${sha} under Monitor and continue other work (never end the session)` });
    else if (!hasReview) items.push({ kind: "PR_NEEDS_REVIEW", text: `${tag}: checks green but no review record mentions this head -> start the independent full-diff review` });
    else if (verify && verify.exit === 0) items.push({ kind: "PR_MERGE_READY", text: `${tag}: verify-head green and review record present -> run the merge gates and merge (or mark ready)` });
    else items.push({ kind: "PR_GATES_OPEN", text: `${tag}: checks green and review present but verify-head ${verify ? "exit " + verify.exit : "not run"} -> run verify-head from main, merge main in if behind` });
  }
  for (const r of mainRuns ? (mainRuns.workflow_runs || []) : []) {
    if (r.conclusion === "failure") items.push({ kind: "MAIN_CI_FAILED", text: `main push run ${r.name} (${(r.head_sha || "").slice(0, 8)}) failed -> fix main first, suspend merges` });
  }
  for (const b of branches || []) {
    if (b.ahead > 0 && !b.hasPr) {
      const kind = b.name.startsWith("local/") ? "LOCAL_DELIVERED" : "BRANCH_NO_PR";
      items.push({ kind, text: `${b.name}: ${b.ahead} commit(s) ahead of main, no PR -> ${kind === "LOCAL_DELIVERED" ? "review and integrate the delivered Local work (untrusted until reviewed)" : "integrate into the next batch PR or record why not"}` });
    }
  }
  const unwired = readJson(d, "unwired.json", false);
  if (unwired && Array.isArray(unwired.rows)) for (const r of unwired.rows) items.push({ kind: "UNWIRED", text: `unwired inventory: ${r}` });
  const op = readJson(d, "owner-pending.json", false);
  const pendingIds = new Set([...(o.ownerPending || []), ...((op && Array.isArray(op.ids)) ? op.ids : [])]);
  for (const id of pendingIds) items.push({ kind: "OWNER_PENDING", text: `${id}: recorded as blocked on an owner decision/authorization (does not block exit only if NO other eligible work remains)` });
  if (ready && Array.isArray(ready.items)) {
    for (const it of ready.items.filter((x) => !pendingIds.has(x.id))) items.push({ kind: "READY_PHASE", text: `roadmap ready: ${it.id} ${it.title}${(it.owner_open_mentions || []).length ? ` (owner mentions: ${it.owner_open_mentions.map((m) => m.id).join(", ")}: check they block the slice, otherwise assign)` : ""}` });
  }
  if (o.agents > 0) items.push({ kind: "AGENTS_RUNNING", text: `${o.agents} subagent(s) still running: ending the lead turn abandons their reports; wait for them or stop them with TaskStop` });
  const eligible = items.filter((i) => i.kind !== "AGENTS_RUNNING" && i.kind !== "OWNER_PENDING").length;
  if (eligible > 0 && o.agents < o.cap) items.push({ kind: "IDLE_SLOTS", text: `${o.cap - o.agents} free subagent slot(s) of the operating cap ${o.cap} (authorized maximum: 4 subagents + the lead) while ${eligible} eligible item(s) exist -> assign now` });
  return { items, missing, eligible };
}

function decide(o, res) {
  const evidenceOk = typeof o.evidence === "string" && o.evidence.trim().length >= 20;
  let constraint = null, constraintError = null;
  if (o.constraint) {
    if (!CONSTRAINTS.includes(o.constraint)) constraintError = `unknown constraint class ${o.constraint}`;
    else if (!evidenceOk) constraintError = "--evidence (at least 20 characters naming the concrete fact) is required with --constraint";
    else if (o.constraint === "schedule" && o.lockPhase !== "DRAIN") constraintError = "schedule constraint needs --lock-phase DRAIN taken from session-lock.sh deadlines";
    else constraint = { class: o.constraint, evidence: o.evidence.trim() };
  }
  if (res.missing.length) return { verdict: "EXIT_BLOCKED", code: 11, reason: `evidence unavailable (fail closed): ${res.missing.join(", ")}`, constraint, constraintError };
  const ownerOnly = res.eligible === 0 && res.items.some((i) => i.kind === "OWNER_PENDING");
  if (constraint && constraint.class === "owner" && res.eligible > 0) { constraintError = `constraint "owner" never permits an exit while ${res.eligible} unrelated eligible item(s) exist`; constraint = null; }
  if (constraint && constraint.class === "owner" && res.items.some((i) => i.kind === "AGENTS_RUNNING")) { constraintError = 'constraint "owner" never permits an exit while subagents are still running'; constraint = null; }
  if (ownerOnly && !constraint) return { verdict: "EXIT_BLOCKED", code: 10, reason: "only owner-pending items remain: record --constraint owner with --evidence naming the pending authorization(s) to exit", constraint, constraintError };
  if (res.items.length === 0) return { verdict: "EXIT_ALLOWED", code: 0, reason: "no eligible work remains", constraint, constraintError };
  if (constraint) return { verdict: "EXIT_ALLOWED", code: 0, reason: `recorded genuine constraint: ${constraint.class}`, constraint, constraintError };
  return { verdict: "EXIT_BLOCKED", code: 10, reason: `${res.items.length} actionable item(s)`, constraint, constraintError };
}

function render(o, res, dec) {
  const lines = [`${dec.verdict}: ${dec.reason}`];
  if (dec.constraintError) lines.push(`CONSTRAINT-REJECTED: ${dec.constraintError}`);
  const shown = {};
  for (const i of res.items) {
    shown[i.kind] = (shown[i.kind] || 0) + 1;
    if (shown[i.kind] <= 12) lines.push(`- [${i.kind}] ${i.text}`); else if (shown[i.kind] === 13) lines.push(`- [${i.kind}] ... and ${res.items.filter((x) => x.kind === i.kind).length - 12} more (use --json for the full list)`);
  }
  if (dec.verdict === "EXIT_BLOCKED") lines.push("Do not end the session: act on the items above; waiting for CI is done with Monitor + scripts/ops/wait-ci.sh, not by ending the turn.");
  return lines.join("\n");
}

function record(o, res, dec, now) {
  if (!o.cls || !CLASSES[o.cls]) { process.stderr.write("--record needs --class A|B|C|D\n"); process.exit(2); }
  if (!o.reason || o.reason.trim().length < 10) { process.stderr.write("--record needs --reason (at least 10 characters)\n"); process.exit(2); }
  fs.mkdirSync(o.record, { recursive: true });
  const day = now.toISOString().slice(0, 10), file = path.join(o.record, `${day}.md`);
  const stamp = now.toISOString().replace(/\.\d+Z$/, "Z");
  const body = [`## Exit record ${stamp}`, "", `- Reason class: ${o.cls} (${CLASSES[o.cls]})`, `- Stated reason: ${o.reason.trim()}`, `- Audit verdict at exit: ${dec.verdict} (${dec.reason})`,
    dec.constraint ? `- Constraint: ${dec.constraint.class}: ${dec.constraint.evidence}` : "- Constraint: none recorded",
    dec.verdict === "EXIT_BLOCKED" ? "- NOTE: the exit happened while the audit said EXIT_BLOCKED (forced by the platform or the owner); the items below were NOT done." : "",
    "- Pending work and next executable assignments (from the audit):", ...(res.items.length ? res.items.map((i) => `  - [${i.kind}] ${i.text}`) : ["  - none"]), ""].filter((l) => l !== undefined).join("\n");
  const head = fs.existsSync(file) ? "" : `# Session exits ${day}\n\n`;
  fs.appendFileSync(file, `${head}${body}\n`);
  return file;
}

if (require.main === module) {
  const o = args(process.argv.slice(2));
  const res = audit(o), dec = decide(o, res);
  const text = render(o, res, dec);
  if (o.record) record(o, res, dec, new Date());
  if (o.json) process.stdout.write(JSON.stringify({ verdict: dec.verdict, reason: dec.reason, items: res.items, missing: res.missing }) + "\n"); else process.stdout.write(text + "\n");
  process.exit(dec.code);
}
module.exports = { audit, decide, classify, render, CONSTRAINTS };
