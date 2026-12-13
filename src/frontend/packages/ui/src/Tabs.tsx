import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useI18n } from "./i18n";
import { PREFERENCE_KEYS } from "./PreferenceStore";
import { usePreferenceStore, usePreferenceVersion } from "./ViewPreferences";

/**
 * The one shared Tabs component (HASM UI standard for tabs): used by Web and Tauri alike. Sections of ONE screen only (never separate modules or sequential steps).
 * - Accessible tab semantics (tablist / tab / tabpanel, roving tabindex, aria-selected, aria-controls / aria-labelledby).
 * - Keyboard: Left/Right (mirrored in RTL), Home, End move AND activate; disabled tabs are skipped; Tab leaves the tablist into the active panel.
 * - Every panel stays MOUNTED; inactive panels are `hidden` and `inert`, so form state is never reset by switching and hidden fields are unreachable.
 * - Indicators: `invalid` (error mark + text for assistive technology) and `dirty` (unsaved marker) per tab.
 * - Narrow containers: a single label longer than the strip wraps inside it (never wider than the strip); otherwise the tablist scrolls horizontally and shows an edge-fade cue (data-more-start / data-more-end on the strip, logical so it is mirrored in RTL) on the side that has more tabs; the active tab is scrolled into view again whenever width, direction, a label, a badge or the text size changes. On phones the CSS wraps the tabs instead (nothing is hidden).
 * Controlled (`value` + `onChange`) or uncontrolled (`defaultValue`).
 */
export interface TabItem {
  id: string;
  label: string;
  content: ReactNode;
  disabled?: boolean;
  /** The tab contains invalid fields: shows an error indicator. */
  invalid?: boolean;
  /** The tab contains unsaved edits: shows a marker. */
  dirty?: boolean;
  /** Localized indicator for new activity in the panel. */
  activityLabel?: string;
}

export interface TabsProps {
  tabs: TabItem[];
  label: string;
  value?: string;
  defaultValue?: string;
  onChange?: (id: string) => void;
  testId?: string;
}

const REPORT_TABS = {
  cheques: ["register", "due_soon"],
  receivables: ["open_items", "ageing"],
} as const;

type ReportScreen = keyof typeof REPORT_TABS;
function reportTabs(raw: unknown): Partial<Record<ReportScreen, string>> {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return {};
  const data = raw as Record<string, unknown>;
  return Object.fromEntries((Object.keys(REPORT_TABS) as ReportScreen[])
    .filter((screen) => (REPORT_TABS[screen] as readonly unknown[]).includes(data[screen]))
    .map((screen) => [screen, data[screen] as string]));
}

/** Opt-in read-only report preference. Call only for a normal screen visit; a route can
 * choose its own active tab without writing over this preference. */
export function useRememberedReportTab<S extends ReportScreen>(screen: S) {
  type Id = (typeof REPORT_TABS)[S][number];
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const load = () => (reportTabs(store?.get(PREFERENCE_KEYS.reportTabs))[screen] ?? REPORT_TABS[screen][0]) as Id;
  const [selected, setSelected] = useState(load);
  useEffect(() => {
    setSelected((reportTabs(store?.get(PREFERENCE_KEYS.reportTabs))[screen] ?? REPORT_TABS[screen][0]) as Id);
  }, [screen, store, version]);
  const choose = (id: string) => {
    if (!(REPORT_TABS[screen] as readonly string[]).includes(id)) return;
    setSelected(id as Id);
    const previous = reportTabs(store?.get(PREFERENCE_KEYS.reportTabs));
    store?.set(PREFERENCE_KEYS.reportTabs, { ...previous, [screen]: id });
  };
  return [selected, choose] as const;
}

/** Width of the edge fade in app.css (`--tabs-fade-start/end`); an active tab is scrolled clear of it. */
const FADE_REM = 1.75;

export function Tabs({ tabs, label, value, defaultValue, onChange, testId }: TabsProps) {
  const { t, direction } = useI18n();
  const base = useId();
  const [inner, setInner] = useState(defaultValue ?? tabs.find((x) => !x.disabled)?.id ?? tabs[0]?.id ?? "");
  const listRef = useRef<HTMLDivElement>(null);
  const active = value ?? inner;
  const enabled = tabs.filter((x) => !x.disabled);
  const tabKey = tabs.map((x) => x.id).join("\u0000");

  // Overflow cue: which edge(s) of the strip hide further tabs. scrollLeft is negative in RTL, so the distance travelled is its absolute value (inline-start = 0).
  const [more, setMore] = useState({ start: false, end: false });
  const measure = useCallback(() => {
    const el = listRef.current;
    if (!el) return;
    const travelled = Math.abs(el.scrollLeft);
    const max = el.scrollWidth - el.clientWidth;
    const next = { start: travelled > 1, end: max > 1 && travelled < max - 1 };
    setMore((m) => (m.start === next.start && m.end === next.end ? m : next));
  }, []);
  useEffect(() => {
    const el = listRef.current;
    if (!el) return;
    measure();
    el.addEventListener("scroll", measure, { passive: true });
    const ro = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(measure);
    ro?.observe(el);
    Array.from(el.children).forEach((c) => ro?.observe(c)); // a tab whose label changes width (language switch, new indicator) changes the overflow too
    window.addEventListener("resize", measure);
    return () => { el.removeEventListener("scroll", measure); ro?.disconnect(); window.removeEventListener("resize", measure); };
  }, [measure, tabKey]);
  // Keep the active tab visible AND clear of the edge fade: only the tablist scrolls (never the window), sign-agnostic through bounding boxes (RTL included),
  // and nothing happens when the strip is wrapped or fits, or the active tab already sits inside the unfaded zone (so opening a screen never moves the page).
  // The fade (FADE_REM, the same 1.75rem as app.css) shows only on a side that hides further tabs; the browser clamps the scroll at the ends, where there is no fade.
  // R4-6: it re-runs whenever the geometry can have changed (strip width, any tab's width through a label, badge or text-size change, direction), not only when the selection changes.
  const activeRef = useRef(active);
  activeRef.current = active;
  const reveal = useCallback(() => {
    const list = listRef.current;
    const tab = list?.querySelector<HTMLElement>(`[data-tab="${CSS.escape(activeRef.current)}"]`);
    if (!list || !tab || list.scrollWidth <= list.clientWidth + 1) return;
    const l = list.getBoundingClientRect(), r = tab.getBoundingClientRect();
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    const pad = r.width + 2 * FADE_REM * rem <= l.width ? FADE_REM * rem : 0; // a tab wider than the unfaded zone is only brought into view
    if (r.left < l.left + pad) list.scrollLeft -= l.left + pad - r.left;
    else if (r.right > l.right - pad) list.scrollLeft += r.right - (l.right - pad);
  }, []);
  const geometryKey = tabs.map((x) => `${x.id}\u0001${x.label}\u0001${x.invalid ? 1 : 0}${x.dirty ? 1 : 0}:${x.activityLabel ?? ""}`).join("\u0000");
  useEffect(() => { reveal(); }, [active, direction, geometryKey, reveal]);
  useEffect(() => {
    const el = listRef.current;
    if (!el || typeof ResizeObserver === "undefined") return;
    const ro = new ResizeObserver(reveal);
    ro.observe(el);
    Array.from(el.children).forEach((c) => ro.observe(c));
    return () => ro.disconnect();
  }, [tabKey, reveal]);

  const select = (id: string, focus: boolean) => {
    // Keyboard moves focus NOW, in the key event: every tab button is always mounted, and a button with tabindex -1 is focusable by script.
    // Never defer this (requestAnimationFrame/timeout): a late frame would pull focus out of a field the user entered meanwhile, and their typing or Enter would land on a tab.
    if (focus) listRef.current?.querySelector<HTMLElement>(`[data-tab="${CSS.escape(id)}"]`)?.focus();
    if (value === undefined) setInner(id);
    onChange?.(id);
  };

  const onKey = (e: KeyboardEvent<HTMLButtonElement>) => {
    const i = enabled.findIndex((x) => x.id === active);
    const next = direction === "rtl" ? "ArrowLeft" : "ArrowRight";
    const prev = direction === "rtl" ? "ArrowRight" : "ArrowLeft";
    let target: TabItem | undefined;
    if (e.key === next) target = enabled[(i + 1) % enabled.length];
    else if (e.key === prev) target = enabled[(i - 1 + enabled.length) % enabled.length];
    else if (e.key === "Home") target = enabled[0];
    else if (e.key === "End") target = enabled[enabled.length - 1];
    if (!target) return;
    e.preventDefault();
    select(target.id, true);
  };

  return (
    <div className="tabs-root" data-testid={testId}>
      <div className="tabs-strip" data-more-start={more.start || undefined} data-more-end={more.end || undefined}>
      <div role="tablist" aria-label={label} className="tabs" ref={listRef}>
        {tabs.map((x) => (
          <button key={x.id} type="button" role="tab" id={`${base}-tab-${x.id}`} data-tab={x.id} aria-selected={active === x.id} aria-controls={`${base}-panel-${x.id}`}
            tabIndex={active === x.id ? 0 : -1} disabled={x.disabled} className={`tab${active === x.id ? " is-active" : ""}${x.invalid ? " has-error" : ""}`}
            onClick={() => select(x.id, false)} onKeyDown={onKey}>
            {x.label}
            {x.invalid && <><span className="tab-error" aria-hidden="true">!</span><span className="visually-hidden"> ({t("tabs.has_errors")})</span></>}
            {x.dirty && <><span className="tab-dot" aria-hidden="true" /><span className="visually-hidden"> ({t("tabs.unsaved")})</span></>}
            {x.activityLabel && <span className="chip chip-warn"> {x.activityLabel}</span>}
          </button>
        ))}
      </div>
      </div>
      {tabs.map((x) => (
        <div key={x.id} role="tabpanel" id={`${base}-panel-${x.id}`} aria-labelledby={`${base}-tab-${x.id}`} hidden={active !== x.id} inert={active !== x.id} className="tab-panel">
          {x.content}
        </div>
      ))}
    </div>
  );
}
