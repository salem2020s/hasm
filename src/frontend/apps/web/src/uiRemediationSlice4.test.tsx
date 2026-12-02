import { render, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider } from "@hasm/ui";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ErrorState, useLoadRetry } from "./components";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn, USER } from "./test-utils";

const A = (k: string) => catalog.ar[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

/** F-004 rollout (slice 4): every list/detail page that showed a bare load-error banner now shows the shared ErrorState.
 *  Per page: route, the permission that opens it, the API call its loader makes first (made to fail with a 500), and the page title key. */
const PAGES: [name: string, hash: string, permission: string, method: string, titleKey: string][] = [
  // company setup
  ["currencies", "#/company/currencies", "company.currencies.view", "getCurrencies", "currencies.title"],
  ["branches", "#/company/branches", "company.branches.view", "listBranches", "branches.title"],
  ["warehouses", "#/company/warehouses", "company.warehouses.view", "listWarehouses", "warehouses.title"],
  ["cash accounts", "#/company/cash-accounts", "company.cashaccounts.view", "listCashAccounts", "cash.title"],
  ["fiscal years", "#/company/fiscal-years", "company.fiscalyears.view", "listFiscalYears", "fiscal.title"],
  ["numbering", "#/company/numbering", "company.numbering.view", "getNumbering", "numbering.title"],
  ["imports", "#/company/imports", "company.imports.view", "importAdapters", "imp.title"],
  ["exchange rates", "#/company/exchange-rates", "company.exchangerates.view", "getExchangeRates", "fx.title"],
  ["cost centers", "#/company/cost-centers", "company.costcenters.view", "listCostCenters", "cc.title"],
  ["cost-center policies", "#/company/cost-center-policies", "company.costcenterpolicies.view", "listRequiredCostCenterAccounts", "ccp.title"],
  ["approval policies", "#/company/approval-policies", "company.approvalpolicies.view", "listApprovalPolicies", "pol.title"],
  ["history", "#/company/history", "company.config.view", "getHistory", "history.title"],
  ["fiscal closing", "#/company/fiscal-closing", "company.fiscalclosing.view", "getClosingSettings", "fyc.title"],
  ["attachment retention", "#/company/attachment-retention", "company.attachmentretention.view", "getRetentionCapabilities", "ret.title"],
  // parties, tax, pricing
  ["parties", "#/company/parties", "company.parties.view", "getPartyCapabilities", "pty.title"],
  ["party roles", "#/company/party-roles", "company.partyroles.view", "listPartyRoles", "pr.title"],
  ["taxes", "#/company/taxes", "company.tax.view", "listTaxes", "tax.title"],
  ["pricing", "#/company/pricing", "company.pricing.view", "getPricingPolicy", "pricing.title"],
  // accounting
  ["journal", "#/accounting/journal", "company.journal.view", "listJournal", "jrn.title"],
  ["cash vouchers", "#/accounting/cash-vouchers", "company.cashvouchers.view", "listCashVouchers", "cashv.title"],
  ["cash transfers", "#/accounting/cash-transfers", "company.cashtransfers.view", "listCashTransfers", "cashx.title"],
  ["report center", "#/accounting/report-center", "company.ledgerreports.view", "getReportDefinitions", "rc.title"],
  ["statement mapping", "#/accounting/statement-mapping", "company.statementmapping.view", "getStatementMapping", "sm.title"],
  // inventory and commercial
  ["stock balances", "#/inventory/stock-balances", "company.stockbalance.view", "listStockBalanceWarehouses", "stockbal.title"],
  ["stock documents", "#/inventory/stock-documents", "company.stockdocs.view", "getStockDocumentCapabilities", "stock.title"],
  ["stocktakes", "#/inventory/stocktakes", "company.stocktake.view", "getStocktakeCapabilities", "stk.title"],
  ["inventory items", "#/inventory/items", "company.items.view", "getInventoryCapabilities", "inv.items.title"],
  ["inventory groups", "#/inventory/groups", "company.itemgroups.view", "listInventoryGroups", "inv.groups.title"],
  ["inventory units", "#/inventory/units", "company.units.view", "listInventoryUnits", "inv.units.title"],
  ["commercial documents", "#/commercial/documents", "company.commercialdocs.view", "listCommercialDocumentTypes", "commdoc.title"],
];

describe("F-004 rollout: shared ErrorState on the remaining list pages (slice 4)", () => {
  it.each(PAGES)("%s: a failed load keeps the page title, explains the failure and Retry reloads", async (_name, hash, permission, method, titleKey) => {
    const failing = vi.fn().mockRejectedValue(apiError(500, "internal_error"));
    renderApp(signedIn({ [method]: failing }, [...ALL_PERMISSIONS, permission]));
    await go(hash);
    const retryButton = await screen.findByTestId("error-retry");
    const state = retryButton.closest("section")!;
    expect(within(state).getByRole("heading", { level: 1, name: A(titleKey) })).toBeInTheDocument();
    expect(within(state).getByText(A("error.load_failed"))).toBeInTheDocument();
    expect(within(state).getByRole("alert")).toBeInTheDocument();
    expect(within(state).getByRole("button", { name: A("retry") })).toBe(retryButton);
    const before = failing.mock.calls.length;
    await userEvent.click(retryButton);
    await waitFor(() => expect(failing.mock.calls.length).toBeGreaterThan(before));   // Retry reloads
    await waitFor(() => expect(screen.getByTestId("error-retry")).toHaveAttribute("aria-busy", "false"));
    expect(screen.getByRole("heading", { level: 1, name: A(titleKey) })).toBeInTheDocument();
  });

  it("party proposals (identity administrator): a failed load shows the ErrorState and Retry reloads", async () => {
    const failing = vi.fn().mockRejectedValue(apiError(500, "internal_error"));
    const client = signedIn({ listPartyProposals: failing, status: vi.fn().mockResolvedValue({ authenticated: true, user: { ...USER, isIdentityAdministrator: true } }) });
    renderApp(client);
    await go("#/admin/party-proposals");
    const retryButton = await screen.findByTestId("error-retry");
    expect(within(retryButton.closest("section")!).getByRole("heading", { level: 1, name: A("ppa.title") })).toBeInTheDocument();
    const before = failing.mock.calls.length;
    await userEvent.click(retryButton);
    await waitFor(() => expect(failing.mock.calls.length).toBeGreaterThan(before));
  });

  it("a page that is not allowed to load keeps the existing behaviour (no ErrorState for a forbidden role page)", async () => {
    renderApp(signedIn({}, ALL_PERMISSIONS));
    await go("#/admin/party-proposals");
    expect(screen.queryByTestId("error-retry")).toBeNull();
    expect(await screen.findByTestId("forbidden")).toBeInTheDocument();
  });

  /** The shared hook: busy while the reload runs, then, once the page is ready, focus moves to the page heading (the Retry button is gone). */
  function Harness({ load }: { load: () => Promise<void> }) {
    const [ok, setOk] = useState(false);
    const [error, setError] = useState<string | null>("load failed");
    const reload = async () => { await load(); setOk(true); setError(null); };
    const retry = useLoadRetry(reload, ok && !error);
    if (error) return <ErrorState title="Harness page" message={error} testId="h-error" {...retry} />;
    return <h1 id="page-title">Harness page</h1>;
  }

  it("useLoadRetry: after a successful Retry focus moves to the page heading", async () => {
    render(<I18nProvider catalog={catalog}><Harness load={() => Promise.resolve()} /></I18nProvider>);
    await userEvent.click(screen.getByTestId("error-retry"));
    await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: "Harness page" })).toHaveFocus());
    expect(screen.queryByTestId("h-error")).toBeNull();
  });

  it("useLoadRetry: the button is busy while the reload runs and extra clicks do not reload twice", async () => {
    let release!: () => void;
    const load = vi.fn(() => new Promise<void>((resolve) => { release = resolve; }));
    render(<I18nProvider catalog={catalog}><Harness load={load} /></I18nProvider>);
    const button = screen.getByTestId("error-retry");
    await userEvent.click(button);
    await waitFor(() => expect(button).toHaveAttribute("aria-busy", "true"));
    await userEvent.click(button);
    expect(load).toHaveBeenCalledTimes(1);
    release();
    await waitFor(() => expect(screen.queryByTestId("h-error")).toBeNull());
  });
});
