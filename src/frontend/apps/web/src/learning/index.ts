import { cashAccountsAssistance } from "./pages/cashAccounts";
import { cashTransfersAssistance } from "./pages/cashTransfers";
import { cashVouchersAssistance } from "./pages/cashVouchers";
import { costCentersAssistance } from "./pages/costCenters";
import { currenciesAssistance } from "./pages/currencies";
import { exchangeRatesAssistance } from "./pages/exchangeRates";
import { inventoryGroupsAssistance } from "./pages/inventoryGroups";
import { inventoryItemsAssistance } from "./pages/inventoryItems";
import { inventoryUnitsAssistance } from "./pages/inventoryUnits";
import { partiesAssistance } from "./pages/parties";
import { statementMappingAssistance } from "./pages/statementMapping";
import { stockDocumentsAssistance } from "./pages/stockDocuments";
import { chartOfAccountsAssistance } from "./pages/chartOfAccounts";
import { financialStatementsAssistance } from "./pages/financialStatements";
import { fiscalCalendarAssistance } from "./pages/fiscalCalendar";
import { journalAssistance } from "./pages/journal";
import { trialBalanceAssistance } from "./pages/trialBalance";
import { GLOSSARY } from "./glossary";
import { FEATURES, PAGES } from "./registry";
import type { ContentLang, FeatureDef, GlossaryTerm, L, PageAssistance, PageDef, PageId } from "./types";

/** All assistance entries bundled with the application (offline: static imports, no fetch). A new page is added here and nowhere else. */
export const ASSISTANCE: readonly PageAssistance[] = [journalAssistance, chartOfAccountsAssistance, trialBalanceAssistance, financialStatementsAssistance, fiscalCalendarAssistance,
  cashAccountsAssistance, cashTransfersAssistance, cashVouchersAssistance, costCentersAssistance, currenciesAssistance, exchangeRatesAssistance, inventoryGroupsAssistance, inventoryItemsAssistance, inventoryUnitsAssistance, partiesAssistance, statementMappingAssistance, stockDocumentsAssistance];

export { CONTENT_LANGS, LIMITS } from "./types";
export type { ContentLang, PageAssistance, PageId } from "./types";
export { FEATURES, GLOSSARY, PAGES };

const byPage = new Map(ASSISTANCE.map((a) => [a.pageId, a]));
const pageDefs = new Map(PAGES.map((p) => [p.id, p]));
const glossary = new Map(GLOSSARY.map((g) => [g.id, g]));
const features = new Map(FEATURES.map((f) => [f.id, f]));

/** Stable page id for a route path (query and trailing slash ignored), or undefined when the route has no registered page. */
export function pageIdForRoute(path: string): PageId | undefined {
  const clean = (path.split(/[?#]/)[0] ?? "").replace(/\/+$/, "") || "/";
  return PAGES.find((p) => p.route === clean)?.id;
}

export const pageDef = (id: PageId): PageDef | undefined => pageDefs.get(id);
export const featureDef = (id: string): FeatureDef | undefined => features.get(id);
export const text = <T,>(value: L<T>, lang: ContentLang): T => value[lang];

/** Assistance for a page, or undefined when none exists or its feature is not available. */
export function getAssistance(id: PageId): PageAssistance | undefined {
  const a = byPage.get(id);
  return a && a.availability === "available" ? a : undefined;
}

export interface ResolvedLink { pageId: PageId; route: string; permission: string; anyScope: boolean; label: L<string> | undefined }

/**
 * Related links with the target route and the permission the caller must hold. The consumer renders a link only when `can(permission)`
 * is true (`canAny` when `anyScope`), otherwise plain text; the server still authorizes the page itself.
 */
export function resolveLinks(a: PageAssistance): ResolvedLink[] {
  return a.related.flatMap((r) => {
    const d = pageDefs.get(r.pageId);
    return d ? [{ pageId: d.id, route: d.route, permission: d.permission, anyScope: d.anyScope === true, label: r.label }] : [];
  });
}

export const resolveTerms = (a: PageAssistance): GlossaryTerm[] => a.terms.flatMap((id) => { const g = glossary.get(id); return g ? [g] : []; });
