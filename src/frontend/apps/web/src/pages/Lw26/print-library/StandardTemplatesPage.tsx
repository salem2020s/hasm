import { ltr, vocab } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/**
 * LW-M26 slice: standard print template catalogue (`GET /api/v1/company/print/standard-templates`, read from PrintStandardTemplateEndpoints.cs). The list carries documentType, paper, language and version only; the body route is not used here.
 * Read only: nothing is created, saved or published. The server requires the design permission and answers 403 otherwise (501 `print_not_enabled` while the print permissions are not registered).
 */
export interface StandardTemplate { documentType: string; paper: string; language: string; version: number }
export interface StandardTemplatesResponse { items: StandardTemplate[] }

const columns: ColumnDef<StandardTemplate>[] = [
  { key: "documentType", headerKey: "lwb1.plib.documentType", cell: (r, { t }) => vocab(t, "lwb1.plib.type.", r.documentType) },
  { key: "paper", headerKey: "lwb1.plib.paper", cell: (r, { t }) => vocab(t, "lwb1.plib.paper.", r.paper) },
  { key: "language", headerKey: "lwb1.plib.std.language", cell: (r, { t }) => vocab(t, "lwb1.plib.std.lang.", r.language) },
  { key: "version", headerKey: "lwb1.plib.std.version", numeric: true, cell: (r) => ltr(r.version) },
];

export const standardTemplatesSpec: ReportSpec<StandardTemplatesResponse, StandardTemplate> = {
  id: "print-standard-templates",
  titleKey: "lwb1.plib.std.title",
  descriptionKey: "lwb1.plib.std.description",
  path: "/api/v1/company/print/standard-templates",
  autoRun: true,
  filters: [],
  columns,
  rowsOf: (r) => r.items,
  rowKey: (r) => `${r.documentType}|${r.paper}|${r.language}`,
  summaryOf: (r) => [{ labelKey: "lwb1.plib.count", value: String(r.items.length) }],
};

export function StandardTemplatesPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={standardTemplatesSpec} transport={transport} can={can} />;
}
