import { useLayoutEffect, useRef, type FocusEvent } from "react";

/**
 * The sticky action row of a workbook editor (R4-7a/7b; the journal's shared pattern, app.css `.jrn-actions`): Save/Cancel stay reachable on every tab. While the row is shown its height joins the page scroll
 * padding (`--sticky-bar-height`), and keyboard focus is scrolled into the padded scrollport, because the browser's own focus scroll ignores the bar when the field is already inside the viewport
 * (docked calculator at 1366x768). `ready` is false while the editor still shows its loading state (the row is not mounted yet).
 */
export function useStickyActionBar(ready: boolean) {
  const barRef = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const el = barRef.current;
    if (!ready || !el) return;
    const root = document.documentElement;
    const apply = () => root.style.setProperty("--sticky-bar-height", `${Math.ceil(el.getBoundingClientRect().height)}px`);
    apply();
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(apply) : null;
    ro?.observe(el);
    return () => { ro?.disconnect(); root.style.removeProperty("--sticky-bar-height"); };
  }, [ready]);
  const keepFocusAboveBar = (e: FocusEvent<HTMLFormElement>) => {
    const target = e.target as HTMLElement;
    if (barRef.current?.contains(target) || typeof target.scrollIntoView !== "function") return;
    target.scrollIntoView({ block: "nearest" });
  };
  return { barRef, keepFocusAboveBar };
}
