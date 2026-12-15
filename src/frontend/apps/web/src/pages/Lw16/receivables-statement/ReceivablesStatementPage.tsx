import { ltr, txt, vocab } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: party statement (docs/api-contracts/receivables-statement.md). Production registers NO statement source: the server answers 501 statement_source_not_registered and the kit renders the gated state. */
export interface StatementLine { date: string; documentId: string; reference: string | null; amount: string; balance: string }
export interface StatementResponse { kind: string; partyId: string; currency: string; from: string; to: string; opening: string; closing: string; lines: StatementLine[] }

const columns: ColumnDef<StatementLine>[] = [
  { key: "date", headerKey: "lwb1.stmt.date", cell: (l) => ltr(l.date) },
  { key: "reference", headerKey: "lwb1.stmt.reference", cell: (l) => txt(l.reference) },
  { key: "amount", headerKey: "lwb1.stmt.amount", numeric: true, cell: (l) => ltr(l.amount) },
  { key: "balance", headerKey: "lwb1.stmt.balance", numeric: true, cell: (l) => ltr(l.balance) },
];

export const statementSpec: ReportSpec<StatementResponse, StatementLine> = {
  id: "receivables-statement",
  titleKey: "lwb1.stmt.title",
  descriptionKey: "lwb1.stmt.description",
  path: "/api/v1/company/receivables/statement",
  permission: "company.receivables.view",
  autoRun: false,
  filters: [
    { key: "kind", labelKey: "lwb1.stmt.kind", kind: "select", options: ["receivable", "payable"], optionKeyPrefix: "lwb1.stmt.kind.", required: true },
    { key: "partyId", labelKey: "lwb1.stmt.partyId", kind: "text", entity: "party", required: true, maxLength: 36 },
    { key: "currency", labelKey: "lwb1.stmt.currency", kind: "text", required: true, maxLength: 3 },
    { key: "from", labelKey: "lwb1.stmt.from", kind: "date", required: true },
    { key: "to", labelKey: "lwb1.stmt.to", kind: "date", required: true },
  ],
  columns,
  rowsOf: (r) => r.lines,
  rowKey: (l, i) => `${l.documentId}|${i}`,
  summaryOf: (r) => [{ labelKey: "lwb1.stmt.opening", value: r.opening }, { labelKey: "lwb1.stmt.closing", value: r.closing }, { labelKey: "lwb1.stmt.currency", value: r.currency }],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export const ageingSpec: ReportSpec<never, never> = {
  id: "receivables-ageing-export",
  titleKey: "lwb1.ageing.title",
  descriptionKey: "lwb1.ageing.description",
  path: "/api/v1/company/receivables/ageing/export",
  permission: "company.receivables.view",
  exportOnly: true,
  filters: [
    { key: "kind", labelKey: "lwb1.stmt.kind", kind: "select", options: ["receivable", "payable"], optionKeyPrefix: "lwb1.stmt.kind.", required: true },
    { key: "asOf", labelKey: "lwb1.ageing.asOf", kind: "date" },
    { key: "buckets", labelKey: "lwb1.ageing.buckets", kind: "text", maxLength: 100 },
    { key: "partyId", labelKey: "lwb1.stmt.partyId", kind: "text", entity: "party", maxLength: 36 },
    { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
  ],
  columns: [],
  rowsOf: () => [],
  rowKey: () => "",
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export function ReceivablesStatementPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={statementSpec} transport={transport} can={can} />;
}
export function AgeingExportPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={ageingSpec} transport={transport} can={can} />;
}
void vocab;
