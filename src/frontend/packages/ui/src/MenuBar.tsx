import { useRef, type KeyboardEvent, type ReactNode } from "react";

/**
 * The application menu bar (Revision 5 slice R5-1b): a labelled group of header button menus (Go, View, Help). It only hosts them; every menu keeps its own contract and guards, and the
 * bar adds no command and no permission logic. Keyboard: with focus on a menu button (its menu closed), ArrowRight/ArrowLeft move to the next/previous menu button (mirrored in RTL),
 * Home/End to the first/last; Tab still moves through the buttons one by one. Arrow keys inside an open menu belong to that menu. Moving never opens a menu or changes page content.
 */
export function MenuBar({ label, children }: { label: string; children: ReactNode }) {
  const root = useRef<HTMLDivElement>(null);
  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const target = e.target as HTMLElement;
    if (!target.matches("button[aria-haspopup='menu']") || target.closest("[role='menu']") || target.getAttribute("aria-expanded") === "true") return;
    if (e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
    const buttons = Array.from(root.current?.querySelectorAll<HTMLButtonElement>("button[aria-haspopup='menu']") ?? []).filter((b) => !b.closest("[role='menu']") && !b.disabled);
    const i = buttons.indexOf(target as HTMLButtonElement);
    if (i < 0) return;
    const rtl = root.current ? getComputedStyle(root.current).direction === "rtl" : false;
    const next = rtl ? "ArrowLeft" : "ArrowRight", prev = rtl ? "ArrowRight" : "ArrowLeft";
    const go = (n: number) => { e.preventDefault(); buttons[(n + buttons.length) % buttons.length]?.focus(); };
    if (e.key === next) go(i + 1);
    else if (e.key === prev) go(i - 1);
    else if (e.key === "Home") go(0);
    else if (e.key === "End") go(buttons.length - 1);
  };
  return <div ref={root} className="app-menu-bar" role="toolbar" aria-label={label} data-testid="app-menu-bar" onKeyDown={onKeyDown}>{children}</div>;
}
