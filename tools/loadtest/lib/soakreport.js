"use strict";
// Stage 2 results report: JSON plus a markdown summary. Pure and deterministic: the same inputs give byte-identical output (the clock, host facts and
// commit are INPUTS supplied by the caller). The report never contains credentials, tokens or response bodies, and never a verdict.
const os = require("os");

const NO_THRESHOLD = "No threshold applied (OD-PERF)";

function hostFacts() { return { platform: os.platform(), arch: os.arch(), cpus: os.cpus().length, cpuModel: (os.cpus()[0] || {}).model || null, totalMemGb: Math.round(os.totalmem() / 2 ** 30), node: process.version }; }

/** The list of things this report does NOT establish. Always starts with the fixed lines. */
function notVerified({ plannedDurationMs, elapsedMs, stopReason, skipped = [], extra = [] }) {
  const lines = [];
  if (stopReason !== "duration_elapsed") lines.push(`NOT VERIFIED: the run stopped early (${stopReason}); it covers ${Math.round(elapsedMs / 1000)} s of the planned ${Math.round(plannedDurationMs / 1000)} s`);
  if (plannedDurationMs < 3600 * 1000) lines.push(`NOT VERIFIED: the 60-minute soak (planned duration of this run: ${Math.round(plannedDurationMs / 1000)} s)`);
  for (const s of skipped) lines.push(`NOT VERIFIED: scenario ${s.id} did not run (${s.reason})`);
  lines.push("NOT VERIFIED: any write path (this harness only reads)");
  lines.push("NOT VERIFIED: any SRS 18 target (no target is evaluated by this tool)");
  for (const e of extra) lines.push(`NOT VERIFIED: ${e}`);
  return lines;
}

/**
 * Review M-3: the plan is an open-loop schedule of 1 / think-time per virtual user. When the mean think time is below the median service time the
 * schedule runs ahead of what the server completes, so corrected latency grows with run time (coordinated-omission correction unbounded) and its
 * percentiles describe the backlog, not the server. Returned as explicit warning lines; no verdict.
 */
function thinkTimeWarnings(thinkMs, overall) {
  const p50 = overall && overall.service ? overall.service.p50 : null;
  if (p50 === null || p50 === undefined || !(thinkMs < p50)) return [];
  return [`WARNING: the mean think time (${thinkMs} ms) is below the median service time (${p50} ms): the planned schedule runs ahead of the server, the coordinated-omission correction is unbounded and the corrected percentiles are not meaningful; use a mean think time above the service time`];
}

/**
 * buildReport({ tool, commit, seed, run, aggregate, environment, dataProfile, startedAtUtc, finishedAtUtc, skipped, extraNotVerified })
 *  run: result of runSoak ({ plan, stopReason, elapsedMs, scenarios }); aggregate: result of soakstats.aggregate.
 */
function buildReport({ commit, seed, run, aggregate, environment, dataProfile = null, startedAtUtc, finishedAtUtc, skipped = [], extraNotVerified = [], bucketMs, warmupMs }) {
  const o = run.plan.options;
  return {
    schema: "hasm-loadtest-soak/1",
    note: `Measurement only. ${NO_THRESHOLD}. Timings are indicative and specific to the machine, data and moment they were taken on.`,
    thresholdApplied: false,
    verdict: null,
    tool: { name: "hasm-loadtest", stage: 2, command: "soak", commit },
    environment,
    dataProfile,
    seed,
    planDigest: run.plan.digest,
    startedAtUtc, finishedAtUtc,
    configuration: { vus: o.vus, plannedDurationSeconds: o.durationMs / 1000, rampUpSeconds: o.rampUpMs / 1000, warmupSeconds: warmupMs / 1000, thinkMs: o.thinkMs, thinkDistribution: o.thinkDistribution, bucketSeconds: bucketMs / 1000, scenarios: o.scenarioIds },
    run: { stopReason: run.stopReason, elapsedSeconds: Math.round(run.elapsedMs) / 1000 },
    warnings: thinkTimeWarnings(o.thinkMs, aggregate.overall),
    timing: { method: "coordinated-omission-safe: corrected = completion minus the INTENDED start from the plan; service = send to last byte; percentiles are nearest-rank over successful (2xx) requests after warm-up; see docs/PERF-LOAD-STAGE2.md for the limits" },
    warmupExcludedRequests: aggregate.warmupExcluded,
    overall: aggregate.overall,
    scenarios: aggregate.perScenario.map((p) => ({ ...p, ...(run.scenarios.find((s) => s.id === p.id) || {}) })),
    throughput: aggregate.throughput,
    notVerified: notVerified({ plannedDurationMs: o.durationMs, elapsedMs: run.elapsedMs, stopReason: run.stopReason, skipped, extra: extraNotVerified }),
  };
}

const f = (v) => (v === null || v === undefined ? "-" : String(v));
function toMarkdown(r) {
  const L = [];
  L.push("# HASM load report (stage 2, soak)", "", `**${NO_THRESHOLD}.** This report records measurements only; it gives no verdict.`, "");
  L.push("## Environment", "");
  const e = r.environment || {};
  L.push(`- Host: ${f(e.platform)} ${f(e.arch)}, ${f(e.cpus)} CPUs (${f(e.cpuModel)}), ${f(e.totalMemGb)} GB RAM`, `- Node: ${f(e.node)}`, `- Commit: ${r.tool.commit}`, `- Seed: ${r.seed}`, `- Plan digest: ${r.planDigest}`);
  if (r.dataProfile) L.push(`- Data profile (measured through the API): ${JSON.stringify(r.dataProfile)}`);
  L.push(`- Started: ${r.startedAtUtc}; finished: ${r.finishedAtUtc}`, "");
  const c = r.configuration;
  L.push("## Configuration", "", `- Virtual users: ${c.vus}; planned duration: ${c.plannedDurationSeconds} s; ramp-up: ${c.rampUpSeconds} s; warm-up excluded: ${c.warmupSeconds} s`, `- Think time: ${c.thinkDistribution}, mean ${c.thinkMs} ms`, `- Stop reason: ${r.run.stopReason}; elapsed ${r.run.elapsedSeconds} s`, `- Requests excluded as warm-up: ${r.warmupExcludedRequests}`, "");
  if (r.warnings && r.warnings.length) L.push("## Warnings", "", ...r.warnings.map((x) => `- ${x}`), "");
  L.push("## Overall", "", tableHead(), ...[row("all", r.overall)], "");
  L.push("## Per scenario (milliseconds; percentiles over 2xx responses)", "", tableHead(), ...r.scenarios.map((s) => row(s.id, s)), "");
  L.push("## Status codes", "", ...r.scenarios.map((s) => `- ${s.id}: ${Object.entries(s.byStatus).sort(([a], [b]) => Number(a) - Number(b)).map(([k, v]) => `${k === "0" ? "network/timeout" : k}=${v}`).join(", ") || "none"}`), "");
  L.push("## Throughput", "", "| from s | to s | completed | ok | not ok | req/s |", "|---|---|---|---|---|---|", ...r.throughput.map((b) => `| ${b.fromSec} | ${b.toSec} | ${b.completed} | ${b.ok} | ${b.notOk} | ${b.requestsPerSecond} |`), "");
  L.push("## Method", "", r.timing.method, "");
  L.push("## Not verified", "", ...r.notVerified.map((x) => `- ${x}`), `- ${NO_THRESHOLD}`, "");
  return L.join("\n");
}
function tableHead() { return "| scenario | requests | ok | refused | errors | service p50 | p90 | p95 | p99 | max | corrected p50 | p90 | p95 | p99 | max |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"; }
function row(id, s) { const a = s.service, b = s.corrected; return `| ${id} | ${s.requests} | ${s.ok} | ${s.refused} | ${s.errors} | ${f(a.p50)} | ${f(a.p90)} | ${f(a.p95)} | ${f(a.p99)} | ${f(a.max)} | ${f(b.p50)} | ${f(b.p90)} | ${f(b.p95)} | ${f(b.p99)} | ${f(b.max)} |`; }

module.exports = { buildReport, toMarkdown, hostFacts, notVerified, thinkTimeWarnings, NO_THRESHOLD };
