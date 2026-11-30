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
  /** Registers content for a region; returns the unregister function. Prefer `useWorkspaceRegion`. */
  register(name: WorkspaceRegionName, spec: RegionSpec): () => void;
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
  const [specs, setSpecs] = useState<Specs>({});
  const storageRef = useRef(storage);
  storageRef.current = storage;
  const layoutRef = useRef(layout);
  layoutRef.current = layout;

  useEffect(() => { try { storageRef.current?.save(layout); } catch { /* persistence is best effort */ } }, [layout]);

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
        setSpecs((s) => ({ ...s, [n]: spec }));
        return () => setSpecs((s) => {
          if (s[n] !== spec) return s;
          const rest = { ...s };
          delete rest[n];
          return rest;
        });
      },
    };
  }, [patch]);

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
  useLayoutEffect(() => a.register(name, { title, content }), [a, name, title, content]);
}

/** Internal: used by AppShell. Null when no provider is present, so the shell works without a workspace layout. */
export function useWorkspaceInternal() {
  const a = useContext(ActionsCtx), l = useContext(LayoutCtx), specs = useContext(SpecsCtx);
  return a && l ? { actions: a, layout: l.layout, order: l.order, specs } : null;
}
