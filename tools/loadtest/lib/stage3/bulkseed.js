"use strict";
// Stage 3 API bulk seeding (LW-M12 M-C P6). Records go ONLY through the real API into a load-test company (every server rule applies; never SQL), with the SAME deterministic
// plan and the SAME codes/descriptions/references as lib/seed.js (so stage 1 and stage 3 seeding interoperate). Faster than stage 1 because it is RESUMABLE BY COUNT:
// the records already present are measured through the API and only the missing indices are created, without a lookup per record. Safety nets instead of a per-record lookup:
//  - a small OVERLAP window of the last indices before the resume point is re-checked with find-or-create (an interrupted run may have left a gap or a half-driven document);
//  - after a transient failure of a create, the record is looked up before it is ever created again;
//  - a "code taken" answer counts as existing, never as an error.
// What it cannot do: invoices/commercial documents (no production route, D-214 closed): reported as not implemented. Never claims a count it did not read back.
const plan = require("../plan");
const { ApiError } = require("../client");

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const isTransient = (e) => !(e instanceof ApiError) || e.status === 429 || e.status >= 500;
const isOk = (s) => s >= 200 && s < 300;
function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

async function attempt(fn, stats, tries = 4) {
  for (let a = 1; ; a++) { try { return await fn(); } catch (e) { if (!isTransient(e) || a >= tries) throw e; stats.retries++; await sleep(100 * a); } }
}

/** Counts the rows whose text matches `query` by paging (advanced by the rows RETURNED). `rowOk` filters rows client-side (a server search is a substring match). */
async function countMatching(client, name, key, query, rowOk) {
  let offset = 0, n = 0;
  for (;;) {
    const r = await client.call(name, undefined, { query: { ...query, offset, limit: 500 } });
    const rows = r.json && r.json[key]; if (!Array.isArray(rows)) throw fail("response_shape", `${name}: unexpected response`);
    if (!rows.length) return n;
    for (const x of rows) if (rowOk(x)) n++;
    offset += rows.length;
  }
}

/** The stage-1-compatible records already present: items LT-I-<digits>, parties LT-P-<digits>, journals "LT entry <digits>", stock documents LT-S-<digits>. */
async function measureSeeded(client) {
  return {
    items: await countMatching(client, "items", "items", { search: "LT-I-" }, (x) => /^LT-I-\d+$/.test(x.code)),
    parties: await countMatching(client, "parties", "parties", { search: "LT-P-" }, (x) => /^LT-P-\d+$/.test(x.code)),
    journals: await countMatching(client, "journalList", "entries", { q: "LT entry " }, (x) => /^LT entry \d+$/.test(x.description)),
    stockDocs: await countMatching(client, "stockDocList", "documents", { search: "LT-S-" }, (x) => /^LT-S-\d+$/.test(x.reference)),
  };
}

/** Bounded pool over indices `from..to` (inclusive). Failures are COUNTED (with the index); more than maxErrors aborts. Progress carries no secrets. */
async function pool(n, from, to, fn, { maxErrors, onProgress, signal, failures, label }) {
  let next = from, done = 0, aborted = null;
  const worker = async () => {
    while (!aborted && !(signal && signal.aborted)) {
      const i = next++; if (i > to) return;
      try { await fn(i); } catch (e) {
        failures.push({ what: label, index: i, error: e instanceof ApiError ? `${e.status} ${e.code || ""}`.trim() : "network_error" });
        if (failures.length > maxErrors) { aborted = "too_many_errors"; return; }
      }
      done++; if (onProgress && done % 500 === 0) onProgress(`${label} ${done}/${to - from + 1}`);
    }
  };
  await Promise.all(Array.from({ length: Math.max(1, n) }, worker));
  return { aborted: aborted || (signal && signal.aborted ? "signal" : null), done };
}

/** Records and drives one journal entry: create (or find in the overlap window), submit, post; revisions come from the responses, state from a read only when resuming. */
async function seedJournal(maker, ctx, i, stats, overlap) {
  const s = plan.journal(ctx.seed, i, ctx.accountIds, ctx.year);
  let entry = null;
  if (overlap) entry = (await attempt(() => maker.call("journalList", undefined, { query: { q: s.description, limit: 50 } }), stats)).json.entries.find((e) => e.description === s.description) || null;
  if (!entry) {
    for (let a = 1; !entry; a++) {
      try { entry = (await maker.call("journalCreate", undefined, { body: { ...s, branchId: ctx.branchId } })).json.entry; stats.journals++; }
      catch (e) {
        if (!isTransient(e) || a >= 4) throw e; stats.retries++; await sleep(100 * a);
        entry = (await attempt(() => maker.call("journalList", undefined, { query: { q: s.description, limit: 50 } }), stats)).json.entries.find((x) => x.description === s.description) || null;   // the failed create may have committed
      }
    }
  } else stats.journalsExisting++;
  for (let n = 0; n < 6 && entry.status !== "posted"; n++) {
    const cur = n === 0 ? entry : (await attempt(() => maker.call("journalGet", { id: entry.id }), stats)).json.entry;
    if (cur.status === "posted") { entry = cur; break; }
    const step = cur.status === "draft" ? "journalSubmit" : cur.status === "approved" ? "journalPost" : null;
    if (!step) throw fail("unadvanceable", `journal ${i} is in state ${cur.status}`);
    try { entry = (await maker.call(step, { id: cur.id }, { ifMatch: cur.revision })).json.entry; } catch (e) { if (e instanceof ApiError && e.status === 412) { entry = { ...cur, status: "?" }; continue; } if (!isTransient(e)) throw e; stats.retries++; entry = { ...cur, status: "?" }; }
  }
  if (entry.status !== "posted") throw fail("not_posted", `journal ${i} did not reach posted`);
  stats.journalsPosted++;
}

/**
 * bulkSeed({ maker, approver, counts, seed, year, concurrency, overlap, maxErrors, onProgress, signal, dryRun })
 * counts: target TOTAL counts (not increments). Returns { before, planned, after, stats, failures, notImplemented, stopReason }.
 */
async function bulkSeed({ maker, approver = null, counts, seed, year, concurrency = 8, overlap = 16, maxErrors = 50, onProgress = () => {}, signal, dryRun = false }) {
  const stats = { items: 0, itemsExisting: 0, parties: 0, partiesExisting: 0, roles: 0, journals: 0, journalsExisting: 0, journalsPosted: 0, stockDocs: 0, stockDocsExisting: 0, stockDocsApproved: 0, retries: 0 };
  const failures = []; const before = await measureSeeded(maker);
  const planned = { items: Math.max(0, counts.items - before.items), parties: Math.max(0, counts.parties - before.parties), journals: Math.max(0, counts.journals - before.journals), stockDocs: Math.max(0, counts.stockDocs - before.stockDocs) };
  const notImplemented = [{ id: "invoices", reason: "100,000 invoices need commercial documents: no production route exists in Hasm.Api at this commit (D-214 closed)" }];
  if (dryRun) return { before, planned, after: null, stats, failures, notImplemented, stopReason: "dry_run" };
  const opt = { maxErrors, onProgress, signal, failures }; let stopReason = "completed";
  const stop = (r) => { if (r.aborted && stopReason === "completed") stopReason = r.aborted; return !!r.aborted; };

  const unit = (await maker.call("units")).json.units.find((u) => u.code === "LT-PCS") || (await maker.call("createUnit", undefined, { body: { code: "LT-PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0 } })).json;
  const group = (await maker.call("groups")).json.groups.find((g) => g.code === "LT-G") || (await maker.call("createGroup", undefined, { body: { code: "LT-G", nameAr: "مجموعة الحمل", nameEn: "Load test group" } })).json;
  const branches = (await maker.call("branches")).json.branches; const branchId = (branches.find((b) => b.isMain) || branches[0]).id;
  const warehouses = (await maker.call("warehouses")).json.warehouses.filter((w) => w.isActive);
  const accounts = (await maker.call("accounts")).json.accounts.filter((a) => a.postable && a.isActive && ["base", "any"].includes(a.currencyPolicy));
  if (counts.journals && accounts.length < 2) throw fail("precondition", "at least two active postable base-currency accounts are needed (apply a chart template first)");
  if (counts.stockDocs && (!warehouses.length || !approver || counts.items < 1)) throw fail("precondition", "stock documents need an active warehouse, items and a second user to approve (set the approver credentials)");
  const accountIds = accounts.map((a) => a.id); const from = (b, w) => Math.max(1, b + 1 - w);

  // items and parties: idempotent by code, so a re-check of the overlap window is just the same create (a taken code counts as existing)
  if (!stop(await pool(concurrency, from(before.items, overlap), counts.items, async (i) => {
    const s = plan.item(seed, i);
    try { await attempt(() => maker.call("createItem", undefined, { body: { ...s, groupId: group.id, baseUnitId: unit.id } }), stats); stats.items++; }
    catch (e) { if (e instanceof ApiError && e.code === "item_code_taken") stats.itemsExisting++; else throw e; }
  }, { ...opt, label: "items" }))) {
    stop(await pool(concurrency, from(before.parties, overlap), counts.parties, async (i) => {
      const s = plan.party(seed, i); let id;
      try { id = (await attempt(() => maker.call("createParty", undefined, { body: { code: s.code, displayName: s.displayName, identity: { kind: 1, legalNameAr: s.legalNameAr, legalNameEn: s.legalNameEn } } }), stats)).json.id; stats.parties++; }
      catch (e) { const taken = e instanceof ApiError && e.status === 400 && (e.body.fields || []).some((f) => f.field === "code" && f.code === "code_taken"); if (!taken) throw e; stats.partiesExisting++; return; }
      if (s.customer) { await attempt(() => maker.call("createPartyRole", undefined, { body: { partyId: id, role: 1, paymentMode: 1 } }), stats); stats.roles++; }
    }, { ...opt, label: "parties" }));
  }

  if (stopReason === "completed" && counts.journals) {
    const ctx = { seed, year, accountIds, branchId };
    stop(await pool(concurrency, from(before.journals, overlap), counts.journals, (i) => seedJournal(maker, ctx, i, stats, i <= before.journals), { ...opt, label: "journals" }));
  }

  if (stopReason === "completed" && counts.stockDocs) {
    const W = warehouses.length; const specOf = (i) => plan.stockDoc(seed, i, { items: counts.items, warehouses: W, year, total: counts.stockDocs }); const idByIndex = new Map();
    for (let offset = 0; ;) { const r = (await maker.call("items", undefined, { query: { search: "LT-I-", offset, limit: 500 } })).json; if (!r.items.length) break; for (const it of r.items) if (/^LT-I-\d+$/.test(it.code)) idByIndex.set(Number(it.code.slice(5)), it.id); offset += r.items.length; }
    const one = async (i) => {
      const s = specOf(i); let doc = null;
      if (i <= before.stockDocs) doc = (await attempt(() => maker.call("stockDocList", undefined, { query: { search: s.reference, limit: 50 } }), stats)).json.documents.find((d) => d.reference === s.reference) || null;
      if (!doc) {
        for (const l of s.lines) if (!idByIndex.has(l.itemIndex)) throw fail("missing_item", `item index ${l.itemIndex} is missing: seed the items first`);
        const body = { docType: s.docType, sourceWarehouseId: s.sourceWarehouse === null ? undefined : warehouses[s.sourceWarehouse].id, targetWarehouseId: s.targetWarehouse === null ? undefined : warehouses[s.targetWarehouse].id, documentDate: s.documentDate, reference: s.reference, lines: s.lines.map((l) => ({ itemId: idByIndex.get(l.itemIndex), unitId: unit.id, quantity: l.quantity })) };
        for (let a = 1; !doc; a++) {
          try { doc = (await maker.call("stockDocCreate", undefined, { body })).json; stats.stockDocs++; }
          catch (e) { if (!isTransient(e) || a >= 4) throw e; stats.retries++; await sleep(100 * a); doc = (await attempt(() => maker.call("stockDocList", undefined, { query: { search: s.reference, limit: 50 } }), stats)).json.documents.find((d) => d.reference === s.reference) || null; }
        }
      } else stats.stockDocsExisting++;
      for (let n = 0; n < 6 && doc.status !== 3; n++) {
        const cur = n === 0 && doc.revision !== undefined ? doc : (await attempt(() => maker.call("stockDocGet", { id: doc.id }), stats)).json;
        if (cur.status === 3) { doc = cur; break; }
        const call = cur.status === 1 ? () => maker.call("stockDocSubmit", { id: cur.id }, { ifMatch: cur.revision }) : cur.status === 2 ? () => approver.call("stockDocApprove", { id: cur.id }, { ifMatch: cur.revision }) : null;
        if (!call) throw fail("unadvanceable", `stock document ${i} is in state ${cur.status}`);
        try { doc = (await call()).json; } catch (e) { if (e instanceof ApiError && e.status === 412) { doc = { id: cur.id, status: 0 }; continue; } if (!isTransient(e)) throw e; stats.retries++; doc = { id: cur.id, status: 0 }; }
      }
      if (doc.status !== 3) throw fail("not_approved", `stock document ${i} did not reach approved`);
      stats.stockDocsApproved++;
    };
    const receipts = plan.stockReceiptCount(counts.stockDocs, Math.max(1, Math.min(W, counts.items)));   // every receipt is approved before the first issue or transfer
    const r1 = await pool(concurrency, from(before.stockDocs, overlap), Math.min(receipts, counts.stockDocs), one, { ...opt, label: "stock receipts" });
    if (!stop(r1)) stop(await pool(concurrency, Math.max(receipts + 1, from(before.stockDocs, overlap)), counts.stockDocs, one, { ...opt, label: "stock issues and transfers" }));
  }
  const after = await measureSeeded(maker);
  return { before, planned, after, stats, failures, notImplemented, stopReason: failures.length && stopReason === "completed" ? "completed_with_failures" : stopReason };
}

module.exports = { bulkSeed, measureSeeded, countMatching, isOk };
