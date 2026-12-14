"use strict";
// Run validity (plan section 5) as REPORTED flags. They qualify a run; they are never a performance verdict (verdict stays null, OD-PERF).
const GENERATOR_CPU_LIMIT = 0.70;   // proposed in the plan, a declared input here
const VOLUME_TOLERANCE = 0.02;      // 2%

/**
 * validityFlags({ generatorCpu, measured, planned, elapsedMs, plannedDurationMs, stopReason, invariants })
 *  generatorCpu: 0..1 or null (not measured: flagged as NOT VERIFIED)
 *  measured/planned: { items, parties, journalEntries, stockDocuments } (planned null when no planned level was declared)
 */
function validityFlags({ generatorCpu = null, cpuLimit = GENERATOR_CPU_LIMIT, measured = null, planned = null, elapsedMs, plannedDurationMs, stopReason = "duration_elapsed", invariants = [] }) {
  const flags = [];
  if (generatorCpu === null) flags.push({ id: "generator_cpu", status: "not_verified", note: "generator CPU was not sampled" });
  else flags.push({ id: "generator_cpu", status: generatorCpu > cpuLimit ? "exceeded" : "ok", value: generatorCpu, limit: cpuLimit });
  if (planned && measured) {
    for (const k of Object.keys(planned)) {
      const p = planned[k], m = measured[k];
      if (p === undefined || m === undefined) continue;
      const dev = p === 0 ? (m === 0 ? 0 : Infinity) : Math.abs(m - p) / p;
      flags.push({ id: `volume_${k}`, status: dev <= VOLUME_TOLERANCE ? "ok" : "outside_tolerance", planned: p, measured: m, deviation: Number.isFinite(dev) ? Math.round(dev * 10000) / 10000 : null, tolerance: VOLUME_TOLERANCE });
    }
  } else flags.push({ id: "volume", status: "not_verified", note: "no planned volume level was declared" });
  const incomplete = stopReason !== "duration_elapsed" || (elapsedMs !== undefined && plannedDurationMs !== undefined && elapsedMs < plannedDurationMs * 0.999);
  flags.push(incomplete ? { id: "duration", status: "incomplete", note: "NOT VERIFIED: stopped early", stopReason } : { id: "duration", status: "ok" });
  for (const inv of invariants) flags.push({ id: `invariant_${inv.id}`, status: inv.ok ? "ok" : "violated", violations: inv.ok ? undefined : inv.violations });
  const valid = flags.every((f) => f.status === "ok");
  return { valid, flags };
}

module.exports = { validityFlags, GENERATOR_CPU_LIMIT, VOLUME_TOLERANCE };
