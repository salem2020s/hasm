import { Tabs, useI18n } from "@hasm/ui";
import { useState } from "react";
import { ltr, txt, vocab, yesNo } from "../kit/cells";
import { PageHeader } from "../../../components";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, FilterDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: numbering register and continuity report (docs/api-contracts/numbering-register.md). Read only; exports need company.numbering.export (D-638). */

export interface NumberRow {
  id: string; docType: string; number: string; value: number; branchId: string | null; fiscalYearId: string | null; documentId: string | null;
  issuedAtUtc: string; issuedBy: string | null; state: "issued" | "voided"; voidedAtUtc: string | null; voidedBy: string | null; voidReason: string | null;
}
export interface RegisterResponse { total: number; offset: number; limit: number; items: NumberRow[] }
export interface ContinuityGroup {
  docType: string; branchId: string | null; fiscalYearId: string | null; perBranch: boolean | null; perFiscalYear: boolean | null; issued: number; voided: number; minValue: number | null; maxValue: number | null;
  firstValueIsOne: boolean | null; missingCount: number; missingValues: number[]; missingTruncated: boolean;
}
export interface ContinuityResponse { missingCap: number; groups: ContinuityGroup[] }

const scopeFilters: FilterDef[] = [
  { key: "docType", labelKey: "lwb1.numreg.docType", kind: "text", maxLength: 40 },
  { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
  { key: "fiscalYearId", labelKey: "lwb1.numreg.fiscalYearId", kind: "text", maxLength: 36 },
];

const registerColumns: ColumnDef<NumberRow>[] = [
  { key: "docType", headerKey: "lwb1.numreg.docType", cell: (r) => ltr(r.docType) },
  { key: "number", headerKey: "lwb1.numreg.number", cell: (r) => ltr(r.number) },
  { key: "value", headerKey: "lwb1.numreg.value", numeric: true, cell: (r) => ltr(r.value) },
  { key: "branchId", headerKey: "lwb1.numreg.branchId", cell: (r) => ltr(r.branchId) },
  { key: "fiscalYearId", headerKey: "lwb1.numreg.fiscalYearId", cell: (r) => ltr(r.fiscalYearId) },
  { key: "state", headerKey: "lwb1.numreg.state", cell: (r, { t }) => <span className={`chip ${r.state === "issued" ? "chip-ok" : "chip-warn"}`}>{vocab(t, "lwb1.opt.state.", r.state)}</span> },
  { key: "issuedAtUtc", headerKey: "lwb1.numreg.issuedAtUtc", cell: (r) => ltr(r.issuedAtUtc) },
  { key: "voidReason", headerKey: "lwb1.numreg.voidReason", cell: (r) => txt(r.voidReason) },
];

export const registerSpec: ReportSpec<RegisterResponse, NumberRow> = {
  id: "numbering-register",
  titleKey: "lwb1.numreg.title",
  descriptionKey: "lwb1.numreg.description",
  path: "/api/v1/company/numbering-register",
  permission: "company.numbering.view",
  filters: [...scopeFilters, { key: "state", labelKey: "lwb1.numreg.state", kind: "select", options: ["issued", "voided", "all"] }],
  paging: { offsetParam: "offset", limitParam: "limit" },
  columns: registerColumns,
  rowsOf: (r) => r.items,
  totalOf: (r) => r.total,
  rowKey: (r) => r.id,
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

const continuityColumns: ColumnDef<ContinuityGroup>[] = [
  { key: "docType", headerKey: "lwb1.numreg.docType", cell: (g) => ltr(g.docType) },
  { key: "branchId", headerKey: "lwb1.numreg.branchId", cell: (g) => ltr(g.branchId) },
  { key: "fiscalYearId", headerKey: "lwb1.numreg.fiscalYearId", cell: (g) => ltr(g.fiscalYearId) },
  { key: "issued", headerKey: "lwb1.numreg.issued", numeric: true, cell: (g) => ltr(g.issued) },
  { key: "voided", headerKey: "lwb1.numreg.voided", numeric: true, cell: (g) => ltr(g.voided) },
  { key: "minValue", headerKey: "lwb1.numreg.minValue", numeric: true, cell: (g) => ltr(g.minValue) },
  { key: "maxValue", headerKey: "lwb1.numreg.maxValue", numeric: true, cell: (g) => ltr(g.maxValue) },
  { key: "firstValueIsOne", headerKey: "lwb1.numreg.firstValueIsOne", cell: (g, { t }) => yesNo(t, g.firstValueIsOne) },
  { key: "missingCount", headerKey: "lwb1.numreg.missingCount", numeric: true, cell: (g) => ltr(g.missingCount) },
  { key: "missingValues", headerKey: "lwb1.numreg.missingValues", cell: (g, { t }) => <bdi dir="ltr">{g.missingValues.length === 0 ? "—" : g.missingValues.join(", ")}{g.missingTruncated ? ` ${t("lwb1.numreg.truncated")}` : ""}</bdi> },
];

export const continuitySpec: ReportSpec<ContinuityResponse, ContinuityGroup> = {
  id: "numbering-continuity",
  titleKey: "lwb1.numreg.continuity",
  descriptionKey: "lwb1.numreg.continuity_description",
  path: "/api/v1/company/numbering-register/summary",
  permission: "company.numbering.view",
  filters: scopeFilters,
  columns: continuityColumns,
  rowsOf: (r) => r.groups,
  rowKey: (g, i) => `${g.docType}|${g.branchId}|${g.fiscalYearId}|${i}`,
  noticesOf: (r) => r.groups.some((g) => g.missingTruncated) ? ["lwb1.numreg.truncated_notice"] : [],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

/** Register and continuity share one page: two views of the same read-only data. */
export function NumberingRegisterPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  const { t } = useI18n();
  const [view, setView] = useState<"register" | "continuity">("register");
  return <><PageHeader title={t("lwb1.numreg.title")} /><Tabs label={t("lwb1.numreg.title")} value={view} onChange={(v) => setView(v as "register" | "continuity")} tabs={[
    { id: "register", label: t("lwb1.numreg.register"), content: view === "register" ? <ReportScreen embedded spec={registerSpec} transport={transport} can={can} /> : null },
    { id: "continuity", label: t("lwb1.numreg.continuity"), content: view === "continuity" ? <ReportScreen embedded spec={continuitySpec} transport={transport} can={can} /> : null },
  ]} /></>;
}
