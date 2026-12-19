import { useCallback, useLayoutEffect, useMemo, useRef, useState, type FocusEvent, type KeyboardEvent } from "react";
import type { useRowSelection } from "./DataTable";

/**
 * Opt-in keyboard row navigation for `DataTable` (DS-16 section 6 / OQ-8). ARIA pattern: the ARIA grid pattern with row focus (roving tabindex on `<tr>`),
 * chosen over listbox because a data table keeps its cell semantics; `aria-selected` is set on rows only when a selection is supplied, `aria-multiselectable`
 * on the grid in multi mode. Keys (Left/Right are never used, so RTL equals LTR): ArrowDown/ArrowUp next/previous row, Home/End first/last row,
 * Space toggles the focused row in the supplied selection, Enter calls `onActivate` (no default action). Keys typed inside a control within a row
 * (checkbox, input, button) are left alone; give such controls `tabIndex={-1}` to keep ONE tab stop per table.
 * Focus is preserved across data refresh while the active key exists; if it disappears, the nearest remaining row becomes active and receives focus when focus was in the table.
 * Usage: `const nav = useRowFocus({ keys, selection, label })`; `<DataTable rowNavigation={nav.table}>` and `<tr key={k} {...nav.rowProps(k)}>`.
 */
export interface RowNavigation {
  role: "grid";
  "aria-multiselectable"?: boolean;
  ref: (el: HTMLTableElement | null) => void;
  onKeyDown: (e: KeyboardEvent<HTMLTableElement>) => void;
  onFocus: (e: FocusEvent<HTMLTableElement>) => void;
  onBlur: (e: FocusEvent<HTMLTableElement>) => void;
}
export interface RowFocusProps { "data-row-key": string; tabIndex: 0 | -1; "aria-selected"?: boolean }
export interface UseRowFocusOptions {
  /** The current row keys in display order (the screen's stable ids). */
  keys: readonly string[];
  /** Optional selection model (`useRowSelection`, single or multi); without it rows are focusable only. */
  selection?: ReturnType<typeof useRowSelection>;
  /** Enter on the focused row (not called when omitted; Enter then does nothing). */
  onActivate?: (key: string) => void;
}

const ROW = "tr[data-row-key]";
export function useRowFocus({ keys, selection, onActivate }: UseRowFocusOptions) {
  const [active, setActive] = useState<string | null>(null);
  const tableRef = useRef<HTMLTableElement | null>(null);
  const focusWithin = useRef(false);
  const lastIndex = useRef(0);
  // The active row: the remembered key while it exists, else the row now at the same position (nearest), else the first.
  const index = active !== null ? keys.indexOf(active) : -1;
  const effective = keys.length === 0 ? null : index >= 0 ? keys[index]! : keys[Math.min(lastIndex.current, keys.length - 1)]!;
  if (effective !== null) lastIndex.current = keys.indexOf(effective);

  const rowEl = useCallback((key: string) => {
    const rows = tableRef.current?.querySelectorAll<HTMLElement>(ROW);
    if (!rows) return null;
    for (const r of rows) if (r.dataset.rowKey === key) return r;
    return null;
  }, []);
  const focusKey = useCallback((key: string) => { setActive(key); rowEl(key)?.focus(); }, [rowEl]);

  // Active row vanished while focus was inside the table: put focus on the replacement instead of losing it to <body>.
  useLayoutEffect(() => {
    if (effective !== null && focusWithin.current && (document.activeElement === document.body || document.activeElement === null)) rowEl(effective)?.focus();
  }, [effective, keys, rowEl]);

  const onKeyDown = useCallback((e: KeyboardEvent<HTMLTableElement>) => {
    const row = (e.target as HTMLElement).closest?.(ROW) as HTMLElement | null;
    if (!row || e.target !== row || e.altKey || e.ctrlKey || e.metaKey) return;
    const key = row.dataset.rowKey!;
    const i = keys.indexOf(key);
    let to = -1;
    if (e.key === "ArrowDown") to = Math.min(i + 1, keys.length - 1);
    else if (e.key === "ArrowUp") to = Math.max(i - 1, 0);
    else if (e.key === "Home") to = 0;
    else if (e.key === "End") to = keys.length - 1;
    else if (e.key === " " || e.key === "Spacebar") { e.preventDefault(); selection?.toggle(key); return; }
    else if (e.key === "Enter") { if (onActivate) { e.preventDefault(); onActivate(key); } return; }
    else return;
    e.preventDefault();
    if (to >= 0 && keys[to] !== undefined) focusKey(keys[to]!);
  }, [keys, selection, onActivate, focusKey]);
  const onFocus = useCallback((e: FocusEvent<HTMLTableElement>) => {
    focusWithin.current = true;
    const row = (e.target as HTMLElement).closest?.(ROW) as HTMLElement | null;
    if (row?.dataset.rowKey) setActive(row.dataset.rowKey);
  }, []);
  const onBlur = useCallback((e: FocusEvent<HTMLTableElement>) => {
    // A blur caused by the focused row being removed from the DOM is not the user leaving the table.
    if ((e.target as Node).isConnected) focusWithin.current = false;
  }, []);
  const ref = useCallback((el: HTMLTableElement | null) => { tableRef.current = el; }, []);

  const multi = selection?.mode !== "single";
  const table = useMemo<RowNavigation>(() => ({ role: "grid", ...(selection && multi ? { "aria-multiselectable": true as const } : {}), ref, onKeyDown, onFocus, onBlur }), [selection, multi, ref, onKeyDown, onFocus, onBlur]);
  const rowProps = (key: string): RowFocusProps => ({ "data-row-key": key, tabIndex: key === effective ? 0 : -1, ...(selection ? { "aria-selected": selection.isSelected(key) } : {}) });
  return { table, rowProps, activeKey: effective, focusKey };
}
