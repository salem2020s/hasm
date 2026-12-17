import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { DraftTransport, EligibleResult, PutResult, ValidateResult } from "./draftTransport";
import { InMemoryDraftStore } from "./fakeDraftStore";
import { createSyncEngine, type SyncEngine, type SyncEngineOptions } from "./syncEngine";
import { MAX_AUTOMATIC_ATTEMPTS, newDraft, transition } from "./syncMachine";
import type { DraftRecord, DraftScope, DraftStore } from "./types";

const A: DraftScope = { server: "https://s", companyId: "c", userId: "u1" };
const B: DraftScope = { server: "https://s", companyId: "c", userId: "u2" };

type PutStep = PutResult | Error | (() => Promise<PutResult>);

/** Scriptable fake of the server transport; honours the abort signal like fetch does. */
function fakeTransport() {
  const log: string[] = [];
  const putScripts = new Map<string, PutStep[]>();
  const validateScripts = new Map<string, ValidateResult[]>();
  let eligible: EligibleResult = { kind: "ok", types: [{ docType: "purchase_order", modes: [1, 2] }] };
  let active = 0;
  let maxActive = 0;
  const documents = new Map<string, number>(); // idempotency key -> number of documents created
  const raceAbort = <T>(p: Promise<T>, signal?: AbortSignal) => new Promise<T>((resolve, reject) => {
    if (signal?.aborted) return reject(new DOMException("aborted", "AbortError"));
    signal?.addEventListener("abort", () => reject(new DOMException("aborted", "AbortError")), { once: true });
    p.then(resolve, reject);
  });
  const transport: DraftTransport = {
    async eligibleTypes() { log.push("eligible"); return eligible; },
    async validate(d, signal) {
      log.push(`validate:${d.id}`);
      const next = validateScripts.get(d.id)?.shift();
      return raceAbort(Promise.resolve(next ?? ({ kind: "proceed", keyExists: false, replayOfDocumentId: null } as ValidateResult)), signal);
    },
    async put(d, signal) {
      log.push(`put:${d.id}`);
      active++;
      maxActive = Math.max(maxActive, active);
      try {
        const step = putScripts.get(d.id)?.shift();
        if (step instanceof Error) throw step;
        const res = typeof step === "function" ? await raceAbort(step(), signal) : step;
        if (res === undefined || res.kind === "accepted" || res.kind === "replayed") {
          const n = documents.get(d.id) ?? 0;
          if (n === 0) documents.set(d.id, 1); // server idempotency: the second request with the same key is a replay
          return res ?? (n === 0 ? { kind: "accepted" } : { kind: "replayed" });
        }
        return res;
      } finally {
        active--;
      }
    },
  };
  return {
    transport, log, documents,
    script: (id: string, ...steps: PutStep[]) => putScripts.set(id, steps),
    scriptValidate: (id: string, ...steps: ValidateResult[]) => validateScripts.set(id, steps),
    setEligible: (e: EligibleResult) => { eligible = e; },
    maxActive: () => maxActive,
    puts: (id?: string) => log.filter((l) => (id ? l === `put:${id}` : l.startsWith("put:"))).length,
  };
}

const deferred = <T>() => { let resolve!: (v: T) => void; const promise = new Promise<T>((r) => { resolve = r; }); return { promise, resolve }; };
const draftIn = (id: string, now = 1, extra: Partial<Parameters<typeof newDraft>[0]> = {}) => newDraft({ id, docType: "purchase_order", input: { note: id }, now, ...extra });
const fail500: PutResult = { kind: "failed", code: "http_500" };
const flush = () => vi.advanceTimersByTimeAsync(0);

let store: InMemoryDraftStore;
let ft: ReturnType<typeof fakeTransport>;
const engines: SyncEngine[] = [];
const make = (over: Partial<SyncEngineOptions> = {}) => {
  const e = createSyncEngine({ store, transport: ft.transport, scope: A, backoff: { baseMs: 1000, maxMs: 8000 }, ...over });
  engines.push(e);
  return e;
};
const state = async (id: string, sc: DraftScope = A) => (await store.get(sc, id))!;

beforeEach(() => {
  vi.useFakeTimers();
  store = new InMemoryDraftStore();
  ft = fakeTransport();
});
afterEach(async () => {
  for (const e of engines.splice(0)) await e.dispose();
  vi.useRealTimers();
});

describe("happy path and contract order", () => {
  it("validates then puts, ends done, asks eligibility once per pass", async () => {
    const e = make();
    await e.enqueue({ id: "d1", docType: "purchase_order", input: { note: "x" } });
    await e.drain();
    expect(ft.log.slice(0, 3)).toEqual(["eligible", "validate:d1", "put:d1"]); // enqueue already triggered a pass, the explicit drain only adds a no-op rerun
    expect(ft.puts("d1")).toBe(1);
    expect((await state("d1")).state).toBe("done");
  });
  it("validateFirst=false skips the dry run", async () => {
    const e = make({ validateFirst: false });
    await e.enqueue({ id: "d1", docType: "purchase_order", input: {} });
    await e.drain();
    expect(ft.log.slice(0, 2)).toEqual(["eligible", "put:d1"]);
    expect(ft.log.some((l) => l.startsWith("validate"))).toBe(false);
  });
  it("sends oldest first", async () => {
    await store.put(A, draftIn("late", 5));
    await store.put(A, draftIn("early", 1));
    await make().drain();
    expect(ft.log.filter((l) => l.startsWith("put:"))).toEqual(["put:early", "put:late"]);
  });
  it("a dry-run refusal is applied and the put is never sent", async () => {
    ft.scriptValidate("d1", { kind: "stop", outcome: { kind: "conflict", currentRevision: 9 } });
    await store.put(A, draftIn("d1", 1, { documentId: "doc", baseRevision: 3 }));
    await make().drain();
    expect(ft.puts()).toBe(0);
    expect(await state("d1")).toMatchObject({ state: "conflict", currentRevision: 9, maybeDelivered: false });
  });
  it("needs_review from the put is kept for the user and not retried", async () => {
    ft.script("d1", { kind: "needs_review", code: "invalid_request" });
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    await vi.advanceTimersByTimeAsync(10 * 60_000);
    expect(ft.puts("d1")).toBe(1);
    expect(await state("d1")).toMatchObject({ state: "needs_review", lastCode: "invalid_request" });
  });
  it("key_reused is never retried automatically", async () => {
    ft.script("d1", { kind: "key_reused" });
    await store.put(A, draftIn("d1"));
    await make().drain();
    await vi.advanceTimersByTimeAsync(600_000);
    expect(ft.puts("d1")).toBe(1);
    expect(await state("d1")).toMatchObject({ state: "needs_review", lastCode: "idempotency_key_reused", maybeDelivered: true });
  });
});

describe("eligibility is decided by the server", () => {
  it("a type missing from the server list goes to needs_review without a request", async () => {
    await store.put(A, newDraft({ id: "d1", docType: "sales_invoice", input: {}, now: 1 }));
    await make().drain();
    expect(ft.puts() + ft.log.filter((l) => l.startsWith("validate")).length).toBe(0);
    expect(await state("d1")).toMatchObject({ state: "needs_review", lastCode: "draft_type_not_eligible" });
  });
  it("an unavailable list does not filter (the dry run decides)", async () => {
    ft.setEligible({ kind: "unavailable", code: "http_500" });
    await store.put(A, newDraft({ id: "d1", docType: "sales_invoice", input: {}, now: 1 }));
    await make().drain();
    expect((await state("d1")).state).toBe("done");
  });
});

describe("idempotent replay never double-submits", () => {
  it("a lost response (network failure) is resent with the same key and the server replays", async () => {
    ft.script("d1", { kind: "failed", code: "network" });
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    expect(await state("d1")).toMatchObject({ state: "pending", attempts: 1, maybeDelivered: true });
    await vi.advanceTimersByTimeAsync(1000);
    expect(ft.puts("d1")).toBe(2);
    expect((await state("d1")).state).toBe("done");
    expect(ft.documents.get("d1")).toBe(1);
  });
  it("a done draft is never sent again, even after reconnects and drains", async () => {
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    e.notifyReconnect();
    await e.drain();
    await e.drain();
    expect(ft.puts("d1")).toBe(1);
  });
  it("a crash while syncing is recovered by start() and replayed under the same key", async () => {
    const stuck = transition(draftIn("d1"), { type: "start", now: 2 });
    await store.put(A, stuck);
    await make().start();
    expect(ft.puts("d1")).toBe(1);
    expect((await state("d1")).state).toBe("done");
  });
  it("a store write failure after the server accepted leaves syncing; reconnect recovers and the server replays", async () => {
    const real = store;
    let failNext = false;
    const flaky: DraftStore = {
      put: async (s, d) => { if (failNext && d.state === "done") { failNext = false; throw new Error("disk full"); } return real.put(s, d); },
      get: (s, i) => real.get(s, i), list: (s) => real.list(s), delete: (s, i) => real.delete(s, i), wipe: (s) => real.wipe(s), wipeOthers: (s) => real.wipeOthers(s),
    };
    store = flaky as InMemoryDraftStore;
    await real.put(A, draftIn("d1"));
    failNext = true;
    const errors: unknown[] = [];
    const e = make({ onError: (x) => errors.push(x) });
    await e.drain();
    expect(errors).toHaveLength(1);
    expect((await real.get(A, "d1"))!.state).toBe("syncing");
    e.notifyReconnect();
    await e.drain();
    expect(ft.puts("d1")).toBe(2);
    expect(ft.documents.get("d1")).toBe(1);
    expect((await real.get(A, "d1"))!.state).toBe("done");
  });
});

describe("retry with bounded backoff and parking", () => {
  it("doubles the delay, caps it and parks after MAX_AUTOMATIC_ATTEMPTS", async () => {
    ft.script("d1", fail500, fail500, fail500, fail500, fail500, fail500, fail500);
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    expect(ft.puts("d1")).toBe(1);
    // attempt delays: 1000, 2000, 4000, 8000 (cap); no early retry
    for (const [wait, total] of [[999, 1], [1, 2], [1999, 2], [1, 3], [3999, 3], [1, 4], [7999, 4], [1, 5]] as const) {
      await vi.advanceTimersByTimeAsync(wait);
      expect(ft.puts("d1")).toBe(total);
    }
    expect(MAX_AUTOMATIC_ATTEMPTS).toBe(5);
    expect(await state("d1")).toMatchObject({ state: "pending", attempts: 5 });
    await vi.advanceTimersByTimeAsync(24 * 3600_000);
    expect(ft.puts("d1")).toBe(5); // parked: never auto retried
    expect(vi.getTimerCount()).toBe(0);
  });
  it("jitter is applied to the capped delay", async () => {
    ft.script("d1", fail500);
    await store.put(A, draftIn("d1"));
    await make({ backoff: { baseMs: 1000, maxMs: 8000, jitter: (ms) => ms / 2 } }).drain();
    await vi.advanceTimersByTimeAsync(499);
    expect(ft.puts("d1")).toBe(1);
    await vi.advanceTimersByTimeAsync(1);
    expect(ft.puts("d1")).toBe(2);
  });
  it("a draft waiting out its backoff does not block the next one", async () => {
    ft.script("a", fail500);
    await store.put(A, draftIn("a", 1));
    await store.put(A, draftIn("b", 2));
    await make().drain();
    expect(ft.puts("a")).toBe(1);
    expect(ft.puts("b")).toBe(1);
    expect((await state("b")).state).toBe("done");
  });
  it("a network failure stops the pass (no hammering of the other drafts) and retries by timer", async () => {
    ft.script("a", { kind: "failed", code: "network" });
    await store.put(A, draftIn("a", 1));
    await store.put(A, draftIn("b", 2));
    await make().drain();
    expect(ft.puts("b")).toBe(0);
    await vi.advanceTimersByTimeAsync(1000);
    expect((await state("a")).state).toBe("done");
    expect((await state("b")).state).toBe("done");
  });
  it("a parked draft gets a new budget on reconnect, on resume and on a user edit only", async () => {
    await store.put(A, { ...draftIn("p"), attempts: MAX_AUTOMATIC_ATTEMPTS, lastCode: "http_500" });
    const e = make();
    await e.drain();
    expect(ft.puts("p")).toBe(0);
    e.notifyReconnect();
    await e.drain();
    expect(ft.puts("p")).toBe(1);
    await store.put(A, { ...draftIn("q"), attempts: MAX_AUTOMATIC_ATTEMPTS });
    await e.resume("q");
    expect(ft.puts("q")).toBe(1);
    await store.put(A, { ...draftIn("r"), attempts: MAX_AUTOMATIC_ATTEMPTS });
    await e.edit("r", { note: "fixed" });
    await e.drain();
    expect(ft.puts("r")).toBe(1);
  });
  it("draft_license_read_only (dry run) parks the draft flagged, no retry loop, reconnect asks the server again", async () => {
    ft.scriptValidate("d1", { kind: "stop", outcome: { kind: "license_read_only" } });
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    expect(await state("d1")).toMatchObject({ state: "pending", approvalBlocked: true, attempts: MAX_AUTOMATIC_ATTEMPTS });
    await vi.advanceTimersByTimeAsync(3600_000);
    expect(ft.puts()).toBe(0);
    e.notifyReconnect();
    await e.drain();
    expect((await state("d1")).state).toBe("done");
  });
});

describe("licence read-only on the write path (D-577, Q-L43)", () => {
  it("a read-only refusal of the real write keeps the draft pending and flagged, sends nothing in a loop, never discards it, and the server decides again after a reconnect", async () => {
    ft.script("w1", { kind: "license_read_only" });
    await store.put(A, draftIn("w1"));
    const e = make({ validateFirst: false });
    await e.drain();
    expect(await state("w1")).toMatchObject({ state: "pending", lastCode: "draft_license_read_only", approvalBlocked: true, attempts: MAX_AUTOMATIC_ATTEMPTS });
    expect(ft.puts("w1")).toBe(1);
    await vi.advanceTimersByTimeAsync(3600_000);
    expect(ft.puts("w1")).toBe(1);                       // no retry loop
    expect((await store.list(A)).map((d) => d.id)).toContain("w1");   // preserved
    e.notifyReconnect();
    await e.drain();
    expect((await state("w1")).state).toBe("done");     // the licence recovered: the same draft is delivered
  });
});

describe("session problems", () => {
  it("401 stops the queue without consuming an attempt or arming a timer; reconnect resumes", async () => {
    ft.script("a", { kind: "auth_required", code: "unauthorized" });
    await store.put(A, draftIn("a", 1));
    await store.put(A, draftIn("b", 2));
    const seen: string[] = [];
    const e = make({ onAuthRequired: (c) => seen.push(c) });
    await e.drain();
    expect(seen).toEqual(["unauthorized"]);
    expect(await state("a")).toMatchObject({ state: "pending", attempts: 0 });
    expect(ft.puts("b")).toBe(0);
    expect(vi.getTimerCount()).toBe(0);
    e.notifyReconnect();
    await e.drain();
    expect((await state("a")).state).toBe("done");
    expect((await state("b")).state).toBe("done");
  });
  it("an auth refusal of the eligibility call stops the pass before any draft starts", async () => {
    ft.setEligible({ kind: "auth_required", code: "company_not_selected" });
    await store.put(A, draftIn("a"));
    const seen: string[] = [];
    await make({ onAuthRequired: (c) => seen.push(c) }).drain();
    expect(seen).toEqual(["company_not_selected"]);
    expect((await state("a")).state).toBe("pending");
  });
});

describe("races", () => {
  it("single flight: concurrent triggers never overlap and send each draft once", async () => {
    const gate = deferred<PutResult>();
    ft.script("a", () => gate.promise);
    await store.put(A, draftIn("a", 1));
    await store.put(A, draftIn("b", 2));
    const e = make();
    const p1 = e.drain();
    const p2 = e.drain();
    e.notifyReconnect();
    await flush();
    expect(ft.puts()).toBe(1);
    gate.resolve({ kind: "accepted" });
    await Promise.all([p1, p2]);
    expect(ft.maxActive()).toBe(1);
    expect(ft.puts("a")).toBe(1);
    expect(ft.puts("b")).toBe(1);
  });
  it("a reconnect during an in-flight sync leaves that draft alone and is applied after it settles", async () => {
    const gate = deferred<PutResult>();
    ft.script("a", () => gate.promise, { kind: "accepted" });
    await store.put(A, draftIn("a", 1));
    const e = make();
    const p = e.drain();
    await flush();
    expect((await state("a")).state).toBe("syncing");
    e.notifyReconnect();
    await flush();
    expect((await state("a")).state).toBe("syncing"); // untouched
    expect(ft.puts("a")).toBe(1);
    gate.resolve(fail500);
    await p;
    // the rerun applied the reconnect (attempt budget reset, no backoff wait) and retried at once
    expect(ft.puts("a")).toBe(2);
    expect((await state("a")).state).toBe("done");
    expect(ft.maxActive()).toBe(1);
  });
  it("an edit of a draft in flight is refused; the sync result is not lost", async () => {
    const gate = deferred<PutResult>();
    ft.script("a", () => gate.promise);
    await store.put(A, draftIn("a"));
    const e = make();
    const p = e.drain();
    await flush();
    await expect(e.edit("a", { note: "late" })).rejects.toThrow("draft_transition_invalid");
    await expect(e.discard("a")).rejects.toThrow("draft_not_discardable");
    gate.resolve({ kind: "accepted" });
    await p;
    expect((await state("a")).state).toBe("done");
  });
  it("enqueue never overwrites an existing id", async () => {
    await store.put(A, draftIn("a"));
    await expect(make().enqueue({ id: "a", docType: "purchase_order", input: {} })).rejects.toThrow("draft_id_exists");
  });
});

describe("user switch, logout, dispose", () => {
  it("switchScope aborts the in-flight request, settles it as pending and (on explicit request) wipes every other scope", async () => {
    const never = deferred<PutResult>();
    ft.script("a", () => never.promise);
    await store.put(A, draftIn("a"));
    await store.put(B, draftIn("b-old"));
    const e = make();
    void e.drain();
    await flush();
    expect((await state("a")).state).toBe("syncing");
    await e.switchScope(B, { wipeOthers: true });
    expect(await store.list(A)).toEqual([]); // wiped on request
    expect((await store.list(B)).map((d) => d.id)).toEqual(["b-old"]);
    expect(ft.maxActive()).toBeLessThanOrEqual(1);
    await e.drain(); // now operates on B
    expect((await store.get(B, "b-old"))!.state).toBe("done");
    expect(await store.get(A, "a")).toBeNull();
  });
  it("a late result of the old scope is never written into the new scope", async () => {
    const gate = deferred<PutResult>();
    ft.script("a", () => gate.promise);
    await store.put(A, draftIn("a"));
    const e = make();
    void e.drain();
    await flush();
    const sw = e.switchScope(B, { wipeOthers: true });
    gate.resolve({ kind: "accepted" }); // the transport ignores abort here: still must not leak
    await sw;
    expect(await store.list(B)).toEqual([]);
    expect(await store.list(A)).toEqual([]);
  });
  it("switchScope rejects an invalid scope", async () => {
    await expect(make().switchScope({ ...B, userId: "" })).rejects.toThrow("draft_scope_invalid");
  });
  it("logout with an explicit wipe request removes the scope and the engine then has none", async () => {
    await store.put(A, draftIn("a"));
    const e = make();
    await e.logout({ wipe: true });
    expect(await store.list(A)).toEqual([]);
    await expect(e.enqueue({ id: "x", docType: "purchase_order", input: {} })).rejects.toThrow("draft_engine_no_scope");
    await e.drain();
    expect(ft.puts()).toBe(0);
  });
  describe("BR-27-2: unsent drafts are kept by default (decided Q2, SRS 19 rule 6)", () => {
    it("logout keeps the active scope's drafts and the engine has no scope afterwards", async () => {
      await store.put(A, draftIn("a"));
      const e = make();
      await e.logout();
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);
      await expect(e.enqueue({ id: "x", docType: "purchase_order", input: {} })).rejects.toThrow("draft_engine_no_scope");
      await e.drain();
      expect(ft.puts()).toBe(0);
    });
    it("an explicit false is also a keep", async () => {
      await store.put(A, draftIn("a"));
      await store.put(B, draftIn("b"));
      const e = make();
      await e.switchScope(B, { wipeOthers: false });
      await e.logout({ wipe: false });
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);
      expect((await store.list(B)).map((d) => d.id)).toEqual(["b"]);
    });
    it("a different user after logout sees none of them and cannot reach them through the engine", async () => {
      await store.put(A, draftIn("a"));
      const e = make();
      await e.logout();
      await e.switchScope(B);
      expect(await store.list(B)).toEqual([]);
      await e.drain();
      expect(ft.puts()).toBe(0);                       // user B's pass never sends user A's draft
      await expect(e.discard("a")).resolves.toBeUndefined();
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);   // B could not delete it either
    });
    it("a different company of the same user is a different scope", async () => {
      const A2: DraftScope = { ...A, companyId: "c2" };
      await store.put(A, draftIn("a"));
      const e = make();
      await e.switchScope(A2);
      expect(await store.list(A2)).toEqual([]);
      await e.drain();
      expect(ft.puts()).toBe(0);
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);
    });
    it("switchScope keeps every other scope by default", async () => {
      await store.put(A, draftIn("a"));
      await store.put(B, draftIn("b"));
      const e = make();
      await e.switchScope(B);
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);
      expect((await store.list(B)).map((d) => d.id)).toEqual(["b"]);
    });
    it("the same user returning gets the same drafts back and they are sent in that scope", async () => {
      await store.put(A, draftIn("a"));
      const e = make();
      await e.logout();
      await e.switchScope(A);
      expect((await store.list(A)).map((d) => d.id)).toEqual(["a"]);
      await e.drain();
      expect((await store.get(A, "a"))!.state).toBe("done");
      expect(ft.puts("a")).toBe(1);
    });
    it("wipe and wipeOthers are only ever reached through an explicit request (store spy)", async () => {
      const calls: string[] = [];
      const spy: DraftStore = { put: (s, d) => store.put(s, d), get: (s, i) => store.get(s, i), list: (s) => store.list(s), delete: (s, i) => store.delete(s, i),
        wipe: async (s) => { calls.push("wipe"); return store.wipe(s); }, wipeOthers: async (s) => { calls.push("wipeOthers"); return store.wipeOthers(s); } };
      await store.put(A, draftIn("a"));
      const e = createSyncEngine({ store: spy, transport: ft.transport, scope: A });
      await e.switchScope(B);
      await e.logout();
      expect(calls).toEqual([]);
      await e.switchScope(A);
      await e.logout({ wipe: true });
      expect(calls).toEqual(["wipe"]);
      await e.switchScope(B, { wipeOthers: true });
      expect(calls).toEqual(["wipe", "wipeOthers"]);
    });
    it("a corrupted store never makes logout or switchScope destroy anything, and the failure is reported, not hidden", async () => {
      const boom = async () => { throw new Error("draft_store_corrupt"); };
      const corrupt: DraftStore = { put: boom, get: boom, list: boom, delete: boom, wipe: vi.fn(boom), wipeOthers: vi.fn(boom) };
      const errors: unknown[] = [];
      const e = createSyncEngine({ store: corrupt, transport: ft.transport, scope: A, onError: (x) => errors.push(x) });
      await expect(e.logout()).resolves.toBeUndefined();
      await expect(e.switchScope(A)).resolves.toBeUndefined();
      expect(corrupt.wipe).not.toHaveBeenCalled();
      expect(corrupt.wipeOthers).not.toHaveBeenCalled();
      await e.drain();                                  // the returning user's pass hits the corrupt store
      expect(errors.length).toBeGreaterThan(0);
      expect(corrupt.wipe).not.toHaveBeenCalled();      // a read failure is never answered by deleting
      expect(ft.puts()).toBe(0);
    });
  });
  it("dispose cancels timers and the in-flight request and leaves nothing armed", async () => {
    ft.script("a", fail500);
    await store.put(A, draftIn("a"));
    const e = make();
    await e.drain();
    expect(vi.getTimerCount()).toBe(1);
    await e.dispose();
    expect(vi.getTimerCount()).toBe(0);
    await vi.advanceTimersByTimeAsync(60_000);
    expect(ft.puts("a")).toBe(1);
    await expect(e.enqueue({ id: "z", docType: "purchase_order", input: {} })).rejects.toThrow("draft_engine_disposed");
  });
  it("dispose during an in-flight request aborts it and returns the draft to pending", async () => {
    const never = deferred<PutResult>();
    ft.script("a", () => never.promise);
    await store.put(A, draftIn("a"));
    const e = make();
    void e.drain();
    await flush();
    await e.dispose();
    expect(await state("a")).toMatchObject({ state: "pending", attempts: 0 });
    expect(vi.getTimerCount()).toBe(0);
  });
});

describe("Q-C14 follow-ups L-4 and L-5", () => {
  const conflict = (id: string): DraftRecord => ({ ...draftIn(id, 1, { documentId: "doc", baseRevision: 3 }), state: "conflict", lastCode: "draft_conflict", currentRevision: 8 });
  it("L-5: editing a conflict that can be rebased needs an explicit choice", async () => {
    await store.put(A, conflict("c"));
    ft.scriptValidate("c", { kind: "stop", outcome: { kind: "failed", code: "hold" } });
    const e = make({ validateFirst: false });
    await expect(e.edit("c", { note: "n" })).rejects.toThrow("draft_rebase_required");
    expect(await state("c")).toMatchObject({ state: "conflict", currentRevision: 8 });
    const out = await e.edit("c", { note: "n" }, { rebaseFirst: true });
    expect(out).toMatchObject({ baseRevision: 8, documentId: "doc" });
    await e.drain();
    expect((await state("c")).state).toBe("done");
  });
  it("L-5: forgetServerRevision drops the revision knowingly", async () => {
    await store.put(A, conflict("c"));
    const out = await make({ validateFirst: false }).edit("c", { note: "n" }, { forgetServerRevision: true });
    expect(out).toMatchObject({ baseRevision: 3, currentRevision: null });
  });
  it("L-4: fork of a server-draft edit reports that the server link is dropped", async () => {
    await store.put(A, conflict("c"));
    const e = make({ validateFirst: false });
    const r = await e.fork("c", "c2");
    expect(r.serverBaseDropped).toBe(true);
    expect(r.draft).toMatchObject({ id: "c2", documentId: null, baseRevision: null, state: "pending" });
    await store.put(A, { ...conflict("n"), documentId: null, baseRevision: null, currentRevision: null });
    expect((await e.fork("n", "n2")).serverBaseDropped).toBe(false);
  });
  it("fork refuses an existing id", async () => {
    await store.put(A, conflict("c"));
    await store.put(A, draftIn("c2"));
    await expect(make().fork("c", "c2")).rejects.toThrow("draft_id_exists");
  });
});

describe("Q-L25 pins (Q-L10 Lows, Q-C14 L-5)", () => {
  it("the backoff cap binds: with a 3000 ms cap the delays are 1000, 2000, 3000, 3000 (a mutant that widens the cap fails)", async () => {
    ft.script("d1", fail500, fail500, fail500, fail500, fail500);
    await store.put(A, draftIn("d1"));
    await make({ backoff: { baseMs: 1000, maxMs: 3000 } }).drain();
    expect(ft.puts("d1")).toBe(1);
    for (const [wait, total] of [[999, 1], [1, 2], [1999, 2], [1, 3], [2999, 3], [1, 4], [2999, 4], [1, 5]] as const) {
      await vi.advanceTimersByTimeAsync(wait);
      expect(ft.puts("d1")).toBe(total);
    }
  });
  it("a network failure of the DRY RUN counts an attempt, sends no put and conservatively keeps maybeDelivered=true (pinned decision)", async () => {
    ft.scriptValidate("d1", { kind: "stop", outcome: { kind: "failed", code: "network" } });
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    expect(ft.puts("d1")).toBe(0);
    expect(await state("d1")).toMatchObject({ state: "pending", attempts: 1, lastCode: "network", maybeDelivered: true });
    // the payload is frozen under its key although nothing was sent: only fork continues with other content
    await expect(e.edit("d1", { note: "x" })).rejects.toThrow("draft_transition_invalid");
    expect((await e.fork("d1", "d1b")).draft).toMatchObject({ id: "d1b", maybeDelivered: false, state: "pending" });
  });
  it("a failed result after start keeps maybeDelivered (fork only): the edit is refused, the retry replays under the same key", async () => {
    ft.script("d1", fail500);
    await store.put(A, draftIn("d1"));
    const e = make();
    await e.drain();
    expect(await state("d1")).toMatchObject({ state: "pending", attempts: 1, maybeDelivered: true });
    await expect(e.edit("d1", { note: "changed" })).rejects.toThrow("draft_transition_invalid");
    expect((await state("d1")).input).toEqual({ note: "d1" });
  });
});
