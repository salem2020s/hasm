"use strict";
// Volumes actually PRESENT in the company, measured THROUGH THE API at run start (never assumed). Pages are advanced by the rows RETURNED (the server may cap a page).
// Invoices are not readable (no commercial-document route exists in the harness endpoint registry): reported as readable:false, never as 0.
const PAGE = 500;
const MAX_PAGES_DEFAULT = 4000;   // 2,000,000 rows at 500 per page; beyond this the count is reported as a lower bound

async function countPaged(client, name, key, maxPages) {
  let offset = 0, pages = 0, total = null;
  for (;;) {
    const r = await client.call(name, undefined, { query: { offset, limit: PAGE } });
    const rows = r.json && r.json[key];
    if (!Array.isArray(rows)) return { count: offset, complete: false, error: "response_shape" };
    if (r.json.total !== undefined && Number.isInteger(r.json.total)) total = r.json.total;
    offset += rows.length; pages++;
    if (rows.length === 0 || (total !== null && offset >= total)) return { count: total !== null ? Math.max(total, offset) : offset, complete: true };
    if (pages >= maxPages) return { count: offset, complete: false, error: "page_cap" };
  }
}

/** { items, parties, journalEntries, stockDocuments: {count, complete}, invoices: {readable:false} } */
async function measureVolumes(client, { maxPages = MAX_PAGES_DEFAULT } = {}) {
  return {
    items: await countPaged(client, "items", "items", maxPages),
    parties: await countPaged(client, "parties", "parties", maxPages),
    journalEntries: await countPaged(client, "journalList", "entries", maxPages),
    stockDocuments: await countPaged(client, "stockDocList", "documents", maxPages),
    invoices: { readable: false, reason: "no commercial-document read route in the harness endpoint registry" },
  };
}

/** Flat counts for reports: { items, parties, journalEntries, stockDocuments } (lower bounds are flagged by `complete` in the full structure). */
const flatten = (v) => ({ items: v.items.count, parties: v.parties.count, journalEntries: v.journalEntries.count, stockDocuments: v.stockDocuments.count });

module.exports = { measureVolumes, flatten, countPaged, PAGE };
