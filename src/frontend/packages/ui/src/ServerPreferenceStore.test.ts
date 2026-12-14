import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PREFERENCE_KEYS, PREFERENCE_OWNER_KEY, clearWorkspacePreferences, createMemoryPreferenceStore } from "./PreferenceStore";
import { createServerPreferenceStore, isValidServerPreference, serverPreferenceFor, type PreferenceTransport, type ServerPreference } from "./ServerPreferenceStore";

type Row = { value: unknown; revision: number };
const k = (key: string, screen?: string) => `${key}|${screen ?? ""}`;

/** An in-memory server with the revision rules of /me/preferences (If-Match "0" creates, stale -> 412). */
function fakeServer(initial: ServerPreference[] = []) {
  const rows = new Map<string, Row>(initial.map((r) => [k(r.key, r.screen ?? undefined), { value: r.value, revision: r.revision }]));
  const calls: { op: string; key: string; screen?: string; value?: unknown; revision?: number }[] = [];
  const fail: { list?: unknown; put?: unknown[] } = { put: [] };
  const err = (status: number) => Object.assign(new Error(String(status)), { status });
  const t: PreferenceTransport = {
    async list() { calls.push({ op: "list", key: "" }); if (fail.list) throw fail.list; return [...rows].map(([id, r]) => { const [key, screen] = id.split("|"); return { key: key!, screen: screen || null, value: r.value, revision: r.revision, companyId: null }; }); },
    async get(key, screen) { calls.push({ op: "get", key, screen }); const r = rows.get(k(key, screen)); return r ? { key, screen: screen ?? null, value: r.value, revision: r.revision } : null; },
    async put(key, screen, value, revision) {
      calls.push({ op: "put", key, screen, value, revision });
      const f = fail.put!.shift(); if (f) throw f;
      const cur = rows.get(k(key, screen));
      if ((cur?.revision ?? 0) !== revision) throw err(412);
      const next = { value, revision: revision + 1 }; rows.set(k(key, screen), next);
      return { key, screen: screen ?? null, value, revision: next.revision };
    },
    async remove(key, screen, revision) {
      calls.push({ op: "delete", key, screen, revision });
      const cur = rows.get(k(key, screen)); if (!cur) throw err(404); if (cur.revision !== revision) throw err(412);
      rows.delete(k(key, screen));
    },
  };
  return { t, rows, calls, fail, err, puts: () => calls.filter((c) => c.op === "put"), deletes: () => calls.filter((c) => c.op === "delete") };
}

const FOCUS = PREFERENCE_KEYS.workspaceFocus;
const LAYOUT = PREFERENCE_KEYS.workspaceLayout;
const layoutWithStatus = (visible: boolean) => ({ secondary: { visible: false, collapsed: false, size: 320 }, bottom: { visible: false, collapsed: false, size: 200 }, status: { visible, collapsed: false, size: 0 } });

beforeEach(() => { vi.useFakeTimers(); });
afterEach(() => { vi.useRealTimers(); });

it("keeps local presentation choices for the same user without inheriting or syncing them", async () => {
  const local = createMemoryPreferenceStore();
  const server = fakeServer();
  const store = createServerPreferenceStore(local);
  const display = { density: "comfortable", textSize: "large" };
  const tabs = { cheques: "due_soon" };
  await store.attach(server.t, "first");
  store.set(PREFERENCE_KEYS.workspaceDisplay, display);
  store.set(PREFERENCE_KEYS.reportTabs, tabs);
  store.detach();
  expect(store.get(PREFERENCE_KEYS.workspaceDisplay)).toBeUndefined();
  expect(store.get(PREFERENCE_KEYS.reportTabs)).toBeUndefined();

  await store.attach(server.t, "second");
  expect(store.get(PREFERENCE_KEYS.workspaceDisplay)).toBeUndefined();
  expect(store.get(PREFERENCE_KEYS.reportTabs)).toBeUndefined();
  store.set(PREFERENCE_KEYS.reportTabs, { receivables: "ageing" });
  store.detach();

  const reloaded = createServerPreferenceStore(local);
  await reloaded.attach(server.t, "first");
  expect(reloaded.get(PREFERENCE_KEYS.workspaceDisplay)).toEqual(display);
  expect(reloaded.get(PREFERENCE_KEYS.reportTabs)).toEqual(tabs);
  expect(server.puts()).toEqual([]);
});

describe("server preference store: load", () => {
  it("applies the server values to the local cache, tells subscribers, and marks the owner", async () => {
    const srv = fakeServer([
      { key: "focusMode", screen: null, value: true, revision: 3 },
      { key: "statusBar", screen: null, value: { visible: true }, revision: 1 },
      { key: "language", screen: null, value: "en", revision: 2 },
      { key: "filters", screen: "journal.list", value: { values: { collapsed: true } }, revision: 1 },
      { key: "columns", screen: "coa", value: { order: ["type", "kind"], visible: ["kind"] }, revision: 1 },
    ]);
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    const changed = vi.fn(); store.subscribe!(changed);
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("synced");
    expect(store.get(FOCUS)).toBe(true);
    expect((store.get(LAYOUT) as { status: { visible: boolean } }).status.visible).toBe(true);
    expect(store.get(PREFERENCE_KEYS.language)).toBe("en");
    expect(store.get("view.filters.journal.list")).toBe(true);
    expect(store.get("view.columns.coa")).toEqual(["type"]);
    expect(local.get(PREFERENCE_OWNER_KEY)).toBe("u1");
    expect(changed).toHaveBeenCalledTimes(1);
    expect(srv.puts()).toHaveLength(0);   // nothing to import: no local values
  });

  it("ignores malformed server values and keeps the local choice", async () => {
    const srv = fakeServer([
      { key: "focusMode", screen: null, value: "yes", revision: 1 },
      { key: "language", screen: null, value: "fr", revision: 1 },
      { key: "columns", screen: "coa", value: { order: ["a b"], visible: [] }, revision: 1 },
      { key: "statusBar", screen: null, value: { visible: true, extra: 1 }, revision: 1 },
    ]);
    const local = createMemoryPreferenceStore({ [FOCUS]: true, "view.columns.coa": ["type"] });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    expect(store.get(FOCUS)).toBe(true);
    expect(store.get(PREFERENCE_KEYS.language)).toBeUndefined();
    expect(store.get("view.columns.coa")).toEqual(["type"]);
    expect(store.get(LAYOUT)).toBeUndefined();
  });

  it("a different user's cached values are wiped, not inherited or imported", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "other", [FOCUS]: true, "view.filters.ledger": true });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u2");
    expect(store.get(FOCUS)).toBeUndefined();
    expect(store.get("view.filters.ledger")).toBeUndefined();
    expect(srv.puts()).toHaveLength(0);
  });

  it("imports device-local values once when the server has none (revision 0), keeps the cache, and does not import again", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ [FOCUS]: true, [LAYOUT]: layoutWithStatus(true), "view.filters.ledger": true });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(10);
    expect(srv.puts().map((p) => [p.key, p.screen, p.revision])).toEqual(expect.arrayContaining([["focusMode", undefined, 0], ["statusBar", undefined, 0], ["filters", "ledger", 0]]));
    expect(srv.rows.get(k("filters", "ledger"))!.value).toEqual({ values: { collapsed: true } });
    expect(store.get(FOCUS)).toBe(true);
    const before = srv.puts().length;
    store.detach();
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(10);
    expect(srv.puts().length).toBe(before);   // the server has them now: nothing to import
  });

  it("imports a device-local hidden-columns choice when the screen announces its optional columns", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ "view.columns.coa": ["kind"] });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(10);
    expect(srv.puts()).toHaveLength(0);       // the optional columns are not known yet
    store.hintColumns!("coa", ["type", "kind"]);
    await vi.advanceTimersByTimeAsync(500);
    expect(srv.rows.get(k("columns", "coa"))!.value).toEqual({ order: ["type", "kind"], visible: ["type"] });
  });

  it("keeps a choice made while the load was still running and writes it with the loaded revision", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 4 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    const loading = store.attach(srv.t, "u1");
    store.remove(FOCUS);                      // the user turned Focus Mode off right after sign-in
    await loading;
    await vi.advanceTimersByTimeAsync(10);
    expect(store.get(FOCUS)).toBeUndefined();
    expect(srv.deletes()).toEqual([{ op: "delete", key: "focusMode", screen: undefined, revision: 4 }]);
    expect(srv.rows.has(k("focusMode"))).toBe(false);
  });
});

describe("server preference store: writes", () => {
  it("debounces per key: many changes, one request with the latest value", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set("view.filters.ledger", true);
    store.set("view.filters.ledger", false);
    store.set("view.filters.ledger", true);
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(399);
    expect(srv.puts()).toHaveLength(0);
    await vi.advanceTimersByTimeAsync(5);
    expect(srv.puts().map((p) => p.key).sort()).toEqual(["filters", "focusMode"]);
    expect(srv.rows.get(k("filters", "ledger"))!.value).toEqual({ values: { collapsed: true } });
  });

  it("sends nothing before a user is attached, and nothing for device-local keys", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(1000);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    store.set(PREFERENCE_KEYS.workspacePanels, { learning: true, info: false });
    store.set(LAYOUT, { ...layoutWithStatus(false), secondary: { visible: true, collapsed: false, size: 400 } });
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.calls.filter((c) => c.op !== "list" && !(c.key === "focusMode"))).toEqual([]);   // only the import of the earlier local Focus Mode; panels and non-status layout stay device-local
    expect(serverPreferenceFor(PREFERENCE_KEYS.workspacePanels)).toBeUndefined();
    expect(serverPreferenceFor("view.columns.coa")).toEqual(["columns", "coa"]);
  });

  it("on a 412 reloads the row and re-applies the CURRENT local choice (never loses it)", async () => {
    const srv = fakeServer([{ key: "filters", screen: "ledger", value: { values: { collapsed: false }, sortBy: "code" }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.rows.set(k("filters", "ledger"), { value: { values: { collapsed: false, other: "x" }, sortBy: "name" }, revision: 7 });   // another device changed it
    store.set("view.filters.ledger", true);
    await vi.advanceTimersByTimeAsync(500);
    const puts = srv.puts();
    expect(puts.map((p) => p.revision)).toEqual([1, 7]);
    expect(srv.rows.get(k("filters", "ledger"))).toEqual({ value: { values: { collapsed: true, other: "x" }, sortBy: "name" }, revision: 8 });   // merged onto the other device's document
    expect(store.get("view.filters.ledger")).toBe(true);
  });

  it("clearing the default deletes the row; a missing row (404) is fine", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 2 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.remove(FOCUS);
    await vi.advanceTimersByTimeAsync(500);
    expect(srv.deletes()).toHaveLength(1);
    store.set(FOCUS, true); await vi.advanceTimersByTimeAsync(500);
    srv.rows.delete(k("focusMode"));          // deleted elsewhere
    store.remove(FOCUS);
    await vi.advanceTimersByTimeAsync(500);
    expect(store.status).toBe("synced");
  });

  it("does not send values the server would refuse (client-side validation)", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.hintColumns!("coa", ["ok", "bad id with spaces"]);
    store.set("view.columns.coa", ["ok"]);
    await vi.advanceTimersByTimeAsync(500);
    expect(srv.puts()).toHaveLength(0);
    expect(store.get("view.columns.coa")).toEqual(["ok"]);   // still applied locally
    expect(isValidServerPreference("filters", { values: { a: "x‮y" } })).toBe(false);
    expect(isValidServerPreference("filters", { values: { a: 1e21 } })).toBe(false);
    expect(isValidServerPreference("filters", { values: { collapsed: true } })).toBe(true);
    expect(isValidServerPreference("columns", { visible: ["a", "a"] })).toBe(false);
    expect(isValidServerPreference("statusBar", { visible: true, x: 1 })).toBe(false);
    expect(isValidServerPreference("notAKey", true)).toBe(false);
    expect(isValidServerPreference("filters", { values: { a: "x".repeat(65) } })).toBe(false);
  });

  it("flush sends pending changes at once", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set(FOCUS, true);
    await store.flush();
    expect(srv.rows.get(k("focusMode"))!.value).toBe(true);
  });
});

describe("server preference store: fallback", () => {
  it.each([403, 401, 500, 0])("a refused or failed load (%s) leaves the store device-local, behaving as before", async (status) => {
    const srv = fakeServer();
    srv.fail.list = status === 0 ? new TypeError("network") : Object.assign(new Error("x"), { status });
    const local = createMemoryPreferenceStore({ [FOCUS]: true });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("local");
    expect(store.get(FOCUS)).toBe(true);
    store.set("view.filters.ledger", true);
    store.remove(FOCUS);
    await vi.advanceTimersByTimeAsync(10_000);
    expect(store.get("view.filters.ledger")).toBe(true);
    expect(store.get(FOCUS)).toBeUndefined();
    expect(srv.calls.filter((c) => c.op !== "list")).toEqual([]);
  });

  it("tries to load again on the next attach (for example after the second factor was enrolled)", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 1 }]);
    srv.fail.list = Object.assign(new Error("mfa"), { status: 403 });
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("local");
    srv.fail.list = undefined;
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("synced");
    expect(store.get(FOCUS)).toBe(true);
  });

  it("a 403 on a write stops syncing for the session without losing the local value", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(403));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(500);
    expect(store.status).toBe("local");
    store.set("view.filters.ledger", true);
    await vi.advanceTimersByTimeAsync(5000);
    expect(srv.puts()).toHaveLength(1);
    expect(store.get(FOCUS)).toBe(true);
  });

  it("a 5xx or network error on a write is retried a few times with the latest local value", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 1000 });
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(503), new TypeError("network"));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(500);
    store.set("view.filters.ledger", true);
    await vi.advanceTimersByTimeAsync(20_000);
    expect(srv.rows.get(k("focusMode"))!.value).toBe(true);
    expect(store.status).toBe("synced");
  });

  it("a 409 row-limit or 400 refusal keeps the choice local and does not retry", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(409));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(20_000);
    expect(srv.puts()).toHaveLength(1);
    expect(store.get(FOCUS)).toBe(true);
    expect(store.status).toBe("synced");
  });
});

describe("server preference store: sign-out", () => {
  it("detach drops pending work and sends nothing afterwards; clearing the local cache never deletes server rows", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 1 }]);
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    store.set("view.filters.ledger", true);          // pending
    store.detach();
    clearWorkspacePreferences(local);
    await vi.advanceTimersByTimeAsync(10_000);
    expect(srv.calls.filter((c) => c.op === "put" || c.op === "delete")).toEqual([]);
    expect(srv.rows.get(k("focusMode"))!.value).toBe(true);
    expect(local.snapshot()).toEqual({});
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(10_000);
    expect(srv.puts()).toHaveLength(0);
    expect(store.status).toBe("idle");
  });

  it("a request of the previous user is never repeated under the next one", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(412));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(500);          // 412 -> reload -> second put already done or in flight
    store.detach();
    const srv2 = fakeServer();
    await store.attach(srv2.t, "u2");
    await vi.advanceTimersByTimeAsync(10_000);
    expect(srv2.puts()).toHaveLength(0);
  });
});

describe("server preference store: review fixes (PR 328)", () => {
  it("a row that is absent on the server is NOT re-created from a cache that already belongs to this user; the cached value is dropped", async () => {
    const srv = fakeServer();     // cleared on another device: no rows
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", [FOCUS]: true, "view.filters.ledger": true, [LAYOUT]: layoutWithStatus(true) });
    const store = createServerPreferenceStore(local);
    const changed = vi.fn(); store.subscribe!(changed);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.puts()).toHaveLength(0);
    expect(store.get(FOCUS)).toBeUndefined();
    expect(store.get("view.filters.ledger")).toBeUndefined();
    const layout = store.get(LAYOUT) as ReturnType<typeof layoutWithStatus>;
    expect(layout.status.visible).toBe(false);
    expect(layout.secondary.size).toBe(320);   // device-local regions are untouched
    expect(changed).toHaveBeenCalled();
  });

  it("wiping another user's cache notifies mounted consumers", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "a", [FOCUS]: true });
    const store = createServerPreferenceStore(local);
    const changed = vi.fn(); store.subscribe!(changed);
    await store.attach(srv.t, "b");
    expect(changed).toHaveBeenCalledTimes(1);
    expect(store.get(FOCUS)).toBeUndefined();
  });

  it("a refused request of a closed session gate (401 session_locked) is transient: the change stays pending and is sent later; the store stays synced", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 1000 });
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(Object.assign(new Error("locked"), { status: 401, code: "session_locked" }));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(500);
    expect(store.status).toBe("synced");
    expect(srv.rows.has(k("focusMode"))).toBe(false);
    await store.flush();                       // the gate reopened
    expect(srv.rows.get(k("focusMode"))!.value).toBe(true);
  });
});

describe("server preference store: unacknowledged choices survive (PR 328 review 2)", () => {
  it("(a) a change whose retries were exhausted is sent at the next load, not dropped", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local, { retryMs: 100 });
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(503), srv.err(503), srv.err(503), srv.err(503));
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(5000);
    expect(srv.rows.has(k("focusMode"))).toBe(false);
    // the app is reloaded (no sign-out): a new store over the same device cache
    const again = createServerPreferenceStore(local);
    await again.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(again.get(FOCUS)).toBe(true);
    expect(srv.rows.get(k("focusMode"))!.value).toBe(true);
  });

  it("(b) a change made while the load had failed is applied at the next successful load, over an existing row too", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 3 }, { key: "filters", screen: "ledger", value: { values: { collapsed: true } }, revision: 2 }]);
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", [FOCUS]: true, "view.filters.ledger": true });
    const store = createServerPreferenceStore(local);
    srv.fail.list = Object.assign(new Error("offline"), { status: 503 });
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("local");
    store.remove(FOCUS);                              // chosen while offline
    store.set("view.filters.ledger", false);
    srv.fail.list = undefined;
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(store.get(FOCUS)).toBeUndefined();
    expect(srv.rows.has(k("focusMode"))).toBe(false);  // deleted with the loaded revision
    expect(srv.rows.get(k("filters", "ledger"))!.value).toEqual({ values: { collapsed: false } });
  });

  it("a key that is not pending still follows the server (a choice cleared elsewhere is not resurrected)", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", [FOCUS]: true });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.puts()).toHaveLength(0);
    expect(store.get(FOCUS)).toBeUndefined();
  });

  it("an acknowledged change is no longer pending", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    store.set(FOCUS, true);
    expect(local.get("__pending")).toEqual({ uid: "u1", keys: [FOCUS] });
    expect(await store.flush()).toBe(true);
    expect(local.get("__pending")).toBeUndefined();
  });

  it("(c) flush reports failure when the write failed, was refused (403) or the store is device-local", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 100 });
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(503), srv.err(503), srv.err(503), srv.err(503), srv.err(503), srv.err(503), srv.err(503), srv.err(503));
    store.set(FOCUS, true);
    expect(await store.flush()).toBe(false);
    srv.fail.put!.length = 0;
    srv.fail.put!.push(srv.err(403));
    store.set("view.filters.ledger", true);
    expect(await store.flush()).toBe(false);
    expect(store.status).toBe("local");
    expect(await store.flush()).toBe(false);
  });

  it("an attach during a load in progress waits for that load", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    const first = store.attach(srv.t, "u1");
    const second = store.attach(srv.t, "u1");
    await second;
    expect(store.status).toBe("synced");
    expect(store.get(FOCUS)).toBe(true);
    await first;
    expect(srv.calls.filter((c) => c.op === "list")).toHaveLength(1);
  });
});

describe("server preference store: review 3 fixes (PR 328)", () => {
  it("M-B: user B in device-local mode never writes into user A's account; A, B, A in sequence", async () => {
    const srvA = fakeServer([{ key: "language", screen: null, value: "ar", revision: 1 }]);
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "A", [FOCUS]: true });   // A's cache, no sign-out (start-up without a session)
    const b = createServerPreferenceStore(local);
    srvA.fail.list = Object.assign(new Error("mfa"), { status: 403 });
    await b.attach(srvA.t, "B");
    expect(b.status).toBe("local");
    expect(b.get(FOCUS)).toBeUndefined();            // B never sees A's cached values
    b.set(FOCUS, true);                              // B's own choice, device-local
    expect(local.get("__pending")).toEqual({ uid: "B", keys: [FOCUS] });
    b.detach();
    srvA.fail.list = undefined;
    const a = createServerPreferenceStore(local);
    await a.attach(srvA.t, "A");
    await vi.advanceTimersByTimeAsync(1000);
    expect(srvA.puts()).toHaveLength(0);             // nothing of B reaches A's account
    expect(a.get(FOCUS)).toBeUndefined();
  });

  it("a pending list that belongs to another user is ignored", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", [FOCUS]: true, __pending: { uid: "someone-else", keys: [FOCUS] } });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.puts()).toHaveLength(0);
  });

  it("M-C: a pending column choice is sent with the loaded revision when the screen announces its columns, even though a row exists; then it is not pending", async () => {
    const srv = fakeServer([{ key: "columns", screen: "coa", value: { order: ["type", "kind"], visible: ["type", "kind"] }, revision: 6 }]);
    const local = createMemoryPreferenceStore({ [PREFERENCE_OWNER_KEY]: "u1", "view.columns.coa": ["kind"], __pending: { uid: "u1", keys: ["view.columns.coa"] } });
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.puts()).toHaveLength(0);               // the optional columns are not known before the screen mounts
    store.hintColumns!("coa", ["type", "kind"]);
    await vi.advanceTimersByTimeAsync(1000);
    expect(srv.puts().map((p) => p.revision)).toEqual([6]);
    expect(srv.rows.get(k("columns", "coa"))!.value).toEqual({ order: ["type", "kind"], visible: ["type"] });
    expect(local.get("__pending")).toBeUndefined();
    expect(await store.flush()).toBe(true);
  });

  it("L-D: flush(key) reports that one key; an unrelated pending key does not matter", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 100 });
    await store.attach(srv.t, "u1");
    store.set("view.columns.coa", ["a"]);            // unrelated key that cannot be sent yet (its screen has not announced its columns)
    store.set(PREFERENCE_KEYS.language, "en");
    expect(await store.flush(PREFERENCE_KEYS.language)).toBe(true);
    expect(await store.flush()).toBe(false);
    expect(srv.rows.get(k("language"))!.value).toBe("en");
  });
});

describe("server preference store: review 4 fixes (PR 328)", () => {
  it("M-1: a sign-out wipes the cache and tells subscribers; the next user starts clean and nothing is imported into their account", async () => {
    const srv = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 1 }, { key: "statusBar", screen: null, value: { visible: true }, revision: 1 }]);
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local, { debounceMs: 5 });
    await store.attach(srv.t, "A");
    expect(store.get(FOCUS)).toBe(true);
    const changed = vi.fn(); store.subscribe!(changed);
    store.detach();
    expect(changed).toHaveBeenCalled();                          // mounted consumers read again
    expect(store.get(FOCUS)).toBeUndefined();
    expect(store.get(LAYOUT)).toBeUndefined();
    local.set(FOCUS, true);                                      // something written between the two sessions (e.g. a layout persisted by a mounted provider)
    const srvB = fakeServer();
    const b = createServerPreferenceStore(local, { debounceMs: 5 });
    await b.attach(srvB.t, "B");
    await vi.advanceTimersByTimeAsync(1000);
    expect(b.get(FOCUS)).toBeUndefined();                        // never visible to B
    expect(srvB.puts()).toHaveLength(0);                         // never imported into B's account
    expect(srvB.rows.size).toBe(0);
  });

  it("L-2: a late acknowledgement of the previous user's write does not edit the next user's pending list", async () => {
    const srvA = fakeServer();
    let release!: () => void;
    const slow: PreferenceTransport = { ...srvA.t, put: async (...a) => { await new Promise<void>((r) => { release = r; }); return srvA.t.put(...a); } };
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local, { debounceMs: 5 });
    await store.attach(slow, "A");
    store.set(FOCUS, true);
    await vi.advanceTimersByTimeAsync(10);                       // A's put is in flight
    store.detach();
    const srvB = fakeServer();
    await store.attach(srvB.t, "B");
    store.set(FOCUS, true);                                      // B's own unsent choice
    expect(local.get("__pending")).toEqual({ uid: "B", keys: [FOCUS] });
    release();
    await vi.advanceTimersByTimeAsync(1);
    expect(local.get("__pending")).toEqual({ uid: "B", keys: [FOCUS] });   // A's late ack did not clear it
  });
});

describe("server preference store: favorites and recents (W2-S4)", () => {
  // FAV: module level
  it("maps the local value to the global server key `favorites` as page/recent items, and back", async () => {
    expect(serverPreferenceFor(FAV)).toEqual(["favorites", undefined]);
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "accounting:journal" }, { kind: "recent", id: "home" }] }, revision: 2 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get(FAV)).toEqual({ favorites: ["accounting:journal"], recents: ["home"] });
    store.set(FAV, { favorites: ["accounting:journal", "company:accounts"], recents: ["company:accounts"] });
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.get(k("favorites"))!.value).toEqual({ items: [{ kind: "page", id: "accounting:journal" }, { kind: "page", id: "company:accounts" }, { kind: "recent", id: "company:accounts" }, { kind: "recent", id: "home" }] });   // the server's other recent page is kept (merge)
    expect(srv.puts().at(-1)!.revision).toBe(2);
    store.remove(FAV);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.has(k("favorites"))).toBe(false);
  });
  it("ignores a malformed server document and refuses to send an invalid one", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a/b" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get(FAV)).toBeUndefined();
    expect(isValidServerPreference("favorites", { items: [{ kind: "page", id: "home" }] })).toBe(true);
    for (const bad of [{ items: [{ kind: "page", id: "/x" }] }, { items: [{ kind: "other", id: "x" }] }, { items: [{ kind: "page", id: "x", name: "n" }] }, { items: "x" }, { items: Array.from({ length: 101 }, () => ({ kind: "page", id: "x" })) }, { items: [], extra: 1 }]) expect(isValidServerPreference("favorites", bad)).toBe(false);
  });
  it("is wiped for the next user at sign-out (never leaks to another user on the same device)", async () => {
    const srv = fakeServer();
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    store.set(FAV, { favorites: ["home"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach();
    expect(store.get(FAV)).toBeUndefined();
    await store.attach(fakeServer().t, "u2");
    expect(store.get(FAV)).toBeUndefined();
  });

  const saved = { items: [{ kind: "page", id: "a" }, { kind: "page", id: "b" }] };
  const favs = (srv: ReturnType<typeof fakeServer>) => (srv.rows.get(k("favorites"))!.value as { items: { kind: string; id: string }[] }).items;
  it("F1: a recent page recorded while the load is still running never replaces the saved favorites", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: saved, revision: 5 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    const loading = store.attach(srv.t, "u1");
    store.set(FAV, { favorites: [], recents: ["home"] });          // recorded from the empty cache before the answer arrived
    await loading;
    await vi.advanceTimersByTimeAsync(450);
    expect(favs(srv)).toEqual([{ kind: "page", id: "a" }, { kind: "page", id: "b" }, { kind: "recent", id: "home" }]);
    expect(store.get(FAV)).toEqual({ favorites: ["a", "b"], recents: ["home"] });
  });
  it("F1: a recent page recorded while the store was device-local (failed load) never replaces the saved favorites after the next attach", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: saved, revision: 5 }]);
    srv.fail.list = srv.err(500);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.status).toBe("local");
    store.set(FAV, { favorites: [], recents: ["home"] });
    srv.fail.list = undefined;
    await store.attach(srv.t, "u1");
    await vi.advanceTimersByTimeAsync(450);
    expect(favs(srv).filter((i) => i.kind === "page").map((i) => i.id)).toEqual(["a", "b"]);
    expect(store.get(FAV)).toEqual({ favorites: ["a", "b"], recents: ["home"] });
  });
  it("F2: on a 412 a favorite added on another device is kept, a removal made here still wins, and clearing recents stays cleared", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: saved, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.rows.set(k("favorites"), { value: { items: [...saved.items, { kind: "page", id: "c" }, { kind: "recent", id: "x" }] }, revision: 2 });   // another device
    store.set(FAV, { favorites: ["b", "d"], recents: [] });        // here: removed a, added d, recents empty (was empty)
    await vi.advanceTimersByTimeAsync(450);
    expect(favs(srv).filter((i) => i.kind === "page").map((i) => i.id).sort()).toEqual(["b", "c", "d"]);
    expect(store.get(FAV)).toMatchObject({ favorites: expect.arrayContaining(["b", "c", "d"]) });
  });
  it("caps what is written: at most 30 favorites and 8 recents", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set(FAV, { favorites: Array.from({ length: 40 }, (_, i) => `f${i}`), recents: Array.from({ length: 20 }, (_, i) => `r${i}`) });
    await vi.advanceTimersByTimeAsync(450);
    expect(favs(srv).filter((i) => i.kind === "page")).toHaveLength(30);
    expect(favs(srv).filter((i) => i.kind === "recent")).toHaveLength(8);
  });

  it("H1: a recent page recorded while the first merged write is in flight never wipes the favorites of the server", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: saved, revision: 5 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    const loading = store.attach(srv.t, "u1");
    store.set(FAV, { favorites: [], recents: ["home"] });
    await loading;
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    const put = srv.t.put;
    srv.t.put = async (...a) => { await gate; return put(...a); };
    await vi.advanceTimersByTimeAsync(450);                        // the write is now in flight
    store.set(FAV, { favorites: [], recents: ["accounts", "home"] });   // the user navigates again meanwhile
    release();
    await vi.advanceTimersByTimeAsync(1000);
    expect(favs(srv).filter((i) => i.kind === "page").map((i) => i.id)).toEqual(["a", "b"]);
    expect(store.get(FAV)).toEqual({ favorites: ["a", "b"], recents: ["accounts", "home"] });
  });
  it("over the cap of 30 the oldest favorite goes and the latest choice here is kept", async () => {
    const full = { items: Array.from({ length: 30 }, (_, i) => ({ kind: "page", id: `f${i}` })) };
    const srv = fakeServer([{ key: "favorites", screen: null, value: full, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set(FAV, { favorites: [...Array.from({ length: 30 }, (_, i) => `f${i}`), "new"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    const ids = favs(srv).map((i) => i.id);
    expect(ids).toHaveLength(30);
    expect(ids).toContain("new");
    expect(ids).not.toContain("f0");
  });
});

const FAV = PREFERENCE_KEYS.favorites;
const pagesOf = (srv: ReturnType<typeof fakeServer>) => ((srv.rows.get(k("favorites"))?.value as any)?.items ?? []).filter((i: any) => i.kind === "page").map((i: any) => i.id);
function gatedPut(srv: ReturnType<typeof fakeServer>) {
  let release!: () => void; const gate = new Promise<void>((r) => { release = r; });
  const put = srv.t.put; let n = 0;
  srv.t.put = async (...a) => { if (n++ === 0) await gate; return put(...a); };
  return () => release();
}
describe("server preference store: favorites races (PR 335 reviews)", () => {
  it("A: other-device item in written doc + in-flight recent: other item survives", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.rows.set(k("favorites"), { value: { items: [{ kind: "page", id: "a" }, { kind: "page", id: "o" }] }, revision: 2 });
    const rel = gatedPut(srv);
    store.set(FAV, { favorites: ["a", "n"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.set(FAV, { favorites: ["a", "n"], recents: ["r"] });
    rel(); await vi.advanceTimersByTimeAsync(2000);
    expect(pagesOf(srv).sort()).toEqual(["a", "n", "o"]);
    expect([...(store.get(FAV) as any).favorites].sort()).toEqual(["a", "n", "o"]);
  });
  it("B: un-star while the star write is in flight: removal wins", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    const rel = gatedPut(srv);
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.set(FAV, { favorites: ["a"], recents: [] });
    rel(); await vi.advanceTimersByTimeAsync(2000);
    expect(pagesOf(srv)).toEqual(["a"]);
    expect((store.get(FAV) as any).favorites).toEqual(["a"]);
  });
  it("C: re-star while the un-star write is in flight: re-add wins", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }, { kind: "page", id: "x" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    const rel = gatedPut(srv);
    store.set(FAV, { favorites: ["a"], recents: ["q"] });
    await vi.advanceTimersByTimeAsync(450);
    store.set(FAV, { favorites: ["a", "x"], recents: ["q"] });
    rel(); await vi.advanceTimersByTimeAsync(2000);
    expect(pagesOf(srv).sort()).toEqual(["a", "x"]);
  });
  it("D: 412 + local edit during the re-get: other device kept, local add kept", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    srv.rows.set(k("favorites"), { value: { items: [{ kind: "page", id: "a" }, { kind: "page", id: "o" }] }, revision: 2 });
    const get = srv.t.get; srv.t.get = async (...a) => { store.set(FAV, { favorites: ["a", "n", "m"], recents: [] }); return get(...a); };
    store.set(FAV, { favorites: ["a", "n"], recents: [] });
    await vi.advanceTimersByTimeAsync(3000);
    expect(pagesOf(srv).sort()).toEqual(["a", "m", "n", "o"]);
  });
  it("E: sign-out mid-save: no write leaks to next user, cache wiped", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    await store.attach(srv.t, "u1");
    const rel = gatedPut(srv);
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach();
    const srv2 = fakeServer();
    await store.attach(srv2.t, "u2");
    rel(); await vi.advanceTimersByTimeAsync(2000);
    expect(store.get(FAV)).toBeUndefined();                       // the previous user's favorites never reach the next user's cache
    store.set(FAV, { ...(store.get(FAV) as any ?? { favorites: [] }), recents: ["z"] });
    await vi.advanceTimersByTimeAsync(2000);
    expect(srv2.rows.get(k("favorites"))?.value).toEqual({ items: [{ kind: "recent", id: "z" }] });   // only the next user's own recent page
  });
});

describe("server preference store: stale requests of a previous user (PR 335 review 4)", () => {
  const gate = () => { let r!: () => void; const p = new Promise<void>((x) => { r = x; }); return { p, r }; };
  it("a failed re-get (401) of the previous user never makes the old slot write for the next user", async () => {
    const srvA = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 100 });
    await store.attach(srvA.t, "uA");
    srvA.rows.set(k("favorites"), { value: { items: [{ kind: "page", id: "a" }, { kind: "page", id: "o" }] }, revision: 2 });
    const g = gate();
    srvA.t.get = async () => { await g.p; throw srvA.err(401); };
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach();
    const srvB = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "b1" }, { kind: "page", id: "a" }] }, revision: 5 }]);
    await store.attach(srvB.t, "uB");
    g.r(); await vi.advanceTimersByTimeAsync(5000);
    expect(store.status).toBe("synced");
    expect(srvB.puts()).toEqual([]);
    expect(srvB.rows.get(k("favorites"))?.value).toEqual({ items: [{ kind: "page", id: "b1" }, { kind: "page", id: "a" }] });
  });
  it("a failed re-get (403) of the previous user does not drop the next user to device-local", async () => {
    const srvA = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 100 });
    await store.attach(srvA.t, "uA");
    srvA.rows.set(k("favorites"), { value: { items: [] }, revision: 2 });
    const g = gate();
    srvA.t.get = async () => { await g.p; throw srvA.err(403); };
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach();
    const srvB = fakeServer();
    await store.attach(srvB.t, "uB");
    g.r(); await vi.advanceTimersByTimeAsync(5000);
    expect(store.status).toBe("synced");
  });
  it("A, B, A again while the first put is in flight: the stale answer is not applied and does not delete the item", async () => {
    const srvA = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const local = createMemoryPreferenceStore();
    const store = createServerPreferenceStore(local);
    await store.attach(srvA.t, "uA");
    const g = gate(); const put = srvA.t.put; let n = 0;
    srvA.t.put = async (...a) => { if (n++ === 0) await g.p; return put(...a); };
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach(); await store.attach(fakeServer().t, "uB"); store.detach();
    await store.attach(srvA.t, "uA");
    g.r(); await vi.advanceTimersByTimeAsync(3000);
    // A's put was sent and server has x; A2's cache loaded before the put landed shows only a; no stale local mutation, and A2 must not then delete x via stale base
    store.set(FAV, { ...(store.get(FAV) as any), recents: ["r"] });
    await vi.advanceTimersByTimeAsync(3000);
    expect(pagesOf(srvA).sort()).toEqual(["a", "x"]);
  });
  it("a user switch during the 412 retry put leaves the next user clean", async () => {
    const srvA = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srvA.t, "uA");
    srvA.rows.set(k("favorites"), { value: { items: [{ kind: "page", id: "a" }] }, revision: 2 });
    const g = gate(); const put = srvA.t.put; let n = 0;
    srvA.t.put = async (...a) => { if (n++ === 1) await g.p; return put(...a); };
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(450);
    store.detach(); const srvB = fakeServer(); await store.attach(srvB.t, "uB");
    g.r(); await vi.advanceTimersByTimeAsync(3000);
    expect(store.get(FAV)).toBeUndefined(); expect(srvB.puts()).toEqual([]);
  });
  it("a 401 (closed session gate) during the save is retried and the change is written", async () => {
    const srv = fakeServer([{ key: "favorites", screen: null, value: { items: [{ kind: "page", id: "a" }] }, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { retryMs: 100 });
    await store.attach(srv.t, "u1");
    srv.fail.put!.push(srv.err(401));
    store.set(FAV, { favorites: ["a", "x"], recents: [] });
    await vi.advanceTimersByTimeAsync(2000);
    expect(pagesOf(srv).sort()).toEqual(["a", "x"]);
    expect(await store.flush()).toBe(true);
  });
  it("a remove in flight when the user switches never touches the next user", async () => {
    const srvA = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srvA.t, "uA");
    const g = gate(); const rm = srvA.t.remove; srvA.t.remove = async (...a) => { await g.p; return rm(...a); };
    store.remove(FOCUS);
    await vi.advanceTimersByTimeAsync(450);
    store.detach(); const srvB = fakeServer([{ key: "focusMode", screen: null, value: true, revision: 3 }]); await store.attach(srvB.t, "uB");
    g.r(); await vi.advanceTimersByTimeAsync(3000);
    expect(store.get(FOCUS)).toBe(true); expect(srvB.calls.filter((c) => c.op !== "list")).toEqual([]);
  });
});

describe("server preference store: dismissed walkthroughs (W4-S1, D-324)", () => {
  const TOURS = PREFERENCE_KEYS.tours;
  it("maps `workspace.tours` to the global server key `tours`, loads it, and writes the UNION of the server set and the local set (a set that only grows)", async () => {
    expect(serverPreferenceFor(TOURS)).toEqual(["tours", undefined]);
    const srv = fakeServer([{ key: "tours", screen: null, value: { dismissed: ["journal.entry"] }, revision: 3 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get(TOURS)).toEqual({ dismissed: ["journal.entry"] });
    store.set(TOURS, { dismissed: ["chart.account"] });                                   // dismissed on this device; the other device's choice must survive
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.get(k("tours"))!.value).toEqual({ dismissed: ["journal.entry", "chart.account"] });
    expect(srv.puts().at(-1)!.revision).toBe(3);
    expect(store.get(TOURS)).toEqual({ dismissed: ["journal.entry", "chart.account"] });  // the merged set is shown locally
  });
  it("accepts only tour ids: anything else (steps, counts, completion, duplicates, free text) is invalid and never sent", () => {
    expect(isValidServerPreference("tours", { dismissed: ["a.b", "c-d"] })).toBe(true);
    expect(isValidServerPreference("tours", { dismissed: [] })).toBe(true);
    for (const bad of [{}, { dismissed: ["a"], step: 2 }, { completed: ["a"] }, { dismissed: ["a", "a"] }, { dismissed: ["has space"] }, { dismissed: [1] }, { dismissed: Array.from({ length: 21 }, (_, i) => `t${i}`) }, [], "a", null])
      expect(isValidServerPreference("tours", bad), JSON.stringify(bad)).toBe(false);
  });
});

describe("server preference store: page size (UI slice 4c, D-365)", () => {
  const PS = PREFERENCE_KEYS.pageSize;
  it("maps `user.pageSize` to the global server key `pageSize` (a string of the allow-list) and loads it as a number", async () => {
    expect(serverPreferenceFor(PS)).toEqual(["pageSize", undefined]);
    const srv = fakeServer([{ key: "pageSize", screen: null, value: "100", revision: 2 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get(PS)).toBe(100);
  });
  it("round trip: a local choice is written as a string; choosing the default deletes the row", async () => {
    const srv = fakeServer();
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set(PS, 25);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.get(k("pageSize"))!.value).toBe("25");
    store.remove(PS);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.has(k("pageSize"))).toBe(false);
  });
  it("never sends a size outside the allow-list, and treats an invalid server value as unusable (default kept)", async () => {
    const srv = fakeServer([{ key: "pageSize", screen: null, value: "10", revision: 1 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    expect(store.get(PS)).toBeUndefined();
    store.set(PS, 500);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.puts()).toHaveLength(0);
  });
  it("a local choice made over a newer server row is written with the server's revision (no lost update)", async () => {
    const srv = fakeServer([{ key: "pageSize", screen: null, value: "200", revision: 5 }]);
    const store = createServerPreferenceStore(createMemoryPreferenceStore());
    await store.attach(srv.t, "u1");
    store.set(PS, 100);
    await vi.advanceTimersByTimeAsync(450);
    expect(srv.rows.get(k("pageSize"))).toEqual({ value: "100", revision: 6 });
    expect(srv.puts().at(-1)!.revision).toBe(5);
  });
  it("validates exactly the allow-list as strings (same rule as the server registry)", () => {
    for (const ok of ["25", "50", "100", "200"]) expect(isValidServerPreference("pageSize", ok), ok).toBe(true);
    for (const bad of ["10", "500", "0", 50, null, true, { size: 50 }, ["50"], ""]) expect(isValidServerPreference("pageSize", bad), JSON.stringify(bad)).toBe(false);
  });
  it("sign-out cleanup removes the cached size from the device-local store", () => {
    const local = createMemoryPreferenceStore({ [PS]: 100 });
    clearWorkspacePreferences(local);
    expect(PS in local.snapshot()).toBe(false);
  });
});
