import { PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { useCallback, useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent, type MutableRefObject, type PointerEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";

/**
 * The calculator's window (UI slice 5): docked in the bottom region (default) or a floating window that can be dragged or moved with the keyboard inside the workspace.
 * Presentation only: the mode and the position are a device-local preference (`workspace.calculator`), validated on every read (a store is untrusted input).
 */
export type CalcMode = "docked" | "floating";
/** Offsets in CSS px of the floating window from the workspace's INLINE-END edge and from the top of the usable area (so Arabic RTL mirrors without special cases). */
export interface CalcPos { end: number; top: number }
export interface CalcWindowPref { mode: CalcMode; pos: CalcPos | null }

const MAX_OFFSET = 20000;
const okOffset = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v) && v >= 0 && v <= MAX_OFFSET;
export function readCalcWindow(raw: unknown): CalcWindowPref {
  const o = raw && typeof raw === "object" ? (raw as Record<string, unknown>) : {};
  return { mode: o.mode === "floating" ? "floating" : "docked", pos: okOffset(o.end) && okOffset(o.top) ? { end: o.end, top: o.top } : null };
}

export const FLOAT_STEP = 12;
export const DEFAULT_POS: CalcPos = { end: 12, top: 12 };
/**
 * The editor keeps at least this much width when room is reserved beside it for a floating window at its default place. The adaptive layout's minimum (560px, slice 2) keeps a form usable but not the
 * widest grid (the journal lines table needs about a thousand pixels to show every column without scrolling), so the default floating place is offered only when the editor keeps this much.
 */
export const FLOAT_MIN_EDITOR = 980;
/** Width of the floating window (18rem at the default text size) plus the gap on both sides. */
export const FLOAT_RESERVE = 288 + 24;

/** The editor column's width with no floating reserve applied (the reserve is added back when it is currently applied), or null while unmeasured (no layout engine). */
export function readEditorWidth(): number | null {
  const root = document.documentElement;
  const applied = parseFloat(root.style.getPropertyValue("--calc-float-reserve")) || 0;
  const w = document.querySelector(".workspace-main")?.getBoundingClientRect().width || document.querySelector(".app-main")?.getBoundingClientRect().width || 0;
  return w > 0 ? w + applied : null;
}
/** True when a floating window at its default place would leave the editor at least FLOAT_MIN_EDITOR (unmeasured counts as room). */
export function hasFloatRoom(): boolean {
  const w = readEditorWidth();
  return w === null || w - FLOAT_RESERVE >= FLOAT_MIN_EDITOR;
}
/** Live version of `hasFloatRoom`, re-read on resize and when regions appear or disappear. */
export function useFloatRoom(): boolean {
  const [room, setRoom] = useState(true);
  useEffect(() => {
    const read = () => setRoom(hasFloatRoom());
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
  }, []);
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
export function useCalcWindow(): CalcWindowPref & { setMode(mode: CalcMode): void; setPos(pos: CalcPos | null): void } {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const read = useCallback((): CalcWindowPref => { try { return readCalcWindow(store?.get(PREFERENCE_KEYS.calculator)); } catch { return readCalcWindow(undefined); } }, [store]);
  const [pref, setPref] = useState<CalcWindowPref>(read);
  useEffect(() => { if (version > 0) setPref(read()); }, [version, read]);   // values replaced from outside (never written back here)
  const save = useCallback((next: CalcWindowPref) => {
    setPref(next);
    try {
      if (next.mode === "docked" && !next.pos) store?.remove(PREFERENCE_KEYS.calculator);
      else store?.set(PREFERENCE_KEYS.calculator, next.pos ? { mode: next.mode, end: next.pos.end, top: next.pos.top } : { mode: next.mode });
    } catch { /* best effort */ }
  }, [store]);
  const prev = useRef(pref);
  prev.current = pref;
  return {
    ...pref,
    setMode: useCallback((mode: CalcMode) => save({ ...prev.current, mode }), [save]),
    setPos: useCallback((pos: CalcPos | null) => save({ ...prev.current, pos }), [save]),
  };
}

interface FrameProps {
  title: string;
  pos: CalcPos | null;
  onMove(pos: CalcPos | null): void;
  onDock(): void;
  onClose(): void;
  /** Set by the owner of the mode switch: the window then moves keyboard focus to its mode button when it appears (a switch must not drop focus to the page). */
  focusRef: MutableRefObject<boolean>;
  children: ReactNode;
}

/**
 * The floating window. Rendered in a portal (the active document is never remounted or moved), `position: fixed`, clamped to the workspace. Move it by dragging the title bar or, with the
 * keyboard, with the arrow keys on the grip button (Shift = 4 steps, Home = back to the default place). At its default place and when the editor keeps its minimum width, room is reserved
 * beside the editor (CSS variable `--calc-float-reserve`), so by default it covers no field, total or action; once the user places it, the choice is theirs.
 */
export function FloatingCalculator({ title, pos, onMove, onDock, onClose, focusRef, children }: FrameProps) {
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

  useEffect(() => {
    if (!focusRef.current) return;
    focusRef.current = false;
    ref.current?.querySelector<HTMLElement>("[data-testid='calc-mode']")?.focus();
  }, [focusRef]);

  // Room beside the editor at the default place (see above); released as soon as the user places the window or the editor would get too narrow.
  useLayoutEffect(() => {
    const root = document.documentElement;
    if (pos !== null || !bounds) { root.style.removeProperty("--calc-float-reserve"); return; }
    const reserve = size.w + 2 * DEFAULT_POS.end;
    const editor = readEditorWidth();   // measured with the reserve released (the cleanup below ran first)
    if (editor === null || editor - reserve >= FLOAT_MIN_EDITOR) root.style.setProperty("--calc-float-reserve", `${reserve}px`); else root.style.removeProperty("--calc-float-reserve");
    return () => { root.style.removeProperty("--calc-float-reserve"); };
  }, [pos, bounds, size.w]);

  const effective = clampPos(live ?? pos ?? DEFAULT_POS, bounds, size);
  const vw = document.documentElement.clientWidth;
  const edge = bounds ? (rtl ? bounds.left : vw - bounds.right) : 0;
  const style = { insetInlineEnd: edge + effective.end, insetBlockStart: (bounds?.top ?? 0) + effective.top };

  const commit = (next: CalcPos | null) => onMove(next ? clampPos(next, bounds, size) : null);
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
    if (live) onMove(live);
    setLive(null);
  };

  const close = () => {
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
        <button type="button" className="calc-bar-btn" data-testid="calc-close" aria-label={t("calc.close")} title={t("calc.close")} onClick={close}><span aria-hidden="true">×</span></button>
      </div>
      {children}
    </div>,
    document.body,
  );
}
