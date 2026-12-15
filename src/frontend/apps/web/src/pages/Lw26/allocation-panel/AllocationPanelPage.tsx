import { ltr, txt, vocab } from "../../Lw16/kit/cells";
import { ReportScreen } from "../../Lw16/kit/ReportScreen";
import type { ColumnDef, ReportSpec, ReportTransport } from "../../Lw16/kit/reportSpec";

/** LW-M26 slice: allocation panel, READ ONLY (docs/api-contracts/allocation-read.md, GET /receivables/documents/{documentId}/allocations). No request, approve or un-allocate action exists on this screen: the write routes are inert (lw-allocation-writes.md). A partial scope is stated, never hidden. */
export interface AllocationRecord { id: string; kind: string; direction: string; sourceKind: string; voucherId: string | null; sourceDocumentId: string | null; targetDocumentId: string; partyId: string; currency: string; amount: string; refId: string | null; allocationId: string | null; reason: string | null; actorId: string; createdAtUtc: string; remaining: string | null }
export interface DocumentAllocations { documentId: string; partialScope: boolean; allocations: AllocationRecord[] }

const columns: ColumnDef<AllocationRecord>[] = [
  { key: "createdAtUtc", headerKey: "lwb1.alloc.createdAtUtc", cell: (r) => ltr(r.createdAtUtc) },
  { key: "direction", headerKey: "lwb1.alloc.direction", cell: (r, { t }) => vocab(t, "lwb1.alloc.direction.", r.direction) },
  { key: "sourceKind", headerKey: "lwb1.alloc.sourceKind", cell: (r, { t }) => vocab(t, "lwb1.alloc.sourceKind.", r.sourceKind) },
  { key: "source", headerKey: "lwb1.alloc.source", cell: (r) => ltr(r.voucherId ?? r.sourceDocumentId) },
  { key: "target", headerKey: "lwb1.alloc.target", cell: (r) => ltr(r.targetDocumentId) },
  { key: "amount", headerKey: "lwb1.alloc.amount", numeric: true, cell: (r) => ltr(`${r.amount} ${r.currency}`) },
  { key: "remaining", headerKey: "lwb1.alloc.remaining", numeric: true, cell: (r) => ltr(r.remaining) },
  { key: "reason", headerKey: "lwb1.alloc.reason", cell: (r) => txt(r.reason) },
];

export const allocationPanelSpec: ReportSpec<DocumentAllocations, AllocationRecord> = {
  id: "allocation-panel",
  titleKey: "lwb1.alloc.title",
  descriptionKey: "lwb1.alloc.description",
  path: "/api/v1/company/receivables/documents/{documentId}/allocations",
  permission: "company.receivables.view",
  autoRun: false,
  filters: [{ key: "documentId", labelKey: "lwb1.alloc.documentId", kind: "text", entity: "document", required: true, inPath: true, maxLength: 36 }],
  columns,
  rowsOf: (r) => r.allocations,
  rowKey: (r) => r.id,
  noticesOf: (r) => r.partialScope ? ["lwb1.alloc.partial"] : [],
};

export function AllocationPanelPage({ transport, can }: { transport: ReportTransport; can?: (permission: string) => boolean }) {
  return <ReportScreen spec={allocationPanelSpec} transport={transport} can={can} />;
}
