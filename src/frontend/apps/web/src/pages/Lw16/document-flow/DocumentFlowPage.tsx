import { entityRef, ltr } from "../kit/cells";
import { ReportScreen } from "../kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../kit/reportSpec";

/** LW-M16 slice: document flow (docs/api-contracts/document-flow.md). Read only. A hidden node or edge is shown only as "hidden": nothing about it is guessed or inferred. */
export type FlowNode = { hidden: true; depth: number } | { hidden: false; depth: number; id: string; docType: string; officialNumber: string | null; status: string; documentDate: string | null; partyId: string | null };
export type FlowEdge = { hidden: true; visibleId: string } | { hidden: false; kind: string; fromId: string; fromLineNo: number; toId: string; toLineNo: number; quantity: string };
export interface FlowResponse { rootId: string; maxDepth: number; maxNodes: number; truncated: boolean; hiddenNodes: number; nodes: FlowNode[]; edges: FlowEdge[] }

const columns: ColumnDef<FlowNode>[] = [
  { key: "depth", headerKey: "lwb1.flow.depth", numeric: true, cell: (n) => ltr(n.depth) },
  { key: "docType", headerKey: "lwb1.flow.docType", cell: (n, { t }) => n.hidden ? <span className="chip chip-warn">{t("lwb1.flow.hidden")}</span> : ltr(n.docType) },
  { key: "officialNumber", headerKey: "lwb1.flow.officialNumber", cell: (n) => n.hidden ? "—" : ltr(n.officialNumber ?? n.id) },
  { key: "status", headerKey: "lwb1.flow.status", cell: (n) => n.hidden ? "—" : ltr(n.status) },
  { key: "documentDate", headerKey: "lwb1.flow.documentDate", cell: (n) => n.hidden ? "—" : ltr(n.documentDate) },
  { key: "partyId", headerKey: "lwb1.flow.partyId", cell: (n, { t }) => n.hidden ? "—" : entityRef(t, n.partyId) },
];

export const flowSpec: ReportSpec<FlowResponse, FlowNode> = {
  id: "document-flow",
  titleKey: "lwb1.flow.title",
  descriptionKey: "lwb1.flow.description",
  path: "/api/v1/company/commercial-documents/{id}/flow",
  permission: "company.commercialdocs.view",
  autoRun: false,
  filters: [
    { key: "id", labelKey: "lwb1.flow.id", kind: "text", entity: "document", required: true, inPath: true, maxLength: 36 },
    { key: "depth", labelKey: "lwb1.flow.depthFilter", kind: "select", options: ["0", "1", "2", "3", "4", "5", "6", "7", "8"], optionKeyPrefix: "lwb1.flow.depth.", defaultValue: "4" },
  ],
  columns,
  rowsOf: (r) => r.nodes,
  rowKey: (n, i) => (n.hidden ? `hidden|${i}` : n.id),
  summaryOf: (r) => [{ labelKey: "lwb1.flow.hiddenNodes", value: String(r.hiddenNodes) }, { labelKey: "lwb1.flow.maxNodes", value: String(r.maxNodes) }],
  noticesOf: (r) => r.truncated ? ["lwb1.flow.truncated"] : [],
  extraTablesOf: (r, { t }) => r.edges.length === 0 ? [] : [{
    titleKey: "lwb1.flow.edges",
    columns: [{ key: "kind", headerKey: "lwb1.flow.kind" }, { key: "from", headerKey: "lwb1.flow.from" }, { key: "to", headerKey: "lwb1.flow.to" }, { key: "quantity", headerKey: "lwb1.flow.quantity", numeric: true }],
    rows: r.edges.map((e) => e.hidden
      ? [<span className="chip chip-warn">{t("lwb1.flow.hidden")}</span>, ltr(e.visibleId), "—", "—"]
      : [ltr(e.kind), ltr(`${e.fromId} #${e.fromLineNo}`), ltr(`${e.toId} #${e.toLineNo}`), ltr(e.quantity)]),
  }],
};

export function DocumentFlowPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={flowSpec} transport={transport} can={can} />;
}
