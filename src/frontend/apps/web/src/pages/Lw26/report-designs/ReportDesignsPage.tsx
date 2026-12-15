import { ltr, localized, vocab } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/**
 * LW-M26 slice: report designs list (`GET /api/v1/company/report-designer/designs`, shape read from ReportDesignerEndpoints.cs `Header`). Read only; no design body is shown and nothing is saved, shared, disabled or run here.
 * While no design store is registered the server answers 501 `report_designer_not_enabled` (after the permission check), which the kit shows as the gated state.
 */
export interface ReportDesign { id: string; nameAr: string | null; nameEn: string | null; baseDefinitionId: string; visibility: string; disabled: boolean; currentVersion: number; revision: number; ownerUserId: string }
export interface ReportDesignsResponse { designs: ReportDesign[] }

const columns: ColumnDef<ReportDesign>[] = [
  { key: "name", headerKey: "lwb1.dsg.name", cell: (r, { locale }) => localized(r.nameAr, r.nameEn, locale) || ltr(null) },
  { key: "baseDefinitionId", headerKey: "lwb1.dsg.baseDefinitionId", cell: (r) => ltr(r.baseDefinitionId) },
  { key: "visibility", headerKey: "lwb1.dsg.visibility", cell: (r, { t }) => vocab(t, "lwb1.dsg.visibility.", r.visibility) },
  { key: "state", headerKey: "lwb1.dsg.state", cell: (r, { t }) => <span className={`chip ${r.disabled ? "chip-warn" : "chip-ok"}`}>{t(r.disabled ? "lwb1.dsg.disabled" : "lwb1.dsg.enabled")}</span> },
  { key: "currentVersion", headerKey: "lwb1.dsg.currentVersion", numeric: true, cell: (r) => ltr(r.currentVersion) },
  { key: "revision", headerKey: "lwb1.dsg.revision", numeric: true, cell: (r) => ltr(r.revision) },
];

export const reportDesignsSpec: ReportSpec<ReportDesignsResponse, ReportDesign> = {
  id: "report-designs",
  titleKey: "lwb1.dsg.title",
  descriptionKey: "lwb1.dsg.description",
  path: "/api/v1/company/report-designer/designs",
  autoRun: true,
  filters: [],
  columns,
  rowsOf: (r) => r.designs,
  rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.dsg.count", value: String(r.designs.length) }],
};

export function ReportDesignsPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={reportDesignsSpec} transport={transport} can={can} />;
}
