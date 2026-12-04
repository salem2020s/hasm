import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useKeepInViewport } from "./useKeepInViewport";

/** One entry of an ActionMenu. `current` marks the page the entry opens (aria-current), it is not a checked state. */
export interface ActionMenuItem {
  id: string;
  label: string;
  onSelect: () => void;
  current?: boolean;
  /** Stable test hook (data-testid) kept from the control the entry replaced. */
  testId?: string;
}

interface Props {
  /** Visible text of the button (for example the signed-in user's name). */
  label: ReactNode;
  /** Accessible name of the button and of the menu. It must contain the visible text (label in name). */
  ariaLabel: string;
  items: ActionMenuItem[];
  testId?: string;
}

/**
 * A click/keyboard menu button listing plain actions (Revision 5 slice R5-1a: the user group of the application header). It follows the same interaction contract as the View and Help menus
 * (ArrowDown/ArrowUp open and move, Home/End, Escape closes and returns focus to the button, Tab leaves, an outside press closes) and reuses their popup styling. Choosing an entry closes the
 * menu, returns focus to the button and then runs the action; opening, closing or navigating the menu never changes page content or typed input. Entries with side effects keep their own
 * guards: the caller wraps `onSelect` (for example in the unsaved-changes guard), this component adds no behaviour and no permission logic.
 */
export function ActionMenu({ label, ariaLabel, items, testId = "action-menu" }: Props) {
  const [open, setOpen] = useState(false);
  const btn = useRef<HTMLButtonElement>(null);
  const root = useRef<HTMLSpanElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const menuId = useId();

  useLayoutEffect(() => {
    if (!open) return;
    const fit = () => { const el = list.current; if (!el) return; el.style.maxBlockSize = ""; const top = el.getBoundingClientRect().top; el.style.maxBlockSize = `${Math.max(120, window.innerHeight - top - 8)}px`; };
    fit();
    window.addEventListener("resize", fit);
    return () => window.removeEventListener("resize", fit);
  }, [open]);

  useKeepInViewport(list, open);

  useEffect(() => {
    if (!open) return;
    const down = (e: MouseEvent) => { if (!root.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", down);
    return () => document.removeEventListener("mousedown", down);
  }, [open]);

  const entries = (): HTMLElement[] => Array.from(root.current?.querySelectorAll<HTMLElement>("[role='menuitem']") ?? []);
  const openMenu = (focus: "first" | "last") => {
    setOpen(true);
    requestAnimationFrame(() => { const e = entries(); (focus === "first" ? e[0] : e[e.length - 1])?.focus(); });
  };
  const close = (returnFocus: boolean) => { setOpen(false); if (returnFocus) btn.current?.focus(); };

  const onButtonKey = (e: KeyboardEvent<HTMLButtonElement>) => {
    if (e.key === "Escape" && open) { e.preventDefault(); e.stopPropagation(); close(true); return; }
    if (e.key === "ArrowDown") { e.preventDefault(); openMenu("first"); }
    else if (e.key === "ArrowUp") { e.preventDefault(); openMenu("last"); }
  };
  const onMenuKey = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); close(true); return; }
    const all = entries();
    const i = all.indexOf(document.activeElement as HTMLElement);
    const go = (n: number) => { e.preventDefault(); all[(n + all.length) % all.length]?.focus(); };
    if (e.key === "ArrowDown") go(i + 1);
    else if (e.key === "ArrowUp") go(i - 1);
    else if (e.key === "Home") go(0);
    else if (e.key === "End") go(all.length - 1);
    else if (e.key === "Tab") close(false);
  };

  return (
    <span className="view-menu action-menu" ref={root}>
      <button ref={btn} type="button" className="ghost view-menu-button action-menu-button" data-testid={`${testId}-button`} aria-label={ariaLabel} aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menuId : undefined}
        onClick={() => (open ? close(false) : openMenu("first"))} onKeyDown={onButtonKey}>
        <span className="action-menu-label">{label}</span><span aria-hidden="true"> ▾</span>
      </button>
      {open && (
        <div ref={list} id={menuId} role="menu" className="view-menu-list" data-testid={testId} aria-label={ariaLabel} onKeyDown={onMenuKey}>
          {items.map((it) => (
            <button key={it.id} type="button" role="menuitem" className="view-menu-item" data-testid={it.testId} aria-current={it.current ? "page" : undefined} tabIndex={-1}
              onClick={() => { close(true); it.onSelect(); }}>{it.label}</button>
          ))}
        </div>
      )}
    </span>
  );
}
