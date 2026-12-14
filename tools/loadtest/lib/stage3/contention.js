"use strict";
// Stage 3 contention scenarios C1, C2, C4 (LW-M12 M-C P4). Short, bounded, disposable load-test company only. They CHECK invariants (exactly one winner, contiguous
// numbering, no 5xx/deadlock) and RECORD client-side timings; they give no performance verdict.
const plan = require("../plan");
const { ENDPOINTS, path } = require("../endpoints");
const { pct } = require("../soakstats");
const { checkNumbering } = require("./invariants");

const isOk = (s) => s >= 200 && s < 300;
const pad = (n, w = 6) => String(n).padStart(w, "0");
const req = (client, name, params, opts) => client.request(ENDPOINTS[name][0], path(name, params), opts);
const DEADLOCK = /deadlock|lock_timeout|could not serialize|serialization/i;

const NOT_IMPLEMENTED = [{ id: "C3", title: "recurring claim race", implemented: false, reason: "phase 3.21 recurring is unwired (no endpoint exists)" }];

/** Creates one entry and drives it to "approved" (ready to post). `lines` default to a balanced pair. Returns { id, revision } or { error }. */
async function prepare(client, ctx, description, lines) {
  let r = await req(client, "journalCreate", undefined, { body: { entryDate: `${ctx.year}-03-15`, description, branchId: ctx.branchId, lines } });
  if (!isOk(r.status)) return { error: { step: "create", status: r.status } };
  const id = r.json.entry.id;
  r = await req(client, "journalSubmit", { id }, { ifMatch: r.json.entry.revision });
  if (!isOk(r.status)) return { error: { step: "submit", status: r.status } };
  return { id, revision: r.json.entry.revision };
}
const pair = (debitAccount, creditAccount, amount, tag) => [{ accountId: debitAccount, description: `LT line ${tag}.0`, debit: amount, credit: 0 }, { accountId: creditAccount, description: `LT line ${tag}.1`, debit: 0, credit: amount }];

function deadlineOf(now, maxSeconds) { const end = now() + maxSeconds * 1000; return () => now() >= end; }

/** C1: N sessions post ONE document at the same moment with the same revision. Exactly one wins. */
async function c1({ clients, ctx, rounds, expired }) {
  const out = { id: "C1", title: "same-document race", implemented: true, rounds: 0, winners: [], statuses: {}, violations: [] };
  for (let i = 0; i < rounds && !expired(); i++) {
    const tag = `C1-${ctx.runTag}-${pad(i + 1)}`; const description = `LT entry ${tag}`;
    const prep = await prepare(clients[0], ctx, description, pair(ctx.accountIds[0], ctx.accountIds[1], 100 + i, tag));
    if (prep.error) { out.violations.push({ code: "setup_failed", round: i + 1, ...prep.error }); continue; }
    const results = await Promise.all(clients.map(async (c) => { try { return (await req(c, "journalPost", { id: prep.id }, { ifMatch: prep.revision })).status; } catch { return 0; } }));
    out.rounds++; for (const s of results) out.statuses[s] = (out.statuses[s] || 0) + 1;
    const wins = results.filter(isOk).length; out.winners.push(wins);
    if (wins !== 1) out.violations.push({ code: wins === 0 ? "no_winner" : "multiple_winners", round: i + 1, winners: wins });
    if (results.some((s) => s >= 500 || s === 0)) out.violations.push({ code: "server_error_in_race", round: i + 1, statuses: results.filter((s) => s >= 500 || s === 0) });
    const read = await req(clients[0], "journalGet", { id: prep.id }); const e = read.json && read.json.entry;
    if (!e || e.status !== "posted") out.violations.push({ code: "not_posted_once", round: i + 1, status: e && e.status });
    const same = (await req(clients[0], "journalList", undefined, { query: { q: description, limit: 50 } })).json.entries.filter((x) => x.description === description);
    if (same.length !== 1) out.violations.push({ code: "duplicate_entry", round: i + 1, count: same.length });
  }
  out.ok = out.violations.length === 0; return out;
}

/** Runs `perSession` create+submit+post chains in every session concurrently; returns the entries (id, number, step timings). */
async function burst({ clients, ctx, perSession, expired, tagPrefix, accounts }) {
  const entries = []; const failures = []; const postMs = [];
  await Promise.all(clients.map(async (c, s) => {
    for (let k = 0; k < perSession && !expired(); k++) {
      const n = ctx.next(); const tag = `${tagPrefix}-${ctx.runTag}-${pad(n)}`; const lines = accounts(n, tag);
      let prep; try { prep = await prepare(c, ctx, `LT entry ${tag}`, lines); } catch { prep = { error: { step: "prepare", status: 0 } }; }
      if (prep.error) { failures.push(prep.error); continue; }
      const t0 = ctx.clock(); let r; try { r = await req(c, "journalPost", { id: prep.id }, { ifMatch: prep.revision }); } catch { r = { status: 0, json: null }; }
      postMs.push(ctx.clock() - t0);
      if (!isOk(r.status)) { failures.push({ step: "post", status: r.status, code: r.json && r.json.error }); continue; }
      entries.push({ id: prep.id, session: s, number: r.json.entry.number });
    }
  }));
  return { entries, failures, postMs };
}

/** C2: numbering burst. The numbers of the burst must be unique and contiguous. */
async function c2({ clients, ctx, rounds, expired }) {
  const b = await burst({ clients, ctx, perSession: rounds, expired, tagPrefix: "C2", accounts: (n, tag) => pair(ctx.accountIds[n % ctx.accountIds.length], ctx.accountIds[(n + 1) % ctx.accountIds.length], 10 + (n % 90), tag) });
  const numbers = b.entries.map((e) => e.number).filter(Boolean);
  const num = checkNumbering(numbers); const violations = [...num.violations];
  if (b.entries.some((e) => !e.number)) violations.push({ code: "posted_without_number" });
  if (b.failures.some((f) => f.status >= 500 || f.status === 0)) violations.push({ code: "server_error_in_burst", failures: b.failures.filter((f) => f.status >= 500 || f.status === 0).slice(0, 5) });
  return { id: "C2", title: "numbering burst", implemented: true, posted: b.entries.length, failures: b.failures.length, numbersChecked: numbers.length, violations, ok: violations.length === 0 };
}

/** C4: hot account. All entries debit ONE account; client post timings are the lock-wait distribution. */
async function c4({ clients, ctx, rounds, expired }) {
  const hot = ctx.accountIds[0];
  const b = await burst({ clients, ctx, perSession: rounds, expired, tagPrefix: "C4", accounts: (n, tag) => pair(hot, ctx.accountIds[1 + (n % (ctx.accountIds.length - 1))], 5 + (n % 50), tag) });
  const violations = [];
  const bad = b.failures.filter((f) => f.status >= 500 || f.status === 0 || DEADLOCK.test(String(f.code || "")));
  if (bad.length) violations.push({ code: "deadlock_or_server_error", count: bad.length, sample: bad.slice(0, 5) });
  return { id: "C4", title: "hot account", implemented: true, hotAccount: "one account debited by every entry", posted: b.entries.length, failures: b.failures.length, postTimingMs: pct(b.postMs), violations, ok: violations.length === 0 };
}

const SCENARIOS = { C1: c1, C2: c2, C4: c4 };

/** Runs the selected contention scenarios in order. `clients` are N independent signed-in sessions (all the same user: the maker submits and posts). */
async function runContention({ clients, ctx, only, rounds, maxSeconds, now = () => Number(process.hrtime.bigint()) / 1e6 }) {
  const expired = deadlineOf(now, maxSeconds); const results = [];
  const ids = (only && only.length ? only : Object.keys(SCENARIOS)).map((x) => x.toUpperCase());
  const cctx = { ...ctx, clock: now };
  cctx.next = ctx.next;
  for (const id of ids) { if (expired()) { results.push({ id, implemented: true, skipped: "deadline_reached", ok: null, violations: [] }); continue; } results.push(await SCENARIOS[id]({ clients, ctx: cctx, rounds, expired })); }
  return { results, deadlineReached: expired() };
}

module.exports = { runContention, SCENARIOS, NOT_IMPLEMENTED, c1, c2, c4, prepare };
