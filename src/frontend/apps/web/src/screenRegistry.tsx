import type { ReactNode } from "react";
import type { MenuItem, WidthPolicy } from "@hasm/ui";
import type { CommandAccess, CommandDefinition } from "./commands/types";
import {
  AgeingExportRoute, AggregationRoute, BankReconciliationReportRoute, ChequeDueAlertsRoute, ChequeReportRoute, CommercialReconciliationRoute, DailyTransactionsRoute, DocumentFlowRoute, DocumentMovementRoute,
  NumberingRegisterRoute, OperationalReportsRoute, PrintLibraryRoute, ReceivablesStatementRoute, RecurringRunsRoute, StandardTemplatesRoute, StatementImportRoute, StockValuationRoute, TrackingReportsRoute,
} from "./pages/LwRouteHosts";

/**
 * Shared screen registration (SP-3). ONE Cloud-owned place where a new screen is wired into the shell: the route table (path, access rule, width policy), the sidebar group, the Go
 * navigation command (palette) and, for a report, the Report Center launcher. Local packages build the page and hand over exactly one entry in their request; Cloud adds it to
 * `REGISTERED_SCREENS`. Every derivation is pure and tested; the route gate of App.tsx is unchanged and still pinned, and the server enforces every rule again. Shell tool-column regions
 * are NOT registered here: a business screen never registers into them (pattern PP-9b).
 */
export type MenuGroup = "company" | "accounting" | "inventory" | "commercial";
export interface RegisteredScreen {
  /** Route path under one of the shell sections; plain characters only (the command registry refuses anything else). */
  readonly path: string;
  /** Exactly one access rule, the same meaning as a route of App.tsx. */
  readonly access: CommandAccess;
  /** Workspace width policy (D-449); omitted = bounded. */
  readonly width?: WidthPolicy;
  readonly element: ReactNode;
  /** Message-catalog key of the sidebar label, the palette label and the Go entry (exists in Arabic and English). */
  readonly labelKey: string;
  readonly menu: MenuGroup;
  /** Position of the Go navigation command (>= 1000, unique, ascending). */
  readonly commandOrder: number;
  /** A report launched from the Report Center by its server report id. */
  readonly launcher?: { readonly reportId: string };
}

export interface RegisteredRoute { path: string; centralAdmin?: boolean; permission?: string; anyOf?: string[]; anyScope?: string; width?: WidthPolicy; element: ReactNode }
export interface AccessProbe { can: (permission: string) => boolean; canAny: (permission: string) => boolean; user?: { isIdentityAdministrator?: boolean } | null }

/**
 * The screens registered so far: the 18 delivered Lw16/Lw26/Lw27 report routes in the exact order of docs/evidence/design/CLEARANCE-C1 section 3 (Q-L34). The access rule of a
 * route is only its display and route gate; the server enforces every rule again. A route whose permission is held by no preset role stays invisible to a default user.
 */
export const REGISTERED_SCREENS: readonly RegisteredScreen[] = [
  { path: "/accounting/operational-reports", access: { anyScope: "company.ledgerreports.view" }, width: "operational", element: <OperationalReportsRoute />, labelKey: "lwb1.op.title", menu: "accounting", commandOrder: 1001 },
  { path: "/accounting/receivables-statement", access: { anyScope: "company.receivables.view" }, width: "operational", element: <ReceivablesStatementRoute />, labelKey: "lwb1.stmt.title", menu: "accounting", commandOrder: 1002, launcher: { reportId: "receivables-statement" } },
  { path: "/accounting/receivables-ageing", access: { anyScope: "company.receivables.view" }, width: "operational", element: <AgeingExportRoute />, labelKey: "lwb1.ageing.title", menu: "accounting", commandOrder: 1003, launcher: { reportId: "receivables-ageing" } },
  { path: "/accounting/cheque-report", access: { anyScope: "company.cheques.view" }, width: "operational", element: <ChequeReportRoute />, labelKey: "lwb1.chq.title", menu: "accounting", commandOrder: 1004, launcher: { reportId: "cheque-register" } },
  { path: "/accounting/cheque-due-alerts", access: { anyScope: "company.cheques.view" }, width: "operational", element: <ChequeDueAlertsRoute />, labelKey: "lwb1.alert.title", menu: "accounting", commandOrder: 1005 },
  { path: "/accounting/aggregation", access: { anyScope: "company.ledgerreports.view" }, width: "operational", element: <AggregationRoute />, labelKey: "lwb1.nav.agg", menu: "accounting", commandOrder: 1006, launcher: { reportId: "aggregation-trial-balance" } },
  { path: "/accounting/bank-reconciliation-report", access: { permission: "company.reconciliation.view" }, width: "operational", element: <BankReconciliationReportRoute />, labelKey: "lwb1.bank.title", menu: "accounting", commandOrder: 1007 },
  { path: "/commercial/reconciliation", access: { permission: "company.reconciliation.view" }, width: "operational", element: <CommercialReconciliationRoute />, labelKey: "lwb1.crec.title", menu: "commercial", commandOrder: 1008 },
  { path: "/commercial/daily-transactions", access: { anyScope: "company.commercialdocs.view" }, width: "operational", element: <DailyTransactionsRoute />, labelKey: "lwb1.daily.title", menu: "commercial", commandOrder: 1009 },
  { path: "/commercial/document-movement", access: { anyScope: "company.commercialdocs.view" }, width: "operational", element: <DocumentMovementRoute />, labelKey: "lwb1.mov.title", menu: "commercial", commandOrder: 1010 },
  { path: "/commercial/document-flow", access: { anyScope: "company.commercialdocs.view" }, width: "operational", element: <DocumentFlowRoute />, labelKey: "lwb1.flow.title", menu: "commercial", commandOrder: 1011 },
  { path: "/inventory/stock-valuation", access: { anyScope: "company.stockbalance.export" }, width: "operational", element: <StockValuationRoute />, labelKey: "lwb1.sv.title", menu: "inventory", commandOrder: 1012, launcher: { reportId: "stock-valuation" } },
  { path: "/inventory/tracking-reports", access: { anyScope: "company.stocktracking.view" }, width: "operational", element: <TrackingReportsRoute />, labelKey: "lwb1.trk.title", menu: "inventory", commandOrder: 1013 },
  { path: "/company/numbering-register", access: { permission: "company.numbering.view" }, width: "operational", element: <NumberingRegisterRoute />, labelKey: "lwb1.numreg.title", menu: "company", commandOrder: 1014 },
  { path: "/accounting/bank-statement-import", access: { permission: "company.reconciliation.import" }, element: <StatementImportRoute />, labelKey: "lwb1.bankimport.title", menu: "accounting", commandOrder: 1015 },
  { path: "/commercial/recurring-runs", access: { permission: "company.recurring.view" }, width: "operational", element: <RecurringRunsRoute />, labelKey: "lwb1.nav.rec", menu: "commercial", commandOrder: 1016 },
  { path: "/company/print-templates", access: { anyOf: ["company.printtemplates.design", "company.printtemplates.publish", "company.printtemplates.retire", "company.printtemplates.print"] }, width: "operational", element: <PrintLibraryRoute />, labelKey: "lwb1.plib.title", menu: "company", commandOrder: 1017 },
  { path: "/company/print-standard-templates", access: { permission: "company.printtemplates.design" }, width: "operational", element: <StandardTemplatesRoute />, labelKey: "lwb1.plib.std.title", menu: "company", commandOrder: 1018 },
];

export const SECTION_PREFIXES = ["/company/", "/accounting/", "/inventory/", "/commercial/", "/reports/"] as const;
const COMMAND_ORDER_MIN = 1000;
const slug = (path: string) => path.slice(1).replace(/\//g, "-");

export class ScreenRegistrationError extends Error {
  constructor(message: string) { super(message); this.name = "ScreenRegistrationError"; }
}

/** Validates a set of entries against the paths already in the route table and the catalogs; throws on the first mistake so a bad registration can never ship. */
export function validateScreens(screens: readonly RegisteredScreen[], existingPaths: ReadonlySet<string>, catalogs: { ar: Readonly<Record<string, string>>; en: Readonly<Record<string, string>> }): void {
  const paths = new Set<string>(); const orders = new Set<number>(); const reports = new Set<string>();
  for (const s of screens) {
    const bad = (m: string) => new ScreenRegistrationError(`${s.path}: ${m}`);
    if (!/^\/[a-z0-9/-]+$/.test(s.path) || s.path.includes("//") || s.path.endsWith("/") || !SECTION_PREFIXES.some((p) => s.path.startsWith(p))) throw bad("path must be a plain route under a shell section");
    if (paths.has(s.path) || existingPaths.has(s.path)) throw bad("path is already registered");
    paths.add(s.path);
    const a = s.access;
    const rules = [a.permission !== undefined, a.anyOf !== undefined, a.anyScope !== undefined, a.centralAdmin === true].filter(Boolean).length;
    if (rules !== 1) throw bad("exactly one access rule is required");
    if (!Number.isInteger(s.commandOrder) || s.commandOrder < COMMAND_ORDER_MIN) throw bad(`commandOrder must be an integer >= ${COMMAND_ORDER_MIN}`);
    if (orders.has(s.commandOrder)) throw bad("commandOrder is already used");
    orders.add(s.commandOrder);
    for (const lang of ["ar", "en"] as const) if (!catalogs[lang][s.labelKey]?.trim()) throw bad(`label key "${s.labelKey}" is missing in ${lang}`);
    if (s.launcher) {
      if (!/^[a-z0-9-]+$/.test(s.launcher.reportId) || reports.has(s.launcher.reportId)) throw bad("launcher report id is invalid or duplicated");
      reports.add(s.launcher.reportId);
    }
  }
}

export function registeredRoutes(screens: readonly RegisteredScreen[] = REGISTERED_SCREENS): RegisteredRoute[] {
  return screens.map((s) => ({
    path: s.path, element: s.element,
    ...(s.width ? { width: s.width } : {}), ...(s.access.permission ? { permission: s.access.permission } : {}),
    ...(s.access.anyOf ? { anyOf: [...s.access.anyOf] } : {}), ...(s.access.anyScope ? { anyScope: s.access.anyScope } : {}),
    ...(s.access.centralAdmin ? { centralAdmin: true } : {}),
  }));
}

/** The same gate as the route gate of App.tsx: every present condition must hold. */
export function screenAllowed(access: CommandAccess, auth: AccessProbe): boolean {
  if (access.permission && !auth.can(access.permission)) return false;
  if (access.anyOf && !access.anyOf.some((p) => auth.can(p))) return false;
  if (access.anyScope && !auth.canAny(access.anyScope)) return false;
  if (access.centralAdmin && !auth.user?.isIdentityAdministrator) return false;
  return true;
}

export function registeredMenuItems(group: MenuGroup, auth: AccessProbe, t: (key: string) => string, screens: readonly RegisteredScreen[] = REGISTERED_SCREENS): MenuItem[] {
  return screens.filter((s) => s.menu === group && screenAllowed(s.access, auth)).map((s) => ({ id: s.path, label: t(s.labelKey) }));
}

export function registeredCommands(screens: readonly RegisteredScreen[] = REGISTERED_SCREENS): CommandDefinition[] {
  return screens.map((s) => ({ id: `go.${slug(s.path)}`, menu: "go", order: s.commandOrder, labelKey: s.labelKey, access: s.access, effect: { type: "navigate", path: s.path } }));
}

export function registeredLauncherMap(screens: readonly RegisteredScreen[] = REGISTERED_SCREENS): Record<string, string> {
  return Object.fromEntries(screens.filter((s) => s.launcher).map((s) => [s.launcher!.reportId, s.path]));
}
