import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { ChevronIcon } from "./icons";
import { useI18n } from "./i18n";

export interface MenuItem {
  id: string;
  label: string;
  children?: MenuItem[];
  disabled?: boolean;
  /** Decorative leading icon (top level of a vertical menu). */
  icon?: ReactNode;
  /** Short status text shown beside the label, e.g. "Coming soon". Part of the accessible name. */
  badge?: string;
}

interface Props {
  items: MenuItem[];
  label: string;
  /** The ONLY way to choose a destination: called by a click or Enter/Space on a leaf. Hovering never selects. */
  onSelect: (item: MenuItem) => void;
  currentId?: string;
  /** Hover-intent delay before a submenu expands (ms). */
  hoverDelayMs?: number;
  /** "vertical" is the sidebar layout: submenus fly out toward the content area (inline-end of the sidebar). */
  orientation?: "horizontal" | "vertical";
}

const keyOf = (path: string[]) => path.join(">");
const GRACE_MS = 400;
/** Pointer devices that can hover (mouse, trackpad). Touch keeps tap-to-toggle. Without matchMedia (tests) hover is assumed. */
const canHover = () => typeof window === "undefined" || typeof window.matchMedia !== "function" || window.matchMedia("(hover: hover) and (pointer: fine)").matches;

/** Keys of the groups that contain the item `id` (its ancestors), so the group of the current route is open. */
function ancestorKeys(list: MenuItem[], id: string | undefined, parent: string[] = []): string[] | null {
  if (!id) return null;
  for (const item of list) {
    const path = [...parent, item.id];
    if (item.id === id) return parent.map((_, i) => keyOf(parent.slice(0, i + 1)));
    const found = item.children ? ancestorKeys(item.children, id, path) : null;
    if (found) return found;
  }
  return null;
}

/**
 * Cascading (multi-level) menu. Hover (or focus + ArrowDown/Enter) EXPANDS a submenu; the final selection requires a click or Enter, so
 * moving the pointer across the menu never navigates. Keyboard: Left/Right (mirrored in RTL) move across the top level, Down/Up move in
 * a submenu, Enter/Space opens or selects, Escape closes and restores focus. Works identically in the web app and the Tauri window.
 *
 * The vertical (sidebar) variant is an accordion (QA-10): groups expand INLINE and stay open until toggled (several can be open), so a long
 * menu can scroll inside its own container and nothing is clipped by it. The group that holds the current route is opened automatically.
 * The open state lives in component state only (kept while the menu stays mounted, i.e. for the session; never persisted). Hover (D-027, on devices
 * that can hover) expands a group inline after the hover-intent delay and never navigates; a hover-opened group closes when another group opens by hover,
 * or after a short grace period once the pointer leaves the whole menu, never while it holds keyboard focus; a click on it keeps it open. Touch: tap toggles. Up/Down walk every visible item; the arrow facing the content (mirrored in RTL) opens a group, the opposite one
 * closes it; Escape inside a group closes it and returns to the group button.
 */
export function CascadingMenu({ items, label, onSelect, currentId, hoverDelayMs = 150, orientation = "horizontal" }: Props) {
  const vertical = orientation === "vertical";
  const { direction } = useI18n();
  const [openPath, setOpenPath] = useState<string[]>([]);
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(() => new Set(vertical ? ancestorKeys(items, currentId) ?? [] : []));
  const baseId = useId();
  const hoverOpened = useRef(new Set<string>());   // groups opened by hover and not yet pinned by a click / the current route
  const expandedRef = useRef(expanded);
  expandedRef.current = expanded;
  const grace = useRef<ReturnType<typeof setTimeout> | null>(null);
  const clearGrace = () => { if (grace.current) clearTimeout(grace.current); grace.current = null; };
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const root = useRef<HTMLUListElement>(null);

  const clearTimer = () => {
    if (timer.current) clearTimeout(timer.current);
    timer.current = null;
  };
  useEffect(() => () => { clearTimer(); clearGrace(); }, []);

  // The group of the current route is always open (also after navigating by link, Back, or choosing from the page).
  useEffect(() => {
    if (!vertical) return;
    const keys = ancestorKeys(items, currentId);
    if (keys?.length) {
      keys.forEach((k) => hoverOpened.current.delete(k));   // the current route's group stays open
      setExpanded((cur) => (keys.every((k) => cur.has(k)) ? cur : new Set([...cur, ...keys])));
    }
  }, [vertical, items, currentId]);

  // The active item is brought into view on load and on every route change, once its group is open (QL34-M4a). The nearest scrollable ancestor is moved just enough ("nearest": an item that is
  // already visible does not move). It is done by hand, not with `scrollIntoView`, so it never scrolls the page itself and never touches the page's own scroll-into-view behaviour.
  const currentOpen = vertical && !!currentId && (ancestorKeys(items, currentId) ?? []).every((k) => expanded.has(k));
  useEffect(() => {
    const el = currentOpen ? root.current?.querySelector<HTMLElement>('[aria-current="page"]') : null;
    if (!el) return;
    let box: HTMLElement | null = el.parentElement;
    while (box && !(box.scrollHeight > box.clientHeight && /(auto|scroll)/.test(getComputedStyle(box).overflowY))) box = box.parentElement;
    if (!box) return;
    const r = el.getBoundingClientRect();
    const c = box.getBoundingClientRect();
    if (r.top < c.top) box.scrollTop += r.top - c.top;
    else if (r.bottom > c.bottom) box.scrollTop += r.bottom - c.bottom;
  }, [currentOpen, currentId]);

  const toggle = (key: string, open: boolean) => { hoverOpened.current.delete(key); setExpanded((cur) => { const next = new Set(cur); if (open) next.add(key); else next.delete(key); return next; }); };

  const holdsFocus = (key: string) => !!document.getElementById(listId(key.split(">")))?.contains(document.activeElement);
  /** Closes the hover-opened groups (except `keep` and any that hold keyboard focus). */
  const closeHoverOpened = (keep: string[] = []) => {
    const drop = [...hoverOpened.current].filter((k) => !keep.includes(k) && !holdsFocus(k));
    if (drop.length === 0) return;
    drop.forEach((k) => hoverOpened.current.delete(k));
    setExpanded((cur) => { const next = new Set(cur); drop.forEach((k) => next.delete(k)); return next; });
  };
  const hoverOpen = (path: string[]) => {
    const key = keyOf(path);
    closeHoverOpened(path.map((_, i) => keyOf(path.slice(0, i + 1))));
    if (expandedRef.current.has(key)) return;
    hoverOpened.current.add(key);
    setExpanded((cur) => new Set([...cur, key]));
  };

  // Clicking or focusing elsewhere closes the flyout menu (the sidebar accordion stays as the user left it).
  useEffect(() => {
    if (vertical) return;
    const away = (e: Event) => {
      if (root.current && !root.current.contains(e.target as Node)) setOpenPath([]);
    };
    document.addEventListener("pointerdown", away);
    document.addEventListener("focusin", away);
    return () => {
      document.removeEventListener("pointerdown", away);
      document.removeEventListener("focusin", away);
    };
  }, [vertical]);

  const hoverOpenRef = useRef(hoverOpen);
  hoverOpenRef.current = hoverOpen;
  const expandLater = useCallback((path: string[]) => {
    clearTimer();
    timer.current = setTimeout(() => (vertical ? hoverOpenRef.current(path) : setOpenPath(path)), hoverDelayMs);
  }, [hoverDelayMs, vertical]);

  const choose = (item: MenuItem, path: string[]) => {
    if (item.disabled) return;
    clearTimer();
    if (item.children?.length && vertical) {
      const key = keyOf(path);
      toggle(key, hoverOpened.current.has(key) ? true : !expanded.has(key));   // a click on a hover-opened group keeps it open (pins it)
    } else if (item.children?.length) {
      setOpenPath((cur) => (cur.join("/") === path.join("/") ? path.slice(0, -1) : path)); // click toggles
    } else {
      if (!vertical) setOpenPath([]);
      onSelect(item);
    }
  };

  const move = (target: HTMLElement, delta: number) => {
    const list = target.closest("ul");
    if (!list) return;
    const buttons = Array.from(list.querySelectorAll<HTMLElement>(":scope > li > [role='menuitem']:not([aria-disabled='true'])"));
    const at = buttons.indexOf(target);
    if (at >= 0 && buttons.length > 0) buttons[(at + delta + buttons.length) % buttons.length]?.focus();
  };

  /** Vertical menu: Up/Down walk every visible item (group buttons and the leaves of open groups) in order. */
  const moveFlat = (target: HTMLElement, delta: number) => {
    const all = Array.from(root.current?.querySelectorAll<HTMLElement>("[role='menuitem']:not([aria-disabled='true'])") ?? []);
    const at = all.indexOf(target);
    if (at >= 0 && all.length > 0) all[(at + delta + all.length) % all.length]?.focus();
  };

  const onVerticalKeyDown = (e: KeyboardEvent<HTMLElement>, item: MenuItem, path: string[]) => {
    const forward = direction === "rtl" ? "ArrowLeft" : "ArrowRight";
    const backward = direction === "rtl" ? "ArrowRight" : "ArrowLeft";
    const target = e.currentTarget;
    const key = keyOf(path);
    const hasChildren = !!item.children?.length && !item.disabled;
    const focusParent = () => (target.closest("ul")?.closest("li")?.querySelector(":scope > [role='menuitem']") as HTMLElement | null)?.focus();
    if (e.key === "ArrowDown") { e.preventDefault(); moveFlat(target, 1); }
    else if (e.key === "ArrowUp") { e.preventDefault(); moveFlat(target, -1); }
    else if (e.key === forward && hasChildren) {
      e.preventDefault();
      toggle(key, true);
      requestAnimationFrame(() => target.parentElement?.querySelector<HTMLElement>(":scope > ul [role='menuitem']")?.focus());
    } else if (e.key === backward && hasChildren && expanded.has(key)) { e.preventDefault(); toggle(key, false); }
    else if ((e.key === backward || e.key === "Escape") && path.length > 1) {
      // inside a group: close it and return to its button. (At the top level Escape is left to the host, e.g. the drawer.)
      e.preventDefault();
      toggle(keyOf(path.slice(0, -1)), false);
      focusParent();
    }
  };

  const onKeyDown = (e: KeyboardEvent<HTMLElement>, item: MenuItem, path: string[], topLevel: boolean) => {
    if (vertical) { onVerticalKeyDown(e, item, path); return; }
    const forward = direction === "rtl" ? "ArrowLeft" : "ArrowRight";
    const backward = direction === "rtl" ? "ArrowRight" : "ArrowLeft";
    const target = e.currentTarget;
    const hasChildren = !!item.children?.length;
    if (e.key === "Escape") {
      setOpenPath([]);
      (root.current?.querySelector("[role='menuitem']") as HTMLElement | null)?.focus();
      return;
    }
    if (topLevel && vertical) {
      if (e.key === "ArrowDown") { e.preventDefault(); move(target, 1); }
      else if (e.key === "ArrowUp") { e.preventDefault(); move(target, -1); }
      else if (e.key === forward && hasChildren) {
        e.preventDefault();
        setOpenPath(path);
        requestAnimationFrame(() => target.parentElement?.querySelector<HTMLElement>(":scope > ul [role='menuitem']")?.focus());
      }
    } else if (topLevel) {
      if (e.key === forward) { e.preventDefault(); move(target, 1); }
      else if (e.key === backward) { e.preventDefault(); move(target, -1); }
      else if (e.key === "ArrowDown" && hasChildren) {
        e.preventDefault();
        setOpenPath(path);
        requestAnimationFrame(() => target.parentElement?.querySelector<HTMLElement>(":scope > ul [role='menuitem']")?.focus());
      }
    } else if (e.key === "ArrowDown") { e.preventDefault(); move(target, 1); }
    else if (e.key === "ArrowUp") { e.preventDefault(); move(target, -1); }
    else if (e.key === forward && hasChildren) {
      e.preventDefault();
      setOpenPath(path);
      requestAnimationFrame(() => target.parentElement?.querySelector<HTMLElement>(":scope > ul [role='menuitem']")?.focus());
    } else if (e.key === backward && path.length > 1) {
      e.preventDefault();
      setOpenPath(path.slice(0, -1));
      (target.closest("ul")?.closest("li")?.querySelector(":scope > [role='menuitem']") as HTMLElement | null)?.focus();
    }
  };

  const listId = (path: string[]) => `${baseId}-${keyOf(path).replace(/[^A-Za-z0-9_-]/g, "_")}`;
  const renderList = (list: MenuItem[], parent: string[], topLevel: boolean) => (
    <ul id={topLevel ? undefined : listId(parent)} role={topLevel ? "menubar" : "menu"} aria-label={topLevel ? label : undefined} aria-orientation={topLevel && vertical ? "vertical" : undefined} className={topLevel ? "menu-bar" : "menu-list"} ref={topLevel ? root : undefined}>
      {list.map((item) => {
        const path = [...parent, item.id];
        const hasChildren = !!item.children?.length;
        const open = vertical ? hasChildren && expanded.has(keyOf(path)) : openPath.length >= path.length && path.every((p, i) => openPath[i] === p);
        return (
          <li
            key={item.id}
            role="none"
            className="menu-entry"
            onMouseEnter={() => hasChildren && !item.disabled && (!vertical || canHover()) && expandLater(path)}
            onMouseLeave={() => { clearTimer(); if (!vertical && open) expandLater(parent); }}
          >
            <button
              type="button"
              role="menuitem"
              className="menu-item"
              aria-haspopup={hasChildren ? "menu" : undefined}
              aria-expanded={hasChildren ? open : undefined}
              aria-controls={hasChildren && open ? listId(path) : undefined}
              aria-disabled={item.disabled || undefined}
              title={item.disabled ? item.badge : undefined}
              aria-current={currentId === item.id ? "page" : undefined}
              onClick={() => choose(item, path)}
              onKeyDown={(e) => onKeyDown(e, item, path, topLevel)}
            >
              {item.icon && <span className="menu-icon">{item.icon}</span>}
              <span className="menu-label">{item.label}</span>
              {/* The status stays in the accessible name and a hover tooltip, but is not drawn on every row (less clutter, no wrapping). */}
              {item.badge && <> <span className="menu-badge">{item.badge}</span></>}
              {hasChildren && <span aria-hidden="true" className="menu-caret">{topLevel && !vertical ? "▾" : <ChevronIcon />}</span>}
            </button>
            {hasChildren && open && renderList(item.children!, path, false)}
          </li>
        );
      })}
    </ul>
  );

  return <nav className={vertical ? "cascading-menu cascading-menu-vertical" : "cascading-menu"} onMouseEnter={() => clearGrace()} onMouseLeave={() => { clearTimer(); if (vertical) { clearGrace(); grace.current = setTimeout(() => closeHoverOpened(), GRACE_MS); } }}>{renderList(items, [], true)}</nav>;
}
