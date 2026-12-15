import { ltr, yesNo } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: commercial reconciliation report (docs/api-contracts/commercial-reconciliation.md). Read only; "not complete" is never shown as clean. */
export interface Finding { check: string; count: number; sample: string[] }
export interface Section { name: string; implemented: boolean; unavailableReason: string | null; isEmpty: boolean; findings: Finding[] }
export interface ReconciliationResponse { asOf: string; complete: boolean; clean: boolean; sections: Section[] }

const columns: ColumnDef<Section>[] = [
  { key: "name", headerKey: "lwb1.crec.section", cell: (s, { t }) => t(`lwb1.crec.sec.${s.name}`) !== `lwb1.crec.sec.${s.name}` ? t(`lwb1.crec.sec.${s.name}`) : s.name },
  { key: "implemented", headerKey: "lwb1.crec.implemented", cell: (s, { t }) => yesNo(t, s.implemented) },
  { key: "findings", headerKey: "lwb1.crec.findings", cell: (s) => s.implemented ? ltr(s.findings.map((f) => `${f.check}: ${f.count}`).join("; ") || "0") : ltr(s.unavailableReason) },
];

export const reconciliationSpec: ReportSpec<ReconciliationResponse, Section> = {
  id: "commercial-reconciliation",
  titleKey: "lwb1.crec.title",
  descriptionKey: "lwb1.crec.description",
  path: "/api/v1/company/commercial-reconciliation",
  permission: "company.reconciliation.view",
  filters: [{ key: "asOf", labelKey: "lwb1.ageing.asOf", kind: "date" }],
  columns,
  rowsOf: (r) => r.sections,
  rowKey: (s) => s.name,
  summaryOf: (r) => [{ labelKey: "lwb1.crec.complete", value: String(r.complete) }, { labelKey: "lwb1.crec.clean", value: String(r.clean) }],
  noticesOf: (r) => !r.complete ? ["lwb1.crec.not_complete"] : r.clean ? [] : ["lwb1.crec.has_findings"],
};

export function CommercialReconciliationPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={reconciliationSpec} transport={transport} can={can} />;
}
