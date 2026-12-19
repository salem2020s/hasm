import type { CashAccount, CashMovementResponse } from "@hasm/api-client";
import { ApiError } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { expectKeepsTyped, slowSettings, withLateClock } from "./lateZone.testkit";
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
const CODE: Record<string, string> = { c1: "BOX", c2: "BK" };
/** The shared searchable Combobox (QA-08): focus the field, open the list and choose the option whose text starts with the account code. */
const pick = async (id: string) => {
  const input = await screen.findByRole("combobox");
  await userEvent.click(input);
  await userEvent.click(await screen.findByRole("option", { name: new RegExp(`^${CODE[id]}`) }));
};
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

  it("M2: a malformed or partial date shows the invalid message and disables Show; a reversed pair shows the range message only for complete dates", async () => {
    await enter();
    await pick("c1");
    const from = document.getElementById("cashmov-from") as HTMLInputElement, to = document.getElementById("cashmov-to") as HTMLInputElement;
    fireEvent.change(from, { target: { value: "2026-02-1" } });
    fireEvent.change(to, { target: { value: "2026-02-" } });
    expect((await screen.findAllByText(T("u19rep.date.invalid"))).length).toBeGreaterThan(0);
    expect(screen.queryByText(T("u19rep.date.range"))).toBeNull();
    expect(screen.getByRole("button", { name: T("rep.show") })).toBeDisabled();
    fireEvent.change(from, { target: { value: "2026-05-01" } });
    fireEvent.change(to, { target: { value: "2026-04-01" } });
    expect(await screen.findByText(T("u19rep.date.range"))).toBeInTheDocument();
    expect(screen.getByRole("button", { name: T("rep.show") })).toBeDisabled();
  });
  it("lists the accounts the API returned, runs the report for the chosen one and shows balances, the non-voucher label and the closing balance", async () => {
    const client = await enter();
    await pick("c1");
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

  it("gives every filter field its semantic size role (account L, dates S) and nothing is left without a role (RM-7c-2)", async () => {
    await enter();
    await screen.findByLabelText(new RegExp(T("rep.from")));
    const wrap = (id: string) => document.getElementById(id)!.closest("[data-field-size]") as HTMLElement;
    for (const [id, role] of Object.entries({ "cashmov-account": "l", "cashmov-from": "s", "cashmov-to": "s" })) expect(wrap(id), id).toHaveAttribute("data-field-size", role);
  });

  it("puts debit, credit and running balance before source and description, so the amounts stay visible when the table scrolls at 960x600 (RM-7c-8)", async () => {
    await enter();
    await pick("c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    const table = await screen.findByTestId("cashmov-table");
    const heads = within(table.querySelector("thead") as HTMLElement).getAllByRole("columnheader").map((h) => h.textContent);
    expect(heads).toEqual([T("rep.col.date"), T("rep.col.number"), T("rep.col.debit"), T("rep.col.credit"), T("rep.col.running"), T("cashmov.col.source"), T("rep.col.description")]);
    const cells = within(screen.getByTestId("cashmov-row-0")).getAllByRole("cell");
    expect(cells).toHaveLength(7);
    expect(cells[2]).toHaveTextContent("0.000"); expect(cells[3]).toHaveTextContent("300.000"); expect(cells[4]).toHaveTextContent("700.000");
    expect(cells[5]).toHaveTextContent(T("cashmov.source.non_voucher")); expect(cells[6]).toHaveTextContent("Rent");
    expect(table.parentElement).toHaveAttribute("tabindex", "0");                       // the scrolling wrapper stays a keyboard-reachable named region
    expect(table.parentElement).toHaveAttribute("aria-label", T("cashmov.title"));
    expect(screen.getByTestId("cashmov-total")).toHaveTextContent("700.000");
  });

  it("shows the bank number ONLY in its masked form", async () => {
    await enter();
    await pick("c2");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    expect(await screen.findByTestId("cashmov-number-masked")).toHaveTextContent(MASKED);
    expect(document.body.textContent).not.toContain(FULL);
    expect(document.body.textContent).not.toContain(FULL.slice(-6));
  });

  it("offers the three export formats only with the export permission and sends the chosen language", async () => {
    const client = await enter();
    await pick("c1");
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
    await pick("c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    expect(await screen.findByTestId("cashmov-error")).toHaveTextContent(T("rep.error.cash_account_not_found"));
    expect(screen.queryByTestId("cashmov-report")).toBeNull();
  });

  it("an empty account list explains itself", async () => {
    await enter({ listCashAccounts: vi.fn().mockResolvedValue({ accounts: [], branches: [], can: { create: [], update: [], activate: [], revealNumber: [] } }) });
    expect(await screen.findByTestId("cashmov-no-accounts")).toHaveTextContent(T("cashmov.no_accounts"));
  });


  it("the export file name carries the dates only, never the account id or code (PR 495 review L2)", async () => {
    await enter();
    const names: string[] = [];
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) { names.push(this.download); });
    try {
      await pick("c1");
      const from = (screen.getByLabelText(new RegExp(`^${T("rep.from")}`)) as HTMLInputElement).value;
      const to = (screen.getByLabelText(new RegExp(`^${T("rep.to")}`)) as HTMLInputElement).value;
      await userEvent.click(screen.getByTestId("cashmov-download-pdf"));
      await waitFor(() => expect(names).toHaveLength(1));
      expect(names[0]).toBe(`cash-movement-${from}-${to}.pdf`);
      expect(names[0]).not.toMatch(/c1|BOX|BK/);
    } finally { click.mockRestore(); }
  });

  it("the account picker is the shared searchable Combobox: typing filters by code, name, kind or bank name, and Enter chooses", async () => {
    const client = await enter();
    const input = await screen.findByRole("combobox");
    expect(input).toHaveAccessibleName(new RegExp(`^${T("cashmov.account")}`));
    await userEvent.click(input);
    await userEvent.type(input, "National");                                               // matches nothing (no such bank)
    expect(screen.queryAllByRole("option")).toHaveLength(0);
    await userEvent.clear(input);
    await userEvent.type(input, "Bank X");                                                  // the bank name of the bank account, not displayed in the option
    await waitFor(() => expect(screen.getAllByRole("option")).toHaveLength(1));
    expect(screen.getAllByRole("option")[0]).toHaveTextContent(/^BK/);
    await userEvent.keyboard("{ArrowDown}{Enter}");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    await waitFor(() => expect(client.getCashMovement).toHaveBeenCalledWith("c2", expect.anything(), 0));
  });

  it("changing the account clears the previous result (no stale figures under a new account)", async () => {
    await enter();
    await pick("c1");
    await userEvent.click(screen.getByRole("button", { name: T("rep.show") }));
    await screen.findByTestId("cashmov-report");
    await pick("c2");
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

  it("the report table that scrolls is a focusable named region even when no row has a link (no journal view permission)", async () => {
    open({}, perms.filter((p) => p !== "company.journal.view"));
    await go("#/accounting/cash-movement");
    await userEvent.click(await screen.findByRole("combobox"));
    await userEvent.click(await screen.findByRole("option", { name: /^BOX/ }));
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["rep.show"]! }));
    const table = await screen.findByTestId("cashmov-table");
    expect(screen.queryByTestId("cashmov-open-0")).toBeNull();                                // nothing focusable inside the rows
    const wrap = table.closest(".report-table-wrap")!;
    expect(wrap).toHaveAttribute("tabindex", "0");
    expect(wrap).toHaveAttribute("role", "region");
    expect(wrap).toHaveAttribute("aria-label", catalog.ar["cashmov.title"]!);
  });

  it("the Report Center card opens this screen", async () => {
    open({ getReportDefinitions: vi.fn().mockResolvedValue({ reports: [{ id: "cash-movement", titleAr: "حركة", titleEn: "Cash", canExport: true, formats: ["csv", "xlsx", "pdf"], supportsComparison: false, supportsGrouping: false, parameters: [], columns: [] }] }) });
    await go("#/accounting/report-center");
    const card = await screen.findByTestId("rc-cash-movement");
    await userEvent.click(within(card).getByRole("button"));
    await waitFor(() => expect(window.location.hash).toBe("#/accounting/cash-movement"));
  });
});

describe("Q-L41 (A7-M1, D-278): the report range defaults to the company business year to date", () => {
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  const to = () => document.getElementById("cashmov-to") as HTMLInputElement;
  const from = () => document.getElementById("cashmov-from") as HTMLInputElement;
  const openReport = async (s: ReturnType<typeof slowSettings>) => { open({ getSettings: s.fn }); await go("#/accounting/cash-movement"); await screen.findByTestId("cashmov-to").catch(() => undefined); await waitFor(() => expect(to()).not.toBeNull()); };
  it("'to' follows the zone and 'from' is 1 January of the company year while untouched", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openReport(s); expect(from().value).toBe("2026-01-01"); expect(to().value).toBe("2026-12-31"); s.arrive(); await waitFor(() => expect(to().value).toBe("2027-01-01")); expect(from().value).toBe("2027-01-01"); }, "2026-12-31T22:30:00Z");
  });
  it("a typed range is never overwritten", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openReport(s); type(from(), "2026-02-02"); await expectKeepsTyped(to, type, s); expect(from().value).toBe("2026-02-02"); }, "2026-12-31T22:30:00Z");
  });
  it("'from' is 1 January of the company year of the day the screen opens (not a fixed year)", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openReport(s); expect(from().value).toBe("2027-01-01"); expect(to().value).toBe("2027-06-15"); }, "2027-06-15T12:00:00Z");
  });
});
