import { PREFERENCE_KEYS, type PreferenceStore } from "./PreferenceStore";
import { createContext, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";

/**
 * Workspace layout state (Workspace plan W1-S1). Regions around the always-present main content:
 * - secondary: optional contextual sidebar at the inline-END edge (right in LTR, left in RTL: the side opposite to the primary navigation),
 * - bottom: optional panel under the content,
 * - status: optional one-line status bar.
 * Nothing is visible by default, so existing screens are unchanged. State lives in memory; a small `WorkspaceLayoutStorage` interface lets the
 * preference store (W1-S2) plug in later. Features register region content with `useWorkspaceRegion`; they never touch the main content.
 */
export type WorkspaceRegionName = "secondary" | "bottom" | "status";

export interface RegionState { visible: boolean; collapsed: boolean; size: number }
export type WorkspaceLayoutState = Record<WorkspaceRegionName, RegionState>;

/** Sizes in CSS px: width for secondary, height for bottom (status has a fixed one-line height). */
export const REGION_LIMITS = {
  secondary: { min: 240, max: 640, initial: 320, step: 16 },
  bottom: { min: 120, max: 480, initial: 200, step: 16 },
  status: { min: 0, max: 0, initial: 0, step: 0 },
} as const;

export const defaultWorkspaceLayout = (): WorkspaceLayoutState => ({
  secondary: { visible: false, collapsed: false, size: REGION_LIMITS.secondary.initial },
  bottom: { visible: false, collapsed: false, size: REGION_LIMITS.bottom.initial },
  status: { visible: false, collapsed: false, size: 0 },
});

export const clampRegionSize = (name: WorkspaceRegionName, size: number): number => {
  const { min, max, initial } = REGION_LIMITS[name];
  if (name === "status") return 0;
  if (!Number.isFinite(size)) return initial;
  return Math.min(max, Math.max(min, Math.round(size)));
};

/** Persistence seam for W1-S2 (preference store). Implementations must never throw into the layout (the provider also guards with try/catch). */
export interface WorkspaceLayoutStorage {
  load(): Partial<Record<WorkspaceRegionName, Partial<RegionState>>> | null | undefined;
  save(state: WorkspaceLayoutState): void;
}
export function createMemoryLayoutStorage(initial?: WorkspaceLayoutState): WorkspaceLayoutStorage & { snapshot(): WorkspaceLayoutState | undefined } {
  let held = initial;
  return { load: () => held, save: (s) => { held = s; }, snapshot: () => held };
}

function sanitize(raw: ReturnType<WorkspaceLayoutStorage["load"]>): WorkspaceLayoutState {
  const out = defaultWorkspaceLayout();
  if (!raw || typeof raw !== "object") return out;
  for (const name of ["secondary", "bottom", "status"] as const) {
    const r = raw[name];
    if (!r || typeof r !== "object") continue;
    out[name] = {
      visible: r.visible === true,
      collapsed: name !== "status" && r.collapsed === true,
      size: typeof r.size === "number" ? clampRegionSize(name, r.size) : out[name].size,
    };
  }
  return out;
}

export interface RegionSpec { title: string; content: ReactNode; /** Tool bay only: closes the tool (shown as a close control in the bay). The tool's owner decides what closing means. */ onClose?: () => void }
/** The tool bay (RM-4) is not a layout region: it is the slot under the Learning/Information tabs in the inline-end column. It has no persisted flag; it exists while a tool is registered. */
export type WorkspaceSpecName = WorkspaceRegionName | "tools";
type Specs = Partial<Record<WorkspaceSpecName, RegionSpec>>;

export interface WorkspaceActions {
  show(name: WorkspaceRegionName): void;
  hide(name: WorkspaceRegionName): void;
  toggle(name: WorkspaceRegionName): void;
  collapse(name: WorkspaceRegionName): void;
  expand(name: WorkspaceRegionName): void;
  setSize(name: WorkspaceRegionName, size: number): void;
  /**
   * Focus Mode (W1-S2): temporarily hides the optional chrome (navigation sidebar, secondary and bottom regions, status bar) WITHOUT changing the
   * layout state, so turning it off restores exactly the previous layout. The top bar (company, user, View menu), the page content and every
   * validation message, total, approval state, security notice and Save/Cancel are never hidden by it.
   */
  setFocusMode(on: boolean): void;
  toggleFocusMode(): void;
  /** Reset one region (or all) to the default: hidden, expanded, initial size. Resetting all also turns Focus Mode off. */
  reset(name?: WorkspaceRegionName): void;
  /**
   * Registers content for a region. Registrants form a stack per region: the most recent one is shown and, when it is removed, the previous one is
   * restored. `update` replaces this registrant's content in place (keeps its stack position). Prefer `useWorkspaceRegion`.
   */
  register(name: WorkspaceSpecName, spec: RegionSpec): { update(spec: RegionSpec): void; remove(): void };
  /** Pointer resizing: layout changes are not persisted while a drag is in progress; `endResize` persists the final state once. */
  beginResize(): void;
  endResize(): void;
}
export interface WorkspaceApi extends WorkspaceActions { layout: WorkspaceLayoutState; focusMode: boolean }

const ActionsCtx = createContext<WorkspaceActions | null>(null);
const LayoutCtx = createContext<{ layout: WorkspaceLayoutState; order: WorkspaceRegionName[]; focusMode: boolean } | null>(null);
const SpecsCtx = createContext<Specs>({});

/** Adapts a `PreferenceStore` to the layout persistence seam. The stored value is validated by `sanitize` on load (never trusted). */
export function preferenceLayoutStorage(store: PreferenceStore): WorkspaceLayoutStorage {
  return { load: () => store.get(PREFERENCE_KEYS.workspaceLayout) as ReturnType<WorkspaceLayoutStorage["load"]>, save: (s) => store.set(PREFERENCE_KEYS.workspaceLayout, s) };
}

/** `preferences` persists the layout flags and Focus Mode; `storage` (layout only) is the lower-level seam and wins for the layout when both are given. */
export function WorkspaceLayoutProvider({ storage, preferences, children }: { storage?: WorkspaceLayoutStorage; preferences?: PreferenceStore; children: ReactNode }) {
  const layoutStorage = storage ?? (preferences ? preferenceLayoutStorage(preferences) : undefined);
  const [layout, setLayout] = useState<WorkspaceLayoutState>(() => {
    try { return sanitize(layoutStorage?.load()); } catch { return defaultWorkspaceLayout(); }
  });
  const [focusMode, setFocus] = useState<boolean>(() => { try { return preferences?.get(PREFERENCE_KEYS.workspaceFocus) === true; } catch { return false; } });
  // Values that changed from outside (the server answer after sign-in, W1-S6) are read again; a drag in progress is never interrupted.
  useEffect(() => preferences?.subscribe?.(() => {
    try {
      if (!resizing.current) { const next = sanitize(storageRef.current?.load()); setLayout((cur) => (JSON.stringify(cur) === JSON.stringify(next) ? cur : next)); }
      setFocus(preferences.get(PREFERENCE_KEYS.workspaceFocus) === true);
    } catch { /* best effort */ }
  }), [preferences]);
  const focusRef = useRef(focusMode);
  focusRef.current = focusMode;
  const preferencesRef = useRef(preferences);
  preferencesRef.current = preferences;
  useEffect(() => { try { if (focusMode) preferencesRef.current?.set(PREFERENCE_KEYS.workspaceFocus, true); else preferencesRef.current?.remove(PREFERENCE_KEYS.workspaceFocus); } catch { /* best effort */ } }, [focusMode]);
  /** Most recently shown first: on narrow screens only the latest of secondary/bottom is the open drawer. */
  const [order, setOrder] = useState<WorkspaceRegionName[]>([]);
  const [stacks, setStacks] = useState<Partial<Record<WorkspaceSpecName, { id: number; spec: RegionSpec }[]>>>({});
  const nextId = useRef(0);
  const resizing = useRef(false);
  const specs = useMemo<Specs>(() => {
    const out: Specs = {};
    for (const n of ["secondary", "bottom", "status", "tools"] as const) { const st = stacks[n]; if (st && st.length) out[n] = st[st.length - 1]!.spec; }
    return out;
  }, [stacks]);
  const storageRef = useRef(layoutStorage);
  storageRef.current = layoutStorage;
  const layoutRef = useRef(layout);
  layoutRef.current = layout;

  const persist = useCallback((state: WorkspaceLayoutState) => { try { storageRef.current?.save(state); } catch { /* persistence is best effort */ } }, []);
  // Saved after every committed change, but not on every pointer move of a drag (the adapter persists once, on release).
  useEffect(() => { if (!resizing.current) persist(layout); }, [layout, persist]);

  const patch = useCallback((name: WorkspaceRegionName, p: Partial<RegionState>) =>
    setLayout((l) => ({ ...l, [name]: { ...l[name], ...p } })), []);

  const actions = useMemo<WorkspaceActions>(() => {
    const show = (n: WorkspaceRegionName) => { patch(n, { visible: true }); setOrder((o) => [n, ...o.filter((x) => x !== n)]); };
    const hide = (n: WorkspaceRegionName) => { patch(n, { visible: false }); setOrder((o) => o.filter((x) => x !== n)); };
    return {
      show,
      hide,
      toggle: (n) => (layoutRef.current[n].visible ? hide(n) : show(n)),
      collapse: (n) => { if (n !== "status") patch(n, { collapsed: true }); },
      expand: (n) => patch(n, { collapsed: false }),
      setSize: (n, size) => { if (n !== "status") patch(n, { size: clampRegionSize(n, size) }); },
      setFocusMode: (on) => setFocus(on === true),
      toggleFocusMode: () => setFocus(!focusRef.current),
      reset: (n) => {
        if (!n) setFocus(false);
        const d = defaultWorkspaceLayout();
        setLayout((l) => (n ? { ...l, [n]: d[n] } : d));
        setOrder((o) => (n ? o.filter((x) => x !== n) : []));
      },
      register: (n, spec) => {
        const id = nextId.current++;
        setStacks((s) => ({ ...s, [n]: [...(s[n] ?? []), { id, spec }] }));
        return {
          update: (next) => setStacks((s) => ({ ...s, [n]: (s[n] ?? []).map((e) => (e.id === id ? { id, spec: next } : e)) })),
          remove: () => setStacks((s) => ({ ...s, [n]: (s[n] ?? []).filter((e) => e.id !== id) })),
        };
      },
      beginResize: () => { resizing.current = true; },
      endResize: () => { if (resizing.current) { resizing.current = false; persist(layoutRef.current); } },
    };
  }, [patch, persist]);

  const layoutValue = useMemo(() => ({ layout, order, focusMode }), [layout, order, focusMode]);
  return (
    <ActionsCtx.Provider value={actions}>
      <LayoutCtx.Provider value={layoutValue}>
        <SpecsCtx.Provider value={specs}>{children}</SpecsCtx.Provider>
      </LayoutCtx.Provider>
    </ActionsCtx.Provider>
  );
}

/** Layout state plus actions. Throws outside a provider (features sit under the provider that wraps the AppShell). */
export function useWorkspace(): WorkspaceApi {
  const a = useContext(ActionsCtx), l = useContext(LayoutCtx);
  if (!a || !l) throw new Error("useWorkspace must be used inside WorkspaceLayoutProvider");
  return useMemo(() => ({ ...a, layout: l.layout, focusMode: l.focusMode }), [a, l.layout, l.focusMode]);
}

/** Registers `content` for a region while the calling component is mounted. It does not show the region (use `useWorkspace().show`). */
export function useWorkspaceRegion(name: WorkspaceRegionName, spec: RegionSpec): void { useSpec(name, spec); }

/**
 * Occupies the tool bay of the inline-end column while `spec` is non-null (RM-4). The column opens for the tool even when Learning Mode and the Information Panel are off, and closing
 * the tool (null) leaves it. The bay itself is persistent-state free: the tool's owner decides when it is present. Several tools stack (the most recent shown).
 */
export function useWorkspaceToolBay(spec: RegionSpec | null): void { useSpec("tools", spec); }

function useSpec(name: WorkspaceSpecName, specIn: RegionSpec | null): void {
  const spec = specIn ?? { title: "", content: null };
  const onClose = spec.onClose;
  const present = specIn !== null;
  const a = useContext(ActionsCtx);
  if (!a) throw new Error("useWorkspaceRegion must be used inside WorkspaceLayoutProvider");
  const { title, content } = spec;
  const handle = useRef<ReturnType<typeof a.register> | null>(null);
  useLayoutEffect(() => { // one stack entry per mounted registrant
    if (!present) return;
    const h = a.register(name, { title, content, onClose });
    handle.current = h;
    return () => { handle.current = null; h.remove(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- content updates go through `update` below so the stack position is kept
  }, [a, name, present]);
  const first = useRef(true);
  useLayoutEffect(() => { if (first.current) { first.current = false; return; } handle.current?.update({ title, content, onClose }); }, [title, content, onClose]);
}

/** Internal: used by AppShell. Null when no provider is present, so the shell works without a workspace layout. */
export function useWorkspaceInternal() {
  const a = useContext(ActionsCtx), l = useContext(LayoutCtx), specs = useContext(SpecsCtx);
  return a && l ? { actions: a, layout: l.layout, order: l.order, focusMode: l.focusMode, specs } : null;
}
