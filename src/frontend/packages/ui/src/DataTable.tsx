import { useCallback, useMemo, useState, type ReactNode } from "react";
import { TableViewport } from "./TableViewport";
import type { RowNavigation } from "./useRowFocus";

/**
 * The shared table (UI roadmap slice 3a): one implementation of the scroll wrapper, header, sort indication, empty and loading states, used first by the journal lines grid.
 * Presentation only: it renders the rows its screen passes as `children` and never sorts, filters or computes anything itself. Strings (empty and loading text, the wrapper's label)
 * come from the screen so the component carries no catalog. All alignment is logical (`text-align: end`), so numeric columns align correctly in Arabic RTL and English LTR.
 */
export type SortDirection = "asc" | "desc";
export interface TableSort { key: string; direction: SortDirection }

export interface DataTableColumn {
  key: string;
  header: ReactNode;
  /** Numeric (amount) column: header and cells align to the end edge of the writing direction; amounts themselves are LTR `bdi` text. */
  numeric?: boolean;
  /** Sortable only when the screen supports it (it passes `onSortChange`); otherwise ignored. */
  sortable?: boolean;
  /** Extra class for the header cell (for example a sizing class shared with the body cells). */
  className?: string;
  /** A long heading may wrap on purpose (slice 1a: headings never wrap unless the column opts in). */
  wrapHeader?: boolean;
}

export interface DataTableProps {
  columns: DataTableColumn[];
  /** Accessible name of the focusable scroll region. */
  label: string;
  children?: ReactNode;
  footer?: ReactNode;
  testId?: string;
  /** Extra classes for the `<table>` and the scroll wrapper. */
  className?: string;
  wrapClassName?: string;
  tour?: string;
  density?: "compact" | "comfortable";
  /** The header stays visible while the body scrolls inside the wrapper (default true). */
  stickyHeader?: boolean;
  /** Enable the workspace horizontal rail for a non-sticky table that may overflow. */
  workspaceRail?: boolean;
  /** A responsive row layout can use CSS grid while preserving the table semantics. */
  responsiveRows?: boolean;
  sort?: TableSort | null;
  onSortChange?: (sort: TableSort) => void;
  loading?: boolean;
  loadingText?: ReactNode;
  /** When true (and not loading) `empty` is shown instead of the rows. */
  isEmpty?: boolean;
  empty?: ReactNode;
  /**
   * Opt-in keyboard row navigation (DS-16 section 6; ARIA grid row pattern). Pass the `table` object of `useRowFocus`: the table becomes `role="grid"` with ONE tab stop
   * (the active row, roving tabindex), Up/Down/Home/End move row focus, Space toggles selection, Enter calls `onActivate`. Screens render each row with `rowProps(key)`.
   * Left/Right are never used for rows, so RTL and LTR behave identically. Omitted: the table renders exactly as before.
   */
  rowNavigation?: RowNavigation;
}

const nextSort = (key: string, current?: TableSort | null): TableSort => ({ key, direction: current?.key === key && current.direction === "asc" ? "desc" : "asc" });

export function DataTable({ columns, label, children, footer, testId, className = "", wrapClassName = "", tour, density = "comfortable", stickyHeader = true, workspaceRail = stickyHeader, responsiveRows = false, sort, onSortChange, loading = false, loadingText, isEmpty = false, empty, rowNavigation }: DataTableProps) {
  const span = columns.length;
  const wrap = ["dt-wrap", stickyHeader ? "sticky-head" : "", `dt-${density}`, wrapClassName].filter(Boolean).join(" ");
  return (
    <TableViewport className={wrap} data-tour={tour} label={label} workspaceRail={workspaceRail}>
      <table role={responsiveRows ? "table" : undefined} className={`data-table dt ${className}`.trim()} data-testid={testId} aria-busy={loading || undefined} {...rowNavigation}>
        <thead>
          <tr>
            {columns.map((c) => {
              const sortable = !!(c.sortable && onSortChange);
              const active = sortable && sort?.key === c.key ? sort : null;
              return (
                <th key={c.key} scope="col" className={[c.numeric ? "num" : "", c.wrapHeader ? "th-wrap" : "", c.className ?? ""].filter(Boolean).join(" ") || undefined}
                  aria-sort={sortable ? (active ? (active.direction === "asc" ? "ascending" : "descending") : "none") : undefined}>
                  {sortable ? (
                    <button type="button" className="dt-sort ghost" data-testid={`dt-sort-${c.key}`} onClick={() => onSortChange!(nextSort(c.key, sort))}>
                      <span>{c.header}</span>
                      <span className="dt-sort-mark" aria-hidden="true">{active ? (active.direction === "asc" ? "▲" : "▼") : "↕"}</span>
                    </button>
                  ) : c.header}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody role={responsiveRows ? "rowgroup" : undefined}>
          {loading ? <tr className="dt-state"><td colSpan={span} role="status" data-testid="dt-loading">{loadingText}</td></tr>
            : isEmpty ? <tr className="dt-state"><td colSpan={span} data-testid="dt-empty">{empty}</td></tr>
            : children}
        </tbody>
        {footer ? <tfoot>{footer}</tfoot> : null}
      </table>
    </TableViewport>
  );
}

/** Optional row-selection state for screens that need it (the journal lines grid does not). Keys are the screen's own stable row ids. */
export type RowSelectionMode = "multi" | "single";
/** `mode: "single"` keeps at most one key (toggle replaces; `setAll(keys, true)` selects the first key only). The default `"multi"` is unchanged. */
export function useRowSelection({ mode = "multi" }: { mode?: RowSelectionMode } = {}) {
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const toggle = useCallback((key: string) => setSelected((s) => {
    if (mode === "single") return s.has(key) ? new Set<string>() : new Set([key]);
    const n = new Set(s); if (n.has(key)) n.delete(key); else n.add(key); return n;
  }), [mode]);
  const setAll = useCallback((keys: string[], on: boolean) => setSelected(on ? new Set(mode === "single" ? keys.slice(0, 1) : keys) : new Set()), [mode]);
  const clear = useCallback(() => setSelected(new Set()), []);
  return useMemo(() => ({ mode, selected, isSelected: (k: string) => selected.has(k), toggle, setAll, clear }), [mode, selected, toggle, setAll, clear]);
}
