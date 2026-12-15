import { entityRef, ltr, yesNo } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: inter-branch clearing balance (docs/api-contracts/inter-branch-clearing-balance.md). The clearing-account mapping is an OPEN owner item (P11): the screen never guesses an account, the user names them, and a prelude states that no mapping is configured. */
export interface ClearingAccount { accountId: string; currency: string; total: string; netsToZero: boolean | null; byBranch: { branchId: string; net: string }[] }
export interface ClearingResponse { from: string; to: string; partialScope: boolean; accounts: ClearingAccount[]; noActivityAccounts: string[] }

const columns: ColumnDef<ClearingAccount>[] = [
  { key: "accountId", headerKey: "lwb1.ibc.accountId", cell: (a, { t }) => entityRef(t, a.accountId) },
  { key: "currency", headerKey: "lwb1.ibc.currency", cell: (a) => ltr(a.currency) },
  { key: "total", headerKey: "lwb1.ibc.total", numeric: true, cell: (a) => ltr(a.total) },
  { key: "netsToZero", headerKey: "lwb1.ibc.netsToZero", cell: (a, { t }) => a.netsToZero === null ? t("lwb1.ibc.not_asserted") : yesNo(t, a.netsToZero) },
  { key: "byBranch", headerKey: "lwb1.ibc.byBranch", cell: (a) => <bdi dir="ltr">{a.byBranch.map((b) => `${b.branchId}: ${b.net}`).join("; ") || "—"}</bdi> },
];

export const clearingSpec: ReportSpec<ClearingResponse, ClearingAccount> = {
  id: "inter-branch-clearing-balance",
  titleKey: "lwb1.ibc.title",
  descriptionKey: "lwb1.ibc.description",
  preludeKey: "lwb1.ibc.mapping_not_configured",
  path: "/api/v1/company/inter-branch/clearing-balance",
  permission: "company.ledgerreports.view",
  autoRun: false,
  filters: [
    { key: "from", labelKey: "lwb1.stmt.from", kind: "date", required: true },
    { key: "to", labelKey: "lwb1.stmt.to", kind: "date", required: true },
    { key: "accountIds", labelKey: "lwb1.ibc.accountIds", kind: "text", entity: "account", required: true, repeatable: true, maxLength: 800 },
  ],
  columns,
  rowsOf: (r) => r.accounts,
  rowKey: (a) => `${a.accountId}|${a.currency}`,
  summaryOf: (r) => [{ labelKey: "lwb1.ibc.partialScope", value: String(r.partialScope) }, ...(r.noActivityAccounts.length ? [{ labelKey: "lwb1.ibc.noActivity", value: r.noActivityAccounts.join(", ") }] : [])],
  noticesOf: (r) => r.partialScope ? ["lwb1.ibc.partial_notice"] : [],
};

export function InterBranchClearingPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={clearingSpec} transport={transport} can={can} />;
}
