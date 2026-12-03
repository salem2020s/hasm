import { useEffect, useState } from "react";

/**
 * Calculator insertion contract (UI slice 5). ONE small shared rule for every screen:
 *  - a numeric field OPTS IN by spreading `calcInsertField` (or `calcInsertFieldSigned` where a negative value is valid) on its `<input>`; no other field is ever a target;
 *  - the calculator inserts ONLY through an explicit user action (button or Ctrl+Enter in the calculator), never automatically;
 *  - the value reaches the field through its NORMAL change path: the native value is set and a bubbling `input` event is dispatched, so the field's own `onChange`, validation,
 *    precision / minor-unit rules and dirty tracking run exactly as for a typed value. Nothing is rounded here: an over-precise value is shown to the field's own validation;
 *  - read-only, disabled, disconnected or not-opted-in fields are refused; a negative value is refused unless the field is `signed`.
 * The value is canonical text: Latin digits, "." as the decimal mark, no grouping (every amount field reads it independently of the locale).
 */
export const calcInsertField = { "data-calc-insert": "" } as const;
export const calcInsertFieldSigned = { "data-calc-insert": "signed" } as const;

export type InsertRefusal = "no_target" | "not_opted_in" | "read_only" | "negative" | "invalid_value";
export type InsertCheck = { ok: true; el: HTMLInputElement } | { ok: false; reason: InsertRefusal };

const ALLOWED_TYPES = new Set(["", "text", "number"]);
const isOptedIn = (el: Element | null): el is HTMLInputElement => el instanceof HTMLInputElement && el.hasAttribute("data-calc-insert");

/** Is `el` a field the calculator may insert `value` into right now? Re-checked at the moment of insertion (a field can become read-only after it was focused). */
export function checkInsert(el: Element | null, value: string | null): InsertCheck {
  if (!el || !el.isConnected) return { ok: false, reason: "no_target" };
  if (!isOptedIn(el) || !ALLOWED_TYPES.has(el.type)) return { ok: false, reason: "not_opted_in" };
  if (el.readOnly || el.disabled || el.getAttribute("aria-disabled") === "true" || el.getAttribute("aria-readonly") === "true" || el.closest("[inert], [hidden]")) return { ok: false, reason: "read_only" };
  if (value === null || !/^-?\d+(\.\d+)?$/.test(value)) return { ok: false, reason: "invalid_value" };
  if (value.startsWith("-") && el.getAttribute("data-calc-insert") !== "signed") return { ok: false, reason: "negative" };
  return { ok: true, el };
}

/** Inserts through the field's normal onChange (see the contract above). Returns the check result; nothing happens when it is a refusal. */
export function insertInto(el: Element | null, value: string | null): InsertCheck {
  const c = checkInsert(el, value);
  if (!c.ok || value === null) return c;
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")?.set;
  if (setter) setter.call(c.el, value); else c.el.value = value;
  c.el.dispatchEvent(new Event("input", { bubbles: true }));
  c.el.focus();
  return c;
}

/** The human label of a target field: `data-calc-label` (for example "Debit 2"), else its accessible label. */
export function targetLabel(el: HTMLInputElement): string {
  return el.getAttribute("data-calc-label") ?? el.getAttribute("aria-label") ?? el.labels?.[0]?.textContent?.trim() ?? "";
}

const isEditable = (el: Element): boolean => el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement || el instanceof HTMLSelectElement || (el as HTMLElement).isContentEditable;

/**
 * The opted-in field the user last focused. It stays the target while focus moves into the calculator (clicking a key must not lose it) and is dropped as soon as focus moves to any
 * other editable control, or the field leaves the page.
 */
export function useInsertTarget(): HTMLInputElement | null {
  const [el, setEl] = useState<HTMLInputElement | null>(null);
  useEffect(() => {
    const onFocusIn = (e: FocusEvent) => {
      const t = e.target;
      if (!(t instanceof Element) || t.closest("[data-calc-root]")) return;
      if (isOptedIn(t)) setEl(t);
      else if (isEditable(t)) setEl(null);
    };
    document.addEventListener("focusin", onFocusIn);
    return () => document.removeEventListener("focusin", onFocusIn);
  }, []);
  // A target that left the page (row removed, screen changed) is no target.
  useEffect(() => {
    if (!el) return;
    const mo = new MutationObserver(() => { if (!el.isConnected) setEl(null); });
    mo.observe(document.body, { childList: true, subtree: true });
    return () => mo.disconnect();
  }, [el]);
  return el;
}
