import { createContext, useCallback, useContext, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useI18n } from "./i18n";
import type { PreferenceStore } from "./PreferenceStore";

/**
 * Presentation preferences of data screens (Workspace plan W1-S3): collapsed filter bars and optional columns. ONE implementation for the Web and the
 * Windows Desktop client. Everything here is display only: a hidden column or a collapsed filter bar never changes a request, an export, a print, a total
 * or any authorization; required columns can never be hidden; values are read from the (untrusted) PreferenceStore and validated on every read.
 */

/** Ids registered for the T-UI-002..007 screens (SP-1, docs/strategy/design/SP-1-3-DESIGN.md); registered both as filter and column ids so a screen may persist either. */
export const TASK_VIEW_IDS = [
  "report.branch-summary", "report.tax", "report.ageing", "report.receivable-statement", "report.cheque-register", "report.aggregation-tb", "report.document-movement",
  "report.daily", "report.bank-rec", "report.tracking", "report.numbering", "report.document-flow", "report.commercial-recon", "report.interbranch",
  "designer.report-library", "designer.print-library", "bankrec.sessions", "bankrec.lines", "recurring.runs", "purchase.documents", "sales.documents",
  "cheques", "receivables", "notifications.security", "licence.seats", "update.history",
] as const;
/** Screens that persist a collapsed-filters flag (`view.filters.<id>`). Registered so that sign-out can clear every key (the store has no key listing). */
export const VIEW_FILTER_IDS = ["journal.list", "ledger", "statements", "coa", "classification", "inventory.items", "stock.documents", "stock.balances", "commdocs", ...TASK_VIEW_IDS] as const;
/** Screens that persist hidden optional columns (`view.columns.<id>`, an array of column keys). */
export const VIEW_COLUMN_IDS = ["journal.list", "ledger.tb", "ledger.gl", "statements", "coa", "classification", "inventory.items", "stock.documents", "stock.balances", "commdocs", ...TASK_VIEW_IDS] as const;
export type ViewFilterId = (typeof VIEW_FILTER_IDS)[number];
export type ViewColumnId = (typeof VIEW_COLUMN_IDS)[number];

export const viewFilterKey = (id: ViewFilterId) => `view.filters.${id}`;
export const viewColumnKey = (id: ViewColumnId) => `view.columns.${id}`;

/** Every view-preference key (used by `clearWorkspacePreferences`). */
export const VIEW_PREFERENCE_KEYS: readonly string[] = [...VIEW_FILTER_IDS.map(viewFilterKey), ...VIEW_COLUMN_IDS.map(viewColumnKey)];

const PreferenceStoreContext = createContext<PreferenceStore | undefined>(undefined);
/** Supplies the preference store to data screens. Without a provider the choices simply live in memory for the screen's lifetime. */
export function PreferenceStoreProvider({ store, children }: { store: PreferenceStore; children: ReactNode }) {
  return <PreferenceStoreContext.Provider value={store}>{children}</PreferenceStoreContext.Provider>;
}
export const usePreferenceStore = () => useContext(PreferenceStoreContext);
/** Changes whenever the store reports values that changed from outside (the server answer after sign-in, W1-S6): consumers that read once at mount read again. 0 until then. */
export function usePreferenceVersion(): number {
  const store = usePreferenceStore();
  const [v, setV] = useState(0);
  useEffect(() => store?.subscribe?.(() => setV((n) => n + 1)), [store]);
  return v;
}

export interface ColumnDef {
  key: string;
  /** Required columns (identity, amounts that must reconcile, row actions) can never be hidden, whatever the store holds. */
  required?: boolean;
  /** An optional column that is only meaningful with another column (for example "change" needs "comparative"): it is hidden and disabled while that column is hidden. */
  dependsOn?: string;
  /** Known but not applicable right now (for example comparative columns without a comparison): never visible, not offered, and its stored choice is kept. */
  unavailable?: boolean;
}

function readHidden(store: PreferenceStore | undefined, id: ViewColumnId): string[] {
  const raw = store?.get(viewColumnKey(id));
  return Array.isArray(raw) ? raw.filter((x): x is string => typeof x === "string") : [];
}

export interface ColumnVisibility {
  isVisible(key: string): boolean;
  /** Like `isVisible` but ignores "not applicable right now": whether the user's choice keeps the column (used for exports). */
  isSelected(key: string): boolean;
  /** The key a column depends on while that column is hidden (so the chooser can say why it is disabled), else undefined. */
  blockedBy(key: string): string | undefined;
  /** The visible keys of `columns`, in order. */
  visibleKeys: string[];
  hiddenCount: number;
  setVisible(key: string, visible: boolean): void;
  reset(): void;
  columns: readonly ColumnDef[];
}

/** Which optional columns of a table are hidden. Required columns are always visible; unknown stored keys are ignored; the choice is persisted when a store is available. */
export function useColumnVisibility(id: ViewColumnId, columns: readonly ColumnDef[]): ColumnVisibility {
  const store = usePreferenceStore();
  const [hidden, setHidden] = useState<string[]>(() => readHidden(store, id));
  const version = usePreferenceVersion();
  useEffect(() => { if (version > 0) setHidden(readHidden(store, id)); }, [version, store, id]);
  const optionalKeys = columns.filter((c) => !c.required).map((c) => c.key).join("\u0000");
  useEffect(() => { try { store?.hintColumns?.(id, optionalKeys ? optionalKeys.split("\u0000") : []); } catch { /* best effort */ } }, [store, id, optionalKeys]);
  const persist = useCallback((next: string[]) => {
    setHidden(next);
    try { if (next.length === 0) store?.remove(viewColumnKey(id)); else store?.set(viewColumnKey(id), next); } catch { /* best effort */ }
  }, [store, id]);
  return useMemo(() => {
    const optional = new Set(columns.filter((c) => !c.required).map((c) => c.key));
    const byKey = new Map(columns.map((c) => [c.key, c]));
    const chosen = (key: string) => !optional.has(key) || !hidden.includes(key);
    const blockedBy = (key: string) => { const d = byKey.get(key)?.dependsOn; return d && !(byKey.get(d)?.required) && !chosen(d) ? d : undefined; };
    const isSelected = (key: string) => !!byKey.get(key) && chosen(key) && !blockedBy(key);
    const isVisible = (key: string) => !byKey.get(key)?.unavailable && isSelected(key);
    const offered = columns.filter((c) => !c.unavailable);
    return {
      columns: offered,
      isVisible,
      isSelected,
      blockedBy,
      visibleKeys: offered.filter((c) => isVisible(c.key)).map((c) => c.key),
      hiddenCount: offered.filter((c) => !c.required && !chosen(c.key)).length,
      setVisible: (key, visible) => {
        if (!optional.has(key) || !byKey.has(key)) return; // a required (or unknown) column cannot be hidden
        const kept = hidden.filter((k) => optional.has(k)); // required/unknown stored keys are dropped, never written back
        persist(visible ? kept.filter((k) => k !== key) : kept.includes(key) ? kept : [...kept, key]);
      },
      reset: () => persist([]),
    };
  }, [columns, hidden, persist]);
}

/**
 * Column chooser: a button that opens a popover holding a checkbox group. Required columns are shown checked and disabled. Opening, choosing and closing never touch
 * data, filters or typed input; Escape or a click outside closes it and Escape returns focus to the button.
 */
export function ColumnChooser({ visibility, label, labelOf, testId = "column-chooser" }: { visibility: ColumnVisibility; label?: string; labelOf: (key: string) => string; testId?: string }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const [flip, setFlip] = useState(false);
  const root = useRef<HTMLSpanElement>(null);
  const btn = useRef<HTMLButtonElement>(null);
  const panel = useRef<HTMLDivElement>(null);
  const panelId = useId();
  useEffect(() => {
    if (!open) return;
    const down = (e: Event) => { if (!root.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("pointerdown", down);
    document.addEventListener("mousedown", down);
    return () => { document.removeEventListener("pointerdown", down); document.removeEventListener("mousedown", down); };
  }, [open]);
  // Placement: anchored at the button's inline-start edge; when that would overflow the viewport (narrow window, either direction) it is anchored at the inline-end edge instead.
  useLayoutEffect(() => {
    if (!open) { setFlip(false); return; }
    const r = panel.current?.getBoundingClientRect();
    if (r && (r.left < 0 || r.right > document.documentElement.clientWidth)) setFlip(true);
  }, [open]);
  const title = label ?? t("view.columns");
  if (!visibility.columns.some((c) => !c.required)) return null;
  const close = (returnFocus: boolean) => { setOpen(false); if (returnFocus) btn.current?.focus(); };
  return (
    <span className="column-chooser-pop" ref={root} data-testid={testId}
      onKeyDown={(e) => { if (open && e.key === "Escape") { e.preventDefault(); e.stopPropagation(); close(true); } }}
      onBlur={(e) => { if (open && e.relatedTarget && !root.current?.contains(e.relatedTarget as Node)) setOpen(false); }}>
      <button ref={btn} type="button" aria-expanded={open} aria-controls={panelId} data-testid={`${testId}-toggle`} onClick={() => setOpen(!open)}>
        {title}{visibility.hiddenCount > 0 ? ` (${t("view.columns_hidden", { n: String(visibility.hiddenCount) })})` : ""}
      </button>
      {open && (
        <div ref={panel} id={panelId} role="group" aria-label={title} className={`column-chooser-panel${flip ? " is-flipped" : ""}`} data-testid={`${testId}-panel`}>
          {visibility.columns.map((c) => {
            const blocked = visibility.blockedBy(c.key);
            return (
              <label key={c.key} className="column-chooser-item">
                <input type="checkbox" checked={visibility.isVisible(c.key)} disabled={!!c.required || !!blocked} data-testid={`${testId}-${c.key}`} onChange={(e) => visibility.setVisible(c.key, e.target.checked)} />
                {" "}{labelOf(c.key)}
                {c.required && <span className="hint"> ({t("view.columns_required")})</span>}
                {blocked && <span className="hint" data-testid={`${testId}-${c.key}-why`}> ({t("view.columns_needs", { name: labelOf(blocked) })})</span>}
              </label>
            );
          })}
          <button type="button" className="ghost" data-testid={`${testId}-reset`} disabled={visibility.hiddenCount === 0} onClick={() => visibility.reset()}>{t("view.columns_reset")}</button>
        </div>
      )}
    </span>
  );
}

/**
 * Report/list filters that can be collapsed. The fields stay MOUNTED (only hidden) so nothing typed is lost and applying still uses the typed values; the one-line
 * summary and the actions (Show/Apply, export) stay visible while collapsed. With `persistId` the collapsed flag is remembered through the preference store.
 */
export function CollapsibleFilters({ summary, actions, barExtra, children, defaultCollapsed = false, testId, persistId }: { summary?: ReactNode; actions?: ReactNode; /** Always-visible control placed in the title bar itself, before the toggle (no extra row). */ barExtra?: ReactNode; children: ReactNode; defaultCollapsed?: boolean; testId?: string; persistId?: ViewFilterId }) {
  const { t } = useI18n();
  const store = usePreferenceStore();
  const [collapsed, setCollapsedState] = useState<boolean>(() => {
    const raw = persistId ? store?.get(viewFilterKey(persistId)) : undefined;
    return typeof raw === "boolean" ? raw : defaultCollapsed;
  });
  const version = usePreferenceVersion();
  useEffect(() => {
    if (version === 0 || !persistId) return;
    const raw = store?.get(viewFilterKey(persistId));
    setCollapsedState(typeof raw === "boolean" ? raw : defaultCollapsed);
  }, [version, store, persistId, defaultCollapsed]);
  const bodyId = useId();
  const setCollapsed = (v: boolean) => {
    setCollapsedState(v);
    if (!persistId) return;
    try { if (v === defaultCollapsed) store?.remove(viewFilterKey(persistId)); else store?.set(viewFilterKey(persistId), v); } catch { /* best effort */ }
  };
  return (
    <div className={`report-filters${collapsed ? " is-collapsed" : ""}`} data-testid={testId}>
      <div className="report-filters-bar">
        <strong className="report-filters-title">{t("rd.filters")}</strong>
        {collapsed && summary && <span className="hint report-filters-summary" data-testid="report-filters-summary">{summary}</span>}
        {barExtra}
        <button type="button" className="report-filters-toggle" aria-expanded={!collapsed} aria-controls={bodyId} data-testid="report-filters-toggle" onClick={() => setCollapsed(!collapsed)}>
          {collapsed ? t("rd.filters_show") : t("rd.filters_hide")}
        </button>
      </div>
      <div id={bodyId} className="report-filters-body" hidden={collapsed}>{children}</div>
      {actions && <div className="report-actions">{actions}</div>}
    </div>
  );
}
