"use strict";
// Stage 2 statistics over soak samples. Nearest-rank percentiles (stage 1 `percentile`, never interpolated), warm-up exclusion by INTENDED start,
// status accounting, throughput buckets. No threshold, no verdict.
const { REFUSAL_STATUSES } = require("./soak");

const r3 = (x) => (x === null ? null : Math.round(x * 1000) / 1000);
// Sorted ONCE; nearest rank exactly as stage 1 `percentile`. No argument spread (Math.max(...values)) anywhere: a spread over a few hundred thousand
// samples exceeds the engine's argument limit and would throw after a soak of hours (review M-2); the maximum is the last sorted element.
function pct(values) {
  if (!values.length) return { p50: null, p90: null, p95: null, p99: null, max: null };
  const s = Float64Array.from(values).sort();
  const at = (p) => s[Math.min(Math.max(1, Math.ceil((p / 100) * s.length)), s.length) - 1];
  return { p50: r3(at(50)), p90: r3(at(90)), p95: r3(at(95)), p99: r3(at(99)), max: r3(s[s.length - 1]) };
}
const isOk = (st) => st >= 200 && st < 300;
const classify = (st) => (isOk(st) ? "ok" : REFUSAL_STATUSES.has(st) ? "refused" : "error");   // status 0 (network error or timeout) is an error

/** Percentiles and counts for one set of samples. Percentiles use SUCCESSFUL samples only (a failed request has no meaningful latency). */
function summarizeSamples(samples) {
  const byStatus = {}; let ok = 0, refused = 0, errors = 0;
  const svc = [], cor = [];
  for (const x of samples) {
    byStatus[x.st] = (byStatus[x.st] || 0) + 1;
    const c = classify(x.st);
    if (c === "ok") { ok++; svc.push(x.svc); cor.push(x.cor); } else if (c === "refused") refused++; else errors++;
  }
  return { requests: samples.length, ok, refused, errors, byStatus, service: pct(svc), corrected: pct(cor) };
}

/**
 * aggregate(samples, { warmupMs, bucketMs, durationMs }) -> { overall, perScenario[], throughput[], warmupExcluded }
 * Samples whose intended start is before warmupMs are excluded from every figure and counted in warmupExcluded.
 * throughput: completed requests per bucket (bucket = completion time = intended start + corrected latency), over [0, durationMs).
 */
function aggregate(samples, { warmupMs = 0, bucketMs = 60000, durationMs } = {}) {
  if (!(bucketMs > 0)) throw new Error("bucketMs must be positive");
  const kept = samples.filter((x) => x.at >= warmupMs);
  const ids = [...new Set(kept.map((x) => x.s))].sort();
  const perScenario = ids.map((id) => ({ id, ...summarizeSamples(kept.filter((x) => x.s === id)) }));
  const end = durationMs !== undefined ? durationMs : kept.reduce((m, x) => Math.max(m, x.at + x.cor), 0);
  const n = Math.max(1, Math.ceil(end / bucketMs));
  const throughput = Array.from({ length: n }, (_, i) => ({ fromSec: (i * bucketMs) / 1000, toSec: ((i + 1) * bucketMs) / 1000, completed: 0, ok: 0, notOk: 0 }));
  for (const x of kept) {
    const i = Math.min(n - 1, Math.floor((x.at + x.cor) / bucketMs));
    throughput[i].completed++; if (isOk(x.st)) throughput[i].ok++; else throughput[i].notOk++;
  }
  for (const b of throughput) b.requestsPerSecond = r3(b.completed / ((b.toSec - b.fromSec)));
  return { overall: summarizeSamples(kept), perScenario, throughput, warmupExcluded: samples.length - kept.length };
}

module.exports = { aggregate, summarizeSamples, classify, pct };
