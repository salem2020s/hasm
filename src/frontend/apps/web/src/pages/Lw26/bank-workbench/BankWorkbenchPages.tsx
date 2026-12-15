import { ltr } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/**
 * LW-M26 slice: bank reconciliation workbench, READ-ONLY views only (routes and shapes read from BankReconciliationEndpoints.cs and ReconciliationApiModel.cs under `/api/v1/company/bank-reconciliation`).
 * No session is opened, nothing is matched, voided, reviewed, imported or acknowledged here: every one of those routes writes accounting state and stays with the guarded API. The server decides access.
 */
export interface UnmatchedLine { id: string; date: string; amount: number | string; currency: string; reference: string | null }
export interface UnmatchedResponse { items: UnmatchedLine[]; total: number; limit: number; offset: number }
export interface CurrencyDifference { currency: string; unmatchedStatementNet: number | string; unmatchedLedgerNet: number | string; unmatchedStatementLines: number; unmatchedLedgerLines: number; difference: number | string; isFullyMatched: boolean }
export interface DifferenceResponse { items: CurrencyDifference[] }
export interface ReconFlag { id: string; matchId: string; sessionId: string; journalLineId: string; isOpen: boolean; recordedBy: string; recordedAtUtc: string; reviewedBy: string | null; reviewedAtUtc: string | null; reviewNote: string | null }
export interface FlagsResponse { items: ReconFlag[]; total: number }

const accountFilter = { key: "bankAccountId", labelKey: "lwb1.rwb.bankAccountId", kind: "text", entity: "bankAccount", required: true, inPath: true, maxLength: 36 } as const;

const unmatchedColumns: ColumnDef<UnmatchedLine>[] = [
  { key: "date", headerKey: "lwb1.rwb.un.date", cell: (r) => ltr(r.date) },
  { key: "amount", headerKey: "lwb1.rwb.un.amount", numeric: true, cell: (r) => ltr(r.amount) },
  { key: "currency", headerKey: "lwb1.rwb.un.currency", cell: (r) => ltr(r.currency) },
  { key: "reference", headerKey: "lwb1.rwb.un.reference", cell: (r) => ltr(r.reference) },
];

export const unmatchedSpec: ReportSpec<UnmatchedResponse, UnmatchedLine> = {
  id: "bank-unmatched",
  titleKey: "lwb1.rwb.un.title",
  descriptionKey: "lwb1.rwb.un.description",
  path: "/api/v1/company/bank-reconciliation/accounts/{bankAccountId}/statement-lines/unmatched",
  autoRun: false,
  paging: { offsetParam: "offset", limitParam: "limit" },
  filters: [accountFilter],
  columns: unmatchedColumns,
  rowsOf: (r) => r.items,
  totalOf: (r) => r.total,
  rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.rwb.un.total", value: String(r.total) }],
};

const differenceColumns: ColumnDef<CurrencyDifference>[] = [
  { key: "currency", headerKey: "lwb1.rwb.df.currency", cell: (r) => ltr(r.currency) },
  { key: "statementNet", headerKey: "lwb1.rwb.df.statementNet", numeric: true, cell: (r) => ltr(r.unmatchedStatementNet) },
  { key: "ledgerNet", headerKey: "lwb1.rwb.df.ledgerNet", numeric: true, cell: (r) => ltr(r.unmatchedLedgerNet) },
  { key: "statementLines", headerKey: "lwb1.rwb.df.statementLines", numeric: true, cell: (r) => ltr(r.unmatchedStatementLines) },
  { key: "ledgerLines", headerKey: "lwb1.rwb.df.ledgerLines", numeric: true, cell: (r) => ltr(r.unmatchedLedgerLines) },
  { key: "difference", headerKey: "lwb1.rwb.df.difference", numeric: true, cell: (r) => ltr(r.difference) },
  { key: "state", headerKey: "lwb1.rwb.df.state", cell: (r, { t }) => <span className={`chip ${r.isFullyMatched ? "chip-ok" : "chip-warn"}`}>{t(r.isFullyMatched ? "lwb1.rwb.df.matched" : "lwb1.rwb.df.open")}</span> },
];

export const differenceSpec: ReportSpec<DifferenceResponse, CurrencyDifference> = {
  id: "bank-difference",
  titleKey: "lwb1.rwb.df.title",
  descriptionKey: "lwb1.rwb.df.description",
  path: "/api/v1/company/bank-reconciliation/accounts/{bankAccountId}/difference",
  autoRun: false,
  filters: [accountFilter],
  columns: differenceColumns,
  rowsOf: (r) => r.items,
  rowKey: (r) => r.currency,
};

const flagColumns: ColumnDef<ReconFlag>[] = [
  { key: "id", headerKey: "lwb1.rwb.fl.id", cell: (r) => ltr(r.id) },
  { key: "matchId", headerKey: "lwb1.rwb.fl.matchId", cell: (r) => ltr(r.matchId) },
  { key: "journalLineId", headerKey: "lwb1.rwb.fl.journalLineId", cell: (r) => ltr(r.journalLineId) },
  { key: "state", headerKey: "lwb1.rwb.fl.state", cell: (r, { t }) => <span className={`chip ${r.isOpen ? "chip-warn" : "chip-ok"}`}>{t(r.isOpen ? "lwb1.rwb.fl.open" : "lwb1.rwb.fl.reviewed")}</span> },
  { key: "recordedAtUtc", headerKey: "lwb1.rwb.fl.recordedAtUtc", cell: (r) => ltr(r.recordedAtUtc) },
  { key: "reviewNote", headerKey: "lwb1.rwb.fl.reviewNote", cell: (r) => r.reviewNote ?? "—" },
];

export const flagsSpec: ReportSpec<FlagsResponse, ReconFlag> = {
  id: "bank-flags",
  titleKey: "lwb1.rwb.fl.title",
  descriptionKey: "lwb1.rwb.fl.description",
  path: "/api/v1/company/bank-reconciliation/flags",
  autoRun: true,
  filters: [
    { key: "bankAccountId", labelKey: "lwb1.rwb.bankAccountId", kind: "text", entity: "bankAccount", maxLength: 36 },
    { key: "onlyOpen", labelKey: "lwb1.rwb.fl.onlyOpen", kind: "select", options: ["true", "false"], optionKeyPrefix: "lwb1.rwb.fl.only.", defaultValue: "true" },
  ],
  columns: flagColumns,
  rowsOf: (r) => r.items,
  rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.rwb.fl.total", value: String(r.total) }],
};

type Props = { transport: ReportTransport; can?: (permission: string) => boolean };
export const UnmatchedLinesPage = ({ transport, can }: Props) => <ReportScreen spec={unmatchedSpec} transport={transport} can={can} />;
export const DifferencePage = ({ transport, can }: Props) => <ReportScreen spec={differenceSpec} transport={transport} can={can} />;
export const FlagsPage = ({ transport, can }: Props) => <ReportScreen spec={flagsSpec} transport={transport} can={can} />;
