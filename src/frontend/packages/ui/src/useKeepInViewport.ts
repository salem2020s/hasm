import { useLayoutEffect, type RefObject } from "react";

/**
 * Keeps an absolutely positioned popup (the header menus) fully inside the window horizontally. The popup is anchored to the inline end of its button, which on a phone-width
 * window (and in either direction) can push it past a window edge; this shifts it back by the overflow (a physical translate, so it is correct in LTR and RTL) and re-checks
 * on resize. It only moves the popup box: content, focus order and typed input are untouched. `margin` keeps a small gap to the edge.
 */
export function useKeepInViewport(ref: RefObject<HTMLElement | null>, open: boolean, margin = 8): void {
  useLayoutEffect(() => {
    if (!open) return;
    const place = () => {
      const el = ref.current;
      if (!el) return;
      el.style.transform = "";
      const r = el.getBoundingClientRect();
      const vw = document.documentElement.clientWidth || window.innerWidth;
      let dx = 0;
      if (r.right > vw - margin) dx = vw - margin - r.right;
      if (r.left + dx < margin) dx = margin - r.left;
      if (dx !== 0) el.style.transform = `translateX(${Math.round(dx)}px)`;
    };
    place();
    window.addEventListener("resize", place);
    return () => window.removeEventListener("resize", place);
  }, [ref, open, margin]);
}
