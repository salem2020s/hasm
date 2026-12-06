/**
 * Tabbable controls inside `root` for a modal focus trap, in DOM order. A control that is not RENDERED must not count as the first/last stop,
 * otherwise the trap's "last element" test never matches and Tab leaves the dialog (PR 546 review N1): controls inside a closed <details>
 * (other than its own <summary>), inert/hidden subtrees, disabled controls (aria-disabled ones stay: they are focusable) and, where the engine can tell (`checkVisibility`), anything not rendered.
 * Shared by the region drawers (WorkspaceFrame) and the navigation drawer (AppShell), Web and Tauri alike.
 */
export const FOCUSABLE_SELECTOR = "button, a[href], input:not([type='hidden']), select, textarea, summary, details > summary, [tabindex]:not([tabindex='-1']), [contenteditable='true']";

const inClosedDetails = (el: HTMLElement): boolean => {
  for (let d = el.parentElement?.closest("details"); d; d = d.parentElement?.closest("details")) {
    if (d.open) continue;
    const summary = Array.from(d.children).find((c) => c.tagName === "SUMMARY");
    if (!(summary && (summary === el || summary.contains(el)))) return true;   // only the summary of a closed <details> is rendered
  }
  return false;
};

export function tabbables(root: HTMLElement | null): HTMLElement[] {
  return Array.from(root?.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR) ?? []).filter((el) =>
    !el.closest("[inert], [hidden]") && !(el as HTMLButtonElement).disabled && el.getAttribute("aria-hidden") !== "true" && el.getAttribute("tabindex") !== "-1"
    && !inClosedDetails(el) && (typeof el.checkVisibility !== "function" || el.checkVisibility({ visibilityProperty: true })));
}
