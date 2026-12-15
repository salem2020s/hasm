import { ltr, localized, vocab } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/**
 * LW-M26 slice: print template library (docs/api-contracts/print-templates.md, `GET /api/v1/company/print/templates?documentType=`). Read only: no template is created, published or retired here, and no template body is shown.
 * The server decides access (any one of the four print template permissions); an empty list is a legitimate answer.
 */
export interface PrintTemplate { id: string; code: string; documentType: string; paper: string; nameAr: string | null; nameEn: string | null; isActive: boolean; revision: number; latestVersion: number | null }
export interface PrintTemplatesResponse { items: PrintTemplate[] }

const columns: ColumnDef<PrintTemplate>[] = [
  { key: "code", headerKey: "lwb1.plib.code", cell: (r) => ltr(r.code) },
  { key: "name", headerKey: "lwb1.plib.name", cell: (r, { locale }) => localized(r.nameAr, r.nameEn, locale) || ltr(null) },
  { key: "documentType", headerKey: "lwb1.plib.documentType", cell: (r, { t }) => vocab(t, "lwb1.plib.type.", r.documentType) },
  { key: "paper", headerKey: "lwb1.plib.paper", cell: (r, { t }) => vocab(t, "lwb1.plib.paper.", r.paper) },
  { key: "state", headerKey: "lwb1.plib.state", cell: (r, { t }) => <span className={`chip ${r.isActive ? "chip-ok" : "chip-warn"}`}>{t(r.isActive ? "lwb1.plib.active" : "lwb1.plib.retired")}</span> },
  { key: "latestVersion", headerKey: "lwb1.plib.latestVersion", numeric: true, cell: (r) => ltr(r.latestVersion) },
  { key: "revision", headerKey: "lwb1.plib.revision", numeric: true, cell: (r) => ltr(r.revision) },
];

export const printLibrarySpec: ReportSpec<PrintTemplatesResponse, PrintTemplate> = {
  id: "print-library",
  titleKey: "lwb1.plib.title",
  descriptionKey: "lwb1.plib.description",
  path: "/api/v1/company/print/templates",
  autoRun: true,
  filters: [{ key: "documentType", labelKey: "lwb1.plib.documentType", kind: "select", options: ["journal_entry", "cash_voucher", "stock_document", "stocktake", "cash_transfer", "commercial_document"], optionKeyPrefix: "lwb1.plib.type." }],
  columns,
  rowsOf: (r) => r.items,
  rowKey: (r) => r.id,
  summaryOf: (r) => [{ labelKey: "lwb1.plib.count", value: String(r.items.length) }],
};

export function PrintLibraryPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={printLibrarySpec} transport={transport} can={can} />;
}
