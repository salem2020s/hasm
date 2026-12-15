import { ltr, txt, yesNo } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: bank reconciliation report (docs/api-contracts/bank-reconciliation-report.md). Read only: no close, no decision, no write. Production answers 501 reconciliation_not_enabled until the permissions are registered: the gated state is shown. Matches are not listed (the engine has no read): stated, not hidden. */
export interface StatementLine { id: string; date: string; amount: string; reference: string | null }
export interface LedgerLine { id: string; date: string; remainingAmount: string; reference: string | null }
export interface CurrencySection { currency: string; unmatchedStatementNet: string; unmatchedLedgerNet: string; difference: string; unmatchedStatementLines: number; unmatchedLedgerLines: number; isFullyMatched: boolean; statementLines: StatementLine[]; ledgerLines: LedgerLine[] }
export interface OpenFlag { id: string; matchId: string; sessionId: string; journalLineId: string; isOpen: boolean; recordedAtUtc: string; reviewNote: string | null }
export interface BankReportResponse { bankAccountId: string; sessionId: string | null; sessionState: string | null; sessionIsOpen: boolean | null; matchesIncluded: boolean; currencies: CurrencySection[]; openFlags: OpenFlag[] }

const columns: ColumnDef<CurrencySection>[] = [
  { key: "currency", headerKey: "lwb1.bank.currency", cell: (c) => ltr(c.currency) },
  { key: "unmatchedStatementNet", headerKey: "lwb1.bank.statementNet", numeric: true, cell: (c) => ltr(c.unmatchedStatementNet) },
  { key: "unmatchedLedgerNet", headerKey: "lwb1.bank.ledgerNet", numeric: true, cell: (c) => ltr(c.unmatchedLedgerNet) },
  { key: "difference", headerKey: "lwb1.bank.difference", numeric: true, cell: (c) => ltr(c.difference) },
  { key: "unmatchedStatementLines", headerKey: "lwb1.bank.statementCount", numeric: true, cell: (c) => ltr(c.unmatchedStatementLines) },
  { key: "unmatchedLedgerLines", headerKey: "lwb1.bank.ledgerCount", numeric: true, cell: (c) => ltr(c.unmatchedLedgerLines) },
  { key: "isFullyMatched", headerKey: "lwb1.bank.fullyMatched", cell: (c, { t }) => yesNo(t, c.isFullyMatched) },
];

export const bankReportSpec: ReportSpec<BankReportResponse, CurrencySection> = {
  id: "bank-reconciliation-report",
  titleKey: "lwb1.bank.title",
  descriptionKey: "lwb1.bank.description",
  preludeKey: "lwb1.bank.matches_not_listed",
  path: "/api/v1/company/bank-reconciliation/accounts/{bankAccountId}/report",
  permission: "company.reconciliation.view",
  autoRun: false,
  filters: [
    { key: "bankAccountId", labelKey: "lwb1.bank.bankAccountId", kind: "text", entity: "bankAccount", required: true, inPath: true, maxLength: 36 },
    { key: "sessionId", labelKey: "lwb1.bank.sessionId", kind: "text", entity: "bankSession", maxLength: 36 },
  ],
  columns,
  rowsOf: (r) => r.currencies,
  rowKey: (c) => c.currency,
  summaryOf: (r) => [{ labelKey: "lwb1.bank.sessionState", value: r.sessionState ?? "—" }, { labelKey: "lwb1.bank.openFlags", value: String(r.openFlags.length) }],
  extraTablesOf: (r) => r.currencies.flatMap((c) => [
    ...(c.statementLines.length === 0 ? [] : [{ titleKey: "lwb1.bank.statementLines", columns: [{ key: "date", headerKey: "lwb1.stmt.date" }, { key: "reference", headerKey: "lwb1.stmt.reference" }, { key: "amount", headerKey: "lwb1.stmt.amount", numeric: true }, { key: "currency", headerKey: "lwb1.bank.currency" }], rows: c.statementLines.map((l) => [ltr(l.date), txt(l.reference), ltr(l.amount), ltr(c.currency)]) }]),
    ...(c.ledgerLines.length === 0 ? [] : [{ titleKey: "lwb1.bank.ledgerLines", columns: [{ key: "date", headerKey: "lwb1.stmt.date" }, { key: "reference", headerKey: "lwb1.stmt.reference" }, { key: "amount", headerKey: "lwb1.bank.remaining", numeric: true }, { key: "currency", headerKey: "lwb1.bank.currency" }], rows: c.ledgerLines.map((l) => [ltr(l.date), txt(l.reference), ltr(l.remainingAmount), ltr(c.currency)]) }]),
  ]),
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export function BankReconciliationReportPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={bankReportSpec} transport={transport} can={can} />;
}
