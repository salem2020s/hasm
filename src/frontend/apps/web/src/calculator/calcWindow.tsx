import { PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { useCallback, useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent, type MutableRefObject, type PointerEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";

/**
 * The calculator's window (UI slice 5): docked in the bottom region (default) or a floating window that can be dragged or moved with the keyboard inside the workspace.
 * Presentation only: the mode and the position are a device-local preference (`workspace.calculator`), validated on every read (a store is untrusted input).
 */
export const CALC_PLACEMENTS = ["side", "floating", "bottom"] as const;
export type CalcPlacement = typeof CALC_PLACEMENTS[number];
export type CalcFocusControl = "calc-mode" | "calc-placement";
/** Offsets in CSS px of the floating window from the workspace's INLINE-END edge and from the top of the usable area (so Arabic RTL mirrors without special cases). */
export interface CalcPos { end: number; top: number }
export interface CalcWindowPref { placement: CalcPlacement; pos: CalcPos | null }

const MAX_OFFSET = 20000;
const okOffset = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v) && v >= 0 && v <= MAX_OFFSET;
export function readCalcWindow(raw: unknown): CalcWindowPref {
  const o = raw && typeof raw === "object" ? (raw as Record<string, unknown>) : {};
  const placement = o.placement === "bottom" || o.placement === "floating" || o.placement === "side"
    ? o.placement : o.mode === "floating" ? "floating" : "side";
  return { placement, pos: okOffset(o.end) && okOffset(o.top) ? { end: o.end, top: o.top } : null };
}

export const FLOAT_STEP = 12;
export const DEFAULT_POS: CalcPos = { end: 12, top: 12 };
/** RM-6a reflows the journal below 850px. Keep the 800px editor used by the approved 1366px side layout. */
export const FLOAT_MIN_EDITOR_REM = 50;
const rootPx = (): number => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
export function floatMinEditor(): number {
  const size = rootPx();
  // At larger text sizes the fixed-width journal breakpoints can enter table mode before its
  // rem-sized controls fit. Reserve extra width for those controls and the surrounding padding.
  return FLOAT_MIN_EDITOR_REM * size + 30 * Math.max(0, size - 16);
}
/**
 * The floating window's width: 18rem (so it follows the browser's / the display preference's font size), never wider than the viewport minus a margin. ONE function feeds both the room check and
 * the space actually reserved, so they cannot disagree (a larger root font gives a wider window and a larger reserve in both).
 */
export function floatWidth(): number {
  const root = rootPx();
  const vw = document.documentElement.clientWidth;
  return vw > 16 ? Math.min(18 * root, vw - 16) : 18 * root;
}
/** The room reserved beside the editor for a window at its default place: its width plus the gap on both sides. */
export const floatReserve = (): number => floatWidth() + 2 * DEFAULT_POS.end;

/** The editor column's width with no floating reserve applied (the reserve is added back when it is currently applied), or null while unmeasured (no layout engine). */
export function readEditorWidth(releaseToolColumn = false): number | null {
  const root = document.documentElement;
  const applied = parseFloat(root.style.getPropertyValue("--calc-float-reserve")) || 0;
  const editor = document.querySelector(".workspace-main")?.getBoundingClientRect().width || 0;
  if (!editor) return document.querySelector(".app-main")?.getBoundingClientRect().width || null;
  const column = releaseToolColumn ? document.querySelector<HTMLElement>(".workspace-secondary.has-bay:not(.is-drawer):not(.is-collapsed)") : null;
  const splitter = column?.previousElementSibling;
  const recovered = column ? column.getBoundingClientRect().width + (splitter?.classList.contains("workspace-splitter-v") ? splitter.getBoundingClientRect().width : 0) : 0;
  return editor + applied + recovered;
}
/** Only reserve space when the form retains the responsive editor minimum. */
export function hasFloatRoom(releaseToolColumn = false): boolean {
  const w = readEditorWidth(releaseToolColumn);
  return w === null || w - floatReserve() >= floatMinEditor();
}
/** Live version of `hasFloatRoom`, re-read on resize and when regions appear or disappear. */
export function useFloatRoom(releaseToolColumn = false): boolean {
  const [room, setRoom] = useState(true);
  useLayoutEffect(() => {   // the first read happens before paint: a narrow window never flashes a floating window
    const read = () => setRoom(hasFloatRoom(releaseToolColumn));
    read();
    let raf = 0;
    const later = () => { if (!raf) raf = requestAnimationFrame(() => { raf = 0; read(); }); };
    window.addEventListener("resize", later);
    const main = document.querySelector(".app-main");
    const ro = typeof ResizeObserver !== "undefined" && main ? new ResizeObserver(later) : null;
    if (ro && main) ro.observe(main);
    const mo = typeof MutationObserver !== "undefined" && main ? new MutationObserver(later) : null;
    if (mo && main) mo.observe(main, { childList: true, subtree: true, attributes: true, attributeFilter: ["class"] });
    return () => { window.removeEventListener("resize", later); ro?.disconnect(); mo?.disconnect(); if (raf) cancelAnimationFrame(raf); };
  }, [releaseToolColumn]);
  return room;
}

export interface Bounds { left: number; right: number; top: number; bottom: number }
const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));
/** Keeps the window inside the usable area. `null` bounds (no layout engine, first paint) only keep both offsets non-negative. */
export function clampPos(pos: CalcPos, b: Bounds | null, size: { w: number; h: number }): CalcPos {
  if (!b || b.right - b.left <= 0 || b.bottom - b.top <= 0) return { end: Math.max(0, pos.end), top: Math.max(0, pos.top) };   // unmeasured: only never negative
  return { end: clamp(pos.end, 0, b.right - b.left - size.w), top: clamp(pos.top, 0, b.bottom - b.top - size.h) };
}
/** The usable area: the workspace column below the top bar and above the sticky footer (bottom region, status bar). */
export function readBounds(): Bounds | null {
  const main = document.querySelector(".app-main");
  if (!main) return null;
  const r = main.getBoundingClientRect();
  if (r.width <= 0) return null;
  const barBottom = document.querySelector(".app-topbar")?.getBoundingClientRect().bottom ?? 0;
  const footer = document.querySelector(".workspace-footer")?.getBoundingClientRect().height ?? 0;
  return { left: Math.max(0, r.left), right: Math.min(document.documentElement.clientWidth, r.right), top: Math.max(0, barBottom), bottom: window.innerHeight - footer };
}

/** Does a window at `w` cover a field, a total or a button of the form (the main content)? Elements of the calculator itself are ignored. */
export function coversRect(w: { left: number; right: number; top: number; bottom: number }): boolean {
  if (w.right - w.left <= 0 || w.bottom - w.top <= 0) return false;
  const hit = (r: DOMRect) => r.width > 0 && r.height > 0 && r.left < w.right && r.right > w.left && r.top < w.bottom && r.bottom > w.top;
  return Array.from(document.querySelectorAll<HTMLElement>("#content input:not([type=hidden]), #content select, #content textarea, #content button, #content tfoot th, #content tfoot td"))
    .some((el) => !el.closest("[data-calc-root]") && hit(el.getBoundingClientRect()));
}
export const coversForm = (win: HTMLElement): boolean => coversRect(win.getBoundingClientRect());

const NARROW = "(max-width: 48rem)";
/** Phone width: the floating window is not offered (the bottom region is a drawer there and keeps its existing behaviour). */
export function useNarrowViewport(): boolean {
  const subscribe = useCallback((cb: () => void) => {
    const mq = typeof window !== "undefined" && window.matchMedia ? window.matchMedia(NARROW) : null;
    mq?.addEventListener("change", cb);
    return () => mq?.removeEventListener("change", cb);
  }, []);
  return useSyncExternalStore(subscribe, () => (typeof window !== "undefined" && window.matchMedia ? window.matchMedia(NARROW).matches : false), () => false);
}

/** Mode and position of the calculator window, persisted through the shared PreferenceStore (no store: kept for the session only). */
export function useCalcWindow(): CalcWindowPref & { setPlacement(placement: CalcPlacement): void; setPos(pos: CalcPos | null): void; dock(): void } {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const read = useCallback((): CalcWindowPref => { try { return readCalcWindow(store?.get(PREFERENCE_KEYS.calculator)); } catch { return readCalcWindow(undefined); } }, [store]);
  const [pref, setPref] = useState<CalcWindowPref>(read);
  useEffect(() => { if (version > 0) setPref(read()); }, [version, read]);   // values replaced from outside (never written back here)
  const save = useCallback((next: CalcWindowPref) => {
    setPref(next);
    try {
      if (next.placement === "side" && !next.pos) store?.remove(PREFERENCE_KEYS.calculator);
      else store?.set(PREFERENCE_KEYS.calculator, next.pos ? { placement: next.placement, end: next.pos.end, top: next.pos.top } : { placement: next.placement });
    } catch { /* best effort */ }
  }, [store]);
  const prev = useRef(pref);
  prev.current = pref;
  return {
    ...pref,
    setPlacement: useCallback((placement: CalcPlacement) => save({ ...prev.current, placement }), [save]),
    setPos: useCallback((pos: CalcPos | null) => save({ ...prev.current, pos }), [save]),
    /** Docked and with no remembered position (a saved position that would cover the form is forgotten). */
    dock: useCallback(() => save({ placement: "side", pos: null }), [save]),
  };
}

interface FrameProps {
  title: string;
  pos: CalcPos | null;
  onMove(pos: CalcPos | null): void;
  /** Called when a SAVED position would cover the form on load or after a resize (never while the user drags): the owner docks the calculator. */
  onUnsafe(): void;
  onDock(): void;
  onBottom(): void;
  onClose(): void;
  /** Set by the owner of the mode switch: the window then moves keyboard focus to its mode button when it appears (a switch must not drop focus to the page). */
  focusRef: MutableRefObject<CalcFocusControl | null>;
  children: ReactNode;
}

/**
 * The floating window. Rendered in a portal (the active document is never remounted or moved), `position: fixed`, clamped to the workspace. Move it by dragging the title bar or, with the
 * keyboard, with the arrow keys on the grip button (Shift = 4 steps, Home = back to the default place). At its default place and when the editor keeps its minimum width, room is reserved
 * beside the editor (CSS variable `--calc-float-reserve`), so by default it covers no field, total or action; once the user places it, the choice is theirs.
 */
export function FloatingCalculator({ title, pos, onMove, onUnsafe, onDock, onBottom, onClose, focusRef, children }: FrameProps) {
  const { t, direction } = useI18n();
  const rtl = direction === "rtl";
  const ref = useRef<HTMLDivElement>(null);
  const opener = useRef<HTMLElement | null>(document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null);
  const [bounds, setBounds] = useState<Bounds | null>(null);
  const [size, setSize] = useState({ w: 264, h: 400 });
  const [live, setLive] = useState<CalcPos | null>(null);   // the position while a drag is in progress
  const drag = useRef<{ x: number; y: number; from: CalcPos } | null>(null);

  const measure = useCallback(() => {
    const next = readBounds();
    setBounds((prev) => (prev && next && prev.left === next.left && prev.right === next.right && prev.top === next.top && prev.bottom === next.bottom ? prev : next));
    const el = ref.current;
    if (el && el.offsetWidth > 0) setSize((prev) => (prev.w === el.offsetWidth && prev.h === el.offsetHeight ? prev : { w: el.offsetWidth, h: el.offsetHeight }));
  }, []);
  useLayoutEffect(() => {
    measure();
    let raf = 0;
    const later = () => { if (!raf) raf = requestAnimationFrame(() => { raf = 0; measure(); }); };   // coalesced: page edits must not cost a layout read each
    window.addEventListener("resize", later);
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(later) : null;
    if (ro && ref.current) ro.observe(ref.current);
    const main = document.querySelector(".app-main");
    if (ro && main) ro.observe(main);
    // A region (Learning Mode, Information panel, bottom region) appearing or disappearing changes the editor width without resizing `.app-main`.
    const mo = typeof MutationObserver !== "undefined" && main ? new MutationObserver(later) : null;
    if (mo && main) mo.observe(main, { childList: true, subtree: true, attributes: true, attributeFilter: ["class"] });
    return () => { window.removeEventListener("resize", later); ro?.disconnect(); mo?.disconnect(); if (raf) cancelAnimationFrame(raf); };
  }, [measure]);

  // A saved position is re-validated when the window appears and when the window is resized (not while dragging or moving it): covering the form docks the calculator.
  const unsafeRef = useRef(onUnsafe);
  unsafeRef.current = onUnsafe;
  useEffect(() => {
    if (pos === null) return;
    const check = () => { const el = ref.current; if (el && !drag.current && coversForm(el)) unsafeRef.current(); };
    const first = requestAnimationFrame(check);
    let raf = 0;
    const later = () => { if (!raf) raf = requestAnimationFrame(() => { raf = 0; check(); }); };
    window.addEventListener("resize", later);
    return () => { cancelAnimationFrame(first); if (raf) cancelAnimationFrame(raf); window.removeEventListener("resize", later); };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- re-run on a new saved position only through the first check
  }, [pos === null]);

  // If the window disappears while it holds focus (it docked because the room or its place became unsafe), focus goes to the docked calculator, never to the page body; a user-chosen Close restores focus itself.
  const closing = useRef(false);
  useLayoutEffect(() => {
    const el = ref.current;
    return () => { if (!closing.current && el?.contains(document.activeElement)) focusRef.current ??= "calc-mode"; };
  }, [focusRef]);

  useEffect(() => {
    if (!focusRef.current) return;
    const control = focusRef.current;
    focusRef.current = null;
    ref.current?.querySelector<HTMLElement>(`[data-testid="${control}"]`)?.focus();
  }, [focusRef]);

  // The strip beside the editor stays reserved for as long as the window floats, WHATEVER its position: moving the window must never change the geometry the room and cover checks look at.
  useLayoutEffect(() => {
    const root = document.documentElement;
    if (!bounds) { root.style.removeProperty("--calc-float-reserve"); return; }
    const reserve = floatReserve();
    const editor = readEditorWidth();   // measured with the reserve released (the cleanup below ran first)
    if (editor === null || editor - reserve >= floatMinEditor()) root.style.setProperty("--calc-float-reserve", `${reserve}px`); else root.style.removeProperty("--calc-float-reserve");
    return () => { root.style.removeProperty("--calc-float-reserve"); };
  }, [bounds]);

  const effective = clampPos(live ?? pos ?? DEFAULT_POS, bounds, size);
  const vw = document.documentElement.clientWidth;
  const edge = bounds ? (rtl ? bounds.left : vw - bounds.right) : 0;
  const style = { insetInlineEnd: edge + effective.end, insetBlockStart: (bounds?.top ?? 0) + effective.top };

  /** The rectangle the window would occupy at `p` (viewport px; offsets are from the inline-end edge). */
  const rectAt = (p: CalcPos) => {
    const top = (bounds?.top ?? 0) + p.top;
    const start = rtl ? (bounds?.left ?? 0) + p.end : vw - (bounds?.right ?? vw) + p.end;
    const left = rtl ? start : vw - start - size.w;
    return { left, right: left + size.w, top, bottom: top + size.h };
  };
  // A move is applied only when the new place covers no field, total or action: a move toward the form stops at the edge of the reserved strip (the keyboard user keeps focus on the grip).
  const safe = (p: CalcPos) => !bounds || !coversRect(rectAt(p));
  const commit = (next: CalcPos | null) => {
    if (!next) { onMove(null); return; }
    const c = clampPos(next, bounds, size);
    if (safe(c)) onMove(c);
  };
  const onGripKey = (e: KeyboardEvent<HTMLButtonElement>) => {
    const k = e.key, st = (e.shiftKey ? 4 : 1) * FLOAT_STEP;
    if (k === "Home") { e.preventDefault(); commit(null); return; }
    // Arrow keys are PHYSICAL directions: toward the left edge increases the offset from the inline-end edge in LTR and decreases it in RTL.
    const dx = k === "ArrowLeft" ? -1 : k === "ArrowRight" ? 1 : 0, dy = k === "ArrowUp" ? -1 : k === "ArrowDown" ? 1 : 0;
    if (!dx && !dy) return;
    e.preventDefault();
    commit({ end: effective.end - (rtl ? -dx : dx) * st, top: effective.top + dy * st });
  };
  const onBarDown = (e: PointerEvent<HTMLDivElement>) => {
    if (e.button !== 0 || (e.target as Element).closest("button:not(.calc-grip)")) return;
    drag.current = { x: e.clientX, y: e.clientY, from: effective };
    try { e.currentTarget.setPointerCapture?.(e.pointerId); } catch { /* optional */ }
  };
  const onBarMove = (e: PointerEvent<HTMLDivElement>) => {
    const d = drag.current;
    if (!d) return;
    const dx = e.clientX - d.x;
    setLive(clampPos({ end: d.from.end - (rtl ? -dx : dx), top: d.from.top + (e.clientY - d.y) }, bounds, size));
  };
  const onBarUp = () => {
    if (!drag.current) return;
    drag.current = null;
    if (live && safe(live)) onMove(live);   // dropped over the form: it snaps back to where it was
    setLive(null);
  };

  const close = () => {
    closing.current = true;
    onClose();
    const back = opener.current?.isConnected ? opener.current : document.querySelector<HTMLElement>("[data-testid='view-menu-button']");
    requestAnimationFrame(() => back?.focus());
  };
  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key === "Escape" && !e.defaultPrevented) { e.preventDefault(); e.stopPropagation(); close(); }
  };

  return createPortal(
    <div ref={ref} className="calc-float" role="dialog" aria-label={title} data-testid="calc-float" data-calc-root data-end={effective.end} data-top={effective.top} style={style} onKeyDown={onKeyDown}>
      <div className="calc-float-bar" data-testid="calc-float-bar" onPointerDown={onBarDown} onPointerMove={onBarMove} onPointerUp={onBarUp} onPointerCancel={onBarUp}>
        <button type="button" className="calc-bar-btn calc-grip" data-testid="calc-grip" aria-label={t("calc.move")} title={t("calc.move")} onKeyDown={onGripKey}><span aria-hidden="true">⠿</span></button>
        <strong className="calc-float-title">{title}</strong>
        <button type="button" className="calc-bar-btn" data-testid="calc-mode" onClick={onDock}>{t("calc.dock")}</button>
        <button type="button" className="calc-bar-btn" data-testid="calc-placement" onClick={onBottom}>{t("calc.placement.bottom")}</button>
        <button type="button" className="calc-bar-btn" data-testid="calc-close" aria-label={t("calc.close")} title={t("calc.close")} onClick={close}><span aria-hidden="true">×</span></button>
      </div>
      {children}
    </div>,
    document.body,
  );
}
