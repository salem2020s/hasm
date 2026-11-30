import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { useI18n } from "./i18n";
import { useWorkspaceInternal } from "./WorkspaceLayout";

/** An extra View menu entry contributed by a feature that exists today (for example Learning Mode). Checkable entries expose `checked`. */
export interface ViewMenuItem {
  id: string;
  label: string;
  /** Present for on/off entries (menuitemcheckbox). */
  checked?: boolean;
  onSelect: () => void;
}

/**
 * View menu (W1-S2): a click/keyboard menu button (not a hover menu; the navigation hover menus of D-027 are unchanged) holding ONLY controls for
 * features that exist: the entries supplied by features (`items`), Focus Mode and Reset Workspace Layout. Renders nothing without a workspace
 * provider. Opening, choosing or closing the menu never changes page content or typed input; choosing an entry returns focus to the button.
 */
export function ViewMenu({ items = [] }: { items?: ViewMenuItem[] }) {
  const { t } = useI18n();
  const ws = useWorkspaceInternal();
  const [open, setOpen] = useState(false);
  const btn = useRef<HTMLButtonElement>(null);
  const root = useRef<HTMLSpanElement>(null);
  const menuId = useId();

  useEffect(() => {
    if (!open) return;
    const down = (e: MouseEvent) => { if (!root.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", down);
    return () => document.removeEventListener("mousedown", down);
  }, [open]);

  if (!ws) return null;
  const { actions, focusMode } = ws;

  const entries = (): HTMLElement[] => Array.from(root.current?.querySelectorAll<HTMLElement>("[role^='menuitem']") ?? []);
  const openMenu = (focus: "first" | "last") => {
    setOpen(true);
    requestAnimationFrame(() => { const e = entries(); (focus === "first" ? e[0] : e[e.length - 1])?.focus(); });
  };
  const close = (returnFocus: boolean) => { setOpen(false); if (returnFocus) btn.current?.focus(); };
  const choose = (fn: () => void) => { close(true); fn(); };

  const onButtonKey = (e: KeyboardEvent<HTMLButtonElement>) => {
    if (e.key === "Escape" && open) { e.preventDefault(); e.stopPropagation(); close(true); return; }
    if (e.key === "ArrowDown") { e.preventDefault(); openMenu("first"); }
    else if (e.key === "ArrowUp") { e.preventDefault(); openMenu("last"); }
  };
  const onMenuKey = (e: KeyboardEvent<HTMLDivElement>) => {
    const list = entries();
    const i = list.indexOf(document.activeElement as HTMLElement);
    const go = (n: number) => { e.preventDefault(); list[(n + list.length) % list.length]?.focus(); };
    if (e.key === "ArrowDown") go(i + 1);
    else if (e.key === "ArrowUp") go(i - 1);
    else if (e.key === "Home") go(0);
    else if (e.key === "End") go(list.length - 1);
    else if (e.key === "Tab") close(false);
  };

  return (
    <span className="view-menu" ref={root}>
      <button ref={btn} type="button" className="ghost view-menu-button" data-testid="view-menu-button" aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menuId : undefined}
        onClick={() => (open ? close(false) : openMenu("first"))} onKeyDown={onButtonKey}>
        {t("view.menu")}<span aria-hidden="true"> ▾</span>
      </button>
      {open && (
        <div id={menuId} role="menu" className="view-menu-list" data-testid="view-menu" aria-label={t("view.menu")} onKeyDown={(e) => { if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); close(true); } else onMenuKey(e); }}>
          {items.map((it) => (
            <button key={it.id} type="button" role="menuitemcheckbox" aria-checked={it.checked === true} className="view-menu-item" data-testid={`view-menu-${it.id}`} tabIndex={-1} onClick={() => choose(it.onSelect)}>
              <span className="view-menu-check" aria-hidden="true">{it.checked ? "✓" : ""}</span>{it.label}
            </button>
          ))}
          <button type="button" role="menuitemcheckbox" aria-checked={focusMode} className="view-menu-item" data-testid="view-menu-focus" tabIndex={-1} onClick={() => choose(actions.toggleFocusMode)}>
            <span className="view-menu-check" aria-hidden="true">{focusMode ? "✓" : ""}</span>{t("view.focus")}
          </button>
          <hr className="view-menu-sep" role="separator" />
          <button type="button" role="menuitem" className="view-menu-item" data-testid="view-menu-reset" tabIndex={-1} onClick={() => choose(() => actions.reset())}>
            <span className="view-menu-check" aria-hidden="true" />{t("view.reset")}
          </button>
        </div>
      )}
    </span>
  );
}
