import { ltr } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/**
 * LW-V4 (P-M4-1): multi-company aggregation trial balance (docs/api-contracts/aggregation.md, `GET /api/v1/aggregation/trial-balance?from&to`). Built on the Lw16 kit only (no new component, no CSS).
 * Read only. The server resolves the company list on every call (memberships, per-company `company.ledgerreports.view`, MFA); the screen sends only `from` and `to` (no company parameter exists).
 * Every amount is the server's exact decimal string, shown as given (no client arithmetic). A partially visible company carries the partial-scope badge and the answer's `hasPartialScope`
 * shows the notice that the totals are not group totals. Export is GATED by the server: the kit's export buttons send `format` and the server answers 501 `aggregation_export_not_enabled`
 * (AggregationEndpoints.cs), which is shown as that refusal, never as a file. 403/501/409/429/503 come from the kit's states.
 */
export interface AggTotals { opening: string; debit: string; credit: string; closing: string }
export interface AggCompany { companyId: string; baseCurrency: string; isPartialScope: boolean; totals: AggTotals }
export interface AggResponse { from: string; to: string; baseCurrency: string; hasPartialScope: boolean; totals: AggTotals; companies: AggCompany[] }

const columns: ColumnDef<AggCompany>[] = [
  { key: "companyId", headerKey: "lwb1.agg.company", cell: (c) => ltr(c.companyId) },
  { key: "baseCurrency", headerKey: "lwb1.agg.baseCurrency", cell: (c) => ltr(c.baseCurrency) },
  { key: "opening", headerKey: "lwb1.agg.opening", numeric: true, cell: (c) => ltr(c.totals.opening) },
  { key: "debit", headerKey: "lwb1.agg.debit", numeric: true, cell: (c) => ltr(c.totals.debit) },
  { key: "credit", headerKey: "lwb1.agg.credit", numeric: true, cell: (c) => ltr(c.totals.credit) },
  { key: "closing", headerKey: "lwb1.agg.closing", numeric: true, cell: (c) => ltr(c.totals.closing) },
  { key: "scope", headerKey: "lwb1.agg.scope", cell: (c, { t }) => c.isPartialScope
    ? <span className="chip chip-warn" data-testid={`agg-partial-${c.companyId}`}>{t("lwb1.agg.scope.partial")}</span>
    : t("lwb1.agg.scope.full") },
];

export const aggregationSpec: ReportSpec<AggResponse, AggCompany> = {
  id: "aggregation-trial-balance",
  titleKey: "lwb1.agg.title",
  descriptionKey: "lwb1.agg.description",
  preludeKey: "lwb1.agg.prelude",
  path: "/api/v1/aggregation/trial-balance",
  autoRun: false,
  filters: [
    { key: "from", labelKey: "lwb1.agg.from", kind: "date", required: true },
    { key: "to", labelKey: "lwb1.agg.to", kind: "date", required: true },
  ],
  columns,
  rowsOf: (r) => r.companies,
  rowKey: (c) => c.companyId,
  summaryOf: (r) => [
    { labelKey: "lwb1.agg.period", value: `${r.from} – ${r.to}` },
    { labelKey: "lwb1.agg.baseCurrency", value: r.baseCurrency },
    { labelKey: "lwb1.agg.total.opening", value: r.totals.opening },
    { labelKey: "lwb1.agg.total.debit", value: r.totals.debit },
    { labelKey: "lwb1.agg.total.credit", value: r.totals.credit },
    { labelKey: "lwb1.agg.total.closing", value: r.totals.closing },
  ],
  noticesOf: (r) => (r.hasPartialScope ? ["lwb1.agg.partial_notice"] : []),
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export function AggregationTrialBalancePage({ transport }: { transport: ReportTransport }) {
  return <ReportScreen spec={aggregationSpec} transport={transport} />;
}
