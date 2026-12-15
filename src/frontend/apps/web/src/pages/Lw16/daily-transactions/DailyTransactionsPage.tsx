import { entityRef, ltr, vocab } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: daily transaction report (docs/api-contracts/daily-transaction-report.md). Read only. Provisional documents carry no totals and never enter the summary; an incomplete result is stated, never presented as whole. */
export interface DailyDocument { documentId: string; docType: string; family: string; officialNumber: string | null; documentDate: string; branchId: string | null; partyId: string | null; currency: string; status: string; provisional: boolean; net: string | null; tax: string | null; gross: string | null }
export interface DailySummaryRow { family: string; docType: string; currency: string; documents: number; net: string; tax: string; gross: string }
export interface DailyResponse { from: string; to: string; periodBasis: string; status: string; complete: boolean; unverifiedDocumentIds: string[]; provisionalDocuments: number; total: number; offset: number; limit: number; documents: DailyDocument[]; summary: DailySummaryRow[] }

const columns: ColumnDef<DailyDocument>[] = [
  { key: "documentDate", headerKey: "lwb1.daily.documentDate", cell: (d) => ltr(d.documentDate) },
  { key: "docType", headerKey: "lwb1.daily.docType", cell: (d, { t }) => vocab(t, "lwb1.daily.type.", d.docType) },
  { key: "officialNumber", headerKey: "lwb1.daily.officialNumber", cell: (d) => ltr(d.officialNumber) },
  { key: "partyId", headerKey: "lwb1.daily.partyId", cell: (d, { t }) => entityRef(t, d.partyId) },
  { key: "currency", headerKey: "lwb1.daily.currency", cell: (d) => ltr(d.currency) },
  { key: "status", headerKey: "lwb1.daily.status", cell: (d, { t }) => <span className={`chip ${d.provisional ? "chip-warn" : "chip-ok"}`}>{vocab(t, "lwb1.daily.status.", d.status)}</span> },
  { key: "net", headerKey: "lwb1.daily.net", numeric: true, cell: (d) => ltr(d.net) },
  { key: "tax", headerKey: "lwb1.daily.tax", numeric: true, cell: (d) => ltr(d.tax) },
  { key: "gross", headerKey: "lwb1.daily.gross", numeric: true, cell: (d) => ltr(d.gross) },
];

export const dailySpec: ReportSpec<DailyResponse, DailyDocument> = {
  id: "daily-transactions",
  titleKey: "lwb1.daily.title",
  descriptionKey: "lwb1.daily.description",
  path: "/api/v1/company/document-reports/daily-transactions",
  permission: "company.commercialdocs.view",
  autoRun: false,
  filters: [
    { key: "from", labelKey: "lwb1.stmt.from", kind: "date", required: true },
    { key: "to", labelKey: "lwb1.stmt.to", kind: "date", required: true },
    { key: "docType", labelKey: "lwb1.daily.docType", kind: "select", options: ["sales_invoice", "supplier_invoice", "sales_return", "purchase_return"], optionKeyPrefix: "lwb1.daily.type." },
    { key: "status", labelKey: "lwb1.daily.status", kind: "select", options: ["approved", "draft", "submitted", "rejected", "cancelled", "all"], optionKeyPrefix: "lwb1.daily.status." },
    { key: "partyId", labelKey: "lwb1.daily.partyId", kind: "text", entity: "party", maxLength: 36 },
    { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
    { key: "warehouseId", labelKey: "lwb1.daily.warehouseId", kind: "text", entity: "warehouse", repeatable: true, maxLength: 400 },
  ],
  paging: { offsetParam: "offset", limitParam: "limit" },
  columns,
  rowsOf: (r) => r.documents,
  totalOf: (r) => r.total,
  rowKey: (d) => d.documentId,
  summaryOf: (r) => [{ labelKey: "lwb1.daily.provisionalDocuments", value: String(r.provisionalDocuments) }, { labelKey: "lwb1.daily.total", value: String(r.total) }],
  noticesOf: (r) => r.complete ? [] : ["lwb1.daily.incomplete"],
  extraTablesOf: (r) => r.summary.length === 0 ? [] : [{
    titleKey: "lwb1.daily.summary",
    columns: [{ key: "family", headerKey: "lwb1.daily.family" }, { key: "docType", headerKey: "lwb1.daily.docType" }, { key: "currency", headerKey: "lwb1.daily.currency" }, { key: "documents", headerKey: "lwb1.daily.documents", numeric: true }, { key: "net", headerKey: "lwb1.daily.net", numeric: true }, { key: "tax", headerKey: "lwb1.daily.tax", numeric: true }, { key: "gross", headerKey: "lwb1.daily.gross", numeric: true }],
    rows: r.summary.map((s) => [ltr(s.family), ltr(s.docType), ltr(s.currency), ltr(s.documents), ltr(s.net), ltr(s.tax), ltr(s.gross)]),
  }],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export function DailyTransactionsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={dailySpec} transport={transport} can={can} />;
}
