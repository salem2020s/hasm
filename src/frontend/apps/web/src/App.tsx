import { createApiClient, type ApiClient, type SessionGate } from "@hasm/api-client";
import { AccountingIcon, ActionMenu, AppShell, CascadingMenu, MenuBar, CompanyIcon, HomeIcon, LanguageSwitcher, PurchasesIcon, ReportsIcon, SalesIcon, SettingsIcon, WarehouseIcon, isPreferenceSync, useI18n, usePreferenceStore, type MenuItem, contentLanguageOf, widthPolicyAttrs, type WidthPolicy } from "@hasm/ui";
import "@hasm/ui/src/tokens.css";
import { lazy, Suspense, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
// Official branding assets, used unmodified (see assets/branding/BRANDING.md).
import markUrl from "../../../../../assets/branding/hasm-mark.png";
import { AuthProvider, createSessionBridge, useAuth, type SessionBridge } from "./auth";
import { BackendChangeContext } from "./backendContext";
import { Banner, Loading } from "./components";
import { apiBaseUrl } from "./config";
import { isTauri } from "./platform";
import { PreferenceSync } from "./PreferenceSync";
import { ReauthDialog } from "./reauth";
import { StepUpHost, createStepUpBridge, type StepUpBridge } from "./stepUp";
import { SecurityPage } from "./pages/Security";
import { FlowModePolicyPage } from "./pages/FlowModePolicy";
import { NotesPage } from "./pages/Notes";
import { BranchesPage } from "./pages/Branches";
import { WarehousesPage } from "./pages/Warehouses";
import { CashAccountsPage } from "./pages/CashAccounts";
import { CashTransfersPage } from "./pages/CashTransfers";
import { CashVouchersPage } from "./pages/CashVouchers";
import { ChequesPage } from "./pages/chequesReceivables/Cheques";
import { ReceivablesPage } from "./pages/chequesReceivables/Receivables";
import { CashMovementPage } from "./pages/CashMovementReport";
import { ImportsPage } from "./pages/Imports";
import { FinancialStatementsPage } from "./pages/FinancialStatements";
import { StatementMappingPage } from "./pages/StatementMapping";
import { ReportCenterPage } from "./pages/ReportCenter";
import { InventoryItemsPage } from "./pages/InventoryItems";
import { InventoryGroupsPage } from "./pages/InventoryGroups";
import { InventoryUnitsPage } from "./pages/InventoryUnits";
import { CommercialDocumentsPage } from "./pages/CommercialDocuments";
import { StockDocumentsPage } from "./pages/StockDocuments";
import { InventoryAccountingPage } from "./pages/InventoryAccounting";
import { StockBalancesPage } from "./pages/StockBalances";
import { StocktakesPage } from "./pages/Stocktakes";
import { NegativeStockPage } from "./pages/NegativeStock";
import { PartiesPage } from "./pages/Parties";
import { PartyApprovalsPage } from "./pages/PartyApprovals";
import { FiscalYearsPage } from "./pages/FiscalYears";
import { ChartOfAccountsPage } from "./pages/ChartOfAccounts";
import { ApprovalPoliciesPage } from "./pages/ApprovalPolicies";
import { EnrolmentRequiredPage } from "./pages/EnrolmentRequired";
import { MfaPolicyPage } from "./pages/MfaPolicy";
import { CostCentersPage } from "./pages/CostCenters";
import { CostCenterPoliciesPage } from "./pages/CostCenterPolicies";
import { PricingPage } from "./pages/Pricing";
import { AttachmentRetentionPage } from "./pages/AttachmentRetention";
import { TaxesPage } from "./pages/Taxes";
import { PartyRolesPage } from "./pages/PartyRoles";
import { FiscalClosingPage } from "./pages/FiscalClosing";
import { ExchangeRatesPage } from "./pages/ExchangeRates";
import { JournalPage } from "./pages/Journal";
import { LedgerReportsPage } from "./pages/LedgerReports";
import { NumberingPage } from "./pages/Numbering";
import { CompanySelectPage } from "./pages/CompanySelect";
import { CurrenciesPage } from "./pages/Currencies";
import { HistoryPage } from "./pages/History";
import { HomePage } from "./pages/Home";
import { LoginPage } from "./pages/Login";
import { CompanyDetailsPage, DETAILS_PATH, GENERAL_PATH } from "./pages/CompanyDetails";
import { AppViewMenu } from "./AppViewMenu";
import { GoMenu } from "./GoMenu";
import { FileMenu } from "./FileMenu";
import { CommandPalette } from "./CommandPalette";
import { SCREEN_COMMANDS, screenViewPorts } from "./commands";
import { REGISTERED_SCREENS, registeredCommands, registeredMenuItems, registeredRoutes, validateScreens } from "./screenRegistry";
import { PinnedCommandsDialog } from "./PinnedCommandsDialog";
import { TOOLBAR_DEFAULTS, TOOLBAR_GLYPHS } from "./quickAccess/model";
import { usePins } from "./quickAccess/usePins";
import { catalog } from "./messages";
import { FILE_COMMANDS, PILOT_COMMANDS, commandContextFromAuth, createCommandRegistry, listCommands, type CommandResult } from "./commands";
import { LearningSettingsProvider } from "./learning/settings";
import { UserPreferencesDialog } from "./learning/UserPreferencesDialog";
import { TourProvider } from "./tours/TourContext";
import { HelpMenu } from "./tours/HelpMenu";
import { TourOffer } from "./tours/TourOffer";
import { FavoritesControl, type PageLabels } from "./favorites/Favorites";
import { DocumentRoute } from "./notifications/DocumentRoute";
import { LinkedDocumentUnavailable } from "./notifications/DocumentActivity";
import { CompanyDateFormat } from "./CompanyDateFormat";
import { CompanyIdentityText } from "./CompanyIdentity";
import { NotificationCenter } from "./notifications/NotificationCenter";
import { linkedDocument } from "./notifications/routes";
import { navigate, useRoute } from "./router";
import { UnsavedProvider, useUnsaved } from "./unsaved";
import "./app.css";
import "./visual/visual.css";

/** The Tauri window and the shared web app run THIS build; only the session transport differs (bearer in memory vs HttpOnly cookie). */
export { isTauri };

interface RouteDef { path: string; /** Central (cross-company) screen: identity administrators only; the server enforces it again. */ centralAdmin?: boolean; permission?: string; /** Allowed when ANY of these is held (each section inside still enforces its own permission). */ anyOf?: string[]; /** Allowed when ANY grant (even for a single branch) holds this permission; the server still decides per branch. */ anyScope?: string; /** Workspace width policy of the screen (RM-3, D-449); omitted = bounded (fail-safe). */ width?: WidthPolicy; element: ReactNode }

/** Former pages that now live inside the unified Company Details & Settings page (old bookmarks keep working). */
const REDIRECTS: Record<string, string> = { "/company/profile": "/company/details", "/company/settings": "/company/details/general" };

/**
 * DEVELOPMENT-ONLY design previews (Warehouses, Sales Invoices, gallery). Everything here sits behind the compile-time constant
 * import.meta.env.DEV, which is false in production builds, so the preview code, routes and menu entries are removed from the bundle entirely.
 */
const DevPreviews = import.meta.env.DEV ? {
  gallery: lazy(() => import("./previews/Gallery")),
  warehouses: lazy(() => import("./previews/Warehouses")),
  sales: lazy(() => import("./previews/SalesInvoices")),
} : null;

export const ROUTES: RouteDef[] = [
  { path: "/", width: "operational", element: <HomePage /> },
  { path: "/account/notes", width: "reading", element: <NotesPage /> },                          // the user's OWN private notes: every signed-in user, no company permission (the server scopes every note to its owner)
  { path: "/account/security", element: <SecurityPage /> },                      // the user's OWN security settings: every signed-in user, no company permission
  // Both paths render the same element type in the same place, so switching tabs keeps the page (and unsaved edits) mounted.
  { path: "/company/details", anyOf: ["company.profile.view", "company.settings.view"], element: <CompanyDetailsPage /> },
  { path: "/company/details/general", anyOf: ["company.profile.view", "company.settings.view"], element: <CompanyDetailsPage /> },
  { path: "/company/currencies", permission: "company.currencies.view", element: <CurrenciesPage /> },
  { path: "/company/branches", anyScope: "company.branches.view", width: "operational", element: <BranchesPage /> },
  { path: "/company/warehouses", anyScope: "company.warehouses.view", width: "operational", element: <WarehousesPage /> },
  { path: "/company/cash-accounts", anyScope: "company.cashaccounts.view", width: "operational", element: <CashAccountsPage /> },
  { path: "/company/fiscal-years", permission: "company.fiscalyears.view", element: <FiscalYearsPage /> },
  { path: "/company/accounts", permission: "company.accounts.view", width: "operational", element: <ChartOfAccountsPage /> },
  { path: "/company/numbering", permission: "company.numbering.view", element: <NumberingPage /> },
  { path: "/company/imports", permission: "company.imports.view", width: "operational", element: <ImportsPage /> },
  { path: "/company/exchange-rates", permission: "company.exchangerates.view", width: "operational", element: <ExchangeRatesPage /> },
  { path: "/company/cost-centers", permission: "company.costcenters.view", width: "operational", element: <CostCentersPage /> },
  { path: "/company/cost-center-policies", permission: "company.costcenterpolicies.view", element: <CostCenterPoliciesPage /> },
  { path: "/company/party-roles", anyOf: ["company.partyroles.view", "company.salesreps.view"], element: <PartyRolesPage /> },
  { path: "/company/taxes", permission: "company.tax.view", width: "operational", element: <TaxesPage /> },
  { path: "/company/pricing", permission: "company.pricing.view", width: "operational", element: <PricingPage /> },
  { path: "/company/attachment-retention", permission: "company.attachmentretention.view", element: <AttachmentRetentionPage /> },
  { path: "/company/fiscal-closing", permission: "company.fiscalclosing.view", element: <FiscalClosingPage /> },
  { path: "/company/approval-policies", permission: "company.approvalpolicies.view", element: <ApprovalPoliciesPage /> },
  { path: "/company/flow-mode", permission: "company.flowmode.view", element: <FlowModePolicyPage /> },
  { path: "/company/mfa-policy", permission: "access.mfapolicy.view", element: <MfaPolicyPage /> },
  { path: "/accounting/journal", anyScope: "company.journal.view", width: "operational", element: <JournalPage /> },
  { path: "/accounting/reports", anyScope: "company.ledgerreports.view", width: "operational", element: <LedgerReportsPage /> },
  { path: "/accounting/cash-vouchers", anyScope: "company.cashvouchers.view", width: "operational", element: <CashVouchersPage /> },
  { path: "/accounting/cheques", anyScope: "company.cheques.view", width: "operational", element: <ChequesPage /> },
  { path: "/accounting/receivables", anyScope: "company.receivables.view", width: "operational", element: <ReceivablesPage /> },
  // Phase 3.14 S5 (RR-4): the page also needs the ledger-report permission (it says so itself); the server authorizes both on every call.
  { path: "/accounting/cash-movement", anyScope: "company.cashaccounts.view", width: "operational", element: <CashMovementPage /> },
  { path: "/accounting/cash-transfers", anyScope: "company.cashtransfers.view", width: "operational", element: <CashTransfersPage /> },
  { path: "/accounting/report-center", anyScope: "company.ledgerreports.view", width: "operational", element: <ReportCenterPage /> },
  { path: "/inventory/accounting", permission: "company.inventoryaccounting.view", width: "operational", element: <InventoryAccountingPage /> },
  { path: "/inventory/stock-balances", anyScope: "company.stockbalance.view", width: "operational", element: <StockBalancesPage /> },
  { path: "/inventory/stock-documents", anyScope: "company.stockdocs.view", width: "operational", element: <StockDocumentsPage /> },
  { path: "/inventory/stocktakes", anyScope: "company.stocktake.view", width: "operational", element: <StocktakesPage /> },
  { path: "/inventory/negative-stock", anyScope: "company.stockdocs.view", width: "operational", element: <NegativeStockPage /> },
  { path: "/inventory/items", permission: "company.items.view", width: "operational", element: <InventoryItemsPage /> },
  { path: "/inventory/groups", anyOf: ["company.itemgroups.view", "company.items.view"], width: "operational", element: <InventoryGroupsPage /> },
  { path: "/inventory/units", anyOf: ["company.units.view", "company.items.view"], width: "operational", element: <InventoryUnitsPage /> },
  { path: "/commercial/documents", anyScope: "company.commercialdocs.view", width: "operational", element: <CommercialDocumentsPage /> },
  { path: "/accounting/statements", anyScope: "company.financialstatements.view", width: "operational", element: <FinancialStatementsPage /> },
  { path: "/accounting/statement-mapping", permission: "company.statementmapping.view", width: "operational", element: <StatementMappingPage /> },
  { path: "/company/history", permission: "company.config.view", width: "operational", element: <HistoryPage /> },
  { path: "/company/parties", permission: "company.parties.view", width: "operational", element: <PartiesPage /> },
  { path: "/admin/party-proposals", centralAdmin: true, width: "operational", element: <PartyApprovalsPage /> },
  ...registeredRoutes(),                                                                          // SP-3: screens registered in screenRegistry.tsx (Cloud-owned)
  ...(DevPreviews ? [
    { path: "/dev/preview", element: <Suspense fallback={<Loading />}><DevPreviews.gallery /></Suspense> },
    { path: "/dev/preview/warehouses", element: <Suspense fallback={<Loading />}><DevPreviews.warehouses /></Suspense> },
    { path: "/dev/preview/sales-invoices", element: <Suspense fallback={<Loading />}><DevPreviews.sales /></Suspense> },
  ] : []),
];

function Brand() {
  const { t } = useI18n();
  return (
    <div className="brand">
      {/* Decorative: the adjacent text carries the accessible name. Native 120x136 ratio is preserved. */}
      <img className="brand-mark" src={markUrl} alt="" width={120} height={136} />
      <span className="brand-name">{t("appName")}</span>
    </div>
  );
}

/** The shared command registry of the shell: the read-only pilot commands (R5-2a) and the File menu (R5-B2). Built once; validation of ids, labels and catalogs happens here at load. */
const APP_COMMANDS = createCommandRegistry([...PILOT_COMMANDS, ...FILE_COMMANDS, ...SCREEN_COMMANDS, ...registeredCommands()], catalog);
validateScreens(REGISTERED_SCREENS, new Set(ROUTES.filter((r) => !REGISTERED_SCREENS.some((x) => x.path === r.path)).map((r) => r.path)), catalog);

function Shell({ readAuth }: { readAuth: () => ReturnType<typeof useAuth> }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const route = useRoute();
  const { guard } = useUnsaved();
  // A Go entry that stopped being available between drawing the menu and choosing it opens nothing and says so (cleared on the next navigation).
  const [goRefused, setGoRefused] = useState<string | null>(null);
  useEffect(() => { setGoRefused(null); }, [route]);
  // A File command that was refused (stale, no longer permitted, locked) opens nothing and says why; cleared on the next navigation. Command context is read at call time through a ref.
  const [commandRefused, setCommandRefused] = useState<string | null>(null);
  const [paletteOpen, setPaletteOpen] = useState(false);
  const [pinsOpen, setPinsOpen] = useState(false);
  const [toolbarChoices, setToolbarChoices] = useState<{ id: string; label: string }[] | null>(null);
  const pinned = usePins();
  const pinsOpener = useRef<HTMLElement | null>(null);   // what opened the palette, so focus returns there after the pinned-commands dialog
  useEffect(() => { setCommandRefused(null); }, [route]);
  const latest = useRef({ auth, route });
  latest.current = { auth, route };
  const commandPorts = useMemo(() => ({ navigate, guard, view: { refresh: () => screenViewPorts().refresh?.(), create: () => screenViewPorts().create?.() } }), [guard]);
  const commandContext = () => commandContextFromAuth(readAuth(), { route: latest.current.route });
  const handleCommandResult = (r: CommandResult) => setCommandRefused(r.kind === "executed" ? null : "messageKey" in r ? r.messageKey : null);

  const menu: MenuItem[] = useMemo(() => {
    const company: MenuItem[] = [
      { id: "/company/details", label: t("nav.details"), permission: "company.profile.view|company.settings.view" },
      { id: "/company/currencies", label: t("nav.currencies"), permission: "company.currencies.view" },
      { id: "/company/branches", label: t("nav.branches"), permission: "company.branches.view", anyScope: true },
      { id: "/company/warehouses", label: t("nav.warehouse_mgmt"), permission: "company.warehouses.view", anyScope: true },
      { id: "/company/cash-accounts", label: t("nav.cash_accounts"), permission: "company.cashaccounts.view", anyScope: true },
      { id: "/company/fiscal-years", label: t("nav.fiscal"), permission: "company.fiscalyears.view" },
      { id: "/company/accounts", label: t("nav.accounts"), permission: "company.accounts.view" },
      { id: "/company/numbering", label: t("nav.numbering"), permission: "company.numbering.view" },
      { id: "/company/imports", label: t("nav.imports"), permission: "company.imports.view" },
      { id: "/company/exchange-rates", label: t("nav.exchange_rates"), permission: "company.exchangerates.view" },
      { id: "/company/cost-centers", label: t("nav.cost_centers"), permission: "company.costcenters.view" },
      { id: "/company/cost-center-policies", label: t("nav.cost_center_policies"), permission: "company.costcenterpolicies.view" },
      { id: "/company/party-roles", label: t("nav.party_roles"), permission: "company.partyroles.view|company.salesreps.view" },
      { id: "/company/taxes", label: t("nav.taxes"), permission: "company.tax.view" },
      { id: "/company/pricing", label: t("nav.pricing"), permission: "company.pricing.view" },
      { id: "/company/attachment-retention", label: t("nav.attachment_retention"), permission: "company.attachmentretention.view" },
      { id: "/company/fiscal-closing", label: t("nav.fiscal_closing"), permission: "company.fiscalclosing.view" },
      { id: "/company/approval-policies", label: t("nav.approval_policies"), permission: "company.approvalpolicies.view" },
      { id: "/company/flow-mode", label: t("nav.flow_mode"), permission: "company.flowmode.view" },
      { id: "/company/mfa-policy", label: t("nav.mfa_policy"), permission: "access.mfapolicy.view" },
      { id: "/company/parties", label: t("nav.parties"), permission: "company.parties.view" },
      { id: "/company/history", label: t("nav.history"), permission: "company.config.view" },
    ].filter((i) => i.permission.split("|").some((p) => auth.can(p) || (i.anyScope === true && auth.canAny(p)))).map(({ id, label }) => ({ id, label }));
    if (auth.user?.isIdentityAdministrator) company.push({ id: "/admin/party-proposals", label: t("nav.party_approvals") });
    company.push(...registeredMenuItems("company", auth, t));
    const accounting: MenuItem[] = [
      { id: "/accounting/journal", label: t("nav.journal"), permission: "company.journal.view" },
      { id: "/accounting/reports", label: t("nav.gl_reports"), permission: "company.ledgerreports.view" },
      { id: "/accounting/cash-vouchers", label: t("nav.cash_vouchers"), permission: "company.cashvouchers.view" },
      { id: "/accounting/cash-movement", label: t("nav.cash_movement"), permission: "company.cashaccounts.view" },
      { id: "/accounting/cash-transfers", label: t("nav.cash_transfers"), permission: "company.cashtransfers.view" },
      { id: "/accounting/cheques", label: t("nav.cheques"), permission: "company.cheques.view" },
      { id: "/accounting/receivables", label: t("nav.receivables"), permission: "company.receivables.view" },
      { id: "/accounting/report-center", label: t("nav.report_center"), permission: "company.ledgerreports.view", anyScope: true },
      { id: "/accounting/statements", label: t("nav.statements"), permission: "company.financialstatements.view", anyScope: true },
      { id: "/accounting/statement-mapping", label: t("nav.statement_mapping"), permission: "company.statementmapping.view" },
    ].filter((i) => auth.can(i.permission) || auth.canAny(i.permission)).map(({ id, label }) => ({ id, label }));
    accounting.push(...registeredMenuItems("accounting", auth, t));
    const inventory: MenuItem[] = [
      { id: "/inventory/items", label: t("nav.inventory_items"), permission: "company.items.view" },
      { id: "/inventory/groups", label: t("nav.inventory_groups"), permission: "company.itemgroups.view|company.items.view" },
      { id: "/inventory/units", label: t("nav.inventory_units"), permission: "company.units.view|company.items.view" },
    ].filter((i) => i.permission.split("|").some((p) => auth.can(p))).map(({ id, label }) => ({ id, label }));
    if (auth.can("company.inventoryaccounting.view")) inventory.push({ id: "/inventory/accounting", label: t("nav.inventory_accounting") });
    if (auth.canAny("company.stockdocs.view")) inventory.push({ id: "/inventory/stock-documents", label: t("nav.stock_documents") });
    if (auth.canAny("company.stockbalance.view")) inventory.push({ id: "/inventory/stock-balances", label: t("nav.stock_balances") });
    if (auth.canAny("company.stocktake.view")) inventory.push({ id: "/inventory/stocktakes", label: t("nav.stocktakes") });
    if (auth.canAny("company.stockdocs.view")) inventory.push({ id: "/inventory/negative-stock", label: t("nav.negative_stock") });
    inventory.push(...registeredMenuItems("inventory", auth, t));
    // Commercial documents (3.13 S6, D-079): shown to anyone who may view them in any scope; the screen itself reports "no document types activated" until the concrete types are activated (3.15/3.16).
    const commercial: MenuItem[] = auth.canAny("company.commercialdocs.view") || auth.can("company.commercialdocs.view") ? [{ id: "/commercial/documents", label: t("nav.commercial_documents") }] : [];
    commercial.push(...registeredMenuItems("commercial", auth, t));
    // Modules without an implemented business feature are shown disabled with a "Coming soon" badge: no route, no page, never navigable.
    const soon = (id: string, label: string, icon: MenuItem["icon"]): MenuItem => ({ id: `soon:${id}`, label, icon, disabled: true, badge: t("nav.coming_soon") });
    return [
      { id: "/", label: t("nav.home"), icon: <HomeIcon /> },
      ...(accounting.length ? [{ id: "accounting", label: t("nav.accounting"), icon: <AccountingIcon />, children: accounting } as MenuItem] : [soon("accounting", t("nav.accounting"), <AccountingIcon />)]),
      ...(inventory.length ? [{ id: "inventory", label: t("nav.inventory"), icon: <WarehouseIcon />, children: inventory } as MenuItem] : [soon("warehouses", t("nav.warehouses"), <WarehouseIcon />)]),
      ...(commercial.length ? [{ id: "commercial", label: t("nav.commercial"), icon: <SalesIcon />, children: commercial } as MenuItem] : []),
      soon("sales", t("nav.sales"), <SalesIcon />),
      soon("purchases", t("nav.purchases"), <PurchasesIcon />),
      soon("reports", t("nav.reports"), <ReportsIcon />),
      ...(company.length ? [{ id: "company", label: t("nav.company"), icon: <CompanyIcon />, children: company }] : []),
      soon("settings", t("nav.system_settings"), <SettingsIcon />),
      // Development builds only: design previews of future modules (not part of the product; absent from production builds).
      ...(import.meta.env.DEV ? [{
        id: "dev", label: contentLanguageOf(locale) === "ar" ? "معاينات التصميم (تطوير)" : "Design previews (DEV)", icon: <SettingsIcon />,
        children: [
          { id: "/dev/preview", label: contentLanguageOf(locale) === "ar" ? "معرض التصميم" : "Design gallery" },
          { id: "/dev/preview/warehouses", label: contentLanguageOf(locale) === "ar" ? "معاينة المستودعات" : "Warehouses preview" },
          { id: "/dev/preview/sales-invoices", label: contentLanguageOf(locale) === "ar" ? "معاينة فواتير المبيعات" : "Sales invoices preview" },
        ],
      } as MenuItem] : []),
    ];
  }, [t, auth, locale]);

  // The pages this user may open now (favorites and recents are shown only for these; W2-S4): the leaves of the permission-filtered menu.
  const pages: PageLabels = useMemo(() => {
    const m = new Map<string, string>();
    const walk = (items: MenuItem[]) => { for (const i of items) { if (i.children) walk(i.children); else if (!i.disabled && i.id.startsWith("/")) m.set(i.id, i.label); } };
    walk(menu);
    return m;
  }, [menu]);

  // Move focus to the new page content on navigation (keyboard and screen-reader users).
  // Exception: switching between the tabs of one screen (Company Details <-> General Settings) while a tab has focus keeps focus on that tab, so the
  // shared Tabs keyboard navigation (which focuses synchronously in the key event) is not pulled away by the route change.
  const previousRoute = useRef(route);
  useEffect(() => {
    const before = previousRoute.current;
    previousRoute.current = route;
    const sameScreenTabs = before !== route && [before, route].every((r) => r === DETAILS_PATH || r === GENERAL_PATH);
    if (sameScreenTabs && document.activeElement?.getAttribute("role") === "tab") return;
    document.getElementById("content")?.focus({ preventScroll: true });
  }, [route]);

  // Old Profile / Settings routes redirect (replace, so Back does not bounce) to the unified page.
  useEffect(() => { const to = REDIRECTS[route]; if (to) window.location.replace(`#${to}`); }, [route]);

  const linked = useMemo(() => linkedDocument(route), [route]);
  const pagePath = linked?.base ?? route;
  const def = ROUTES.find((r) => r.path === pagePath);
  // Protected navigation: a route is rendered only when the permission is held; the server enforces the same rule independently.
  const content = !def ? <Banner kind="error" testId="not-found">{t("error.not_found")}</Banner>
    : (def.permission && !auth.can(def.permission)) || (def.anyOf && !def.anyOf.some((p) => auth.can(p))) || (def.anyScope && !auth.canAny(def.anyScope)) || (def.centralAdmin && !auth.user?.isIdentityAdministrator) ? (linked ? <LinkedDocumentUnavailable base={linked.base} /> : <Banner kind="error" testId="forbidden">{t("error.forbidden")}</Banner>)
    : linked ? <DocumentRoute key={route} value={linked}>{def.element}</DocumentRoute> : def.element;

  return (
    <CompanyDateFormat>
    <LearningSettingsProvider>
    <TourProvider>
    <AppShell
      brand={<Brand />}
      nav={<CascadingMenu orientation="vertical" items={menu} label={t("nav.main")} currentId={route.startsWith("/company/details") ? "/company/details" : pagePath} onSelect={(i) => navigate(i.id)} />}
      header={
        <div className="header-tools">
          {/* <bdi> isolates the company name so its own text direction is never reordered by the page direction. */}
          {/* QA-014 / QA-005: the active company (or its state text) with the bell and unread count of THAT company beside it. */}
          <div className="company-identity"><CompanyIdentityText testId="company-name" />{auth.companyId && !auth.locked && <NotificationCenter key={auth.companyId} companyId={auth.companyId} />}</div>
          <button type="button" className="ghost" onClick={() => guard(() => void auth.changeCompany())}>{t("nav.change_company")}</button>
          <FavoritesControl route={route} pages={pages} onOpen={navigate} />
          {/* Application menu bar (R5-1b): View, Go (five read-only destinations) and Help, the existing menus hosted in one group; no command changes. */}
          <MenuBar label={t("view.menu_bar")}>
            <FileMenu registry={APP_COMMANDS} readContext={commandContext} ports={commandPorts}
              onResult={handleCommandResult} />
            <AppViewMenu onFindCommands={() => setPaletteOpen(true)} quickAccess={{ registry: APP_COMMANDS, pins: pinned.pins,
              toolbarIds: pinned.toolbarIds, readContext: commandContext, ports: commandPorts, onResult: handleCommandResult,
              onCustomize: (from, choices) => {
                pinsOpener.current = from;
                setToolbarChoices(choices.map(({ id, label }) => ({ id, label })));
              } }}>
              <GoMenu route={route} pages={pages} onOpen={navigate} onUnavailable={setGoRefused} />
              <HelpMenu />
            </AppViewMenu>
          </MenuBar>
          <LanguageSwitcher />
          {/* One user group (R5-1a): the name opens personal notes, account security and sign out. Same routes, same guards as the separate buttons it replaced; language stays one step away. */}
          <ActionMenu testId="user-menu" label={<span className="user-name">{auth.user?.displayName}</span>} ariaLabel={t("nav.account_menu", { name: auth.user?.displayName ?? "" })} items={[
            { id: "notes", label: t("nav.notes"), testId: "nav-notes", current: route === "/account/notes", onSelect: () => navigate("/account/notes") },
            { id: "security", label: t("nav.security"), testId: "nav-security", current: route === "/account/security", onSelect: () => navigate("/account/security") },
            { id: "logout", label: t("nav.logout"), testId: "nav-logout", onSelect: () => guard(() => void auth.logout()) },
          ]} />
        </div>
      }
    >
      <main id="content" className="content" {...widthPolicyAttrs(def?.width)} tabIndex={-1}><TourOffer />{goRefused && <Banner kind="error" testId="go-unavailable">{t("go.unavailable")}</Banner>}{commandRefused && <Banner kind="error" testId="command-refused">{t(commandRefused)}</Banner>}{content}</main>
    </AppShell>
    <UserPreferencesDialog />
    <CommandPalette open={paletteOpen} onClose={() => setPaletteOpen(false)} pins={pinned.pins} onCustomize={(from) => { pinsOpener.current = from; setPinsOpen(true); }} registry={APP_COMMANDS} readContext={commandContext} ports={commandPorts}
      onResult={handleCommandResult} />
    {toolbarChoices && <PinnedCommandsDialog toolbar candidates={toolbarChoices}
      initial={pinned.toolbarIds ?? [...TOOLBAR_DEFAULTS]} known={new Set(Object.keys(TOOLBAR_GLYPHS))}
      onSave={(ids) => { pinned.saveToolbar(ids); setToolbarChoices(null); }} onReset={() => { pinned.resetToolbar(); setToolbarChoices(null); }}
      onCancel={() => setToolbarChoices(null)} returnFocus={() => pinsOpener.current} />}
    {pinsOpen && <PinnedCommandsDialog candidates={listCommands(APP_COMMANDS, commandContextFromAuth(readAuth(), { route })).filter((c) => c.available).map((c) => ({ id: c.id, label: t(c.labelKey) }))} initial={pinned.pins} known={new Set(APP_COMMANDS.commands.map((c) => c.id))}
      onSave={(ids) => { pinned.save(ids); setPinsOpen(false); }} onReset={() => { pinned.reset(); setPinsOpen(false); }} onCancel={() => setPinsOpen(false)}
      returnFocus={() => (pinsOpener.current?.isConnected ? pinsOpener.current : document.querySelector<HTMLElement>("[data-testid='view-menu-button']"))} />}
    </TourProvider>
    </LearningSettingsProvider>
    </CompanyDateFormat>
  );
}

/** Decorative background (aria-hidden, static inline SVG, no images/animation): soft turquoise waves, a thin gold curve and fine white / light-gray arcs on a mint field. Mirrored in RTL by CSS. */
function AuthDecor() {
  return (
    <svg className="auth-deco" viewBox="0 0 1200 800" preserveAspectRatio="xMidYMid slice" aria-hidden="true" focusable="false">
      <defs>
        <linearGradient id="auth-wave-a" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stopColor="#14b8a6" stopOpacity="0.38" /><stop offset="0.55" stopColor="#14b8a6" stopOpacity="0.14" /><stop offset="1" stopColor="#14b8a6" stopOpacity="0.4" /></linearGradient>
        <linearGradient id="auth-wave-b" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stopColor="#14b8a6" stopOpacity="0.5" /><stop offset="0.5" stopColor="#14b8a6" stopOpacity="0.22" /><stop offset="1" stopColor="#0f766e" stopOpacity="0.75" /></linearGradient>
      </defs>
      <g fill="none" strokeWidth="1.2">
        <circle cx="60" cy="40" r="250" stroke="#fff" strokeOpacity="0.85" />
        <circle cx="60" cy="40" r="320" stroke="#fff" strokeOpacity="0.6" />
        <circle cx="60" cy="40" r="390" stroke="#fff" strokeOpacity="0.4" />
        <circle cx="1170" cy="30" r="230" stroke="#b6c0c9" strokeOpacity="0.45" />
        <circle cx="1170" cy="30" r="300" stroke="#b6c0c9" strokeOpacity="0.3" />
      </g>
      <path d="M-60 520 C 180 470, 330 640, 600 690 S 1020 560, 1300 560 L1300 900 L-60 900 Z" fill="url(#auth-wave-a)" />
      <path d="M-60 650 C 220 600, 420 780, 720 760 S 1100 650, 1300 700 L1300 900 L-60 900 Z" fill="url(#auth-wave-b)" />
      <path d="M760 900 C 900 820, 1080 800, 1300 770 L1300 900 Z" fill="#0f766e" fillOpacity="0.85" />
      <g fill="none" strokeLinecap="round">
        <path d="M-60 600 C 200 590, 420 790, 700 790 S 1060 560, 1300 560" stroke="#f59e0b" strokeWidth="2.4" />
        <path d="M-60 690 C 180 660, 300 700, 480 720" stroke="#fff" strokeOpacity="0.8" strokeWidth="1.4" />
        <path d="M820 640 C 980 600, 1120 560, 1300 540" stroke="#fff" strokeOpacity="0.8" strokeWidth="1.4" />
        <path d="M-60 560 C 160 540, 340 600, 520 650" stroke="#b6c0c9" strokeOpacity="0.5" strokeWidth="1.2" />
      </g>
    </svg>
  );
}

/** Pre-sign-in layout (login, company selection): centred card on the brand backdrop, language switch always reachable. */
export function AuthLayout({ children, language = true }: { children: ReactNode; language?: boolean }) {
  const { t } = useI18n();
  const server = useContext(BackendChangeContext);
  return (
    <div className="auth-page">
      <AuthDecor />
      {language && <div className="auth-lang"><LanguageSwitcher /></div>}
      <main className="auth-card">
        <div className="auth-brand"><Brand /></div>
        {children}
        {server && <p className="hint"><bdi dir="ltr">{server.current}</bdi> <button type="button" className="link" data-testid="change-server" onClick={server.change}>{t("backend.change")}</button></p>}
      </main>
    </div>
  );
}

function Gate({ settledFor }: { settledFor: string | null }) {
  const { t } = useI18n();
  const auth = useAuth();
  // The live session for command re-checks (R5-2b, PR 469 F3): this ref lives in the Gate, which outlives the epoch-keyed Shell, so a deferred command decision can never read the
  // last snapshot of a Shell instance that has been replaced.
  const liveAuth = useRef(auth);
  liveAuth.current = auth;
  const readAuth = useCallback(() => liveAuth.current, []);
  const prefs = usePreferenceStore();
  // The signed-in shell is shown once the user's preferences (language, layout) are applied, so nothing changes under the user's hands right after sign-in. Bounded (PreferenceSync).
  const waitingForPreferences = isPreferenceSync(prefs) && auth.phase === "ready" && !auth.locked && !!auth.user && settledFor !== auth.user.id;
  if (waitingForPreferences) return <AuthLayout language={false}><Loading /></AuthLayout>;
  if (auth.phase === "loading") return <AuthLayout language={false}><Loading /></AuthLayout>;
  if (auth.phase === "unreachable") {
    return (
      <AuthLayout>
        <Banner kind="error" testId="unreachable">{t("error.unreachable")}</Banner>
        <button type="button" className="primary block" onClick={() => window.location.reload()}>{t("retry")}</button>
      </AuthLayout>
    );
  }
  if (auth.phase === "anonymous" || auth.phase === "mfa") return <AuthLayout><LoginPage /></AuthLayout>;
  if (auth.phase === "needCompany") return <AuthLayout><CompanySelectPage /></AuthLayout>;
  if (auth.phase === "needEnrolment") return <AuthLayout><EnrolmentRequiredPage /></AuthLayout>;
  // D-236: when the session ends with unsaved input the shell stays MOUNTED (its state is the preserved input, in memory only) but is taken away from whoever sits at
  // the screen: `hidden` (not rendered, not printed), `inert` (no focus, no pointer, no keyboard, no clipboard or drag events) and `aria-hidden` (not in the
  // accessibility tree). The sign-in-again dialog is then the only content. `shellEpoch` makes a later shell a NEW instance, never this one.
  return (
    <>
      <div className="shell-root" data-testid="shell-root" hidden={auth.locked} inert={auth.locked} aria-hidden={auth.locked || undefined}><Shell key={auth.shellEpoch} readAuth={readAuth} /></div>
      {auth.locked && <ReauthDialog frame={(children) => <AuthLayout>{children}</AuthLayout>} />}
    </>
  );
}

/** The skip link targets the shell's content, so it does not exist while the shell is locked away (D-236). */
function SkipLink() {
  const { t } = useI18n();
  const auth = useAuth();
  if (auth.locked) return null;
  return <a className="skip-link" href="#content" onClick={(e) => { e.preventDefault(); document.getElementById("content")?.focus(); }}>{t("skip_to_content")}</a>;
}

export function App({ client, bridge, stepUpBridge, gate }: { client?: ApiClient; bridge?: SessionBridge; stepUpBridge?: StepUpBridge; /** Tests only: observe the session gate. */ gate?: SessionGate }) {
  const [settledFor, setSettledFor] = useState<string | null>(null);
  const own = useMemo(() => {
    const step = stepUpBridge ?? createStepUpBridge();
    if (client) return { api: client, bridge, step };
    const b = createSessionBridge();
    return { api: createApiClient(apiBaseUrl, undefined, { client: isTauri() ? "desktop" : "web", onUnauthenticated: b.fire, onEnrolmentRequired: b.fireEnrolment, requestScope: b.scope, stepUp: step.request }), bridge: b, step };
  }, [client, bridge, stepUpBridge]);
  return (
    <AuthProvider api={own.api} bridge={own.bridge} gate={gate}>
      <SkipLink />
      <PreferenceSync onSettled={setSettledFor} />
      <UnsavedProvider><Gate settledFor={settledFor} /></UnsavedProvider>
      <StepUpHost bridge={own.step} />
    </AuthProvider>
  );
}
