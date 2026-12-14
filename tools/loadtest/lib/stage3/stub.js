"use strict";
// In-process fake of the HASM company API, used ONLY by the stage 3 tests (a `fetch` implementation: no socket, no network). It implements the routes the
// stage 3 commands use with the same status codes and field names as the harness endpoint registry expects. It is not a model of the server's rules.
const id = (n) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
const D2 = (n) => (Math.round(n * 100) / 100).toFixed(2);

function createStubApi(opts = {}) {
  const st = { seq: 1, items: [], parties: [], journals: [], stockDocs: [], units: [], groups: [], requests: [], nextNumber: 1, tokens: new Set(), logins: 0 };
  const accounts = Array.from({ length: 4 }, (_, i) => ({ id: id(900 + i), postable: true, isActive: true, currencyPolicy: "base" }));
  const nid = () => id(st.seq++);
  const O = Object.assign({ latencyMs: 0, token: "stub-token-canary-9f3a", password: "pw", onRequest: null, corrupt: {} }, opts);

  const json = (status, body, headers = {}) => new Response(body === undefined ? "" : JSON.stringify(body), { status, headers: { "content-type": "application/json", ...headers } });
  const etag = (rev) => ({ etag: `"${rev}"` });
  const paged = (arr, q, key, extra = {}) => { const o = Number(q.get("offset") || 0), l = Math.min(Number(q.get("limit") || 50), 500); return json(200, { [key]: arr.slice(o, o + l), total: arr.length, ...extra }); };
  const ifMatch = (h) => { const v = h.get("if-match"); return v === null ? null : Number(v.replace(/"/g, "")); };

  async function handle(url, init = {}) {
    const u = new URL(url); const method = (init.method || "GET").toUpperCase(); const p = u.pathname; const q = u.searchParams;
    const headers = new Headers(init.headers || {}); const body = init.body ? JSON.parse(init.body) : undefined;
    st.requests.push({ method, path: p, query: Object.fromEntries(q), hasAuth: headers.has("authorization") });
    if (O.onRequest) { const o = O.onRequest({ method, path: p, body, state: st }); if (o) return json(o.status, o.body || { error: "injected" }); }
    if (O.latencyMs) await new Promise((r) => setTimeout(r, O.latencyMs));
    let m;
    if (p === "/api/v1/auth/login" && method === "POST") { st.logins++; if (body.password !== O.password && !(O.extraPasswords || []).includes(body.password)) return json(401, { error: "invalid_credentials" }); st.tokens.add(O.token); return json(200, { token: O.token }); }
    if (!headers.get("authorization")) return json(401, { error: "unauthenticated" });
    if (p === "/api/v1/session/company" && method === "POST") return json(200, {});
    if (p === "/api/v1/company/accounts") return json(200, { accounts });
    if (p === "/api/v1/company/branches") return json(200, { branches: [{ id: id(800), isMain: true }] });
    if (p === "/api/v1/company/warehouses") return json(200, { warehouses: [{ id: id(801), isActive: true }, { id: id(802), isActive: true }] });
    if (p === "/api/v1/company/inventory/units") { if (method === "POST") { const x = { id: nid(), ...body, revision: 1 }; st.units.push(x); return json(201, x, etag(1)); } return json(200, { units: st.units }); }
    if (p === "/api/v1/company/inventory/groups") { if (method === "POST") { const x = { id: nid(), ...body, revision: 1 }; st.groups.push(x); return json(201, x, etag(1)); } return json(200, { groups: st.groups }); }
    if (p === "/api/v1/company/inventory/items") {
      if (method === "POST") { if (st.items.some((x) => x.code === body.code)) return json(409, { error: "item_code_taken" }); const x = { id: nid(), ...body, revision: 1 }; st.items.push(x); return json(201, x, etag(1)); }
      const s = q.get("search"); return paged(s ? st.items.filter((x) => x.code.includes(s) || String(x.nameEn).includes(s)) : st.items, q, "items");
    }
    if ((m = /^\/api\/v1\/company\/inventory\/items\/([^/]+)$/.exec(p))) {
      const x = st.items.find((i) => i.id === m[1]); if (!x) return json(404, { error: "item_not_found" });
      if (method === "PUT") { if (ifMatch(headers) !== x.revision) return json(412, { error: "revision_conflict" }); if (!O.corrupt.lostUpdate) Object.assign(x, body); x.revision += 1; return json(200, x, etag(x.revision)); }
      return json(200, x, etag(x.revision));
    }
    if (p === "/api/v1/company/parties") {
      if (method === "POST") { if (st.parties.some((x) => x.code === body.code)) return json(400, { error: "invalid_request", fields: [{ field: "code", code: "code_taken" }] }); const x = { id: nid(), code: body.code, displayName: body.displayName, revision: 1 }; st.parties.push(x); return json(201, x, etag(1)); }
      const s = q.get("search"); return paged(s ? st.parties.filter((x) => x.code.includes(s) || x.displayName.includes(s)) : st.parties, q, "parties");
    }
    if ((m = /^\/api\/v1\/company\/parties\/([^/]+)$/.exec(p))) {
      const x = st.parties.find((i) => i.id === m[1]); if (!x) return json(404, { error: "party_not_found" });
      if (method === "PUT") { if (ifMatch(headers) !== x.revision) return json(412, { error: "revision_conflict" }); Object.assign(x, body, { revision: x.revision + 1 }); return json(200, x, etag(x.revision)); }
      return json(200, x, etag(x.revision));
    }
    if (p === "/api/v1/company/party-roles") return method === "POST" ? json(201, { id: nid() }) : json(200, { items: [] });
    if (p === "/api/v1/company/journal") {
      if (method === "POST") {
        const x = { id: nid(), status: "draft", revision: 1, number: null, description: body.description, entryDate: body.entryDate, lines: body.lines }; st.journals.push(x);
        return json(201, { entry: x }, etag(1));
      }
      const s = q.get("q"); const list = s ? st.journals.filter((e) => e.description.includes(s)) : st.journals;
      const o = Number(q.get("offset") || 0), l = Math.min(Number(q.get("limit") || 50), 500); return json(200, { entries: list.slice(o, o + l) });
    }
    if ((m = /^\/api\/v1\/company\/journal\/([^/]+)(?:\/(submit|post))?$/.exec(p))) {
      const x = st.journals.find((e) => e.id === m[1]); if (!x) return json(404, { error: "journal_not_found" });
      if (!m[2]) return json(200, { entry: x }, etag(x.revision));
      if (ifMatch(headers) !== x.revision && !(O.corrupt.doublePost && m[2] === "post")) return json(412, { error: "revision_conflict" });
      if (O.corrupt.doublePost && m[2] === "post" && x.status === "posted") { x.revision++; return json(200, { entry: x }, etag(x.revision)); }   // BUG on purpose: accepts a second post
      if (m[2] === "submit") { if (x.status !== "draft") return json(409, { error: "invalid_state" }); x.status = "approved"; }
      else { if (x.status !== "approved") return json(409, { error: "invalid_state" }); x.status = "posted"; if (O.corrupt.numberGap && st.nextNumber === 3) st.nextNumber++; const n = O.corrupt.duplicateNumber && st.nextNumber === 3 ? 2 : st.nextNumber++; x.number = `JV-${String(n).padStart(6, "0")}`; }
      x.revision++; return json(200, { entry: x }, etag(x.revision));
    }
    if (p === "/api/v1/company/stock-documents") {
      if (method === "POST") { const x = { id: nid(), status: 1, revision: 1, reference: body.reference, docType: body.docType, lines: body.lines }; st.stockDocs.push(x); return json(201, x, etag(1)); }
      const s = q.get("search"); return paged(s ? st.stockDocs.filter((d) => d.reference.includes(s)) : st.stockDocs, q, "documents");
    }
    if ((m = /^\/api\/v1\/company\/stock-documents\/([^/]+)(?:\/(submit|approve))?$/.exec(p))) {
      const x = st.stockDocs.find((d) => d.id === m[1]); if (!x) return json(404, { error: "stock_document_not_found" });
      if (!m[2]) return json(200, x, etag(x.revision));
      if (ifMatch(headers) !== x.revision) return json(412, { error: "revision_conflict" });
      if (m[2] === "submit") { if (x.status !== 1) return json(409, { error: "invalid_state" }); x.status = 2; } else { if (x.status !== 2) return json(409, { error: "invalid_state" }); x.status = 3; }
      x.revision++; return json(200, x, etag(x.revision));
    }
    if (p === "/api/v1/company/reports/general-ledger") return json(200, { rows: [] });
    if (p === "/api/v1/company/reports/trial-balance") {
      let d = 0, c = 0; const byAcc = new Map();
      for (const e of st.journals.filter((j) => j.status === "posted")) for (const l of e.lines) { d += l.debit; c += l.credit; const r = byAcc.get(l.accountId) || { accountId: l.accountId, debit: 0, credit: 0, isGroup: false }; r.debit += l.debit; r.credit += l.credit; byAcc.set(l.accountId, r); }
      if (O.corrupt.unbalanced) c += 0.01;
      return json(200, { balanced: D2(d) === D2(c), totals: { debit: D2(d), credit: D2(c) }, rows: [...byAcc.values()].map((r) => ({ ...r, debit: D2(r.debit), credit: D2(r.credit) })) });
    }
    return json(404, { error: "not_found", path: p });
  }
  return { fetch: handle, state: st, accounts };
}

module.exports = { createStubApi };
