import { describe, expect, it } from "vitest";
import { createTauriDraftStore, DRAFT_STORE_COMMANDS, DraftStoreError, type TauriInvoke } from "./tauriDraftStore";
import { newDraft } from "./syncMachine";
import type { DraftScope } from "./types";

const A: DraftScope = { server: "https://s", companyId: "c", userId: "u" };
const B: DraftScope = { ...A, userId: "u2" };

/** In-memory model of the native commands (opaque bytes per scope + id), as the Rust side behaves. */
function fakeNative() {
  const data = new Map<string, Map<string, number[]>>();
  const calls: Array<{ command: string; args: Record<string, unknown> }> = [];
  const key = (s: { server: string; company: string; user: string }) => `${s.server}|${s.company}|${s.user}`;
  const invoke: TauriInvoke = async (command, args) => {
    calls.push({ command, args });
    const sc = args as unknown as { server: string; company: string; user: string };
    switch (command) {
      case DRAFT_STORE_COMMANDS.put: { const m = data.get(key(sc)) ?? new Map(); m.set(args.id as string, args.data as number[]); data.set(key(sc), m); return; }
      case DRAFT_STORE_COMMANDS.get: { const v = data.get(key(sc))?.get(args.id as string); if (!v) throw "NotFound"; return v; }
      case DRAFT_STORE_COMMANDS.list: return [...(data.get(key(sc))?.keys() ?? [])].sort();
      case DRAFT_STORE_COMMANDS.delete: data.get(key(sc))?.delete(args.id as string); return;
      case DRAFT_STORE_COMMANDS.wipe: data.delete(key(sc)); return;
      case DRAFT_STORE_COMMANDS.wipeOthers: { const keep = key(sc); for (const k of [...data.keys()]) if (k !== keep) data.delete(k); return; }
      default: throw new Error("unknown command");
    }
  };
  return { invoke, calls, data };
}

describe("createTauriDraftStore", () => {
  it("round-trips a record as UTF-8 JSON bytes with the native Scope field names", async () => {
    const n = fakeNative();
    const s = createTauriDraftStore({ invoke: n.invoke });
    const d = newDraft({ id: "d1", docType: "purchase_order", input: { note: "مرحبا" }, now: 5 });
    await s.put(A, d);
    expect(n.calls[0].args).toMatchObject({ server: "https://s", company: "c", user: "u", id: "d1", done: false });
    expect(n.calls[0].args).not.toHaveProperty("scope");
    expect(await s.get(A, "d1")).toEqual(d);
    expect(await s.get(A, "missing")).toBeNull();
  });
  it("flags a done draft so the native side can purge it after retention", async () => {
    const n = fakeNative();
    const s = createTauriDraftStore({ invoke: n.invoke });
    await s.put(A, { ...newDraft({ id: "d1", docType: "purchase_order", input: {}, now: 5 }), state: "done" });
    expect(n.calls[0].args.done).toBe(true);
  });
  it("lists oldest first, scoped", async () => {
    const s = createTauriDraftStore({ invoke: fakeNative().invoke });
    await s.put(A, newDraft({ id: "b", docType: "t", input: {}, now: 2 }));
    await s.put(A, newDraft({ id: "a", docType: "t", input: {}, now: 3 }));
    await s.put(B, newDraft({ id: "z", docType: "t", input: {}, now: 1 }));
    expect((await s.list(A)).map((d) => d.id)).toEqual(["b", "a"]);
    expect((await s.list(B)).map((d) => d.id)).toEqual(["z"]);
  });
  it("delete, wipe, wipeOthers", async () => {
    const s = createTauriDraftStore({ invoke: fakeNative().invoke });
    await s.put(A, newDraft({ id: "a", docType: "t", input: {}, now: 1 }));
    await s.put(A, newDraft({ id: "b", docType: "t", input: {}, now: 1 }));
    await s.put(B, newDraft({ id: "c", docType: "t", input: {}, now: 1 }));
    await s.delete(A, "a");
    expect((await s.list(A)).map((d) => d.id)).toEqual(["b"]);
    await s.wipeOthers(A);
    expect(await s.list(B)).toEqual([]);
    expect((await s.list(A)).length).toBe(1);
    await s.wipe(A);
    expect(await s.list(A)).toEqual([]);
  });
  it("refuses invalid scopes and ids before invoking", async () => {
    const n = fakeNative();
    const s = createTauriDraftStore({ invoke: n.invoke });
    await expect(s.list({ ...A, userId: "" })).rejects.toMatchObject({ code: "draft_scope_invalid" });
    for (const id of ["", "../x", "a/b", "x".repeat(65), "a b"]) await expect(s.get(A, id)).rejects.toMatchObject({ code: "draft_id_invalid" });
    expect(n.calls).toHaveLength(0);
  });
  it("native failures become draft_store_unavailable", async () => {
    const s = createTauriDraftStore({ invoke: async () => { throw "Storage"; } });
    await expect(s.put(A, newDraft({ id: "a", docType: "t", input: {}, now: 1 }))).rejects.toBeInstanceOf(DraftStoreError);
    await expect(s.wipe(A)).rejects.toMatchObject({ code: "draft_store_unavailable" });
  });
  it("a corrupt record is reported, skipped by list and left in place", async () => {
    const n = fakeNative();
    const seen: string[] = [];
    const s = createTauriDraftStore({ invoke: n.invoke, onCorrupt: (_s, id) => seen.push(id) });
    await s.put(A, newDraft({ id: "good", docType: "t", input: {}, now: 1 }));
    n.data.get("https://s|c|u")!.set("bad", Array.from(new TextEncoder().encode("{not json")));
    n.data.get("https://s|c|u")!.set("wrongid", Array.from(new TextEncoder().encode(JSON.stringify(newDraft({ id: "other", docType: "t", input: {}, now: 1 })))));
    expect((await s.list(A)).map((d) => d.id)).toEqual(["good"]);
    expect(seen.sort()).toEqual(["bad", "wrongid"]);
    expect(n.data.get("https://s|c|u")!.has("bad")).toBe(true);
    await expect(s.get(A, "bad")).rejects.toMatchObject({ code: "draft_record_corrupt" });
  });
});
