import type { FiscalYear, ReconciliationResponse, ReportDefinitionInfo, TrialBalanceResponse } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { PreferenceStore } from "@hasm/ui";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn } from "./test-utils";

const A = (k: string) => catalog.ar[k]!;
const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
const lbl = (k: string) => new RegExp(`^${esc(A(k))}\\s*\\*?$`);
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

/** (fixtures reused from reportsPeriod.test.tsx) Ledger reports (Phase 3.3 S2): fiscal selectors, comparison, depth and sort, column choice, export formats, reconciliation and the journal drill-down in the shared Web/Desktop screen. */
const year = (id: string, name: string, start: string, end: string): FiscalYear => ({
  id, name, startDate: start, endDate: end, periodType: "monthly", timeZone: "UTC", closed: false, closedAtUtc: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z",
  periods: [{ id: `${id}-p1`, yearId: id, number: 1, startDate: start, endDate: end, status: "open", statusChangedAtUtc: null, revision: 1 }],
});
const tb = (withCmp: boolean, unavailable: string | null = null): TrialBalanceResponse => ({
  from: "2026-01-01", to: "2026-12-31", baseCurrency: "JOD", balanced: true, sort: "code", maxLevel: null,
  period: { current: { from: "2026-01-01", to: "2026-12-31", fiscalYearId: "y26", fiscalPeriodId: null, label: "FY2026" }, comparative: withCmp ? { from: "2025-01-01", to: "2025-12-31", fiscalYearId: "y25", fiscalPeriodId: null, label: "FY2025" } : null, comparativeUnavailable: unavailable },
  totals: { opening: "0.0000", debit: "300.0000", credit: "300.0000", closing: "0.0000" }, comparativeTotals: withCmp ? { opening: "0.0000", debit: "10.0000", credit: "10.0000", closing: "0.0000" } : null,
  rows: [{ accountId: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: null, level: 0, isGroup: false, opening: "0.0000", debit: "300.0000", credit: "0.0000", closing: "300.0000",
    comparative: withCmp ? { opening: "0.0000", debit: "10.0000", credit: "0.0000", closing: "10.0000" } : null, change: withCmp ? "290.0000" : null }],
});
const gl = { from: "2026-01-01", to: "2026-12-31", baseCurrency: "JOD", accountId: "a1", includesDescendants: false, opening: "0.0000", totalDebit: "300.0000", totalCredit: "0.0000", closing: "300.0000", totalLines: 1, offset: 0,
  lines: [{ entryId: "j1", number: "JV-2026-000001", entryDate: "2026-03-10", entryType: "normal", entryDescription: "Rent", lineDescription: null, accountId: "a1", currency: "JOD", debit: "300.0000", credit: "0.0000", rate: "1.0000000000", rateId: null, baseDebit: "300.0000", baseCredit: "0.0000", branchId: "b1", isRounding: false, runningBalance: "300.0000" }] };
const def = (id: string, formats: string[]): ReportDefinitionInfo => ({ id, titleAr: id, titleEn: id, canExport: true, formats, supportsComparison: id === "trial-balance", supportsGrouping: true, parameters: [], columns: [] });
const rec = (ok: boolean): ReconciliationResponse => ({ from: "2026-01-01", to: "2026-12-31", baseCurrency: "JOD", allPassed: ok, checks: [
  { code: "trial_balance_balances", status: "passed", differences: 0, samples: [] },
  { code: "ledger_matches_trial_balance", status: ok ? "passed" : "failed", differences: ok ? 0 : 1, samples: ok ? [] : [{ accountId: "a1", code: "1101", item: "closing", expected: "300.0000", actual: "301.0000" }] },
  { code: "group_roll_up", status: "passed", differences: 0, samples: [] }, { code: "opening_equals_previous_closing", status: "not_applicable", differences: 0, samples: [] }] });

const perms = [...ALL_PERMISSIONS, "company.accounts.view", "company.ledgerreports.view", "company.ledgerreports.export", "company.journal.view"];
const render = (extra: Record<string, unknown> = {}, permissions = perms, preferences?: PreferenceStore) => {
  const client = signedIn({
    listAccounts: vi.fn().mockResolvedValue({ accounts: [{ id: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", isGroup: false }], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listCostCenters: vi.fn().mockResolvedValue({ costCenters: [], can: {} }),
    listFiscalYears: vi.fn().mockResolvedValue({ years: [year("y26", "FY2026", "2026-01-01", "2026-12-31"), year("y25", "FY2025", "2025-01-01", "2025-12-31")], today: "2026-06-01", checksImplemented: false, can: {} }),
    getReportDefinitions: vi.fn().mockResolvedValue({ reports: [def("trial-balance", ["csv", "xlsx", "pdf"]), def("general-ledger", ["csv", "xlsx"])] }),
    getTrialBalance: vi.fn().mockResolvedValue(tb(false)), getGeneralLedger: vi.fn().mockResolvedValue(gl),
    downloadTrialBalanceCsv: vi.fn().mockResolvedValue(new Blob(["x"])), downloadGeneralLedgerCsv: vi.fn().mockResolvedValue(new Blob(["x"])),
    exportTrialBalance: vi.fn().mockResolvedValue(new Blob(["x"])), exportGeneralLedger: vi.fn().mockResolvedValue(new Blob(["x"])), getReconciliation: vi.fn().mockResolvedValue(rec(true)), ...extra,
  }, permissions);
  renderApp(client, preferences);
  return client;
};


describe("UI remediation slice 3 (F-004..F-007)", () => {
  it("F-006: each date of the report period is isolated separately, so the range reads from-date first", async () => {
    render();
    await go("#/accounting/reports");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    const period = await screen.findByTestId("report-period");
    const dates = Array.from(period.querySelectorAll("bdi[dir='ltr']"));
    expect(dates.map((d) => d.textContent)).toEqual(["2026-01-01", "2026-12-31"]);
    expect(period.textContent).toBe("2026-01-01 .. 2026-12-31");
    expect(period.querySelector("bdi bdi")).toBeNull();
  });

  it("F-005: the hierarchy indentation sits on the cell, not on an inline isolate", async () => {
    render({ getTrialBalance: vi.fn().mockResolvedValue({ ...tb(false), rows: [{ ...tb(false).rows[0]!, level: 2 }] }) });
    await go("#/accounting/reports");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    const cell = (await screen.findByTestId("rep-tb-1101")).querySelector("td")!;
    expect(cell.style.getPropertyValue("--lvl")).toBe("2");   // the indent is logical padding on the cell (reportDesign.css), capped on phones
    expect(cell.className).toBe("report-code");   // never breaks an identifier (reportDesign.css: nowrap)
    expect(cell.querySelector("bdi")!.getAttribute("style")).toBeNull();
  });

  it("F-007: the report tabs are the shared Tabs: selected state, arrow keys (mirrored in RTL) and input kept when switching", async () => {
    render();
    await go("#/accounting/reports");
    const tbTab = await screen.findByRole("tab", { name: A("rep.trial_balance") });
    const glTab = screen.getByRole("tab", { name: A("rep.general_ledger") });
    expect(tbTab).toHaveAttribute("aria-selected", "true");
    expect(tbTab.className).toContain("is-active");
    expect(glTab).toHaveAttribute("aria-selected", "false");
    const from = screen.getByLabelText(lbl("rep.from")) as HTMLInputElement;
    await userEvent.clear(from);
    await userEvent.type(from, "2026-02-01");
    tbTab.focus();
    await userEvent.keyboard("{ArrowLeft}");           // Arabic is RTL: Left moves to the next tab
    expect(glTab).toHaveAttribute("aria-selected", "true");
    expect(glTab).toHaveFocus();
    expect((screen.getByLabelText(lbl("rep.from")) as HTMLInputElement).value).toBe("2026-02-01");
    await userEvent.keyboard("{Home}");
    expect(tbTab).toHaveAttribute("aria-selected", "true");
  });

  it("F-004: a failed page load keeps the page title, explains the failure and offers Retry", async () => {
    const list = vi.fn().mockRejectedValueOnce(apiError(500, "internal_error")).mockResolvedValue({ accounts: [], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: true, can: {} });
    const client = signedIn({ listAccounts: list, getCurrencies: vi.fn().mockResolvedValue({ currencies: [] }) }, [...ALL_PERMISSIONS, "company.accounts.view"]);
    renderApp(client);
    await go("#/company/accounts");
    const state = await screen.findByTestId("accounts-load-error");
    expect(within(state).getByRole("heading", { level: 1, name: A("accounts.title") })).toBeInTheDocument();
    expect(within(state).getByText(A("error.load_failed"))).toBeInTheDocument();
    expect(within(state).getByRole("alert")).toBeInTheDocument();
    await userEvent.click(within(state).getByRole("button", { name: A("retry") }));
    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(screen.queryByTestId("accounts-load-error")).toBeNull());
    await waitFor(() => expect(screen.getByRole("heading", { level: 1, name: A("accounts.title") })).toHaveFocus());
  });

  it("F-004 (L5): Retry is busy while loading (no double request), keeps focus, and a repeated failure is announced again", async () => {
    let release!: (e: unknown) => void;
    const pending = new Promise((_, reject) => { release = reject; });
    const list = vi.fn().mockRejectedValueOnce(apiError(500, "internal_error")).mockReturnValueOnce(pending);
    const client = signedIn({ listAccounts: list, getCurrencies: vi.fn().mockResolvedValue({ currencies: [] }) }, [...ALL_PERMISSIONS, "company.accounts.view"]);
    renderApp(client);
    await go("#/company/accounts");
    const state = await screen.findByTestId("accounts-load-error");
    const button = within(state).getByRole("button", { name: A("retry") });
    const firstMessage = state.querySelector(".error-state-text")!;
    button.focus();
    await userEvent.click(button);
    await waitFor(() => expect(button).toHaveAttribute("aria-busy", "true"));
    expect(button).toHaveAttribute("aria-disabled", "true");
    await userEvent.click(button);                                  // ignored while busy
    expect(list).toHaveBeenCalledTimes(2);
    release(apiError(500, "internal_error"));
    await waitFor(() => expect(button).toHaveAttribute("aria-busy", "false"));
    const again = screen.getByTestId("accounts-load-error");
    expect(again.querySelector(".error-state-text")).not.toBe(firstMessage);   // re-created: the alert announces the repeated failure
    expect(within(again).getByRole("button", { name: A("retry") })).toBe(button);
    expect(button).toHaveFocus();
  });
});
