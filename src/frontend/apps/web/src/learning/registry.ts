import type { FeatureDef, PageDef, PageId } from "./types";

/** Stable page ids -> route and permission. Verified against the real route table (App.tsx) by content.test.ts. */
export const PAGES: readonly PageDef[] = [
  { id: "accounting.journal", route: "/accounting/journal", permission: "company.journal.view", anyScope: true, assistanceRequired: true },
  { id: "company.chart-of-accounts", route: "/company/accounts", permission: "company.accounts.view", assistanceRequired: true },
  { id: "accounting.ledger-reports", route: "/accounting/reports", permission: "company.ledgerreports.view", anyScope: true, assistanceRequired: true },
  { id: "accounting.financial-statements", route: "/accounting/statements", permission: "company.financialstatements.view", anyScope: true, assistanceRequired: true },
  { id: "accounting.report-center", route: "/accounting/report-center", permission: "company.ledgerreports.view", anyScope: true, assistanceRequired: true },
  { id: "accounting.cash-movement", route: "/accounting/cash-movement", permission: "company.cashaccounts.view", anyScope: true, assistanceRequired: true },
  { id: "company.fiscal-calendar", route: "/company/fiscal-years", permission: "company.fiscalyears.view", assistanceRequired: true },
  { id: "company.currencies", route: "/company/currencies", permission: "company.currencies.view", assistanceRequired: true },
  { id: "company.exchange-rates", route: "/company/exchange-rates", permission: "company.exchangerates.view", assistanceRequired: true },
  { id: "company.cost-centers", route: "/company/cost-centers", permission: "company.costcenters.view", assistanceRequired: true },
  { id: "company.parties", route: "/company/parties", permission: "company.parties.view", assistanceRequired: true },
  { id: "accounting.statement-mapping", route: "/accounting/statement-mapping", permission: "company.statementmapping.view", assistanceRequired: true },
  { id: "company.cash-accounts", route: "/company/cash-accounts", permission: "company.cashaccounts.view", anyScope: true, assistanceRequired: true },
  { id: "accounting.cash-vouchers", route: "/accounting/cash-vouchers", permission: "company.cashvouchers.view", anyScope: true, assistanceRequired: true },
  { id: "accounting.cash-transfers", route: "/accounting/cash-transfers", permission: "company.cashtransfers.view", anyScope: true, assistanceRequired: true },
  { id: "inventory.items", route: "/inventory/items", permission: "company.items.view", assistanceRequired: true },
  /** The route admits company.itemgroups.view OR company.items.view; the link is shown only for the second (a link is never shown to someone the page would refuse). */
  { id: "inventory.groups", route: "/inventory/groups", permission: "company.items.view", assistanceRequired: true },
  { id: "inventory.units", route: "/inventory/units", permission: "company.items.view", assistanceRequired: true },
  { id: "inventory.stock-documents", route: "/inventory/stock-documents", permission: "company.stockdocs.view", anyScope: true, assistanceRequired: true },
];

/** Stable page id for a route path (query and trailing slash ignored), or undefined when the route has no registered page. Lives here (not in the content index) so the shell never imports the lesson bundle. */
export function pageIdForRoute(path: string): PageId | undefined {
  const clean = (path.split(/[?#]/)[0] ?? "").replace(/\/+$/, "") || "/";
  return PAGES.find((p) => p.route === clean)?.id;
}

/** The pages that have a bundled walkthrough (a static list, so the Help menu can be offered without loading any tour content; content.test.ts keeps it equal to the real tours). */
export const TOUR_PAGE_IDS: readonly PageId[] = ["accounting.journal", "company.chart-of-accounts"];

/** The pages that have field-level help content (static, so the panel never loads the help bundle for a page without it; `content.test.ts` keeps it equal to `fieldHelp.ts`). */
export const FIELD_HELP_PAGE_IDS: readonly PageId[] = ["accounting.journal"];

/** Feature map: implemented flag, first release, editions and the pages exposing the feature. */
export const FEATURES: readonly FeatureDef[] = [
  { id: "journal-entries", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.journal"] },
  { id: "chart-of-accounts", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.chart-of-accounts"] },
  { id: "trial-balance", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.ledger-reports"] },
  { id: "financial-statements", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.financial-statements"] },
  { id: "report-center", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.report-center"] },
  { id: "cash-movement-report", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.cash-movement"] },
  { id: "fiscal-calendar", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.fiscal-calendar"] },
  { id: "currencies", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.currencies"] },
  { id: "exchange-rates", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.exchange-rates"] },
  { id: "cost-centers", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.cost-centers"] },
  { id: "parties", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.parties"] },
  { id: "statement-classification", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.statement-mapping"] },
  { id: "cash-accounts", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.cash-accounts"] },
  { id: "cash-vouchers", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.cash-vouchers"] },
  { id: "cash-transfers", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.cash-transfers"] },
  { id: "inventory-master-data", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["inventory.items", "inventory.groups", "inventory.units"] },
  { id: "stock-documents", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["inventory.stock-documents"] },
];
