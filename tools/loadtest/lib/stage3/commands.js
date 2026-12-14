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

module.exports = { COMMANDS };
