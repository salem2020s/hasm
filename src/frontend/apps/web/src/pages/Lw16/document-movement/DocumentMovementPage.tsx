import { entityRef, ltr, yesNo } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/**
 * LW-M16 slice: document movement report (docs/api-contracts/document-movement-report.md; response shape read from DocumentMovementEndpoints.cs). Read only. Detail pages the lines (`rows`), summary pages the groups (`groups`);
 * `totals` always cover the whole filtered result per document type and currency. Currencies are never added here and nothing is recomputed: values are shown exactly as the server sent them.
 */
export interface MovementRow { documentId: string; docType: string; officialNumber: string | null; documentDate: string; branchId: string | null; partyId: string | null; currency: string; lineNo: number; itemId: string | null; unitId: string | null; itemGroupId: string | null; warehouseId: string | null; quantity: string; net: string; tax: string; gross: string }
export interface MovementGroup { docType: string; currency: string; key: string | null; documents: number; lines: number; quantity: string; mixedUnits: boolean; net: string; tax: string; gross: string }
export interface MovementTotal { docType: string; currency: string; documents: number; lines: number; quantity: string; mixedUnits: boolean; net: string; tax: string; gross: string }
export interface MovementResponse {
  family: string; docType: string | null; from: string; to: string; periodBasis: string; groupBy: string; view: string; complete: boolean; unverifiedDocumentIds: string[]; includedDocuments: number; itemGroupClassification: string;
  total: number; offset: number; limit: number; rows: MovementRow[] | null; groups: MovementGroup[] | null; subtotals: MovementGroup[] | null; totals: MovementTotal[];
}

/** One display row for either view: a detail line or a group (a group has no document, line or party columns). */
export interface MovementDisplayRow { id: string; docType: string; currency: string; documentDate: string | null; officialNumber: string | null; lineNo: number | null; partyId: string | null; itemId: string | null; key: string | null; documents: number | null; quantity: string; mixedUnits: boolean | null; net: string; tax: string; gross: string }

export const toDisplayRows = (r: MovementResponse): MovementDisplayRow[] => [
  ...(r.rows ?? []).map((x): MovementDisplayRow => ({ id: `${x.documentId}|${x.lineNo}`, docType: x.docType, currency: x.currency, documentDate: x.documentDate, officialNumber: x.officialNumber, lineNo: x.lineNo, partyId: x.partyId, itemId: x.itemId, key: null, documents: null, quantity: x.quantity, mixedUnits: null, net: x.net, tax: x.tax, gross: x.gross })),
  ...(r.groups ?? []).map((g, i): MovementDisplayRow => ({ id: `${g.docType}|${g.currency}|${g.key ?? ""}|${i}`, docType: g.docType, currency: g.currency, documentDate: null, officialNumber: null, lineNo: null, partyId: null, itemId: null, key: g.key, documents: g.documents, quantity: g.quantity, mixedUnits: g.mixedUnits, net: g.net, tax: g.tax, gross: g.gross })),
];

const columns: ColumnDef<MovementDisplayRow>[] = [
  { key: "documentDate", headerKey: "lwb1.mov.documentDate", cell: (d) => ltr(d.documentDate) },
  { key: "docType", headerKey: "lwb1.mov.docType", cell: (d) => ltr(d.docType) },
  { key: "officialNumber", headerKey: "lwb1.mov.officialNumber", cell: (d) => ltr(d.officialNumber) },
  { key: "lineNo", headerKey: "lwb1.mov.lineNo", numeric: true, cell: (d) => ltr(d.lineNo) },
  { key: "partyId", headerKey: "lwb1.mov.partyId", cell: (d, { t }) => entityRef(t, d.partyId) },
  { key: "itemId", headerKey: "lwb1.mov.itemId", cell: (d, { t }) => entityRef(t, d.itemId) },
  { key: "key", headerKey: "lwb1.mov.key", cell: (d) => ltr(d.key) },
  { key: "currency", headerKey: "lwb1.mov.currency", cell: (d) => ltr(d.currency) },
  { key: "documents", headerKey: "lwb1.mov.documents", numeric: true, cell: (d) => ltr(d.documents) },
  { key: "quantity", headerKey: "lwb1.mov.quantity", numeric: true, cell: (d, { t }) => <>{ltr(d.quantity)}{d.mixedUnits ? <span className="chip chip-warn">{t("lwb1.mov.mixedUnits")}</span> : null}</> },
  { key: "net", headerKey: "lwb1.mov.net", numeric: true, cell: (d) => ltr(d.net) },
  { key: "tax", headerKey: "lwb1.mov.tax", numeric: true, cell: (d) => ltr(d.tax) },
  { key: "gross", headerKey: "lwb1.mov.gross", numeric: true, cell: (d) => ltr(d.gross) },
];

export const movementSpec: ReportSpec<MovementResponse, MovementDisplayRow> = {
  id: "document-movement",
  titleKey: "lwb1.mov.title",
  descriptionKey: "lwb1.mov.description",
  path: "/api/v1/company/document-reports/movement",
  permission: "company.commercialdocs.view",
  autoRun: false,
  filters: [
    { key: "family", labelKey: "lwb1.mov.family", kind: "select", options: ["sales", "purchase"], optionKeyPrefix: "lwb1.mov.family.", required: true },
    { key: "from", labelKey: "lwb1.stmt.from", kind: "date", required: true },
    { key: "to", labelKey: "lwb1.stmt.to", kind: "date", required: true },
    { key: "docType", labelKey: "lwb1.mov.docType", kind: "text", maxLength: 40 },
    { key: "partyId", labelKey: "lwb1.mov.partyId", kind: "text", entity: "party", maxLength: 36 },
    { key: "itemId", labelKey: "lwb1.mov.itemId", kind: "text", entity: "item", maxLength: 36 },
    { key: "itemGroupId", labelKey: "lwb1.mov.itemGroupId", kind: "text", entity: "itemGroup", maxLength: 36 },
    { key: "branchId", labelKey: "lwb1.numreg.branchId", kind: "text", entity: "branch", maxLength: 36 },
    { key: "warehouseId", labelKey: "lwb1.mov.warehouseId", kind: "text", entity: "warehouse", repeatable: true, maxLength: 1900 },
    { key: "groupBy", labelKey: "lwb1.mov.groupBy", kind: "select", options: ["none", "party", "item", "itemGroup", "warehouse", "branch"], optionKeyPrefix: "lwb1.mov.groupBy.", defaultValue: "none" },
    { key: "view", labelKey: "lwb1.mov.view", kind: "select", options: ["detail", "summary"], optionKeyPrefix: "lwb1.mov.view.", defaultValue: "detail" },
  ],
  paging: { offsetParam: "offset", limitParam: "limit" },
  columns,
  rowsOf: toDisplayRows,
  totalOf: (r) => r.total,
  rowKey: (d) => d.id,
  summaryOf: (r) => [{ labelKey: "lwb1.mov.includedDocuments", value: String(r.includedDocuments) }, { labelKey: "lwb1.mov.total", value: String(r.total) }],
  noticesOf: (r) => [...(r.complete ? [] : ["lwb1.mov.incomplete"]), ...(r.groupBy === "itemGroup" || r.itemGroupClassification === "live" ? ["lwb1.mov.itemGroupLive"] : [])],
  extraTablesOf: (r, { t }) => r.totals.length === 0 ? [] : [{
    titleKey: "lwb1.mov.totals",
    columns: [{ key: "docType", headerKey: "lwb1.mov.docType" }, { key: "currency", headerKey: "lwb1.mov.currency" }, { key: "documents", headerKey: "lwb1.mov.documents", numeric: true }, { key: "lines", headerKey: "lwb1.mov.lines", numeric: true }, { key: "quantity", headerKey: "lwb1.mov.quantity", numeric: true }, { key: "mixed", headerKey: "lwb1.mov.mixedUnits" }, { key: "net", headerKey: "lwb1.mov.net", numeric: true }, { key: "tax", headerKey: "lwb1.mov.tax", numeric: true }, { key: "gross", headerKey: "lwb1.mov.gross", numeric: true }],
    rows: r.totals.map((x) => [ltr(x.docType), ltr(x.currency), ltr(x.documents), ltr(x.lines), ltr(x.quantity), yesNo(t, x.mixedUnits), ltr(x.net), ltr(x.tax), ltr(x.gross)]),
  }],
  exports: { formats: ["csv", "xlsx", "pdf"] },
};

export function DocumentMovementPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={movementSpec} transport={transport} can={can} />;
}
