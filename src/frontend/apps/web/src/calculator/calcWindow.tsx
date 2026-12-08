import { PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { useCallback, useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent, type MutableRefObject, type PointerEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";

/** The ONLY two desktop placements (owner decision 2026-12-08, D-497): the default side dock and an independent floating window. */
export const CALC_PLACEMENTS = ["side", "floating"] as const;
export type CalcPlacement = typeof CALC_PLACEMENTS[number];
/** What the panel is rendered as: a desktop placement, or the phone drawer ("mobile"; not a desktop placement and never stored). */
export type CalcMode = CalcPlacement | "mobile";
export type CalcFocusControl = "calc-mode";
export interface CalcPos { end: number; top: number }
export interface CalcSize { w: number; h: number }
interface CalcGeometry { pos: CalcPos; size: CalcSize }
interface CalcWindowPref { placement: CalcPlacement; pos: CalcPos | null; size: CalcSize | null; minimized: boolean }

const valid = (value: unknown, min: number): value is number =>
  typeof value === "number" && Number.isFinite(value) && value >= min && value <= 20000;

/**
 * Reads the stored preference defensively. Legacy values migrate without loss: a stored "bottom" placement (the removed desktop bottom dock) becomes the
 * default side dock, the legacy `mode: "floating"` shape stays floating, anything else (malformed, unknown, wrong type) is the side dock; geometry that is
 * not a plain finite number in range is dropped (the window is clamped into the workspace when it is drawn).
 */
export function readCalcWindow(raw: unknown): CalcWindowPref {
  const o = raw && typeof raw === "object" && !Array.isArray(raw) ? raw as Record<string, unknown> : {};
  const placement: CalcPlacement = o.placement === "floating" || (o.placement === undefined && o.mode === "floating") ? "floating" : "side";
  return {
    placement,
    pos: valid(o.end, 0) && valid(o.top, 0) ? { end: o.end, top: o.top } : null,
    size: valid(o.width, 1) && valid(o.height, 1) ? { w: o.width, h: o.height } : null,
    minimized: o.minimized === true,
  };
}

export const DEFAULT_POS: CalcPos = { end: 12, top: 12 };
const STEP = 12;
const rootPx = () => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;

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
  return { left: Math.max(0, r.left), right: Math.min((document.documentElement.clientWidth || window.innerWidth), r.right), top: Math.max(0, barBottom), bottom: window.innerHeight - footer };
}

/** Lowest-overlap site for ONE window size. Essential controls take priority over other fields; a minimum of rectangle-overlap area occurs at a boundary of a control
 * or of the workspace, so combinations of those boundaries are evaluated (not one axis at a time). Score: [essential overlap, other-field overlap, distance from the usual corner]. */
function searchPosition(bounds: Bounds, size: CalcSize, rtl: boolean, fields: Bounds[], primary: Bounds[]): { pos: CalcPos; score: [number, number, number] } {
  const preferred = clampPos(DEFAULT_POS, bounds, size);
  const maxEnd = Math.max(0, bounds.right - bounds.left - size.w);
  const maxTop = Math.max(0, bounds.bottom - bounds.top - size.h);
  const ends = new Set([preferred.end, 0, maxEnd]);
  const tops = new Set([preferred.top, 0, maxTop]);
  for (const o of [...fields, ...primary]) {
    const start = rtl ? o.left - bounds.left : bounds.right - o.right;
    const end = rtl ? o.right - bounds.left : bounds.right - o.left;
    for (const x of [start - size.w, start, end - size.w, end]) ends.add(clamp(x, 0, maxEnd));
    for (const y of [o.top - bounds.top - size.h, o.top - bounds.top, o.bottom - bounds.top - size.h, o.bottom - bounds.top]) tops.add(clamp(y, 0, maxTop));
  }
  const overlap = ({ end, top }: CalcPos, list: Bounds[], limit = Infinity) => {
    const x = rtl ? bounds.left + end : bounds.right - end - size.w;
    const y = bounds.top + top;
    let area = 0;
    for (const o of list) {
      area += Math.max(0, Math.min(x + size.w, o.right) - Math.max(x, o.left)) * Math.max(0, Math.min(y + size.h, o.bottom) - Math.max(y, o.top));
      if (area > limit) return area;
    }
    return area;
  };
  const distance = (p: CalcPos) => Math.abs(p.end - preferred.end) + Math.abs(p.top - preferred.top);
  let best = preferred;
  let least: [number, number, number] = [overlap(best, primary), overlap(best, fields), 0];
  if (least[0] === 0 && least[1] === 0) return { pos: best, score: least };
  least[2] = distance(best);
  for (const top of tops) for (const end of ends) {
    const candidate = { end, top };
    const first = overlap(candidate, primary, least[0]);
    if (first > least[0]) continue;
    const second = overlap(candidate, fields, first === least[0] ? least[1] : Infinity);
    const next: [number, number, number] = [first, second, distance(candidate)];
    if (first < least[0] || second < least[1] || (second === least[1] && next[2] < least[2])) { best = candidate; least = next; }
  }
  return { pos: best, score: least };
}

/** Prefer a clear opening position without shrinking the editor. */
export function chooseDefaultPosition(bounds: Bounds | null, size: CalcSize, rtl: boolean, obstacles: Bounds[], essential: Bounds[] = []): CalcPos {
  return chooseDefaultPlacement(bounds, size, size, rtl, obstacles, essential).pos;
}

/**
 * The default opening geometry of the floating window (RM-8h-M2, D-497): the usual size at the usual corner when that leaves the entry fields clear; otherwise the
 * least-overlapping site, and when even that covers an essential control the window may open at its smallest usable size (never below `min`) to find a clear site.
 * A user-saved position or size is never passed here: the function only chooses the AUTOMATIC default.
 */
export function chooseDefaultPlacement(bounds: Bounds | null, size: CalcSize, min: CalcSize, rtl: boolean, obstacles: Bounds[], essential: Bounds[] = []): { pos: CalcPos; size: CalcSize } {
  if (!bounds || (!obstacles.length && !essential.length)) return { pos: clampPos(DEFAULT_POS, bounds, size), size };
  const visible = (o: Bounds) => o.right > bounds.left && o.left < bounds.right && o.bottom > bounds.top && o.top < bounds.bottom;
  const fields = obstacles.filter(visible);
  const primary = essential.filter(visible);
  const lo = { w: Math.min(size.w, min.w), h: Math.min(size.h, min.h) };
  const sizes = [size, { w: size.w, h: lo.h }, { w: lo.w, h: size.h }, lo]
    .filter((s, i, all) => all.findIndex((o) => o.w === s.w && o.h === s.h) === i);
  let best: { pos: CalcPos; size: CalcSize; score: number[] } | null = null;
  for (const candidate of sizes) {
    const found = searchPosition(bounds, candidate, rtl, fields, primary);
    const shrink = size.w * size.h - candidate.w * candidate.h;
    const score = [found.score[0], found.score[1], shrink, found.score[2]];
    if (!best || score.some((value, i) => i < best!.score.length && score.slice(0, i).every((v, j) => v === best!.score[j]) && value < best!.score[i]!)) {
      best = { pos: found.pos, size: candidate, score };
    }
    if (score[0] === 0 && score[1] === 0 && shrink === 0) break;
  }
  return { pos: best!.pos, size: best!.size };
}

/** True when the stored value still names a removed or unknown placement, so it is rewritten once in the current shape. */
export function needsCalcMigration(raw: unknown): boolean {
  if (raw === undefined || raw === null) return false;
  if (typeof raw !== "object" || Array.isArray(raw)) return true;
  const o = raw as Record<string, unknown>;
  return o.placement !== undefined && o.placement !== "side" && o.placement !== "floating" || (o.placement === undefined && o.mode !== undefined);
}

const rects = (selector: string): Bounds[] => [...document.querySelectorAll<HTMLElement>(selector)]
  .map((field) => field.getBoundingClientRect()).filter((box) => box.width > 0 && box.height > 0);
/** The entry fields the automatic floating default must avoid (all fields, and the essential ones that take priority: Branch, Description, Debit/Credit and the action bar). */
function readEntryFields(withDescription = false): { obstacles: Bounds[]; essential: Bounds[] } {
  return {
    obstacles: rects("#content :is(input:not([type=hidden]), select, textarea, button, .jrn-actions)"),
    essential: rects(`#content :is(#jrn-branch, ${withDescription ? "#jrn-desc, " : ""}.jrn-col-amt input, .jrn-actions)`),
  };
}
/**
 * True when the AUTOMATIC floating default (usual size, or the minimum size) can open without covering any essential entry control (D-498). When it cannot (for example the
 * 960x600 journal header row, where Date, Branch and Description fill the editor), the host opens the side dock instead. Never consulted for a saved or user-chosen geometry.
 */
export function automaticDefaultClears(): boolean {
  const bounds = readBounds();
  if (!bounds) return true;
  const root = rootPx(), rtl = document.documentElement.dir === "rtl";
  const aw = bounds.right - bounds.left, ah = bounds.bottom - bounds.top;
  const minW = Math.min(18 * root, aw), minH = Math.min(20 * root, ah);
  const baseW = clamp(22 * root, minW, Math.min(40 * root, aw)), baseH = clamp(25 * root, minH, Math.min(38 * root, ah));
  const { obstacles, essential } = readEntryFields(true);
  if (!essential.length) return true;
  const placed = chooseDefaultPlacement(bounds, { w: baseW, h: baseH }, { w: minW, h: minH }, rtl, obstacles, essential);
  const pos = clampPos(placed.pos, bounds, placed.size);
  const left = rtl ? bounds.left + pos.end : bounds.right - pos.end - placed.size.w, top = bounds.top + pos.top;
  return essential.every((box) => Math.min(left + placed.size.w, box.right) - Math.max(left, box.left) <= 0.5 || Math.min(top + placed.size.h, box.bottom) - Math.max(top, box.top) <= 0.5);
}

export function canFitFloating(bounds: Bounds | null, root: number): boolean {
  return !bounds || (bounds.right - bounds.left >= 18 * root && bounds.bottom - bounds.top >= 20 * root);
}

export function useFloatingFits(): boolean {
  const [fits, setFits] = useState(() => canFitFloating(readBounds(), rootPx()));
  useLayoutEffect(() => {
    const measure = () => setFits(canFitFloating(readBounds(), rootPx()));
    measure();
    const observer = typeof ResizeObserver !== "undefined" ? new ResizeObserver(measure) : null;
    const main = document.querySelector(".app-main");
    if (main) observer?.observe(main);
    window.addEventListener("resize", measure);
    return () => { observer?.disconnect(); window.removeEventListener("resize", measure); };
  }, []);
  return fits;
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

/** Preserve the preference on viewport changes. Only direct manipulation writes device-local state. */
export function useCalcWindow() {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const read = useCallback(() => {
    try { return readCalcWindow(store?.get(PREFERENCE_KEYS.calculator)); } catch { return readCalcWindow(undefined); }
  }, [store]);
  useEffect(() => {   // one-time safe migration of a legacy value (bottom dock, legacy shape, malformed): rewritten in the current shape, never throws
    try {
      const raw = store?.get(PREFERENCE_KEYS.calculator);
      if (!needsCalcMigration(raw)) return;
      const p = readCalcWindow(raw);
      if (p.placement === "side" && !p.pos && !p.size && !p.minimized) store?.remove(PREFERENCE_KEYS.calculator);
      else store?.set(PREFERENCE_KEYS.calculator, { placement: p.placement, ...p.pos, ...(p.size && { width: p.size.w, height: p.size.h }), ...(p.minimized && { minimized: true }) });
    } catch { /* best effort */ }
  }, [store]);
  const [pref, setPref] = useState(read);
  const latest = useRef(pref);
  useEffect(() => { if (version > 0) { latest.current = read(); setPref(latest.current); } }, [version, read]);
  const update = useCallback((patch: Partial<CalcWindowPref>) => {
    const next = { ...latest.current, ...patch };
    latest.current = next;
    setPref(next);
    try {
      if (next.placement === "side" && !next.pos && !next.size && !next.minimized) store?.remove(PREFERENCE_KEYS.calculator);
      else store?.set(PREFERENCE_KEYS.calculator, {
        placement: next.placement,
        ...next.pos,
        ...(next.size && { width: next.size.w, height: next.size.h }),
        ...(next.minimized && { minimized: true }),
      });
    } catch { /* Device-local persistence is best effort. */ }
  }, [store]);
  return { ...pref, update };
}

const GRIPS = ["n", "ne", "e", "se", "s", "sw", "w", "nw"] as const;
type Grip = typeof GRIPS[number];
interface Gesture { pointer: number; x: number; y: number; from: CalcGeometry; edge?: Grip; next: CalcGeometry }

/** Work with physical pointer movement while persisting the logical inline-end offset. */
function resize(from: CalcGeometry, edge: Grip, dx: number, dy: number, rtl: boolean, bounds: Bounds | null): CalcGeometry {
  const root = rootPx();
  const end = edge.includes(rtl ? "w" : "e");
  const start = edge.includes(rtl ? "e" : "w");
  const north = edge.includes("n");
  const south = edge.includes("s");
  const width = bounds ? bounds.right - bounds.left : 40 * root;
  const height = bounds ? bounds.bottom - bounds.top : 38 * root;
  const maxW = Math.min(40 * root, end ? from.size.w + from.pos.end : width - from.pos.end);
  const maxH = Math.min(38 * root, north ? from.size.h + from.pos.top : height - from.pos.top);
  const w = end || start ? clamp(from.size.w + dx * (edge.includes("e") ? 1 : -1), Math.min(maxW, 18 * root), maxW) : from.size.w;
  const h = north || south ? clamp(from.size.h + dy * (south ? 1 : -1), Math.min(maxH, 20 * root), maxH) : from.size.h;
  const size = { w, h };
  return { size, pos: clampPos({
    end: from.pos.end + (end ? from.size.w - w : 0),
    top: from.pos.top + (north ? from.size.h - h : 0),
  }, bounds, size) };
}

interface FrameProps {
  /** The automatic default (not an explicit user choice in this session) also keeps the Description clear (D-498). */
  strict?: boolean;
  title: string;
  pos: CalcPos | null;
  size: CalcSize | null;
  minimized: boolean;
  onChange(patch: Partial<CalcWindowPref>): void;
  onDock(): void;
  onClose(): void;
  focusRef: MutableRefObject<CalcFocusControl | null>;
  children: ReactNode;
}

export function FloatingCalculator({ strict, title, pos, size, minimized, onChange, onDock, onClose, focusRef, children }: FrameProps) {
  const { t, direction } = useI18n();
  const rtl = direction === "rtl";
  const ref = useRef<HTMLDivElement>(null);
  const barRef = useRef<HTMLDivElement>(null);
  const opener = useRef<HTMLElement | null>(document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null);
  const [area, setArea] = useState(() => ({ bounds: readBounds(), barHeight: 36, root: rootPx() }));
  const [automatic, setAutomatic] = useState<{ pos: CalcPos; size: CalcSize | null }>({ pos: DEFAULT_POS, size: null });
  const [live, setLive] = useState<CalcGeometry | null>(null);
  const gesture = useRef<Gesture | null>(null);
  const closing = useRef(false);

  useLayoutEffect(() => {
    let raf = 0;
    const measure = () => {
      const next = { bounds: readBounds(), barHeight: (barRef.current?.offsetHeight || 34) + 2, root: rootPx() };
      setArea((prev) => prev.root === next.root && prev.barHeight === next.barHeight &&
        prev.bounds?.left === next.bounds?.left && prev.bounds?.right === next.bounds?.right &&
        prev.bounds?.top === next.bounds?.top && prev.bounds?.bottom === next.bounds?.bottom ? prev : next);
    };
    const later = () => { if (!raf) raf = requestAnimationFrame(() => { raf = 0; measure(); }); };
    const observer = typeof ResizeObserver !== "undefined" ? new ResizeObserver(later) : null;
    const main = document.querySelector(".app-main");
    const observeFooter = () => {
      const footer = document.querySelector(".workspace-footer");
      if (footer) observer?.observe(footer);
    };
    for (const element of [barRef.current, main, document.querySelector(".app-topbar")]) {
      if (element) observer?.observe(element);
    }
    const regions = main && typeof MutationObserver !== "undefined" ? new MutationObserver(() => {
      observeFooter();
      later();
    }) : null;
    if (main) regions?.observe(main, { childList: true, subtree: true });
    observeFooter();
    measure();
    window.addEventListener("resize", later);
    return () => {
      window.removeEventListener("resize", later);
      observer?.disconnect();
      regions?.disconnect();
      cancelAnimationFrame(raf);
    };
  }, []);

  useLayoutEffect(() => {
    const windowElement = ref.current;
    return () => { if (!closing.current && windowElement?.contains(document.activeElement)) focusRef.current ??= "calc-mode"; };
  }, [focusRef]);

  useEffect(() => {
    const control = focusRef.current;
    if (!control) return;
    focusRef.current = null;
    ref.current?.querySelector<HTMLElement>(`[data-testid="${control}"]`)?.focus();
  }, [focusRef]);

  const { bounds, root, barHeight } = area;
  const availableW = bounds ? bounds.right - bounds.left : 40 * root;
  const availableH = bounds ? bounds.bottom - bounds.top : 38 * root;
  const minW = Math.min(18 * root, availableW), minH = Math.min(20 * root, availableH);
  const baseW = clamp(minimized ? 18 * root : live?.size.w ?? size?.w ?? 22 * root, minW, Math.min(40 * root, availableW));
  const baseH = minimized ? Math.min(barHeight, availableH) :
    clamp(live?.size.h ?? size?.h ?? 25 * root, minH, Math.min(38 * root, availableH));
  // Only the AUTOMATIC default may open smaller than the usual size (never below the minimum) to keep the entry fields clear; a saved or live size is never changed.
  const shrinkable = !pos && !live && !size && !minimized;
  const w = shrinkable && automatic.size ? automatic.size.w : baseW;
  const h = shrinkable && automatic.size ? automatic.size.h : baseH;
  const [layoutTick, setLayoutTick] = useState(0);
  useEffect(() => {   // the automatic default follows the entry form when it opens or closes after the window
    if (pos || live || typeof MutationObserver === "undefined") return;
    const content = document.getElementById("content");
    if (!content) return;
    let frame = 0;
    const observer = new MutationObserver(() => { cancelAnimationFrame(frame); frame = requestAnimationFrame(() => setLayoutTick((n) => n + 1)); });
    observer.observe(content, { childList: true, subtree: true });
    return () => { observer.disconnect(); cancelAnimationFrame(frame); };
  }, [pos, live]);
  useLayoutEffect(() => {
    if (pos || live) return;
    const { obstacles, essential } = readEntryFields(!!strict);
    const placed = chooseDefaultPlacement(bounds, { w: baseW, h: baseH }, shrinkable ? { w: minW, h: minH } : { w: baseW, h: baseH }, rtl, obstacles, essential);
    setAutomatic({ pos: placed.pos, size: shrinkable && (placed.size.w !== baseW || placed.size.h !== baseH) ? placed.size : null });
  }, [bounds, baseW, baseH, minW, minH, rtl, pos, live, shrinkable, strict, layoutTick]);
  const effective = { size: { w, h }, pos: clampPos(live?.pos ?? pos ?? automatic.pos, bounds, { w, h }) };
  const edge = bounds ? (rtl ? bounds.left : (document.documentElement.clientWidth || window.innerWidth) - bounds.right) : 0;
  const style = { insetInlineEnd: edge + effective.pos.end, insetBlockStart: (bounds?.top ?? 0) + effective.pos.top, width: w, height: h };

  const moved = (from: CalcGeometry, dx: number, dy: number) => ({
    ...from, pos: clampPos({ end: from.pos.end + (rtl ? dx : -dx), top: from.pos.top + dy }, bounds, from.size),
  });
  const start = (e: PointerEvent<HTMLElement>, grip?: Grip) => {
    if (e.button !== 0 || gesture.current || (!grip && (e.target as Element).closest("button:not(.calc-grip)"))) return;
    gesture.current = { pointer: e.pointerId, x: e.clientX, y: e.clientY, from: effective, edge: grip, next: effective };
    e.currentTarget.setPointerCapture?.(e.pointerId);
  };
  const update = (e: PointerEvent<HTMLElement>) => {
    const active = gesture.current;
    if (!active || active.pointer !== e.pointerId) return;
    const dx = e.clientX - active.x, dy = e.clientY - active.y;
    active.next = active.edge ? resize(active.from, active.edge, dx, dy, rtl, bounds) : moved(active.from, dx, dy);
    setLive(active.next);
  };
  const finish = (e: PointerEvent<HTMLElement>) => {
    const active = gesture.current;
    if (!active || active.pointer !== e.pointerId) return;
    gesture.current = null;
    setLive(null);
    if (e.type === "pointerup" && active.next !== active.from) {
      onChange(active.edge ? active.next : { pos: active.next.pos });
    }
  };
  const reset = () => onChange({ pos: null, size: null });
  const key = (e: KeyboardEvent<HTMLButtonElement>, resizing = false) => {
    if (e.key === "Home") { e.preventDefault(); if (resizing) reset(); else onChange({ pos: null }); return; }
    const step = STEP * (e.shiftKey ? 4 : 1);
    const dx = e.key === "ArrowLeft" ? -step : e.key === "ArrowRight" ? step : 0;
    const dy = e.key === "ArrowUp" ? -step : e.key === "ArrowDown" ? step : 0;
    if (!dx && !dy) return;
    e.preventDefault();
    onChange(resizing ? resize(effective, rtl ? "sw" : "se", dx, dy, rtl, bounds) : { pos: moved(effective, dx, dy).pos });
  };
  const close = () => {
    closing.current = true;
    onClose();
    const back = opener.current?.isConnected ? opener.current : document.querySelector<HTMLElement>("[data-testid='view-menu-button']");
    requestAnimationFrame(() => back?.focus());
  };

  return createPortal(
    <div ref={ref} dir={direction} className="calc-float" role="dialog" aria-label={title} data-testid="calc-float" data-calc-root
      data-end={effective.pos.end} data-top={effective.pos.top} data-minimized={minimized} style={style}
      onKeyDown={(e) => { if (e.key === "Escape" && !e.defaultPrevented) { e.preventDefault(); e.stopPropagation(); close(); } }}>
      <div ref={barRef} className="calc-float-bar" data-testid="calc-float-bar" onPointerDown={startBar}
        onPointerMove={update} onPointerUp={finish} onPointerCancel={finish} onLostPointerCapture={finish}>
        <button type="button" className="calc-bar-btn calc-grip" data-testid="calc-grip" aria-label={t("calc.move")} title={t("calc.move")} onKeyDown={(e) => key(e)}><span aria-hidden="true">⠿</span></button>
        <strong className="calc-float-title">{title}</strong>
        <button type="button" className="calc-bar-btn" data-testid="calc-mode" aria-label={t("calc.placement.side")} title={t("calc.placement.side")} onClick={onDock}>{rtl ? "⇤" : "⇥"}</button>
        <button type="button" className="calc-bar-btn" data-testid="calc-minimize" aria-label={t(minimized ? "calc.restore" : "calc.minimize")}
          title={t(minimized ? "calc.restore" : "calc.minimize")} aria-expanded={!minimized} onClick={() => onChange({ minimized: !minimized })}>{minimized ? "□" : "−"}</button>
        {!minimized && <button type="button" className="calc-bar-btn" data-testid="calc-keyboard-resize" aria-label={t("calc.resize_keyboard")}
        title={t("calc.resize_keyboard")} onKeyDown={(e) => key(e, true)}>{rtl ? "↙" : "↘"}</button>}
        <button type="button" className="calc-bar-btn" data-testid="calc-reset" aria-label={t("calc.reset_window")} title={t("calc.reset_window")} onClick={reset}>↺</button>
        <button type="button" className="calc-bar-btn" data-testid="calc-close" aria-label={t("calc.close")} title={t("calc.close")} onClick={close}>×</button>
      </div>
      <div className="calc-float-body" hidden={minimized}>{children}</div>
      {!minimized && GRIPS.map((grip) => (
        <span key={grip} aria-hidden="true" className={`calc-resize-grip calc-resize-${grip}`} data-testid={`calc-resize-${grip}`}
          data-inline-edge={grip.includes(rtl ? "e" : "w") ? "start" : grip.includes(rtl ? "w" : "e") ? "end" : undefined}
          onPointerDown={(e) => start(e, grip)} onPointerMove={update} onPointerUp={finish} onPointerCancel={finish} onLostPointerCapture={finish} />
      ))}

    </div>,
    document.body,
  );

  function startBar(e: PointerEvent<HTMLDivElement>) { start(e); }
}
