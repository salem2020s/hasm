import { Tabs, useI18n } from "@hasm/ui";
import { useState } from "react";
import { ltr, vocab, yesNo } from "../kit/cells";
import { PageHeader } from "../../../components";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, FilterDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: lot/serial balances, expiry register and trace (docs/api-contracts/tracking-reports.md). Read only; tracking OFF simply yields empty results (no refusal code exists). A partial export scope is stated. */
export interface BalanceRow { kind: string; itemId: string; itemCode: string; warehouseId: string; warehouseCode: string; lotCode: string | null; serial: string | null; quantity: string; manufacturedOn: string | null; expiresOn: string | null; registeredExpiresOn: string | null; expiryCorrected: boolean; state: string; daysToExpiry: number | null }
export interface BalancesResponse { report: string; total: number; skip: number; take: number; expiringSoonDays: number; operativeDate: string; partialScope: boolean; items: BalanceRow[] }
export interface TraceRow { entryId: string; sourceKind: string; sourceId: string; sourceNumber: string | null; docType: string | null; lineNo: number | null; warehouseId: string; warehouseCode: string; direction: string; quantity: string; effectiveDate: string; recordedAtUtc: string; isReversal: boolean; sourceReversed: boolean }
export interface TraceResponse { total: number; skip: number; take: number; partialScope: boolean; subject: { kind: string; id: string; itemId: string; itemCode: string; lotCode: string | null; serial: string | null; expiresOn: string | null; registeredExpiresOn: string | null; expiryCorrected: boolean; inStock: boolean; warehouseId: string | null; warehouseCode: string | null }; items: TraceRow[] }

const paging = { offsetParam: "skip", limitParam: "take" } as const;

const balanceFilters: FilterDef[] = [
  { key: "itemId", labelKey: "lwb1.trk.itemId", kind: "text", entity: "item", maxLength: 36 },
  { key: "warehouseId", labelKey: "lwb1.trk.warehouseId", kind: "text", entity: "warehouse", maxLength: 36 },
  { key: "kind", labelKey: "lwb1.trk.kind", kind: "select", options: ["lot", "serial"], optionKeyPrefix: "lwb1.trk.kind." },
  { key: "state", labelKey: "lwb1.trk.state", kind: "select", options: ["valid", "expiring_soon", "expired"], optionKeyPrefix: "lwb1.trk.state." },
  { key: "asOf", labelKey: "lwb1.ageing.asOf", kind: "date" },
];

const balanceColumns: ColumnDef<BalanceRow>[] = [
  { key: "itemCode", headerKey: "lwb1.trk.itemCode", cell: (r) => ltr(r.itemCode) },
  { key: "warehouseCode", headerKey: "lwb1.trk.warehouseCode", cell: (r) => ltr(r.warehouseCode) },
  { key: "kind", headerKey: "lwb1.trk.kind", cell: (r, { t }) => vocab(t, "lwb1.trk.kind.", r.kind) },
  { key: "lot", headerKey: "lwb1.trk.lotOrSerial", cell: (r) => ltr(r.lotCode ?? r.serial) },
  { key: "quantity", headerKey: "lwb1.trk.quantity", numeric: true, cell: (r) => ltr(r.quantity) },
  { key: "expiresOn", headerKey: "lwb1.trk.expiresOn", cell: (r, { t }) => <bdi dir="ltr">{r.expiresOn ?? "—"}{r.expiryCorrected ? ` (${t("lwb1.trk.corrected")})` : ""}</bdi> },
  { key: "state", headerKey: "lwb1.trk.state", cell: (r, { t }) => <span className={`chip ${r.state === "valid" ? "chip-ok" : "chip-warn"}`}>{vocab(t, "lwb1.trk.state.", r.state)}</span> },
  { key: "daysToExpiry", headerKey: "lwb1.trk.daysToExpiry", numeric: true, cell: (r) => ltr(r.daysToExpiry) },
];

const balanceSpec = (id: string, titleKey: string, path: string): ReportSpec<BalancesResponse, BalanceRow> => ({
  id, titleKey, descriptionKey: "lwb1.trk.description", path, permission: "company.stocktracking.view", filters: balanceFilters, paging, columns: balanceColumns,
  rowsOf: (r) => r.items, totalOf: (r) => r.total, rowKey: (r, i) => `${r.itemId}|${r.warehouseId}|${r.lotCode ?? r.serial}|${i}`,
  summaryOf: (r) => [{ labelKey: "lwb1.trk.operativeDate", value: r.operativeDate }, { labelKey: "lwb1.trk.expiringSoonDays", value: String(r.expiringSoonDays) }],
  noticesOf: (r) => r.partialScope ? ["lwb1.trk.partial"] : [],
  exports: { formats: ["csv", "xlsx", "pdf"] },
});

export const balancesSpec = balanceSpec("tracking-balances", "lwb1.trk.balances", "/api/v1/company/stock-tracking/reports/balances");
export const expirySpec = balanceSpec("tracking-expiry-register", "lwb1.trk.expiry", "/api/v1/company/stock-tracking/reports/expiry-register");

const traceColumns: ColumnDef<TraceRow>[] = [
  { key: "effectiveDate", headerKey: "lwb1.trk.effectiveDate", cell: (r) => ltr(r.effectiveDate) },
  { key: "sourceNumber", headerKey: "lwb1.trk.sourceNumber", cell: (r) => ltr(r.sourceNumber ?? r.sourceId) },
  { key: "docType", headerKey: "lwb1.trk.docType", cell: (r) => ltr(r.docType) },
  { key: "warehouseCode", headerKey: "lwb1.trk.warehouseCode", cell: (r) => ltr(r.warehouseCode) },
  { key: "direction", headerKey: "lwb1.trk.direction", cell: (r) => ltr(r.direction) },
  { key: "quantity", headerKey: "lwb1.trk.quantity", numeric: true, cell: (r) => ltr(r.quantity) },
  { key: "isReversal", headerKey: "lwb1.trk.isReversal", cell: (r, { t }) => yesNo(t, r.isReversal) },
  { key: "sourceReversed", headerKey: "lwb1.trk.sourceReversed", cell: (r, { t }) => yesNo(t, r.sourceReversed) },
];

export const traceSpec: ReportSpec<TraceResponse, TraceRow> = {
  id: "tracking-trace", titleKey: "lwb1.trk.trace", descriptionKey: "lwb1.trk.trace_description", path: "/api/v1/company/stock-tracking/reports/trace", permission: "company.stocktracking.view", autoRun: false,
  filters: [
    { key: "kind", labelKey: "lwb1.trk.kind", kind: "select", options: ["lot", "serial"], optionKeyPrefix: "lwb1.trk.kind.", required: true },
    { key: "itemId", labelKey: "lwb1.trk.itemId", kind: "text", entity: "item", required: true, maxLength: 36 },
    { key: "lotCode", labelKey: "lwb1.trk.lotCode", kind: "text", maxLength: 100 },
    { key: "serial", labelKey: "lwb1.trk.serial", kind: "text", maxLength: 100 },
  ],
  paging, columns: traceColumns, rowsOf: (r) => r.items, totalOf: (r) => r.total, rowKey: (r) => r.entryId,
  summaryOf: (r) => [{ labelKey: "lwb1.trk.itemCode", value: r.subject.itemCode }, { labelKey: "lwb1.trk.lotOrSerial", value: r.subject.lotCode ?? r.subject.serial ?? "—" }, { labelKey: "lwb1.trk.expiresOn", value: r.subject.expiresOn ?? "—" }, { labelKey: "lwb1.trk.inStock", value: String(r.subject.inStock) }],
  noticesOf: (r) => r.partialScope ? ["lwb1.trk.partial"] : [],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

type View = "balances" | "expiry" | "trace";

export function TrackingReportsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  const { t } = useI18n();
  const [view, setView] = useState<View>("balances");
  const screen = (v: View) => v === "balances" ? <ReportScreen embedded spec={balancesSpec} transport={transport} can={can} /> : v === "expiry" ? <ReportScreen embedded spec={expirySpec} transport={transport} can={can} /> : <ReportScreen embedded spec={traceSpec} transport={transport} can={can} />;
  return <><PageHeader title={t("lwb1.trk.title")} /><Tabs label={t("lwb1.trk.title")} value={view} onChange={(v) => setView(v as View)} tabs={[
    { id: "balances", label: t("lwb1.trk.balances"), content: view === "balances" ? screen("balances") : null },
    { id: "expiry", label: t("lwb1.trk.expiry"), content: view === "expiry" ? screen("expiry") : null },
    { id: "trace", label: t("lwb1.trk.trace"), content: view === "trace" ? screen("trace") : null },
  ]} /></>;
}
