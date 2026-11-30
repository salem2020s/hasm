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

export interface RegionSpec { title: string; content: ReactNode }
type Specs = Partial<Record<WorkspaceRegionName, RegionSpec>>;

export interface WorkspaceActions {
  show(name: WorkspaceRegionName): void;
  hide(name: WorkspaceRegionName): void;
  toggle(name: WorkspaceRegionName): void;
  collapse(name: WorkspaceRegionName): void;
  expand(name: WorkspaceRegionName): void;
  setSize(name: WorkspaceRegionName, size: number): void;
  /** Reset one region (or all) to the default: hidden, expanded, initial size. */
  reset(name?: WorkspaceRegionName): void;
  /**
   * Registers content for a region. Registrants form a stack per region: the most recent one is shown and, when it is removed, the previous one is
   * restored. `update` replaces this registrant's content in place (keeps its stack position). Prefer `useWorkspaceRegion`.
   */
  register(name: WorkspaceRegionName, spec: RegionSpec): { update(spec: RegionSpec): void; remove(): void };
  /** Pointer resizing: layout changes are not persisted while a drag is in progress; `endResize` persists the final state once. */
  beginResize(): void;
  endResize(): void;
}
export interface WorkspaceApi extends WorkspaceActions { layout: WorkspaceLayoutState }

const ActionsCtx = createContext<WorkspaceActions | null>(null);
const LayoutCtx = createContext<{ layout: WorkspaceLayoutState; order: WorkspaceRegionName[] } | null>(null);
const SpecsCtx = createContext<Specs>({});

export function WorkspaceLayoutProvider({ storage, children }: { storage?: WorkspaceLayoutStorage; children: ReactNode }) {
  const [layout, setLayout] = useState<WorkspaceLayoutState>(() => {
    try { return sanitize(storage?.load()); } catch { return defaultWorkspaceLayout(); }
  });
  /** Most recently shown first: on narrow screens only the latest of secondary/bottom is the open drawer. */
  const [order, setOrder] = useState<WorkspaceRegionName[]>([]);
  const [stacks, setStacks] = useState<Partial<Record<WorkspaceRegionName, { id: number; spec: RegionSpec }[]>>>({});
  const nextId = useRef(0);
  const resizing = useRef(false);
  const specs = useMemo<Specs>(() => {
    const out: Specs = {};
    for (const n of ["secondary", "bottom", "status"] as const) { const st = stacks[n]; if (st && st.length) out[n] = st[st.length - 1]!.spec; }
    return out;
  }, [stacks]);
  const storageRef = useRef(storage);
  storageRef.current = storage;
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
      reset: (n) => {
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

  const layoutValue = useMemo(() => ({ layout, order }), [layout, order]);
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
  return useMemo(() => ({ ...a, layout: l.layout }), [a, l.layout]);
}

/** Registers `content` for a region while the calling component is mounted. It does not show the region (use `useWorkspace().show`). */
export function useWorkspaceRegion(name: WorkspaceRegionName, spec: RegionSpec): void {
  const a = useContext(ActionsCtx);
  if (!a) throw new Error("useWorkspaceRegion must be used inside WorkspaceLayoutProvider");
  const { title, content } = spec;
  const handle = useRef<ReturnType<typeof a.register> | null>(null);
  useLayoutEffect(() => { // one stack entry per mounted registrant
    const h = a.register(name, { title, content });
    handle.current = h;
    return () => { handle.current = null; h.remove(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- content updates go through `update` below so the stack position is kept
  }, [a, name]);
  const first = useRef(true);
  useLayoutEffect(() => { if (first.current) { first.current = false; return; } handle.current?.update({ title, content }); }, [title, content]);
}

/** Internal: used by AppShell. Null when no provider is present, so the shell works without a workspace layout. */
export function useWorkspaceInternal() {
  const a = useContext(ActionsCtx), l = useContext(LayoutCtx), specs = useContext(SpecsCtx);
  return a && l ? { actions: a, layout: l.layout, order: l.order, specs } : null;
}
