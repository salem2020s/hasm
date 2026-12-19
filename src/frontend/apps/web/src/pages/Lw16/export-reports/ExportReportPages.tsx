import { ReportScreen } from "../kit/ReportScreen";
import type { ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slices for the two FILE-only routes: stock valuation export (stock-valuation-export.md) and the cheque register report (cheque-report.md). Filters plus export buttons; nothing is read on screen (the list screens are the existing ones). */
const none = { columns: [], rowsOf: () => [], rowKey: () => "", exportOnly: true as const, exports: { formats: ["csv", "xlsx", "pdf"] as const } };

export const stockValuationSpec: ReportSpec<never, never> = {
  id: "stock-valuation-export",
  titleKey: "lwb1.sv.title",
  descriptionKey: "lwb1.sv.description",
  path: "/api/v1/company/stock-balances/valuation",
  permission: "company.stockbalance.export",
  filters: [
    { key: "asOf", labelKey: "lwb1.ageing.asOf", kind: "date" },
    { key: "itemId", labelKey: "lwb1.sv.itemId", kind: "text", entity: "item", maxLength: 36 },
    { key: "groupId", labelKey: "lwb1.sv.groupId", kind: "text", maxLength: 36 },
    { key: "warehouseId", labelKey: "lwb1.sv.warehouseId", kind: "text", entity: "warehouse", maxLength: 36 },
    { key: "search", labelKey: "lwb1.sv.search", kind: "text", maxLength: 100 },
    { key: "includeZero", labelKey: "lwb1.sv.includeZero", kind: "checkbox" },
  ],
  ...none,
};

export const chequeReportSpec: ReportSpec<never, never> = {
  id: "cheque-report",
  titleKey: "lwb1.chq.title",
  descriptionKey: "lwb1.chq.description",
  path: "/api/v1/company/cheques/report",
  permission: "company.cheques.view",
  filters: [
    { key: "state", labelKey: "lwb1.chq.state", kind: "select", options: ["portfolio", "deposited", "under_collection", "collected", "returned", "cancelled", "endorsed"], optionKeyPrefix: "lwb1.chq.state." },
    { key: "direction", labelKey: "lwb1.chq.direction", kind: "select", options: ["incoming", "outgoing"], optionKeyPrefix: "lwb1.chq.direction." },
    { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
    { key: "partyId", labelKey: "lwb1.stmt.partyId", kind: "text", entity: "party", maxLength: 36 },
    { key: "dueFrom", labelKey: "lwb1.chq.dueFrom", kind: "date" },
    { key: "dueTo", labelKey: "lwb1.chq.dueTo", kind: "date" },
    { key: "openOnly", labelKey: "lwb1.chq.openOnly", kind: "checkbox" },
  ],
  ...none,
};

/** The server answers 403 unless the caller holds BOTH the view and the export code (StockValuationEndpoints), so the display probe requires both before it enables Run/Export (CLEARANCE-C1 row 12). */
export const stockValuationProbe = (can: ((p: string) => boolean) | undefined): ((p: string) => boolean) | undefined =>
  can === undefined ? undefined : (p) => can(p) && (p !== "company.stockbalance.export" || can("company.stockbalance.view"));
export const StockValuationExportPage = ({ transport, can }: { transport: ReportTransport; can?: (p: string) => boolean }) => <ReportScreen spec={stockValuationSpec} transport={transport} can={stockValuationProbe(can)} />;
export const ChequeReportPage = ({ transport, can }: { transport: ReportTransport; can?: (p: string) => boolean }) => <ReportScreen spec={chequeReportSpec} transport={transport} can={can} />;
