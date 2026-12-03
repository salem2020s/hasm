import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { useI18n } from "./i18n";
import type { SecondaryMode } from "./adaptiveLayout";
import { REGION_LIMITS, clampRegionSize, useWorkspaceInternal, type WorkspaceRegionName } from "./WorkspaceLayout";

const FOCUSABLE = "button, a[href], input:not([type='hidden']), select, textarea, summary, details > summary, [tabindex]:not([tabindex='-1']), [contenteditable='true']";
const focusables = (root: HTMLElement | null) => Array.from(root?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? [])
  .filter((el) => !el.closest("[inert], [hidden]") && !(el as HTMLButtonElement).disabled && el.getAttribute("aria-hidden") !== "true" && el.getAttribute("tabindex") !== "-1");

interface SplitterProps {
  name: "secondary" | "bottom";
  value: number;
  label: string;
  controls: string;
  onChange: (size: number) => void;
  onDragStart?: () => void;
  onDragEnd?: () => void;
}

/**
 * Keyboard- and pointer-operable splitter (role=separator). The secondary region sits at the inline-end edge, so its splitter is on the region's inline-start
 * edge and the "grow" key is ArrowLeft in LTR and ArrowRight in RTL; the bottom panel grows with ArrowUp. Home / End jump to min / max, Shift = 4 x step.
 */
function Splitter({ name, value, label, controls, onChange, onDragStart, onDragEnd }: SplitterProps) {
  const { direction } = useI18n();
  const { min, max, step } = REGION_LIMITS[name];
  const vertical = name === "secondary"; // a vertical bar (resizes the width)
  const drag = useRef<{ from: number; size: number } | null>(null);
  const [dragging, setDragging] = useState(false);

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const k = e.key, st = e.shiftKey ? step * 4 : step;
    let next: number | null = null;
    if (k === "Home") next = min;
    else if (k === "End") next = max;
    else if (vertical && (k === "ArrowLeft" || k === "ArrowRight")) {
      const grow = (k === "ArrowLeft") === (direction === "ltr");
      next = value + (grow ? st : -st);
    } else if (!vertical && (k === "ArrowUp" || k === "ArrowDown")) next = value + (k === "ArrowUp" ? st : -st);
    if (next === null) return;
    e.preventDefault();
    onChange(clampRegionSize(name, next));
  };
  const coord = (e: PointerEvent) => (vertical ? e.clientX : e.clientY);
  const onPointerDown = (e: PointerEvent<HTMLDivElement>) => {
    if (e.button !== 0) return;
    drag.current = { from: coord(e), size: value };
    setDragging(true);
    onDragStart?.();
    try { e.currentTarget.setPointerCapture?.(e.pointerId); } catch { /* capture is optional */ }
    e.preventDefault();
  };
  const onPointerMove = (e: PointerEvent<HTMLDivElement>) => {
    const d = drag.current;
    if (!d) return;
    const delta = coord(e) - d.from;
    // Region on the inline-end edge: moving toward inline-start grows it (leftwards in LTR, rightwards in RTL); bottom grows upwards.
    const grow = vertical ? (direction === "ltr" ? -delta : delta) : -delta;
    onChange(clampRegionSize(name, d.size + grow));
  };
  const endRef = useRef(onDragEnd);
  endRef.current = onDragEnd;
  // A splitter unmounted mid-drag (region hidden or collapsed) must still release the drag so persistence resumes.
  useEffect(() => () => { if (drag.current) { drag.current = null; endRef.current?.(); } }, []);
  const end = () => { if (!drag.current) return; drag.current = null; setDragging(false); onDragEnd?.(); };

  return (
    <div
      role="separator"
      tabIndex={0}
      aria-orientation={vertical ? "vertical" : "horizontal"}
      aria-label={label}
      aria-controls={controls}
      aria-valuenow={value}
      aria-valuemin={min}
      aria-valuemax={max}
      className={`workspace-splitter workspace-splitter-${vertical ? "v" : "h"}${dragging ? " is-dragging" : ""}`}
      data-testid={`workspace-splitter-${name}`}
      onKeyDown={onKeyDown}
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={end}
      onPointerCancel={end}
    />
  );
}

interface FrameProps {
  /** True below the narrow breakpoint: optional regions become drawers. */
  narrow: boolean;
  /** Width-driven mode of the secondary panel (adaptive layout, slice 2). "drawer" = it does not fit beside the editor and opens as a modal drawer. Default: no width rule. */
  secondaryMode?: SecondaryMode;
  /** Renders the top bar; `inert` is true while a region drawer is open. */
  topbar: (inert: boolean) => ReactNode;
  children: ReactNode;
}

/**
 * The workspace body below the top bar. The DOM structure is the same whatever is visible, so the main content is never remounted by a layout change.
 * Without any visible optional region the wrappers use `display: contents`, so the page renders exactly as before the workspace layout existed.
 * Regions are siblings of the main content (never overlays) except drawer mode, which is a modal dialog with focus trap, Escape and backdrop.
 */
export function WorkspaceFrame({ narrow, secondaryMode, topbar, children }: FrameProps) {
  const { t } = useI18n();
  const ws = useWorkspaceInternal();
  const drawerEl = useRef<HTMLElement>(null);
  const opener = useRef<HTMLElement | null>(null);
  // The last focused element outside any drawer. A width-driven drawer makes the page inert, which can blur the focused field BEFORE the effect below runs,
  // so document.activeElement alone may already be <body>: this is what focus returns to when the drawer closes.
  const lastFocus = useRef<HTMLElement | null>(null);
  useEffect(() => {
    const on = (e: FocusEvent) => { const t = e.target; if (t instanceof HTMLElement && t !== document.body && !t.closest(".workspace-region.is-drawer, .app-sidebar.is-open")) lastFocus.current = t; };
    document.addEventListener("focusin", on);
    return () => document.removeEventListener("focusin", on);
  }, []);

  const layout = ws?.layout;
  const focus = ws?.focusMode === true; // Focus Mode hides the optional regions without touching their state
  const wideDrawer = !narrow && !!layout && !focus && layout.secondary.visible && !layout.secondary.collapsed && secondaryMode === "drawer";
  const drawer: WorkspaceRegionName | undefined = narrow && layout && !focus
    ? (ws!.order.find((n) => n !== "status" && layout[n].visible) ?? (["secondary", "bottom"] as const).find((n) => layout[n].visible))
    : wideDrawer ? "secondary" : undefined;
  const showSecondary = !focus && !!layout && layout.secondary.visible && (narrow || wideDrawer ? drawer === "secondary" : true);
  const showBottom = !focus && !!layout && layout.bottom.visible && (narrow ? drawer === "bottom" : true);
  const showStatus = !focus && !!layout && layout.status.visible;
  const active = showSecondary || showBottom || showStatus;

  // Drawer focus management: move focus into the sheet when it opens, give it back to the previous element when it closes.
  useEffect(() => {
    if (!drawer) return;
    const active = document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null;
    opener.current = active ?? (lastFocus.current?.isConnected ? lastFocus.current : null);
    drawerEl.current?.querySelector<HTMLElement>(".workspace-close")?.focus();
    const prev = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    return () => {
      document.body.style.overflow = prev;
      const el = opener.current;
      if (el && el.isConnected) requestAnimationFrame(() => el.focus());
    };
  }, [drawer]);

  const hasFooter = (showBottom && !narrow) || showStatus;
  const footerEl = useRef<HTMLDivElement>(null);
  // Keep focus targets, validation messages and anchors above the sticky footer: the footer's measured height becomes the document's
  // scroll-padding-block-end (CSS custom property on the root, see app.css) while it is shown and is removed when it is hidden.
  useLayoutEffect(() => {
    const el = footerEl.current;
    if (!hasFooter || !el) return;
    const root = document.documentElement;
    const apply = () => root.style.setProperty("--workspace-footer-height", `${Math.ceil(el.getBoundingClientRect().height)}px`);
    apply();
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(apply) : null;
    ro?.observe(el);
    return () => { ro?.disconnect(); root.style.removeProperty("--workspace-footer-height"); };
  }, [hasFooter]);

  if (!ws || !layout) {
    return (<>{topbar(false)}<div className="workspace" data-testid="workspace"><div className="workspace-row"><div className="workspace-main">{children}</div></div></div></>);
  }
  const { actions, specs } = ws;
  const modal = drawer !== undefined;

  // A drawer forced by the phone layout closes the panel; a drawer forced only by the available width FOLDS it (state and content stay, the strip reopens it).
  const dismiss = (name: WorkspaceRegionName) => (wideDrawer ? actions.collapse(name) : actions.hide(name));
  const onDrawerKeyDown = (e: KeyboardEvent<HTMLElement>) => {
    if (!modal || !drawer) return;
    if (e.key === "Escape") { if (e.defaultPrevented) return; e.preventDefault(); dismiss(drawer); return; }
    if (e.key !== "Tab") return;
    const items = focusables(drawerEl.current);
    if (items.length === 0) return;
    const first = items[0]!, last = items[items.length - 1]!;
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };

  const header = (name: "secondary" | "bottom") => {
    const st = layout[name];
    const title = specs[name]?.title ?? t(`workspace.${name}`);
    return (
      <div className="workspace-region-header">
        {!(name === "secondary" && st.collapsed && !narrow) && <h2 className="workspace-region-title">{title}</h2>}
        <span className="workspace-region-actions">
          {!narrow && (
            <button type="button" className="ghost workspace-collapse" data-testid={`workspace-collapse-${name}`} aria-expanded={!st.collapsed} aria-controls={`workspace-${name}-body`}
              aria-label={st.collapsed ? t("workspace.expand") : t("workspace.collapse")} onClick={() => (st.collapsed ? actions.expand(name) : actions.collapse(name))}>
              <span aria-hidden="true">{name === "bottom" ? (st.collapsed ? "▴" : "▾") : (st.collapsed ? "◂" : "▸")}</span>
            </button>
          )}
          <button type="button" className="ghost workspace-close" data-testid={`workspace-close-${name}`} aria-label={t("workspace.hide")} onClick={() => actions.hide(name)}><span aria-hidden="true">×</span></button>
        </span>
      </div>
    );
  };

  const region = (name: "secondary" | "bottom") => {
    const st = layout[name];
    const collapsed = st.collapsed && !narrow;
    const title = specs[name]?.title ?? t(`workspace.${name}`);
    const asDrawer = drawer === name;
    return (
      <>
        {!asDrawer && !collapsed && (
          <Splitter name={name} value={st.size} label={t(`workspace.resize_${name}`)} controls={`workspace-${name}`} onChange={(s) => actions.setSize(name, s)} onDragStart={actions.beginResize} onDragEnd={actions.endResize} />
        )}
        <section
          ref={asDrawer ? drawerEl : undefined}
          id={`workspace-${name}`}
          className={`workspace-region workspace-${name}${collapsed ? " is-collapsed" : ""}${asDrawer ? " is-drawer" : ""}${asDrawer && wideDrawer ? " is-drawer-wide" : ""}`}
          data-testid={`workspace-${name}`}
          style={(asDrawer && !wideDrawer) || collapsed ? undefined : { ["--region-size" as string]: `${st.size}px` }}
          role={asDrawer ? "dialog" : name === "secondary" ? "complementary" : "region"}
          aria-modal={asDrawer || undefined}
          aria-label={title}
          onKeyDown={asDrawer ? onDrawerKeyDown : undefined}
        >
          {header(name)}
          <div id={`workspace-${name}-body`} className="workspace-region-body" hidden={collapsed}>{specs[name]?.content}</div>
        </section>
      </>
    );
  };

  return (
    <>
      {topbar(modal)}
      <div className={active ? "workspace has-regions" : "workspace"} data-testid="workspace" data-focus-mode={focus || undefined}>
        <div className="workspace-row">
          <div className="workspace-main" inert={modal}>{children}</div>
          {showSecondary && region("secondary")}
        </div>
        {((showBottom && !narrow) || showStatus) && (
          // One sticky container keeps the bottom panel and status bar at the viewport bottom on long pages while holding their own space in the flow.
          <div ref={footerEl} className="workspace-footer" data-testid="workspace-footer" inert={modal}>
            {showBottom && !narrow && region("bottom")}
            {showStatus && <footer className="workspace-status" data-testid="workspace-status" aria-label={specs.status?.title ?? t("workspace.status")}>{specs.status?.content}</footer>}
          </div>
        )}
        {showBottom && narrow && region("bottom")}
      </div>
      {modal && drawer && <div className="workspace-backdrop" data-testid="workspace-backdrop" aria-hidden="true" onClick={() => dismiss(drawer)} />}
    </>
  );
}
