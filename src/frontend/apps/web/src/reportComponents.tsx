import { TableViewport, useI18n } from "@hasm/ui";
import { createContext, Fragment, useContext, useId, type ReactNode } from "react";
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

/** A date range or one date, each date isolated LEFT-TO-RIGHT on its own (never the whole range: in an RTL line one isolate around "a .. b" is placed as a unit and the range read to-date first, F-006). */
export function isolatedRange(text: string): ReactNode {
  const parts = text.split(" .. ");
  return parts.map((part, i) => <Fragment key={i}>{i > 0 && " .. "}<bdi dir="ltr">{part}</bdi></Fragment>);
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
    ...(period ? [{ label: periodLabel ?? t("rd.period"), value: typeof period === "string" ? isolatedRange(period) : period, testId: "report-period" }] : []),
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

export { CollapsibleFilters } from "@hasm/ui"; // shared implementation (packages/ui, W1-S3)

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
export function ReportTable({ children, testId, caption, scrollLabel }: { children: ReactNode; testId?: string; caption?: string; scrollLabel?: string }) {
  const { t } = useI18n();
  return (
    <TableViewport className="report-table-wrap" label={scrollLabel ?? caption ?? t("rd.results")} role="region" focusable={scrollLabel !== undefined}>
      <table className="data-table report-table" data-testid={testId}>
        {caption && <caption className="visually-hidden">{caption}</caption>}
        {children}
      </table>
    </TableViewport>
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

interface LineLike { kind: string; key: string; level?: number; current: string; comparative: string | null; change: string | null }
/**
 * Hide-empty for a statement: only ACCOUNT lines whose every figure is zero are hidden, together with a section heading and its `total_<section>` subtotal when ALL of the
 * section's accounts were hidden and the subtotal is zero as well. A non-zero balance, a total, an unclassified or note line is never hidden. Display only.
 */
export function visibleStatementLines<T extends LineLike>(lines: T[], hideEmpty: boolean): { lines: T[]; hidden: number } {
  if (!hideEmpty) return { lines, hidden: 0 };
  const dropped = new Set<number>();
  lines.forEach((l, i) => { if (l.kind === "account" && allZero(l.current, l.comparative, l.change)) dropped.add(i); });
  // QA-033: groups are judged innermost first (reverse order) so a parent whose sub-groups were all hidden is itself empty. Amount tests are exact decimal-string tests (isZeroAmount), a row that
  // is non-zero in either period stays, and no total is ever recomputed: only the rows are filtered.
  for (let i = lines.length - 1; i >= 0; i--) {
    const l = lines[i]!;
    if (l.kind !== "header") continue;
    const sub = lines.findIndex((s, j) => j > i && s.kind === "subtotal" && s.key === `total_${l.key}`);
    if (sub >= 0) {
      if (!allZero(lines[sub]!.current, lines[sub]!.comparative, lines[sub]!.change)) continue;
      let empty = true;
      for (let j = i + 1; j < sub && empty; j++) empty = dropped.has(j);
      if (!empty) continue;
      dropped.add(i); dropped.add(sub);
    } else {
      // H-4 (owner-decided): no `total_<key>` subtotal. The header's scope ends at the next header whose level is not deeper (levels from the server; without levels every later header counts as
      // nested), at a report-level total, or at an unrelated subtotal (one whose `total_<x>` header is not this header, a nested one or a variant such as `total_unclassified_revenue` for the
      // header `unclassified`). Subtotals of this header's own variants are zero-hidden together with it; a non-zero one, a surviving row or a surviving nested header keeps it. No total is recomputed.
      const lv = l.level;
      const own = `total_${l.key}`;
      const nested = new Set<string>();
      const variants: number[] = [];
      let keep = false;
      for (let j = i + 1; j < lines.length && !keep; j++) {
        const s = lines[j]!;
        if (s.kind === "total") break;
        if (s.kind === "header") {
          if (lv !== undefined && s.level !== undefined && s.level <= lv) break;
          nested.add(s.key);
        }
        if (s.kind === "subtotal") {
          if (s.key.startsWith(own)) {
            if (allZero(s.current, s.comparative, s.change)) variants.push(j); else keep = true;
            continue;
          }
          if (![...nested].some((k) => s.key === `total_${k}`)) break;
        }
        if (!dropped.has(j)) keep = true;
      }
      if (!keep) { dropped.add(i); variants.forEach((v) => dropped.add(v)); }
    }
  }
  return { lines: lines.filter((_, i) => !dropped.has(i)), hidden: dropped.size };
}
