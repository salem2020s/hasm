"use strict";
// Stage 3 command registry. Each command: { validate(a) (sync, no I/O, refuses bad options BEFORE any request), run(ctx) -> { report, sections } }.
// ctx = { a, seed, year, first (a signed-in client, load-test-only checked), clientFactory, signal, clock, now, commit, onLog }.
const { measureVolumes, flatten } = require("./volumes");
const { trialBalanceInvariant, checkNumbering } = require("./invariants");
const { validityFlags } = require("./validity");
const { baseReport } = require("./report");
const { intArg, yearRange } = require("./common");

const COMMANDS = {};

/** volumes: measure what is present through the API; with --planned-items/--planned-parties/--planned-journals/--planned-stock-docs also flags the deviation (2%). */
COMMANDS.volumes = {
  validate(a) { for (const k of ["planned-items", "planned-parties", "planned-journals", "planned-stock-docs"]) intArg(a, k, 0, 0, 100_000_000); },
  async run({ a, first, now, seed, commit }) {
    const startedAtUtc = now().toISOString();
    const volumes = await measureVolumes(first);
    const plannedAny = ["planned-items", "planned-parties", "planned-journals", "planned-stock-docs"].some((k) => a[k] !== undefined);
    const planned = plannedAny ? { items: intArg(a, "planned-items", 0, 0, 1e9), parties: intArg(a, "planned-parties", 0, 0, 1e9), journalEntries: intArg(a, "planned-journals", 0, 0, 1e9), stockDocuments: intArg(a, "planned-stock-docs", 0, 0, 1e9) } : null;
    const validity = validityFlags({ measured: flatten(volumes), planned, elapsedMs: 0, plannedDurationMs: 0 });
    return { report: baseReport({ command: "volumes", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), volumes, validity }), sections: [] };
  },
};

/** invariants: trial balance balanced and (optionally) numbering contiguity of the posted journal entries read back through the API. */
COMMANDS.invariants = {
  validate(a) { intArg(a, "year", 2026, 1990, 2100); },
  async run({ a, first, now, seed, commit, year }) {
    const startedAtUtc = now().toISOString();
    const tb = await trialBalanceInvariant(first, yearRange(year));
    const numbers = []; for (let offset = 0; ;) { const r = await first.call("journalList", undefined, { query: { offset, limit: 500 } }); const rows = r.json.entries; if (!rows.length) break; for (const e of rows) if (e.number) numbers.push(e.number); offset += rows.length; }
    const num = checkNumbering(numbers);
    const inv = [{ id: "trial_balance", ...tb }, { id: "numbering", ...num }];
    const validity = validityFlags({ invariants: inv, elapsedMs: 0, plannedDurationMs: 0 });
    return { report: baseReport({ command: "invariants", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), validity, extra: { invariants: inv } }), sections: [] };
  },
};

const crypto = require("crypto");
const { buildWriteContext, selectWrites, runWriteSet, verifyEffects, NOT_IMPLEMENTED, SCENARIOS } = require("./writes");
const { pct } = require("../soakstats");

const runTagOf = (seed, now) => crypto.createHash("sha256").update(`${seed}|${now().toISOString()}`).digest("hex").slice(0, 6);
const listArg = (a, k) => (a[k] === undefined ? null : String(a[k]).split(",").filter(Boolean));

async function endInvariants(client, year) {
  const tb = await trialBalanceInvariant(client, yearRange(year));
  const numbers = []; for (let offset = 0; ;) { const r = await client.call("journalList", undefined, { query: { offset, limit: 500 } }); const rows = r.json.entries; if (!rows.length) break; for (const e of rows) if (e.number) numbers.push(e.number); offset += rows.length; }
  return [{ id: "trial_balance", ...tb }, { id: "numbering", ...checkNumbering(numbers) }];
}

/** writes: W1, W2, W4 (W3/W5 reported implemented:false), each effect read back through the API, then the P1 invariants. */
COMMANDS.writes = {
  validate(a) {
    intArg(a, "sessions", 4, 1, 50); intArg(a, "iterations", 5, 1, 100000); intArg(a, "verify-sample", 20, 0, 1000); intArg(a, "year", 2026, 1990, 2100);
    const only = listArg(a, "only"); if (only && (!only.length || only.some((x) => !SCENARIOS[x]))) { const e = new Error(`--only must name implemented scenarios (${Object.keys(SCENARIOS).join(", ")})`); e.code = "bad_argument"; throw e; }
  },
  async run({ a, first, clientFactory, approverFactory, now, seed, year, commit, signal }) {
    const startedAtUtc = now().toISOString(); const t0 = Date.now();
    const volumes = await measureVolumes(first);
    const approver = approverFactory ? await approverFactory() : null;
    const ctx = await buildWriteContext({ first, approver, seed, year, runTag: runTagOf(seed, now) });
    const scenarios = selectWrites(listArg(a, "only"));
    const sessions = intArg(a, "sessions", 4, 1, 50), iterations = intArg(a, "iterations", 5, 1, 100000);
    const run = await runWriteSet({ clientFactory, ctx, scenarios, sessions, iterations, signal });
    const readBack = await verifyEffects(first, run.effects, intArg(a, "verify-sample", 20, 0, 1000));
    const invariants = [{ id: "read_back", ...readBack }, ...await endInvariants(first, year)];
    const elapsedMs = Date.now() - t0;
    const stopReason = signal && signal.aborted ? "signal" : "duration_elapsed";
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs, plannedDurationMs: elapsedMs, stopReason, invariants });
    const scenarioRows = run.stats.map((s) => ({ id: s.id, title: s.title, implemented: true, requests: s.requests, ok: s.ok, byStatus: s.byStatus, failedSteps: s.failedSteps, service: pct(s.svc) }));
    const notRun = [...NOT_IMPLEMENTED, ...run.skipped.map((s) => ({ id: s.id, title: SCENARIOS[s.id].title, implemented: true, reason: s.reason, ranThisTime: false }))];
    const report = baseReport({ command: "writes", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), volumes, validity,
      notVerified: notRun.map((n) => `NOT VERIFIED: scenario ${n.id} did not run (${n.reason})`),
      extra: { configuration: { sessions, iterations, scenarios: scenarioRows.map((s) => s.id) }, scenarios: scenarioRows, notRun, invariants, sampledEffects: readBack.sampled } });
    const sec = ["## Write scenarios (milliseconds, service time of the whole chain, 2xx chains only)", "", "| scenario | chains | ok | statuses | p50 | p95 | max |", "|---|---|---|---|---|---|---|",
      ...scenarioRows.map((s) => `| ${s.id} ${s.title} | ${s.requests} | ${s.ok} | ${Object.entries(s.byStatus).map(([k, v]) => `${k}=${v}`).join(" ")} | ${s.service.p50} | ${s.service.p95} | ${s.service.max} |`), "",
      "## Not run", "", ...notRun.map((n) => `- ${n.id}: implemented=${n.implemented}; ${n.reason}`), ""];
    return { report, sections: sec };
  },
};

const soak = require("../soak");
const { hostFacts } = require("../soakreport");
const M = require("./mixed");

const MIXED_IDS = [...M.SEARCH, ...M.SCREEN, ...M.REPORT].map((m) => m.id).concat(Object.keys(SCENARIOS).map((id) => `mixed_${id}`));

/** Soak options for the mixed workload: the soak parser with the mixed defaults (50 sessions, mean think 1000 ms, exponential), plus --ratio and --bucket-seconds. */
function mixedOptions(a) {
  const opts = soak.parseSoakArgs({ vus: "50", "think-ms": "1000", ...a }, MIXED_IDS);
  const ratio = M.parseRatio(a.ratio);
  const bucketMs = intArg(a, "bucket-seconds", 60, 1, 3600) * 1000;
  intArg(a, "verify-sample", 20, 0, 1000); intArg(a, "year", 2026, 1990, 2100);
  return { opts, ratio, bucketMs };
}

/** The shared body of mixed/step/endurance/growth: builds contexts, runs the mixed workload, then the end-of-run invariants. */
async function mixedOnce({ a, first, measured, clientFactory, approverFactory, now, seed, year, signal, clock, onLog, optsOverride = {}, ratioOverride = null, tagSalt = "" }) {
  const { opts: base, ratio: baseRatio, bucketMs } = mixedOptions(a);
  const opts = { ...base, ...optsOverride }; const ratio = ratioOverride || baseRatio;
  // review M-1 (MC) of LW-M12: a ratio without a write share (growth) must not run ANY write, not even the setup writes of the write context (units, groups, items): that would change the volume being measured
  const needsWrites = ratio.write > 0;
  const approver = needsWrites && approverFactory ? await approverFactory() : null;
  const writeCtx = needsWrites ? await buildWriteContext({ first, approver, seed, year, runTag: runTagOf(`${seed}${opts.vus}${opts.durationMs}${tagSalt}`, now) }) : null;
  const readCtx = await M.buildReadContext({ first, year, measured });
  const run = await M.runMixed({ clientFactory, readCtx, writeCtx, writeScenarios: needsWrites ? selectWrites(null) : [], readMembers: [...M.SEARCH, ...M.SCREEN, ...M.REPORT], opts, ratio, seed, signal, clock,
    onProgress: ({ elapsedMs, samples }) => onLog && onLog(`progress: ${Math.round(elapsedMs / 1000)}s, ${samples} operations`) });
  const sum = M.summarizeMixed(run.samples, { warmupMs: opts.warmupMs, bucketMs, durationMs: Math.min(run.elapsedMs, opts.durationMs) });
  return { opts, ratio, bucketMs, run, sum, writeCtx };
}

const f3 = (v) => (v === null || v === undefined ? "-" : String(v));
function classSection(perClass) {
  return ["## Per class (milliseconds; nearest-rank percentiles over 2xx operations after warm-up)", "", "| class | operations | ok | refused | errors | service p95 | corrected p50 | corrected p95 | corrected p99 | max |", "|---|---|---|---|---|---|---|---|---|---|",
    ...perClass.map((c) => `| ${c.cls} | ${c.requests} | ${c.ok} | ${c.refused} | ${c.errors} | ${f3(c.service.p95)} | ${f3(c.corrected.p50)} | ${f3(c.corrected.p95)} | ${f3(c.corrected.p99)} | ${f3(c.corrected.max)} |`), ""];
}

/** mixed: read/write/report ratio (default 70/25/5, PROPOSED), 50 sessions, ramp, warm-up, exponential think, per-class P95, end invariants. */
COMMANDS.mixed = {
  validate(a) { mixedOptions(a); },
  async run(ctx) {
    const startedAtUtc = ctx.now().toISOString();
    const volumes = await measureVolumes(ctx.first);
    const { opts, ratio, bucketMs, run, sum, writeCtx } = await mixedOnce(ctx);
    const readBack = await verifyEffects(ctx.first, run.effects, intArg(ctx.a, "verify-sample", 20, 0, 1000));
    const invariants = [{ id: "read_back", ...readBack }, ...await endInvariants(ctx.first, ctx.year)];
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs: run.elapsedMs, plannedDurationMs: opts.durationMs, stopReason: run.stopReason, invariants });
    const report = baseReport({ command: "mixed", commit: ctx.commit, seed: ctx.seed, startedAtUtc, finishedAtUtc: ctx.now().toISOString(), environment: hostFacts(), volumes, validity,
      notVerified: [...(opts.durationMs < 3600 * 1000 ? [`NOT VERIFIED: the 60-minute acceptance run (planned duration of this run: ${opts.durationMs / 1000} s)`] : []), ...(run.stopReason !== "duration_elapsed" ? [`NOT VERIFIED: stopped early (${run.stopReason})`] : []),
        ...NOT_IMPLEMENTED.map((n) => `NOT VERIFIED: scenario ${n.id} did not run (${n.reason})`)],
      extra: { planDigest: run.plan.digest, configuration: { vus: opts.vus, plannedDurationSeconds: opts.durationMs / 1000, rampUpSeconds: opts.rampUpMs / 1000, warmupSeconds: opts.warmupMs / 1000, thinkMs: opts.thinkMs, thinkDistribution: opts.thinkDistribution, ratio, readSplit: M.READ_SPLIT, bucketSeconds: bucketMs / 1000, ratioIsProposal: true },
        run: { stopReason: run.stopReason, elapsedSeconds: Math.round(run.elapsedMs) / 1000 }, classes: sum.perClass, scenarios: sum.aggregate.perScenario, overall: sum.aggregate.overall, throughput: sum.aggregate.throughput, members: run.members, invariants, writeRunTag: writeCtx?.runTag } });
    return { report, sections: classSection(sum.perClass) };
  },
};

const C = require("./contention");

function contentionOptions(a) {
  const o = { sessions: intArg(a, "sessions", 10, 2, 100), rounds: intArg(a, "rounds", 5, 1, 1000), maxSeconds: intArg(a, "max-seconds", 120, 10, 600), year: intArg(a, "year", 2026, 1990, 2100) };
  const only = listArg(a, "only");
  if (only && (!only.length || only.some((x) => !C.SCENARIOS[x.toUpperCase()]))) { const e = new Error(`--only must name implemented contention scenarios (${Object.keys(C.SCENARIOS).join(", ")}; C3 is not implemented)`); e.code = "bad_argument"; throw e; }
  return { ...o, only };
}

/** contention: C1 same-document race, C2 numbering burst, C4 hot account (C3 reported implemented:false); each ends with the P1 invariants. */
COMMANDS.contention = {
  validate(a) { contentionOptions(a); },
  async run({ a, first, clientFactory, now, seed, year, commit, signal }) {
    const startedAtUtc = now().toISOString(); const t0 = Date.now(); const o = contentionOptions(a);
    const volumes = await measureVolumes(first);
    const ctx = await buildWriteContext({ first, approver: null, seed, year, runTag: runTagOf(`${seed}c`, now) });
    const clients = []; for (let i = 0; i < o.sessions; i++) clients.push(await clientFactory());
    const run = await C.runContention({ clients, ctx, only: o.only, rounds: o.rounds, maxSeconds: o.maxSeconds });
    const invariants = [...run.results.filter((r) => r.ok !== null).map((r) => ({ id: `contention_${r.id}`, ok: r.ok, violations: r.violations })), ...await endInvariants(first, year)];
    const elapsedMs = Date.now() - t0; const stopReason = (signal && signal.aborted) ? "signal" : run.deadlineReached ? "deadline_reached" : "duration_elapsed";
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs, plannedDurationMs: elapsedMs, stopReason, invariants });
    const report = baseReport({ command: "contention", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), volumes, validity,
      notVerified: [...C.NOT_IMPLEMENTED.map((n) => `NOT VERIFIED: scenario ${n.id} did not run (${n.reason})`), ...(run.deadlineReached ? ["NOT VERIFIED: the deadline stopped the run before every round finished"] : []), "NOT VERIFIED: lock-wait figures are client-side timings, not server lock statistics"],
      extra: { configuration: { sessions: o.sessions, rounds: o.rounds, maxSeconds: o.maxSeconds, only: o.only }, scenarios: run.results, notRun: C.NOT_IMPLEMENTED, invariants } });
    const sec = ["## Contention results", "", ...run.results.map((r) => `- ${r.id} ${r.title || ""}: ${r.skipped ? "skipped (" + r.skipped + ")" : r.ok ? "invariants held" : "INVARIANT VIOLATED " + JSON.stringify(r.violations)}${r.postTimingMs ? "; post timing ms " + JSON.stringify(r.postTimingMs) : ""}`), ""];
    return { report, sections: sec };
  },
};

const K = require("./capacity");

const limitedOverride = (opts, durationMs) => ({ durationMs, warmupMs: Math.min(opts.warmupMs, Math.floor(durationMs / 4)), rampUpMs: Math.min(opts.rampUpMs, Math.floor(durationMs / 4)) });

function stepOptions(a) {
  const steps = K.parseSteps(a.steps); const stepSeconds = intArg(a, "step-seconds", K.DEFAULT_STEP_SECONDS, 1, 14400);
  K.checkStepBudget(steps, stepSeconds); const targets = K.parseTargets(a); mixedOptions({ ...a, "duration-seconds": String(stepSeconds) });
  return { steps, stepSeconds, targets };
}

/** step: E1 step load. One mixed run per step (sessions 10, 25, 50, 75, 100, 150 by default), reports the knee (first step whose class P95 exceeds its PROPOSED target). */
COMMANDS.step = {
  validate(a) { stepOptions(a); },
  async run(ctx) {
    const { a, first, now, seed, commit, signal } = ctx; const startedAtUtc = now().toISOString(); const t0 = Date.now();
    const o = stepOptions(a); const volumes = await measureVolumes(first); const rows = []; const effects = []; let stopReason = "duration_elapsed";
    for (const vus of o.steps) {
      if (signal && signal.aborted) { stopReason = "signal"; break; }
      const base = mixedOptions({ ...a, "duration-seconds": String(o.stepSeconds) }).opts;
      const r = await mixedOnce({ ...ctx, optsOverride: { vus, ...limitedOverride(base, o.stepSeconds * 1000) }, tagSalt: `step${vus}` });
      effects.push(...r.run.effects);
      rows.push({ vus, stopReason: r.run.stopReason, elapsedSeconds: Math.round(r.run.elapsedMs) / 1000, overall: r.sum.aggregate.overall, classes: r.sum.perClass });
      if (r.run.stopReason !== "duration_elapsed") { stopReason = r.run.stopReason; break; }
    }
    const readBack = await verifyEffects(first, effects, intArg(a, "verify-sample", 20, 0, 1000));
    const invariants = [{ id: "read_back", ...readBack }, ...await endInvariants(first, ctx.year)];
    const knee = K.findKnee(rows, o.targets);
    const planned = o.steps.length * o.stepSeconds * 1000;
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs: Date.now() - t0, plannedDurationMs: planned, stopReason, invariants });
    const report = baseReport({ command: "step", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), environment: hostFacts(), volumes, validity,
      notVerified: [...(stopReason !== "duration_elapsed" ? [`NOT VERIFIED: stopped early (${stopReason})`] : []), ...(o.stepSeconds < 600 ? [`NOT VERIFIED: the 10-minute step duration of the plan (this run used ${o.stepSeconds} s per step)`] : []), "NOT VERIFIED: targets are proposals (OD-PERF); the knee is a reported observation, not a pass or fail"],
      extra: { configuration: { steps: o.steps, stepSeconds: o.stepSeconds, targetsMs: o.targets, targetsAreProposals: true }, steps: rows, knee, invariants } });
    const sec = ["## Step load (corrected P95 in milliseconds per class)", "", "| sessions | search | screen | save | report | exceeded |", "|---|---|---|---|---|---|",
      ...rows.map((r) => `| ${r.vus} | ${["search", "screen", "save", "report"].map((c) => f3((r.classes.find((x) => x.cls === c) || { corrected: {} }).corrected.p95)).join(" | ")} | ${knee.steps.find((s) => s.vus === r.vus).exceeded.map((e) => e.cls).join(", ") || "-"} |`), "",
      `Knee: ${knee.knee ? `${knee.knee.vus} sessions (${knee.knee.exceeded.map((e) => `${e.cls} ${e.p95} ms > ${e.target} ms`).join("; ")})` : "none observed"}. ${knee.note}.`, ""];
    return { report, sections: sec };
  },
};

function enduranceOptions(a) { const { opts } = mixedOptions({ "duration-seconds": "3600", ...a }); const windows = intArg(a, "windows", 4, 2, 24); return { windows, opts }; }

/** endurance: E2 mode. One long mixed run (default 1 hour, hard maximum 4 hours) with the corrected P95 per class in equal time windows to show drift. */
COMMANDS.endurance = {
  validate(a) { enduranceOptions(a); },
  async run(ctx) {
    const a = { "duration-seconds": "3600", ...ctx.a }; const startedAtUtc = ctx.now().toISOString(); const { windows } = enduranceOptions(a);
    const volumes = await measureVolumes(ctx.first);
    const { opts, ratio, bucketMs, run, sum, writeCtx } = await mixedOnce({ ...ctx, a });
    const readBack = await verifyEffects(ctx.first, run.effects, intArg(a, "verify-sample", 20, 0, 1000));
    const invariants = [{ id: "read_back", ...readBack }, ...await endInvariants(ctx.first, ctx.year)];
    const drift = K.enduranceDrift(run.samples, { warmupMs: opts.warmupMs, durationMs: Math.min(run.elapsedMs, opts.durationMs), windows });
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs: run.elapsedMs, plannedDurationMs: opts.durationMs, stopReason: run.stopReason, invariants });
    const report = baseReport({ command: "endurance", commit: ctx.commit, seed: ctx.seed, startedAtUtc, finishedAtUtc: ctx.now().toISOString(), environment: hostFacts(), volumes, validity,
      notVerified: [...(opts.durationMs < 4 * 3600 * 1000 ? [`NOT VERIFIED: the 4-hour endurance run (planned duration of this run: ${opts.durationMs / 1000} s)`] : []), ...(run.stopReason !== "duration_elapsed" ? [`NOT VERIFIED: stopped early (${run.stopReason})`] : []), "NOT VERIFIED: server-side memory, connection and bloat growth (needs operator sampling)"],
      extra: { planDigest: run.plan.digest, configuration: { vus: opts.vus, plannedDurationSeconds: opts.durationMs / 1000, warmupSeconds: opts.warmupMs / 1000, ratio, windows, hardMaximumSeconds: soak.HARD_MAX_DURATION_MS / 1000 }, classes: sum.perClass, drift, overall: sum.aggregate.overall, invariants, writeRunTag: writeCtx?.runTag } });
    const sec = [...classSection(sum.perClass), "## Drift (corrected P95 per window, milliseconds)", "", ...drift.map((d) => `- ${d.cls}: ${d.windows.map((w) => f3(w.correctedP95)).join(" / ")} (last over first ${f3(d.lastOverFirstRatio)})`), ""];
    return { report, sections: sec };
  },
};

/** growth: E3 helper. Repeats the read scenarios of screens and reports (R2/R3) at the CURRENT volume and labels the report with the MEASURED volumes and the optional --level. */
COMMANDS.growth = {
  validate(a) { K.parseLevel(a); mixedOptions({ ratio: "80/0/20", ...a }); },
  async run(ctx) {
    const level = K.parseLevel(ctx.a); const startedAtUtc = ctx.now().toISOString(); const volumes = await measureVolumes(ctx.first);
    const a = { vus: "10", ...ctx.a }; delete a.ratio;
    const base = mixedOptions(a).opts;
    const { opts, run, sum } = await mixedOnce({ ...ctx, a, ratioOverride: { read: 80, write: 0, report: 20 }, optsOverride: { classes: ["screen", "report"], vus: base.vus }, tagSalt: "growth" });
    const invariants = await endInvariants(ctx.first, ctx.year);
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs: run.elapsedMs, plannedDurationMs: opts.durationMs, stopReason: run.stopReason, invariants });
    const report = baseReport({ command: "growth", commit: ctx.commit, seed: ctx.seed, startedAtUtc, finishedAtUtc: ctx.now().toISOString(), environment: hostFacts(), volumes, validity,
      notVerified: [...(run.stopReason !== "duration_elapsed" ? [`NOT VERIFIED: stopped early (${run.stopReason})`] : []), "NOT VERIFIED: the volume level label is the operator's; the MEASURED volumes in this report are the facts"],
      extra: { label: { level, measuredVolumes: flatten(volumes) }, configuration: { vus: opts.vus, plannedDurationSeconds: opts.durationMs / 1000, classes: ["screen", "report"] }, classes: sum.perClass.filter((c) => c.cls === "screen" || c.cls === "report"), invariants } });
    return { report, sections: classSection(sum.perClass.filter((c) => c.cls === "screen" || c.cls === "report")) };
  },
};

const B = require("./bulkseed");

function bulkOptions(a) {
  const counts = { items: intArg(a, "items", 0, 0, 5_000_000), parties: intArg(a, "parties", 0, 0, 5_000_000), journals: intArg(a, "journals", 0, 0, 5_000_000), stockDocs: intArg(a, "stock-docs", 0, 0, 5_000_000) };
  if (!Object.values(counts).some((n) => n > 0)) { const e = new Error("give at least one target total: --items, --parties, --journals or --stock-docs"); e.code = "bad_argument"; throw e; }
  return { counts, concurrency: intArg(a, "concurrency", 8, 1, 32), overlap: intArg(a, "overlap", 16, 0, 1000), maxErrors: intArg(a, "max-errors", 50, 0, 100000), dryRun: a["dry-run"] === true || a["dry-run"] === "true", year: intArg(a, "year", 2026, 1990, 2100) };
}

/** bulkseed: resumable seeding through the real API to TARGET TOTALS (--items N --parties N --journals N --stock-docs N); --dry-run measures and plans only. */
COMMANDS.bulkseed = {
  validate(a) { bulkOptions(a); },
  async run({ a, first, approverFactory, now, seed, year, commit, signal, onLog }) {
    const startedAtUtc = now().toISOString(); const o = bulkOptions(a); const t0 = Date.now();
    const approver = approverFactory ? await approverFactory() : null;
    const r = await B.bulkSeed({ maker: first, approver, counts: o.counts, seed, year, concurrency: o.concurrency, overlap: o.overlap, maxErrors: o.maxErrors, dryRun: o.dryRun, signal, onProgress: (m) => onLog && onLog(`progress: ${m}`) });
    const volumes = await measureVolumes(first);
    const invariants = o.dryRun ? [] : await endInvariants(first, year);
    const validity = validityFlags({ measured: flatten(volumes), elapsedMs: Date.now() - t0, plannedDurationMs: Date.now() - t0, stopReason: r.stopReason === "completed" || r.stopReason === "completed_with_failures" || r.stopReason === "dry_run" ? "duration_elapsed" : r.stopReason, invariants });
    const report = baseReport({ command: "bulkseed", commit, seed, startedAtUtc, finishedAtUtc: now().toISOString(), volumes, validity,
      notVerified: [...r.notImplemented.map((n) => `NOT VERIFIED: ${n.id} were not seeded (${n.reason})`), ...(r.failures.length ? [`NOT VERIFIED: ${r.failures.length} record(s) failed; re-run to resume`] : []), ...(r.stopReason !== "completed" && r.stopReason !== "dry_run" && r.stopReason !== "completed_with_failures" ? [`NOT VERIFIED: stopped early (${r.stopReason})`] : []), "NOT VERIFIED: throughput of this seeding says nothing about production performance"],
      extra: { configuration: { targets: o.counts, concurrency: o.concurrency, overlap: o.overlap, maxErrors: o.maxErrors, dryRun: o.dryRun }, seeding: { stopReason: r.stopReason, before: r.before, planned: r.planned, after: r.after, stats: r.stats, failures: r.failures.slice(0, 100), failureCount: r.failures.length }, notRun: r.notImplemented, invariants } });
    const sec = ["## Bulk seeding (through the API)", "", `- stop reason: ${r.stopReason}`, `- before: ${JSON.stringify(r.before)}`, `- to create: ${JSON.stringify(r.planned)}`, `- after: ${JSON.stringify(r.after)}`, `- stats: ${JSON.stringify(r.stats)}`, `- failures: ${r.failures.length}`, "",
      "Resume: re-run the same command; the records present are measured first and only the missing ones are created. For repeatable large volumes take a database snapshot at each level (operator procedure in docs/PERF-LOAD-STAGE3.md).", ""];
    return { report, sections: sec };
  },
};

const MARKERS = { O1: "backup started or finished", O2: "service restart", O3: "audit verification run" };

/** marker: records a timestamp for an operator action (O1 backup, O2 restart, O3 audit verification). The harness performs NO such action; the timestamp lets the operator line it up with a run. */
COMMANDS.marker = {
  validate(a) {
    if (!MARKERS[String(a.kind)]) { const e = new Error(`--kind must be one of ${Object.keys(MARKERS).join(", ")}`); e.code = "bad_argument"; throw e; }
    if (a.note !== undefined && !/^[\x20-\x7e]{0,120}$/.test(String(a.note))) { const e = new Error("--note must be 0 to 120 printable ASCII characters (no secrets)"); e.code = "bad_argument"; throw e; }
  },
  async run({ a, now, seed, commit }) {
    const at = now().toISOString();
    const report = baseReport({ command: "marker", commit, seed, startedAtUtc: at, finishedAtUtc: at, notVerified: ["NOT VERIFIED: the operator action itself; this tool only recorded the time and performed nothing"],
      extra: { marker: { kind: String(a.kind), meaning: MARKERS[String(a.kind)], atUtc: at, note: a.note === undefined ? null : String(a.note) }, notRun: [{ id: "O4", reason: "attachments need phase 3.12 activation" }] } });
    return { report, sections: ["## Marker", "", `- ${a.kind} (${MARKERS[String(a.kind)]}) at ${at}`, ""] };
  },
};

module.exports = { COMMANDS, endInvariants, runTagOf, listArg, mixedOnce, mixedOptions, classSection, MIXED_IDS, contentionOptions };
