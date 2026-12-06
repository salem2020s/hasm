import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent, type ReactNode } from "react";
import { useI18n } from "./i18n";
import { WorkspaceFrame } from "./WorkspaceFrame";
import { useWorkspaceInternal } from "./WorkspaceLayout";
import { computeAdaptiveLayout, type BottomMode, type NavMode, type SecondaryMode } from "./adaptiveLayout";
import { lockBodyScroll } from "./scrollLock";

interface Props {
  /** Brand block at the top of the sidebar. */
  brand: ReactNode;
  /** Sidebar navigation (a vertical CascadingMenu). */
  nav: ReactNode;
  /** Compact header content (company, user, language, sign out). */
  header: ReactNode;
  children: ReactNode;
}

/** Same breakpoint as the narrow-window rules in app.css (48rem). Below it the sidebar becomes an off-canvas navigation drawer. */
export const NARROW_QUERY = "(max-width: 48rem)";

function useNarrow(): boolean {
  const subscribe = useCallback((cb: () => void) => {
    const mq = typeof window !== "undefined" && window.matchMedia ? window.matchMedia(NARROW_QUERY) : null;
    mq?.addEventListener("change", cb);
    return () => mq?.removeEventListener("change", cb);
  }, []);
  return useSyncExternalStore(subscribe, () => (typeof window !== "undefined" && window.matchMedia ? window.matchMedia(NARROW_QUERY).matches : false), () => false);
}

/** The shell's own inline size (what the layout really has, not the viewport). Null while unmeasured (no layout engine, e.g. jsdom): then nothing folds. */
function useShellWidth(ref: React.RefObject<HTMLElement | null>): number | null {
  const [width, setWidth] = useState<number | null>(null);
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    const read = () => { const w = el.getBoundingClientRect().width || el.clientWidth; setWidth(w > 0 ? Math.round(w) : null); };
    read();
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(read) : null;
    ro?.observe(el);
    return () => ro?.disconnect();
  }, [ref]);
  return width;
}

/** The visible viewport's block size (the height the editor and the sticky footer really share); null where there is no window. Used by the height-aware bottom region (RM-4). */
function useViewportHeight(enabled: boolean): number | null {
  const [height, setHeight] = useState<number | null>(null);
  // Only while the bottom region is visible: no listener and no extra render otherwise (a resize then changes nothing but the width, which keeps the existing tablet/phone breakpoint sequencing exactly as before).
  useEffect(() => {
    if (!enabled) return;
    const read = () => setHeight(window.innerHeight > 0 ? Math.round(window.innerHeight) : null);
    read();
    window.addEventListener("resize", read);
    return () => window.removeEventListener("resize", read);
  }, [enabled]);
  // Read synchronously on the first render after enabling, so the region is never mounted in the wrong place for a frame.
  return enabled ? (height ?? (typeof window !== "undefined" && window.innerHeight > 0 ? Math.round(window.innerHeight) : null)) : null;
}

const FOCUSABLE = "button:not(:disabled), a[href], input:not(:disabled), select:not(:disabled), [tabindex]:not([tabindex='-1'])";

/**
 * Direction-aware application shell: a two-column grid whose first column is the sidebar. Because the grid follows the document
 * direction, the sidebar sits at the inline-start edge: RIGHT in Arabic (RTL), LEFT in English (LTR). No per-language markup or
 * absolute positioning, so switching language mirrors the whole shell instantly while React state (route, company, session) is untouched.
 *
 * Narrow windows (phones, small tablets in portrait): the sidebar is an off-canvas drawer opened by a menu button in the top bar. The drawer is a
 * modal dialog while open (focus trapped, the page behind is inert, Escape / backdrop / close button / choosing a destination close it, focus returns to
 * the menu button) and is inert, so unreachable by keyboard and screen readers, while closed. It slides from the inline-start edge (right in RTL).
 * Above the breakpoint nothing below changes: no button, no backdrop, no extra attributes.
 */
export function AppShell({ brand, nav, header, children }: Props) {
  const { t } = useI18n();
  const narrow = useNarrow();
  // Focus Mode hides the sidebar by CSS only (no unmount: menu state is kept). Narrow windows already keep it in an off-canvas drawer.
  const ws = useWorkspaceInternal();
  const focus = ws?.focusMode === true && !narrow;
  const shellRef = useRef<HTMLDivElement>(null);
  const width = useShellWidth(shellRef);
  const height = useViewportHeight(ws?.layout.bottom.visible === true);
  const prevModes = useRef<{ nav?: NavMode; secondary?: SecondaryMode; bottom?: BottomMode }>({});
  // When the phone breakpoint flips, the width in state is still the old one for one render (the ResizeObserver has not fired yet): that render must neither use nor leave hysteresis memory.
  const lastNarrow = useRef(narrow);
  const breakpointFlipped = lastNarrow.current !== narrow;
  lastNarrow.current = narrow;
  const adaptive = computeAdaptiveLayout({
    width, previous: breakpointFlipped ? {} : prevModes.current, narrowViewport: narrow, focus: ws?.focusMode === true,
    secondary: ws?.layout.secondary ?? { visible: false, collapsed: false, size: 0 },
    bottom: { visible: ws?.layout.bottom.visible === true, size: ws?.layout.bottom.size },
    height, tool: { present: !!ws?.specs.tools }, status: { visible: ws?.layout.status.visible === true },
  });
  // Width-driven navigation (slice 2): the sidebar folds to an icon rail and opens as the same modal drawer the phone layout uses.
  prevModes.current = breakpointFlipped ? {} : { nav: adaptive.nav, secondary: adaptive.secondary, bottom: adaptive.bottom };
  const compact = !narrow && !focus && adaptive.nav === "compact";
  const navDrawerable = narrow || compact;
  const [toolDrawer, setToolDrawer] = useState(false);   // the tool-only column opened as a modal drawer (reported by the frame)
  const panelDrawer = !narrow && adaptive.secondary === "drawer" && (ws?.layout.secondary.visible === true || toolDrawer);
  const [open, setOpen] = useState(false);
  const drawerId = useId();
  const toggle = useRef<HTMLButtonElement>(null);
  const aside = useRef<HTMLElement>(null);
  // One modal drawer owns the page at a time: when the panel becomes a drawer (window shrank) the menu drawer yields at once (same render, so focus can move into the panel).
  const modal = navDrawerable && open && !panelDrawer;
  useEffect(() => { if (panelDrawer && open) setOpen(false); }, [panelDrawer, open]);
  const restoreFocus = useRef(false);

  const close = useCallback((returnFocus: boolean) => {
    setOpen(false);
    // The page behind the drawer is inert until React re-renders, and an inert element cannot take focus: restore it after the commit (effect below).
    if (returnFocus) restoreFocus.current = true;
    else requestAnimationFrame(() => { // after a navigation the page moves focus to the content; only rescue focus that would be lost
      const a = document.activeElement;
      if (!a || a === document.body || aside.current?.contains(a)) toggle.current?.focus();
    });
  }, []);

  useEffect(() => { if (!navDrawerable) setOpen(false); }, [navDrawerable]);
  useEffect(() => { if (!open && restoreFocus.current) { restoreFocus.current = false; toggle.current?.focus(); } }, [open]);

  useEffect(() => {
    if (!modal) return;
    aside.current?.querySelector<HTMLElement>(".drawer-close")?.focus();
    return lockBodyScroll();
  }, [modal]);

  const onKeyDown = (e: KeyboardEvent<HTMLElement>) => {
    if (!modal) return;
    if (e.key === "Escape") {
      // Escape inside a group (focus on one of its items) is handled by the shared CascadingMenu (it runs first, bubbling from the item): it closes only that
      // group and a second Escape, now on the group button, closes the drawer. Groups left open elsewhere (the accordion keeps them) do not hold the drawer.
      if ((e.target as HTMLElement).closest("[role='menu']")) return;
      e.preventDefault(); close(true); return;
    }
    if (e.key !== "Tab") return;
    const items = Array.from(aside.current?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? []).filter((el) => el.getAttribute("aria-disabled") !== "true");
    if (items.length === 0) return;
    const first = items[0]!, last = items[items.length - 1]!;
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };

  // Choosing a destination (a leaf menu item, not a submenu opener) closes the drawer.
  const onClick = (e: React.MouseEvent<HTMLElement>) => {
    if (!modal) return;
    const item = (e.target as HTMLElement).closest<HTMLElement>("[role='menuitem']");
    if (item && !item.hasAttribute("aria-haspopup") && item.getAttribute("aria-disabled") !== "true") close(false);
  };

  return (
    <div ref={shellRef} className={`${narrow ? "app-shell app-shell-narrow" : "app-shell"}${focus ? " is-focus" : ""}${compact ? " is-compact-nav" : ""}`} data-focus-mode={focus || undefined} data-nav-mode={focus ? "hidden" : narrow ? "drawer" : adaptive.nav}>
      <aside
        ref={aside}
        id={drawerId}
        className={modal ? "app-sidebar is-open" : "app-sidebar"}
        data-testid="sidebar"
        role={modal ? "dialog" : undefined}
        aria-modal={modal || undefined}
        aria-label={modal ? t("nav.menu") : undefined}
        inert={(narrow && !modal) || focus || panelDrawer}
        onKeyDown={onKeyDown}
        onClick={onClick}
        onClickCapture={compact && !modal ? (e) => { e.preventDefault(); e.stopPropagation(); setOpen(true); } : undefined}
      >
        <div className="sidebar-brand">
          {brand}
          {navDrawerable && <button type="button" className="drawer-close" data-testid="drawer-close" aria-label={t("nav.close_menu")} onClick={() => close(true)}><span aria-hidden="true">×</span></button>}
        </div>
        {nav}
      </aside>
      <div className="app-main" inert={modal}>
        <WorkspaceFrame narrow={narrow} secondaryMode={adaptive.secondary} bottomMode={adaptive.bottom} columnWidth={adaptive.toolBay && adaptive.secondary === "docked" ? adaptive.secondaryWidth : undefined} onToolDrawer={setToolDrawer} topbar={(inert) => (
          <header className="app-topbar" inert={inert}>
            {navDrawerable && (
              <button ref={toggle} type="button" className="drawer-toggle" data-testid="drawer-toggle" aria-label={t("nav.menu")} aria-haspopup="dialog" aria-expanded={modal} aria-controls={drawerId} onClick={() => setOpen(true)}>
                <svg className="icon" viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true" focusable="false"><path d="M4 6h16M4 12h16M4 18h16" /></svg>
              </button>
            )}
            {header}
          </header>
        )}>
          {children}
        </WorkspaceFrame>
      </div>
      {modal && <div className="drawer-backdrop" data-testid="drawer-backdrop" aria-hidden="true" onClick={() => close(true)} />}
    </div>
  );
}
