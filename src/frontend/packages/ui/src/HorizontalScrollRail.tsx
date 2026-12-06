import { useLayoutEffect, useRef, useState, type KeyboardEvent, type RefObject } from "react";
import "./HorizontalScrollRail.css";

interface HorizontalScrollRailProps {
  viewport: RefObject<HTMLElement | null>;
  content: RefObject<HTMLElement | null>;
  label: string;
  direction: "ltr" | "rtl";
}

/**
 * A native horizontal control for an existing overflow owner. Mount beside that owner, inside
 * the relevant vertical scroll area. The caller supplies the visible label and a focusable owner.
 * The owner retains wheel, touch and programmatic scrolling, and owns all business content.
 */
export function HorizontalScrollRail({ viewport, content, label, direction }: HorizontalScrollRailProps) {
  const railRef = useRef<HTMLDivElement>(null);
  const [range, setRange] = useState(0);

  useLayoutEffect(() => {
    const owner = viewport.current;
    const rail = railRef.current;
    if (!owner || !rail) return;
    const sync = () => { if (rail.scrollLeft !== owner.scrollLeft) rail.scrollLeft = owner.scrollLeft; };
    const measure = () => {
      const next = owner.scrollWidth - owner.clientWidth;
      if (next <= 0 && document.activeElement === rail) owner.focus({ preventScroll: true });
      setRange(Math.max(0, next));
      sync();
    };
    measure();
    owner.addEventListener("scroll", sync, { passive: true });
    window.addEventListener("resize", measure);
    const observer = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(measure);
    observer?.observe(owner);
    if (content.current) observer?.observe(content.current);
    return () => {
      owner.removeEventListener("scroll", sync);
      window.removeEventListener("resize", measure);
      observer?.disconnect();
    };
  }, [viewport, content, direction]);

  useLayoutEffect(() => {
    if (railRef.current && viewport.current) railRef.current.scrollLeft = viewport.current.scrollLeft;
  }, [viewport, range, direction]);

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const owner = viewport.current;
    if (!owner || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const end = direction === "rtl" ? -range : range;
    const delta = Math.max(1, Math.round(owner.clientWidth / 10));
    let offset: number;
    switch (event.key) {
      case "Home": offset = 0; break;
      case "End": offset = end; break;
      case "ArrowLeft": offset = owner.scrollLeft - delta; break;
      case "ArrowRight": offset = owner.scrollLeft + delta; break;
      default: return;
    }
    event.preventDefault();
    owner.scrollLeft = Math.min(Math.max(0, end), Math.max(Math.min(0, end), offset));
    event.currentTarget.scrollLeft = owner.scrollLeft;
  };

  return (
    <div ref={railRef} className="horizontal-scroll-rail" role="region" aria-label={label}
      dir={direction} hidden={range === 0} tabIndex={0} onKeyDown={onKeyDown}
      onScroll={(event) => {
        const owner = viewport.current;
        if (owner && owner.scrollLeft !== event.currentTarget.scrollLeft) owner.scrollLeft = event.currentTarget.scrollLeft;
      }}>
      <div aria-hidden="true" className="horizontal-scroll-rail-track" style={{ inlineSize: `calc(100% + ${range}px)` }} />
    </div>
  );
}
