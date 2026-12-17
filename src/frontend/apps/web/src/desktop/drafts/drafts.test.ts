import { describe, expect, it } from "vitest";
import { InMemoryDraftStore, InvalidTransitionError, MAX_AUTOMATIC_ATTEMPTS, type DraftRecord, type DraftScope, isSendable, newDraft, nextToSync, onReconnect, pendingCount, transition } from "./index";

const A: DraftScope = { server: "https://s1", companyId: "c1", userId: "u1" };
const mk = (id: string, now = 1) => newDraft({ id, docType: "sales_invoice", input: { note: id }, now });
const syncing = (d: DraftRecord) => transition(d, { type: "start", now: 2 });

describe("InMemoryDraftStore", () => {
  it("scopes by server, company and user", async () => {
    const s = new InMemoryDraftStore();
    await s.put(A, mk("d1"));
    expect(await s.get({ ...A, userId: "u2" }, "d1")).toBeNull();
    expect(await s.get({ ...A, companyId: "c2" }, "d1")).toBeNull();
    expect(await s.get({ ...A, server: "https://s2" }, "d1")).toBeNull();
    expect((await s.list(A)).map((d) => d.id)).toEqual(["d1"]);
  });
  it("rejects an incomplete scope", async () => {
    await expect(new InMemoryDraftStore().list({ ...A, userId: "" })).rejects.toThrow("draft_scope_invalid");
  });
  it("lists oldest first and returns copies", async () => {
    const s = new InMemoryDraftStore();
    await s.put(A, mk("b", 5));
    await s.put(A, mk("a", 5));
    await s.put(A, mk("z", 1));
    const list = await s.list(A);
    expect(list.map((d) => d.id)).toEqual(["z", "a", "b"]);
    (list[0].input as { note: string }).note = "mutated";
    expect(((await s.get(A, "z"))!.input as { note: string }).note).toBe("z");
  });
  it("delete and wipe", async () => {
    const s = new InMemoryDraftStore();
    await s.put(A, mk("d1"));
    await s.put(A, mk("d2"));
    await s.delete(A, "d1");
    expect((await s.list(A)).length).toBe(1);
    await s.wipe(A);
    expect(await s.list(A)).toEqual([]);
  });
  it("wipes every other scope on user switch", async () => {
    const s = new InMemoryDraftStore();
    const B = { ...A, userId: "u2" };
    await s.put(A, mk("d1"));
    await s.put(B, mk("d2"));
    await s.wipeOthers(B);
    expect(await s.list(A)).toEqual([]);
    expect((await s.list(B)).length).toBe(1);
  });
});

describe("sync state machine", () => {
  it("accepted and replayed settle as done", () => {
    expect(transition(syncing(mk("a")), { type: "result", outcome: { kind: "accepted" }, now: 3 }).state).toBe("done");
    expect(transition(syncing(mk("a")), { type: "result", outcome: { kind: "replayed" }, now: 3 }).state).toBe("done");
  });
  it("conflict keeps the offline copy and the server revision", () => {
    const d = transition(syncing(mk("a")), { type: "result", outcome: { kind: "conflict", currentRevision: 7 }, now: 3 });
    expect(d).toMatchObject({ state: "conflict", lastCode: "draft_conflict", currentRevision: 7, input: { note: "a" } });
  });
  it("needs_review carries the code; an edit returns to pending", () => {
    const r = transition(syncing(mk("a")), { type: "result", outcome: { kind: "needs_review", code: "draft_needs_review" }, now: 3 });
    expect(r).toMatchObject({ state: "needs_review", lastCode: "draft_needs_review" });
    const e = transition(r, { type: "edit", input: { note: "fixed" }, now: 4 });
    expect(e).toMatchObject({ state: "pending", lastCode: null, attempts: 0, input: { note: "fixed" } });
  });
  it("license read only keeps the draft editable and not retried automatically", () => {
    const d = transition(syncing(mk("a")), { type: "result", outcome: { kind: "license_read_only" }, now: 3 });
    expect(d).toMatchObject({ state: "pending", lastCode: "draft_license_read_only", approvalBlocked: true });
    expect(isSendable(d)).toBe(false);
    expect(transition(d, { type: "edit", input: 1, now: 4 }).state).toBe("pending");
  });
  it("transient failures count attempts and park after the limit", () => {
    let d = mk("a");
    for (let i = 0; i < MAX_AUTOMATIC_ATTEMPTS; i++) {
      expect(isSendable(d)).toBe(true);
      d = transition(syncing(d), { type: "result", outcome: { kind: "failed", code: null }, now: 3 });
    }
    expect(d.attempts).toBe(MAX_AUTOMATIC_ATTEMPTS);
    expect(isSendable(d)).toBe(false);
    expect(d.state).toBe("pending");
  });
  it("reconnect resets parked drafts and replays interrupted syncs", () => {
    let parked = mk("a");
    for (let i = 0; i < MAX_AUTOMATIC_ATTEMPTS; i++) parked = transition(syncing(parked), { type: "result", outcome: { kind: "failed", code: "net" }, now: 3 });
    expect(isSendable(onReconnect(parked, 9))).toBe(true);
    const inflight = syncing(mk("b"));
    expect(onReconnect(inflight, 9).state).toBe("pending");
    const conflict = transition(syncing(mk("c")), { type: "result", outcome: { kind: "conflict", currentRevision: 2 }, now: 3 });
    expect(onReconnect(conflict, 9)).toBe(conflict);
  });
  it("replay of the same draft keeps its id (idempotency key)", () => {
    const d = mk("key-1");
    const again = transition(transition(syncing(d), { type: "interrupted", now: 3 }), { type: "start", now: 4 });
    expect(again.id).toBe("key-1");
  });
  it("rejects invalid transitions; no approve or post event exists", () => {
    expect(() => transition(mk("a"), { type: "result", outcome: { kind: "accepted" }, now: 2 })).toThrow(InvalidTransitionError);
    expect(() => transition(syncing(mk("a")), { type: "start", now: 3 })).toThrow(InvalidTransitionError);
    expect(() => transition(syncing(mk("a")), { type: "edit", input: 1, now: 3 })).toThrow(InvalidTransitionError);
    const done = transition(syncing(mk("a")), { type: "result", outcome: { kind: "accepted" }, now: 3 });
    expect(() => transition(done, { type: "edit", input: 1, now: 4 })).toThrow(InvalidTransitionError);
    expect(() => transition(done, { type: "start", now: 4 })).toThrow(InvalidTransitionError);
  });
  it("base revision and document id are set together", () => {
    expect(() => newDraft({ id: "x", docType: "t", input: 1, now: 1, documentId: "g", baseRevision: null })).toThrow("draft_base_invalid");
    expect(newDraft({ id: "x", docType: "t", input: 1, now: 1, documentId: "g", baseRevision: 3 }).baseRevision).toBe(3);
  });
  it("queue order is oldest first and pending count excludes done only", () => {
    const ds = [mk("b", 5), mk("a", 5), mk("c", 1), transition(syncing(mk("d", 0)), { type: "result", outcome: { kind: "accepted" }, now: 3 })];
    expect(nextToSync(ds)?.id).toBe("c");
    expect(pendingCount(ds)).toBe(3);
  });
});
