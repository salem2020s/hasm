import { createContext, useContext, useEffect, useMemo, useSyncExternalStore, type ReactNode } from "react";

/**
 * The View toggles (Calculator, Information panel) live inside the workspace provider, in the hooks that own their state. This bridge only PUBLISHES the existing handlers of the View menu
 * so that another surface (the pinned-commands menu) can call the very same function; it owns no state and adds no behaviour. Without a workspace nothing is published and the pins are absent.
 */
export type PublishedView = Partial<Record<"calculator" | "info", () => void>>;
export interface ViewActionsBridge { publish(v: PublishedView): void; get(): PublishedView; subscribe(l: () => void): () => void }

export function createViewActionsBridge(): ViewActionsBridge {
  let cur: PublishedView = {};
  const ls = new Set<() => void>();
  return {
    publish(v) { const same = Object.keys(v).sort().join() === Object.keys(cur).sort().join(); cur = v; if (!same) ls.forEach((l) => l()); },
    get: () => cur,
    subscribe(l) { ls.add(l); return () => { ls.delete(l); }; },
  };
}
const Ctx = createContext<ViewActionsBridge | null>(null);
export function ViewActionsProvider({ children }: { children: ReactNode }) {
  const b = useMemo(createViewActionsBridge, []);
  return <Ctx.Provider value={b}>{children}</Ctx.Provider>;
}
/** Called by the View menu: re-publishes the current handlers every render (the handlers close over fresh state) and withdraws them on unmount. */
export function usePublishViewActions(v: PublishedView): void {
  const b = useContext(Ctx);
  useEffect(() => { b?.publish(v); });
  useEffect(() => () => b?.publish({}), [b]);
}
/** Called by the pinned-commands menu: the bridge itself (read at the moment of choosing) and a re-render when the set of published actions changes. */
export function useViewActionsBridge(): ViewActionsBridge | null {
  const b = useContext(Ctx);
  useSyncExternalStore(b?.subscribe ?? (() => () => {}), () => (b ? Object.keys(b.get()).sort().join() : ""), () => "");
  return b;
}
