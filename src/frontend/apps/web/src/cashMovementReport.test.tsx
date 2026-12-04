import type { CashAccount, CashMovementResponse } from "@hasm/api-client";
import { ApiError } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/**
 * Phase 3.14 S5 (RR-4): the cash account movement screen. Server authorizes and computes everything; the screen shows what it returns, masked number only, every line labelled non-voucher,
 * exports through the existing export client with the ledger-report export permission. Arabic RTL and English LTR behave the same.
 */
const FULL = "SA0380000000608010167519";
const MASKED = "****7519";
const acct = (id: string, kind: "cashbox" | "bank", code: string): CashAccount => ({
  id, kind, code, nameAr: kind === "bank" ? "البنك" : "الصندوق", nameEn: kind === "bank" ? "The bank" : "Main cash", branchId: "b1", accountId: `gl-${id}`, account: { id: `gl-${id}`, code: "1101", nameAr: "أ", nameEn: "A" }, currency: "JOD",
  bankName: kind === "bank" ? "Bank X" : null, bankBranchName: kind === "bank" ? "Branch Y" : null, accountNumberMasked: kind === "bank" ? MASKED : null, hasAccountNumber: kind === "bank", isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
});
const movement = (a: CashAccount, over: Partial<CashMovementResponse> = {}): CashMovementResponse => ({
  from: "2026-03-01", to: "2026-03-31", baseCurrency: "JOD",
  cashAccount: { id: a.id, kind: a.kind, code: a.code, nameAr: a.nameAr, nameEn: a.nameEn, branchId: a.branchId, accountId: a.accountId, bankName: a.bankName, bankBranchName: a.bankBranchName, accountNumberMasked: a.accountNumberMasked, isActive: true },
  opening: "1000.0000", totalDebit: "0.0000", totalCredit: "300.0000", closing: "700.0000", totalLines: 1, offset: 0,
  lines: [{ entryId: "j1", number: "JV-1", entryDate: "2026-03-05", entryType: "normal", entryDescription: "Rent", lineDescription: null, source: "non_voucher", currency: "JOD", debit: "0.0000", credit: "300.0000", rate: "1.0000000000", baseDebit: "0.0000", baseCredit: "300.0000", branchId: "b1", isRounding: false, runningBalance: "700.0000" }],
  ...over,
});
const box = acct("c1", "cashbox", "BOX"), bank = acct("c2", "bank", "BK");
const perms = [...ALL_PERMISSIONS, "company.cashaccounts.view", "company.ledgerreports.view", "company.ledgerreports.export", "company.journal.view"];
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
const open = (extra: Record<string, unknown> = {}, permissions = perms) => {
  const client = signedIn({
    listCashAccounts: vi.fn().mockResolvedValue({ accounts: [box, bank], branches: [], can: { create: [], update: [], activate: [], revealNumber: [] } }),
    getCashMovement: vi.fn().mockImplementation(async (id: string) => movement(id === "c2" ? bank : box)),
    exportCashMovement: vi.fn().mockResolvedValue(new Blob(["x"])), ...extra,
  }, permissions);
  renderApp(client);
  return client;
};
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; URL.createObjectURL = vi.fn().mockReturnValue("blob:x"); URL.revokeObjectURL = vi.fn(); });

describe.each(["ar", "en"] as const)("cash movement report (%s)", (locale) => {
  const T = (k: string) => catalog[locale][k]!;
  const enter = async (extra: Record<string, unknown> = {}, permissions = perms) => {
    const client = open(extra, permissions);
    await screen.findByTestId("company-name");
    if (locale === "en") await userEvent.click(screen.getByRole("button", { name: "English" }));
    await go("#/accounting/cash-movement");
    return client;
  };

  it("lists the accounts the API returned, runs the report for the chosen one and shows balances, the non-voucher label and the closing balance", async () => {
    const client = await enter();
    await userEvent.selectOptions(await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`)), "c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    await waitFor(() => expect(client.getCashMovement).toHaveBeenCalledWith("c1", expect.objectContaining({ from: expect.any(String), to: expect.any(String) }), 0));
    expect(await screen.findByTestId("cashmov-report")).toBeInTheDocument();
    expect(screen.getByTestId("cashmov-opening")).toHaveTextContent("1,000.000");
    expect(screen.getByTestId("cashmov-closing")).toHaveTextContent("700.000");
    expect(screen.getByTestId("cashmov-source-0")).toHaveTextContent(T("cashmov.source.non_voucher"));
    expect(screen.getByTestId("cashmov-row-0")).toHaveTextContent("300.000");
    expect(screen.getByTestId("cashmov-total")).toHaveTextContent("700.000");
    expect(screen.getByTestId("cashmov-note")).toHaveTextContent(T("cashmov.note"));
    expect(screen.queryByTestId("cashmov-number-masked")).toBeNull();                       // a cashbox has no number
    expect(screen.getByTestId("cashmov-open-0")).toHaveAttribute("href", "#/accounting/journal");
  });

  it("shows the bank number ONLY in its masked form", async () => {
    await enter();
    await userEvent.selectOptions(await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`)), "c2");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    expect(await screen.findByTestId("cashmov-number-masked")).toHaveTextContent(MASKED);
    expect(document.body.textContent).not.toContain(FULL);
    expect(document.body.textContent).not.toContain(FULL.slice(-6));
  });

  it("offers the three export formats only with the export permission and sends the chosen language", async () => {
    const client = await enter();
    await userEvent.selectOptions(await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`)), "c1");
    for (const ext of ["csv", "xlsx", "pdf"] as const) {
      await userEvent.click(screen.getByTestId(`cashmov-download-${ext}`));
      await waitFor(() => expect(client.exportCashMovement).toHaveBeenLastCalledWith("c1", expect.objectContaining({ lang: locale }), ext));
    }
    expect(client.exportCashMovement).toHaveBeenCalledTimes(3);
  });

  it("without the export permission there are no export buttons", async () => {
    await enter({}, perms.filter((p) => p !== "company.ledgerreports.export"));
    await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`));
    expect(screen.queryByTestId("cashmov-download-csv")).toBeNull();
  });

  it("a refused request shows the translated reason and no figures", async () => {
    await enter({ getCashMovement: vi.fn().mockRejectedValue(new ApiError(404, "cash_account_not_found")) });
    await userEvent.selectOptions(await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`)), "c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    expect(await screen.findByTestId("cashmov-error")).toHaveTextContent(T("rep.error.cash_account_not_found"));
    expect(screen.queryByTestId("cashmov-report")).toBeNull();
  });

  it("an empty account list explains itself", async () => {
    await enter({ listCashAccounts: vi.fn().mockResolvedValue({ accounts: [], branches: [], can: { create: [], update: [], activate: [], revealNumber: [] } }) });
    expect(await screen.findByTestId("cashmov-no-accounts")).toHaveTextContent(T("cashmov.no_accounts"));
  });

  it("changing the account clears the previous result (no stale figures under a new account)", async () => {
    await enter();
    const select = await screen.findByLabelText(new RegExp(`^${T("cashmov.account")}`));
    await userEvent.selectOptions(select, "c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    await screen.findByTestId("cashmov-report");
    await userEvent.selectOptions(select, "c2");
    expect(screen.queryByTestId("cashmov-report")).toBeNull();
  });
});

describe("cash movement report: authorization display rules", () => {
  it("a caller without the ledger-report view permission gets the explanation and nothing is requested", async () => {
    const client = open({}, perms.filter((p) => !p.startsWith("company.ledgerreports")));
    await go("#/accounting/cash-movement");
    expect(await screen.findByTestId("cashmov-needs-ledger")).toHaveTextContent(catalog.ar["cashmov.needs_ledger"]!);
    expect(client.getCashMovement).not.toHaveBeenCalled();
  });

  it("the route is refused without the cash account view permission", async () => {
    open({}, perms.filter((p) => !p.startsWith("company.cashaccounts")));
    await go("#/accounting/cash-movement");
    expect(await screen.findByTestId("forbidden")).toBeInTheDocument();
  });

  it("the Report Center card opens this screen", async () => {
    open({ getReportDefinitions: vi.fn().mockResolvedValue({ reports: [{ id: "cash-movement", titleAr: "حركة", titleEn: "Cash", canExport: true, formats: ["csv", "xlsx", "pdf"], supportsComparison: false, supportsGrouping: false, parameters: [], columns: [] }] }) });
    await go("#/accounting/report-center");
    const card = await screen.findByTestId("rc-cash-movement");
    await userEvent.click(within(card).getByRole("button"));
    await waitFor(() => expect(window.location.hash).toBe("#/accounting/cash-movement"));
  });
});
