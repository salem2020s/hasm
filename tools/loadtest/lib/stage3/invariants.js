"use strict";
// Stage 3 invariant checkers (LW-M12 M-C). Pure functions over data the harness read THROUGH THE API. They REPORT violations; they never throw on data
// and never produce a performance verdict. A violated accounting invariant invalidates a run regardless of speed (plan section 5), so the report carries it.

const SCALE = 4n;   // decimal places compared exactly
const TEN = 10n;

/** Parses a JSON number or decimal string into BigInt units of 1e-4, exactly (no float arithmetic). Returns null when not a plain decimal. */
function toUnits(v) {
  if (v === null || v === undefined) return null;
  const s = typeof v === "number" ? (Number.isFinite(v) ? numberToPlain(v) : null) : String(v).trim();
  if (s === null || !/^-?\d+(\.\d+)?$/.test(s)) return null;
  const neg = s.startsWith("-"); const [i, f = ""] = (neg ? s.slice(1) : s).split(".");
  const frac = (f + "0000").slice(0, Number(SCALE));
  if (f.length > Number(SCALE) && /[1-9]/.test(f.slice(Number(SCALE)))) return null;   // more precision than the ledger has: not comparable exactly
  const n = BigInt(i) * TEN ** SCALE + BigInt(frac);
  return neg ? -n : n;
}
function numberToPlain(n) { const s = String(n); return /e/i.test(s) ? n.toFixed(8) : s; }
const fmt = (u) => { const neg = u < 0n; const a = neg ? -u : u; const s = a.toString().padStart(Number(SCALE) + 1, "0"); return (neg ? "-" : "") + s.slice(0, -Number(SCALE)) + "." + s.slice(-Number(SCALE)); };

/** Trial balance: total debit must equal total credit exactly, and the sum of the row debits/credits must equal the reported totals. */
function checkTrialBalance(tb) {
  const violations = [];
  if (!tb || typeof tb !== "object") return { ok: false, violations: [{ code: "trial_balance_missing" }], totals: null };
  const d = toUnits(tb.totals && tb.totals.debit), c = toUnits(tb.totals && tb.totals.credit);
  if (d === null || c === null) return { ok: false, violations: [{ code: "trial_balance_totals_unreadable" }], totals: null };
  if (d !== c) violations.push({ code: "trial_balance_unbalanced", debit: fmt(d), credit: fmt(c), difference: fmt(d - c) });
  if (tb.balanced === false) violations.push({ code: "trial_balance_flag_unbalanced" });
  if (Array.isArray(tb.rows)) {
    let rd = 0n, rc = 0n, unreadable = 0;
    for (const r of tb.rows.filter((x) => !x.isGroup)) { const a = toUnits(r.debit), b = toUnits(r.credit); if (a === null || b === null) { unreadable++; continue; } rd += a; rc += b; }
    if (unreadable) violations.push({ code: "trial_balance_rows_unreadable", rows: unreadable });
    else if (rd !== d || rc !== c) violations.push({ code: "trial_balance_rows_differ_from_totals", rowsDebit: fmt(rd), rowsCredit: fmt(rc) });
  }
  return { ok: violations.length === 0, violations, totals: { debit: fmt(d), credit: fmt(c) } };
}

/** Splits a document number into [prefix, integer]. "JV-2026-000012" -> ["JV-2026-", 12]; null when it has no trailing digits. */
function splitNumber(n) { const m = /^(.*?)(\d+)$/.exec(String(n)); return m ? [m[1], BigInt(m[2])] : null; }

/** Numbering: per prefix the numbers must be unique and contiguous (no gap between the smallest and largest seen). `numbers` are the numbers the run itself created or read back. */
function checkNumbering(numbers) {
  const violations = []; const groups = new Map(); let unparsable = 0;
  for (const n of numbers) { const p = splitNumber(n); if (!p) { unparsable++; continue; } (groups.get(p[0]) || groups.set(p[0], []).get(p[0])).push(p[1]); }
  if (unparsable) violations.push({ code: "number_unparsable", count: unparsable });
  for (const [prefix, list] of groups) {
    const seen = new Set(); const dup = [];
    for (const x of list) { if (seen.has(x)) dup.push(x.toString()); seen.add(x); }
    if (dup.length) violations.push({ code: "number_duplicate", prefix, numbers: dup.slice(0, 5), count: dup.length });
    const sorted = [...seen].sort((a, b) => (a < b ? -1 : a > b ? 1 : 0));
    const gaps = [];
    for (let i = 1; i < sorted.length; i++) if (sorted[i] - sorted[i - 1] > 1n) { gaps.push([sorted[i - 1].toString(), sorted[i].toString()]); if (gaps.length >= 5) break; }
    if (gaps.length) violations.push({ code: "number_gap", prefix, gaps });
  }
  return { ok: violations.length === 0, violations, checked: numbers.length };
}

/** Sampled read-back: every sampled write must be readable with the values written. `pairs` = [{ id, expected, actual }] compared field by field (only the expected keys). */
function checkReadBack(pairs) {
  const violations = [];
  for (const p of pairs) {
    if (p.actual === null || p.actual === undefined) { violations.push({ code: "readback_missing", id: p.id }); continue; }
    for (const [k, v] of Object.entries(p.expected)) if (JSON.stringify(p.actual[k]) !== JSON.stringify(v)) { violations.push({ code: "readback_differs", id: p.id, field: k }); break; }
  }
  return { ok: violations.length === 0, violations, sampled: pairs.length };
}

/** Reads the trial balance THROUGH THE API and checks it. `range` = { from, to }. */
async function trialBalanceInvariant(client, range) {
  const r = await client.call("trialBalance", undefined, { query: { from: range.from, to: range.to } });
  return checkTrialBalance(r.json);
}

module.exports = { toUnits, fmt, checkTrialBalance, checkNumbering, checkReadBack, trialBalanceInvariant, splitNumber };
