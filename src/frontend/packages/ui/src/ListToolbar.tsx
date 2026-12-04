import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { useI18n } from "./i18n";
import { CollapsibleFilters, type ViewFilterId } from "./ViewPreferences";
import type { Pager } from "./Pagination";

/** Longest literal search text a list accepts from the keyboard (bounded input: the server never receives an unbounded query). */
export const LIST_SEARCH_MAX_LENGTH = 100;
/** Quiet time after the last keystroke before the search is applied (one request per pause, not one per key). */
export const LIST_SEARCH_DEBOUNCE_MS = 250;

export interface ListToolbarSearch {
  /** Used as the input's `data-testid` (the DOM id is generated). */
  testId?: string;
  label: string;
  hint?: string;
  /** The APPLIED search text (the screen's query state). The toolbar keeps the typed draft and commits it through `onChange` after the debounce. */
  value: string;
  onChange: (value: string) => void;
  maxLength?: number;
  debounceMs?: number;
}

export interface ListToolbarFilters {
  /** Remembered collapsed flag (a view preference); omit for none. */
  persistId?: ViewFilterId;
  /** Applied-filter summary, shown while the filters are folded. */
  summary?: ReactNode;
  /** Extra always-visible action, for example an Apply submit button. */
  actions?: ReactNode;
  children: ReactNode;
}

export interface ListToolbarProps {
  /** The list's page state: Clear returns it to the first page. Paging, column choice and every other workspace state are otherwise untouched. */
  pager: Pager;
  search?: ListToolbarSearch;
  /** Secondary filters behind the shared `CollapsibleFilters`. */
  filters?: ListToolbarFilters;
  /** Resets THIS list's own search and filter state (the screen owns it). */
  onClear?: () => void;
  /** True when a search or a filter is applied; Clear is rendered (and enabled) only then. */
  dirty?: boolean;
  /** Secondary tools of the list, such as the `ColumnChooser`. Only tools the endpoint supports are passed: the toolbar offers no sort, count or export of its own. */
  tools?: ReactNode;
  /** The single Create control, when the list owns it instead of the page heading. */
  create?: ReactNode;
  testId?: string;
}

/**
 * Shared list toolbar (R4-5, D-389): ONE composition of the search, the folded filters, Clear, the column tools and the optional Create control for every paged list, on top of the
 * existing `CollapsibleFilters`, `ColumnChooser` and `Pagination`. It owns no query, total or range: the range and the loading state are announced once, by `Pagination`'s status region,
 * and the screen keeps its `useLatestRequest` guard and `requireTotal`. Clear (`onClear`) resets only the list's own search and filters and returns to page 1; it never touches the column
 * choice or other workspace state. Written once for the Web and the Windows client; logical CSS properties only, so Arabic RTL mirrors without overrides.
 */
export function ListToolbar({ pager, search, filters, onClear, dirty = false, tools, create, testId = "list-toolbar" }: ListToolbarProps) {
  const { t } = useI18n();
  const root = useRef<HTMLDivElement>(null);
  const searchId = useId();
  const [draft, setDraft] = useState(search?.value ?? "");
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const applied = useRef(search?.value ?? "");
  const onChangeRef = useRef(search?.onChange);
  onChangeRef.current = search?.onChange;
  const max = search?.maxLength ?? LIST_SEARCH_MAX_LENGTH;
  const wait = search?.debounceMs ?? LIST_SEARCH_DEBOUNCE_MS;

  const cancel = () => { if (timer.current) { clearTimeout(timer.current); timer.current = null; } };
  const commit = (v: string) => { cancel(); const next = v.slice(0, max); if (next !== applied.current) { applied.current = next; onChangeRef.current?.(next); } };
  // the applied value changed from outside (Clear, a restored query): the draft follows it
  const externalValue = search?.value;
  useEffect(() => {
    if (externalValue === undefined || externalValue === applied.current) return;
    cancel(); applied.current = externalValue; setDraft(externalValue);
  }, [externalValue]);
  useEffect(() => cancel, []);

  const clear = () => {
    cancel();
    setDraft(""); applied.current = "";
    onClear?.();
    pager.reset();
    // Clear disappears once nothing is applied: focus goes to the first control of the list instead of the document
    requestAnimationFrame(() => root.current?.querySelector<HTMLElement>("[data-lt-focus], .report-filters-toggle")?.focus());
  };
  const clearKey = search && filters ? "lt.clear" : search ? "lt.clear_search" : "lt.clear_filters";
  const clearButton = onClear && dirty ? (
    <button type="button" className="lt-clear" data-testid={`${testId}-clear`} onClick={clear}>{t(clearKey)}</button>
  ) : null;
  // Where Clear sits without ever adding a row: beside the search input (same line as the input), else in the always-present tools row, else in the filters' own title bar.
  const clearInSearch = !!search;
  const clearInBar = !search && !!filters && !(create || tools);
  const clearInRow = !search && !clearInBar;

  const hasRow = !!(search || create || tools || (clearButton && !clearInBar));
  return (
    <div ref={root} className="list-toolbar" data-testid={testId}>
      {hasRow && (
        <div className="lt-row">
          {search && (
            <div className="field lt-search">
              <label htmlFor={`${searchId}-s`}>{search.label}</label>
              <div className="lt-input-line">
              <input id={`${searchId}-s`} data-lt-focus="" data-testid={search.testId} type="search" value={draft} maxLength={max} autoComplete="off" aria-describedby={search.hint ? `${searchId}-hint` : undefined}
                onChange={(e) => { const v = e.target.value; setDraft(v); cancel(); timer.current = setTimeout(() => commit(v), wait); }}
                onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); commit(draft); } }}
                onBlur={() => commit(draft)} />
              {clearInSearch && clearButton}
              </div>
              {search.hint && <p id={`${searchId}-hint`} className="hint">{search.hint}</p>}
            </div>
          )}
          {clearInRow && clearButton}
          {(tools || create) && (
            <div className="lt-end">
              {tools && <div className="lt-tools">{tools}</div>}
              {create && <div className="lt-create" data-testid={`${testId}-create`}>{create}</div>}
            </div>
          )}
        </div>
      )}
      {filters && (
        <CollapsibleFilters persistId={filters.persistId} summary={filters.summary} actions={filters.actions} barExtra={clearInBar ? clearButton : undefined}>
          {filters.children}
        </CollapsibleFilters>
      )}
    </div>
  );
}
