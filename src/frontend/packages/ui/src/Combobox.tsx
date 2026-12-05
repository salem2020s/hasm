import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { useI18n } from "./i18n";
import { fieldSizeAttrs, type FieldSize } from "./fieldSizing";
import { normalizeSearch } from "./searchNormalize";

/**
 * Shared searchable selection field (QA-08): type letters or a code to find an option, pick with the keyboard, mouse or touch.
 * One implementation for Web and Tauri. It NEVER commits free text: `onChange` is only called with the `value` of a listed
 * option (or "" through the clear button), and leaving the field restores the text of the current selection.
 *
 * Search: every whitespace-separated token of the typed text must occur in the normalised label, Arabic label, English label, code
 * or `searchText` of the option (see normalizeSearch: case, diacritics, alef/hamza forms, Arabic-Indic digits). Results are ranked:
 * code prefix, then label prefix, then the rest, each in the caller's order (stable).
 *
 * Keyboard (focus stays in the input, ARIA 1.2 combobox with aria-activedescendant): typing and click open the list (Tab focus alone does not); ArrowDown/ArrowUp
 * open and move (disabled options are skipped); Home/End/PageUp/PageDown move while the list is open; Enter picks the active option
 * (and never submits the form while the list is open); Escape closes and restores the text (it stops there, so an enclosing dialog
 * stays open); Tab closes and restores the text WITHOUT choosing and moves on. IME composition is respected.
 *
 * Large lists: the list is windowed above WINDOW_THRESHOLD rows (only the visible rows are in the DOM, with aria-setsize/posinset),
 * and above DEBOUNCE_THRESHOLD options the filter runs after a short pause. Row height is 44px on touch-primary devices, 36px elsewhere.
 *
 * Messages (optional; English defaults apply when a catalog lacks them): combobox.clear, combobox.empty, combobox.count ({n}),
 * combobox.unknown, combobox.toggle. The consumer formats `label` for the current locale; `labelAr`/`labelEn` only widen the search.
 */
export interface ComboboxOption {
  value: string;
  /** Display text in the current locale. */
  label: string;
  /** Short identifier (account code, ISO code); shown as "code — label" and searched first. */
  code?: string;
  labelAr?: string | null;
  labelEn?: string | null;
  /** Extra searchable text that is not displayed. */
  searchText?: string | string[];
  disabled?: boolean;
}

export interface ComboboxProps {
  /** Id of the input, so a visible <label htmlFor> names it. */
  id?: string;
  /** Accessible name when no visible label is linked. */
  label?: string;
  options: readonly ComboboxOption[];
  /** Selected option value, or "" for none. */
  value: string;
  onChange: (value: string, option: ComboboxOption | null) => void;
  /** Show a clear button that selects "" (use for optional fields). */
  clearable?: boolean;
  disabled?: boolean;
  required?: boolean;
  invalid?: boolean;
  describedBy?: string;
  placeholder?: string;
  /** Text of the "no matches" row (default: catalog combobox.empty). */
  emptyText?: string;
  /** Display text of a value that is not among the options (e.g. an inactive record). Never the raw value. */
  selectedLabel?: string;
  testId?: string;
  /** Optional width role when the picker is used on its own (a picker inside a sized Field fills that Field instead). */
  size?: FieldSize;
}

export const WINDOW_THRESHOLD = 100;
export const DEBOUNCE_THRESHOLD = 1500;
const DEBOUNCE_MS = 80;
const VIEWPORT_PX = 280;
const OVERSCAN = 4;

interface Indexed { o: ComboboxOption; i: number; hay: string; code: string }

const displayOf = (o: ComboboxOption) => (o.code ? `${o.code} — ${o.label}` : o.label);

function rank(entry: Indexed, query: string, tokens: string[]): number | null {
  for (const t of tokens) if (!entry.hay.includes(t)) return null;
  if (entry.code !== "" && entry.code === query) return 0;                       // exact code first ("1" before "11")
  if (entry.code !== "" && entry.code.startsWith(query)) return 1;
  if (normalizeSearch(entry.o.label).startsWith(query)) return 2;
  return 3;
}

function filterIndexed(indexed: Indexed[], text: string | null): Indexed[] {
  const q = normalizeSearch(text ?? "");
  if (q === "") return indexed;
  const tokens = q.split(" ");
  const scored: { e: Indexed; r: number; k: number }[] = [];
  for (const e of indexed) { const r = rank(e, q, tokens); if (r !== null) scored.push({ e, r, k: scored.length }); }
  return scored.sort((a, b) => a.r - b.r || a.k - b.k).map((s) => s.e);
}

function coarseNow(): boolean {
  try { return typeof matchMedia === "function" && matchMedia("(pointer: coarse)").matches; } catch { return false; }
}

export function Combobox({ id, label, options, value, onChange, clearable, disabled, required, invalid, describedBy, placeholder, emptyText, selectedLabel, testId, size }: ComboboxProps) {
  const { t } = useI18n();
  const tr = (key: string, fallback: string, params?: Record<string, string | number>) => {
    const v = t(key, params);
    return v === key ? fallback.replace(/\{(\w+)\}/g, (_, k) => String(params?.[k] ?? "")) : v;
  };
  const generated = useId();
  const base = id ?? generated;
  const listId = `${base}-listbox`;
  const inputId = id ?? `${base}-input`;
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState<string | null>(null);     // null: not editing, the input shows the selection
  const [applied, setApplied] = useState<string | null>(null);  // the (possibly debounced) query the list is filtered with
  const [active, setActive] = useState(-1);                     // index into `results`
  const [scrollTop, setScrollTop] = useState(0);
  const composing = useRef(false);
  const rowH = coarseNow() ? 44 : 36;

  const indexed = useMemo<Indexed[]>(() => options.map((o, i) => {
    const code = normalizeSearch(o.code ?? "");
    const extra = Array.isArray(o.searchText) ? o.searchText : o.searchText ? [o.searchText] : [];
    return { o, i, code, hay: [code, o.label, o.labelAr ?? "", o.labelEn ?? "", ...extra].map(normalizeSearch).join(" ") };
  }), [options]);

  const debounced = options.length > DEBOUNCE_THRESHOLD;
  useEffect(() => {
    if (!debounced) return;
    const h = setTimeout(() => setApplied(query), DEBOUNCE_MS);
    return () => clearTimeout(h);
  }, [query, debounced]);
  const effective = debounced ? applied : query;

  const results = useMemo<Indexed[]>(() => filterIndexed(indexed, effective), [indexed, effective]);
  const stale = debounced && applied !== query;                  // typed text the shown list does not reflect yet

  const selected = value === "" ? undefined : options.find((o) => o.value === value);
  const selectedText = value === "" ? "" : selected ? displayOf(selected) : selectedLabel ?? tr("combobox.unknown", "(selected record not shown)");
  const inputValue = query ?? selectedText;
  const windowed = results.length > WINDOW_THRESHOLD;

  const firstEnabled = (from: number, step: 1 | -1): number => {
    for (let k = from; k >= 0 && k < results.length; k += step) if (!results[k].o.disabled) return k;
    return -1;
  };
  const reset = () => { setQuery(null); setApplied(null); setOpen(false); setActive(-1); };
  const openList = () => {
    setOpen(true);
    if (value !== "") { const k = results.findIndex((r) => r.o.value === value); if (k >= 0) { setActive(k); return; } }
    setActive(firstEnabled(0, 1));
  };
  const pick = (entry: Indexed) => { if (entry.o.disabled) return; reset(); onChange(entry.o.value, entry.o); };
  const clear = () => { reset(); onChange("", null); inputRef.current?.focus(); };

  // a new filter result restarts at its first enabled option, at the top of the list
  useEffect(() => {
    if (query !== null) setActive(firstEnabled(0, 1));
    setScrollTop(0);
    if (listRef.current) listRef.current.scrollTop = 0;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [results]);

  // keep the active row in view
  useLayoutEffect(() => {
    const el = listRef.current;
    if (!open || !el || active < 0) return;
    if (windowed) {
      const top = active * rowH, bottom = top + rowH;
      if (top < el.scrollTop) { el.scrollTop = top; setScrollTop(top); }
      else { const shown = el.clientHeight || VIEWPORT_PX; if (bottom > el.scrollTop + shown) { el.scrollTop = bottom - shown; setScrollTop(bottom - shown); } }
    } else (document.getElementById(`${base}-opt-${results[active]?.i}`) as HTMLElement | null)?.scrollIntoView?.({ block: "nearest" });
  }, [active, open, windowed, rowH, results, base]);

  // The open list is positioned in the VIEWPORT (position: fixed from the field's rectangle), so no scrolling or clipping ancestor (a table's .table-wrap, a dialog body) can cut it: PR 498 review H1 (a line picker inside the voucher lines table showed one row).
  // It opens below the field, or above when there is clearly more room above, and never exceeds the room it has. Re-placed on scroll (any ancestor) and resize while open.
  const controlRef = useRef<HTMLDivElement>(null);
  const [pop, setPop] = useState<{ left: number; width: number; top?: number; bottom?: number; maxH: number } | null>(null);
  useLayoutEffect(() => {
    if (!open) { setPop(null); return; }
    const place = () => {
      const c = controlRef.current;
      if (!c) return;
      const r = c.getBoundingClientRect(), vh = window.innerHeight, gap = 4, margin = 8;
      const below = vh - r.bottom - gap - margin, above = r.top - gap - margin, want = VIEWPORT_PX;
      const up = below < Math.min(want, 160) && above > below;
      const room = up ? above : below;
      // at least as wide as the field, and wide enough to read an option when the field is narrow (a line picker inside a table); aligned to the field's start edge and kept inside the window
      const vw = window.innerWidth, width = Math.max(r.width, Math.min(288, vw - 2 * margin));
      const rtl = getComputedStyle(c).direction === "rtl";
      const left = Math.min(Math.max(margin, rtl ? r.right - width : r.left), vw - margin - width);
      setPop({ left, width, ...(up ? { bottom: vh - r.top + gap } : { top: r.bottom + gap }), maxH: Math.max(96, Math.min(want, room)) });
    };
    place();
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => { window.removeEventListener("resize", place); window.removeEventListener("scroll", place, true); };
  }, [open, results.length]);
  const popStyle = pop ? { position: "fixed" as const, insetInline: "auto", left: pop.left, width: pop.width, top: pop.top, bottom: pop.bottom, marginBlockStart: 0, maxHeight: pop.maxH } : undefined;

  const move = (to: number, step: 1 | -1) => {
    const k = firstEnabled(Math.max(0, Math.min(results.length - 1, to)), step);
    if (k >= 0) setActive(k);
  };

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (composing.current || e.nativeEvent.isComposing) return;
    // A debounced filter may not have caught up with the typed text: never act on the stale list. Enter picks from the fresh
    // result; navigation keys flush it (the active row restarts at the first match) and wait for the next key.
    if (stale && ["ArrowDown", "ArrowUp", "Home", "End", "PageDown", "PageUp", "Enter"].includes(e.key)) {
      e.preventDefault();
      if (e.key === "Enter") {
        const fresh = filterIndexed(indexed, query);
        const k = fresh.findIndex((r) => !r.o.disabled);
        if (k >= 0) pick(fresh[k]);
      } else { setApplied(query); setOpen(true); }
      return;
    }
    switch (e.key) {
      case "ArrowDown": e.preventDefault(); if (!open) openList(); else move(active < 0 ? 0 : active + 1, 1); break;
      case "ArrowUp": e.preventDefault(); if (!open) openList(); else move(active < 0 ? results.length - 1 : active - 1, -1); break;
      case "Home": if (open) { e.preventDefault(); move(0, 1); } break;
      case "End": if (open) { e.preventDefault(); move(results.length - 1, -1); } break;
      case "PageDown": if (open) { e.preventDefault(); move(active + 10, -1); } break;
      case "PageUp": if (open) { e.preventDefault(); move(active - 10, 1); } break;
      case "Enter": if (open) { e.preventDefault(); if (active >= 0 && results[active]) pick(results[active]); } break;
      case "Escape": if (open || query !== null) { e.preventDefault(); e.stopPropagation(); reset(); } break;
      case "Tab": reset(); break;                                  // never commits what was typed
      default: break;
    }
  };

  const optionId = (e: Indexed) => `${base}-opt-${e.i}`;
  const activeEntry = open && active >= 0 ? results[active] : undefined;
  const first = windowed ? Math.max(0, Math.floor(scrollTop / rowH) - OVERSCAN) : 0;
  const last = windowed ? Math.min(results.length, Math.ceil((scrollTop + VIEWPORT_PX) / rowH) + OVERSCAN) : results.length;
  const rows = results.slice(first, last);
  const empty = results.length === 0;
  const emptyMessage = emptyText ?? tr("combobox.empty", "No matches.");

  return (
    <div className="combobox" data-testid={testId} data-open={open || undefined} {...fieldSizeAttrs(size)}
      onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) reset(); }}>
      <div className="combobox-control" ref={controlRef}>
        <input ref={inputRef} id={inputId} type="text" role="combobox" autoComplete="off" spellCheck={false}
          aria-label={label} aria-autocomplete="list" aria-haspopup="listbox" aria-expanded={open} aria-controls={listId}
          aria-activedescendant={activeEntry ? optionId(activeEntry) : undefined} aria-invalid={invalid || undefined}
          aria-describedby={describedBy} aria-required={required || undefined}
          value={inputValue} placeholder={placeholder} disabled={disabled}
          onFocus={(e) => { if (!disabled) e.currentTarget.select(); }}
          onClick={() => { if (!disabled && !open) openList(); }}
          onChange={(e) => { setQuery(e.target.value); if (!open) setOpen(true); }}
          onCompositionStart={() => { composing.current = true; }}
          onCompositionEnd={() => { composing.current = false; }}
          onKeyDown={onKeyDown} />
        {clearable && value !== "" && !disabled && (
          <button type="button" className="combobox-clear" tabIndex={-1} aria-label={tr("combobox.clear", "Clear selection")}
            onMouseDown={(e) => e.preventDefault()} onClick={clear}>×</button>
        )}
        <button type="button" className="combobox-toggle" tabIndex={-1} disabled={disabled} aria-label={tr("combobox.toggle", "Show options")}
          onMouseDown={(e) => e.preventDefault()} onClick={() => { if (open) reset(); else { inputRef.current?.focus(); openList(); } }}>▾</button>
      </div>
      <div id={listId} ref={listRef} role="listbox" aria-label={label} aria-labelledby={label ? undefined : inputId} className={`combobox-list${windowed ? " is-windowed" : ""}`} hidden={!open || empty}
        style={popStyle ?? (windowed ? { maxHeight: VIEWPORT_PX } : undefined)} onMouseDown={(e) => e.preventDefault()}
        onScroll={windowed ? (e) => setScrollTop(e.currentTarget.scrollTop) : undefined}>
        {open && !empty && (
          <div style={windowed ? { height: results.length * rowH, position: "relative" } : undefined}>
            {rows.map((e, k) => {
              const index = first + k;
              return (
                <div key={e.i} id={optionId(e)} role="option" aria-selected={e.o.value === value} aria-disabled={e.o.disabled || undefined}
                  aria-setsize={results.length} aria-posinset={index + 1}
                  className={`combobox-option${index === active ? " is-active" : ""}${e.o.value === value ? " is-selected" : ""}`}
                  style={windowed ? { position: "absolute", insetInline: 0, top: index * rowH, height: rowH } : { minHeight: rowH }}
                  onMouseMove={() => { if (index !== active && !e.o.disabled) setActive(index); }}
                  onClick={() => pick(e)}>
                  {e.o.code && <bdi dir="ltr" className="combobox-code">{e.o.code}</bdi>}
                  <span className="combobox-label">{e.o.label}</span>
                </div>
              );
            })}
          </div>
        )}
      </div>
      {open && empty && <div className="combobox-empty" style={popStyle ? { ...popStyle, maxHeight: undefined } : undefined}>{emptyMessage}</div>}
      <p className="visually-hidden" role="status" aria-live="polite">{open ? (empty ? emptyMessage : tr("combobox.count", "{n} results", { n: results.length })) : ""}</p>
    </div>
  );
}
