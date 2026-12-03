import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PREFERENCE_KEYS, PREFERENCE_OWNER_KEY, clearWorkspacePreferences, createMemoryPreferenceStore } from "./PreferenceStore";
import { createServerPreferenceStore, isValidServerPreference, serverPreferenceFor, type PreferenceTransport, type ServerPreference } from "./ServerPreferenceStore";

type Row = { value: unknown; revision: number };
const k = (key: string) => `${key}|`;
const err = (status?: number) => Object.assign(new Error(String(status)), status ? { status } : {});

/** An in-memory server with the revision rules of /me/preferences (If-Match "0" creates, stale -> 412). */
function fakeServer(initial: ServerPreference[] = []) {
  const rows = new Map<string, Row>(initial.map((r) => [k(r.key), { value: r.value, revision: r.revision }]));
  const calls: { op: string; key: string; revision?: number }[] = [];
  const fail: { list?: unknown } = {};
  const t: PreferenceTransport = {
    async list() { if (fail.list) throw fail.list; return [...rows].map(([id, r]) => ({ key: id.split("|")[0]!, screen: null, value: r.value, revision: r.revision, companyId: null })); },
    async get(key) { const r = rows.get(k(key)); return r ? { key, screen: null, value: r.value, revision: r.revision } : null; },
    async put(key, _screen, value, revision) {
      calls.push({ op: "put", key, revision });
      const cur = rows.get(k(key));
      if ((cur?.revision ?? 0) !== revision) throw err(412);
      rows.set(k(key), { value, revision: revision + 1 });
      return { key, screen: null, value, revision: revision + 1 };
    },
    async remove(key, _screen, revision) { const cur = rows.get(k(key)); if (!cur) throw err(404); if (cur.revision !== revision) throw err(412); rows.delete(k(key)); },
  };
  return { t, rows, fail, puts: () => calls.filter((c) => c.op === "put") };
}

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); });

const MAP = [["learning.mode", "learningMode"], ["learning.guided", "learningGuided"], ["learning.fieldHelp", "learningFieldHelp"], ["learning.firstVisit", "learningFirstVisit"]] as const;

describe("server preference store: the four learning choices (UI slice 6a, D-368)", () => {
  it("each choice has its own global server key (camelCase: the table CHECK allows no dot) and its own cache key", () => {
    expect(PREFERENCE_KEYS.learningMode).toBe("learning.mode");
    for (const [local, server] of MAP) expect(serverPreferenceFor(local)).toEqual([server, undefined]);
    expect(new Set(MAP.map((m) => m[1])).size).toBe(4);
    for (const [, server] of MAP) expect(server).toMatch(/^[a-z][A-Za-z0-9]{0,63}$/);
  });

  it("validates booleans only (same rule as the server registry)", () => {
    for (const [, server] of MAP) {
      for (const ok of [true, false]) expect(isValidServerPreference(server, ok)).toBe(true);
      for (const bad of ["true", 1, 0, null, undefined, {}, [], { enabled: true }]) expect(isValidServerPreference(server, bad), JSON.stringify(bad)).toBe(false);
    }
  });

  it("round trip: an explicit ON and an explicit OFF are both written; one choice never writes another", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set("learning.mode", true);
    store.set("learning.guided", false);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.get(k("learningMode"))!.value).toBe(true);
    expect(srv.rows.get(k("learningGuided"))!.value).toBe(false);
    expect(srv.rows.has(k("learningFieldHelp"))).toBe(false);
    expect(srv.rows.has(k("learningFirstVisit"))).toBe(false);
    expect(srv.puts()).toHaveLength(2);
  });

  it("loads the server values; a malformed value is ignored (OFF kept)", async () => {
    const srv = fakeServer([
      { key: "learningMode", screen: null, value: true, revision: 2 },
      { key: "learningGuided", screen: null, value: "yes", revision: 1 },
      { key: "learningFieldHelp", screen: null, value: false, revision: 1 },
    ]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get("learning.mode")).toBe(true);
    expect(store.get("learning.guided")).toBeUndefined();
    expect(store.get("learning.fieldHelp")).toBe(false);
    expect(store.get("learning.firstVisit")).toBeUndefined();
  });

  it("If-Match conflict: the row changed elsewhere is reloaded and the CURRENT local choice is applied on top", async () => {
    const srv = fakeServer([{ key: "learningMode", screen: null, value: false, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.rows.set(k("learningMode"), { value: false, revision: 4 });   // another device changed the row after the load
    store.set("learning.mode", true);
    await vi.advanceTimersByTimeAsync(500);
    expect(srv.rows.get(k("learningMode"))).toEqual({ value: true, revision: 5 });
    expect(srv.puts().some((p) => p.revision === 4)).toBe(true);
  });

  it("two users on one device: the second user never inherits or writes the first user's choices", async () => {
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    const a = fakeServer([{ key: "learningMode", screen: null, value: true, revision: 1 }, { key: "learningFirstVisit", screen: null, value: true, revision: 1 }]);
    await store.attach(a.t, "ua");
    expect(store.get("learning.mode")).toBe(true);
    store.detach();
    expect(store.get("learning.mode")).toBeUndefined();
    expect(store.get("learning.firstVisit")).toBeUndefined();
    const b = fakeServer();
    await store.attach(b.t, "ub");
    expect(store.get("learning.mode")).toBeUndefined();
    await vi.advanceTimersByTimeAsync(500);
    expect(b.puts()).toHaveLength(0);
  });

  it("another user's cache is wiped at the next attach even without a sign-out (shared device profile), and mounted consumers are told", async () => {
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "ua", "learning.mode": true, "learning.guided": true });
    const store = createServerPreferenceStore(local);
    const changed = vi.fn();
    store.subscribe!(changed);
    const b = fakeServer();
    await store.attach(b.t, "ub");
    expect(store.get("learning.mode")).toBeUndefined();
    expect(store.get("learning.guided")).toBeUndefined();
    expect(changed).toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(500);
    expect(b.puts()).toHaveLength(0);
  });

  it("offline restart: the same user's cached choices still answer while the server is unreachable (device-local behaviour)", async () => {
    const cache = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", "learning.mode": true, "learning.firstVisit": false });
    const restarted = createServerPreferenceStore(cache);
    const down = fakeServer();
    down.fail.list = err();
    await restarted.attach(down.t, "u1");
    expect(restarted.status).toBe("local");
    expect(restarted.get("learning.mode")).toBe(true);
    expect(restarted.get("learning.firstVisit")).toBe(false);
  });

  it("a choice that never reached the server (offline) is sent when the server is reachable again", async () => {
    const cache = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1" });
    const first = createServerPreferenceStore(cache);
    const down = fakeServer();
    down.fail.list = err();
    await first.attach(down.t, "u1");
    first.set("learning.mode", true);                    // device-local while offline: recorded as pending
    const later = createServerPreferenceStore(cache);    // restart, server back
    const up = fakeServer();
    await later.attach(up.t, "u1");
    await vi.advanceTimersByTimeAsync(500);
    expect(up.rows.get(k("learningMode"))!.value).toBe(true);
  });

  it("sign-out cleanup removes the cached choices from the device-local store", () => {
    const local = createMemoryPreferenceStore({ "learning.mode": true, "learning.guided": false, "learning.fieldHelp": true, "learning.firstVisit": true });
    clearWorkspacePreferences(local);
    expect(Object.keys(local.snapshot()).filter((x) => x.startsWith("learning."))).toEqual([]);
  });
});
