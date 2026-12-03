/**
 * The DOM side of the adapter (UI slice 7a-1): marks the current guidance target with `data-assist-target` and nothing else. It never clicks, types, dispatches an event, changes a value, moves
 * focus or scrolls; presentation (an outline) and any overlay belong to slice 7a-2 and must be `pointer-events: none` and never forward events. Targets are the registered `data-tour` ids.
 */
import type { LocateSupport } from "./events";
export const ASSIST_TARGET_ATTRIBUTE = "data-assist-target";
const SAFE_ID = /^[a-z0-9][a-z0-9.-]{0,63}$/;

function find(root: ParentNode, id: string): Element | null {
  return SAFE_ID.test(id) ? root.querySelector(`[data-tour="${id}"]`) : null;
}

/** True when the registered target is currently on the screen. */
export const targetPresent = (id: string, root: ParentNode = document): boolean => find(root, id) !== null;

/** Returns a `highlight(id | null)` function: marks the target, clears the previous mark; `null` clears. Idempotent. */
export function createDomHighlighter(root: ParentNode = document): (id: string | null) => void {
  let current: Element | null = null;
  return (id) => {
    if (current) { current.removeAttribute(ASSIST_TARGET_ATTRIBUTE); current = null; }
    const el = id === null ? null : find(root, id);
    if (el) { el.setAttribute(ASSIST_TARGET_ATTRIBUTE, ""); current = el; }
  };
}

/**
 * "Locate" (explicit user action only): moves keyboard focus to the first focusable control inside the registered target and scrolls it into view. It reads nothing, types nothing and never activates the
 * control; focus is the only thing that changes, and only when the user pressed Locate. Returns false when the target is absent.
 */
export function focusTarget(id: string, root: ParentNode = document): boolean {
  const el = find(root, id);
  if (!el) return false;
  // Modal ownership (contract item 5): while a modal dialog is open, Locate never moves focus out of it.
  const modal = document.querySelector('[aria-modal="true"]');
  if (modal && !modal.contains(el)) return true;
  const control = el.matches("input, select, textarea, button") ? el : el.querySelector("input, select, textarea, button");
  const to = (control ?? el) as HTMLElement;
  try { to.focus({ preventScroll: false }); to.scrollIntoView?.({ block: "nearest" }); } catch { /* visual aid only */ }
  return true;
}

/** Result of an explicit Locate: focus moved (or a modal owns focus), or a reason for the localized explanation. */
export type LocateOutcome = "located" | "unauthorized" | "unavailable";

/**
 * Explicit Locate across tabs (Revision 4, R4-4). When the open editor declares a route for the target, the order is: permission predicate, availability predicate, modal ownership, the editor's
 * synchronous reveal of the owning tab (and disclosure path), then `focusTarget`. A target that is still hidden or inert afterwards, or absent, is "unavailable": nothing is focused, set or clicked.
 */
export function locateTarget(id: string, doc: { locate?: LocateSupport } | undefined, root: ParentNode = document): LocateOutcome {
  const route = doc?.locate?.routes[id];
  if (route) {
    if (route.permitted && !route.permitted()) return "unauthorized";
    if (route.available && !route.available()) return "unavailable";
  }
  const el = find(root, id);
  if (!el) return "unavailable";
  const modal = document.querySelector('[aria-modal="true"]');
  if (modal && !modal.contains(el)) return "located";   // modal ownership: no tab is switched behind an open dialog
  if (route && doc?.locate) { try { doc.locate.reveal(route.tab, route.disclosure ?? []); } catch { /* visual aid only */ } }
  if (find(root, id)?.closest("[hidden], [inert]")) return "unavailable";
  return focusTarget(id, root) ? "located" : "unavailable";
}
