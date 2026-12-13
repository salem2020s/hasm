"use strict";
// Stage 2 (LW-47): time-boxed soak with bounded concurrency. MEASUREMENT ONLY: no threshold, no verdict (OD-PERF).
//
// Model: N virtual users (VUs), each with its OWN session (client), run a loop of read scenarios chosen by the seeded PRNG, separated by a
// think time drawn from the seeded PRNG. VU k starts at rampUp * k / N. Every decision (scenario, think time) of (seed, vu, iteration) is derived from
// those three values alone, so the plan digest is reproducible on any machine.
//
// Coordinated-omission-safe timing: a VU's INTENDED start of iteration i is scheduled from the plan (previous intended start + think time), not from when
// the previous response arrived. If the server stalls, the next request starts late but its corrected latency is measured from the intended start, so
// the stall is not hidden. Both numbers are recorded: serviceMs (send to last byte) and correctedMs (intended start to last byte).
// LIMITS: a VU is still closed-loop (it never has two requests in flight), so a stall lowers the offered load instead of queueing it as an open-loop
// generator would; the intended schedule only restores the stalled VU's lost samples as a latency charge on the requests that follow it. With a
// non-zero think time the corrected figure is therefore an upper-bound view of what an open-loop client at the same rate would see, not a replica of it.
const crypto = require("crypto");
const { rng } = require("./prng");

const HARD_MAX_DURATION_MS = 4 * 3600 * 1000;       // 4 hours: refuses anything longer
const DEFAULT_DURATION_MS = 60 * 60 * 1000;          // 60 minutes (SRS 18 soak)
const MAX_VUS = 200;
const MAX_SAMPLES = 5_000_000;                       // memory bound; the run stops and says so
const THINK_DISTRIBUTIONS = ["fixed", "uniform", "exponential"];
const REFUSAL_STATUSES = new Set([401, 403, 429]);   // refused by the server's guards: counted apart from errors

function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

/** Validates and normalises soak options (no I/O). Durations are given in seconds on the command line, milliseconds inside. */
// Smallest accepted mean think time (ms). With think 0 the intended schedule never advances, so the corrected latency becomes "time since the virtual
// user started" (review M-3). Any mean think time below the service time still lets the schedule run ahead without bound: the report then carries a
// warning (soakreport.thinkTimeWarnings), it does not refuse the run.
const MIN_THINK_MS = 1;

function parseSoakArgs(a, scenarioIds) {
  const int = (name, v, d, lo, hi) => { if (v === undefined) return d; const n = Number(v); if (!Number.isInteger(n) || n < lo || n > hi) throw fail("bad_argument", `--${name} must be an integer from ${lo} to ${hi}`); return n; };
  const durationSeconds = int("duration-seconds", a["duration-seconds"], DEFAULT_DURATION_MS / 1000, 1, HARD_MAX_DURATION_MS / 1000);
  const vus = int("vus", a.vus, 4, 1, MAX_VUS);
  const rampUpSeconds = int("ramp-up-seconds", a["ramp-up-seconds"], Math.min(30, Math.floor(durationSeconds / 10)), 0, durationSeconds);
  const warmupSeconds = int("warmup-seconds", a["warmup-seconds"], Math.min(60, Math.floor(durationSeconds / 10)), 0, durationSeconds);
  const thinkMs = int("think-ms", a["think-ms"], 500, MIN_THINK_MS, 600000);   // review M-3: 0 would make the corrected figure meaningless
  const progressSeconds = int("progress-seconds", a["progress-seconds"], 60, 1, 3600);
  const thinkDistribution = a["think-dist"] === undefined ? "exponential" : a["think-dist"];
  if (!THINK_DISTRIBUTIONS.includes(thinkDistribution)) throw fail("bad_argument", `--think-dist must be one of ${THINK_DISTRIBUTIONS.join(", ")}`);
  let only = null;
  if (a.only !== undefined) {
    only = String(a.only).split(",").filter(Boolean);
    const unknown = only.filter((x) => !scenarioIds.includes(x));
    if (!only.length || unknown.length) throw fail("bad_argument", `--only names unknown scenario(s): ${unknown.join(", ") || "(none given)"}`);
  }
  return { durationMs: durationSeconds * 1000, vus, rampUpMs: rampUpSeconds * 1000, warmupMs: warmupSeconds * 1000, thinkMs, thinkDistribution, progressMs: progressSeconds * 1000, only };
}

/** The think time (ms, integer) of (seed, vu, k). Capped at 10x the mean so one draw cannot stall a VU for the rest of the run. */
function thinkTime(seed, vu, k, meanMs, dist) {
  if (meanMs === 0 || dist === "fixed") return meanMs;
  const u = rng(seed, `think:${vu}`, k).next();
  if (dist === "uniform") return Math.round(meanMs * (0.5 + u));
  return Math.min(Math.round(-meanMs * Math.log(1 - u)), 10 * meanMs);
}
/** The scenario id of (seed, vu, k): uniform over the (sorted) selected ids. */
function scenarioAt(seed, vu, k, ids) { return ids[Math.floor(rng(seed, `scn:${vu}`, k).next() * ids.length)]; }

const PLAN_PREVIEW = 64;   // draws per VU that enter the digest
/** Deterministic plan and its digest (sha256 over a canonical JSON of the options and the first PLAN_PREVIEW draws of every VU). */
function buildSoakPlan({ seed, scenarioIds, vus, durationMs, rampUpMs, warmupMs, thinkMs, thinkDistribution }) {
  const ids = [...scenarioIds].sort();
  const vusPlan = [];
  for (let v = 0; v < vus; v++) {
    const draws = [];
    for (let k = 1; k <= PLAN_PREVIEW; k++) draws.push([scenarioAt(seed, v, k, ids), thinkTime(seed, v, k, thinkMs, thinkDistribution)]);
    vusPlan.push({ vu: v, startOffsetMs: vus > 1 ? Math.floor((rampUpMs * v) / vus) : 0, draws });
  }
  const options = { seed, scenarioIds: ids, vus, durationMs, rampUpMs, warmupMs, thinkMs, thinkDistribution };
  const digest = crypto.createHash("sha256").update(JSON.stringify({ options, vusPlan })).digest("hex");
  return { options, vusPlan, digest };
}

const defaultClock = {
  now: () => Number(process.hrtime.bigint()) / 1e6,   // monotonic ms
  sleep: (ms, signal) => new Promise((resolve) => {
    if (ms <= 0 || (signal && signal.aborted)) return resolve();
    const t = setTimeout(done, ms); function done() { if (signal) signal.removeEventListener("abort", done); clearTimeout(t); resolve(); }
    if (signal) signal.addEventListener("abort", done, { once: true });
  }),
};

/**
 * Runs the soak. `clientFactory(vuIndex)` must return a signed-in client with request(method, url, {query}) -> {status, json, ms} (the stage 1 Client).
 * Returns { samples, stopReason, startedAtMs, endedAtMs, plan }. A sample is { s: scenarioId, v: vu, at: intendedStartMs (relative to start),
 * svc: serviceMs, cor: correctedMs, st: status (0 = network error or timeout) }. Aborting `signal` stops gracefully: in-flight requests finish, no new ones start.
 */
async function runSoak({ clientFactory, ctx, scenarios, route, opts, seed, signal, clock = defaultClock, onProgress = () => {}, maxSamples = MAX_SAMPLES }) {
  if (opts.durationMs > HARD_MAX_DURATION_MS) throw fail("bad_argument", "duration exceeds the hard maximum");
  const usable = scenarios.filter((s) => (!opts.only || opts.only.includes(s.id)) && !(s.needs && !(ctx[s.needs] && ctx[s.needs].length)));
  if (!usable.length) throw fail("no_scenarios", "no scenario is usable (none selected, or none has its target records)");
  const byId = new Map(usable.map((s) => [s.id, s]));
  const plan = buildSoakPlan({ seed, scenarioIds: usable.map((s) => s.id), ...opts });
  const ids = plan.options.scenarioIds;
  const samples = []; let stopReason = "duration_elapsed"; let stopped = false;
  const t0 = clock.now();
  const stop = (why) => { if (!stopped) { stopped = true; stopReason = why; } };
  if (signal) { if (signal.aborted) stop("signal"); else signal.addEventListener("abort", () => stop("signal"), { once: true }); }
  const internal = new AbortController();
  const sleepSignal = internal.signal;
  if (signal) signal.addEventListener("abort", () => internal.abort(), { once: true });

  async function vuLoop(v) {
    let client; try { client = await clientFactory(v); } catch { stop("session_failed"); internal.abort(); return; }
    const startOffset = plan.vusPlan[v].startOffsetMs;
    let intended = startOffset;                       // relative ms
    for (let k = 1; !stopped; k++) {
      const wait = intended - (clock.now() - t0);
      if (wait > 0) await clock.sleep(wait, sleepSignal);
      if (stopped || clock.now() - t0 >= opts.durationMs) break;
      if (samples.length >= maxSamples) { stop("sample_cap"); internal.abort(); break; }
      const s = byId.get(scenarioAt(seed, v, k, ids)); const q = s.pick(ctx, k);
      const sent = clock.now(); let status = 0;
      try { const r = await client.request("GET", route(q.name, q.params), { query: q.query }); status = r.status; } catch { status = 0; }
      const done = clock.now();
      samples.push({ s: s.id, v, at: Math.round((intended) * 1000) / 1000, svc: done - sent, cor: Math.max(done - t0 - intended, done - sent), st: status });
      intended += thinkTime(seed, v, k, opts.thinkMs, opts.thinkDistribution);
    }
  }

  const progress = setInterval(() => { try { onProgress({ elapsedMs: clock.now() - t0, samples: samples.length, snapshot: samples }); } catch { /* a reporter failure never stops the run */ } }, opts.progressMs);
  const endTimer = setTimeout(() => { stop("duration_elapsed"); internal.abort(); }, opts.durationMs);
  try { await Promise.all(Array.from({ length: opts.vus }, (_, v) => vuLoop(v))); }
  finally { clearInterval(progress); clearTimeout(endTimer); }
  return { samples, stopReason, elapsedMs: clock.now() - t0, plan, scenarios: usable.map((s) => ({ id: s.id, group: s.group, title: s.title })) };
}

/** Installs SIGINT/SIGTERM handlers that abort the controller (graceful stop); returns a function that removes them. */
function installStopSignals(controller, proc = process) {
  const h = () => controller.abort();
  proc.once("SIGINT", h); proc.once("SIGTERM", h);
  return () => { proc.removeListener("SIGINT", h); proc.removeListener("SIGTERM", h); };
}

module.exports = { MIN_THINK_MS, HARD_MAX_DURATION_MS, DEFAULT_DURATION_MS, MAX_VUS, THINK_DISTRIBUTIONS, REFUSAL_STATUSES, parseSoakArgs, thinkTime, scenarioAt, buildSoakPlan, runSoak, installStopSignals, defaultClock };
