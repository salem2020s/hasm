import { PREFERENCE_KEYS, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { createContext, lazy, Suspense, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useAuth } from "../auth";
import { pageIdForRoute, TOUR_PAGE_IDS } from "../learning/registry";
import { useLearningSettings } from "../learning/settings";
import type { Tour } from "../learning/tours";
import { useRoute } from "../router";

const TourOverlay = lazy(() => import("./TourOverlay"));

/** Where a tour step points: the element carrying `data-tour="<id>"`. */
export const findTarget = (id: string): HTMLElement | null => document.querySelector<HTMLElement>(`[data-tour="${CSS.escape(id)}"]`);

/** True when the element can be seen: not in an inactive tab panel, a collapsed section or a `display:none` / `visibility:hidden` subtree. Uses the browser's own check where it exists, an ancestor walk otherwise. */
export function isShown(el: HTMLElement): boolean {
  if (typeof el.checkVisibility === "function") return el.checkVisibility({ visibilityProperty: true });
  for (let n: HTMLElement | null = el; n; n = n.parentElement) {
    if (n.hidden) return false;
    const st = getComputedStyle(n);
    if (st.display === "none" || st.visibility === "hidden") return false;
  }
  return true;
}
/** A visible target for a `data-tour` id, or null (missing or hidden). */
export const findShownTarget = (id: string): HTMLElement | null => { const el = findTarget(id); return el && isShown(el) ? el : null; };

interface TourApi {
  /** Tours of the current page the user may take (a tour with no showable step is not listed). Empty until the tour content is loaded. */
  available: readonly Tour[];
  /** The Help menu is worth offering: the page has a walkthrough (known without loading any tour content) and, once the content is loaded, one can be shown now. */
  hasTours: boolean;
  /** The tour content is loaded (or was supplied). */
  ready: boolean;
  /** An explicit orientation request (the Help menu was opened): loads the tour content if it is not loaded yet. */
  request(): void;
  /** Starts (or restarts) a tour from its first showable step. `returnFocus` is where focus goes when it ends. */
  start(id: string, returnFocus?: HTMLElement | null): void;
  isDismissed(id: string): boolean;
  dismiss(id: string): void;
  active: string | null;
}
const Ctx = createContext<TourApi | null>(null);
export const useTours = (): TourApi | null => useContext(Ctx);

const TOUR_ID = /^[A-Za-z][A-Za-z0-9_.-]{0,63}$/;
const MAX_DISMISSED = 20;
/** Reads the stored dismissed ids: the store is untrusted input, only identifier-shaped strings in an array count (the same rule as the server). */
function readDismissed(v: unknown): string[] {
  const d = v && typeof v === "object" ? (v as { dismissed?: unknown }).dismissed : undefined;
  return Array.isArray(d) ? [...new Set(d.filter((x): x is string => typeof x === "string" && TOUR_ID.test(x)))].slice(-MAX_DISMISSED) : [];
}

/**
 * Walkthrough engine state (W4-S1), shared by Web and Tauri. The active tour lives in memory only and ends on a route change, a company switch or sign-out (the shell remounts).
 * The only thing stored is the list of dismissed tour ids (so a tour is not offered again); there is no progress, completion or usage record. The engine imports no API client.
 * The tour CONTENT is a lazy chunk (UI slice 6a): it is requested only when First-visit suggestions are on or the user opens the Help menu; with both off nothing is loaded and no DOM observer runs.
 * `tours` (tests) supplies the content directly.
 */
export function TourProvider({ children, tours: supplied }: { children: ReactNode; tours?: readonly Tour[] }) {
  const { settings } = useLearningSettings();
  const [requested, setRequested] = useState(false);
  const [loaded, setLoaded] = useState<readonly Tour[] | null>(null);
  const wanted = supplied === undefined && (settings.firstVisit || requested);
  useEffect(() => {
    if (!wanted || loaded) return;
    let live = true;
    void import("../learning/tours").then((m) => { if (live) setLoaded(m.TOURS); }, () => undefined);
    return () => { live = false; };
  }, [wanted, loaded]);
  const tours = useMemo<readonly Tour[]>(() => supplied ?? loaded ?? [], [supplied, loaded]);
  const request = useCallback(() => setRequested(true), []);
  const auth = useAuth();
  const route = useRoute();
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const pageId = pageIdForRoute(route);
  const [active, setActive] = useState<string | null>(null);
  const launcher = useRef<HTMLElement | null>(null);
  const read = useCallback((): string[] => { try { return readDismissed(store?.get(PREFERENCE_KEYS.tours)); } catch { return []; } }, [store]);
  const [dismissed, setDismissed] = useState<string[]>(read);
  useEffect(() => { if (version > 0) setDismissed(read()); }, [version, read]);

  const permitted = useCallback((t: Tour) => t.steps.some((s) => !s.requiresPermission || auth.can(s.requiresPermission)), [auth]);
  // A tour is offered only when some step could be shown right now: permitted AND its control is on the screen (W4-S2: a view-only user is never offered a form tour whose form cannot open).
  const showableNow = useCallback((): string => tours.filter((t) => t.pageId === pageId && t.steps.some((s) => (!s.requiresPermission || auth.can(s.requiresPermission)) && findShownTarget(s.target) !== null)).map((t) => t.id).join("|"), [tours, pageId, auth]);
  const [present, setPresent] = useState(showableNow);
  useEffect(() => {
    if (tours.length === 0) { setPresent((cur) => (cur === "" ? cur : "")); return; }   // nothing loaded: no observer, nothing to look for
    let frame = 0;
    const refresh = () => { frame = 0; const next = showableNow(); setPresent((cur) => (cur === next ? cur : next)); };
    refresh();
    const schedule = () => { if (!frame) frame = window.setTimeout(refresh, 0); };   // a timer, not an animation frame: no frame is requested for a page that is merely navigated
    const mo = new MutationObserver(schedule);
    mo.observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["hidden", "style", "class", "aria-hidden", "data-tour"] });
    return () => { mo.disconnect(); if (frame) clearTimeout(frame); };
  }, [showableNow, tours]);
  const available = useMemo(() => tours.filter((t) => t.pageId === pageId && permitted(t) && present.split("|").includes(t.id)), [tours, pageId, permitted, present]);

  useEffect(() => { setActive(null); }, [route]);                                                // a tour ends when the page changes
  const dismissedRef = useRef(dismissed);
  dismissedRef.current = dismissed;
  const dismiss = useCallback((id: string) => {
    const cur = dismissedRef.current;
    if (cur.includes(id)) return;
    const next = [...cur, id].slice(-MAX_DISMISSED);
    dismissedRef.current = next;
    setDismissed(next);
    try { store?.set(PREFERENCE_KEYS.tours, { dismissed: next }); } catch { /* best effort */ }
  }, [store]);
  const start = useCallback((id: string, returnFocus?: HTMLElement | null) => {
    if (!available.some((t) => t.id === id)) return;
    launcher.current = returnFocus ?? (document.activeElement instanceof HTMLElement ? document.activeElement : null);
    setActive(id);
  }, [available]);

  const hasTours = tours.length > 0 ? available.length > 0 : !!pageId && TOUR_PAGE_IDS.includes(pageId);
  const api = useMemo<TourApi>(() => ({ available, hasTours, ready: tours.length > 0, request, start, isDismissed: (id) => dismissed.includes(id), dismiss, active }), [available, hasTours, tours, request, start, dismissed, dismiss, active]);
  const tour = active ? tours.find((t) => t.id === active && t.pageId === pageId && permitted(t)) : undefined;
  return (
    <Ctx.Provider value={api}>
      {children}
      {tour && <Suspense fallback={null}><TourOverlay tour={tour} onEnd={(d) => { setActive(null); if (d) dismiss(tour.id); const el = launcher.current; launcher.current = null; requestAnimationFrame(() => el?.isConnected && el.focus()); }} /></Suspense>}
    </Ctx.Provider>
  );
}
