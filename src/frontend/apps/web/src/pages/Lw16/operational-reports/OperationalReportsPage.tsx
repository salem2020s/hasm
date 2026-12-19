import { Tabs, useI18n } from "@hasm/ui";
import { useState } from "react";
import { localized, ltr } from "../kit/cells";
import { PageHeader } from "../../../components";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, FilterDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: branch summary, cost-centre summary and tax report (docs/api-contracts/operational-reports.md). Read only; amounts are exact strings, rows sum to the totals; a tax snapshot that failed verification is listed by id, never summed. */
export interface DimRow { id: string; code: string; nameAr: string | null; nameEn: string | null; opening: string; debit: string; credit: string; closing: string }
export interface DimResponse { dimension: string; from: string; to: string; baseCurrency: string; totals: { opening: string; debit: string; credit: string; closing: string }; rows: DimRow[] }
export interface TaxRow { docType: string; currency: string; taxId: string; taxCode: string; treatment: string; ratePercent: string; documents: number; base: string; amount: string }
export interface TaxTotal { docType: string; currency: string; documents: number; net: string; tax: string; gross: string }
export interface TaxResponse { from: string; to: string; includedDocuments: number; excludedDocumentIds: string[]; rows: TaxRow[]; totals: TaxTotal[] }

const range: FilterDef[] = [
  { key: "from", labelKey: "lwb1.stmt.from", kind: "date", required: true },
  { key: "to", labelKey: "lwb1.stmt.to", kind: "date", required: true },
  { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
];

const dimColumns: ColumnDef<DimRow>[] = [
  { key: "code", headerKey: "lwb1.op.code", cell: (r) => ltr(r.code) },
  { key: "name", headerKey: "lwb1.op.name", cell: (r, { locale }) => localized(r.nameAr, r.nameEn, locale) },
  { key: "opening", headerKey: "lwb1.op.opening", numeric: true, cell: (r) => ltr(r.opening) },
  { key: "debit", headerKey: "lwb1.op.debit", numeric: true, cell: (r) => ltr(r.debit) },
  { key: "credit", headerKey: "lwb1.op.credit", numeric: true, cell: (r) => ltr(r.credit) },
  { key: "closing", headerKey: "lwb1.op.closing", numeric: true, cell: (r) => ltr(r.closing) },
];

const dimSpec = (id: string, titleKey: string, path: string, extra: FilterDef[]): ReportSpec<DimResponse, DimRow> => ({
  id, titleKey, descriptionKey: "lwb1.op.description", path, permission: "company.ledgerreports.view", autoRun: false,
  filters: [...range, ...extra, { key: "excludeClosing", labelKey: "lwb1.op.excludeClosing", kind: "checkbox" }],
  columns: dimColumns, rowsOf: (r) => r.rows, rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.op.baseCurrency", value: r.baseCurrency }, { labelKey: "lwb1.op.opening", value: r.totals.opening }, { labelKey: "lwb1.op.debit", value: r.totals.debit }, { labelKey: "lwb1.op.credit", value: r.totals.credit }, { labelKey: "lwb1.op.closing", value: r.totals.closing }],
  exports: { formats: ["csv", "xlsx", "pdf"] },
});

export const branchSpec = dimSpec("branch-summary", "lwb1.op.branch", "/api/v1/company/reports/branch-summary", []);
export const costCenterSpec = dimSpec("cost-center-summary", "lwb1.op.costCenter", "/api/v1/company/reports/cost-center-summary", [{ key: "costCenterId", labelKey: "lwb1.op.costCenterId", kind: "text", entity: "costCenter", maxLength: 36 }]);

const taxColumns: ColumnDef<TaxRow>[] = [
  { key: "docType", headerKey: "lwb1.op.docType", cell: (r) => ltr(r.docType) },
  { key: "currency", headerKey: "lwb1.daily.currency", cell: (r) => ltr(r.currency) },
  { key: "taxCode", headerKey: "lwb1.op.taxCode", cell: (r) => ltr(r.taxCode) },
  { key: "treatment", headerKey: "lwb1.op.treatment", cell: (r) => ltr(r.treatment) },
  { key: "ratePercent", headerKey: "lwb1.op.rate", numeric: true, cell: (r) => ltr(r.ratePercent) },
  { key: "documents", headerKey: "lwb1.daily.documents", numeric: true, cell: (r) => ltr(r.documents) },
  { key: "base", headerKey: "lwb1.op.base", numeric: true, cell: (r) => ltr(r.base) },
  { key: "amount", headerKey: "lwb1.op.amount", numeric: true, cell: (r) => ltr(r.amount) },
];

export const taxSpec: ReportSpec<TaxResponse, TaxRow> = {
  id: "tax-report", titleKey: "lwb1.op.tax", descriptionKey: "lwb1.op.tax_description", path: "/api/v1/company/reports/tax-report", permission: "company.tax.view", autoRun: false,
  filters: [...range, { key: "docType", labelKey: "lwb1.daily.docType", kind: "text", maxLength: 40 }],
  columns: taxColumns, rowsOf: (r) => r.rows, rowKey: (r, i) => `${r.docType}|${r.currency}|${r.taxId}|${i}`,
  summaryOf: (r) => [{ labelKey: "lwb1.op.includedDocuments", value: String(r.includedDocuments) }],
  noticesOf: (r) => r.excludedDocumentIds.length > 0 ? ["lwb1.op.excluded"] : [],
  extraTablesOf: (r) => [
    ...(r.totals.length === 0 ? [] : [{ titleKey: "lwb1.op.totals", columns: [{ key: "docType", headerKey: "lwb1.op.docType" }, { key: "currency", headerKey: "lwb1.daily.currency" }, { key: "documents", headerKey: "lwb1.daily.documents", numeric: true }, { key: "net", headerKey: "lwb1.daily.net", numeric: true }, { key: "tax", headerKey: "lwb1.daily.tax", numeric: true }, { key: "gross", headerKey: "lwb1.daily.gross", numeric: true }], rows: r.totals.map((x) => [ltr(x.docType), ltr(x.currency), ltr(x.documents), ltr(x.net), ltr(x.tax), ltr(x.gross)]) }]),
    ...(r.excludedDocumentIds.length === 0 ? [] : [{ titleKey: "lwb1.op.excludedIds", columns: [{ key: "id", headerKey: "lwb1.op.documentId" }], rows: r.excludedDocumentIds.map((id) => [ltr(id)]) }]),
  ],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

type View = "branch" | "costcenter" | "tax";

export function OperationalReportsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  const { t } = useI18n();
  const [view, setView] = useState<View>("branch");
  return <><PageHeader title={t("lwb1.op.title")} /><Tabs label={t("lwb1.op.title")} value={view} onChange={(v) => setView(v as View)} tabs={[
    { id: "branch", label: t("lwb1.op.branch"), content: view === "branch" ? <ReportScreen embedded spec={branchSpec} transport={transport} can={can} /> : null },
    { id: "costcenter", label: t("lwb1.op.costCenter"), content: view === "costcenter" ? <ReportScreen embedded spec={costCenterSpec} transport={transport} can={can} /> : null },
    { id: "tax", label: t("lwb1.op.tax"), content: view === "tax" ? <ReportScreen embedded spec={taxSpec} transport={transport} can={can} /> : null },
  ]} /></>;
}
