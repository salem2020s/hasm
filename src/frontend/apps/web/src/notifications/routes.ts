import type { ApprovalSource, InboxSource } from "@hasm/api-client";

export const APPROVAL_ROUTES = {
  journal: "/accounting/journal",
  commercial: "/commercial/documents",
  stock_document: "/inventory/stock-documents",
  stocktake: "/inventory/stocktakes",
  cash_voucher: "/accounting/cash-vouchers",
  cash_transfer: "/accounting/cash-transfers",
  import: "/company/imports",
  fiscal_reopen: "/company/fiscal-years",
  flow_mode: "/company/flow-mode",
  commercial_accounting: "/company/commercial-accounting",
  retention_policy: "/company/attachment-retention",
} satisfies Record<ApprovalSource, string>;

const DOCUMENT_SOURCES = ["journal", "commercial", "stock_document", "stocktake", "cash_voucher", "cash_transfer", "import"] as const;
const CHEQUE_ROUTE = "/accounting/cheques";
const GUID = /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i;

export function linkedDocument(path: string) {
  if (path.startsWith(`${CHEQUE_ROUTE}/`)) {
    const id = path.slice(CHEQUE_ROUTE.length + 1);
    return GUID.test(id) ? { source: "cheque_due" as const, base: CHEQUE_ROUTE, id } : null;
  }
  for (const source of DOCUMENT_SOURCES) {
    const base = APPROVAL_ROUTES[source];
    if (!path.startsWith(`${base}/`)) continue;
    const id = path.slice(base.length + 1);
    if (GUID.test(id)) return { source, base, id };
  }
  return null;
}

/** Never navigate to an arbitrary href from an API response. */
export function inboxDestination(source: InboxSource, link: string, id?: string): string | null {
  if (source === "cheque_due") return link === "/cheques" && id && GUID.test(id) ? `${CHEQUE_ROUTE}/${id}` : null;
  if (source === "low_stock") return link === "/inventory/stock-balances" ? link : null;
  if (!Object.hasOwn(APPROVAL_ROUTES, source)) return null;
  const base = APPROVAL_ROUTES[source];
  if (DOCUMENT_SOURCES.some((key) => key === source)) {
    if (!id || !GUID.test(id)) return null;
    const expected = `${base}/${id}`;
    return link === expected ? expected : null;
  }
  return link === base ? base : null;
}
