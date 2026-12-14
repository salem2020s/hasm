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

module.exports = { COMMANDS, endInvariants, runTagOf, listArg };
