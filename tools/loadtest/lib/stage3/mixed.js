"use strict";
// Stage 3 mixed workload (LW-M12 M-C P3). MEASUREMENT ONLY: classes, ratios and think time are PROPOSALS (OD-PERF); no verdict.
// Built on the stage 2 soak engine's exports (option parsing, deterministic think time, clock, stop signals) and its statistics. The soak loop itself only issues GETs,
// so this module runs its own virtual-user loop with the SAME coordinated-omission-safe timing: the intended start of iteration k is scheduled from the plan (previous
// intended start + think time), the corrected latency is measured from it. A virtual user is closed-loop (see lib/soak.js for the limits of that model).
const crypto = require("crypto");
const { rng } = require("../prng");
const soak = require("../soak");
const { summarizeSamples, aggregate } = require("../soakstats");
const { SCENARIOS: PERF } = require("../perf");
const { path: route } = require("../endpoints");

const CLASSES = ["search", "screen", "save", "report"];
const DEFAULT_RATIO = { read: 70, write: 25, report: 5 };   // PROPOSED
const READ_SPLIT = { search: 40, screen: 60 };              // PROPOSED, share of the read part
const MAX_MIXED_SAMPLES = 5_000_000;
const PLAN_PREVIEW = 64;

function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

/** "70/25/5" -> { read, write, report }; three integers 0..100 that sum to 100. */
function parseRatio(text) {
  if (text === undefined) return { ...DEFAULT_RATIO };
  const m = /^(\d{1,3})\/(\d{1,3})\/(\d{1,3})$/.exec(String(text));
  if (!m) throw fail("bad_argument", "--ratio must look like 70/25/5 (read/write/report)");
  const [read, write, report] = [Number(m[1]), Number(m[2]), Number(m[3])];
  if (read + write + report !== 100) throw fail("bad_argument", "--ratio must sum to 100");
  return { read, write, report };
}

const SEARCH = [
  { id: "mixed_item_search", cls: "search", title: "Item search (picker, 20 rows)", needs: "itemCodes", pick: (c, k) => ({ name: "items", query: { search: c.itemCodes[k % c.itemCodes.length], limit: 20, offset: 0 } }) },
  { id: "mixed_party_search", cls: "search", title: "Party search (picker, 20 rows)", needs: "partyCodes", pick: (c, k) => ({ name: "parties", query: { search: c.partyCodes[k % c.partyCodes.length], limit: 20, offset: 0 } }) },
];
const perf = (ids, cls) => PERF.filter((s) => ids.includes(s.id)).map((s) => ({ id: `mixed_${s.id}`, cls, title: s.title, needs: s.needs, pick: s.pick }));
const SCREEN = perf(["list_journal_paged", "list_stock_docs_paged", "list_items_paged", "list_parties_paged", "lookup_journal_by_id", "lookup_stock_doc_by_id", "lookup_item_by_id", "lookup_party_by_id"], "screen");
const REPORT = perf(["ledger_trial_balance", "ledger_general_ledger_100"], "report");

/** Read context like the soak's (ids and sizes from the API), plus the codes the search scenarios type. */
async function buildReadContext({ first, year, measured }) {
  const { collectIds } = require("../perf");
  const accounts = (await first.call("accounts")).json.accounts.filter((x) => x.postable && x.isActive && ["base", "any"].includes(x.currencyPolicy));
  const items = (await first.call("items", undefined, { query: { limit: 200 } })).json.items || [];
  const parties = (await first.call("parties", undefined, { query: { limit: 200 } })).json.parties || [];
  return { year, accountIds: accounts.map((x) => x.id), sizes: measured, itemCodes: items.map((x) => x.code).filter(Boolean), partyCodes: parties.map((x) => x.code).filter(Boolean),
    journalIds: await collectIds(first, "journalList", "entries", 200), stockDocIds: await collectIds(first, "stockDocList", "documents", 200), itemIds: items.map((x) => x.id), partyIds: parties.map((x) => x.id) };
}

/** Deterministic operation at (seed, vu, k): the class by the ratio, then a member of that class. */
function opAt(seed, vu, k, ratio, members) {
  const u = rng(seed, `mix:${vu}`, k).next() * 100;
  let cls;
  if (u < ratio.write) cls = "save"; else if (u < ratio.write + ratio.report) cls = "report";
  else cls = rng(seed, `mixr:${vu}`, k).next() * 100 < READ_SPLIT.search ? "search" : "screen";
  let list = members[cls];
  if (!list.length) { cls = "screen"; list = members.screen; }   // a class without usable members falls back to screens (reported in the plan)
  if (!list.length) return null;
  return list[Math.floor(rng(seed, `mixm:${vu}`, k).next() * list.length)];
}

function buildMixedPlan({ seed, ratio, vus, durationMs, rampUpMs, warmupMs, thinkMs, thinkDistribution, members }) {
  const ids = Object.fromEntries(CLASSES.map((c) => [c, members[c].map((m) => m.id).sort()]));
  const vusPlan = [];
  for (let v = 0; v < vus; v++) {
    const draws = [];
    for (let k = 1; k <= PLAN_PREVIEW; k++) { const op = opAt(seed, v, k, ratio, members); draws.push([op ? op.id : null, soak.thinkTime(seed, v, k, thinkMs, thinkDistribution)]); }
    vusPlan.push({ vu: v, startOffsetMs: vus > 1 ? Math.floor((rampUpMs * v) / vus) : 0, draws });
  }
  const options = { seed, ratio, ids, vus, durationMs, rampUpMs, warmupMs, thinkMs, thinkDistribution };
  return { options, vusPlan, digest: crypto.createHash("sha256").update(JSON.stringify({ options, vusPlan })).digest("hex") };
}

/**
 * runMixed({ clientFactory, readCtx, writeCtx, writeScenarios, readMembers, opts, ratio, seed, signal, clock, onProgress })
 * Returns { samples, stopReason, elapsedMs, plan, effects, members }. A sample: { s, cls, v, at, svc, cor, st } (st 0 = network error/timeout; for a write chain st is the status of the last/failing call).
 */
async function runMixed({ clientFactory, readCtx, writeCtx, writeScenarios, readMembers, opts, ratio, seed, signal, clock = soak.defaultClock, onProgress = () => {}, maxSamples = MAX_MIXED_SAMPLES }) {
  if (opts.durationMs > soak.HARD_MAX_DURATION_MS) throw fail("bad_argument", "duration exceeds the hard maximum");
  const usableRead = readMembers.filter((m) => !(m.needs && !(readCtx[m.needs] && readCtx[m.needs].length)));
  const usableWrite = writeScenarios.filter((s) => !(s.available && s.available(writeCtx))).map((s) => ({ id: `mixed_${s.id}`, cls: "save", title: s.title, write: s }));
  const members = { search: usableRead.filter((m) => m.cls === "search"), screen: usableRead.filter((m) => m.cls === "screen"), report: usableRead.filter((m) => m.cls === "report"), save: usableWrite };
  if (!Object.values(members).some((l) => l.length)) throw fail("no_scenarios", "no scenario is usable");
  const only = opts.only; const sel = (list) => (only ? list.filter((m) => only.includes(m.id)) : list);
  for (const c of CLASSES) members[c] = sel(members[c]);
  if (opts.classes) for (const c of CLASSES) if (!opts.classes.includes(c)) members[c] = [];   // e.g. the growth helper runs screens and reports only
  if (!Object.values(members).some((l) => l.length)) throw fail("no_scenarios", "--only selected no usable scenario");
  const plan = buildMixedPlan({ seed, ratio, ...opts, members });
  const samples = []; const effects = []; let stopReason = "duration_elapsed"; let stopped = false;
  const t0 = clock.now(); const stop = (why) => { if (!stopped) { stopped = true; stopReason = why; } };
  if (signal) { if (signal.aborted) stop("signal"); else signal.addEventListener("abort", () => stop("signal"), { once: true }); }
  const internal = new AbortController(); if (signal) signal.addEventListener("abort", () => internal.abort(), { once: true });

  async function vuLoop(v) {
    let client; try { client = await clientFactory(v); } catch { stop("session_failed"); internal.abort(); return; }
    let intended = plan.vusPlan[v].startOffsetMs;
    for (let k = 1; !stopped; k++) {
      const wait = intended - (clock.now() - t0);
      if (wait > 0) await clock.sleep(wait, internal.signal);
      if (stopped || clock.now() - t0 >= opts.durationMs) break;
      if (samples.length >= maxSamples) { stop("sample_cap"); internal.abort(); break; }
      const op = opAt(seed, v, k, ratio, members); if (!op) break;
      const sent = clock.now(); let status = 0;
      try {
        if (op.write) { const r = await op.write.run({ client, ctx: writeCtx, k }); status = r.status; if (r.ok) for (const e of r.effects || (r.effect ? [r.effect] : [])) effects.push(e); }
        else { const q = op.pick(readCtx, k); const r = await client.request("GET", route(q.name, q.params), { query: q.query }); status = r.status; }
      } catch { status = 0; }
      const done = clock.now();
      samples.push({ s: op.id, cls: op.cls, v, at: Math.round(intended * 1000) / 1000, svc: done - sent, cor: Math.max(done - t0 - intended, done - sent), st: status });
      intended += soak.thinkTime(seed, v, k, opts.thinkMs, opts.thinkDistribution);
    }
  }
  const progress = setInterval(() => { try { onProgress({ elapsedMs: clock.now() - t0, samples: samples.length, snapshot: samples }); } catch { /* a reporter failure never stops the run */ } }, opts.progressMs);
  const endTimer = setTimeout(() => { stop("duration_elapsed"); internal.abort(); }, opts.durationMs);
  try { await Promise.all(Array.from({ length: opts.vus }, (_, v) => vuLoop(v))); } finally { clearInterval(progress); clearTimeout(endTimer); }
  return { samples, effects, stopReason, elapsedMs: clock.now() - t0, plan, members: Object.fromEntries(CLASSES.map((c) => [c, members[c].map((m) => ({ id: m.id, title: m.title }))])) };
}

/** Per-class and per-scenario figures after warm-up (nearest-rank percentiles over 2xx samples, corrected and service). */
function summarizeMixed(samples, { warmupMs, bucketMs, durationMs }) {
  const agg = aggregate(samples, { warmupMs, bucketMs, durationMs });
  const kept = samples.filter((x) => x.at >= warmupMs);
  const perClass = CLASSES.map((c) => ({ cls: c, ...summarizeSamples(kept.filter((x) => x.cls === c)) }));
  return { aggregate: agg, perClass };
}

module.exports = { CLASSES, DEFAULT_RATIO, READ_SPLIT, parseRatio, SEARCH, SCREEN, REPORT, buildReadContext, opAt, buildMixedPlan, runMixed, summarizeMixed };
