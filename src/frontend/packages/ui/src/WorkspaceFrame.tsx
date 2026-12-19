import { createContext, useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { useI18n } from "./i18n";
import type { BottomMode, SecondaryMode } from "./adaptiveLayout";
import { lockBodyScroll } from "./scrollLock";
import { tabbables as focusables } from "./focusables";
import { REGION_LIMITS, clampRegionSize, useWorkspaceInternal, type WorkspaceRegionName } from "./WorkspaceLayout";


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
  const { min, max, step, initial } = REGION_LIMITS[name];
  const vertical = name === "secondary"; // a vertical bar (resizes the width)
  const drag = useRef<{ from: number; size: number } | null>(null);
  const [dragging, setDragging] = useState(false);

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const k = e.key, st = e.shiftKey ? step * 4 : step;
    let next: number | null = null;
    if (k === "Escape") {   // QA-019: Escape during a drag puts the size back as it was at the start; on a resting splitter it resets to the default size
      const d = drag.current;
      if (d) { drag.current = null; setDragging(false); onChange(d.size); onDragEnd?.(); } else if (value !== initial) onChange(initial);
      e.preventDefault();
      return;
    }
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
      onDoubleClick={() => { drag.current = null; setDragging(false); if (value !== initial) onChange(initial); }}   /* QA-019: double-click resets to the default size */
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
  /** Height-driven mode of the bottom region (RM-4). "fallback-side": its content is shown in the tool bay of the inline-end column; "folded": only its header strip. Default: docked as before. */
  bottomMode?: BottomMode;
  /** Width the adaptive layout gives the inline-end column when it holds a tool (clamped to the tool-column range); otherwise the region's own size is used. */
  columnWidth?: number;
  /** Told when the tool-only column is open as a modal drawer, so the shell can make the navigation inert meanwhile. */
  onToolDrawer?: (open: boolean) => void;
  /** Renders the top bar; `inert` is true while a region drawer is open. */
  topbar: (inert: boolean) => ReactNode;
  children: ReactNode;
}

/** Locale direction for tables that participate in the workspace scroll policy. */
export const WorkspaceTableScroll = createContext<{ direction: "ltr" | "rtl"; label: (table: string) => string } | null>(null);

/**
 * The workspace body below the top bar. The DOM structure is the same whatever is visible, so the main content is never remounted by a layout change.
 * Without any visible optional region the wrappers use `display: contents`, so the page renders exactly as before the workspace layout existed.
 * Regions are siblings of the main content (never overlays) except drawer mode, which is a modal dialog with focus trap, Escape and backdrop.
 */
export function WorkspaceFrame({ narrow, secondaryMode, bottomMode, columnWidth, onToolDrawer, topbar, children }: FrameProps) {
  const { t, direction } = useI18n();
  const ws = useWorkspaceInternal();
  const drawerEl = useRef<HTMLElement>(null);
  const opener = useRef<HTMLElement | null>(null);

  const layout = ws?.layout;
  const focus = ws?.focusMode === true; // Focus Mode hides the optional regions without touching their state
  // RM-4 tool column: the inline-end column exists when Learning/Information are on OR something occupies its tool bay (a registered tool, or the bottom region when the height is too small for it).
  const secVisible = !!layout && layout.secondary.visible;
  const tools = ws?.specs.tools;
  const bayBottom = !narrow && !focus && bottomMode === "fallback-side" && !!layout?.bottom.visible && !!ws?.specs.bottom;
  const bayOn = (!narrow && !focus && !!tools) || bayBottom;
  const columnOnly = !secVisible && bayOn;
  const colFolded = secVisible && layout!.secondary.collapsed;
  const colDrawerMode = !narrow && !focus && (secVisible || bayOn) && !colFolded && secondaryMode === "drawer";
  const [bayOpen, setBayOpen] = useState(false);   // a column that holds only a tool and does not fit is a strip; this opens it as the modal drawer
  useEffect(() => { if (!colDrawerMode || secVisible) setBayOpen(false); }, [colDrawerMode, secVisible]);
  const wideDrawer = colDrawerMode && (secVisible || bayOpen);
  const bayStrip = colDrawerMode && columnOnly && !bayOpen;
  // Which moved region held focus and which control inside it (index among its focusables), so a move between the footer and the tool bay gives focus back to the SAME control.
  const focusSource = useRef<{ source: string; index: number } | null>(null);
  const drawer: WorkspaceRegionName | undefined = narrow && layout && !focus
    ? (ws!.order.find((n) => n !== "status" && layout[n].visible) ?? (["secondary", "bottom"] as const).find((n) => layout[n].visible))
    : wideDrawer ? "secondary" : undefined;
  const showSecondary = !focus && !!layout && (secVisible || bayOn) && (narrow || wideDrawer ? drawer === "secondary" : true);
  const showBottom = !focus && !!layout && layout.bottom.visible && !bayBottom && (narrow ? drawer === "bottom" : true);
  const showStatus = !focus && !!layout && layout.status.visible;
  const active = showSecondary || showBottom || showStatus;

  // Drawer focus management: move focus into the sheet when it opens, give it back to the previous element when it closes.
  // The opener is captured in a layout effect declared before the measuring layout effects below: reading layout there applies `inert` to the page, which would blur the focused element before a passive effect could record it.
  useLayoutEffect(() => {
    if (!drawer) return;
    opener.current = document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null;
  }, [drawer]);
  useEffect(() => {
    if (!drawer) return;
    drawerEl.current?.querySelector<HTMLElement>(".workspace-close")?.focus();
    const release = lockBodyScroll();
    return () => {
      release();
      const el = opener.current;
      if (el && el.isConnected) requestAnimationFrame(() => el.focus());
    };
  }, [drawer]);

  // A docked panel that held focus and is then folded hides the element focus was in: keep it on the region's fold/unfold button instead of losing it to <body>.
  const secondaryFolded = layout?.secondary.collapsed === true || bayStrip;
  useEffect(() => {
    if (!secondaryFolded || wideDrawer) return;
    const a = document.activeElement;
    if (!a || a === document.body || document.getElementById("workspace-secondary-body")?.contains(a)) document.querySelector<HTMLElement>("[data-testid='workspace-collapse-secondary']")?.focus();
  }, [secondaryFolded, wideDrawer]);

  // Focus follows a region that moves between the footer and the tool bay (the element is remounted): give it back to the first control of the new place instead of losing it to <body>.
  useEffect(() => {
    const a = document.activeElement;
    const f = focusSource.current;
    if (f?.source === "bottom" && (!a || a === document.body)) {
      const items = focusables(document.querySelector<HTMLElement>("[data-region-source='bottom']"));
      (items[f.index] ?? items[0])?.focus();
    }
  }, [bayBottom]);
  // The tool-only drawer is a modal: the shell makes the navigation inert while it is open.
  const toolDrawerOpen = wideDrawer && columnOnly;
  useEffect(() => { onToolDrawer?.(toolDrawerOpen); return () => onToolDrawer?.(false); }, [toolDrawerOpen, onToolDrawer]);

  const hasFooter = (showBottom && !narrow) || showStatus;
  const rootEl = useRef<HTMLDivElement>(null);
  // A column with a tool bay is bounded by the viewport minus the top bar and the sticky footer (app.css `.has-bay`), so its tool is never cut off below the viewport: the top bar's bottom edge is measured and published while the bay is shown.
  useLayoutEffect(() => {
    const bar = rootEl.current?.previousElementSibling;
    if (!bayOn || !bar) return;
    const root = document.documentElement;
    const apply = () => root.style.setProperty("--workspace-top", `${Math.ceil(bar.getBoundingClientRect().bottom + window.scrollY)}px`);
    apply();
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(apply) : null;
    ro?.observe(bar);
    return () => { ro?.disconnect(); root.style.removeProperty("--workspace-top"); };
  }, [bayOn]);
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

  const secondaryBodyEl = useRef<HTMLDivElement>(null);
  const toolBayEl = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const body = secondaryBodyEl.current;
    const bay = toolBayEl.current;
    const header = body?.previousElementSibling;
    if (!showSecondary || secondaryFolded || !secVisible || !body || !header) return;
    const measure = () => {
      const reserved = Math.ceil(header.getBoundingClientRect().height + (bay?.getBoundingClientRect().height ?? 0) + 2);
      body.style.setProperty("--workspace-column-reserved", `${reserved}px`);
    };
    measure();
    const observer = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(measure);
    observer?.observe(header);
    if (bay) observer?.observe(bay);
    return () => { observer?.disconnect(); body.style.removeProperty("--workspace-column-reserved"); };
  }, [showSecondary, secondaryFolded, secVisible, bayOn, wideDrawer]);

  if (!ws || !layout) {
    return (<>{topbar(false)}<div className="workspace" data-testid="workspace"><div className="workspace-row"><div className="workspace-main">{children}</div></div></div></>);
  }
  const { actions, specs } = ws;
  const modal = drawer !== undefined;

  // A drawer forced by the phone layout closes the panel; a drawer forced only by the available width FOLDS it (state and content stay, the strip reopens it).
  const dismiss = (name: WorkspaceRegionName) => (wideDrawer ? (columnOnly ? setBayOpen(false) : actions.collapse(name)) : actions.hide(name));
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
    const stripped = name === "secondary" && ((st.collapsed && !columnOnly) || bayStrip) && !narrow;
    const title = name === "secondary" && columnOnly ? t("workspace.secondary") : (specs[name]?.title ?? t(`workspace.${name}`));
    return (
      <div className="workspace-region-header">
        {!stripped && <h2 className="workspace-region-title">{title}</h2>}
        <span className="workspace-region-actions">
          {!narrow && !(name === "secondary" && columnOnly && !bayStrip) && (   /* a column holding only a tool has nothing of its own to fold: its collapse control exists only as the strip's expand */
            <button type="button" className="ghost workspace-collapse" data-testid={`workspace-collapse-${name}`} aria-expanded={!stripped && !st.collapsed} aria-controls={`workspace-${name}-body`}
              aria-label={bayStrip ? `${t("workspace.expand")}: ${tools?.title ?? specs.bottom?.title ?? ""}` : stripped || st.collapsed ? t("workspace.expand") : t("workspace.collapse")} onClick={() => (bayStrip ? setBayOpen(true) : st.collapsed ? actions.expand(name) : actions.collapse(name))}>
              {/* The side pane sits at the inline end (the right in LTR, the left in RTL): the collapse arrow points to that edge, the expand arrow inward (F-113). */}
              <span aria-hidden="true">{name === "bottom" ? (st.collapsed ? "▴" : "▾") : ((st.collapsed || stripped) !== (direction === "rtl") ? "◂" : "▸")}</span>
            </button>
          )}
          {/* A column that holds only a tool has nothing of its own to hide: the tool's owner closes the tool; the column's own close is the drawer dismissal. */}
          {!(name === "secondary" && columnOnly && !wideDrawer) && <button type="button" className="ghost workspace-close" data-testid={`workspace-close-${name}`} aria-label={t("workspace.hide")} onClick={() => (name === "secondary" && columnOnly ? setBayOpen(false) : actions.hide(name))}><span aria-hidden="true">×</span></button>}
        </span>
      </div>
    );
  };

  // One tool in the bay: its own title bar with a close control (R3: the bay calculator carries its title bar with close), then its content. Closing never touches the column's own persisted flags.
  const bayHead = (title: string, close: (() => void) | undefined, source: string, content: ReactNode) => (
    <section className="workspace-toolbay-tool" aria-label={title}>
      {close && <div className="workspace-toolbay-head"><span className="workspace-toolbay-title">{title}</span><button type="button" className="ghost workspace-close" data-testid={`workspace-toolbay-close-${source}`} aria-label={`${t("workspace.hide")}: ${title}`} onClick={() => { close(); requestAnimationFrame(() => { const a = document.activeElement; if (!a || a === document.body) document.getElementById("content")?.focus(); }); }}><span aria-hidden="true">×</span></button></div>}
      <div data-region-source={source}>{content}</div>
    </section>
  );

  const region = (name: "secondary" | "bottom") => {
    const st = layout[name];
    const collapsed = ((st.collapsed && !(name === "secondary" && columnOnly)) || (name === "secondary" && bayStrip)) && !narrow;
    const title = name === "secondary" && columnOnly ? t("workspace.secondary") : (specs[name]?.title ?? t(`workspace.${name}`));
    const asDrawer = drawer === name;
    const sized = name === "secondary" && columnWidth !== undefined && bayOn && !asDrawer ? columnWidth : st.size;
    return (
      <>
        {!asDrawer && !collapsed && (
          <Splitter name={name} value={name === "secondary" ? sized : st.size} label={t(`workspace.resize_${name}`)} controls={`workspace-${name}`} onChange={(s) => actions.setSize(name, s)} onDragStart={actions.beginResize} onDragEnd={actions.endResize} />
        )}
        <section
          ref={asDrawer ? drawerEl : undefined}
          id={`workspace-${name}`}
          className={`workspace-region workspace-${name}${collapsed ? " is-collapsed" : ""}${asDrawer ? " is-drawer" : ""}${asDrawer && wideDrawer ? " is-drawer-wide" : ""}${name === "secondary" && bayOn ? " has-bay" : ""}`}
          data-testid={`workspace-${name}`}
          style={(asDrawer && !wideDrawer) || collapsed ? undefined : { ["--region-size" as string]: `${sized}px` }}
          role={asDrawer ? "dialog" : name === "secondary" ? "complementary" : "region"}
          aria-modal={asDrawer || undefined}
          aria-label={title}
          onKeyDown={asDrawer ? onDrawerKeyDown : undefined}
        >
          {header(name)}
          {name === "secondary" ? (
            <div ref={secondaryBodyEl} id="workspace-secondary-body" className="workspace-region-body" hidden={collapsed}>
              {secVisible && <div className="workspace-tabsection" data-testid="workspace-tabsection"
                tabIndex={0} role="region" aria-label={specs.secondary?.title ?? t("workspace.secondary")}>{specs.secondary?.content}</div>}
              {bayOn && !collapsed && (
                <div ref={toolBayEl} className="workspace-toolbay" data-testid="workspace-toolbay" aria-label={tools?.title ?? specs.bottom?.title}>
                  {tools && !focus && bayHead(tools.title, tools.onClose, "tool", tools.content)}
                  {bayBottom && bayHead(specs.bottom!.title, () => actions.hide("bottom"), "bottom", specs.bottom!.content)}
                </div>
              )}
            </div>
          ) : (
            <div id={`workspace-${name}-body`} className="workspace-region-body" hidden={collapsed} ><div data-region-source="bottom">{specs.bottom?.content}</div></div>
          )}
        </section>
      </>
    );
  };

  return (
    <>
      {topbar(modal)}
      <div ref={rootEl} className={active ? "workspace has-regions" : "workspace"} data-testid="workspace" data-focus-mode={focus || undefined} onFocusCapture={(e) => { const box = (e.target as HTMLElement).closest("[data-region-source]"); focusSource.current = box ? { source: box.getAttribute("data-region-source")!, index: focusables(box as HTMLElement).indexOf(e.target as HTMLElement) } : null; }}>
        <div className="workspace-row">
          <div className="workspace-main" inert={modal}>
            <WorkspaceTableScroll.Provider value={{ direction, label: (table) => t("workspace.table_scroll", { table }) }}>{children}</WorkspaceTableScroll.Provider>
          </div>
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
