export type InboxCategory = "approvals" | "myRequests" | "alerts";
export type ActivitySource = "journal" | "commercial" | "stock_document" | "stocktake" | "cash_voucher" | "cash_transfer";
export type ApprovalSource = ActivitySource | "import" | "fiscal_reopen" | "flow_mode" | "commercial_accounting" | "retention_policy";
export type AlertSource = "low_stock" | "cheque_due";
export type InboxSource = ApprovalSource | AlertSource;
export interface InboxCount { total: number; unread: number }
export interface InboxCompleteness { unavailable: InboxSource[]; truncated: InboxSource[] }
export interface InboxSummary extends InboxCompleteness {
  companyId: string; approvals: InboxCount; myRequests: InboxCount; alerts: InboxCount;
  unread: number; alertsDigest: string; seenAtUtc: string | null; muted: InboxCategory[];
}
export type InboxSummaryResponse = { status: 304 } | { status: 200; summary: InboxSummary; etag: string | null };
export interface InboxPage<T> extends InboxCompleteness { items: T[]; total: number; offset: number; limit: number }
export interface InboxQuery { source?: InboxSource; offset: number; limit: number }
export interface ApprovalItem {
  source: ApprovalSource; id: string; kind: string; state: "pending" | "approved" | "rejected";
  number: string | null; documentDate: string | null; branchId: string | null; amount: string | null;
  currency: string | null; requestedBy: string | null; atUtc: string; stage: number | null;
  note: string | null; revision: number; link: string;
}
interface LowStockAlert {
  source: "low_stock"; key: string; link: string;
  fields: {
    itemId: string; itemCode: string; itemNameAr: string | null; itemNameEn: string | null;
    warehouseId: string; warehouseCode: string; warehouseNameAr: string | null; warehouseNameEn: string | null;
    baseUnitCode: string; minQuantity: string; onHandQuantity: string; shortfall: string;
  };
}
interface ChequeDueAlert {
  source: "cheque_due"; key: string; link: string;
  fields: {
    chequeId: string; status: "overdue" | "dueSoon"; daysToDue: string;
    direction: "Incoming" | "Outgoing";
    state: "Portfolio" | "Deposited" | "UnderCollection" | "Collected" | "Returned" | "Cancelled" | "Endorsed";
    branchId: string; bankName: string; chequeNumber: string; partyId: string | null;
    currency: string; amount: string; dueDate: string | null;
  };
}
export type InboxAlert = LowStockAlert | ChequeDueAlert;
export type InboxCompany = { companyId: string; nameAr: string | null; nameEn: string | null } & (
  { status: "ok"; unread: number; approvals: InboxCount; myRequests: InboxCount; alerts: InboxCount; unavailable: InboxSource[]; truncated?: InboxSource[] }
  | { status: "mfa_required" | "unavailable" }
);
export interface DocumentActivity {
  docType: ActivitySource; id: string; status: string; number: string | null; revision: number; link: string; attachmentsSupported: boolean;
  plan: { stage: number; required: number; approved: number; roleId: string | null }[];
  decisions: { approver: string; approved: boolean; atUtc: string; revision: number; stage: number | null; comment: string | null }[];
  events: { atUtc: string; kind: string; actor: string | null; revision: number; note: string | null }[];
}
export interface NotificationPreferences {
  notificationsSeen: { seenAtUtc: string; alertsDigest?: string };
  notificationsMute: { categories: InboxCategory[] };
}
