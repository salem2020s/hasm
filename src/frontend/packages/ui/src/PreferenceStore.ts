import { VIEW_PREFERENCE_KEYS } from "./ViewPreferences";

/**
 * Preference store seam (Workspace plan W1-S2). Presentation preferences (layout flags only) are read and written through this interface, so the
 * interim device-local adapter below can later be replaced by the server-backed per-user store (owner decision P1: system table `user_preference`,
 * `/api/v1/me/preferences`) without touching any screen. Values are plain JSON; every consumer validates what it reads (a store is untrusted input).
 * Preferences are presentation only: they never grant, reveal or hide a permission-controlled feature, and nothing here is accounting data.
 */
export interface PreferenceStore {
  /** Returns the stored value, or `undefined` when absent or unreadable. Never throws. */
  get(key: string): unknown;
  /** Stores a JSON-serializable value. Best effort; never throws. */
  set(key: string, value: unknown): void;
  remove(key: string): void;
  /**
   * Optional (server-backed store, W1-S6): `listener` is called after VALUES CHANGED FROM OUTSIDE this component (the server answer after sign-in replaced local ones), so a mounted
   * consumer can read again. Not called for the consumer's own `set`/`remove`. Returns the unsubscribe function.
   */
  subscribe?(listener: () => void): () => void;
  /** Optional (server-backed store): the optional (hideable) column keys of a screen, so a hidden-columns choice can be stored as the visible set the server schema expects. */
  hintColumns?(screen: string, optional: readonly string[]): void;
}

/** Known keys. A key belongs to exactly one consumer. */
export const PREFERENCE_KEYS = {
  workspaceLayout: "workspace.layout",
  workspaceFocus: "workspace.focus",
  /** Which panels share the secondary region (Learning Mode, Information panel): `{ learning, info }` booleans (W2-S2). */
  workspacePanels: "workspace.panels",
  /** The signed-in user's saved interface language (W1-S6): a local cache of the server preference `language`; the device key `hasm.locale` of the login screen is separate. */
  language: "user.language",
  /** Favorite and recently visited page ids of the signed-in user (W2-S4): `{ favorites: string[], recents: string[] }`; a local cache of the server preference `favorites` (global scope). */
  favorites: "workspace.favorites",
  /** Which panels share the bottom region (Calculator, Widgets): `{ calculator, widgets }` booleans (W2-S6). Device-local cache: no server registry key. */
  workspaceBottom: "workspace.bottom",
  /** Pinned commands of the pinned-commands menu (R5-4a): `{ v: 1, ids: string[] }` of command ids only. Device-local cache: no server registry key (a per-user server copy is R5-4b). Wiped at sign-out and on a user change like every key here. */
  quickAccess: "workspace.quickAccess",
  /** The calculator's window (UI slice 5): `{ mode: "docked" | "floating", end?, top? }` (px offsets of the floating window from the workspace's inline-end and top edges; absent = the default place). Device-local cache: no server registry key. */
  calculator: "workspace.calculator",
  /** The widgets the user chose and their order (W2-S6): `{ ids: string[] }`; absent = the default (every available widget). Device-local cache: no server registry key. */
  workspaceWidgets: "workspace.widgets",
  /** Text size and density `{ textSize, density }` (W1-S5, D-309). Device-local, scoped to the signed-in user. No server registry key yet. */
  workspaceDisplay: "workspace.display",
  /** Last selected tab of opt-in read-only screens. Device-local and scoped to the signed-in user. */
  reportTabs: "workspace.reportTabs",
  /** Walkthroughs the user dismissed (W4-S1, owner decision 2026-12-01): `{ dismissed: string[] }` of tour ids only. NOT progress tracking: no completion, step, count or time is stored. A local cache of the server preference `tours` (global scope, a set that only grows). */
  tours: "workspace.tours",
  /** Rows per page of paged lists (UI slice 4c, D-365): one of 25/50/100/200 (absent = 50). A local cache of the server preference `pageSize` (global scope). */
  pageSize: "user.pageSize",
  /**
   * The four independent per-user learning choices (UI slice 6a, D-368): plain booleans, each its own key, none implying another. Absent = never chosen = OFF. Local caches of the server preferences
   * `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit` (global scope). Presentation consent only; never progress, never business input.
   */
  learningMode: "learning.mode",
  learningGuided: "learning.guided",
  learningFieldHelp: "learning.fieldHelp",
  learningFirstVisit: "learning.firstVisit",
  /** Device-local marker (no server key): the interim `workspace.panels.learning` opt-in was already considered for this signed-in user (D-368), so it is never read as an opt-in again. Wiped at sign-out with everything else. */
  learningMigrated: "learning.migrated",
} as const;

/** The learning choices as [local cache key, server registry key] pairs, in the order shown to the user. */
export const LEARNING_PREFERENCES = [
  ["mode", PREFERENCE_KEYS.learningMode, "learningMode"],
  ["guided", PREFERENCE_KEYS.learningGuided, "learningGuided"],
  ["fieldHelp", PREFERENCE_KEYS.learningFieldHelp, "learningFieldHelp"],
  ["firstVisit", PREFERENCE_KEYS.learningFirstVisit, "learningFirstVisit"],
] as const;
export type LearningSettingName = (typeof LEARNING_PREFERENCES)[number][0];

/** Local marker: the user the cached values belong to (W1-S6). A different user signing in on the same device profile never inherits the cache. */
export const PREFERENCE_OWNER_KEY = "__owner";
/** Local list of cache keys whose last change the server has not acknowledged yet (W1-S6): re-applied at the next load instead of being replaced by the server value. */
export const PREFERENCE_PENDING_KEY = "__pending";
/** Local marker: the interim device-local values still to be imported for this user (the id), cleared after a successful load. */
export const PREFERENCE_IMPORT_KEY = "__import";

export function createMemoryPreferenceStore(initial: Record<string, unknown> = {}): PreferenceStore & { snapshot(): Record<string, unknown> } {
  const m = new Map<string, unknown>(Object.entries(initial));
  return { get: (k) => m.get(k), set: (k, v) => { m.set(k, v); }, remove: (k) => { m.delete(k); }, snapshot: () => Object.fromEntries(m) };
}

/**
 * Interim adapter: `localStorage` of this device/browser profile. NOT per user (all users of the same profile share it) and not synchronized
 * between devices; the server-backed store replaces it. Every access is guarded: storage can be unavailable (private window, blocked site data).
 */
export function createLocalPreferenceStore(prefix = "hasm.pref.v1."): PreferenceStore {
  const storage = (): Storage | null => { try { return typeof window !== "undefined" ? window.localStorage : null; } catch { return null; } };
  return {
    get(key) {
      try { const raw = storage()?.getItem(prefix + key); return raw == null ? undefined : JSON.parse(raw); } catch { return undefined; }
    },
    set(key, value) { try { storage()?.setItem(prefix + key, JSON.stringify(value)); } catch { /* best effort */ } },
    remove(key) { try { storage()?.removeItem(prefix + key); } catch { /* best effort */ } },
  };
}

/** Removes the cached workspace preference keys (layout flags, Focus Mode, view choices, cached language) from a DEVICE-LOCAL store only (never from the server store: that would delete the user's server rows); used at sign-out so a shared device profile does not carry them to the next user. Other keys (UI language) are untouched. */
export function clearWorkspacePreferences(store: PreferenceStore): void {
  for (const k of Object.values(PREFERENCE_KEYS)) store.remove(k);
  for (const k of VIEW_PREFERENCE_KEYS) store.remove(k); // collapsed filters and hidden columns (W1-S3)
  store.remove(PREFERENCE_OWNER_KEY);
  store.remove(PREFERENCE_PENDING_KEY);
  store.remove(PREFERENCE_IMPORT_KEY);
}
