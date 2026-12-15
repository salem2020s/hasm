import { ltr, vocab } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/**
 * LW-M26 slice: recurring run ledger (`GET /api/v1/company/recurring/templates/{templateId}/runs`, read from RecurringEndpoints.cs). Read only.
 * Retry answers 501 on the server and preview is a POST with a rule body, so neither is offered here. The server decides access.
 */
export interface RecurringRun { id: string; templateId: string; cycleIndex: number; cycleDate: string; status: string; documentType: string | null; documentId: string | null; failureReason: string | null; attempt: number; claimedBy: string | null; claimedAtUtc: string | null; completedAtUtc: string | null; revision: number }
export interface RecurringRunsResponse { items: RecurringRun[]; total: number; limit: number; offset: number }

const columns: ColumnDef<RecurringRun>[] = [
  { key: "cycleIndex", headerKey: "lwb1.rec.cycleIndex", numeric: true, cell: (r) => ltr(r.cycleIndex) },
  { key: "cycleDate", headerKey: "lwb1.rec.cycleDate", cell: (r) => ltr(r.cycleDate) },
  { key: "status", headerKey: "lwb1.rec.status", cell: (r, { t }) => <span className={`chip ${r.status === "produced" ? "chip-ok" : "chip-warn"}`}>{vocab(t, "lwb1.rec.status.", r.status)}</span> },
  { key: "documentType", headerKey: "lwb1.rec.documentType", cell: (r) => ltr(r.documentType) },
  { key: "documentId", headerKey: "lwb1.rec.documentId", cell: (r) => ltr(r.documentId) },
  { key: "failureReason", headerKey: "lwb1.rec.failureReason", cell: (r) => ltr(r.failureReason) },
  { key: "attempt", headerKey: "lwb1.rec.attempt", numeric: true, cell: (r) => ltr(r.attempt) },
  { key: "completedAtUtc", headerKey: "lwb1.rec.completedAtUtc", cell: (r) => ltr(r.completedAtUtc) },
];

export const recurringRunsSpec: ReportSpec<RecurringRunsResponse, RecurringRun> = {
  id: "recurring-runs",
  titleKey: "lwb1.rec.title",
  descriptionKey: "lwb1.rec.description",
  path: "/api/v1/company/recurring/templates/{templateId}/runs",
  autoRun: false,
  paging: { offsetParam: "offset", limitParam: "limit" },
  filters: [
    { key: "templateId", labelKey: "lwb1.rec.templateId", kind: "text", entity: "recurringTemplate", required: true, inPath: true, maxLength: 36 },
    { key: "status", labelKey: "lwb1.rec.status", kind: "select", options: ["claimed", "produced", "failed"], optionKeyPrefix: "lwb1.rec.status." },
  ],
  columns,
  rowsOf: (r) => r.items,
  totalOf: (r) => r.total,
  rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.rec.total", value: String(r.total) }],
};

export function RecurringRunsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={recurringRunsSpec} transport={transport} can={can} />;
}
