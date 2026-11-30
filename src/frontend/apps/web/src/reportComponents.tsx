import { useI18n } from "@hasm/ui";
import { createContext, useContext, useId, useState, type ReactNode } from "react";
import { DEFAULT_FORMAT, formatAmountText, isZeroAmount, type DisplayFormat } from "./format";
import { useDisplayFormat } from "./useDisplayFormat";
import "./reportDesign.css";

/**
 * Shared report presentation (QA-19), ONE implementation for the Web app and the Windows Desktop app: report identity, collapsible filters, amount cells and the report table with
 * section / subtotal / total rows. Presentation only: every figure arrives from the server as exact decimal text and is only formatted here (thousands separators, the currency's
 * minor units without ever dropping a non-zero digit, a real minus for negatives); no amount is computed, rounded or filtered, and requests and exports are not touched.
 */

/** The company display format (numerals, date format) for the report components; defaults apply outside a provider. */
export const ReportFormatContext = createContext<DisplayFormat>(DEFAULT_FORMAT);
export const useReportFormat = () => useContext(ReportFormatContext);
/** Reads the company display format once (shared cache of useDisplayFormat) and offers it to the report components below. */
export function ReportFormatProvider({ children }: { children: ReactNode }) {
  const { format } = useDisplayFormat();
  return <ReportFormatContext.Provider value={format}>{children}</ReportFormatContext.Provider>;
}

/** An amount: always left-to-right numerals (also in Arabic), a negative amount carries a real minus AND the negative style, a zero is muted but never hidden. */
export function Amount({ value, minDecimals = 2 }: { value: string | null | undefined; minDecimals?: number }) {
  const f = useReportFormat();
  const text = value ?? "";
  if (text.trim() === "") return null;
  const negative = !isZeroAmount(text) && text.trim().startsWith("-");
  const cls = negative ? "amount amount-negative" : isZeroAmount(text) ? "amount amount-zero" : "amount";
  return <bdi dir="ltr" className={cls} data-negative={negative ? "true" : undefined}>{formatAmountText(text, f, minDecimals)}</bdi>;
}

/** A numeric table cell: end-aligned, tabular figures, one shared look. */
export function AmountCell({ value, minDecimals = 2, testId }: { value: string | null | undefined; minDecimals?: number; testId?: string }) {
  return <td className="num" data-testid={testId}><Amount value={value} minDecimals={minDecimals} /></td>;
}

export interface ReportIdentityProps {
  title: string;
  company?: string | null;
  /** Already formatted period text (a range or an as-of date). */
  period?: ReactNode;
  periodLabel?: string;
  currency?: string | null;
  /** Further label/value facts: the basis, the classification version, the comparative period. */
  facts?: { label: string; value: ReactNode; testId?: string }[];
  testId?: string;
}

/** The report's identity: title, company, period, currency (and further facts), as one labelled block. */
export function ReportHeader({ title, company, period, periodLabel, currency, facts = [], testId, headingId }: ReportIdentityProps & { headingId?: string }) {
  const { t } = useI18n();
  const rows: { label: string; value: ReactNode; testId?: string }[] = [
    ...(company ? [{ label: t("rd.company"), value: company, testId: "report-company" }] : []),
    ...(period ? [{ label: periodLabel ?? t("rd.period"), value: <bdi dir="ltr">{period}</bdi>, testId: "report-period" }] : []),
    ...(currency ? [{ label: t("rd.currency"), value: <bdi dir="ltr">{currency}</bdi>, testId: "report-currency" }] : []),
    ...facts,
  ];
  return (
    <header className="report-identity" data-testid={testId}>
      <h2 id={headingId} className="report-title">{title}</h2>
      {rows.length > 0 && (
        <dl className="report-meta">
          {rows.map((r) => <div key={r.label} className="report-meta-item"><dt>{r.label}</dt><dd data-testid={r.testId}>{r.value}</dd></div>)}
        </dl>
      )}
    </header>
  );
}

/** The report surface: a card whose heading is the report identity. */
export function ReportShell({ children, testId, ...identity }: ReportIdentityProps & { children: ReactNode }) {
  const id = useId();
  return (
    <section className="card report-shell" aria-labelledby={`${id}-h`} data-testid={testId}>
      <ReportHeader {...identity} headingId={`${id}-h`} />
      {children}
    </section>
  );
}

/**
 * Report filters that can be collapsed after the report was generated. The fields stay MOUNTED (only hidden) so nothing typed is lost and the generated report is untouched;
 * the one-line summary and the actions (Show, export) stay visible while collapsed.
 */
export function CollapsibleFilters({ summary, actions, children, defaultCollapsed = false, testId }: { summary?: ReactNode; actions?: ReactNode; children: ReactNode; defaultCollapsed?: boolean; testId?: string }) {
  const { t } = useI18n();
  const [collapsed, setCollapsed] = useState(defaultCollapsed);
  const bodyId = useId();
  return (
    <div className={`report-filters${collapsed ? " is-collapsed" : ""}`} data-testid={testId}>
      <div className="report-filters-bar">
        <strong className="report-filters-title">{t("rd.filters")}</strong>
        {collapsed && summary && <span className="hint report-filters-summary" data-testid="report-filters-summary">{summary}</span>}
        <button type="button" className="report-filters-toggle" aria-expanded={!collapsed} aria-controls={bodyId} data-testid="report-filters-toggle" onClick={() => setCollapsed(!collapsed)}>
          {collapsed ? t("rd.filters_show") : t("rd.filters_hide")}
        </button>
      </div>
      <div id={bodyId} className="report-filters-body" hidden={collapsed}>{children}</div>
      {actions && <div className="report-actions">{actions}</div>}
    </div>
  );
}

/** Optional, display-only hiding of zero rows. The default is off (everything is shown); the count of hidden rows is always stated, and totals are never affected. */
export function HideEmptyToggle({ checked, onChange, hiddenCount }: { checked: boolean; onChange: (v: boolean) => void; hiddenCount: number }) {
  const { t } = useI18n();
  return (
    <div className="report-options">
      <label><input type="checkbox" checked={checked} data-testid="report-hide-empty" onChange={(e) => onChange(e.target.checked)} /> {t("rd.hide_empty")}</label>
      {checked && hiddenCount > 0 && <span className="hint" role="status" data-testid="report-hidden-count">{t("rd.hidden_count", { n: String(hiddenCount) })}</span>}
    </div>
  );
}

/** Scrolls horizontally inside itself on narrow windows (never the page); numeric columns use `className="num"` on th/td. */
export function ReportTable({ children, testId, caption }: { children: ReactNode; testId?: string; caption?: string }) {
  return (
    <div className="table-wrap report-table-wrap">
      <table className="data-table report-table" data-testid={testId}>
        {caption && <caption className="visually-hidden">{caption}</caption>}
        {children}
      </table>
    </div>
  );
}

export type ReportRowKind = "line" | "group" | "subtotal" | "total";
/** A body or footer row: `group` (a parent account), `subtotal` and `total` are bold with their own rules. */
export function ReportRow({ kind = "line", testId, children }: { kind?: ReportRowKind; testId?: string; children: ReactNode }) {
  return <tr className={`report-row report-row-${kind}`} data-testid={testId}>{children}</tr>;
}
/** A visually distinct section heading spanning every column. */
export function ReportSectionRow({ colSpan, testId, children }: { colSpan: number; testId?: string; children: ReactNode }) {
  return <tr className="report-row report-row-section" data-testid={testId}><th scope="colgroup" colSpan={colSpan}>{children}</th></tr>;
}

/** The figures of a statement line or ledger row that decide whether it is "empty": every amount zero or absent. */
export const allZero = (...values: (string | null | undefined)[]) => values.every((v) => isZeroAmount(v));

interface LineLike { kind: string; key: string; current: string; comparative: string | null; change: string | null }
/**
 * Hide-empty for a statement: only ACCOUNT lines whose every figure is zero are hidden, together with a section heading and its `total_<section>` subtotal when ALL of the
 * section's accounts were hidden and the subtotal is zero as well. A non-zero balance, a total, an unclassified or note line is never hidden. Display only.
 */
export function visibleStatementLines<T extends LineLike>(lines: T[], hideEmpty: boolean): { lines: T[]; hidden: number } {
  if (!hideEmpty) return { lines, hidden: 0 };
  const dropped = new Set<number>();
  lines.forEach((l, i) => { if (l.kind === "account" && allZero(l.current, l.comparative, l.change)) dropped.add(i); });
  lines.forEach((l, i) => {
    if (l.kind !== "header") return;
    let accounts = 0, hiddenAccounts = 0;
    for (let j = i + 1; j < lines.length && lines[j]!.kind === "account"; j++) { accounts++; if (dropped.has(j)) hiddenAccounts++; }
    if (accounts === 0 || hiddenAccounts !== accounts) return;
    const sub = lines.findIndex((s, j) => j > i && s.kind === "subtotal" && s.key === `total_${l.key}`);
    if (sub >= 0 && !allZero(lines[sub]!.current, lines[sub]!.comparative, lines[sub]!.change)) return;
    dropped.add(i);
    if (sub >= 0) dropped.add(sub);
  });
  return { lines: lines.filter((_, i) => !dropped.has(i)), hidden: dropped.size };
}
