import type { ReactNode } from "react";
import { useMenuPopup } from "./useMenuPopup";

/** One entry of an ActionMenu. `current` marks the page the entry opens (aria-current), it is not a checked state. */
export interface ActionMenuItem {
  id: string;
  label: string;
  onSelect: () => void;
  current?: boolean;
  checked?: boolean;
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
  const { open, menuId, btn, root, list, openMenu, close, onButtonKey, onMenuKey } = useMenuPopup("[role=menuitem], [role=menuitemcheckbox]");

  return (
    <span className="view-menu action-menu" ref={root}>
      <button ref={btn} type="button" className="ghost view-menu-button action-menu-button" data-testid={`${testId}-button`} aria-label={ariaLabel} aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menuId : undefined}
        onClick={() => (open ? close(false) : openMenu("first"))} onKeyDown={onButtonKey}>
        <span className="action-menu-label">{label}</span><span aria-hidden="true"> ▾</span>
      </button>
      {open && (
        <div ref={list} id={menuId} role="menu" className="view-menu-list" data-testid={testId} aria-label={ariaLabel} onKeyDown={onMenuKey}>
          {items.map((it) => (
            <button key={it.id} type="button" role={it.checked === undefined ? "menuitem" : "menuitemcheckbox"} className="view-menu-item" data-testid={it.testId} aria-checked={it.checked} aria-current={it.current ? "page" : undefined} tabIndex={-1}
              onClick={() => { close(true); it.onSelect(); }}>{it.checked !== undefined && <span className="view-menu-check" aria-hidden="true">{it.checked ? "✓" : ""}</span>}{it.label}</button>
          ))}
        </div>
      )}
    </span>
  );
}
