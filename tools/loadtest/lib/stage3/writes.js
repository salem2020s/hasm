"use strict";
// Stage 3 write scenarios (LW-M12 M-C P2). Writes go ONLY through the real API (so every server-side rule applies) into a load-test company: every record carries the
// "LT" markers the stage 1 company check recognises (items LT-I-, parties LT-P-, journal descriptions "LT entry ", stock references "LT-S-").
// Each scenario returns { ok, status, step, effect }: the HTTP status of the last or failing call and what to read back afterwards.
const plan = require("../plan");
const { ENDPOINTS, path } = require("../endpoints");
const { call3 } = require("./endpoints3");
const { checkReadBack } = require("./invariants");

const pad = (n, w = 6) => String(n).padStart(w, "0");
const isOk = (s) => s >= 200 && s < 300;

function req(client, name, params, opts) { return client.request(ENDPOINTS[name][0], path(name, params), opts); }

/** Scenarios that cannot be implemented, with the reason. They are REPORTED (implemented:false), never omitted. */
const NOT_IMPLEMENTED = [
  { id: "W3", title: "sales/purchase document create and approve", implemented: false, reason: "no production commercial-document route exists in Hasm.Api at this commit (git grep verified)" },
  { id: "W5", title: "approval inbox actions", implemented: false, reason: "the inbox is read-only by design (FR-NC-3): decisions use each document's own endpoint, which W1 and W2 already exercise" },
];

/** A write context: ids the scenarios need, a unique run tag and a counter. `approver` is a second signed-in client (separation of duties) or null. */
async function buildWriteContext({ first, approver = null, seed, year, runTag }) {
  const accounts = (await first.call("accounts")).json.accounts.filter((x) => x.postable && x.isActive && ["base", "any"].includes(x.currencyPolicy));
  if (accounts.length < 2) throw Object.assign(new Error("precondition: at least two active postable base-currency accounts are needed"), { code: "no_accounts" });
  const branches = (await first.call("branches")).json.branches; const branchId = (branches.find((b) => b.isMain) || branches[0]).id;
  const warehouses = (await first.call("warehouses")).json.warehouses.filter((w) => w.isActive);
  const ctx = { seed, year, runTag, accountIds: accounts.map((a) => a.id), branchId, warehouses: warehouses.map((w) => w.id), approver, counter: 0, unitId: null, itemIds: [], effects: [] };
  ctx.next = () => ++ctx.counter;
  const unit = (await first.call("units")).json.units.find((u) => u.code === "LT-PCS") || (await first.call("createUnit", undefined, { body: { code: "LT-PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0 } })).json;
  const group = (await first.call("groups")).json.groups.find((g) => g.code === "LT-G") || (await first.call("createGroup", undefined, { body: { code: "LT-G", nameAr: "مجموعة الحمل", nameEn: "Load test group" } })).json;
  ctx.unitId = unit.id; ctx.groupId = group.id;
  if (approver && warehouses.length) {
    for (let i = 0; i < warehouses.length * 2; i++) {   // item j is stocked in warehouse j % W (the plan's rule): issues draw only items their warehouse received
      const code = `LT-I-W2${runTag}${pad(i, 3)}`;
      const r = await req(first, "createItem", undefined, { body: { code, nameAr: "صنف", nameEn: `W2 item ${i}`, itemType: 1, groupId: group.id, baseUnitId: unit.id } });
      if (!isOk(r.status)) throw Object.assign(new Error(`setup: creating item ${code} failed with ${r.status}`), { code: "setup_failed" });
      ctx.itemIds.push(r.json.id);
    }
  }
  return ctx;
}

const SCENARIOS = {
  W1: {
    id: "W1", title: "journal entry create, submit, post", cls: "save", implemented: true,
    async run({ client, ctx }) {
      const n = ctx.next(); const s = plan.journal(ctx.seed, 1_000_000 + n, ctx.accountIds, ctx.year); const description = `LT entry W1-${ctx.runTag}-${pad(n)}`;
      let r = await req(client, "journalCreate", undefined, { body: { ...s, description, branchId: ctx.branchId } });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "create" };
      const id = r.json.entry.id; let rev = r.json.entry.revision;
      r = await req(client, "journalSubmit", { id }, { ifMatch: rev });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "submit" };
      rev = r.json.entry.revision;
      r = await req(client, "journalPost", { id }, { ifMatch: rev });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "post" };
      return { ok: true, status: r.status, effect: { kind: "journal", id, expected: { status: "posted", description } } };
    },
  },
  W2: {
    id: "W2", title: "stock receipt/issue create, submit, approve (second user)", cls: "save", implemented: true,
    available: (ctx) => (ctx.approver && ctx.unitId && ctx.itemIds.length ? null : "needs the approver credentials (HASM_LT_APPROVER_LOGIN/HASM_LT_APPROVER_PASSWORD), a warehouse and the setup items"),
    async run({ client, ctx }) {
      const n = ctx.next(); const W = ctx.warehouses.length; const j = n % ctx.itemIds.length; const w = j % W; const receipt = n % 2 === 1;
      const body = { docType: receipt ? 1 : 2, sourceWarehouseId: receipt ? undefined : ctx.warehouses[w], targetWarehouseId: receipt ? ctx.warehouses[w] : undefined, documentDate: `${ctx.year}-0${1 + (n % 9)}-1${n % 9}`,
        reference: `LT-S-W2${ctx.runTag}-${pad(n)}`, lines: [{ itemId: ctx.itemIds[j], unitId: ctx.unitId, quantity: 1 + (n % 5) }] };
      let r = await req(client, "stockDocCreate", undefined, { body });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "create" };
      const id = r.json.id; let rev = r.json.revision;
      r = await req(client, "stockDocSubmit", { id }, { ifMatch: rev });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "submit" };
      rev = r.json.revision;
      r = await req(ctx.approver, "stockDocApprove", { id }, { ifMatch: rev });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "approve" };
      return { ok: true, status: r.status, effect: { kind: "stockDoc", id, expected: { status: 3, reference: body.reference } } };
    },
  },
  W4: {
    id: "W4", title: "party and item create and update", cls: "save", implemented: true,
    async run({ client, ctx }) {
      const n = ctx.next(); const code = `LT-P-W4${ctx.runTag}${pad(n)}`;
      const item = await itemCycle(client, ctx, n);
      if (!item.ok) return item;
      let r = await req(client, "createParty", undefined, { body: { code, displayName: `W4 party ${n}`, identity: { kind: 1, legalNameAr: `طرف ${n}`, legalNameEn: `W4 party ${n}` } } });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "create_party" };
      const id = r.json.id;
      r = await req(client, "partyGet", { id });
      if (!isOk(r.status)) return { ok: false, status: r.status, step: "get_party" };
      const displayName = `W4 party ${n} updated`;
      r = await call3(client, "partyUpdate", { id }, { body: { code, displayName }, ifMatch: r.etag ?? r.json.revision }).catch((e) => ({ status: e.status || 0, json: null, failed: true }));
      if (r.failed || !isOk(r.status)) return { ok: false, status: r.status, step: "update_party" };
      return { ok: true, status: r.status, effects: [item.effect, { kind: "party", id, expected: { displayName } }] };
    },
  },
};

/** Item create, read for its revision, update with If-Match. */
async function itemCycle(client, ctx, n) {
  const code = `LT-I-W4${ctx.runTag}${pad(n)}`;
  const body = { code, nameAr: `صنف ${n}`, nameEn: `W4 item ${n}`, itemType: 1, groupId: ctx.groupId, baseUnitId: ctx.unitId };
  let r = await req(client, "createItem", undefined, { body });
  if (!isOk(r.status)) return { ok: false, status: r.status, step: "create_item" };
  const id = r.json.id;
  r = await req(client, "itemGet", { id });
  if (!isOk(r.status)) return { ok: false, status: r.status, step: "get_item" };
  const nameEn = `W4 item ${n} updated`;
  r = await call3(client, "itemUpdate", { id }, { body: { ...body, nameEn }, ifMatch: r.etag ?? r.json.revision }).catch((e) => ({ status: e.status || 0, json: null, failed: true }));
  if (r.failed || !isOk(r.status)) return { ok: false, status: r.status, step: "update_item" };
  return { ok: true, status: r.status, effect: { kind: "item", id, expected: { nameEn } } };
}

function selectWrites(only) {
  const ids = Object.keys(SCENARIOS);
  return (only && only.length ? only : ids).map((x) => SCENARIOS[x]).filter(Boolean);
}

/** Reads sampled effects back THROUGH THE API and compares them with what was written. Returns the checkReadBack result. */
async function verifyEffects(client, effects, sample = 20) {
  const picked = effects.length <= sample ? effects : Array.from({ length: sample }, (_, i) => effects[Math.floor((i * effects.length) / sample)]);
  const pairs = [];
  for (const e of picked) {
    let actual = null;
    try {
      const r = e.kind === "journal" ? await req(client, "journalGet", { id: e.id }) : e.kind === "stockDoc" ? await req(client, "stockDocGet", { id: e.id }) : e.kind === "item" ? await req(client, "itemGet", { id: e.id }) : await req(client, "partyGet", { id: e.id });
      if (isOk(r.status)) actual = e.kind === "journal" ? r.json.entry : r.json;
    } catch { actual = null; }
    pairs.push({ id: `${e.kind}:${e.id}`, expected: e.expected, actual });
  }
  return checkReadBack(pairs);
}

/**
 * Runs the selected write scenarios with `sessions` independent sessions, `iterations` rounds each. Returns per-scenario counts and timings, the collected
 * effects and the scenarios that were not available. A failed call is counted by status and step; it never aborts the run.
 */
async function runWriteSet({ clientFactory, ctx, scenarios, sessions, iterations, signal, now = () => Number(process.hrtime.bigint()) / 1e6 }) {
  const skipped = []; const usable = [];
  for (const s of scenarios) { const why = s.available ? s.available(ctx) : null; if (why) skipped.push({ id: s.id, reason: why }); else usable.push(s); }
  const stats = new Map(usable.map((s) => [s.id, { id: s.id, title: s.title, requests: 0, ok: 0, byStatus: {}, failedSteps: {}, svc: [] }]));
  const effects = [];
  async function session() {
    const client = await clientFactory();
    for (let k = 0; k < iterations && !(signal && signal.aborted); k++) {
      for (const s of usable) {
        const st = stats.get(s.id); const t0 = now(); let r;
        try { r = await s.run({ client, ctx, k }); } catch { r = { ok: false, status: 0, step: "exception" }; }
        st.requests++; st.byStatus[r.status] = (st.byStatus[r.status] || 0) + 1;
        if (r.ok) { st.ok++; st.svc.push(now() - t0); for (const e of r.effects || (r.effect ? [r.effect] : [])) effects.push(e); }
        else st.failedSteps[r.step] = (st.failedSteps[r.step] || 0) + 1;
      }
    }
  }
  await Promise.all(Array.from({ length: sessions }, session));
  return { stats: [...stats.values()], effects, skipped };
}

module.exports = { SCENARIOS, NOT_IMPLEMENTED, buildWriteContext, selectWrites, verifyEffects, runWriteSet };
