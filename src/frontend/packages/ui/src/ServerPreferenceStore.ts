import { LEARNING_PREFERENCES, PREFERENCE_KEYS, PREFERENCE_OWNER_KEY, PREFERENCE_PENDING_KEY, PREFERENCE_IMPORT_KEY, clearWorkspacePreferences, type PreferenceStore } from "./PreferenceStore";
import { DEFAULT_PAGE_SIZE, PAGE_SIZES, normalizePageSize } from "./Pagination";
import { VIEW_COLUMN_IDS, VIEW_FILTER_IDS, viewColumnKey, viewFilterKey } from "./ViewPreferences";

/**
 * Server-backed per-user preference store (Workspace plan W1-S6, owner decisions D-296/D-297). ONE implementation for the Web and the Windows Desktop client: the transport
 * (cookie + CSRF or bearer token) is injected by the application from the shared api client. The PreferenceStore interface of W1-S2 is unchanged for every screen.
 *
 * Contract:
 * - A local adapter is the write-through cache: `get` always answers from it (never waits for the network), `set`/`remove` write it first.
 * - After sign-in `attach` loads the user's rows once. Server values replace cached ones (consumers are told through `subscribe`); a value the user changed locally while the
 *   load was running is kept and then written. Rows the server does not have are imported from the device-local values (the one-time import of the interim store).
 * - Writes are debounced per key and sent with the row revision as If-Match ("0" creates). A 412 reloads the row and re-applies the CURRENT local choice (the user's latest choice
 *   is never dropped silently).
 * - A refusal (403, e.g. second factor not enrolled; 401), a network error or a 5xx never breaks the screen: the store keeps working exactly as the device-local store did.
 * - Every value is validated before it is sent (mirror of the server registry, so no request is wasted) and every server value is validated before it is used (a malformed row is ignored).
 * - Preferences are presentation only: nothing here is accounting data, a secret or a permission.
 */

export interface ServerPreference { key: string; companyId?: string | null; screen: string | null; value: unknown; revision: number }
export interface PreferenceTransport {
  /** All rows of the signed-in user. */
  list(): Promise<ServerPreference[]>;
  /** One row, or `null` when it does not exist. */
  get(key: string, screen: string | undefined): Promise<ServerPreference | null>;
  /** Creates (`revision` 0) or replaces a row. A stale revision is an error with `status` 412. */
  put(key: string, screen: string | undefined, value: unknown, revision: number): Promise<ServerPreference>;
  /** Deletes a row; a row that is already gone may be reported as `status` 404 (tolerated). */
  remove(key: string, screen: string | undefined, revision: number): Promise<void>;
}

export type PreferenceSyncStatus = "idle" | "loading" | "synced" | "local";

/** The sync half of the server store (the application attaches it to the signed-in user). */
export interface PreferenceSync {
  readonly status: PreferenceSyncStatus;
  /** Loads the user's server preferences (once per user while it works; a refused or failed load leaves the store device-local and a later `attach` tries again). Never throws. */
  attach(transport: PreferenceTransport, userId: string): Promise<void>;
  /** Forgets the user and pending work WITHOUT touching any server row or the cache (the caller clears the cache). */
  detach(): void;
  /** Sends every pending change now (sign-out, window close). Never throws. */
  /** Sends every pending change now. Resolves `true` only when the server acknowledged everything (nothing is pending any more), or, with `localKey`, that one key, `false` when something could not be sent (refused, offline, session gate closed). */
  flush(localKey?: string): Promise<boolean>;
}

/** The store is a server-backed one (has the sync half). */
export const isPreferenceSync = (s: unknown): s is PreferenceStore & PreferenceSync => !!s && typeof (s as PreferenceSync).attach === "function";

// ---------------------------------------------------------------- client-side mirror of the server registry (D-297)

const ID = /^[A-Za-z][A-Za-z0-9_.-]{0,63}$/;
const SCREEN = /^[a-z][a-z0-9._-]{0,63}$/;
const NUMBER = /^-?(0|[1-9][0-9]{0,14})(\.[0-9]{1,6})?$/;
/** Control, format (bidi, zero-width), line/paragraph separator, private use, unassigned (includes noncharacters) and lone surrogates: never stored. */
const BAD_TEXT = /[\p{Cc}\p{Cf}\p{Zl}\p{Zp}\p{Co}\p{Cn}\p{Cs}]/u;
const MAX_BYTES: Record<string, number> = { language: 16, focusMode: 16, statusBar: 256, columns: 16384, filters: 8192, favorites: 16384, tours: 2048, pageSize: 16, learningMode: 16, learningGuided: 16, learningFieldHelp: 16, learningFirstVisit: 16 };

const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
const cleanText = (v: unknown, max: number): v is string => typeof v === "string" && v.length <= max && !BAD_TEXT.test(v);
const idList = (v: unknown, max: number): v is string[] => Array.isArray(v) && v.length <= max && v.every((x) => typeof x === "string" && ID.test(x)) && new Set(v).size === v.length;
const only = (o: Record<string, unknown>, allowed: string[]) => Object.keys(o).every((k) => allowed.includes(k));

const PAGE_ID = /^[A-Za-z0-9_.:-]{1,64}$/;
/** The `items` of a server `favorites` document (`kind` "page" = favorite, "recent" = recently visited; page ids only, never record ids), or `null` when malformed. */
function favoriteItems(items: unknown): { favorites: string[]; recents: string[] } | null {
  if (!Array.isArray(items) || items.length > 100) return null;
  const out = { favorites: [] as string[], recents: [] as string[] };
  for (const it of items) {
    if (!isObj(it) || !only(it, ["kind", "id"]) || (it.kind !== "page" && it.kind !== "recent") || typeof it.id !== "string" || !PAGE_ID.test(it.id)) return null;
    (it.kind === "page" ? out.favorites : out.recents).push(it.id);
  }
  return out;
}

/** True when `value` is acceptable for the registry key (same rules as the server: closed objects, bounded sizes, clean text; an invalid value would be refused with 400). */
export function isValidServerPreference(key: string, value: unknown): boolean {
  try {
    const max = MAX_BYTES[key];
    if (max === undefined || new TextEncoder().encode(JSON.stringify(value)).length > max) return false;
    switch (key) {
      case "language": return value === "ar" || value === "en";
      case "focusMode": return typeof value === "boolean";
      case "statusBar": return isObj(value) && only(value, ["visible"]) && typeof value.visible === "boolean";
      case "columns": {
        if (!isObj(value) || !only(value, ["visible", "order", "widths"])) return false;
        if (value.visible !== undefined && !idList(value.visible, 100)) return false;
        if (value.order !== undefined && !idList(value.order, 100)) return false;
        if (value.widths !== undefined) {
          const w = value.widths;
          if (!isObj(w) || Object.keys(w).length > 100) return false;
          if (!Object.entries(w).every(([k, n]) => ID.test(k) && typeof n === "number" && Number.isInteger(n) && n >= 24 && n <= 2000)) return false;
        }
        return true;
      }
      case "filters": {
        if (!isObj(value) || !only(value, ["values", "sortBy", "sortDir"])) return false;
        if (value.sortBy !== undefined && !(typeof value.sortBy === "string" && ID.test(value.sortBy))) return false;
        if (value.sortDir !== undefined && value.sortDir !== "asc" && value.sortDir !== "desc") return false;
        if (value.values !== undefined) {
          const v = value.values;
          if (!isObj(v) || Object.keys(v).length > 32) return false;
          const scalar = (x: unknown) => x === null || typeof x === "boolean" || (typeof x === "number" && NUMBER.test(String(x))) || cleanText(x, 64);
          if (!Object.entries(v).every(([k, x]) => ID.test(k) && scalar(x))) return false;
        }
        return true;
      }
      case "learningMode": case "learningGuided": case "learningFieldHelp": case "learningFirstVisit": return typeof value === "boolean";
      case "pageSize": return typeof value === "string" && PAGE_SIZE_VALUES.includes(value);
      case "tours": return isObj(value) && only(value, ["dismissed"]) && idList(value.dismissed, MAX_DISMISSED_TOURS);
      case "favorites": return isObj(value) && only(value, ["items"]) && favoriteItems(value.items) !== null;
      default: return false;
    }
  } catch { return false; }
}

// ---------------------------------------------------------------- local key <-> server key mapping

type Plan = "skip" | { action: "delete" } | { action: "put"; value: unknown; /** What was composed from the local value (the base of the next merge when the local value changes during the request). */ base?: unknown };
interface Mapping {
  serverKey: string;
  screen?: string;
  localKey: string;
  /** What the server row should be now, from the current server document (if any) and the current local value. */
  compose(doc: unknown, hasRow: boolean, local: unknown, universe: readonly string[] | undefined, base?: unknown): Plan;
  /** Set for a list the user edits item by item on several devices: after a successful write the merged result is shown locally. */
  mergeBack?: boolean;
  /** The local value a server document stands for: `{ set }` a value, `{ remove }` the default, `null` malformed/unusable. */
  extract(doc: unknown, currentLocal: unknown): { set: unknown } | { remove: true } | null;
  /** Needs the hidden-columns universe before it can be written. */
  needsUniverse?: boolean;
}

const LAYOUT_KEY = PREFERENCE_KEYS.workspaceLayout;
const filtersMapping = (id: string): Mapping => ({
  serverKey: "filters", screen: id, localKey: viewFilterKey(id as never),
  compose(doc, hasRow, local) {
    const base = isObj(doc) ? doc : {};
    const values: Record<string, unknown> = isObj(base.values) ? { ...base.values } : {};
    if (typeof local === "boolean") values.collapsed = local; else delete values.collapsed;
    const next: Record<string, unknown> = { ...base };
    if (Object.keys(values).length > 0) next.values = values; else delete next.values;
    if (Object.keys(next).length === 0) return hasRow ? { action: "delete" } : "skip";
    return { action: "put", value: next };
  },
  extract(doc) {
    if (!isObj(doc)) return null;
    const c = isObj(doc.values) ? doc.values.collapsed : undefined;
    return typeof c === "boolean" ? { set: c } : { remove: true };
  },
});
const columnsMapping = (id: string): Mapping => ({
  serverKey: "columns", screen: id, localKey: viewColumnKey(id as never), needsUniverse: true,
  compose(doc, hasRow, local, universe) {
    if (!universe) return "skip";
    const hidden = Array.isArray(local) ? local.filter((x): x is string => typeof x === "string" && universe.includes(x)) : [];
    const base: Record<string, unknown> = isObj(doc) ? { ...doc } : {};
    delete base.visible; delete base.order;
    if (hidden.length === 0) return Object.keys(base).length === 0 ? (hasRow ? { action: "delete" } : "skip") : { action: "put", value: base };
    // `order` lists the optional columns known when the choice was made; `visible` those shown. Columns added later are not in `order`, so they stay visible by default.
    return { action: "put", value: { ...base, order: [...universe], visible: universe.filter((k) => !hidden.includes(k)) } };
  },
  extract(doc) {
    if (!isObj(doc)) return null;
    if (!Array.isArray(doc.order) || !Array.isArray(doc.visible)) return { remove: true };
    const shown = new Set(doc.visible as string[]);
    const hidden = (doc.order as string[]).filter((k) => !shown.has(k));
    return hidden.length > 0 ? { set: hidden } : { remove: true };
  },
});
const MAP_LANGUAGE: Mapping = {
  serverKey: "language", localKey: PREFERENCE_KEYS.language,
  compose: (_d, hasRow, local) => (local === "ar" || local === "en" ? { action: "put", value: local } : hasRow ? { action: "delete" } : "skip"),
  extract: (doc) => (doc === "ar" || doc === "en" ? { set: doc } : null),
};
const MAP_FOCUS: Mapping = {
  serverKey: "focusMode", localKey: PREFERENCE_KEYS.workspaceFocus,
  compose: (_d, hasRow, local) => (local === true ? { action: "put", value: true } : hasRow ? { action: "delete" } : "skip"),
  extract: (doc) => (typeof doc === "boolean" ? (doc ? { set: true } : { remove: true }) : null),
};
const MAP_STATUS: Mapping = {
  serverKey: "statusBar", localKey: LAYOUT_KEY,
  compose(_d, hasRow, local) {
    const visible = isObj(local) && isObj(local.status) && local.status.visible === true;
    return !hasRow && !visible ? "skip" : { action: "put", value: { visible } };
  },
  extract(doc, current) {
    if (!isObj(doc) || typeof doc.visible !== "boolean") return null;
    const layout = isObj(current) ? { ...current } : {};
    const status = isObj(layout.status) ? { ...layout.status } : { collapsed: false, size: 0 };
    return { set: { ...layout, status: { ...status, visible: doc.visible } } };
  },
};

const MAX_DISMISSED_TOURS = 20;
/** The server stores the size as one of these strings (closed allow-list, D-365); the local cache holds the number. */
const PAGE_SIZE_VALUES: readonly string[] = PAGE_SIZES.map(String);
const MAP_PAGE_SIZE: Mapping = {
  serverKey: "pageSize", localKey: PREFERENCE_KEYS.pageSize,
  compose: (_d, hasRow, local) => (typeof local === "number" && local !== DEFAULT_PAGE_SIZE && normalizePageSize(local) === local ? { action: "put", value: String(local) } : hasRow ? { action: "delete" } : "skip"),
  extract: (doc) => (typeof doc === "string" && PAGE_SIZE_VALUES.includes(doc) ? (Number(doc) === DEFAULT_PAGE_SIZE ? { remove: true } : { set: Number(doc) }) : null),
};
/**
 * A learning choice (UI slice 6a): an explicit boolean, written for BOTH values (an explicit OFF is a choice and differs from "never chosen", which is an absent row). Nothing else is ever stored here.
 * The local value is removed only when the row is gone (cleared elsewhere): then the default (OFF) applies.
 */
const learningMapping = (serverKey: string, localKey: string): Mapping => ({
  serverKey, localKey,
  compose: (_d, hasRow, local) => (typeof local === "boolean" ? { action: "put", value: local } : hasRow ? { action: "delete" } : "skip"),
  extract: (doc) => (typeof doc === "boolean" ? { set: doc } : null),
});
const LEARNING_MAPPINGS: Mapping[] = LEARNING_PREFERENCES.map(([, localKey, serverKey]) => learningMapping(serverKey, localKey));
const MAX_FAV_ITEMS = 30;
const MAX_RECENT_ITEMS = 8;
const idsOf = (v: unknown): string[] => (Array.isArray(v) ? v.filter((x): x is string => typeof x === "string" && PAGE_ID.test(x)) : []);
/**
 * Favorites are a list edited item by item, on several devices, and recents are recorded automatically: the document written is a per-item three-way merge of the server document
 * (what other devices saved), the base (what this device last loaded or wrote) and the local value, so an automatic or stale write never drops a favorite saved elsewhere.
 * Favorites: server items, minus those removed here, plus those added here. Recents: local (newest first) then the other server entries; cleared here = cleared.
 */
const MAP_FAVORITES: Mapping = {
  serverKey: "favorites", localKey: PREFERENCE_KEYS.favorites, mergeBack: true,
  compose(doc, hasRow, local, _u, base) {
    const o = isObj(local) ? local : {};
    const srv = (isObj(doc) ? favoriteItems(doc.items) : null) ?? { favorites: [], recents: [] };
    const old = (isObj(base) ? favoriteItems(base.items) : null) ?? { favorites: [], recents: [] };
    const lf = [...new Set(idsOf(o.favorites))];
    const lr = [...new Set(idsOf(o.recents))];
    const removed = new Set(old.favorites.filter((x) => !lf.includes(x)));
    const added = lf.filter((x) => !old.favorites.includes(x));
    const favorites = [...new Set([...srv.favorites.filter((x) => !removed.has(x)), ...added])].slice(-MAX_FAV_ITEMS);   // over the cap the OLDEST go, the latest choice here is kept
    const clearedHere = lr.length === 0 && old.recents.length > 0;
    const recents = clearedHere ? [] : [...new Set([...lr, ...srv.recents])].slice(0, MAX_RECENT_ITEMS);
    const items = [...favorites.map((id) => ({ kind: "page", id })), ...recents.map((id) => ({ kind: "recent", id }))];
    if (items.length === 0) return hasRow ? { action: "delete" } : "skip";
    const sent = [...lf.map((id) => ({ kind: "page", id })), ...lr.map((id) => ({ kind: "recent", id }))];
    return { action: "put", value: { items }, base: { items: sent } };
  },
  extract(doc) {
    if (!isObj(doc) || !only(doc, ["items"])) return null;
    const r = favoriteItems(doc.items);
    if (!r) return null;
    return r.favorites.length === 0 && r.recents.length === 0 ? { remove: true } : { set: r };
  },
};

/**
 * Dismissed walkthroughs (W4-S1, D-324): a set of tour ids that only GROWS (restarting a tour never un-dismisses it), so the document written is the union of what the server holds (other devices) and what
 * is local; nothing else is ever stored (no step, count, time or completion). The merged set is shown locally after a successful write.
 */
const MAP_TOURS: Mapping = {
  serverKey: "tours", localKey: PREFERENCE_KEYS.tours, mergeBack: true,
  compose(doc, hasRow, local) {
    const mine = isObj(local) && Array.isArray(local.dismissed) ? local.dismissed.filter((x): x is string => typeof x === "string" && ID.test(x)) : [];
    const srv = isObj(doc) && idList(doc.dismissed, MAX_DISMISSED_TOURS) ? doc.dismissed : [];
    const merged = [...new Set([...srv, ...mine])].slice(-MAX_DISMISSED_TOURS);                // over the cap the OLDEST go
    if (merged.length === 0 || (hasRow && merged.length === srv.length && merged.every((x) => srv.includes(x)))) return "skip";
    return { action: "put", value: { dismissed: merged } };
  },
  extract(doc) {
    if (!isObj(doc) || !only(doc, ["dismissed"]) || !idList(doc.dismissed, MAX_DISMISSED_TOURS)) return null;
    return doc.dismissed.length === 0 ? { remove: true } : { set: { dismissed: doc.dismissed } };
  },
};

const MAPPINGS: Mapping[] = [MAP_LANGUAGE, MAP_FOCUS, MAP_STATUS, MAP_FAVORITES, MAP_TOURS, MAP_PAGE_SIZE, ...LEARNING_MAPPINGS, ...VIEW_FILTER_IDS.map(filtersMapping), ...VIEW_COLUMN_IDS.map(columnsMapping)];
const BY_LOCAL = new Map(MAPPINGS.map((m) => [m.localKey, m]));
const slotOf = (serverKey: string, screen: string | undefined) => `${serverKey}|${screen ?? ""}`;
const mappingSlot = (m: Mapping) => slotOf(m.serverKey, m.screen);

/** The server preference a local key is synchronized with (documentation and tests): `[serverKey, screen]`, or `undefined` for device-local keys. */
export function serverPreferenceFor(localKey: string): readonly [string, string | undefined] | undefined {
  const m = BY_LOCAL.get(localKey);
  return m ? [m.serverKey, m.screen] : undefined;
}

// ---------------------------------------------------------------- the store

interface Slot {
  mapping: Mapping;
  /** The last server state of the row (revision and document), absent when the row does not exist. */
  mirror?: { revision: number; doc: unknown };
  /** The attach generation that created the slot: a slot of a previous user never sends anything for the next one. */
  owner: number;
  /** The server document the local value was last in sync with (loaded into the cache or written): the base of the per-item merge of `mergeBack` mappings. */
  base?: unknown;
  dirty: boolean;
  timer?: ReturnType<typeof setTimeout>;
  running?: Promise<void>;
  retries: number;
}

interface StatusError { status?: number; code?: string }
const statusOf = (e: unknown): number | undefined => (typeof e === "object" && e !== null ? (e as StatusError).status : undefined);
const same = (a: unknown, b: unknown) => { try { return JSON.stringify(a) === JSON.stringify(b); } catch { return false; } };

export interface ServerPreferenceStoreOptions {
  /** Quiet time after the last change of a key before it is sent. */
  debounceMs?: number;
  /** Wait before a transient failure (network, 5xx) is tried again; at most three tries per change. */
  retryMs?: number;
}

export function createServerPreferenceStore(local: PreferenceStore, options: ServerPreferenceStoreOptions = {}): PreferenceStore & PreferenceSync {
  const debounceMs = options.debounceMs ?? 400;
  const retryMs = options.retryMs ?? 5000;
  const slots = new Map<string, Slot>();
  const listeners = new Set<() => void>();
  const hints = new Map<string, readonly string[]>();
  let status: PreferenceSyncStatus = "idle";
  let transport: PreferenceTransport | null = null;
  let userId: string | null = null;
  let token = 0;
  /** The cache had no owner marker when it was adopted (interim device-local values from before W1-S6): only then may it be imported. A cache that already belonged to this user is the server's mirror, never a source. */
  let canImport = false;
  let loading: Promise<void> | null = null;

  // These presentation settings have no server registry entry. Isolate them per user on
  // this device and expose them only while that same user is signed in.
  const profileKeys = [PREFERENCE_KEYS.workspaceDisplay, PREFERENCE_KEYS.reportTabs] as const;
  const profileKey = (key: string, owner: string | null = userId) =>
    owner && profileKeys.some((candidate) => candidate === key) ? `profile.${encodeURIComponent(owner)}.${key}` : key;

  // Unacknowledged local choices (W1-S6 review 2): the cache keys the user changed whose server write has not been confirmed. Kept in the device cache, so a reload does not lose them.
  // The list belongs to ONE user ({uid, keys}): a list of anybody else is ignored, and only the attached user's changes are ever recorded.
  const pendingKeys = (): Set<string> => {
    const raw = local.get(PREFERENCE_PENDING_KEY) as { uid?: unknown; keys?: unknown } | undefined;
    if (!raw || typeof raw !== "object" || raw.uid !== userId || !Array.isArray(raw.keys)) return new Set();
    return new Set(raw.keys.filter((x): x is string => typeof x === "string" && BY_LOCAL.has(x)));
  };
  const writePending = (p: Set<string>) => { if (p.size === 0 || userId === null) local.remove(PREFERENCE_PENDING_KEY); else local.set(PREFERENCE_PENDING_KEY, { uid: userId, keys: [...p] }); };
  const addPending = (k: string) => { const p = pendingKeys(); if (!p.has(k)) { p.add(k); writePending(p); } };
  const ack = (s: Slot) => { if (s.dirty) return; const p = pendingKeys(); if (p.delete(s.mapping.localKey)) writePending(p); };

  const slot = (m: Mapping): Slot => {
    const id = mappingSlot(m);
    let s = slots.get(id);
    if (!s) { s = { mapping: m, dirty: false, retries: 0, owner: token }; slots.set(id, s); }
    return s;
  };
  const notify = () => { for (const l of [...listeners]) { try { l(); } catch { /* a listener never breaks the store */ } } };
  const active = () => status === "synced";

  function schedule(s: Slot, delay = debounceMs) {
    if (!active() || !transport) return;
    if (s.timer) clearTimeout(s.timer);
    s.timer = setTimeout(() => { s.timer = undefined; void run(s); }, delay);
  }

  function run(s: Slot): Promise<void> {
    if (s.owner !== token) return Promise.resolve();
    if (s.running) return s.running.then(() => (s.dirty && s.owner === token ? run(s) : undefined));
    s.running = send(s).finally(() => { s.running = undefined; });
    return s.running;
  }

  /** Brings the server row of one slot to the CURRENT local choice. Local reads happen at send time, so the latest choice is always what is written. */
  async function send(s: Slot): Promise<void> {
    const t = transport;
    const m = s.mapping;
    const mine = token;               // a user change (detach/attach) ends this send: a request of the previous user is never repeated under the next one
    if (!t || !active() || (m.screen !== undefined && !SCREEN.test(m.screen))) return;
    for (let attempt = 0; attempt < 4; attempt++) {
      if (mine !== token) return;
      s.dirty = false;
      const plan = m.compose(s.mirror?.doc, !!s.mirror, local.get(m.localKey), hints.get(m.screen ?? ""), s.base);
      if (plan === "skip") { if (!(m.needsUniverse && !hints.get(m.screen ?? ""))) ack(s); return; }   // nothing to send (or, for columns, the optional columns are not known yet: stays pending)
      if (plan.action === "put" && (!isValidServerPreference(m.serverKey, plan.value) || (s.mirror && same(plan.value, s.mirror.doc)))) { ack(s); return; }
      if (plan.action === "delete" && !s.mirror) { ack(s); return; }
      try {
        if (plan.action === "put") {
          const r = await t.put(m.serverKey, m.screen, plan.value, s.mirror?.revision ?? 0);
          if (mine !== token) return;   // the user changed while the request ran: nothing of it touches the cache or the slots of the next user
          s.mirror = { revision: r.revision, doc: plan.value };
          // Changed during the request (the merged result is not shown yet): the base is what was SENT from here, so a change made meanwhile (even an undone one) is a difference against it and items of other devices in the written document are never read as "removed here".
          s.base = m.mergeBack && s.dirty && plan.base !== undefined ? plan.base : plan.value;
          if (m.mergeBack && !s.dirty) {                 // the written document may hold items of other devices: show them
            const x = m.extract(plan.value, local.get(m.localKey));
            if (x && "set" in x && !same(local.get(m.localKey), x.set)) { local.set(m.localKey, x.set); notify(); }
          }
        } else {
          await t.remove(m.serverKey, m.screen, s.mirror!.revision);
          if (mine !== token) return;
          s.mirror = undefined; s.base = undefined;
        }
        if (mine !== token) return;
        s.retries = 0;
        ack(s);
        if (s.dirty) schedule(s);   // changed again while the request was in flight
        return;
      } catch (e) {
        if (mine !== token) return;
        const st = statusOf(e);
        if (st === 412) {            // someone else changed the row: reload it and apply the current local choice on top (loop)
          try { const cur = await t.get(m.serverKey, m.screen); if (mine !== token) return; s.mirror = cur ? { revision: cur.revision, doc: cur.value } : undefined; s.dirty = true; continue; }
          catch (e2) { if (mine !== token) return; failure(s, statusOf(e2)); return; }
        }
        if (st === 404 && plan.action === "delete") { s.mirror = undefined; ack(s); return; }
        failure(s, st);
        return;
      }
    }
    s.dirty = true;                  // repeated conflicts: stays pending for the next change or flush
  }

  function failure(s: Slot, st: number | undefined) {
    if (s.owner !== token) return;                                  // a slot of a previous user never changes the store of the next one
    if (st === 403) { stop("local"); return; }                      // refused (second factor not enrolled): the device-local store keeps working
    // 401 is transient here: `session_locked` (the session gate is closed during a lock or a company switch) or an ended session (the session end detaches the store); the change stays pending
    if (st !== undefined && st >= 400 && st < 500 && st !== 401 && st !== 408 && st !== 429) { ack(s); return; } // 400 (invalid), 409 (row limit) ...: this change stays local for good, nothing to retry
    s.dirty = true;                                                   // network error, 5xx, 408/429: tried again a few times, then at the next change
    if (s.retries < 3) { s.retries++; schedule(s, retryMs * s.retries); }
  }

  function stop(next: PreferenceSyncStatus) {
    status = next;
    for (const s of slots.values()) { if (s.timer) clearTimeout(s.timer); s.timer = undefined; }
  }

  /** Removes another user's cached values; true when anything was there (mounted consumers must then read again). */
  function wipeLocal(): boolean {
    const keys = [...Object.values(PREFERENCE_KEYS), ...BY_LOCAL.keys()];
    const had = keys.some((k) => local.get(k) !== undefined);
    clearWorkspacePreferences(local);
    return had;
  }

  /** The cache belongs to the attached user from here on: another user's values are wiped now (never visible, never imported, never written to this user's account); an unowned cache is the interim device-local one, to be imported once. */
  function adopt(uid: string) {
    const owner = local.get(PREFERENCE_OWNER_KEY);
    let had = false;
    if (typeof owner === "string" && owner !== uid) had = wipeLocal();
    else if (owner === undefined) local.set(PREFERENCE_IMPORT_KEY, uid);
    // Migrate only a cache known to belong to this user. An unattributed device cache
    // must not choose personal settings for the next person to sign in.
    if (owner === uid) for (const key of profileKeys) {
      const legacy = local.get(key);
      if (legacy !== undefined && local.get(profileKey(key, uid)) === undefined) local.set(profileKey(key, uid), legacy);
    }
    for (const key of profileKeys) local.remove(key);
    local.set(PREFERENCE_OWNER_KEY, uid);
    if (had) notify();
  }

  function applyRows(rows: ServerPreference[], uid: string) {
    const unsent = pendingKeys();                                  // the cache was adopted for this user at attach (another user's was wiped there)
    canImport = local.get(PREFERENCE_IMPORT_KEY) === uid;          // interim device-local values of this device that were never adopted
    let changed = false;
    const byId = new Map<string, ServerPreference>();
    for (const r of rows) if (!r.companyId) byId.set(slotOf(r.key, r.screen ?? undefined), r);   // company-scoped rows are not used by these keys
    for (const m of MAPPINGS) {
      const s = slot(m);
      const row = byId.get(mappingSlot(m));
      s.mirror = row && typeof row.revision === "number" && row.revision > 0 ? { revision: row.revision, doc: row.value } : undefined;
      if (row && s.mirror) {
        if (s.dirty) continue;                                       // the user changed it while loading: keep the local choice, written next with the loaded revision
        if (unsent.has(m.localKey)) { s.dirty = true; continue; }   // a choice that never reached the server: re-applied with the loaded revision
        if (!isValidServerPreference(m.serverKey, row.value)) continue;   // malformed: ignored (the next local change overwrites it)
        const x = m.extract(row.value, local.get(m.localKey));
        if (!x) continue;
        const before = local.get(m.localKey);
        s.base = row.value;
        if ("set" in x) { if (!same(before, x.set)) { local.set(m.localKey, x.set); changed = true; } }
        else if (before !== undefined) { local.remove(m.localKey); changed = true; }
      } else if (local.get(m.localKey) !== undefined && !s.dirty) {
        if (canImport || unsent.has(m.localKey)) { if (canImport) addPending(m.localKey); if (!m.needsUniverse) s.dirty = true; }     // one-time import of the interim device-local value (no server row yet)
        else if (m === MAP_STATUS) {                                 // only the status flag of the layout is a server value; the device-local regions stay
          const cur = local.get(m.localKey);
          if (isObj(cur) && isObj(cur.status) && cur.status.visible === true) { local.set(m.localKey, { ...cur, status: { ...cur.status, visible: false } }); changed = true; }
        } else { local.remove(m.localKey); changed = true; }          // the row is gone (cleared on another device): the default applies, a stale cache never brings it back
      }
    }
    local.remove(PREFERENCE_IMPORT_KEY);
    if (changed) notify();
  }

  const self: PreferenceStore & PreferenceSync = {
    get status() { return status; },
    get: (k) => local.get(profileKey(k)),
    set(k, v) { local.set(profileKey(k), v); touch(k); },
    remove(k) { local.remove(profileKey(k)); touch(k); },
    subscribe(l) { listeners.add(l); return () => { listeners.delete(l); }; },
    hintColumns(screen, optional) {
      hints.set(screen, [...optional]);
      const m = BY_LOCAL.get(viewColumnKey(screen as never));
      if (!m || !active()) return;
      const s = slot(m);
      const pending = pendingKeys().has(m.localKey);
      if (s.timer || s.running) return;
      if (pending || (canImport && !s.mirror && !s.dirty && local.get(m.localKey) !== undefined)) {   // a choice that never reached the server (row or not) and the lazy one-time import
        if (canImport && !pending) addPending(m.localKey);
        s.dirty = true; schedule(s);
      }
    },
    attach(t, uid) {
      if (status === "loading" && userId === uid && loading) return loading;   // the load in progress: callers wait for it (and then run their own follow-up)
      if (status === "synced" && userId === uid) return Promise.resolve();
      stop("loading"); token++; slots.clear();
      const mine = token;
      const previous = profileKeys.map((key) => local.get(profileKey(key)));
      transport = t; userId = uid;
      adopt(uid);
      if (profileKeys.some((key, index) => !same(previous[index], local.get(profileKey(key))))) notify();
      const p = load(t, uid, mine);
      loading = p;
      return p;
    },
    detach() {
      const hadProfile = profileKeys.some((key) => local.get(profileKey(key)) !== undefined);
      token++; stop("idle"); slots.clear(); transport = null; userId = null; loading = null;
      // The session ended: the cache is wiped and mounted consumers read again (the next user never sees it). The owner marker stays as a non-user sentinel, so the next attach wipes again and never imports.
      const had = wipeLocal();
      local.set(PREFERENCE_OWNER_KEY, "");
      canImport = false;
      if (had || hadProfile) notify();
    },
    async flush(key) {
      if (!active()) return false;
      for (let i = 0; i < 3; i++) {
        const pending = [...slots.values()].filter((s) => s.dirty || s.running || s.timer);
        if (pending.length === 0) break;
        await Promise.all(pending.map((s) => { if (s.timer) { clearTimeout(s.timer); s.timer = undefined; } return s.dirty || s.running ? run(s).catch(() => undefined) : undefined; }));
      }
      return active() && (key === undefined ? pendingKeys().size === 0 : !pendingKeys().has(key));
    },
  };

  async function load(t: PreferenceTransport, uid: string, mine: number): Promise<void> {
    {
      try {
        const rows = await t.list();
        if (mine !== token) return;
        status = "synced";
        applyRows(Array.isArray(rows) ? rows : [], uid);
        for (const s of slots.values()) if (s.dirty) schedule(s, 0);
      } catch {
        if (mine === token) { stop("local"); }                        // refused, offline or failing: device-local behaviour, unchanged
      }
    }
  }

  /** A local change: while a user is attached the matching server row is brought up to date after the debounce time. */
  function touch(k: string) {
    if (status === "idle") return;                                    // nobody signed in (for example the layout written at start-up): nothing to send, nothing pending
    const m = BY_LOCAL.get(k);
    if (!m) return;
    addPending(k);                                                    // until the server acknowledges it (also while device-local: the next load re-applies it)
    if (status === "local") return;
    const s = slot(m);
    s.dirty = true;
    if (status === "synced") schedule(s);
  }
  return self;
}
