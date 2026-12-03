import { act, render, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider } from "@hasm/ui";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ErrorState, useLoadRetry } from "./components";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, fakeClient, renderApp, signedIn, USER } from "./test-utils";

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
  ["inventory accounting", "#/inventory/accounting", "company.inventoryaccounting.view", "getInventoryAccounting", "invacc.title"],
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

  it("a successful Retry recovers the page (Branches: error, Retry, the page and its heading, focus on the heading)", async () => {
    const ok = await (fakeClient().listBranches as () => Promise<unknown>)();
    const list = vi.fn().mockRejectedValueOnce(apiError(500, "internal_error")).mockResolvedValue(ok);
    renderApp(signedIn({ listBranches: list }, [...ALL_PERMISSIONS, "company.branches.view"]));
    await go("#/company/branches");
    await userEvent.click(await screen.findByTestId("error-retry"));
    await waitFor(() => expect(screen.queryByTestId("error-retry")).toBeNull());
    await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: A("branches.title") })).toHaveFocus());
    expect(list).toHaveBeenCalledTimes(2);
  });

  it("useLoadRetry: a repeated failure re-creates the alert text (so it is announced again)", async () => {
    function Again() {
      const retry = useLoadRetry(() => Promise.resolve(), false);
      return <ErrorState title="Page" message="still failing" testId="again" {...retry} />;
    }
    render(<I18nProvider catalog={catalog}><Again /></I18nProvider>);
    const first = screen.getByTestId("again").querySelector(".error-state-text")!;
    await userEvent.click(screen.getByTestId("error-retry"));
    await waitFor(() => expect(screen.getByTestId("error-retry")).toHaveAttribute("aria-busy", "false"));
    expect(screen.getByTestId("again").querySelector(".error-state-text")).not.toBe(first);
  });
});

/** Pages that load references (capabilities, warehouses, types) separately from their list: neither loader may hide the other's failure (review PR 380: M1, L1). */
const late = <T,>(value: T, ms = 150) => new Promise<T>((resolve) => setTimeout(() => resolve(value), ms));
const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));
const TWO: { name: string; hash: string; permission: string; titleKey: string; refs: Record<string, () => Promise<unknown>>; list: string; listOk: unknown }[] = [
  { name: "parties", hash: "#/company/parties", permission: "company.parties.view", titleKey: "pty.title", refs: { getPartyCapabilities: () => late({}) }, list: "listParties", listOk: { parties: [], total: 0 } },
  { name: "stock documents", hash: "#/inventory/stock-documents", permission: "company.stockdocs.view", titleKey: "stock.title", refs: { getStockDocumentCapabilities: () => late({}), listStockWarehouses: () => late({ warehouses: [] }) }, list: "listStockDocuments", listOk: { documents: [], total: 0 } },
  { name: "stocktakes", hash: "#/inventory/stocktakes", permission: "company.stocktake.view", titleKey: "stk.title", refs: { getStocktakeCapabilities: () => late({}), listStocktakeWarehouses: () => late({ warehouses: [] }) }, list: "listStocktakes", listOk: { stocktakes: [], total: 0 } },
  { name: "inventory items", hash: "#/inventory/items", permission: "company.items.view", titleKey: "inv.items.title", refs: { getInventoryCapabilities: () => late({}), listInventoryGroups: () => late({ groups: [] }), listInventoryUnits: () => late({ units: [] }) }, list: "listInventoryItems", listOk: { items: [], total: 0 } },
  { name: "commercial documents", hash: "#/commercial/documents", permission: "company.commercialdocs.view", titleKey: "commdoc.title", refs: { listCommercialDocumentTypes: () => late([]) }, list: "listCommercialDocuments", listOk: { documents: [], total: 0 } },
];
describe("F-004 rollout: reference loaders and list loaders keep separate errors", () => {
  it.each(TWO)("$name: the list fails fast and the references succeed late: the ErrorState stays", async ({ hash, permission, titleKey, refs, list }) => {
    const overrides: Record<string, unknown> = { [list]: vi.fn().mockRejectedValue(apiError(500, "internal_error")) };
    for (const [m, fn] of Object.entries(refs)) overrides[m] = vi.fn(fn);
    renderApp(signedIn(overrides, [...ALL_PERMISSIONS, permission]));
    await go(hash);
    await screen.findByTestId("error-retry");
    await act(async () => { await wait(500); });                     // the late reference success arrives
    expect(screen.getByTestId("error-retry")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: A(titleKey) })).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("error-retry"));         // Retry with the same timing
    await act(async () => { await wait(500); });
    expect(screen.getByTestId("error-retry")).toBeInTheDocument();
  });

  it.each(TWO)("$name: only the reference load fails (the list works): an ErrorState with Retry appears and stays", async ({ hash, permission, titleKey, refs, list, listOk }) => {
    const overrides: Record<string, unknown> = { [list]: vi.fn().mockResolvedValue(listOk) };
    Object.keys(refs).forEach((m, i) => { overrides[m] = i === 0 ? vi.fn().mockRejectedValue(apiError(500, "internal_error")) : vi.fn(refs[m]); });
    renderApp(signedIn(overrides, [...ALL_PERMISSIONS, permission]));
    await go(hash);
    await screen.findByTestId("error-retry");
    await act(async () => { await wait(600); });                     // the list answers (after its debounce) and must not hide the reference failure
    const state = screen.getByTestId("error-retry").closest("section")!;
    expect(within(state).getByRole("heading", { level: 1, name: A(titleKey) })).toBeInTheDocument();
    expect(within(state).getByRole("alert")).toBeInTheDocument();
  });
});
