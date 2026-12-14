"use strict";
// Stage 3 capacity helpers (LW-M12 M-C P5): step load knee (E1), endurance drift (E2), data-growth labelling (E3). Pure functions; REPORTED figures, never a verdict.
const { summarizeSamples } = require("../soakstats");
const { HARD_MAX_DURATION_MS, MAX_VUS } = require("../soak");

const DEFAULT_STEPS = [10, 25, 50, 75, 100, 150];
const DEFAULT_STEP_SECONDS = 600;
// PROPOSED targets (SRS 18 / D-038 as quoted in docs/PERF-LOAD-STAGE2.md); adopting any is the owner decision OD-PERF. Overridable with --target-<class> (ms).
const PROPOSED_TARGETS_MS = { search: 1000, screen: 2000, save: 3000, report: 5000 };

function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

/** "10,25,50" -> [10,25,50]: 1..8 integers, each 1..MAX_VUS, no duplicates. */
function parseSteps(text) {
  if (text === undefined) return [...DEFAULT_STEPS];
  const parts = String(text).split(",").filter((x) => x !== "");
  const steps = parts.map(Number);
  if (!parts.length || parts.length > 8 || steps.some((n) => !Number.isInteger(n) || n < 1 || n > MAX_VUS) || new Set(steps).size !== steps.length) throw fail("bad_argument", `--steps must be 1 to 8 distinct integers from 1 to ${MAX_VUS}, e.g. 10,25,50`);
  return steps;
}

/** Targets per class from the arguments (--target-search, ...). */
function parseTargets(a) {
  const out = { ...PROPOSED_TARGETS_MS };
  for (const c of Object.keys(out)) {
    const v = a[`target-${c}`]; if (v === undefined) continue;
    const n = Number(v); if (!Number.isInteger(n) || n < 1 || n > 600000) throw fail("bad_argument", `--target-${c} must be an integer number of milliseconds from 1 to 600000`);
    out[c] = n;
  }
  return out;
}

/** The total planned time of all steps must stay within what one soak may take (4 hours): the harness hard maximum. */
function checkStepBudget(steps, stepSeconds) {
  if (steps.length * stepSeconds * 1000 > HARD_MAX_DURATION_MS) throw fail("bad_argument", "steps x --step-seconds exceeds the 4 hour hard maximum");
}

/**
 * The knee: the FIRST step (in the order given) in which the corrected P95 of any class exceeds its target. REPORTED, not pass/fail.
 * steps: [{ vus, classes: [{ cls, corrected: { p95 }, ok }] }]. A class without a P95 in a step (no successful operation) cannot exceed a target and is listed as noData.
 */
function findKnee(steps, targets) {
  const rows = steps.map((s) => {
    const exceeded = []; const noData = [];
    for (const c of s.classes) {
      const p95 = c.corrected && c.corrected.p95;
      if (p95 === null || p95 === undefined) { noData.push(c.cls); continue; }
      if (p95 > targets[c.cls]) exceeded.push({ cls: c.cls, p95, target: targets[c.cls] });
    }
    return { vus: s.vus, exceeded, noData };
  });
  const first = rows.find((r) => r.exceeded.length);
  return { knee: first ? { vus: first.vus, exceeded: first.exceeded } : null, steps: rows, note: first ? "first step whose class P95 exceeded its PROPOSED target (reported, not a verdict)" : "no step exceeded a proposed target (reported, not a verdict)" };
}

/** Endurance drift: kept samples split into `windows` equal time windows by intended start; per class the corrected P95 of the first and last window and their ratio. */
function enduranceDrift(samples, { warmupMs, durationMs, windows = 4 }) {
  const span = Math.max(1, durationMs - warmupMs); const w = span / windows;
  const kept = samples.filter((x) => x.at >= warmupMs && x.at < durationMs);
  const classes = [...new Set(kept.map((x) => x.cls))].sort();
  return classes.map((cls) => {
    const perWindow = Array.from({ length: windows }, (_, i) => summarizeSamples(kept.filter((x) => x.cls === cls && x.at >= warmupMs + i * w && x.at < warmupMs + (i + 1) * w)));
    const p95 = perWindow.map((s) => s.corrected.p95);
    const first = p95[0], last = p95[windows - 1];
    return { cls, windows: perWindow.map((s, i) => ({ window: i + 1, requests: s.requests, ok: s.ok, errors: s.errors, correctedP95: p95[i] })), firstOverLastRatio: first && last ? Math.round((last / first) * 1000) / 1000 : null,
      note: "client-side latency drift only; memory, connection growth and bloat need the operator's server-side sampling (NOT VERIFIED here)" };
  });
}

/** A free label for the volume level (S0..S3 or any short token) so the report is labelled with it next to the MEASURED volumes. */
function parseLevel(a) {
  if (a.level === undefined) return null;
  if (!/^[A-Za-z0-9_-]{1,16}$/.test(String(a.level))) throw fail("bad_argument", "--level must be 1 to 16 letters, digits, - or _ (for example S2)");
  return String(a.level);
}

module.exports = { DEFAULT_STEPS, DEFAULT_STEP_SECONDS, PROPOSED_TARGETS_MS, parseSteps, parseTargets, checkStepBudget, findKnee, enduranceDrift, parseLevel };
