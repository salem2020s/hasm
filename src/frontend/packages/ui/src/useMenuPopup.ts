import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type RefObject } from "react";
import { useKeepInViewport } from "./useKeepInViewport";

/** What the shared popup behaviour hands to a button menu (ActionMenu, ViewMenu): refs for the three elements, the open state and the keyboard handlers. */
export interface MenuPopup {
  open: boolean;
  menuId: string;
  btn: RefObject<HTMLButtonElement | null>;
  root: RefObject<HTMLSpanElement | null>;
  list: RefObject<HTMLDivElement | null>;
  openMenu(focus: "first" | "last"): void;
  /** Closes the popup; `returnFocus` puts focus back on the button (Escape, choosing an entry). */
  close(returnFocus: boolean): void;
  onButtonKey(e: KeyboardEvent<HTMLButtonElement>): void;
  onMenuKey(e: KeyboardEvent<HTMLDivElement>): void;
}

/**
 * The open/close, keyboard and placement behaviour shared by the header button menus (Revision 5, R5-1b: extracted from ActionMenu and ViewMenu, review follow-up F5 of PR 461).
 * ArrowDown/ArrowUp on the button open on the first/last entry, arrows wrap inside the menu, Home/End, Escape closes and returns focus to the button, Tab leaves, an outside press
 * closes; the popup never grows past the bottom of the window (it scrolls inside itself) and is kept inside the window horizontally. It adds no behaviour of its own: choosing an
 * entry is the caller's `close(true)` followed by its action, so every guard stays with the action.
 */
export function useMenuPopup(entrySelector = "[role='menuitem']"): MenuPopup {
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

  const entries = (): HTMLElement[] => Array.from(root.current?.querySelectorAll<HTMLElement>(entrySelector) ?? []);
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

  return { open, menuId, btn, root, list, openMenu, close, onButtonKey, onMenuKey };
}
