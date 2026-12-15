import { ltr } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";
import { vocab } from "../../Lw16/kit/cells";

/** LW-M27 slice: cheque-due alert view (docs/api-contracts/notification-center.md, GET /api/v1/company/inbox/alerts?source=cheque_due). Read only. The server derives every alert through the caller's own branch-scoped permission: this screen adds no filter of its own, shows no count it was not given, and a truncated source is stated (its counts are lower bounds). */
export interface ChequeAlert { source: string; key: string; link: string; fields: { chequeId: string; status: string; daysToDue: string; direction: string; state: string; branchId: string; bankName: string | null; chequeNumber: string | null; partyId: string | null; currency: string; amount: string; dueDate: string | null } }
export interface AlertsResponse { items: ChequeAlert[]; total: number; offset: number; limit: number; digest: string; unavailable: string[]; truncated: string[] }

const columns: ColumnDef<ChequeAlert>[] = [
  { key: "status", headerKey: "lwb1.alert.status", cell: (a, { t }) => <span className={`chip ${a.fields.status === "overdue" ? "chip-warn" : "chip-ok"}`}>{vocab(t, "lwb1.alert.status.", a.fields.status)}</span> },
  { key: "dueDate", headerKey: "lwb1.alert.dueDate", cell: (a) => ltr(a.fields.dueDate) },
  { key: "daysToDue", headerKey: "lwb1.alert.daysToDue", numeric: true, cell: (a) => ltr(a.fields.daysToDue) },
  { key: "direction", headerKey: "lwb1.alert.direction", cell: (a, { t }) => vocab(t, "lwb1.alert.direction.", a.fields.direction) },
  { key: "chequeNumber", headerKey: "lwb1.alert.chequeNumber", cell: (a) => ltr(a.fields.chequeNumber) },
  { key: "bankName", headerKey: "lwb1.alert.bankName", cell: (a) => ltr(a.fields.bankName) },
  { key: "amount", headerKey: "lwb1.alert.amount", numeric: true, cell: (a) => ltr(`${a.fields.amount} ${a.fields.currency}`) },
];

export const chequeDueSpec: ReportSpec<AlertsResponse, ChequeAlert> = {
  id: "cheque-due-alerts",
  titleKey: "lwb1.alert.title",
  descriptionKey: "lwb1.alert.description",
  path: "/api/v1/company/inbox/alerts",
  permission: "company.cheques.view",
  filters: [{ key: "source", labelKey: "lwb1.alert.source", kind: "select", options: ["cheque_due"], optionKeyPrefix: "lwb1.alert.source.", required: true, defaultValue: "cheque_due" }],
  paging: { offsetParam: "offset", limitParam: "limit" },
  columns,
  rowsOf: (r) => r.items,
  totalOf: (r) => r.total,
  rowKey: (a) => a.key,
  noticesOf: (r) => [...(r.truncated.length > 0 ? ["lwb1.alert.truncated"] : []), ...(r.unavailable.length > 0 ? ["lwb1.alert.unavailable"] : [])],
};

export function ChequeDueAlertsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={chequeDueSpec} transport={transport} can={can} />;
}
